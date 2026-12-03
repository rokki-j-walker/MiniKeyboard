using System.Drawing.Drawing2D;

namespace MiniKeyboard.WinForms.Ui;

/// <summary>
/// Плоская кнопка в стиле темы (owner-draw): Primary/Default/Ghost/Danger/TitleBar/TitleBarClose.
/// Цвета берёт из <see cref="WinFormsThemeService.Current"/> и перерисовывается при смене темы.
/// </summary>
public sealed class FlatButton : Button
{
    public enum Variant { Primary, Default, Ghost, Danger, TitleBar, TitleBarClose }

    public Variant Style { get; set; } = Variant.Default;
    public int CornerRadius { get; set; } = 6;

    private bool _hover;
    private bool _pressed;

    public FlatButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        ForeColor = Color.White;
        Cursor = Cursors.Hand;
        TabStop = false;
        UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

        var theme = WinFormsThemeService.Current;
        if (theme is not null) theme.ThemeApplied += OnThemeApplied;
    }

    private void OnThemeApplied()
    {
        if (IsHandleCreated) Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

    private static Color T(string token)
        => WinFormsThemeService.Current?.Get(token) ?? Color.Black;

    private static Color Blend(Color over, Color under, int alpha)
    {
        double a = alpha / 255.0;
        return Color.FromArgb(
            (int)(over.R * a + under.R * (1 - a)),
            (int)(over.G * a + under.G * (1 - a)),
            (int)(over.B * a + under.B * (1 - a)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // прозрачный фон: заливаем цветом родителя (g.Clear(Transparent) даёт чёрный)
        var clear = BackColor.A == 255 ? BackColor : Parent?.BackColor ?? Color.FromArgb(255, 14, 22, 40);
        g.Clear(clear);

        Color bg = Color.Transparent, border = Color.Transparent, text;

        switch (Style)
        {
            case Variant.Primary:
                bg = _pressed ? Blend(Color.Black, T("B.Primary"), 60)
                    : _hover ? T("B.PrimaryHover") : T("B.Primary");
                border = bg;
                text = Color.White;
                break;
            case Variant.Default:
                bg = _pressed ? Blend(Color.Black, T("B.SurfaceAlt"), 40)
                    : _hover ? Blend(Color.White, T("B.SurfaceAlt"), 24) : T("B.SurfaceAlt");
                border = T("B.Outline");
                text = T("B.Text");
                break;
            case Variant.Ghost:
                bg = _pressed ? T("B.Pressed") : _hover ? T("B.Hover") : Color.Transparent;
                text = T("B.TextSecondary");
                break;
            case Variant.Danger:
                if (_hover)
                {
                    bg = T("B.Danger");
                    text = Color.White;
                }
                else
                {
                    text = T("B.Danger");
                }
                border = T("B.Danger");
                break;
            case Variant.TitleBar:
                bg = _pressed ? T("B.Pressed") : _hover ? T("B.Hover") : Color.Transparent;
                text = T("B.Text");
                break;
            case Variant.TitleBarClose:
                if (_hover)
                {
                    bg = _pressed ? Color.FromArgb(197, 15, 31) : Color.FromArgb(232, 17, 35);
                    text = Color.White;
                }
                else text = T("B.Text");
                break;
            default:
                text = T("B.Text");
                break;
        }

        if (!Enabled)
        {
            // приглушение цвета (примерно как opacity=0.45)
            if (bg.A == 255 || bg != Color.Transparent) bg = Blend(Color.Black, bg, 115);
            text = Blend(Color.Black, text, 115);
        }

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width < 2 || rect.Height < 2) return;

        using var path = RoundedRect(rect, Math.Min(CornerRadius, Math.Min(rect.Width, rect.Height) / 2));
        if (bg.A > 0 && bg != Color.Transparent)
        {
            using var bgBrush = new SolidBrush(bg);
            g.FillPath(bgBrush, path);
        }
        if (border.A > 0 && border != Color.Transparent)
        {
            using var pen = new Pen(border, 1f);
            g.DrawPath(pen, path);
        }

        var textColor = Enabled ? text : text;
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private static GraphicsPath RoundedRect(Rectangle r, float radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0.5f)
        {
            path.AddRectangle(r);
            path.CloseFigure();
            return path;
        }
        float d = radius * 2f;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
