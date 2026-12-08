namespace MiniKeyboard.Next.Services;

/// <summary>
/// Темы приложения (0.0.2: от двух тернарников Light/Dark — к палитрам,
/// чтобы темы можно было добавлять без правки каждого цвета).
/// Палитра = набор токенов; свойства WindowBg/Surface/… читают текущую палитру,
/// поэтому вызывающий код (ThemeService.WindowBg) не менялся.
/// </summary>
public static class ThemeService
{
    /// <summary>Палитра одной темы. IsDark — нативная тёмная тема элементов (DarkMode_Explorer).</summary>
    public sealed record Palette(
        string Id, string NameKey, bool IsDark,
        Color WindowBg, Color Surface, Color MenuBg, Color MenuHover,
        Color KeyIdle, Color KeyHover,
        Color KeyAssigned, Color KeyAssignedText, Color KeyAssignedHover,
        Color Text, Color TextSecondary,
        Color Accent, Color AccentHover,
        Color InputBg, Color Outline);

    public static IReadOnlyList<Palette> All { get; }

    public static Palette Current { get; private set; }

    /// <summary>Сменена тема — UI перерисовывает палитру.</summary>
    public static event Action? Changed;

    static ThemeService()
    {
        All = new[] { Light(), Dark(), Ocean(), Forest(), Sunset(), Violet() };
        Current = All[0];
    }

    // ================= Базовые палитры =================
    // Light/Dark — точные цвета 0.0.1 (менять нельзя — живая приёмка по ним).

    private static Palette Light() => new(
        Id: "light", NameKey: "Light", IsDark: false,
        WindowBg: Color.FromArgb(241, 243, 247),   // #F1F3F7
        Surface: Color.FromArgb(255, 255, 255),
        MenuBg: Color.FromArgb(232, 236, 243),      // #E8ECF3
        MenuHover: Color.FromArgb(216, 225, 240),   // #D8E1F0
        KeyIdle: Color.FromArgb(255, 255, 255),
        KeyHover: Color.FromArgb(234, 240, 250),    // #EAF0FA
        KeyAssigned: Color.FromArgb(209, 250, 229), // #D1FAE5
        KeyAssignedText: Color.FromArgb(20, 83, 45),      // #14532D
        KeyAssignedHover: Color.FromArgb(167, 243, 208),  // #A7F3D0
        Text: Color.FromArgb(27, 36, 48),           // #1B2430
        TextSecondary: Color.FromArgb(100, 116, 139),     // #64748B
        Accent: Color.FromArgb(47, 111, 237),       // #2F6FED
        AccentHover: Color.FromArgb(37, 94, 214),   // #255ED6
        InputBg: Color.FromArgb(255, 255, 255),
        Outline: Color.FromArgb(201, 209, 222));    // #C9D1DE

    private static Palette Dark() => new(
        Id: "dark", NameKey: "Dark", IsDark: true,
        WindowBg: Color.FromArgb(14, 21, 36),       // #0E1524
        Surface: Color.FromArgb(23, 32, 51),        // #172033
        MenuBg: Color.FromArgb(19, 27, 44),         // #131B2C
        MenuHover: Color.FromArgb(31, 42, 68),      // #1F2A44
        KeyIdle: Color.FromArgb(30, 41, 63),        // #1E293F
        KeyHover: Color.FromArgb(40, 55, 84),       // #283754
        KeyAssigned: Color.FromArgb(20, 83, 45),          // #14532D
        KeyAssignedText: Color.FromArgb(167, 243, 208),   // #A7F3D0
        KeyAssignedHover: Color.FromArgb(22, 101, 52),    // #166534
        Text: Color.FromArgb(229, 234, 242),        // #E5EAF2
        TextSecondary: Color.FromArgb(143, 161, 189),     // #8FA1BD
        Accent: Color.FromArgb(47, 111, 237),       // #2F6FED
        AccentHover: Color.FromArgb(37, 94, 214),   // #255ED6
        InputBg: Color.FromArgb(11, 17, 32),        // #0B1120
        Outline: Color.FromArgb(43, 58, 85));       // #2B3A55

    // ================= Новые темы (0.0.2) =================
    // Тёмная база + свой акцент; фоны слегка тонированы под акцент.

    /// <summary>Океан — тёмная, бирюзовый акцент.</summary>
    private static Palette Ocean() => new(
        Id: "ocean", NameKey: "Ocean", IsDark: true,
        WindowBg: Color.FromArgb(7, 24, 34),        // #071822
        Surface: Color.FromArgb(14, 37, 51),        // #0E2533
        MenuBg: Color.FromArgb(10, 31, 45),         // #0A1F2D
        MenuHover: Color.FromArgb(18, 48, 63),      // #12303F
        KeyIdle: Color.FromArgb(16, 42, 56),        // #102A38
        KeyHover: Color.FromArgb(23, 57, 75),       // #17394B
        KeyAssigned: Color.FromArgb(20, 83, 45),
        KeyAssignedText: Color.FromArgb(167, 243, 208),
        KeyAssignedHover: Color.FromArgb(22, 101, 52),
        Text: Color.FromArgb(227, 242, 247),        // #E3F2F7
        TextSecondary: Color.FromArgb(143, 179, 192),     // #8FB3C0
        Accent: Color.FromArgb(34, 184, 207),       // #22B8CF
        AccentHover: Color.FromArgb(25, 146, 168),  // #1992A8
        InputBg: Color.FromArgb(5, 20, 28),         // #05141C
        Outline: Color.FromArgb(30, 66, 85));       // #1E4255

    /// <summary>Лес — тёмная, зелёный акцент.</summary>
    private static Palette Forest() => new(
        Id: "forest", NameKey: "Forest", IsDark: true,
        WindowBg: Color.FromArgb(10, 26, 16),       // #0A1A10
        Surface: Color.FromArgb(18, 37, 26),        // #12251A
        MenuBg: Color.FromArgb(14, 32, 21),         // #0E2015
        MenuHover: Color.FromArgb(23, 51, 34),      // #173322
        KeyIdle: Color.FromArgb(20, 43, 29),        // #142B1D
        KeyHover: Color.FromArgb(28, 61, 41),       // #1C3D29
        KeyAssigned: Color.FromArgb(20, 83, 45),
        KeyAssignedText: Color.FromArgb(167, 243, 208),
        KeyAssignedHover: Color.FromArgb(22, 101, 52),
        Text: Color.FromArgb(230, 242, 234),        // #E6F2EA
        TextSecondary: Color.FromArgb(147, 184, 160),     // #93B8A0
        Accent: Color.FromArgb(34, 197, 94),        // #22C55E
        AccentHover: Color.FromArgb(22, 163, 74),   // #16A34A
        InputBg: Color.FromArgb(7, 19, 12),         // #07130C
        Outline: Color.FromArgb(35, 74, 49));       // #234A31

    /// <summary>Закат — светлая тёплая, оранжевый акцент.</summary>
    private static Palette Sunset() => new(
        Id: "sunset", NameKey: "Sunset", IsDark: false,
        WindowBg: Color.FromArgb(255, 244, 234),    // #FFF4EA
        Surface: Color.FromArgb(255, 255, 255),
        MenuBg: Color.FromArgb(255, 235, 217),      // #FFEBD9
        MenuHover: Color.FromArgb(255, 224, 199),   // #FFE0C7
        KeyIdle: Color.FromArgb(255, 255, 255),
        KeyHover: Color.FromArgb(255, 234, 213),    // #FFEAD5
        KeyAssigned: Color.FromArgb(209, 250, 229),
        KeyAssignedText: Color.FromArgb(20, 83, 45),
        KeyAssignedHover: Color.FromArgb(167, 243, 208),
        Text: Color.FromArgb(58, 36, 21),           // #3A2415
        TextSecondary: Color.FromArgb(138, 106, 80),      // #8A6A50
        Accent: Color.FromArgb(232, 89, 12),        // #E8590C
        AccentHover: Color.FromArgb(217, 72, 15),   // #D9480F
        InputBg: Color.FromArgb(255, 255, 255),
        Outline: Color.FromArgb(240, 201, 168));    // #F0C9A8

    /// <summary>Фиолетовая — тёмная, фиолетовый акцент.</summary>
    private static Palette Violet() => new(
        Id: "violet", NameKey: "Violet", IsDark: true,
        WindowBg: Color.FromArgb(21, 14, 36),       // #150E24
        Surface: Color.FromArgb(31, 23, 51),        // #1F1733
        MenuBg: Color.FromArgb(26, 18, 41),         // #1A1229
        MenuHover: Color.FromArgb(42, 31, 66),      // #2A1F42
        KeyIdle: Color.FromArgb(36, 26, 58),        // #241A3A
        KeyHover: Color.FromArgb(49, 38, 77),       // #31264D
        KeyAssigned: Color.FromArgb(20, 83, 45),
        KeyAssignedText: Color.FromArgb(167, 243, 208),
        KeyAssignedHover: Color.FromArgb(22, 101, 52),
        Text: Color.FromArgb(237, 233, 254),        // #EDE9FE
        TextSecondary: Color.FromArgb(169, 155, 200),     // #A99BC8
        Accent: Color.FromArgb(139, 92, 246),       // #8B5CF6
        AccentHover: Color.FromArgb(124, 58, 237),  // #7C3AED
        InputBg: Color.FromArgb(15, 10, 26),        // #0F0A1A
        Outline: Color.FromArgb(58, 46, 92));       // #3A2E5C

    // ================= Текущая палитра (делегаты — API не изменился) =================

    public static Color WindowBg => Current.WindowBg;
    public static Color Surface => Current.Surface;
    public static Color MenuBg => Current.MenuBg;
    public static Color MenuHover => Current.MenuHover;
    public static Color KeyIdle => Current.KeyIdle;
    public static Color KeyHover => Current.KeyHover;
    public static Color KeyAssigned => Current.KeyAssigned;
    public static Color KeyAssignedText => Current.KeyAssignedText;
    public static Color KeyAssignedHover => Current.KeyAssignedHover;
    public static Color Text => Current.Text;
    public static Color TextSecondary => Current.TextSecondary;
    public static Color Accent => Current.Accent;
    public static Color AccentHover => Current.AccentHover;
    public static Color InputBg => Current.InputBg;
    public static Color Outline => Current.Outline;

    public static Color KeySelected => Current.Accent;   // = Accent (как было #2F6FED)
    public static Color KeySelectedText => Color.White;
    public static Color Success => Color.FromArgb(22, 163, 74);   // #16A34A
    public static Color Danger => Color.FromArgb(220, 38, 38);    // #DC2626
    public static Color OnAccent => Color.White;

    public static void Load()
    {
        Current = All.FirstOrDefault(p => p.Id == SettingsService.Theme) ?? All[0];
    }

    /// <summary>Смена темы по идентификатору ("light", "dark", "ocean", …).</summary>
    public static void Set(string id)
    {
        var p = All.FirstOrDefault(x => x.Id == id);
        if (p is null || p.Id == Current.Id) return;
        Current = p;
        SettingsService.Theme = p.Id;
        SettingsService.Save();
        Changed?.Invoke();
    }

    /// <summary>
    /// Рекурсивно применить базовую палитру к окну и всем потомкам.
    /// Панели/группы тоже перекрашиваем — иначе при смене темы фон остаётся
    /// старым (шапка, подвал, title bar, SplitterPanel).
    /// FlowLayoutPanel (страницы каталога и ряды) не трогаем: они прозрачны
    /// или красят себя сами (BasePage.ApplyTheme → Surface).
    /// Label/PictureBox делаем прозрачными — их дефолтный светлый фон
    /// «прилипал» к тёмной теме белыми плашками.
    /// </summary>
    public static void Apply(Control root)
    {
        root.BackColor = root switch
        {
            Form => WindowBg,
            TextBox => InputBg,
            SplitContainer => WindowBg,
            FlowLayoutPanel => root.BackColor,   // страницы/ряды — свои цвета
            Panel or GroupBox => WindowBg,       // шапка, подвал, title bar, хосты, группы
            Label or PictureBox => Color.Transparent, // подписи без своей плашки
            // галочки: фон = фон родительской панели, иначе при живой смене темы
            // BackColor оставался от прошлой темы (чёрный бокс в светлой и наоборот)
            CheckBox or RadioButton => root.Parent?.BackColor ?? WindowBg,
            _ => root.BackColor,
        };
        root.ForeColor = Text;
        foreach (Control c in root.Controls) Apply(c);
    }

    /// <summary>
    /// Стиль плоской кнопки каталога (рамка + ховер).
    /// hoverBack — цвет ховера для СОСТОЯНЫХ кнопок (выбрана/назначена): без него
    /// светлый KeyHover перекрывает состояние и белый текст становится не виден.
    /// </summary>
    public static void StyleFlat(Button b, Color back, Color? fore = null, Color? hoverBack = null)
    {
        b.BackColor = back;
        b.ForeColor = fore ?? Text;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderColor = Outline;
        b.FlatAppearance.MouseOverBackColor = hoverBack ?? KeyHover;
        b.FlatAppearance.MouseDownBackColor = hoverBack ?? MenuHover;
    }

    /// <summary>Стиль акцентной кнопки (Download).</summary>
    public static void StyleAccent(Button b)
    {
        b.BackColor = Accent;
        b.ForeColor = OnAccent;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = AccentHover;
        b.FlatAppearance.MouseDownBackColor = AccentHover;
    }

    // ================= ComboBox =================
    // Нативный рендер WinForms-комбо игнорирует BackColor и рисует белым
    // (диагностика: лог mk-theme.log — BackColor=InputBg, а экран белый).
    // Решение: owner-draw — элементы/выбор/фон рисуем сами в цветах темы,
    // кнопку-стрелку в тёмной теме переключаем на DarkMode_Explorer.

    /// <summary>Настроить ComboBox под owner-draw (однократно, при построении UI).</summary>
    public static void StyleCombo(ComboBox cb)
    {
        cb.DrawMode = DrawMode.OwnerDrawFixed;
        cb.FlatStyle = FlatStyle.Flat;
        cb.DrawItem -= ComboDrawItem; // защита от двойной подписки
        cb.DrawItem += ComboDrawItem;
        ApplyComboTheme(cb);
    }

    /// <summary>Обновить цвета и нативную тему комбо при смене темы.</summary>
    public static void ApplyComboTheme(ComboBox cb)
    {
        cb.BackColor = InputBg;
        cb.ForeColor = Text;
        try
        {
            // тёмная тема → нативная тёмная тема элемента; светлая → сброс (null)
            NativeMethods.SetWindowTheme(cb.Handle, Current.IsDark ? "DarkMode_Explorer" : null, null);
        }
        catch { }
        cb.Invalidate();
    }

    private static void ComboDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox cb) return;
        bool selected = e.Index >= 0 && (e.State & DrawItemState.Selected) != 0;
        var back = selected ? KeySelected : InputBg;
        var fore = selected ? KeySelectedText : Text;
        using (var bg = new SolidBrush(back))
            e.Graphics.FillRectangle(bg, e.Bounds);
        if (e.Index >= 0 && e.Index < cb.Items.Count)
        {
            string text = cb.Items[e.Index]?.ToString() ?? "";
            TextRenderer.DrawText(e.Graphics, text, cb.Font,
                new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(e.Bounds.Width - 6, 0), e.Bounds.Height),
                fore, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        if ((e.State & DrawItemState.Focus) != 0) ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, fore, back);
    }
}
