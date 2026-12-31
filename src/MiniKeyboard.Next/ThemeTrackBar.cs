using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// Полоска-ползунок в цветах темы приложения (0.0.3a): нативный TrackBar
/// в тёмной теме остаётся светлым (системный рендер не перекрасить) — здесь
/// дорожка, заполнение и «ручка» рисуются из палитры ThemeService, поэтому
/// одинаково нормально выглядит и в светлой, и в тёмной теме.
/// Поддерживает горизонтальную/вертикальную ориентацию, Min/Max/Value и
/// событие Scroll (совместимо по именам с нативным TrackBar при замене).
/// </summary>
public sealed class ThemeTrackBar : Control
{
    private int _minimum;
    private int _maximum = 100;
    private int _value;

    public int Minimum
    {
        get => _minimum;
        set { _minimum = value; if (_maximum < _minimum) _maximum = _minimum; _value = Clamp(_value); Invalidate(); }
    }

    public int Maximum
    {
        get => _maximum;
        set { _maximum = value; if (_maximum < _minimum) _minimum = _maximum; _value = Clamp(_value); Invalidate(); }
    }

    /// <summary>Текущее значение (всегда внутри Min..Max).</summary>
    public int Value
    {
        get => _value;
        set
        {
            int v = Clamp(value);
            if (v == _value) return;
            _value = v;
            Invalidate();
            Scroll?.Invoke();
        }
    }

    /// <summary>Ориентация (как у нативного TrackBar).</summary>
    public Orientation Orientation { get; set; } = Orientation.Horizontal;

    /// <summary>Ползунок сдвинут (клик/перетаскивание или присвоение Value).</summary>
    public event Action? Scroll;

    private int Clamp(int v) => Math.Max(_minimum, Math.Min(_maximum, v));

    public ThemeTrackBar()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw, true);
        Size = Orientation == Orientation.Vertical ? new Size(56, 214) : new Size(240, 56);
        Cursor = Cursors.Hand;
    }

    /// <summary>Доля значения0..1 (учитывает Min..Max).</summary>
    private double Frac => _maximum == _minimum ? 0 : (double)(_value - _minimum) / (_maximum - _minimum);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        bool vert = Orientation == Orientation.Vertical;
        var trackColor = ThemeService.Outline;
        var fillColor = ThemeService.Accent;

        if (!vert)
        {
            // дорожка по центру
            int cy = Height / 2;
            var track = new Rectangle(4, cy - 3, Width - 8, 6);
            using (var p = RoundedRect(track, 3))
            using (var b = new SolidBrush(trackColor))
                g.FillPath(b, p);

            // заполнение слева до значения
            int fillW = (int)((Width - 8) * Frac);
            if (fillW > 4)
            {
                var fill = new Rectangle(4, cy - 3, fillW, 6);
                using (var p = RoundedRect(fill, 3))
                using (var b = new SolidBrush(fillColor))
                    g.FillPath(b, p);
            }

            // ручка
            int tx = 4 + fillW;
            var thumb = new Rectangle(tx - 8, cy - 8, 16, 16);
            using (var b = new SolidBrush(fillColor))
                g.FillEllipse(b, thumb);
            using (var pen = new Pen(ThemeService.Text, 1.5f))
                g.DrawEllipse(pen, thumb);
        }
        else
        {
            // вертикальная: минимум снизу (как у нативного TrackBar)
            int cx = Width / 2;
            var track = new Rectangle(cx - 3, 4, 6, Height - 8);
            using (var p = RoundedRect(track, 3))
            using (var b = new SolidBrush(trackColor))
                g.FillPath(b, p);

            int fillH = (int)((Height - 8) * Frac);
            if (fillH > 4)
            {
                var fill = new Rectangle(cx - 3, Height - 4 - fillH, 6, fillH);
                using (var p = RoundedRect(fill, 3))
                using (var b = new SolidBrush(fillColor))
                    g.FillPath(b, p);
            }

            int ty = Height - 4 - fillH;
            var thumb = new Rectangle(cx - 8, ty - 8, 16, 16);
            using (var b = new SolidBrush(fillColor))
                g.FillEllipse(b, thumb);
            using (var pen = new Pen(ThemeService.Text, 1.5f))
                g.DrawEllipse(pen, thumb);
        }
    }

    /// <summary>Позиция мыши → значение.</summary>
    private void SetValueFromMouse(Point p)
    {
        if (Orientation == Orientation.Horizontal)
        {
            double f = (p.X - 4.0) / Math.Max(1, Width - 8);
            Value = _minimum + (int)Math.Round(f * (_maximum - _minimum));
        }
        else
        {
            double f = (Height - 4.0 - p.Y) / Math.Max(1, Height - 8);   // вверх = больше
            Value = _minimum + (int)Math.Round(f * (_maximum - _minimum));
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) SetValueFromMouse(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left) SetValueFromMouse(e.Location);
    }

    private static System.Drawing.Drawing2D.GraphicsPath RoundedRect(Rectangle r, int rad)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        int d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
