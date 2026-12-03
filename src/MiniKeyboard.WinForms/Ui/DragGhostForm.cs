namespace MiniKeyboard.WinForms.Ui;

/// <summary>
/// «Призрак» перетаскивания: безрамочная topmost-форма, следует за курсором.
/// Управляется из GiveFeedback (MoveGhost) — следует за курсором.
/// </summary>
public sealed class DragGhostForm : Form
{
    private readonly Label _label;

    // призрак не должен забирать фокус во время перетаскивания
    protected override bool ShowWithoutActivation => true;

    public DragGhostForm(string text)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Opacity = 0.92;
        BackColor = Color.FromArgb(28, 41, 71); // B.SurfaceAlt
        ForeColor = Color.FromArgb(230, 237, 247); // B.Text
        Size = new Size(10, 10); // подгонится по тексту

        _label = new Label
        {
            Text = text,
            AutoSize = true,
            BackColor = Color.Transparent,
            ForeColor = this.ForeColor,
            Font = new Font("Segoe UI", 9.75f),
            Padding = new Padding(10, 6, 10, 6),
        };
        Controls.Add(_label);

        // рамка Primary
        Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(59, 130, 246), 1.5f);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            path.AddArc(r.X, r.Y, 12, 12, 180, 90);
            path.AddArc(r.Right - 12, r.Y, 12, 12, 270, 90);
            path.AddArc(r.Right - 12, r.Bottom - 12, 12, 12, 0, 90);
            path.AddArc(r.X, r.Bottom - 12, 12, 12, 90, 90);
            path.CloseFigure();
            e.Graphics.DrawPath(pen, path);
        };

        _label.TextChanged += (_, _) =>
        {
            Size = _label.PreferredSize;
            Invalidate();
        };
        Size = _label.PreferredSize;
    }

    /// <summary>Следовать за курсором (вызывается из GiveFeedback/MoveGhost).</summary>
    public void Follow()
    {
        var p = Cursor.Position;
        Location = new Point(p.X + 14, p.Y + 10);
    }
}
