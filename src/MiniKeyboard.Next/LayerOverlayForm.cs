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
///  - «табличка»: ячейки одинаковой ширины, крутилки столбцами под кнопками.
/// Анимация смены слоя (заказчик, ~250мс,12–15 кадров — пренебрежимо дёшево):
///  - размер НЕ изменился → СВАЙП: фон остаётся, старый контент уезжает влево,
///    новый въезжает справа (TranslateTransform);
///  - размер ИЗМЕНЯЛСЯ → FADE: Opacity0 → настроенная ( Region уже новый,
///    прыжок краёв сглаживается проявлением).
/// Стиль/поведение — как оверлей MCCompanion: TopMost, клики проходят насквозь
/// (WS_EX_TRANSPARENT), без активации (WS_EX_NOACTIVATE), без Alt+Tab
/// (WS_EX_TOOLWINDOW), скрытие через2 секунды; позиция:9 точек + сдвиг,
/// монитор или экран под курсором. Фон всегда тёмный.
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
    private const int CellH = 36;       // высота строки
    private const int Gap = 8;
    private const int RowGap = 24;      // вертикальный зазор между строками
    private const int IconSize = 17;     // сам глиф
    private const int IconPad = 5;       // глиф внутри плашки (плашка = IconSize + 2×IconPad)
    private const int IconGap = 7;       // плашка → текст

    // ---- анимация (0.0.3a): фон ПЛАВНО меняет размер, контент внутри свайпится) ----
    // FPS по требованию заказчика: обычный режим —30 кадров/с (кадр ~33мс),
    // «Плавные анимации» —60 кадров/с (кадр ~16мс). Длительность:480/900мс.
    // Отсчёт по Stopwatch (а не по счётчику тиков) — длительность точная при джиттере.
    private const int AnimMs = 480;       // обычный режим (30 FPS)
    private const int SmoothMs = 900;     // плавный режим (60 FPS)
    private const int Tick30 = 33;        // кадр при30 FPS
    private const int Tick60 = 16;        // кадр при60 FPS
    private int _animMs = AnimMs;         // длительность текущей анимации

    private int _layer = 1;
    private readonly List<(string Text, OverlayGlyph Glyph)> _keys = new();
    private readonly List<(string Text, OverlayGlyph Glyph)> _encoders = new();

    // предыдущее состояние — для свайпа и анимации размера
    private int _prevLayer;
    private readonly List<(string Text, OverlayGlyph Glyph)> _prevKeys = new();
    private readonly List<(string Text, OverlayGlyph Glyph)> _prevEncoders = new();
    private Size _prevSize;
    private Size _newSize;

    // параметры позиции последнего показа — пересчитываются каждый кадр,
    // чтобы «дышащий» фон оставался прибитым к точке привязки
    private int _anchor = 8;
    private int _offX;
    private int _offY;
    private Screen? _monitor;

    private readonly System.Windows.Forms.Timer _hideTimer;
    private readonly System.Windows.Forms.Timer _animTimer;
    private readonly System.Diagnostics.Stopwatch _animClock = new();
    private double _t;                  // ease-out прогресс текущего кадра (для свайпа)
    private bool _swipeForward = true;  // рост слоя — вперёд (новый справа), уменьшение — в другую сторону
    private double _baseOpacity = 0.7;  // настроенная прозрачность
    private bool _animate = true;       // галочка «Анимации смены слоя» (выкл — всё мгновенно, включая fade)

    /// <summary>Режим текущей анимации.</summary>
    private enum AnimMode { None, Swipe, FadeIn, FadeOut }

    private AnimMode _mode = AnimMode.None;

    public LayerOverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Back;

        // сначала anim-таймер: лямбда hide-таймера обращается к _animTimer
        // (Interval задаётся в ShowLayer:30 или60 FPS в зависимости от «Плавных»)
        _animTimer = new System.Windows.Forms.Timer { Interval = Tick30 };
        _animTimer.Tick += (_, _) =>
        {
            double p = Math.Min(1.0, _animClock.Elapsed.TotalMilliseconds / _animMs);
            switch (_mode)
            {
                case AnimMode.Swipe:
                    _t = EaseOut(p);
                    if (p >= 1)
                    {
                        _animTimer.Stop();
                        _animClock.Stop();
                        _mode = AnimMode.None;
                        Invalidate();   // финальный кадр — только новый контент
                        return;
                    }
                    ApplySize(LerpSize(_prevSize, _newSize, _t));   // фон растягивается/сужается
                    Invalidate();                                    // контент — свайп (OnPaint)
                    break;

                case AnimMode.FadeIn:
                    Opacity = _baseOpacity * p;
                    if (p >= 1)
                    {
                        _animTimer.Stop();
                        _animClock.Stop();
                        _mode = AnimMode.None;
                        Opacity = _baseOpacity;
                    }
                    break;

                case AnimMode.FadeOut:
                    Opacity = _baseOpacity * (1 - p);
                    if (p >= 1)
                    {
                        _animTimer.Stop();
                        _animClock.Stop();
                        _mode = AnimMode.None;
                        Hide();
                    }
                    break;
            }
        };

        _hideTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (_animate)
            {
                // fade-out перед исчезанием
                _mode = AnimMode.FadeOut;
                _animClock.Restart();
                _animTimer.Start();
            }
            else Hide();   // анимации выключены — мгновенно
        };
    }

    /// <summary>Плавное замедление к концу — движение выглядит «живым».</summary>
    private static double EaseOut(double t) => 1 - Math.Pow(1 - t, 3);

    /// <summary>Линейная интерполяция размера.</summary>
    private static Size LerpSize(Size a, Size b, double t) => new(
        (int)Math.Round(a.Width + (b.Width - a.Width) * t),
        (int)Math.Round(a.Height + (b.Height - a.Height) * t));

    /// <summary>Применить размер: ClientSize + Region (со dispose старой) + позиция по якорю.</summary>
    private void ApplySize(Size s)
    {
        ClientSize = s;
        Region?.Dispose();
        Region = new Region(RoundedRect(new Rectangle(Point.Empty, s), 10));
        RecalcPosition();
    }

    /// <summary>Позиция окна по точке привязки/сдвигу/монитору (вызывается и на каждом кадре).</summary>
    private void RecalcPosition()
    {
        Screen scr = _monitor ?? Screen.FromPoint(Cursor.Position);
        Rectangle wa = scr.WorkingArea;
        int col = _anchor % 3, row = _anchor / 3;
        int x = col == 0 ? wa.Left
              : col == 1 ? wa.Left + (wa.Width - Width) / 2
              : wa.Right - Width;
        int y = row == 0 ? wa.Top
              : row == 1 ? wa.Top + (wa.Height - Height) / 2
              : wa.Bottom - Height;
        Location = new Point(x + _offX, y + _offY);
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
    /// Показать раскладку. При уже показанном оверлее — анимация (~250мс):
    /// фон плавно меняет размер (растягивается/сужается под новый контент),
    /// контент внутри — свайп (старый уезжает влево, новый въезжает справа).
    /// </summary>
    /// <param name="layer">Номер слоя (капсула слева — во всю высоту оверлея).</param>
    /// <param name="keys">Действия назначенных клавиш (пустые не передаются).</param>
    /// <param name="encoders">Действия крутилок (только действие).</param>
    /// <param name="opacityPercent">Прозрачность10..95 (%).</param>
    /// <param name="animate">Анимация смены слоя (галочка в настройках); false — мгновенно.</param>
    /// <param name="smooth">Плавная анимация —60 кадров (~900мс).</param>
    /// <param name="anchor">Точка привязки0..8: col = anchor%3, row = anchor/3.</param>
    /// <param name="offX">Сдвиг по X, px.</param>
    /// <param name="offY">Сдвиг по Y, px.</param>
    /// <param name="monitor">Целевой монитор; null — экран под курсором.</param>
    public void ShowLayer(
        int layer,
        IReadOnlyList<(string Text, OverlayGlyph Glyph)> keys,
        IReadOnlyList<(string Text, OverlayGlyph Glyph)> encoders,
        int opacityPercent,
        bool animate,
        bool smooth,
        int anchor,
        int offX,
        int offY,
        Screen? monitor)
    {
        bool wasVisible = Visible;
        _prevSize = wasVisible ? ClientSize : Size.Empty;

        if (wasVisible)
        {
            // запомнить предыдущее состояние — по нему пойдёт свайп
            _prevLayer = _layer;
            _prevKeys.Clear();
            _prevKeys.AddRange(_keys);
            _prevEncoders.Clear();
            _prevEncoders.AddRange(_encoders);
            // направление: слой вырос — новый въезжает справа (вперёд);
            // слой уменьшился — въезжает слева (назад)
            _swipeForward = layer >= _prevLayer;
        }

        _layer = layer;
        _keys.Clear();
        _keys.AddRange(keys);
        _encoders.Clear();
        _encoders.AddRange(encoders);

        _baseOpacity = Math.Clamp(opacityPercent, 5, 100) / 100.0;
        _animate = animate;
        _animMs = smooth ? SmoothMs : AnimMs;
        _animTimer.Interval = smooth ? Tick60 : Tick30;   //60 или30 кадров в секунду

        _anchor = Math.Clamp(anchor, 0, 8);
        _offX = offX;
        _offY = offY;
        _monitor = monitor;

        _newSize = MeasureContent();

        if (!animate)
        {
            // анимации выключены — всё мгновенно (и появление, и смена, и исчезание)
            _animTimer.Stop();
            _animClock.Stop();
            _mode = AnimMode.None;
            _t = 1;
            Opacity = _baseOpacity;
            ApplySize(_newSize);
        }
        else if (!wasVisible)
        {
            // появление — fade-in (фон уже финального размера, проявляем прозрачностью)
            _animTimer.Stop();
            _mode = AnimMode.FadeIn;
            ApplySize(_newSize);
            Opacity = 0;
            _animClock.Restart();
            _animTimer.Start();
        }
        else
        {
            // смена слоя — плавный размер + свайп контента
            _mode = AnimMode.Swipe;
            _t = 0;
            Opacity = _baseOpacity;   // если ловили середину fade-out — возвращаем
            _animTimer.Stop();
            _animClock.Restart();
            _animTimer.Start();
        }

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
        g.Clear(BackColor);   // фон всегда на месте — двигается только контент

        if (_mode == AnimMode.Swipe && _prevKeys.Count + _prevEncoders.Count > 0)
        {
            float p = (float)_t;          // ease-out прогресс текущего кадра
            float dir = _swipeForward ? 1 : -1;   // рост слоя — вперёд, уменьшение — назад

            // старый контент уезжает: вперёд — влево, назад — вправо
            var state = g.Save();
            g.TranslateTransform(-dir * p * Width, 0);
            DrawContent(g, _prevLayer, _prevKeys, _prevEncoders);
            g.Restore(state);

            // новый въезжает: вперёд — справа, назад — слева
            state = g.Save();
            g.TranslateTransform(dir * (1 - p) * Width, 0);
            DrawContent(g, _layer, _keys, _encoders);
            g.Restore(state);
        }
        else
        {
            DrawContent(g, _layer, _keys, _encoders);
        }
    }

    /// <summary>Контент оверлея: колонка с цифрой слоя + две строки ячеек.</summary>
    private void DrawContent(Graphics g, int layer,
        List<(string Text, OverlayGlyph Glyph)> keys,
        List<(string Text, OverlayGlyph Glyph)> encoders)
    {
        int cell = UniformCellWidthFor(keys, encoders);
        int start = Pad + NumberPlateWidthFor(layer) + Gap;

        // слева: плашка с ЦИФРОЙ слоя — во всю высоту
        var numPlate = new Rectangle(Pad, Pad, NumberPlateWidthFor(layer), Height - Pad * 2);
        using (var p = new GraphicsPath())
        {
            AddRoundedRect(p, numPlate, 10);
            using (var b = new SolidBrush(Accent)) g.FillPath(b, p);
        }
        using (var b = new SolidBrush(Color.White))
            g.DrawString(layer.ToString(), NumberFont, b, numPlate,
                new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });

        // строка1: действия клавиш
        int y1 = Pad;
        int x = start;
        foreach (var (text, glyph) in keys)
        {
            DrawCell(g, text, x, y1, cell, glyph);
            x += cell + Gap;
        }

        // строка2: действия крутилок — столбцами под кнопками
        int y2 = Pad + CellH + RowGap;
        x = start;
        foreach (var (text, glyph) in encoders)
        {
            DrawCell(g, text, x, y2, cell, glyph);
            x += cell + Gap;
        }
    }

    /// <summary>Единая ширина ячейки для переданных списков (свайп рисует и старые).</summary>
    private static int UniformCellWidthFor(
        List<(string Text, OverlayGlyph Glyph)> keys,
        List<(string Text, OverlayGlyph Glyph)> encoders)
    {
        int w = 0;
        foreach (var (text, _) in keys) w = Math.Max(w, CellW(text, CapsuleFont));
        foreach (var (text, _) in encoders) w = Math.Max(w, CellW(text, CapsuleFont));
        return w;
    }

    /// <summary>Ширина плашки цифры для конкретного слоя.</summary>
    private static int NumberPlateWidthFor(int layer)
    {
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        return (int)Math.Ceiling(g.MeasureString(layer.ToString(), NumberFont).Width) + 26;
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
                var sq = new Rectangle(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
                using (var p = new GraphicsPath()) { AddRoundedRect(p, sq, 3); g.DrawPath(pen, p); }
                break;

            case OverlayGlyph.TurnLeft:
            case OverlayGlyph.TurnRight:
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
        if (disposing)
        {
            _hideTimer.Dispose();
            _animTimer.Dispose();
            Region?.Dispose();
        }
        base.Dispose(disposing);
    }
}
