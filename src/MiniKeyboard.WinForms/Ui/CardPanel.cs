using System.Drawing.Drawing2D;

namespace MiniKeyboard.WinForms.Ui;

/// <summary>Карточка со скруглённой рамкой (аналог WPF Card): фон Surface, обводка Outline.</summary>
public class CardPanel : Panel
{
    public CardPanel()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var theme = WinFormsThemeService.Current;
        var surface = theme?.Get("B.Surface") ?? Color.FromArgb(22, 33, 58);
        var outline = theme?.Get("B.Outline") ?? Color.FromArgb(42, 59, 92);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width < 4 || rect.Height < 4) return;

        const int radius = 8;
        using var path = RoundedRect(rect, radius);
        using var bg = new SolidBrush(surface);
        g.FillPath(bg, path);
        using var pen = new Pen(outline, 1f);
        g.DrawPath(pen, path);
    }

    internal static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2f;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
