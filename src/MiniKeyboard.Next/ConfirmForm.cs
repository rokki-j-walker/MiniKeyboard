using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// Темизированный диалог подтверждения Да/Нет/Отмена — вместо
/// системного MessageBox, который не подчиняется теме приложения.
/// </summary>
public sealed class ConfirmForm : ThemedDialog
{
    private readonly Label _msg = new()
    {
        AutoSize = true,
        MaximumSize = new Size(428, 0), // перенос по ширине, высота сама
        Location = new Point(16, 66),   // +20 под title bar высоты 52
    };

    private ConfirmForm(string message, string title) : base(title)
    {
        ClientSize = new Size(460, 166); // +20 под title bar высоты 52 (дизайн Reframe)
        _msg.Text = message;
        Controls.Add(_msg);

        int y = 124;   // +20: содержимое ниже нового (высокого) заголовка
        var yes = new Button
        {
            Text = LangService.T("Yes"),
            DialogResult = DialogResult.Yes,
            Location = new Point(166, y),
            Size = new Size(86, 30),
            FlatStyle = FlatStyle.Flat,
        };
        var no = new Button
        {
            Text = LangService.T("No"),
            DialogResult = DialogResult.No,
            Location = new Point(260, y),
            Size = new Size(86, 30),
            FlatStyle = FlatStyle.Flat,
        };
        var cancel = new Button
        {
            Text = LangService.T("Cancel"),
            DialogResult = DialogResult.Cancel,
            Location = new Point(354, y),
            Size = new Size(86, 30),
            FlatStyle = FlatStyle.Flat,
        };
        Controls.Add(yes);
        Controls.Add(no);
        Controls.Add(cancel);
        AcceptButton = yes;    // Enter = Да
        CancelButton = cancel; // Esc = Отмена

        ApplyDialogTheme();
        ThemeService.StyleAccent(yes);
        ThemeService.StyleFlat(no, ThemeService.KeyIdle);
        ThemeService.StyleFlat(cancel, ThemeService.KeyIdle);
    }

    /// <summary>Показать модальный вопрос. Возвращает Yes / No / Cancel.</summary>
    public static DialogResult Ask(IWin32Window owner, string message, string title)
    {
        using var f = new ConfirmForm(message, title);
        return f.ShowDialog(owner);
    }
}
