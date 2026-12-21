// ==============================================================================
//  CORE COMPILER ("Core Compiler.exe")
//  --------------------------------------------------------------------------
//  Główny kompilator projektu — buduje w pełni przenośny plik kompilator.exe,
//  który zawiera w sobie:
//    - kod źródłowy fake_uac.cs
//    - dźwięk uac.wav
//    - opcjonalne dodatkowe pliki / assety wskazane przez użytkownika
//  Po uruchomieniu na dowolnym komputerze wygenerowany kompilator.exe sam
//  wypakowuje te zasoby do swojego folderu (albo nadpisuje / zachowuje
//  istniejące — zależnie od wybranego checkboxa).
// ==============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

static class MasterCompilerProgram
{
    static string FOLDER;
    static string SYS_CSC = @"C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe";
    static string CSC     = @"C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe";
    static ComboBox cmbCompilerSource;
    static bool     switchingCompilerCombo = false;
    static bool     uiLangSwitching        = false;
    static bool     isRetryingBuiltIn      = false;

    static string ExtractBuiltInCompiler()
    {
        Assembly asm = Assembly.GetExecutingAssembly();
        const string prefix = "builtin_csc_gz__";
        List<string> resNames = new List<string>();
        foreach (string r in asm.GetManifestResourceNames())
        {
            if (r.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                resNames.Add(r);
        }

        string targetRoot = Path.Combine(string.IsNullOrEmpty(FOLDER) ? Path.GetDirectoryName(Application.ExecutablePath) : FOLDER, "kompilator");
        try
        {
            Directory.CreateDirectory(targetRoot);
            Directory.CreateDirectory(Path.Combine(targetRoot, "1033"));
        }
        catch
        {
            targetRoot = Path.Combine(Path.GetTempPath(), "uac_core_builtin_kompilator");
            Directory.CreateDirectory(targetRoot);
            Directory.CreateDirectory(Path.Combine(targetRoot, "1033"));
        }

        if (resNames.Count > 0)
        {
            foreach (string res in resNames)
            {
                string rel = res.Substring(prefix.Length).Replace("__", Path.DirectorySeparatorChar.ToString());
                if (string.IsNullOrEmpty(rel)) continue;
                string dest = Path.Combine(targetRoot, rel);
                string parentDir = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                    Directory.CreateDirectory(parentDir);

                if (!File.Exists(dest) || new FileInfo(dest).Length == 0)
                {
                    using (Stream rs = asm.GetManifestResourceStream(res))
                    {
                        if (rs == null) continue;
                        using (GZipStream gz = new GZipStream(rs, CompressionMode.Decompress))
                        using (FileStream fs = new FileStream(dest, FileMode.Create, FileAccess.Write))
                        {
                            byte[] buf = new byte[65536];
                            int n;
                            while ((n = gz.Read(buf, 0, buf.Length)) > 0)
                                fs.Write(buf, 0, n);
                        }
                    }
                }
            }
        }
        else
        {
            string[] srcCandidates = new string[] {
                Path.Combine(FOLDER ?? "", "Microsoft CSC"),
                @"C:\Windows\Microsoft.NET\Framework\v4.0.30319"
            };
            string donor = null;
            foreach (string cand in srcCandidates)
            {
                if (!string.IsNullOrEmpty(cand) && File.Exists(Path.Combine(cand, "csc.exe")))
                { donor = cand; break; }
            }
            if (donor != null)
            {
                string[] files = new string[] {
                    "csc.exe", "csc.exe.config", "csc.rsp", "cvtres.exe", "cvtres.exe.config", "alink.dll",
                    @"1033\cscui.dll", @"1033\CvtResUI.dll", @"1033\alinkui.dll"
                };
                foreach (string f in files)
                {
                    string sp = Path.Combine(donor, f);
                    string dp = Path.Combine(targetRoot, f);
                    if (File.Exists(sp) && !File.Exists(dp))
                    {
                        string pd = Path.GetDirectoryName(dp);
                        if (!string.IsNullOrEmpty(pd) && !Directory.Exists(pd)) Directory.CreateDirectory(pd);
                        File.Copy(sp, dp, false);
                    }
                }
            }
        }

        string cscOut = Path.Combine(targetRoot, "csc.exe");
        if (!File.Exists(cscOut))
            throw new Exception(S(
                "Nie udało się wypakować wbudowanego kompilatora do:\n" + cscOut,
                "Failed to extract built-in compiler to:\n" + cscOut));
        return cscOut;
    }

    static bool SwitchToBuiltInCompiler(bool showStatus)
    {
        try
        {
            string unpacked = ExtractBuiltInCompiler();
            CSC = unpacked;
            if (cmbCompilerSource != null && cmbCompilerSource.SelectedIndex != 1)
            {
                switchingCompilerCombo = true;
                try { cmbCompilerSource.SelectedIndex = 1; }
                finally { switchingCompilerCombo = false; }
            }
            if (showStatus && lblStatus != null)
            {
                lblStatus.ForeColor = isUiDark ? Color.FromArgb(100, 220, 120) : Color.FromArgb(0, 128, 0);
                lblStatus.Cursor = Cursors.Default;
                lblStatus.Text = S(
                    "Wypakowano i ustawiono wbudowany kompilator:\n" + unpacked,
                    "Extracted and activated built-in compiler:\n" + unpacked);
            }
            return true;
        }
        catch (Exception ex)
        {
            if (showStatus && lblStatus != null)
            {
                lblStatus.ForeColor = isUiDark ? Color.FromArgb(255, 110, 110) : Color.FromArgb(200, 0, 0);
                lblStatus.Text = ex.Message;
            }
            return false;
        }
    }

    static bool EnsureCscCompiler()
    {
        if (cmbCompilerSource != null && cmbCompilerSource.SelectedIndex == 1)
        {
            CSC = ExtractBuiltInCompiler();
            return true;
        }

        CSC = SYS_CSC;
        if (File.Exists(CSC)) return true;
        if (SUPPRESS_ERROR_DIALOG) return false;

        int choice = 0; // 0=cancel, 1=use built-in, 2=browse
        try
        {
            using (Form dlg = new Form())
            {
                dlg.Text = S("Brak kompilatora Microsoft C# (csc.exe)", "Missing Microsoft C# Compiler (csc.exe)");
                dlg.ClientSize = new Size(520, 210);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = (mainFormRef != null && mainFormRef.Visible)
                    ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                dlg.Font = new Font("Segoe UI", 9);
                dlg.BackColor = Color.White;
                dlg.HandleCreated += delegate(object s, EventArgs ev) { ApplyDwmTitleBar(dlg, isUiDark); };

                Label lbl = new Label();
                lbl.Text = S(
                    "Nie znaleziono systemowego kompilatora C# w domyślnej ścieżce Windows:\r\n" + SYS_CSC + "\r\n\r\n"
                    + "Możesz jednym kliknięciem wypakować i użyć wbudowanego w Core Compiler kompilatora\r\n"
                    + "(zostanie wypakowany do podfolderu '/kompilator' obok programu) albo wskazać csc.exe ręcznie.",
                    "Windows C# compiler was not found at the default system path:\r\n" + SYS_CSC + "\r\n\r\n"
                    + "You can extract and use the built-in compiler with one click (unpacked to '/kompilator'\r\n"
                    + "beside Core Compiler) or browse for csc.exe manually.");
                lbl.Location = new Point(16, 14);
                lbl.Size = new Size(488, 130);
                dlg.Controls.Add(lbl);

                Button btnBuiltIn = new Button();
                btnBuiltIn.Text = S("Użyj wbudowanego kompilatora", "Use built-in compiler");
                btnBuiltIn.Tag = "primary_btn";
                btnBuiltIn.Font = new Font("Segoe UI", 9, FontStyle.Bold);
                btnBuiltIn.Location = new Point(16, 162);
                btnBuiltIn.Size = new Size(218, 32);
                btnBuiltIn.Cursor = Cursors.Hand;
                btnBuiltIn.Click += delegate(object s, EventArgs ev) { choice = 1; dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                dlg.Controls.Add(btnBuiltIn);

                Button btnBrowse = new Button();
                btnBrowse.Text = S("Wskaż ręcznie csc.exe...", "Browse for csc.exe...");
                btnBrowse.Location = new Point(242, 162);
                btnBrowse.Size = new Size(166, 32);
                btnBrowse.Cursor = Cursors.Hand;
                btnBrowse.Click += delegate(object s, EventArgs ev) { choice = 2; dlg.DialogResult = DialogResult.Yes; dlg.Close(); };
                dlg.Controls.Add(btnBrowse);

                Button btnCan = new Button();
                btnCan.Text = S("Anuluj", "Cancel");
                btnCan.Location = new Point(416, 162);
                btnCan.Size = new Size(88, 32);
                btnCan.Cursor = Cursors.Hand;
                btnCan.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(btnCan);

                dlg.AcceptButton = btnBuiltIn;
                dlg.CancelButton = btnCan;
                ApplyThemeRecursive(dlg, isUiDark);
                dlg.ShowDialog();
            }
        }
        catch { return false; }

        if (choice == 1)
            return SwitchToBuiltInCompiler(false);
        if (choice != 2)
            return false;

        try
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = S(
                    "Wskaż kompilator Microsoft csc.exe (.NET Framework v4.0.30319)",
                    "Select Microsoft csc.exe compiler (.NET Framework v4.0.30319)");
                ofd.Filter = S(
                    "Kompilator C# (csc.exe)|csc.exe|Pliki wykonywalne (*.exe)|*.exe",
                    "C# Compiler (csc.exe)|csc.exe|Executables (*.exe)|*.exe");
                ofd.FileName = "csc.exe";
                string localCscDir = Path.Combine(FOLDER ?? "", "Microsoft CSC");
                if (Directory.Exists(localCscDir))
                    ofd.InitialDirectory = localCscDir;
                else if (!string.IsNullOrEmpty(FOLDER) && Directory.Exists(FOLDER))
                    ofd.InitialDirectory = FOLDER;

                if (ofd.ShowDialog() == DialogResult.OK && File.Exists(ofd.FileName))
                {
                    SYS_CSC = ofd.FileName;
                    CSC = SYS_CSC;
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    static TextBox  txtCompilerCs;
    static TextBox  txtFakeUacCs;
    static TextBox  txtUacWav;
    static TextBox  txtCompilerIcon;
    static TextBox  txtOutputPath;
    static ListBox  lstExtraAssets;
    static CheckBox chkAutoExtractMissing;
    static CheckBox chkOverwriteOnStart;
    static CheckBox chkPlayCompilerSounds;
    static TextBox  txtCustomSuccessSfx;
    static TextBox  txtCustomFailSfx;
    static Label    lblStatus;
    static Button   btnCompile;
    static Button   btnRunBuiltCompiler;
    static Button   btnOpenUacFolder;
    static string   lastBuiltCompilerPath = "";
    static Button   btnUiLang;
    static Button   btnUiDark;
    static Button   btnExtractRef;
    static Form     mainFormRef;
    static bool     isUiEnglish = false;
    static bool     isUiDark    = false;
    static string   lastErrorSummary = null;
    static string   lastErrorReport  = null;
    static bool     SUPPRESS_ERROR_DIALOG = false;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string pszSubAppName, string pszSubIdList);

    static readonly HashSet<Control> uxThemeHooked = new HashSet<Control>();

    static void ApplyUxTheme(Control c, bool dark)
    {
        if (c == null) return;
        if (!uxThemeHooked.Contains(c))
        {
            uxThemeHooked.Add(c);
            c.HandleCreated += delegate(object s, EventArgs ev) { ApplyControlUxTheme((Control)s, isUiDark); };
        }
        if (c.IsHandleCreated)
            ApplyControlUxTheme(c, dark);
    }

    static void ApplyControlUxTheme(Control c, bool dark)
    {
        try
        {
            if (c is ComboBox)
                SetWindowTheme(c.Handle, dark ? "DarkMode_CFD" : "", null);
            else if (c is Panel || c is ListBox || c is TextBox)
                SetWindowTheme(c.Handle, dark ? "DarkMode_Explorer" : "Explorer", null);
        } catch { }
    }

    class ThemedComboBox : ComboBox
    {
        public Func<bool> IsDark = () => false;
        private bool hovered = false;

        public ThemedComboBox() { FlatStyle = FlatStyle.Flat; }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e)   { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e)  { base.OnLostFocus(e); Invalidate(); }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F)
            {
                try
                {
                    bool dark = (IsDark != null && IsDark());
                    Color bg = dark ? Color.FromArgb(24, 24, 24) : Color.White;
                    Color btnBg = dark ? Color.FromArgb(40, 40, 40) : Color.FromArgb(242, 242, 242);
                    Color brd = (Focused || hovered)
                        ? (dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 103, 192))
                        : (dark ? Color.FromArgb(78, 78, 78) : Color.FromArgb(182, 182, 182));
                    Color fg = Enabled
                        ? (dark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(20, 20, 20))
                        : (dark ? Color.FromArgb(120, 120, 120) : Color.FromArgb(145, 145, 145));

                    using (Graphics g = Graphics.FromHwnd(Handle))
                    {
                        using (Pen pIn = new Pen(bg, 2))
                            g.DrawRectangle(pIn, 1, 1, Width - 3, Height - 3);

                        int bw = SystemInformation.VerticalScrollBarWidth;
                        Rectangle btnRect = new Rectangle(Width - bw - 1, 1, bw, Height - 2);
                        using (SolidBrush bBtn = new SolidBrush(btnBg))
                            g.FillRectangle(bBtn, btnRect);

                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        float cx = btnRect.X + btnRect.Width / 2f;
                        float cy = btnRect.Y + btnRect.Height / 2f;
                        using (Pen pc = new Pen(fg, 1.5f))
                        {
                            pc.StartCap = LineCap.Round; pc.EndCap = LineCap.Round;
                            g.DrawLines(pc, new PointF[] {
                                new PointF(cx - 3.8f, cy - 1.5f),
                                new PointF(cx, cy + 2.2f),
                                new PointF(cx + 3.8f, cy - 1.5f)
                            });
                        }

                        g.SmoothingMode = SmoothingMode.Default;
                        using (Pen pOut = new Pen(brd, 1))
                            g.DrawRectangle(pOut, 0, 0, Width - 1, Height - 1);
                    }
                } catch { }
            }
        }
    }

    static Panel WrapBordered(Control ctrl, Padding pad, string boxTag = "border_box")
    {
        Panel wrap = new Panel();
        wrap.Location = ctrl.Location;
        wrap.Size = ctrl.Size;
        wrap.Padding = pad;
        wrap.Tag = boxTag;
        wrap.BackColor = Color.White;

        if (ctrl is TextBox) ((TextBox)ctrl).BorderStyle = BorderStyle.None;
        else if (ctrl is ListBox)
        {
            ListBox lb = (ListBox)ctrl;
            lb.BorderStyle = BorderStyle.None;
            lb.IntegralHeight = false;
        }
        else if (ctrl is Panel) ((Panel)ctrl).BorderStyle = BorderStyle.None;

        ctrl.Location = Point.Empty;
        ctrl.Dock = DockStyle.Fill;
        wrap.Controls.Add(ctrl);

        wrap.Paint += delegate(object s, PaintEventArgs pe)
        {
            bool dark = isUiDark;
            Color brd = (!(ctrl is Panel) && ctrl.Focused)
                ? (dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 103, 192))
                : (dark ? Color.FromArgb(78, 78, 78) : Color.FromArgb(182, 182, 182));
            using (Pen p = new Pen(brd, 1))
                pe.Graphics.DrawRectangle(p, 0, 0, wrap.Width - 1, wrap.Height - 1);
        };
        if (!(ctrl is Panel))
        {
            wrap.Click += delegate(object s, EventArgs ev) { try { ctrl.Focus(); } catch { } };
            ctrl.GotFocus += delegate(object s, EventArgs ev) { wrap.Invalidate(); };
            ctrl.LostFocus += delegate(object s, EventArgs ev) { wrap.Invalidate(); };
        }
        return wrap;
    }

    static bool DetectWindowsDarkTheme()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                if (key != null)
                {
                    object v = key.GetValue("AppsUseLightTheme");
                    if (v is int) return ((int)v == 0);
                }
            }
        } catch { }
        return false;
    }

    static void ApplyDwmTitleBar(Form frm, bool dark)
    {
        if (frm == null || !frm.IsHandleCreated) return;
        try
        {
            int val = dark ? 1 : 0;
            if (DwmSetWindowAttribute(frm.Handle, 20, ref val, 4) != 0)
                DwmSetWindowAttribute(frm.Handle, 19, ref val, 4);
        } catch { }
    }

    static void ApplyUiTheme(bool dark)
    {
        isUiDark = dark;
        if (mainFormRef != null)
        {
            ApplyDwmTitleBar(mainFormRef, dark);
            ApplyThemeRecursive(mainFormRef, dark);
            if (btnUiDark != null) btnUiDark.Invalidate();
        }
    }

    static void ApplyThemeRecursive(Control root, bool dark)
    {
        if (root == null) return;
        Color bgMain   = dark ? Color.FromArgb(32, 32, 32)  : Color.White;
        Color bgInput  = dark ? Color.FromArgb(24, 24, 24)  : Color.White;
        Color bgSecBtn = dark ? Color.FromArgb(52, 52, 52)  : Color.FromArgb(238, 238, 238);
        Color brdBtn   = dark ? Color.FromArgb(78, 78, 78)  : Color.FromArgb(190, 190, 190);
        Color fgMain   = dark ? Color.FromArgb(240, 240, 240): Color.FromArgb(20, 20, 20);
        Color fgMuted  = dark ? Color.FromArgb(170, 170, 170): Color.Gray;

        string tag = root.Tag as string;

        if (root is Form)
        {
            root.BackColor = bgMain;
            root.ForeColor = fgMain;
        }
        else if (root is Panel)
        {
            if (tag == "border_box")
            {
                root.BackColor = bgInput;
                root.ForeColor = fgMain;
                root.Invalidate();
            }
            else if (tag == "scroll_box")
            {
                root.BackColor = bgMain;
                root.ForeColor = fgMain;
                root.Invalidate();
            }
            else
            {
                root.BackColor = bgMain;
                root.ForeColor = fgMain;
                ApplyUxTheme(root, dark);
            }
        }
        else if (root is TextBox || root is ListBox || root is ComboBox)
        {
            root.BackColor = bgInput;
            root.ForeColor = fgMain;
            if (root is ComboBox)
            {
                ((ComboBox)root).FlatStyle = FlatStyle.Flat;
                ((ComboBox)root).Invalidate();
            }
            ApplyUxTheme(root, dark);
        }
        else if (root is Button)
        {
            Button b = (Button)root;
            if (b == btnCompile || tag == "primary_btn")
            {
                b.BackColor = dark ? Color.FromArgb(0, 110, 205) : Color.FromArgb(0, 103, 192);
                b.ForeColor = Color.White;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
            }
            else if (b == btnExtractRef)
            {
                b.BackColor = bgMain;
                b.ForeColor = dark ? Color.FromArgb(95, 95, 95) : Color.FromArgb(182, 182, 182);
                b.FlatAppearance.MouseOverBackColor = dark ? Color.FromArgb(40, 40, 40) : Color.FromArgb(248, 248, 248);
            }
            else
            {
                b.BackColor = bgSecBtn;
                b.ForeColor = fgMain;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = brdBtn;
            }
        }
        else if (root is CheckBox)
        {
            root.BackColor = bgMain;
            root.ForeColor = fgMain;
        }
        else if (root is Label)
        {
            if (tag == "muted")
            {
                root.BackColor = bgMain;
                root.ForeColor = fgMuted;
            }
            else if (tag == "status")
            {
                root.BackColor = bgMain;
                if (root.ForeColor.G > 100 && root.ForeColor.R < 50 && root.ForeColor.B < 50)
                    root.ForeColor = dark ? Color.FromArgb(100, 220, 120) : Color.FromArgb(0, 128, 0);
                else if (root.ForeColor.R > 160 && root.ForeColor.G < 60 && root.ForeColor.B < 60)
                    root.ForeColor = dark ? Color.FromArgb(255, 110, 110) : Color.FromArgb(200, 0, 0);
                else
                    root.ForeColor = fgMuted;
            }
            else
            {
                root.BackColor = bgMain;
                root.ForeColor = fgMain;
            }
        }

        foreach (Control child in root.Controls)
            ApplyThemeRecursive(child, dark);
    }

    static void PaintThemeToggleGlyph(Graphics g, Rectangle r, bool dark)
    {
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = r.Width / 2f;
            float cy = r.Height / 2f;
            if (dark)
            {
                Color col = Color.FromArgb(255, 215, 90);
                using (SolidBrush br = new SolidBrush(col))
                    g.FillEllipse(br, cx - 3.6f, cy - 3.6f, 7.2f, 7.2f);
                using (Pen p = new Pen(col, 1.4f))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    for (int i = 0; i < 8; i++)
                    {
                        double ang = i * Math.PI / 4.0;
                        float x1 = cx + (float)(Math.Cos(ang) * 5.2);
                        float y1 = cy + (float)(Math.Sin(ang) * 5.2);
                        float x2 = cx + (float)(Math.Cos(ang) * 7.2);
                        float y2 = cy + (float)(Math.Sin(ang) * 7.2);
                        g.DrawLine(p, x1, y1, x2, y2);
                    }
                }
            }
            else
            {
                Color col = Color.FromArgb(55, 65, 85);
                using (GraphicsPath moon = new GraphicsPath())
                {
                    moon.AddEllipse(cx - 5.5f, cy - 5.5f, 11f, 11f);
                    using (Region reg = new Region(moon))
                    using (GraphicsPath cut = new GraphicsPath())
                    {
                        cut.AddEllipse(cx - 1.5f, cy - 7.0f, 10f, 10f);
                        reg.Exclude(cut);
                        using (SolidBrush br = new SolidBrush(col))
                            g.FillRegion(br, reg);
                    }
                }
            }
        } catch { }
    }

    static List<Action<bool>> uiLangUpdaters = new List<Action<bool>>();
    static string S(string pl, string en) { return isUiEnglish ? en : pl; }

    static void RegText(Control c, string pl, string en)
    {
        if (c == null) return;
        uiLangUpdaters.Add(delegate(bool enMode)
        {
            try { c.Text = enMode ? en : pl; } catch { }
        });
    }

    static void ApplyUiLanguage(bool enMode)
    {
        isUiEnglish = enMode;
        if (btnUiLang != null) btnUiLang.Text = enMode ? "EN" : "PL";
        uiLangSwitching = true;
        try
        {
            foreach (Action<bool> upd in uiLangUpdaters)
            {
                try { upd(enMode); } catch { }
            }
        }
        finally { uiLangSwitching = false; }
    }

    [STAThread]
    static void Main()
    {
        try
        {
            FOLDER = Path.GetDirectoryName(Application.ExecutablePath);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Form f = new Form();
            mainFormRef = f;
            f.Text = "Core Compiler — Generator przenośnego kompilatora";
            f.ClientSize = new Size(640, 660);
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false;
            f.StartPosition = FormStartPosition.CenterScreen;
            f.Font = new Font("Segoe UI", 9);
            f.BackColor = Color.White;
            f.HandleCreated += delegate(object s, EventArgs ev) { ApplyDwmTitleBar(f, isUiDark); };
            try { f.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            RegText(f,
                "Core Compiler — Generator przenośnego kompilatora",
                "Core Compiler — Portable Compiler Builder");

            // Przycisk Dark / Light mode tuż obok PL/EN
            btnUiDark = new Button();
            btnUiDark.Text = "";
            btnUiDark.Location = new Point(554, 12);
            btnUiDark.Size = new Size(34, 26);
            btnUiDark.FlatStyle = FlatStyle.Flat;
            btnUiDark.Cursor = Cursors.Hand;
            btnUiDark.Paint += delegate(object s, PaintEventArgs pe)
            {
                PaintThemeToggleGlyph(pe.Graphics, btnUiDark.ClientRectangle, isUiDark);
            };
            btnUiDark.Click += delegate(object s, EventArgs ev) { ApplyUiTheme(!isUiDark); };
            try
            {
                ToolTip darkTt = new ToolTip();
                darkTt.SetToolTip(btnUiDark, "Motyw ciemny / jasny (Dark / Light mode)");
            } catch { }
            f.Controls.Add(btnUiDark);

            // Przycisk zmiany języka PL / EN
            btnUiLang = new Button();
            btnUiLang.Text = "PL";
            btnUiLang.Location = new Point(594, 12);
            btnUiLang.Size = new Size(36, 26);
            btnUiLang.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnUiLang.BackColor = Color.FromArgb(245, 245, 245);
            btnUiLang.ForeColor = Color.FromArgb(40, 40, 40);
            btnUiLang.FlatStyle = FlatStyle.Flat;
            btnUiLang.FlatAppearance.BorderColor = Color.FromArgb(200, 200, 200);
            btnUiLang.FlatAppearance.BorderSize = 1;
            btnUiLang.Cursor = Cursors.Hand;
            btnUiLang.Click += delegate(object s, EventArgs ev) { ApplyUiLanguage(!isUiEnglish); };
            try
            {
                ToolTip tt = new ToolTip();
                tt.SetToolTip(btnUiLang, "Język interfejsu / UI language (PL / EN)");
            } catch { }
            f.Controls.Add(btnUiLang);

            Label title = new Label();
            title.Text = "CORE COMPILER";
            title.Font = new Font("Segoe UI", 16, FontStyle.Bold);
            title.Location = new Point(15, 12);
            title.AutoSize = true;
            f.Controls.Add(title);
            RegText(title, "CORE COMPILER", "CORE COMPILER");

            Label info = new Label();
            info.Text = "Pakuje kompilator.cs, fake_uac.cs, uac.wav i dodatkowe assety w jeden przenośny plik kompilator.exe.\r\nPo uruchomieniu na innym komputerze kompilator sam wypakuje potrzebne pliki obok siebie.";
            info.Location = new Point(15, 44);
            info.Size = new Size(534, 36);
            info.ForeColor = Color.Gray;
            info.Tag = "muted";
            f.Controls.Add(info);
            RegText(info,
                "Pakuje kompilator.cs, fake_uac.cs, uac.wav i dodatkowe assety w jeden przenośny plik kompilator.exe.\r\nPo uruchomieniu na innym komputerze kompilator sam wypakuje potrzebne pliki obok siebie.",
                "Bundles kompilator.cs, fake_uac.cs, uac.wav, and extra assets into one portable kompilator.exe.\r\nWhen launched on another PC, it automatically extracts those files beside itself.");

            int W = 600;
            Panel scroll = new Panel();
            scroll.Location = new Point(10, 86);
            scroll.Size = new Size(620, 462);
            scroll.AutoScroll = true;
            scroll.BackColor = Color.White;
            f.Controls.Add(WrapBordered(scroll, new Padding(1), "scroll_box"));

            Panel content = new Panel();
            content.Location = new Point(0, 0);
            content.Width = W;
            content.BackColor = Color.White;
            scroll.Controls.Add(content);

            int y = 12;
            int innerW = 576;

            txtCompilerCs = AddFilePicker(content,
                "Kod źródłowy kompilatora (kompilator.cs):",
                Path.Combine(FOLDER, "kompilator.cs"),
                "C# Source|*.cs", innerW, ref y, false,
                "Compiler source code (kompilator.cs):");

            txtFakeUacCs = AddFilePicker(content,
                "Kod źródłowy symulacji UAC (fake_uac.cs):",
                Path.Combine(FOLDER, "fake_uac.cs"),
                "C# Source|*.cs", innerW, ref y, false,
                "Fake UAC source code (fake_uac.cs):");

            string defaultWav = Path.Combine(FOLDER, "uac.wav");
            txtUacWav = AddFilePicker(content,
                "Dźwięk UAC (uac.wav — osadzany i wypakowywany przy starcie):",
                defaultWav,
                "WAV Audio|*.wav|All files|*.*", innerW, ref y, false,
                "UAC sound (uac.wav — embedded and extracted on launch):");

            txtCompilerIcon = AddFilePicker(content,
                "Ikona pliku kompilator.exe (ICO/PNG/JPG — puste = wbudowana domyślna ikona):",
                "",
                "Ikony i obrazy|*.ico;*.png;*.jpg;*.jpeg", innerW, ref y, false,
                "Output kompilator.exe icon (ICO/PNG/JPG — empty = built-in default icon):");

            // Dodatkowe assety
            Label lblExtra = new Label();
            lblExtra.Text = "Dodatkowe pliki / assety do spakowania i wypakowania obok kompilatora (opcjonalne):";
            lblExtra.Location = new Point(10, y);
            lblExtra.AutoSize = true;
            lblExtra.MaximumSize = new Size(innerW, 0);
            lblExtra.Font = new Font("Segoe UI", 9);
            content.Controls.Add(lblExtra);
            RegText(lblExtra,
                "Dodatkowe pliki / assety do spakowania i wypakowania obok kompilatora (opcjonalne):",
                "Additional files / assets to bundle and extract next to the compiler (optional):");
            y += Math.Max(18, lblExtra.PreferredHeight) + 2;

            lstExtraAssets = new ListBox();
            lstExtraAssets.Location = new Point(10, y);
            lstExtraAssets.Size = new Size(innerW - 115, 76);
            lstExtraAssets.Font = new Font("Segoe UI", 9);
            content.Controls.Add(WrapBordered(lstExtraAssets, new Padding(2)));

            Button btnAddAsset = new Button();
            btnAddAsset.Text = "Dodaj pliki...";
            btnAddAsset.Location = new Point(10 + innerW - 108, y);
            btnAddAsset.Size = new Size(108, 26);
            RegText(btnAddAsset, "Dodaj pliki...", "Add files...");
            btnAddAsset.Click += delegate(object s, EventArgs ev)
            {
                try
                {
                    OpenFileDialog ofd = new OpenFileDialog();
                    ofd.Multiselect = true;
                    ofd.Filter = "Wszystkie pliki (*.*)|*.*";
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        foreach (string fp in ofd.FileNames)
                        {
                            bool exists = false;
                            foreach (object item in lstExtraAssets.Items)
                            {
                                if (string.Equals(item.ToString(), fp, StringComparison.OrdinalIgnoreCase))
                                { exists = true; break; }
                            }
                            if (!exists) lstExtraAssets.Items.Add(fp);
                        }
                    }
                } catch { }
            };
            content.Controls.Add(btnAddAsset);

            Button btnRemAsset = new Button();
            btnRemAsset.Text = "Usuń";
            btnRemAsset.Location = new Point(10 + innerW - 108, y + 29);
            btnRemAsset.Size = new Size(52, 24);
            RegText(btnRemAsset, "Usuń", "Remove");
            btnRemAsset.Click += delegate(object s, EventArgs ev)
            {
                if (lstExtraAssets.SelectedIndex >= 0)
                    lstExtraAssets.Items.RemoveAt(lstExtraAssets.SelectedIndex);
            };
            content.Controls.Add(btnRemAsset);

            Button btnClearAssets = new Button();
            btnClearAssets.Text = "Czyść";
            btnClearAssets.Location = new Point(10 + innerW - 52, y + 29);
            btnClearAssets.Size = new Size(52, 24);
            RegText(btnClearAssets, "Czyść", "Clear");
            btnClearAssets.Click += delegate(object s, EventArgs ev) { lstExtraAssets.Items.Clear(); };
            content.Controls.Add(btnClearAssets);
            y += 84;

            chkAutoExtractMissing = new CheckBox();
            chkAutoExtractMissing.Text = "Automatycznie wypakuj brakujące assety (kompilator.cs, fake_uac.cs, uac.wav) z wbudowanego backupu";
            chkAutoExtractMissing.Location = new Point(10, y);
            chkAutoExtractMissing.AutoSize = true;
            chkAutoExtractMissing.MaximumSize = new Size(innerW, 0);
            chkAutoExtractMissing.Checked = true;
            chkAutoExtractMissing.Font = new Font("Segoe UI", 9.5f);
            content.Controls.Add(chkAutoExtractMissing);
            RegText(chkAutoExtractMissing,
                "Automatycznie wypakuj brakujące assety (kompilator.cs, fake_uac.cs, uac.wav) z wbudowanego backupu",
                "Automatically extract missing assets (kompilator.cs, fake_uac.cs, uac.wav) from built-in backup");
            y += Math.Max(26, chkAutoExtractMissing.PreferredSize.Height + 6);

            chkOverwriteOnStart = new CheckBox();
            chkOverwriteOnStart.Text = "Nadpisuj istniejące pliki w folderze przy każdym uruchomieniu (odznaczone = wypakuj tylko brakujące)";
            chkOverwriteOnStart.Location = new Point(10, y);
            chkOverwriteOnStart.AutoSize = true;
            chkOverwriteOnStart.MaximumSize = new Size(innerW, 0);
            chkOverwriteOnStart.Checked = false;
            chkOverwriteOnStart.Font = new Font("Segoe UI", 9.5f);
            content.Controls.Add(chkOverwriteOnStart);
            RegText(chkOverwriteOnStart,
                "Nadpisuj istniejące pliki w folderze przy każdym uruchomieniu (odznaczone = wypakuj tylko brakujące)",
                "Overwrite existing files on every compiler launch (unchecked = extract missing files only)");
            y += Math.Max(26, chkOverwriteOnStart.PreferredSize.Height + 6);

            txtOutputPath = AddFilePicker(content,
                "Plik wyjściowy (domyślnie tworzy folder 'UAC' obok programu):",
                Path.Combine(Path.Combine(FOLDER, "UAC"), "kompilator.exe"),
                "Executable (*.exe)|*.exe", innerW, ref y, true,
                "Output executable (defaults to 'UAC\\kompilator.exe' beside this app):");

            y += 4;
            Label lblAdvCsc = new Label();
            lblAdvCsc.Text = "Zaawansowane — używany kompilator C# (csc.exe):";
            lblAdvCsc.Location = new Point(10, y);
            lblAdvCsc.AutoSize = true;
            lblAdvCsc.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            content.Controls.Add(lblAdvCsc);
            RegText(lblAdvCsc,
                "Zaawansowane — używany kompilator C# (csc.exe):",
                "Advanced — C# compiler engine (csc.exe):");
            y += 20;

            ThemedComboBox cmbSrc = new ThemedComboBox();
            cmbSrc.IsDark = delegate() { return isUiDark; };
            cmbSrc.DropDownStyle = ComboBoxStyle.DropDownList;
            string[] plCscOpts = new string[] {
                "Systemowy z Windows (domyślnie)",
                "Wbudowany w program (wypakuj obok do folderu /kompilator i użyj)"
            };
            string[] enCscOpts = new string[] {
                "Windows system compiler (default)",
                "Built-in compiler (extract to /kompilator folder beside app and use)"
            };
            foreach (string it in plCscOpts) cmbSrc.Items.Add(it);
            cmbSrc.SelectedIndex = 0;
            cmbSrc.Location = new Point(10, y);
            cmbSrc.Size = new Size(innerW, 26);
            cmbSrc.Font = new Font("Segoe UI", 9.5f);
            uiLangUpdaters.Add(delegate(bool enMode)
            {
                int prev = cmbSrc.SelectedIndex;
                string[] arr = enMode ? enCscOpts : plCscOpts;
                for (int i = 0; i < arr.Length && i < cmbSrc.Items.Count; i++)
                    cmbSrc.Items[i] = arr[i];
                if (prev >= 0 && prev < cmbSrc.Items.Count) cmbSrc.SelectedIndex = prev;
            });
            cmbSrc.SelectedIndexChanged += delegate(object s, EventArgs ev)
            {
                if (uiLangSwitching || switchingCompilerCombo) return;
                if (cmbSrc.SelectedIndex == 1)
                    SwitchToBuiltInCompiler(true);
                else
                {
                    CSC = SYS_CSC;
                    if (lblStatus != null)
                    {
                        lblStatus.ForeColor = isUiDark ? Color.FromArgb(170, 170, 170) : Color.Gray;
                        lblStatus.Cursor = Cursors.Default;
                        lblStatus.Text = S("Ustawiono systemowy kompilator Windows (domyślnie).",
                                           "Switched to Windows system compiler (default).");
                    }
                }
            };
            cmbCompilerSource = cmbSrc;
            content.Controls.Add(cmbSrc);
            y += 34;

            // Dźwięki kompilatora (opcjonalne wyciszenie lub własne pliki)
            chkPlayCompilerSounds = new CheckBox();
            chkPlayCompilerSounds.Text = "Odtwarzaj dźwięki sukcesu i błędu po kompilacji";
            chkPlayCompilerSounds.Location = new Point(10, y);
            chkPlayCompilerSounds.AutoSize = true;
            chkPlayCompilerSounds.Checked = true;
            chkPlayCompilerSounds.Font = new Font("Segoe UI", 9.5f);
            content.Controls.Add(chkPlayCompilerSounds);
            RegText(chkPlayCompilerSounds,
                "Odtwarzaj dźwięki sukcesu i błędu po kompilacji",
                "Play compilation success and error sounds");
            y += 26;

            txtCustomSuccessSfx = AddFilePicker(content,
                "Własny dźwięk sukcesu (.mp3/.wav — puste = wbudowany):",
                "", "Audio|*.mp3;*.wav|Wszystkie pliki|*.*", innerW, ref y, false,
                "Custom success sound (.mp3/.wav — empty = built-in):");
            txtCustomFailSfx = AddFilePicker(content,
                "Własny dźwięk błędu (.mp3/.wav — puste = wbudowany):",
                "", "Audio|*.mp3;*.wav|Wszystkie pliki|*.*", innerW, ref y, false,
                "Custom error sound (.mp3/.wav — empty = built-in):");

            // Zarządzanie wbudowanymi assetami w Core Compiler.exe
            y += 4;
            Label lblSelfUpd = new Label();
            lblSelfUpd.Text = "Wbudowane assety w środku Core Compiler.exe (jeden przenośny plik):";
            lblSelfUpd.Location = new Point(10, y);
            lblSelfUpd.AutoSize = true;
            lblSelfUpd.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            content.Controls.Add(lblSelfUpd);
            RegText(lblSelfUpd,
                "Wbudowane assety w środku Core Compiler.exe (jeden przenośny plik):",
                "Embedded backup assets inside Core Compiler.exe (single portable file):");
            y += 22;

            Button btnUpdateEmbeddedAssets = new Button();
            btnUpdateEmbeddedAssets.Text = "Wgraj wybrane pliki do Core Compiler.exe";
            btnUpdateEmbeddedAssets.Location = new Point(10, y);
            btnUpdateEmbeddedAssets.Size = new Size(280, 28);
            btnUpdateEmbeddedAssets.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            btnUpdateEmbeddedAssets.Cursor = Cursors.Hand;
            btnUpdateEmbeddedAssets.Click += delegate(object s, EventArgs ev) { RebuildSelfWithAssets(false); };
            RegText(btnUpdateEmbeddedAssets, "Wgraj wybrane pliki do Core Compiler.exe", "Save selected files into Core Compiler.exe");
            content.Controls.Add(btnUpdateEmbeddedAssets);

            Button btnRestoreOriginalAssets = new Button();
            btnRestoreOriginalAssets.Text = "Przywróć oryginalne assety";
            btnRestoreOriginalAssets.Location = new Point(298, y);
            btnRestoreOriginalAssets.Size = new Size(240, 28);
            btnRestoreOriginalAssets.Font = new Font("Segoe UI", 8.8f);
            btnRestoreOriginalAssets.Cursor = Cursors.Hand;
            btnRestoreOriginalAssets.Click += delegate(object s, EventArgs ev) { RebuildSelfWithAssets(true); };
            RegText(btnRestoreOriginalAssets, "Przywróć oryginalne assety", "Restore original embedded assets");
            content.Controls.Add(btnRestoreOriginalAssets);
            y += 36;

            Button btnCfgTool = new Button();
            btnCfgTool.Text = "Opcjonalna konfiguracja (.cfg)...";
            btnCfgTool.Location = new Point(10, y);
            btnCfgTool.Size = new Size(260, 26);
            btnCfgTool.Font = new Font("Segoe UI", 8.5f);
            btnCfgTool.Cursor = Cursors.Hand;
            btnCfgTool.Click += delegate(object s, EventArgs ev) { ShowConfigManagerDialog(); };
            RegText(btnCfgTool, "Opcjonalna konfiguracja (.cfg)...", "Optional config file (.cfg)...");
            content.Controls.Add(btnCfgTool);
            y += 34;

            content.Height = y + 10;

            int btnY = 86 + 462 + 12;
            btnCompile = new Button();
            btnCompile.Text = "KOMPILUJ";
            btnCompile.Location = new Point(10, btnY);
            btnCompile.Size = new Size(620, 46);
            btnCompile.Font = new Font("Segoe UI", 12, FontStyle.Bold);
            btnCompile.BackColor = Color.FromArgb(0, 103, 192);
            btnCompile.ForeColor = Color.White;
            btnCompile.FlatStyle = FlatStyle.Flat;
            btnCompile.FlatAppearance.BorderSize = 0;
            btnCompile.Cursor = Cursors.Hand;
            btnCompile.Click += new EventHandler(OnCompileMaster);
            RegText(btnCompile, "KOMPILUJ", "COMPILE");
            f.Controls.Add(btnCompile);

            lblStatus = new Label();
            lblStatus.Text = "Gotowy do zbudowania przenośnego kompilatora.";
            lblStatus.Location = new Point(10, btnY + 54);
            lblStatus.Size = new Size(340, 42);
            lblStatus.ForeColor = Color.Gray;
            lblStatus.Tag = "status";
            lblStatus.Font = new Font("Segoe UI", 9);
            lblStatus.Click += delegate(object s, EventArgs ev)
            {
                if (!string.IsNullOrEmpty(lastErrorReport))
                {
                    if (ShowFullErrorDialog(lastErrorSummary, lastErrorReport))
                        OnCompileMaster(btnCompile, EventArgs.Empty);
                }
            };
            uiLangUpdaters.Add(delegate(bool enMode)
            {
                if (lblStatus.Text == "Gotowy do zbudowania przenośnego kompilatora." || lblStatus.Text == "Ready to build the portable compiler.")
                    lblStatus.Text = enMode ? "Ready to build the portable compiler." : "Gotowy do zbudowania przenośnego kompilatora.";
            });
            f.Controls.Add(lblStatus);

            btnRunBuiltCompiler = new Button();
            btnRunBuiltCompiler.Text = "Uruchom";
            btnRunBuiltCompiler.Location = new Point(356, btnY + 56);
            btnRunBuiltCompiler.Size = new Size(82, 26);
            btnRunBuiltCompiler.Font = new Font("Segoe UI", 8.3f, FontStyle.Bold);
            btnRunBuiltCompiler.Enabled = false;
            btnRunBuiltCompiler.Cursor = Cursors.Hand;
            btnRunBuiltCompiler.Click += delegate(object s, EventArgs ev)
            {
                try
                {
                    if (!string.IsNullOrEmpty(lastBuiltCompilerPath) && File.Exists(lastBuiltCompilerPath))
                        Process.Start(new ProcessStartInfo(lastBuiltCompilerPath) { WorkingDirectory = Path.GetDirectoryName(lastBuiltCompilerPath) });
                } catch { }
            };
            RegText(btnRunBuiltCompiler, "Uruchom", "Run");
            f.Controls.Add(btnRunBuiltCompiler);

            btnOpenUacFolder = new Button();
            btnOpenUacFolder.Text = "Folder";
            btnOpenUacFolder.Location = new Point(442, btnY + 56);
            btnOpenUacFolder.Size = new Size(80, 26);
            btnOpenUacFolder.Font = new Font("Segoe UI", 8.3f);
            btnOpenUacFolder.Cursor = Cursors.Hand;
            btnOpenUacFolder.Click += delegate(object s, EventArgs ev)
            {
                try
                {
                    string targetDir = (!string.IsNullOrEmpty(lastBuiltCompilerPath) && File.Exists(lastBuiltCompilerPath))
                        ? Path.GetDirectoryName(lastBuiltCompilerPath)
                        : Path.GetDirectoryName(txtOutputPath.Text.Trim());
                    if (!Directory.Exists(targetDir)) targetDir = FOLDER;
                    if (Directory.Exists(targetDir))
                        Process.Start("explorer.exe", targetDir);
                } catch { }
            };
            RegText(btnOpenUacFolder, "Folder", "Folder");
            f.Controls.Add(btnOpenUacFolder);

            // Mało widoczny, ukryty małą czcionką przycisk awaryjnego wypakowania wbudowanego backupu
            Button btnExtractBackup = new Button();
            btnExtractRef = btnExtractBackup;
            btnExtractBackup.Text = "Wypakuj assety";
            btnExtractBackup.Location = new Point(526, btnY + 56);
            btnExtractBackup.Size = new Size(104, 22);
            btnExtractBackup.Font = new Font("Segoe UI", 7.8f);
            btnExtractBackup.ForeColor = Color.FromArgb(182, 182, 182);
            btnExtractBackup.BackColor = Color.White;
            btnExtractBackup.FlatStyle = FlatStyle.Flat;
            btnExtractBackup.FlatAppearance.BorderSize = 0;
            btnExtractBackup.FlatAppearance.MouseOverBackColor = Color.FromArgb(248, 248, 248);
            btnExtractBackup.TextAlign = ContentAlignment.MiddleRight;
            btnExtractBackup.Cursor = Cursors.Hand;
            btnExtractBackup.MouseEnter += delegate(object s, EventArgs ev) { btnExtractBackup.ForeColor = isUiDark ? Color.FromArgb(180, 180, 180) : Color.FromArgb(110, 110, 110); };
            btnExtractBackup.MouseLeave += delegate(object s, EventArgs ev) { btnExtractBackup.ForeColor = isUiDark ? Color.FromArgb(95, 95, 95) : Color.FromArgb(182, 182, 182); };
            btnExtractBackup.Click += new EventHandler(OnExtractBackupAssets);
            RegText(btnExtractBackup, "Wypakuj assety", "Extract assets");
            f.Controls.Add(btnExtractBackup);

            isUiDark = DetectWindowsDarkTheme();
            ApplyUiTheme(isUiDark);

            Application.Run(f);
        }
        catch (Exception ex)
        {
            try { MessageBox.Show("Błąd: " + ex.Message, "Core Compiler", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
        }
    }

    static TextBox AddFilePicker(Control parent, string label, string defaultVal, string filter, int W, ref int y, bool saveDialog, string enLabel)
    {
        Label l = new Label();
        l.Text = label;
        l.Location = new Point(10, y);
        l.AutoSize = true;
        l.MaximumSize = new Size(W, 0);
        l.Font = new Font("Segoe UI", 9);
        parent.Controls.Add(l);
        if (enLabel != null) RegText(l, label, enLabel);
        y += Math.Max(18, l.PreferredHeight) + 2;

        TextBox tb = new TextBox();
        tb.Text = defaultVal;
        tb.Location = new Point(10, y);
        tb.Size = new Size(W - 108, 26);
        tb.Font = new Font("Segoe UI", 9.5f);
        parent.Controls.Add(WrapBordered(tb, new Padding(6, 4, 6, 3)));

        Button b = new Button();
        b.Text = "Wybierz...";
        b.Location = new Point(10 + W - 102, y - 1);
        b.Size = new Size(102, 28);
        RegText(b, "Wybierz...", "Browse...");
        b.Click += delegate(object s, EventArgs ev)
        {
            try
            {
                if (saveDialog)
                {
                    SaveFileDialog sfd = new SaveFileDialog();
                    sfd.Filter = filter;
                    try
                    {
                        string dir = Path.GetDirectoryName(tb.Text);
                        if (!string.IsNullOrEmpty(dir)) sfd.InitialDirectory = dir;
                    } catch { }
                    sfd.FileName = string.IsNullOrEmpty(tb.Text) ? "kompilator.exe" : Path.GetFileName(tb.Text);
                    if (sfd.ShowDialog() == DialogResult.OK) tb.Text = sfd.FileName;
                }
                else
                {
                    OpenFileDialog ofd = new OpenFileDialog();
                    ofd.Filter = filter;
                    if (ofd.ShowDialog() == DialogResult.OK) tb.Text = ofd.FileName;
                }
            } catch { }
        };
        parent.Controls.Add(b);
        y += 34;
        return tb;
    }

    static void OnCompileMaster(object sender, EventArgs e)
    {
        btnCompile.Enabled = false;
        lblStatus.ForeColor = Color.Gray;
        lblStatus.Text = S("Przygotowanie pakietu...", "Preparing bundle...");
        Application.DoEvents();

        string tmpCs = null;
        string exeIconTmp = null;
        string tmpManifest = null;
        List<string> tmpBuiltInCscFiles = new List<string>();
        string diagCompilerCs = "";
        string diagFakeUacCs = "";
        string diagOutPath = "";
        string diagArgs = "";
        bool diagCscRan = false;
        int diagExitCode = 0;
        string diagStdout = "";
        string diagStderr = "";
        bool retryBuiltInAfter = false;
        lastErrorReport = null;
        lastErrorSummary = null;
        lblStatus.Cursor = Cursors.Default;
        try
        {
            if (!EnsureCscCompiler())
            {
                lblStatus.ForeColor = isUiDark ? Color.FromArgb(255, 110, 110) : Color.FromArgb(200, 0, 0);
                lblStatus.Text = S(
                    "Anulowano — nie wskazano kompilatora Microsoft csc.exe (.NET Framework v4.0.30319).",
                    "Cancelled — Microsoft csc.exe compiler (.NET Framework v4.0.30319) was not provided.");
                return;
            }

            if (chkAutoExtractMissing != null && chkAutoExtractMissing.Checked)
            {
                string c1 = txtCompilerCs.Text.Trim();
                string c2 = txtFakeUacCs.Text.Trim();
                string c3 = txtUacWav.Text.Trim();
                bool needExtract =
                    string.IsNullOrEmpty(c1) || !File.Exists(c1) ||
                    string.IsNullOrEmpty(c2) || !File.Exists(c2) ||
                    (!string.IsNullOrEmpty(c3) && !File.Exists(c3)) ||
                    !File.Exists(Path.Combine(FOLDER, "kompilator.cs")) ||
                    !File.Exists(Path.Combine(FOLDER, "fake_uac.cs")) ||
                    !File.Exists(Path.Combine(FOLDER, "uac.wav"));
                if (needExtract)
                {
                    int autoExt = 0, autoSkip = 0;
                    ExtractBackupAssetsSafe(out autoExt, out autoSkip);
                    string defK = Path.Combine(FOLDER, "kompilator.cs");
                    string defF = Path.Combine(FOLDER, "fake_uac.cs");
                    string defW = Path.Combine(FOLDER, "uac.wav");
                    if ((string.IsNullOrEmpty(c1) || !File.Exists(c1)) && File.Exists(defK))
                        txtCompilerCs.Text = defK;
                    if ((string.IsNullOrEmpty(c2) || !File.Exists(c2)) && File.Exists(defF))
                        txtFakeUacCs.Text = defF;
                    if (string.IsNullOrEmpty(c3) && File.Exists(defW))
                        txtUacWav.Text = defW;
                }
            }

            string compilerCs = txtCompilerCs.Text.Trim();
            diagCompilerCs = compilerCs;
            if (string.IsNullOrEmpty(compilerCs) || !File.Exists(compilerCs))
                throw new Exception(S("Nie znaleziono pliku kompilator.cs:\n" + compilerCs, "kompilator.cs not found:\n" + compilerCs));

            string fakeUacCs = txtFakeUacCs.Text.Trim();
            diagFakeUacCs = fakeUacCs;
            if (string.IsNullOrEmpty(fakeUacCs) || !File.Exists(fakeUacCs))
                throw new Exception(S("Nie znaleziono pliku fake_uac.cs:\n" + fakeUacCs, "fake_uac.cs not found:\n" + fakeUacCs));

            string wavPath = txtUacWav.Text.Trim();
            if (!string.IsNullOrEmpty(wavPath) && !File.Exists(wavPath))
                throw new Exception(S("Podany plik dźwiękowy nie istnieje:\n" + wavPath, "Specified audio file does not exist:\n" + wavPath));

            string outRaw = txtOutputPath.Text.Trim();
            if (string.IsNullOrEmpty(outRaw)) outRaw = Path.Combine("UAC", "kompilator.exe");
            if (!outRaw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) outRaw += ".exe";
            string outPath = Path.IsPathRooted(outRaw) ? outRaw : Path.Combine(FOLDER, outRaw);

            string outDir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
                Directory.CreateDirectory(outDir);

            string selfExe = Application.ExecutablePath;
            if (string.Equals(Path.GetFullPath(outPath), Path.GetFullPath(selfExe), StringComparison.OrdinalIgnoreCase))
                throw new Exception(S("Nie można nadpisać samego programu 'Core Compiler.exe'. Wybierz inną nazwę.", "Cannot overwrite 'Core Compiler.exe' itself. Pick another output name."));

            // Wczytaj kompilator.cs i ustaw flagę OVERWRITE_EMBEDDED_ON_START
            string code = File.ReadAllText(compilerCs, Encoding.UTF8);
            code = ReplaceAssignment(code, "OVERWRITE_EMBEDDED_ON_START",
                chkOverwriteOnStart.Checked ? "true" : "false");

            tmpCs = Path.Combine(Path.GetTempPath(), "master_kompilator_" + DateTime.Now.Ticks + ".cs");
            File.WriteAllText(tmpCs, code, new UTF8Encoding(false));

            StringBuilder args = new StringBuilder();
            args.Append("/nologo /target:winexe ");
            args.Append("/r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll ");

            // Osadź pliki z prefiksem embedded_asset__ (wykrywa je ExtractEmbeddedProjectFiles() w kompilator.cs)
            HashSet<string> addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string uacName = Path.GetFileName(fakeUacCs);
            addedNames.Add(uacName);
            args.Append("/resource:\"" + fakeUacCs + "\",embedded_asset__" + uacName + " ");

            if (!string.IsNullOrEmpty(wavPath))
            {
                string wName = Path.GetFileName(wavPath);
                if (addedNames.Add(wName))
                    args.Append("/resource:\"" + wavPath + "\",embedded_asset__" + wName + " ");
            }

            foreach (object item in lstExtraAssets.Items)
            {
                string assetPath = (item != null ? item.ToString().Trim() : "");
                if (string.IsNullOrEmpty(assetPath)) continue;
                if (!File.Exists(assetPath))
                    throw new Exception(S("Brak dodatkowego assetu:\n" + assetPath, "Missing additional asset:\n" + assetPath));
                string aName = Path.GetFileName(assetPath);
                if (!addedNames.Add(aName))
                    throw new Exception(S("Duplikat nazwy assetu: " + aName, "Duplicate asset filename: " + aName));
                args.Append("/resource:\"" + assetPath + "\",embedded_asset__" + aName + " ");
            }

            // Osadź wbudowany kompilator (builtin_csc_gz__*) oraz dźwięki (compiler_sfx__*)
            try
            {
                string customOkSfx = (txtCustomSuccessSfx != null) ? txtCustomSuccessSfx.Text.Trim() : "";
                string customFailSfx = (txtCustomFailSfx != null) ? txtCustomFailSfx.Text.Trim() : "";
                Assembly selfAsm = Assembly.GetExecutingAssembly();
                const string cscPref = "builtin_csc_gz__";
                int biIdx = 0;
                foreach (string rn in selfAsm.GetManifestResourceNames())
                {
                    if (!rn.StartsWith(cscPref, StringComparison.OrdinalIgnoreCase)
                        && !rn.StartsWith("compiler_sfx__", StringComparison.OrdinalIgnoreCase)) continue;
                    if (rn.Equals("compiler_sfx__success.mp3", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(customOkSfx) && File.Exists(customOkSfx))
                    {
                        args.Append("/resource:\"" + customOkSfx + "\"," + rn + " ");
                        continue;
                    }
                    if (rn.Equals("compiler_sfx__fail.mp3", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(customFailSfx) && File.Exists(customFailSfx))
                    {
                        args.Append("/resource:\"" + customFailSfx + "\"," + rn + " ");
                        continue;
                    }
                    string gzTmp = Path.Combine(Path.GetTempPath(), "uac_bcsc_" + Guid.NewGuid().ToString("N").Substring(0, 8) + "_" + (biIdx++) + ".gz");
                    using (Stream rs = selfAsm.GetManifestResourceStream(rn))
                    {
                        if (rs == null) continue;
                        using (FileStream fs = new FileStream(gzTmp, FileMode.Create, FileAccess.Write))
                        {
                            byte[] buf = new byte[65536];
                            int n;
                            while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                                fs.Write(buf, 0, n);
                        }
                    }
                    tmpBuiltInCscFiles.Add(gzTmp);
                    args.Append("/resource:\"" + gzTmp + "\"," + rn + " ");
                }
            } catch { }

            string icoIn = txtCompilerIcon.Text.Trim();
            if (!string.IsNullOrEmpty(icoIn))
            {
                if (!File.Exists(icoIn))
                    throw new Exception(S("Plik ikony nie istnieje:\n" + icoIn, "Icon file does not exist:\n" + icoIn));
                exeIconTmp = ReencodeIcon(icoIn);
                args.Append("/win32icon:\"" + exeIconTmp + "\" ");
            }
            else
            {
                try
                {
                    Assembly selfAsm = Assembly.GetExecutingAssembly();
                    using (Stream rs = selfAsm.GetManifestResourceStream("core_default_uac_compiler.ico"))
                    {
                        if (rs != null)
                        {
                            exeIconTmp = Path.Combine(Path.GetTempPath(), "uac_defico_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".ico");
                            using (FileStream fs = new FileStream(exeIconTmp, FileMode.Create, FileAccess.Write))
                            {
                                byte[] buf = new byte[16384];
                                int n;
                                while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                                    fs.Write(buf, 0, n);
                            }
                            args.Append("/win32icon:\"" + exeIconTmp + "\" ");
                        }
                    }
                } catch { }
            }
            try
            {
                tmpManifest = WriteGdiScalingManifest();
                args.Append("/win32manifest:\"" + tmpManifest + "\" ");
            } catch { }

            args.Append("/out:\"" + outPath + "\" ");
            args.Append("\"" + tmpCs + "\"");
            diagOutPath = outPath;
            diagArgs = args.ToString();

            lblStatus.Text = S("Kompilacja przenośnego kompilatora...", "Building portable compiler...");
            Application.DoEvents();

            ProcessStartInfo psi = new ProcessStartInfo(CSC, diagArgs);
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            StringBuilder outSb = new StringBuilder();
            StringBuilder errSb = new StringBuilder();
            int exitCode = 0;
            using (Process p = new Process())
            {
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object ps, DataReceivedEventArgs de) { if (de.Data != null) outSb.AppendLine(de.Data); };
                p.ErrorDataReceived  += delegate(object ps, DataReceivedEventArgs de) { if (de.Data != null) errSb.AppendLine(de.Data); };
                p.Start();
                diagCscRan = true;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                exitCode = p.ExitCode;
            }
            string stdout = outSb.ToString();
            string stderr = errSb.ToString();
            diagStdout = stdout;
            diagStderr = stderr;
            diagExitCode = exitCode;

            if (exitCode != 0)
            {
                string fullOut = (stdout + "\r\n" + stderr).Trim();
                throw new Exception(S(
                    "Kompilator csc.exe zwrócił błąd (kod wyjścia " + exitCode + ")." + (string.IsNullOrEmpty(fullOut) ? "" : ("\n" + fullOut)),
                    "Compiler csc.exe failed (exit code " + exitCode + ")." + (string.IsNullOrEmpty(fullOut) ? "" : ("\n" + fullOut))));
            }

            lblStatus.ForeColor = isUiDark ? Color.FromArgb(100, 220, 120) : Color.FromArgb(0, 128, 0);
            lblStatus.Text = S(
                "GOTOWE! Przenośny '" + Path.GetFileName(outPath) + "' zapisany w:\n" + Path.GetDirectoryName(outPath),
                "DONE! Portable '" + Path.GetFileName(outPath) + "' saved in:\n" + Path.GetDirectoryName(outPath));
            lastBuiltCompilerPath = outPath;
            try { if (btnRunBuiltCompiler != null) btnRunBuiltCompiler.Enabled = File.Exists(outPath); } catch { }
            PlayCompilerStatusSound(true);
        }
        catch (Exception ex)
        {
            string firstLine = (ex.Message ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
            lastErrorSummary = firstLine;
            lastErrorReport = BuildFullErrorReport(ex, diagCompilerCs, diagFakeUacCs, diagOutPath, diagArgs, diagCscRan, diagExitCode, diagStdout, diagStderr);
            lblStatus.ForeColor = isUiDark ? Color.FromArgb(255, 110, 110) : Color.FromArgb(200, 0, 0);
            lblStatus.Cursor = Cursors.Hand;
            lblStatus.Text = S(
                "BŁĄD: " + firstLine + "\n(Kliknij tutaj, aby otworzyć pełny raport błędu)",
                "ERROR: " + firstLine + "\n(Click here to reopen full error report)");
            PlayCompilerStatusSound(false);
            if (!SUPPRESS_ERROR_DIALOG)
            {
                bool wantBuiltIn = ShowFullErrorDialog(lastErrorSummary, lastErrorReport);
                if (wantBuiltIn && !isRetryingBuiltIn)
                    retryBuiltInAfter = true;
            }
        }
        finally
        {
            if (tmpCs != null) try { File.Delete(tmpCs); } catch { }
            if (exeIconTmp != null) try { File.Delete(exeIconTmp); } catch { }
            if (tmpManifest != null) try { File.Delete(tmpManifest); } catch { }
            foreach (string tf in tmpBuiltInCscFiles)
                try { File.Delete(tf); } catch { }
            try { btnCompile.Enabled = true; } catch { }
        }

        if (retryBuiltInAfter)
        {
            isRetryingBuiltIn = true;
            try { OnCompileMaster(sender, e); }
            finally { isRetryingBuiltIn = false; }
        }
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, StringBuilder buffer, int bufferSize, IntPtr hwndCallback);

    static void PlayCompilerStatusSound(bool success)
    {
        try
        {
            if (chkPlayCompilerSounds != null && !chkPlayCompilerSounds.Checked) return;

            string customPath = success
                ? ((txtCustomSuccessSfx != null) ? txtCustomSuccessSfx.Text.Trim() : "")
                : ((txtCustomFailSfx != null) ? txtCustomFailSfx.Text.Trim() : "");

            byte[] audioBytes = null;
            string ext = ".mp3";
            if (!string.IsNullOrEmpty(customPath) && File.Exists(customPath))
            {
                audioBytes = File.ReadAllBytes(customPath);
                ext = Path.GetExtension(customPath);
                if (string.IsNullOrEmpty(ext)) ext = ".mp3";
            }
            else
            {
                string resName = success ? "compiler_sfx__success.mp3" : "compiler_sfx__fail.mp3";
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream rs = asm.GetManifestResourceStream(resName))
                {
                    if (rs == null) return;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buf = new byte[16384];
                        int n;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                            ms.Write(buf, 0, n);
                        audioBytes = ms.ToArray();
                    }
                }
            }
            if (audioBytes == null || audioBytes.Length == 0) return;

            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                string tmpAudio = null;
                string alias = "uac_sfx_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                try
                {
                    tmpAudio = Path.Combine(Path.GetTempPath(), alias + ext);
                    File.WriteAllBytes(tmpAudio, audioBytes);
                    string mciType = ext.Equals(".wav", StringComparison.OrdinalIgnoreCase) ? "waveaudio" : "mpegvideo";
                    int rcOpen = mciSendString("open \"" + tmpAudio + "\" type " + mciType + " alias " + alias, null, 0, IntPtr.Zero);
                    if (rcOpen == 0)
                    {
                        if (!success && mciType == "mpegvideo")
                            mciSendString("setaudio " + alias + " volume to 400", null, 0, IntPtr.Zero);
                        mciSendString("play " + alias + " wait", null, 0, IntPtr.Zero);
                    }
                }
                catch { }
                finally
                {
                    try { mciSendString("close " + alias, null, 0, IntPtr.Zero); } catch { }
                    if (tmpAudio != null) try { File.Delete(tmpAudio); } catch { }
                }
            });
            try { th.SetApartmentState(System.Threading.ApartmentState.STA); } catch { }
            th.IsBackground = true;
            th.Start();
        }
        catch { }
    }

    static string GetCoreConfigPath()
    {
        return Path.Combine(FOLDER, "Core Compiler.cfg");
    }

    static void SaveCoreConfig(string targetPath = null)
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            if (txtCompilerCs != null)        sb.AppendLine("COMPILER_CS=" + txtCompilerCs.Text);
            if (txtFakeUacCs != null)         sb.AppendLine("FAKE_UAC_CS=" + txtFakeUacCs.Text);
            if (txtUacWav != null)            sb.AppendLine("UAC_WAV=" + txtUacWav.Text);
            if (txtCompilerIcon != null)      sb.AppendLine("COMPILER_ICON=" + txtCompilerIcon.Text);
            if (txtOutputPath != null)        sb.AppendLine("OUTPUT_PATH=" + txtOutputPath.Text);
            if (chkAutoExtractMissing != null) sb.AppendLine("AUTO_EXTRACT=" + (chkAutoExtractMissing.Checked ? "1" : "0"));
            if (chkOverwriteOnStart != null)  sb.AppendLine("OVERWRITE_START=" + (chkOverwriteOnStart.Checked ? "1" : "0"));
            if (cmbCompilerSource != null)    sb.AppendLine("COMPILER_SRC=" + cmbCompilerSource.SelectedIndex);
            if (chkPlayCompilerSounds != null) sb.AppendLine("PLAY_SOUNDS=" + (chkPlayCompilerSounds.Checked ? "1" : "0"));
            if (txtCustomSuccessSfx != null)  sb.AppendLine("CUSTOM_OK_SFX=" + txtCustomSuccessSfx.Text);
            if (txtCustomFailSfx != null)     sb.AppendLine("CUSTOM_FAIL_SFX=" + txtCustomFailSfx.Text);
            if (lstExtraAssets != null)
            {
                for (int i = 0; i < lstExtraAssets.Items.Count; i++)
                    sb.AppendLine("EXTRA=" + lstExtraAssets.Items[i].ToString());
            }
            string dest = string.IsNullOrEmpty(targetPath) ? GetCoreConfigPath() : targetPath;
            File.WriteAllText(dest, sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    static void LoadCoreConfig(string sourcePath = null)
    {
        try
        {
            string cfgPath = string.IsNullOrEmpty(sourcePath) ? GetCoreConfigPath() : sourcePath;
            if (!File.Exists(cfgPath)) return;
            string[] lines = File.ReadAllLines(cfgPath, Encoding.UTF8);
            bool clearedExtra = false;
            foreach (string raw in lines)
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq).Trim();
                string v = raw.Substring(eq + 1);
                if (k == "COMPILER_CS" && txtCompilerCs != null && !string.IsNullOrEmpty(v)) txtCompilerCs.Text = v;
                else if (k == "FAKE_UAC_CS" && txtFakeUacCs != null && !string.IsNullOrEmpty(v)) txtFakeUacCs.Text = v;
                else if (k == "UAC_WAV" && txtUacWav != null && !string.IsNullOrEmpty(v)) txtUacWav.Text = v;
                else if (k == "COMPILER_ICON" && txtCompilerIcon != null) txtCompilerIcon.Text = v;
                else if (k == "OUTPUT_PATH" && txtOutputPath != null && !string.IsNullOrEmpty(v)) txtOutputPath.Text = v;
                else if (k == "AUTO_EXTRACT" && chkAutoExtractMissing != null) chkAutoExtractMissing.Checked = (v == "1");
                else if (k == "OVERWRITE_START" && chkOverwriteOnStart != null) chkOverwriteOnStart.Checked = (v == "1");
                else if (k == "COMPILER_SRC" && cmbCompilerSource != null)
                {
                    int idx;
                    if (int.TryParse(v, out idx) && idx >= 0 && idx < cmbCompilerSource.Items.Count)
                        cmbCompilerSource.SelectedIndex = idx;
                }
                else if (k == "PLAY_SOUNDS" && chkPlayCompilerSounds != null) chkPlayCompilerSounds.Checked = (v != "0");
                else if (k == "CUSTOM_OK_SFX" && txtCustomSuccessSfx != null) txtCustomSuccessSfx.Text = v;
                else if (k == "CUSTOM_FAIL_SFX" && txtCustomFailSfx != null) txtCustomFailSfx.Text = v;
                else if (k == "EXTRA" && lstExtraAssets != null && !string.IsNullOrEmpty(v))
                {
                    if (!clearedExtra) { lstExtraAssets.Items.Clear(); clearedExtra = true; }
                    lstExtraAssets.Items.Add(v);
                }
            }
        }
        catch { }
    }

    static void ShowConfigManagerDialog()
    {
        try
        {
            Form dlg = new Form();
            dlg.Text = S("Opcjonalna konfiguracja (.cfg)", "Optional configuration (.cfg)");
            dlg.Size = new Size(560, 390);
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.Font = new Font("Segoe UI", 9f);
            Color bg = isUiDark ? Color.FromArgb(30, 30, 34) : Color.FromArgb(245, 245, 248);
            Color fg = isUiDark ? Color.FromArgb(235, 235, 240) : Color.FromArgb(25, 25, 30);
            Color inpBg = isUiDark ? Color.FromArgb(44, 44, 50) : Color.White;
            dlg.BackColor = bg;
            dlg.ForeColor = fg;

            Label info = new Label();
            info.Text = S(
                "Core Compiler nie tworzy ani nie wczytuje Core Compiler.cfg automatycznie.\r\nTutaj możesz ręcznie podać ścieżki i utworzyć lub wczytać własny plik .cfg:",
                "Core Compiler does not create or load Core Compiler.cfg automatically.\r\nHere you can manually specify paths and create or load a custom .cfg file:");
            info.Location = new Point(14, 12);
            info.Size = new Size(520, 36);
            info.ForeColor = fg;
            dlg.Controls.Add(info);

            int cy = 54;
            Func<string, string, TextBox> addRow = delegate(string label, string val)
            {
                Label l = new Label();
                l.Text = label;
                l.Location = new Point(14, cy + 3);
                l.Size = new Size(135, 20);
                l.ForeColor = fg;
                dlg.Controls.Add(l);
                TextBox tb = new TextBox();
                tb.Text = val ?? "";
                tb.Location = new Point(152, cy);
                tb.Size = new Size(376, 23);
                tb.BackColor = inpBg;
                tb.ForeColor = fg;
                tb.BorderStyle = BorderStyle.FixedSingle;
                dlg.Controls.Add(tb);
                cy += 30;
                return tb;
            };

            TextBox cComp = addRow("kompilator.cs:", txtCompilerCs != null ? txtCompilerCs.Text : "");
            TextBox cUac  = addRow("fake_uac.cs:", txtFakeUacCs != null ? txtFakeUacCs.Text : "");
            TextBox cWav  = addRow("uac.wav:", txtUacWav != null ? txtUacWav.Text : "");
            TextBox cIcon = addRow(S("Ikona (.ico):", "Icon (.ico):"), txtCompilerIcon != null ? txtCompilerIcon.Text : "");
            TextBox cOut  = addRow(S("Wyjście (.exe):", "Output (.exe):"), txtOutputPath != null ? txtOutputPath.Text : "");

            CheckBox chkApply = new CheckBox();
            chkApply.Text = S("Zastosuj wpisane ścieżki w bieżącym oknie kompilatora", "Apply these paths to the current compiler window");
            chkApply.Checked = true;
            chkApply.Location = new Point(14, cy + 4);
            chkApply.Size = new Size(500, 22);
            chkApply.ForeColor = fg;
            dlg.Controls.Add(chkApply);
            cy += 34;

            Action applyToMain = delegate
            {
                if (txtCompilerCs != null) txtCompilerCs.Text = cComp.Text.Trim();
                if (txtFakeUacCs != null)  txtFakeUacCs.Text = cUac.Text.Trim();
                if (txtUacWav != null)     txtUacWav.Text = cWav.Text.Trim();
                if (txtCompilerIcon != null) txtCompilerIcon.Text = cIcon.Text.Trim();
                if (txtOutputPath != null) txtOutputPath.Text = cOut.Text.Trim();
            };

            Button btnSaveCfg = new Button();
            btnSaveCfg.Text = S("Utwórz / Zapisz .cfg...", "Create / Save .cfg...");
            btnSaveCfg.Location = new Point(14, cy + 6);
            btnSaveCfg.Size = new Size(175, 30);
            btnSaveCfg.BackColor = Color.FromArgb(0, 103, 192);
            btnSaveCfg.ForeColor = Color.White;
            btnSaveCfg.FlatStyle = FlatStyle.Flat;
            btnSaveCfg.FlatAppearance.BorderSize = 0;
            btnSaveCfg.Click += delegate
            {
                if (chkApply.Checked) applyToMain();
                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Filter = "Config (*.cfg)|*.cfg|All files (*.*)|*.*";
                    sfd.InitialDirectory = FOLDER;
                    sfd.FileName = "Core Compiler.cfg";
                    if (sfd.ShowDialog(dlg) == DialogResult.OK)
                    {
                        if (!chkApply.Checked)
                        {
                            StringBuilder sb = new StringBuilder();
                            sb.AppendLine("COMPILER_CS=" + cComp.Text.Trim());
                            sb.AppendLine("FAKE_UAC_CS=" + cUac.Text.Trim());
                            sb.AppendLine("UAC_WAV=" + cWav.Text.Trim());
                            sb.AppendLine("COMPILER_ICON=" + cIcon.Text.Trim());
                            sb.AppendLine("OUTPUT_PATH=" + cOut.Text.Trim());
                            File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
                        }
                        else
                        {
                            SaveCoreConfig(sfd.FileName);
                        }
                        MessageBox.Show(S("Zapisano plik konfiguracji:\n", "Saved config file:\n") + sfd.FileName, "Core Compiler", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            };
            dlg.Controls.Add(btnSaveCfg);

            Button btnLoadCfg = new Button();
            btnLoadCfg.Text = S("Wczytaj .cfg...", "Load .cfg...");
            btnLoadCfg.Location = new Point(198, cy + 6);
            btnLoadCfg.Size = new Size(140, 30);
            btnLoadCfg.FlatStyle = FlatStyle.Flat;
            btnLoadCfg.BackColor = isUiDark ? Color.FromArgb(52, 52, 60) : Color.FromArgb(228, 228, 234);
            btnLoadCfg.ForeColor = fg;
            btnLoadCfg.Click += delegate
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Filter = "Config (*.cfg)|*.cfg|All files (*.*)|*.*";
                    ofd.InitialDirectory = FOLDER;
                    if (ofd.ShowDialog(dlg) == DialogResult.OK)
                    {
                        LoadCoreConfig(ofd.FileName);
                        if (txtCompilerCs != null) cComp.Text = txtCompilerCs.Text;
                        if (txtFakeUacCs != null)  cUac.Text = txtFakeUacCs.Text;
                        if (txtUacWav != null)     cWav.Text = txtUacWav.Text;
                        if (txtCompilerIcon != null) cIcon.Text = txtCompilerIcon.Text;
                        if (txtOutputPath != null) cOut.Text = txtOutputPath.Text;
                    }
                }
            };
            dlg.Controls.Add(btnLoadCfg);

            Button btnClose = new Button();
            btnClose.Text = S("Zamknij", "Close");
            btnClose.Location = new Point(428, cy + 6);
            btnClose.Size = new Size(100, 30);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.BackColor = isUiDark ? Color.FromArgb(52, 52, 60) : Color.FromArgb(228, 228, 234);
            btnClose.ForeColor = fg;
            btnClose.Click += delegate
            {
                if (chkApply.Checked) applyToMain();
                dlg.Close();
            };
            dlg.Controls.Add(btnClose);

            dlg.ShowDialog(mainFormRef);
        }
        catch { }
    }

    static void RebuildSelfWithAssets(bool restoreOriginal)
    {
        List<string> tmpFiles = new List<string>();
        try
        {
            string msg = restoreOriginal
                ? S("Przywrócić oryginalne wbudowane assety (kompilator.cs, fake_uac.cs, uac.wav) wewnątrz Core Compiler.exe?\r\nProgram zostanie przebudowany i uruchomiony ponownie.",
                    "Restore original embedded assets (kompilator.cs, fake_uac.cs, uac.wav) inside Core Compiler.exe?\r\nThe app will rebuild and restart itself.")
                : S("Zapisać aktualnie wybrane pliki (kompilator.cs, fake_uac.cs, uac.wav) do środka Core Compiler.exe jako nowy backup?\r\nOryginalne pliki nadal pozostaną zachowane do późniejszego przywrócenia. Program uruchomi się ponownie.",
                    "Save currently selected files (kompilator.cs, fake_uac.cs, uac.wav) inside Core Compiler.exe as the active backup?\r\nOriginal files remain preserved for future restore. The app will restart.");
            if (MessageBox.Show(msg, "Core Compiler", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            if (!EnsureCscCompiler()) return;
            string cscExe = CSC;
            Assembly selfAsm = Assembly.GetExecutingAssembly();
            string selfExePath = Application.ExecutablePath;

            // Zapisz źródło Core Compiler.cs do pliku tymczasowego
            string selfCsTmp = Path.Combine(Path.GetTempPath(), "uac_core_self_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".cs");
            tmpFiles.Add(selfCsTmp);
            string diskSelfCs = Path.Combine(FOLDER, "Core Compiler.cs");
            if (File.Exists(diskSelfCs))
            {
                File.Copy(diskSelfCs, selfCsTmp, true);
            }
            else
            {
                using (Stream rs = selfAsm.GetManifestResourceStream("core_self__Core Compiler.cs"))
                {
                    if (rs == null) throw new Exception(S("Brak źródła Core Compiler.cs do samoprzebudowy.", "Missing Core Compiler.cs source for self-rebuild."));
                    using (FileStream fs = new FileStream(selfCsTmp, FileMode.Create, FileAccess.Write))
                        rs.CopyTo(fs);
                }
            }

            StringBuilder args = new StringBuilder();
            args.Append("/nologo /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll ");

            // Zachowaj wszystkie oryginalne zasoby (core_orig__*, builtin_csc_gz__*, compiler_sfx__*, ikony, core_self__)
            string icoTmp = null;
            int idx = 0;
            foreach (string rn in selfAsm.GetManifestResourceNames())
            {
                if (rn.StartsWith("core_backup__", StringComparison.OrdinalIgnoreCase)) continue;
                string tmpR = Path.Combine(Path.GetTempPath(), "uac_selfres_" + Guid.NewGuid().ToString("N").Substring(0, 8) + "_" + (idx++));
                using (Stream rs = selfAsm.GetManifestResourceStream(rn))
                {
                    if (rs == null) continue;
                    using (FileStream fs = new FileStream(tmpR, FileMode.Create, FileAccess.Write))
                        rs.CopyTo(fs);
                }
                tmpFiles.Add(tmpR);
                args.Append("/resource:\"" + tmpR + "\"," + rn + " ");
                if (rn.Equals("core_compiler.ico", StringComparison.OrdinalIgnoreCase))
                    icoTmp = tmpR;
            }
            if (!string.IsNullOrEmpty(icoTmp))
                args.Append("/win32icon:\"" + icoTmp + "\" ");

            // Ustaw aktywne core_backup__* (oryginalne z core_orig__* lub wybrane przez użytkownika)
            string[] keys = new string[] { "kompilator.cs", "fake_uac.cs", "uac.wav" };
            string[] userPaths = new string[] {
                txtCompilerCs != null ? txtCompilerCs.Text.Trim() : "",
                txtFakeUacCs != null ? txtFakeUacCs.Text.Trim() : "",
                txtUacWav != null ? txtUacWav.Text.Trim() : ""
            };
            for (int ki = 0; ki < keys.Length; ki++)
            {
                if (restoreOriginal)
                {
                    string origRes = "core_orig__" + keys[ki];
                    string tmpB = Path.Combine(Path.GetTempPath(), "uac_origb_" + Guid.NewGuid().ToString("N").Substring(0, 8) + "_" + ki);
                    using (Stream rs = selfAsm.GetManifestResourceStream(origRes))
                    {
                        if (rs == null) throw new Exception("Brak zasobu: " + origRes);
                        using (FileStream fs = new FileStream(tmpB, FileMode.Create, FileAccess.Write))
                            rs.CopyTo(fs);
                    }
                    tmpFiles.Add(tmpB);
                    args.Append("/resource:\"" + tmpB + "\",core_backup__" + keys[ki] + " ");
                }
                else
                {
                    if (string.IsNullOrEmpty(userPaths[ki]) || !File.Exists(userPaths[ki]))
                        throw new Exception(S("Brak pliku do wgrania: " + keys[ki], "Missing file to embed: " + keys[ki]));
                    args.Append("/resource:\"" + userPaths[ki] + "\",core_backup__" + keys[ki] + " ");
                }
            }

            string newExe = Path.Combine(Path.GetTempPath(), "CoreCompiler_new_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
            args.Append("/out:\"" + newExe + "\" \"" + selfCsTmp + "\"");

            ProcessStartInfo psi = new ProcessStartInfo(cscExe, args.ToString());
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi))
            {
                string so = p.StandardOutput.ReadToEnd();
                string se = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0 || !File.Exists(newExe))
                    throw new Exception((so + "\r\n" + se).Trim());
            }

            string batCmd = "ping -n 2 127.0.0.1 >nul & copy /y \"" + newExe + "\" \"" + selfExePath + "\" >nul & del /f /q \"" + newExe + "\" >nul & start \"\" \"" + selfExePath + "\"";
            Process.Start(new ProcessStartInfo("cmd.exe", "/c " + batCmd) { CreateNoWindow = true, UseShellExecute = false });
            Application.Exit();
        }
        catch (Exception ex)
        {
            PlayCompilerStatusSound(false);
            ShowFullErrorDialog(ex.Message, ex.ToString());
        }
        finally
        {
            foreach (string tf in tmpFiles)
                try { File.Delete(tf); } catch { }
        }
    }

    static string BuildFullErrorReport(Exception ex, string compilerCs, string fakeUacCs, string outPath, string cscArgs, bool cscRan, int exitCode, string stdout, string stderr)
    {
        StringBuilder sb = new StringBuilder();
        string combined = ((stdout ?? "") + "\r\n" + (stderr ?? "")).Trim();
        string exMsg = (ex != null) ? (ex.Message ?? "") : "";
        string probe = combined + "\n" + exMsg;

        List<string> errLines = new List<string>();
        List<string> warnLines = new List<string>();
        if (!string.IsNullOrEmpty(combined))
        {
            foreach (string rawLine in combined.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string ln = rawLine.Trim();
                if (Regex.IsMatch(ln, @":\s*(fatal\s+)?error\s+[A-Z]+\d+\s*:", RegexOptions.IgnoreCase)
                    || ln.StartsWith("error ", StringComparison.OrdinalIgnoreCase)
                    || ln.StartsWith("fatal error ", StringComparison.OrdinalIgnoreCase))
                    errLines.Add(ln);
                else if (Regex.IsMatch(ln, @":\s*warning\s+[A-Z]+\d+\s*:", RegexOptions.IgnoreCase)
                    || ln.StartsWith("warning ", StringComparison.OrdinalIgnoreCase))
                    warnLines.Add(ln);
            }
        }

        string hint;
        if (probe.IndexOf("CS0016", StringComparison.OrdinalIgnoreCase) >= 0
            || probe.IndexOf("used by another process", StringComparison.OrdinalIgnoreCase) >= 0
            || probe.IndexOf("używany przez inny proces", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            hint = S(
                "Plik wyjściowy kompilator.exe jest aktualnie otwarty/uruchomiony w tle.\r\nZamknij uruchomione okno kompilatora i kliknij KOMPILUJ ponownie.",
                "The target kompilator.exe file is currently open/running in the background.\r\nClose the open compiler window and click COMPILE again.");
        }
        else if (cscRan && exitCode != 0 && errLines.Count > 0)
        {
            hint = S(
                "Kompilator C# (csc.exe) zgłosił błędy składniowe lub błędy zasobów podczas budowania pakietu.\r\nSprawdź dokładne kody błędów, numery linii i ostrzeżenia poniżej.",
                "The C# compiler (csc.exe) reported syntax or resource errors while building the bundle.\r\nInspect the exact error codes, line numbers, and warnings below.");
        }
        else
        {
            hint = S(
                "Wystąpił błąd podczas sprawdzania ścieżek wejściowych lub przygotowania zasobów.\r\nSprawdź główny komunikat oraz pełne szczegóły poniżej.",
                "An error occurred while checking input paths or preparing resources.\r\nInspect the main error message and full details below.");
        }

        sb.AppendLine("══════════════════════════════════════════════════════════════════════");
        sb.AppendLine(S("  RAPORT DIAGNOSTYCZNY BŁĘDU KOMPILACJI (Core Compiler)", "  COMPILATION ERROR DIAGNOSTIC REPORT (Core Compiler)"));
        sb.AppendLine("══════════════════════════════════════════════════════════════════════");
        sb.AppendLine(S("Czas wystąpienia : ", "Timestamp        : ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        if (cscRan)
            sb.AppendLine(S("Wynik csc.exe    : Kod wyjścia ", "csc.exe result   : Exit code ") + exitCode
                + S("  |  Błędy: ", "  |  Errors: ") + errLines.Count
                + S("  |  Ostrzeżenia: ", "  |  Warnings: ") + warnLines.Count);
        else
            sb.AppendLine(S("Etap błędu       : Walidacja / przygotowanie przed uruchomieniem csc.exe", "Failure stage    : Validation / preparation before running csc.exe"));
        sb.AppendLine();

        sb.AppendLine(S("── CO POSZŁO NIE TAK (DIAGNOZA) ─────────────────────────────────────", "── WHAT WENT WRONG (DIAGNOSIS) ──────────────────────────────────────"));
        sb.AppendLine(hint);
        sb.AppendLine();

        if (!string.IsNullOrEmpty(exMsg))
        {
            sb.AppendLine(S("── GŁÓWNY KOMUNIKAT BŁĘDU ───────────────────────────────────────────", "── PRIMARY ERROR MESSAGE ────────────────────────────────────────────"));
            sb.AppendLine(exMsg);
            sb.AppendLine();
        }

        if (errLines.Count > 0)
        {
            sb.AppendLine(S("── WYKRYTE BŁĘDY KOMPILATORA (" + errLines.Count + ") ──────────────────────────────────", "── COMPILER ERRORS (" + errLines.Count + ") ────────────────────────────────────────────"));
            for (int i = 0; i < errLines.Count; i++)
                sb.AppendLine("  [" + (i + 1) + "] " + errLines[i]);
            sb.AppendLine();
        }

        if (warnLines.Count > 0)
        {
            sb.AppendLine(S("── WYKRYTE OSTRZEŻENIA (" + warnLines.Count + ") ────────────────────────────────────────", "── COMPILER WARNINGS (" + warnLines.Count + ") ──────────────────────────────────────────"));
            for (int i = 0; i < warnLines.Count; i++)
                sb.AppendLine("  [" + (i + 1) + "] " + warnLines[i]);
            sb.AppendLine();
        }

        if (cscRan)
        {
            sb.AppendLine(S("── PEŁNE WYJŚCIE KOMPILATORA CSC.EXE (STDOUT + STDERR) ──────────────", "── FULL CSC.EXE OUTPUT (STDOUT + STDERR) ────────────────────────────"));
            sb.AppendLine(string.IsNullOrEmpty(combined) ? S("(brak tekstu na wyjściu kompilatora)", "(no compiler console output)") : combined);
            sb.AppendLine();
        }

        sb.AppendLine(S("── KONTEKST I ŚCIEŻKI KOMPILACJI ────────────────────────────────────", "── BUILD CONTEXT & PATHS ────────────────────────────────────────────"));
        sb.AppendLine("Folder          : " + (FOLDER ?? ""));
        sb.AppendLine("kompilator.cs   : " + (compilerCs ?? ""));
        sb.AppendLine("fake_uac.cs     : " + (fakeUacCs ?? ""));
        sb.AppendLine(S("Plik docelowy   : ", "Target output   : ") + (outPath ?? ""));
        sb.AppendLine("Kompilator C#   : " + (CSC ?? ""));
        if (!string.IsNullOrEmpty(cscArgs))
            sb.AppendLine(S("Argumenty csc   : ", "csc arguments   : ") + cscArgs);
        sb.AppendLine();

        if (ex != null)
        {
            sb.AppendLine(S("── PEŁNY ŚLAD WYJĄTKU (.NET EXCEPTION DETAILS) ──────────────────────", "── FULL .NET EXCEPTION DETAILS ──────────────────────────────────────"));
            sb.AppendLine("Typ wyjątku / Type: " + ex.GetType().FullName);
            sb.AppendLine(ex.ToString());
        }

        string normalized = Regex.Replace(sb.ToString(), @"\r?\n", "\r\n");
        return normalized;
    }

    static bool ShowFullErrorDialog(string summary, string fullReport)
    {
        bool retryWithBuiltIn = false;
        try
        {
            Form dlg = new Form();
            dlg.Text = S("Błąd kompilacji — pełny raport diagnostyczny (Core Compiler)", "Compilation Error — Full Diagnostic Report (Core Compiler)");
            dlg.Size = new Size(860, 600);
            dlg.MinimumSize = new Size(780, 420);
            dlg.StartPosition = (mainFormRef != null && mainFormRef.Visible)
                ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            dlg.Font = new Font("Segoe UI", 9);
            dlg.BackColor = Color.White;
            dlg.HandleCreated += delegate(object s, EventArgs ev) { ApplyDwmTitleBar(dlg, isUiDark); };

            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 56;
            topBar.Padding = new Padding(14, 10, 14, 6);

            Label lblHdr = new Label();
            lblHdr.Text = S("Wystąpił błąd podczas kompilacji", "Compilation failed with an error");
            lblHdr.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold);
            lblHdr.Location = new Point(14, 8);
            lblHdr.AutoSize = true;
            topBar.Controls.Add(lblHdr);

            Label lblSub = new Label();
            lblSub.Text = string.IsNullOrEmpty(summary)
                ? S("Poniżej znajduje się pełna treść błędu, ostrzeżeń i kontekstu kompilacji.", "Full error message, warnings, and build context are listed below.")
                : summary;
            lblSub.Font = new Font("Segoe UI", 9);
            lblSub.Location = new Point(14, 32);
            lblSub.Size = new Size(750, 18);
            lblSub.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblSub.AutoEllipsis = true;
            lblSub.Tag = "muted";
            topBar.Controls.Add(lblSub);

            Panel bottomBar = new Panel();
            bottomBar.Size = new Size(dlg.ClientSize.Width, 48);
            bottomBar.Dock = DockStyle.Bottom;
            bottomBar.Height = 48;

            CheckBox chkWrap = new CheckBox();
            chkWrap.Text = S("Zawijaj wiersze", "Word wrap");
            chkWrap.Checked = true;
            chkWrap.AutoSize = true;
            chkWrap.Location = new Point(14, 14);
            bottomBar.Controls.Add(chkWrap);

            Button btnUseBuiltIn = new Button();
            btnUseBuiltIn.Text = S("Użyj wbudowanego kompilatora", "Use built-in compiler");
            btnUseBuiltIn.Tag = "primary_btn";
            btnUseBuiltIn.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            btnUseBuiltIn.Size = new Size(216, 30);
            btnUseBuiltIn.Location = new Point(dlg.ClientSize.Width - 14 - 96 - 8 - 146 - 8 - 126 - 8 - 216, 9);
            btnUseBuiltIn.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnUseBuiltIn.Cursor = Cursors.Hand;
            bottomBar.Controls.Add(btnUseBuiltIn);

            Button btnCopy = new Button();
            btnCopy.Text = S("Kopiuj całość", "Copy full log");
            btnCopy.Size = new Size(126, 30);
            btnCopy.Location = new Point(dlg.ClientSize.Width - 14 - 96 - 8 - 146 - 8 - 126, 9);
            btnCopy.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnCopy.Cursor = Cursors.Hand;
            bottomBar.Controls.Add(btnCopy);

            Button btnSaveTxt = new Button();
            btnSaveTxt.Text = S("Zapisz raport (.txt)...", "Save report (.txt)...");
            btnSaveTxt.Size = new Size(146, 30);
            btnSaveTxt.Location = new Point(dlg.ClientSize.Width - 14 - 96 - 8 - 146, 9);
            btnSaveTxt.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnSaveTxt.Cursor = Cursors.Hand;
            bottomBar.Controls.Add(btnSaveTxt);

            Button btnClose = new Button();
            btnClose.Text = S("Zamknij", "Close");
            btnClose.Size = new Size(96, 30);
            btnClose.Location = new Point(dlg.ClientSize.Width - 14 - 96, 9);
            btnClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnClose.Cursor = Cursors.Hand;
            btnClose.DialogResult = DialogResult.OK;
            bottomBar.Controls.Add(btnClose);

            Panel bodyHost = new Panel();
            bodyHost.Dock = DockStyle.Fill;
            bodyHost.Padding = new Padding(14, 4, 14, 4);

            TextBox tb = new TextBox();
            tb.Multiline = true;
            tb.ReadOnly = true;
            tb.WordWrap = true;
            tb.ScrollBars = ScrollBars.Vertical;
            tb.Font = new Font("Consolas", 9.5f);
            tb.Text = fullReport ?? "";
            tb.SelectionStart = 0;
            tb.SelectionLength = 0;

            Panel wrappedTb = WrapBordered(tb, new Padding(8, 6, 4, 6));
            wrappedTb.Dock = DockStyle.Fill;
            bodyHost.Controls.Add(wrappedTb);

            chkWrap.CheckedChanged += delegate(object s, EventArgs ev)
            {
                tb.WordWrap = chkWrap.Checked;
                tb.ScrollBars = chkWrap.Checked ? ScrollBars.Vertical : ScrollBars.Both;
            };

            btnUseBuiltIn.Click += delegate(object s, EventArgs ev)
            {
                if (SwitchToBuiltInCompiler(true))
                {
                    retryWithBuiltIn = true;
                    dlg.DialogResult = DialogResult.Retry;
                    dlg.Close();
                }
            };

            btnCopy.Click += delegate(object s, EventArgs ev)
            {
                try
                {
                    Clipboard.SetText(tb.Text);
                    btnCopy.Text = S("Skopiowano!", "Copied!");
                } catch { }
            };

            btnSaveTxt.Click += delegate(object s, EventArgs ev)
            {
                try
                {
                    using (SaveFileDialog sfd = new SaveFileDialog())
                    {
                        sfd.Title = S("Zapisz raport błędu", "Save error report");
                        sfd.Filter = "Text (*.txt)|*.txt|All files|*.*";
                        sfd.FileName = "raport_bledu_core_compiler_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
                        if (!string.IsNullOrEmpty(FOLDER) && Directory.Exists(FOLDER)) sfd.InitialDirectory = FOLDER;
                        if (sfd.ShowDialog(dlg) == DialogResult.OK)
                            File.WriteAllText(sfd.FileName, tb.Text, Encoding.UTF8);
                    }
                } catch { }
            };

            dlg.CancelButton = btnClose;
            dlg.Controls.Add(bodyHost);
            dlg.Controls.Add(bottomBar);
            dlg.Controls.Add(topBar);

            ApplyThemeRecursive(dlg, isUiDark);
            lblHdr.ForeColor = isUiDark ? Color.FromArgb(255, 115, 115) : Color.FromArgb(196, 24, 24);
            dlg.Shown += delegate(object s, EventArgs ev)
            {
                try { tb.SelectionStart = 0; tb.SelectionLength = 0; btnClose.Focus(); } catch { }
            };

            if (mainFormRef != null && mainFormRef.Visible)
                dlg.ShowDialog(mainFormRef);
            else
                dlg.ShowDialog();
            dlg.Dispose();
        }
        catch
        {
            try { MessageBox.Show(fullReport ?? summary ?? "Error", S("Błąd kompilacji", "Compilation Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
        }
        return retryWithBuiltIn;
    }

    static string WriteGdiScalingManifest()
    {
        string path = Path.Combine(Path.GetTempPath(), "uac_core_gdiscaling_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".manifest");
        string xml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n" +
            "<assembly xmlns=\"urn:schemas-microsoft-com:asm.v1\" manifestVersion=\"1.0\" xmlns:asmv3=\"urn:schemas-microsoft-com:asm.v3\">\r\n" +
            "  <trustInfo xmlns=\"urn:schemas-microsoft-com:asm.v2\">\r\n" +
            "    <security><requestedPrivileges><requestedExecutionLevel level=\"asInvoker\" uiAccess=\"false\"/></requestedPrivileges></security>\r\n" +
            "  </trustInfo>\r\n" +
            "  <compatibility xmlns=\"urn:schemas-microsoft-com:compatibility.v1\">\r\n" +
            "    <application>\r\n" +
            "      <supportedOS Id=\"{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}\"/>\r\n" +
            "      <supportedOS Id=\"{1f676c76-80e1-4239-95bb-83d0f6d0da78}\"/>\r\n" +
            "      <supportedOS Id=\"{4a2f28e3-53b9-4441-ba9c-d69d4a4a6e38}\"/>\r\n" +
            "      <supportedOS Id=\"{35138b9a-5d96-4fbd-8e2d-a2440225f93a}\"/>\r\n" +
            "    </application>\r\n" +
            "  </compatibility>\r\n" +
            "  <asmv3:application>\r\n" +
            "    <asmv3:windowsSettings>\r\n" +
            "      <dpiAware xmlns=\"http://schemas.microsoft.com/SMI/2005/WindowsSettings\">false</dpiAware>\r\n" +
            "      <gdiScaling xmlns=\"http://schemas.microsoft.com/SMI/2017/WindowsSettings\">true</gdiScaling>\r\n" +
            "    </asmv3:windowsSettings>\r\n" +
            "  </asmv3:application>\r\n" +
            "</assembly>\r\n";
        File.WriteAllText(path, xml, new UTF8Encoding(false));
        return path;
    }

    static void OnExtractBackupAssets(object sender, EventArgs e)
    {
        try
        {
            using (Form dlg = new Form())
            {
                dlg.Text = S("Wypakuj wbudowane assety", "Extract embedded assets");
                dlg.ClientSize = new Size(360, 138);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = Color.White;
                dlg.Font = new Font("Segoe UI", 9);

                Label lbl = new Label();
                lbl.Text = S(
                    "Wypakować wbudowane w Core Compiler pliki zapasowe\r\n(kompilator.cs, fake_uac.cs, uac.wav)?\r\nIstniejące pliki w folderze NIE zostaną nadpisane.",
                    "Extract built-in backup files from Core Compiler\r\n(kompilator.cs, fake_uac.cs, uac.wav)?\r\nExisting files in the folder will NOT be overwritten.");
                lbl.Location = new Point(14, 12);
                lbl.Size = new Size(332, 52);
                lbl.ForeColor = Color.FromArgb(45, 45, 45);
                dlg.Controls.Add(lbl);

                CheckBox chkSure = new CheckBox();
                chkSure.Text = S("Czy na pewno?", "Are you sure?");
                chkSure.Location = new Point(14, 68);
                chkSure.AutoSize = true;
                chkSure.Checked = false;
                dlg.Controls.Add(chkSure);

                Button btnDo = new Button();
                btnDo.Text = S("Wypakuj", "Extract");
                btnDo.Location = new Point(176, 98);
                btnDo.Size = new Size(84, 28);
                btnDo.Enabled = false;
                btnDo.DialogResult = DialogResult.OK;
                dlg.Controls.Add(btnDo);

                Button btnCan = new Button();
                btnCan.Text = S("Anuluj", "Cancel");
                btnCan.Location = new Point(266, 98);
                btnCan.Size = new Size(80, 28);
                btnCan.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(btnCan);

                chkSure.CheckedChanged += delegate(object cs, EventArgs cev)
                {
                    btnDo.Enabled = chkSure.Checked;
                };
                dlg.AcceptButton = btnDo;
                dlg.CancelButton = btnCan;
                dlg.HandleCreated += delegate(object ds, EventArgs dev) { ApplyDwmTitleBar(dlg, isUiDark); };
                ApplyThemeRecursive(dlg, isUiDark);

                if (dlg.ShowDialog() != DialogResult.OK || !chkSure.Checked)
                    return;
            }

            int extracted = 0;
            int skipped = 0;
            ExtractBackupAssetsSafe(out extracted, out skipped);

            // Uzupełnij ścieżki w formularzu jeśli były puste po wypakowaniu
            string wavDef = Path.Combine(FOLDER, "uac.wav");
            if (txtUacWav != null && string.IsNullOrEmpty(txtUacWav.Text.Trim()) && File.Exists(wavDef))
                txtUacWav.Text = wavDef;

            lblStatus.ForeColor = Color.FromArgb(0, 128, 0);
            lblStatus.Text = S(
                "Backup wypakowany: utworzono " + extracted + " brakujących plików (pominięto istniejące: " + skipped + ").",
                "Backup extracted: wrote " + extracted + " missing files (skipped existing: " + skipped + ").");
        }
        catch (Exception ex)
        {
            lblStatus.ForeColor = Color.FromArgb(200, 0, 0);
            lblStatus.Text = ex.Message;
        }
    }

    // Wypakowuje zasoby core_backup__* TYLKO gdy pliku nie ma w FOLDER — nigdy nie nadpisuje istniejących
    static void ExtractBackupAssetsSafe(out int extracted, out int skipped)
    {
        extracted = 0;
        skipped = 0;
        Assembly asm = Assembly.GetExecutingAssembly();
        const string prefix = "core_backup__";
        foreach (string resName in asm.GetManifestResourceNames())
        {
            if (!resName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            string fileName = Path.GetFileName(resName.Substring(prefix.Length));
            if (string.IsNullOrEmpty(fileName)) continue;

            string dest = Path.Combine(FOLDER, fileName);
            if (File.Exists(dest))
            {
                skipped++;
                continue;
            }
            using (Stream s = asm.GetManifestResourceStream(resName))
            {
                if (s == null) continue;
                using (FileStream fs = new FileStream(dest, FileMode.CreateNew, FileAccess.Write))
                {
                    byte[] buf = new byte[65536];
                    int read;
                    while ((read = s.Read(buf, 0, buf.Length)) > 0)
                        fs.Write(buf, 0, read);
                }
                extracted++;
            }
        }
    }

    static string ReplaceAssignment(string code, string varName, string newValueExpr)
    {
        string pattern = @"^([ \t]*)static\s+\S+\s+" + Regex.Escape(varName) + @"\s*=[^\r\n;]*;";
        Match m = Regex.Match(code, pattern, RegexOptions.Multiline);
        if (!m.Success)
            throw new Exception(S(
                "Nie znaleziono zmiennej '" + varName + "' w kompilator.cs.",
                "Could not find '" + varName + "' in kompilator.cs."));

        Match orig = Regex.Match(m.Value, @"(static\s+\S+\s+" + Regex.Escape(varName) + @")\s*=");
        return code.Substring(0, m.Index) + m.Groups[1].Value + orig.Groups[1].Value + " = " + newValueExpr + ";" + code.Substring(m.Index + m.Length);
    }

    static string ReencodeIcon(string sourcePath)
    {
        string tmpIco = Path.Combine(Path.GetTempPath(), "master_ico_" + DateTime.Now.Ticks + ".ico");
        Bitmap source;
        if (sourcePath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
        {
            try { using (Icon icoSrc = new Icon(sourcePath, 256, 256)) source = icoSrc.ToBitmap(); }
            catch { using (Image im = Image.FromFile(sourcePath)) source = new Bitmap(im); }
        }
        else
        {
            using (Image im = Image.FromFile(sourcePath)) source = new Bitmap(im);
        }

        try
        {
            int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
            List<byte[]> entries = new List<byte[]>();
            foreach (int size in sizes)
            {
                using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    g.DrawImage(source, 0, 0, size, size);
                    entries.Add(BitmapToIcoBmpEntry(bmp));
                }
            }
            using (FileStream fs = new FileStream(tmpIco, FileMode.Create))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write((short)0);
                bw.Write((short)1);
                bw.Write((short)sizes.Length);
                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; i++)
                {
                    bw.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                    bw.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                    bw.Write((byte)0); bw.Write((byte)0);
                    bw.Write((short)1); bw.Write((short)32);
                    bw.Write(entries[i].Length);
                    bw.Write(offset);
                    offset += entries[i].Length;
                }
                foreach (byte[] data in entries) bw.Write(data);
            }
        }
        finally { source.Dispose(); }
        return tmpIco;
    }

    static byte[] BitmapToIcoBmpEntry(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            IntPtr src = (IntPtr)(bd.Scan0.ToInt64() + (long)(h - 1 - y) * bd.Stride);
            Marshal.Copy(src, pixels, y * w * 4, w * 4);
        }
        bmp.UnlockBits(bd);
        using (MemoryStream ms = new MemoryStream())
        using (BinaryWriter bw = new BinaryWriter(ms))
        {
            bw.Write(40); bw.Write(w); bw.Write(h * 2);
            bw.Write((short)1); bw.Write((short)32);
            for (int i = 0; i < 6; i++) bw.Write(0);
            bw.Write(pixels);
            byte[] maskRow = new byte[((w + 31) / 32) * 4];
            for (int y = 0; y < h; y++) bw.Write(maskRow);
            return ms.ToArray();
        }
    }
}
