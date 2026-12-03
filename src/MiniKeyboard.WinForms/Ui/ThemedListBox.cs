namespace MiniKeyboard.WinForms.Ui;

/// <summary>
/// ListBox с тёмным owner-draw выбором (MK-25): системный синий selection
/// заменяется на цвета темы (B.Selection / B.SurfaceAlt для hover).
/// </summary>
public sealed class ThemedListBox : ListBox
{
    private int _hover = -1;

    /// <summary>Переводить текст элементов через LangService (MK-41: шаблоны, состав).</summary>
    public bool TranslateItems { get; set; }

    public ThemedListBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 24;
        IntegralHeight = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

        MouseMove += (_, e) =>
        {
            int idx = IndexFromPoint(e.Location);
            if (idx != _hover) { _hover = idx; Invalidate(); }
        };
        MouseLeave += (_, _) => { _hover = -1; Invalidate(); };
    }

    public void ApplyTheme()
    {
        var t = WinFormsThemeService.Current;
        if (t is null) return;
        BackColor = t.Get("B.Input");
        ForeColor = t.Get("B.Text");
        Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var g = e.Graphics;

        var t = WinFormsThemeService.Current;
        bool sel = (e.State & DrawItemState.Selected) != 0;
        var back = sel ? (t?.Get("B.Selection") ?? Color.FromArgb(36, 64, 110))
            : e.Index == _hover ? (t?.Get("B.SurfaceAlt") ?? Color.FromArgb(28, 41, 71))
            : BackColor;

        using (var b = new SolidBrush(back))
            g.FillRectangle(b, e.Bounds);

        string text = GetItemText(Items[e.Index]) ?? ""; // учитывает DisplayMember
        if (TranslateItems) text = MiniKeyboard.Services.LangService.T(text); // MK-41
        TextRenderer.DrawText(g, text, Font, e.Bounds,
            t?.Get("B.Text") ?? Color.FromArgb(230, 237, 247),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (sel)
        {
            // фокус-рамка (MK-14): видно при навигации с клавиатуры
            using var pen = new Pen(t?.Get("B.Primary") ?? Color.FromArgb(59, 130, 246));
            g.DrawRectangle(pen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
        }
    }
}
