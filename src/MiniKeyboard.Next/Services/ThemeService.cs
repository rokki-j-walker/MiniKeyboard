namespace MiniKeyboard.Next.Services;

/// <summary>
/// Тёмная/светлая тема (требование заказчика — с самого начала).
/// Чистая современная палитра вместо сиренево-зелёного оформления оригинала.
/// </summary>
public static class ThemeService
{
    public enum Kind { Light, Dark }

    public static Kind Current { get; private set; } = Kind.Light;

    /// <summary>Сменена тема — UI перерисовывает палитру.</summary>
    public static event Action? Changed;

    // ================= Светлая тема =================
    // фон — мягкий серый, поверхности — белые, акцент — синий,
    // кнопки — белые с рамкой, выбор — акцент (белый текст).

    // ================= Тёмная тема =================
    // фон — глубокий тёмно-синий, поверхности — светлее, акцент — яркий синий.

    public static Color WindowBg => Current == Kind.Light
        ? Color.FromArgb(241, 243, 247)   // #F1F3F7
        : Color.FromArgb(14, 21, 36);      // #0E1524

    public static Color Surface => Current == Kind.Light
        ? Color.FromArgb(255, 255, 255)   // карточки/страницы — белые
        : Color.FromArgb(23, 32, 51);      // #172033

    public static Color MenuBg => Current == Kind.Light
        ? Color.FromArgb(232, 236, 243)   // боковое меню
        : Color.FromArgb(19, 27, 44);      // #131B2C

    public static Color MenuHover => Current == Kind.Light
        ? Color.FromArgb(216, 225, 240)
        : Color.FromArgb(31, 42, 68);

    /// <summary>Кнопка каталога/физическая кнопка в обычном состоянии.</summary>
    public static Color KeyIdle => Current == Kind.Light
        ? Color.FromArgb(255, 255, 255)
        : Color.FromArgb(30, 41, 63);

    /// <summary>Наведение на кнопку.</summary>
    public static Color KeyHover => Current == Kind.Light
        ? Color.FromArgb(234, 240, 250)
        : Color.FromArgb(40, 55, 84);

    /// <summary>Выбранная физическая кнопка (акцент, белый текст).</summary>
    public static Color KeySelected => Color.FromArgb(47, 111, 237);   // #2F6FED
    public static Color KeySelectedText => Color.White;

    /// <summary>Кнопка/команда С назначением (выделение в каталоге и на KEY/K).</summary>
    public static Color KeyAssigned => Current == Kind.Light
        ? Color.FromArgb(209, 250, 229)   // #D1FAE5 — светло-зелёный
        : Color.FromArgb(20, 83, 45);      // #14532D — тёмно-зелёный
    public static Color KeyAssignedText => Current == Kind.Light
        ? Color.FromArgb(20, 83, 45)       // #14532D
        : Color.FromArgb(167, 243, 208);   // #A7F3D0

    /// <summary>
    /// Ховер для кнопки С назначением (MK-27): обычный KeyHover в светлой теме
    /// почти белый — зелёная кнопка «гаснет», текст теряется.
    /// </summary>
    public static Color KeyAssignedHover => Current == Kind.Light
        ? Color.FromArgb(167, 243, 208)   // #A7F3D0 — зелёный чуть насыщеннее
        : Color.FromArgb(22, 101, 52);     // #166534 — чуть светлее основного

    public static Color Text => Current == Kind.Light
        ? Color.FromArgb(27, 36, 48)       // #1B2430
        : Color.FromArgb(229, 234, 242);   // #E5EAF2

    public static Color TextSecondary => Current == Kind.Light
        ? Color.FromArgb(100, 116, 139)    // #64748B
        : Color.FromArgb(143, 161, 189);   // #8FA1BD

    public static Color Accent => Color.FromArgb(47, 111, 237);        // #2F6FED
    public static Color AccentHover => Color.FromArgb(37, 94, 214);    // #255ED6
    public static Color Success => Color.FromArgb(22, 163, 74);        // #16A34A
    public static Color Danger => Color.FromArgb(220, 38, 38);         // #DC2626

    public static Color InputBg => Current == Kind.Light
        ? Color.FromArgb(255, 255, 255)
        : Color.FromArgb(11, 17, 32);      // #0B1120

    public static Color Outline => Current == Kind.Light
        ? Color.FromArgb(201, 209, 222)    // #C9D1DE
        : Color.FromArgb(43, 58, 85);      // #2B3A55

    /// <summary>Цвет текста на акцентной кнопке.</summary>
    public static Color OnAccent => Color.White;

    public static void Load()
    {
        Current = SettingsService.Theme == "dark" ? Kind.Dark : Kind.Light;
    }

    public static void Set(Kind kind)
    {
        Current = kind;
        SettingsService.Theme = kind == Kind.Dark ? "dark" : "light";
        SettingsService.Save();
        Changed?.Invoke();
    }

    /// <summary>
    /// Рекурсивно применить базовую палитру к окну и всем потомкам.
    /// Панели/группы тоже перекрашиваем — иначе при смене темы фон остаётся
    /// старым (шапка, подвал, title bar, SplitterPanel) — MK-53.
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
            _ => root.BackColor,
        };
        root.ForeColor = Text;
        foreach (Control c in root.Controls) Apply(c);
    }

    /// <summary>
    /// Стиль плоской кнопки каталога (рамка + ховер).
    /// hoverBack — цвет ховера для СОСТОЯНЫХ кнопок (выбрана/назначена): без него
    /// светлый KeyHover перекрывает состояние и белый текст становится не виден (MK-27).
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

    // ================= ComboBox (MK-53: тёмная тема) =================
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
            NativeMethods.SetWindowTheme(cb.Handle, Current == Kind.Dark ? "DarkMode_Explorer" : null, null);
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
