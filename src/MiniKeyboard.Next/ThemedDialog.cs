using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// База модальных диалогов в теме приложения: без системного заголовка —
/// свой title bar (фон MenuBg, подпись, кнопка ×), перетаскивание, цвета текущей
/// темы. Иначе системный заголовок/MessageBox остаётся светлым в тёмной теме.
/// </summary>
public abstract class ThemedDialog : Form
{
    // protected: производные формы переношу́т его в конец Controls
    // (WinForms докирует с конца — иначе title bar уезжает под контент)
    protected readonly Panel _titleBar = new() { Dock = DockStyle.Top, Height = 32 };
    protected readonly Label _titleLabel = new() { AutoSize = true, Location = new Point(12, 7) };
    private readonly Button _btnClose = new() { Size = new Size(46, 32), FlatStyle = FlatStyle.Flat, TabStop = false };

    protected ThemedDialog(string title)
    {
        FormBorderStyle = FormBorderStyle.None;   // без системного (не темизируемого) заголовка
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.75f);
        // 1px контрастная рамка: форма красится в цвет рамки, Padding отступает
        // детей — кольцо видно, окно не сливается с фоном другого окна
        Padding = new Padding(1);

        _titleLabel.Text = title;
        Text = title;   // заголовок окна для UIA/диспетчера задач (FormBorderStyle.None)

        _btnClose.FlatAppearance.BorderSize = 0;
        _btnClose.Cursor = Cursors.Hand;
        _btnClose.Paint += (_, e) => DrawCloseGlyph(e.Graphics, _btnClose);
        // все диалоги модальные → установка DialogResult закрывает ShowDialog
        _btnClose.Click += (_, _) => DialogResult = DialogResult.Cancel;

        _titleBar.Controls.Add(_titleLabel);
        _titleBar.Controls.Add(_btnClose);
        Controls.Add(_titleBar);

        // перетаскивание за заголовок
        foreach (var c in new Control[] { _titleBar, _titleLabel })
            c.MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN,
                    (IntPtr)NativeMethods.HTCAPTION, IntPtr.Zero);
            };

        BackColor = ThemeService.WindowBg;
        ForeColor = ThemeService.Text;
    }

    /// <summary>
    /// Применить тему ко всему диалогу и вернуть title bar его цвета
    /// (ThemeService.Apply перекрасил бы панель в WindowBg).
    /// Вызывать в конце конструктора производного класса.
    /// </summary>
    protected void ApplyDialogTheme()
    {
        ThemeService.Apply(this);
        BackColor = ThemeService.TextSecondary;   // цвет контрастной рамки (1px через Padding)
        ForeColor = ThemeService.Text;
        _titleBar.BackColor = ThemeService.MenuBg;
        _titleLabel.ForeColor = ThemeService.Text;
        _btnClose.BackColor = ThemeService.MenuBg;
        _btnClose.ForeColor = ThemeService.Text;
        _btnClose.FlatAppearance.MouseOverBackColor = ThemeService.Danger;
        _btnClose.FlatAppearance.MouseDownBackColor = ThemeService.Danger;
        _btnClose.Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        // от _titleBar.ClientSize: с Padding=1 у докинг-панели ширина на 2 меньше
        _btnClose.Location = new Point(_titleBar.ClientSize.Width - _btnClose.Width, 0);
    }

    private static void DrawCloseGlyph(Graphics g, Button b)
    {
        using var pen = new Pen(b.ForeColor, 1f);
        int cx = b.Width / 2, cy = b.Height / 2;
        g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5);
        g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5);
    }
}
