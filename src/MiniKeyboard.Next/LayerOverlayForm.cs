using System.Drawing.Drawing2D;

namespace MiniKeyboard.Next;

/// <summary>Иконка-индикатор действия в оверлее.</summary>
public enum OverlayGlyph
{
    /// <summary>Кнопка — простой квадратик.</summary>
    Key,
    /// <summary>Поворот крутилки влево — кружок со стрелкой влево.</summary>
    TurnLeft,
    /// <summary>Поворот крутилки вправо — кружок со стрелкой вправо.</summary>
    TurnRight,
    /// <summary>Нажатие крутилки — закрашенный кружок.</summary>
    Press,
}

/// <summary>
/// Всплывающий оверлей раскладки (0.0.3): кратко показывает выбранную раскладку.
/// Макет (заказчик):
///  - слева — капсула с ЦИФРОЙ слоя во всю высоту оверлея;
///  - строка1 — действия назначенных клавиш, строка2 — действия крутилок;
///  - фон-плашка ТОЛЬКО у иконки, текст — прямо на фоне оверлея;
///  - «табличка»: ячейки одинаковой ширины, крутилки столбцами под кнопками;
///  - иконки: кнопка = квадратик, поворот = кружок со стрелкой в свою сторону,
///    нажатие = закрашенный кружок.
/// Стиль/поведение — как оверлей MCCompanion:
///  - НЕ перехватывает мышь (WS_EX_TRANSPARENT — клики проходят насквозь);
///  - НЕ активируется (WS_EX_NOACTIVATE — фокус/клавиатура остаются у прежнего окна);
///  - не мелькает в Alt+Tab (WS_EX_TOOLWINDOW), TopMost, скрытие через2 секунды;
///  - позиция:9 точек привязки + сдвиг, монитор или экран под курсором.
/// Фон всегда тёмный — оверлей читается поверх любых окон и игр.
/// </summary>
public sealed class LayerOverlayForm : Form
{
    // палитра (тёмная, независимая от темы приложения — как у MCCompanion)
    private static readonly Color Back = Color.FromArgb(23, 32, 51);     // #172033
    private static readonly Color IconPlate = Color.FromArgb(46, 56, 84); // #2E3854 — плашка только под иконкой
    private static readonly Color Accent = Color.FromArgb(139, 92, 246); // #8B5CF6
    private static readonly Color TextMain = Color.FromArgb(230, 233, 242);

    private static readonly Font CapsuleFont = new("Segoe UI", 12f);      // +2 пункта (просьба заказчика)
    private static readonly Font NumberFont = new("Segoe UI", 13f, FontStyle.Bold);

    private const int Pad = 14;
    private const int CellH = 36;       // высота строки (чуть больше было30)
    private const int Gap = 8;
    private const int RowGap = 24;      // вертикальный зазор между строками (просьба заказчика)
    private const int IconSize = 17;     // сам глиф
    private const int IconPad = 5;       // глиф внутри плашки (плашка = IconSize + 2×IconPad)
    private const int IconGap = 7;       // плашка → текст

    private int _layer = 1;
    private readonly List<(string Text, OverlayGlyph Glyph)> _keys = new();     // действия клавиш (всегда Key)
    private readonly List<(string Text, OverlayGlyph Glyph)> _encoders = new(); // действия крутилок
    private readonly System.Windows.Forms.Timer _hideTimer;

    public LayerOverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Back;

        _hideTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); Hide(); };
    }

    /// <summary>Показ без активации — окно не перехватывает фокус.</summary>
    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT — клики мыши проходят сквозь
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE   — окно не активируется
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW   — не мелькает в Alt+Tab
            return cp;
        }
    }

    /// <summary>
    /// Показать раскладку.
    /// </summary>
    /// <param name="layer">Номер слоя (капсула слева — во всю высоту оверлея).</param>
    /// <param name="keys">Действия назначенных клавиш (пустые не передаются).</param>
    /// <param name="encoders">Действия крутилок (только действие).</param>
    /// <param name="opacityPercent">Прозрачность10..95 (%).</param>
    /// <param name="anchor">Точка привязки0..8: col = anchor%3, row = anchor/3.</param>
    /// <param name="offX">Сдвиг по X, px.</param>
    /// <param name="offY">Сдвиг по Y, px.</param>
    /// <param name="monitor">Целевой монитор; null — экран под курсором.</param>
    public void ShowLayer(
        int layer,
        IReadOnlyList<(string Text, OverlayGlyph Glyph)> keys,
        IReadOnlyList<(string Text, OverlayGlyph Glyph)> encoders,
        int opacityPercent,
        int anchor,
        int offX,
        int offY,
        Screen? monitor)
    {
        _layer = layer;
        _keys.Clear();
        _keys.AddRange(keys);
        _encoders.Clear();
        _encoders.AddRange(encoders);

        ClientSize = MeasureContent();
        Region = new Region(RoundedRect(new Rectangle(Point.Empty, Size), 10));
        Opacity = Math.Clamp(opacityPercent, 5, 100) / 100.0;

        // привязка к выбранному монитору, иначе — экран под курсором
        Screen scr = monitor ?? Screen.FromPoint(Cursor.Position);
        Rectangle wa = scr.WorkingArea;
        int col = anchor % 3, row = anchor / 3;
        int x = col == 0 ? wa.Left
              : col == 1 ? wa.Left + (wa.Width - Width) / 2
              : wa.Right - Width;
        int y = row == 0 ? wa.Top
              : row == 1 ? wa.Top + (wa.Height - Height) / 2
              : wa.Bottom - Height;
        Location = new Point(x + offX, y + offY);

        if (!Visible) Show();
        Invalidate();
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    // ================= Раскладка («табличка») =================

    /// <summary>Ширина плашки иконки.</summary>
    private static int PlateSize => IconSize + IconPad * 2;

    /// <summary>Ширина ячейки по тексту: плашка + зазор + текст + запас.</summary>
    private static int CellW(string text, Font font)
    {
        int textW;
        using (var g = Graphics.FromHwnd(IntPtr.Zero))
            textW = (int)Math.Ceiling(g.MeasureString(text, font).Width);
        return PlateSize + IconGap + textW + 10;
    }

    /// <summary>Единая ширина ячейки — max по всем текстам («одинаковый в ширину»).</summary>
    private int UniformCellWidth()
    {
        int w = 0;
        foreach (var (text, _) in _keys) w = Math.Max(w, CellW(text, CapsuleFont));
        foreach (var (text, _) in _encoders) w = Math.Max(w, CellW(text, CapsuleFont));
        return w;
    }

    /// <summary>Ширина плашки с цифрой слоя.</summary>
    private int NumberPlateWidth()
    {
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        return (int)Math.Ceiling(g.MeasureString(_layer.ToString(), NumberFont).Width) + 26;
    }

    /// <summary>Позиция (x) начала колонки столбцов — после плашки с цифрой.</summary>
    private int ColumnsStart() => Pad + NumberPlateWidth() + Gap;

    /// <summary>Размер под содержимое: колонка цифр слева (во всю высоту) + две строки ячеек.</summary>
    private Size MeasureContent()
    {
        int cell = UniformCellWidth();
        int start = ColumnsStart();
        int n = _keys.Count, m = _encoders.Count;

        int row1End = n > 0 ? start + n * (cell + Gap) - Gap : start - Gap;
        int row2End = m > 0 ? start + m * (cell + Gap) - Gap : start - Gap;

        int w = Math.Max(row1End, row2End) + Pad;
        int h = Pad + CellH + RowGap + CellH + Pad;   // две строки + зазор24
        return new Size(Math.Max(240, w), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        int cell = UniformCellWidth();
        int start = ColumnsStart();

        // ---- слева: плашка с ЦИФРОЙ слоя — во всю высоту оверлея ----
        var numPlate = new Rectangle(Pad, Pad, NumberPlateWidth(), Height - Pad * 2);
        using (var p = new GraphicsPath())
        {
            AddRoundedRect(p, numPlate, 10);
            using (var b = new SolidBrush(Accent)) g.FillPath(b, p);
        }
        using (var b = new SolidBrush(Color.White))
            g.DrawString(_layer.ToString(), NumberFont, b, numPlate,
                new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });

        // ---- строка1: действия клавиш (иконка в плашке + текст на фоне) ----
        int y1 = Pad;
        int x = start;
        foreach (var (text, glyph) in _keys)
        {
            DrawCell(g, text, x, y1, cell, glyph);
            x += cell + Gap;
        }

        // ---- строка2: действия крутилок — столбцами под кнопками ----
        int y2 = Pad + CellH + RowGap;
        x = start;
        foreach (var (text, glyph) in _encoders)
        {
            DrawCell(g, text, x, y2, cell, glyph);
            x += cell + Gap;
        }
    }

    /// <summary>
    /// Ячейка «таблички»: плашка-фон ТОЛЬКО под иконкой, текст — прямо на фоне
    /// оверлея; ширина ячейки единая (cell) — столбцы выровнены.
    /// </summary>
    private static void DrawCell(Graphics g, string text, int x, int y, int cell, OverlayGlyph glyph)
    {
        // плашка под иконку (форма — по глифу: квадрат для кнопки, круг для крутилок)
        int ps = PlateSize;
        var plate = new Rectangle(x, y + (CellH - ps) / 2, ps, ps);
        using (var p = new GraphicsPath())
        {
            if (glyph == OverlayGlyph.Key) AddRoundedRect(p, plate, 7);
            else p.AddEllipse(plate);
            using (var b = new SolidBrush(IconPlate)) g.FillPath(b, p);
        }

        // сам глиф — внутри плашки
        var ir = new Rectangle(plate.X + IconPad, plate.Y + IconPad, IconSize, IconSize);
        DrawGlyph(g, glyph, ir, TextMain);

        // текст — на фоне оверлея, без плашки
        var tr = new Rectangle(x + ps + IconGap, y, cell - ps - IconGap, CellH);
        var fmt = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
        };
        using (var b = new SolidBrush(TextMain))
            g.DrawString(text, CapsuleFont, b, tr, fmt);
    }

    /// <summary>
    /// Иконка действия: квадратик (кнопка), кружок со стрелкой влево/вправо
    /// (поворот — стрелка ВНУТРИ кружка, в ту сторону, куда крутить),
    /// закрашенный кружок (нажатие).
    /// </summary>
    private static void DrawGlyph(Graphics g, OverlayGlyph glyph, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.6f) { LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;

        switch (glyph)
        {
            case OverlayGlyph.Key:
                // простой квадратик (кнопка)
                var sq = new Rectangle(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
                using (var p = new GraphicsPath()) { AddRoundedRect(p, sq, 3); g.DrawPath(pen, p); }
                break;

            case OverlayGlyph.TurnLeft:
            case OverlayGlyph.TurnRight:
                // кружок + стрелка внутри в сторону поворота
                int rad = r.Width / 2 - 1;
                g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2, rad * 2);
                int dir = glyph == OverlayGlyph.TurnLeft ? -1 : 1;
                int tipX = cx + dir * 4;
                int tailX = cx - dir * 3;
                g.DrawLine(pen, tailX, cy, tipX, cy);
                g.DrawLine(pen, tipX, cy, tipX - dir * 3, cy - 3);
                g.DrawLine(pen, tipX, cy, tipX - dir * 3, cy + 3);
                break;

            case OverlayGlyph.Press:
                // закрашенный кружок (нажатие крутилки)
                int rr = r.Width / 2 - 3;
                g.FillEllipse(fill, cx - rr, cy - rr, rr * 2, rr * 2);
                break;
        }
    }

    /// <summary>Прямоугольник со скруглёнными углами (для Region).</summary>
    private static GraphicsPath RoundedRect(Rectangle r, int rad)
    {
        var p = new GraphicsPath();
        AddRoundedRect(p, r, rad);
        p.CloseFigure();
        return p;
    }

    private static void AddRoundedRect(GraphicsPath p, Rectangle r, int rad)
    {
        int d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _hideTimer.Dispose();
        base.Dispose(disposing);
    }
}
