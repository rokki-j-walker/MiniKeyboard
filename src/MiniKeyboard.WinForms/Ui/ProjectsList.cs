using MiniKeyboard.ViewModels;

namespace MiniKeyboard.WinForms.Ui;

/// <summary>
/// Список проектов (owner-draw): имя + шаблон, выделение, подсветка наведения.
/// Один нативный ListBox вместо WPF-ItemsControl.
/// </summary>
public sealed class ProjectsList : ListBox
{
    private int _hover = -1;

    public ProjectsList()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 44; // MK-11: 36 не хватало — вторая строка наезжала на соседний элемент
        BorderStyle = BorderStyle.None;
        BackColor = Color.FromArgb(14, 22, 40); // B.WindowBg (тёмная база; тема обновит)
        ForeColor = Color.FromArgb(230, 237, 247);
        IntegralHeight = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

        MouseMove += (_, e) =>
        {
            int idx = IndexFromPoint(e.Location);
            if (idx != _hover) { _hover = idx; Invalidate(); }
        };
        MouseLeave += (_, _) => { _hover = -1; Invalidate(); };
    }

    /// <summary>Тема применена — перекрасить фон.</summary>
    public void ApplyTheme()
    {
        var t = WinFormsThemeService.Current;
        if (t is null) return;
        BackColor = t.Get("B.WindowBg");
        ForeColor = t.Get("B.Text");
        Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var g = e.Graphics;

        var t = WinFormsThemeService.Current;
        var sel = (e.State & DrawItemState.Selected) != 0;
        var back = sel ? (t?.Get("B.Selection") ?? Color.FromArgb(36, 64, 110))
            : e.Index == _hover ? (t?.Get("B.SurfaceAlt") ?? Color.FromArgb(28, 41, 71))
            : BackColor;

        using (var b = new SolidBrush(back))
            g.FillRectangle(b, e.Bounds);

        if (Items[e.Index] is not ProjectItemVM item) return;

        // MK-11: две строки с запасом внутри ItemHeight=44 (без наезда)
        var nameRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 5, e.Bounds.Width - 16, 18);
        var tplRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 24, e.Bounds.Width - 16, 15);

        TextRenderer.DrawText(g, item.Name, Font, nameRect, ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        var capFont = new Font(Font.FontFamily, 9f);
        try
        {
            TextRenderer.DrawText(g, MiniKeyboard.Services.LangService.T(item.TemplateName), capFont, tplRect,
                t?.Get("B.TextSecondary") ?? Color.FromArgb(143, 163, 191),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
        finally { capFont.Dispose(); }
    }
}
