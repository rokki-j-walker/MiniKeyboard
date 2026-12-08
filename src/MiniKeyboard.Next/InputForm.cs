using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>Простой темизированный диалог ввода строки (имя предустановки), </summary>
public sealed class InputForm : ThemedDialog
{
    private readonly TextBox _box = new() { Location = new Point(16, 90), Size = new Size(300, 30) };

    private InputForm(string title, string label, string initial) : base(title)
    {
        ClientSize = new Size(332, 168); // +20 под title bar высоты 52 (дизайн Reframe)

        Controls.Add(new Label { AutoSize = true, Location = new Point(16, 66), Text = label });
        Controls.Add(_box);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(152, 126), Size = new Size(80, 30), FlatStyle = FlatStyle.Flat };
        var cancel = new Button { Text = LangService.T("Cancel"), DialogResult = DialogResult.Cancel, Location = new Point(240, 126), Size = new Size(80, 30), FlatStyle = FlatStyle.Flat };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        _box.Text = initial;
        ApplyDialogTheme();
        foreach (Control c in Controls)
            if (c is Button b) ThemeService.StyleFlat(b, ThemeService.KeyIdle);
    }

    /// <summary>Ввести строку. null — отмена.</summary>
    public static string? Ask(IWin32Window owner, string title, string label, string initial = "")
    {
        using var f = new InputForm(title, label, initial);
        return f.ShowDialog(owner) == DialogResult.OK ? f._box.Text.Trim() : null;
    }
}
