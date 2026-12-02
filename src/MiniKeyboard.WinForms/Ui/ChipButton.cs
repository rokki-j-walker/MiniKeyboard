namespace MiniKeyboard.WinForms.Ui;

/// <summary>Чип-переключатель (слои, модификаторы, категории): скругление 14, заливка Primary при checked.</summary>
public sealed class ChipButton : Button
{
    public bool Checked { get; set; }

    private bool _hover;
    private bool _pressed;

    public ChipButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        ForeColor = Color.FromArgb(143, 163, 191);
        Cursor = Cursors.Hand;
        TabStop = false;
        UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

        var theme = WinFormsThemeService.Current;
        if (theme is not null) theme.ThemeApplied += () => { if (IsHandleCreated) Invalidate(); };
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var t = WinFormsThemeService.Current;
        var clear = BackColor.A == 255 ? BackColor : Parent?.BackColor ?? Color.FromArgb(14, 22, 40);
        g.Clear(clear);

        Color bg, border, text;
        if (Checked)
        {
            bg = t?.Get("B.Primary") ?? Color.FromArgb(59, 130, 246);
            border = bg;
            text = Color.White;
        }
        else
        {
            bg = _pressed ? (t?.Get("B.Pressed") ?? Color.FromArgb(51, 255, 255, 255))
                : _hover ? (t?.Get("B.SurfaceAlt") ?? Color.FromArgb(28, 41, 71)) : Color.Transparent;
            border = _hover ? (t?.Get("B.OutlineStrong") ?? Color.FromArgb(61, 83, 124))
                : (t?.Get("B.Outline") ?? Color.FromArgb(42, 59, 92));
            text = Enabled ? (t?.Get("B.TextSecondary") ?? Color.FromArgb(143, 163, 191))
                : (t?.Get("B.Disabled") ?? Color.FromArgb(72, 88, 122));
        }

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width < 4 || rect.Height < 4) return;
        float r = Math.Min(14, Math.Min(rect.Width, rect.Height) / 2f);
        using var path = CardPanel.RoundedRect(rect, (int)r);
        if (bg != Color.Transparent)
        {
            using var bgBrush = new SolidBrush(bg);
            g.FillPath(bgBrush, path);
        }
        using var pen = new Pen(border);
        g.DrawPath(pen, path);

        TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
