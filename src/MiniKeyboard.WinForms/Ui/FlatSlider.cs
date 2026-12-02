namespace MiniKeyboard.WinForms.Ui;

/// <summary>Плоский слайдер пресетов сетки: 8 тиков (2×2…32×32), Value 0–7, плавный drag.</summary>
public sealed class FlatSlider : Control
{
    private const int Ticks = 8;

    private int _value;
    private bool _dragging;

    public int Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, 0, Ticks - 1);
            if (_value == value) return;
            _value = value;
            Invalidate();
            ValueChanged?.Invoke();
        }
    }

    public event Action? ValueChanged;

    public FlatSlider()
    {
        Height = 24;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        var theme = WinFormsThemeService.Current;
        if (theme is not null) theme.ThemeApplied += () => { if (IsHandleCreated) Invalidate(); };
    }

    private int ValueFromX(int x)
    {
        if (Width < 20) return _value;
        double t = Math.Clamp(x / (double)(Width - 10), 0, 1);
        return (int)Math.Round(t * (Ticks - 1));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _dragging = true;
            Capture = true;
            Value = ValueFromX(e.X);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging) Value = ValueFromX(e.X);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragging)
        {
            _dragging = false;
            Capture = false;
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var t = WinFormsThemeService.Current;
        g.Clear(Parent?.BackColor ?? Color.FromArgb(14, 22, 40));

        int midY = Height / 2;
        int left = 5, right = Width - 5;
        int thumbX = left + (right - left) * _value / (Ticks - 1);

        // дорожка
        using (var track = new SolidBrush(t?.Get("B.Outline") ?? Color.FromArgb(42, 59, 92)))
            g.FillRectangle(track, left, midY - 3, right - left, 6);
        // заполнение до thumb
        using (var fill = new SolidBrush(t?.Get("B.Primary") ?? Color.FromArgb(59, 130, 246)))
            g.FillRectangle(fill, left, midY - 3, Math.Max(0, thumbX - left), 6);
        // тики
        using (var tick = new SolidBrush(t?.Get("B.OutlineStrong") ?? Color.FromArgb(61, 83, 124)))
            for (int i = 0; i < Ticks; i++)
            {
                int x = left + (right - left) * i / (Ticks - 1);
                g.FillRectangle(tick, x - 1, midY + 8, 2, 4);
            }
        // thumb
        using (var thumb = new SolidBrush(t?.Get("B.Primary") ?? Color.FromArgb(59, 130, 246)))
            g.FillEllipse(thumb, thumbX - 7, midY - 7, 14, 14);
        using (var ring = new Pen(t?.Get("B.Text") ?? Color.FromArgb(230, 237, 247), 1.5f))
            g.DrawEllipse(ring, thumbX - 7, midY - 7, 14, 14);
    }
}
