using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>Простой диалог ввода строки (имя предустановки).</summary>
public sealed class InputForm : Form
{
    private readonly TextBox _box = new() { Location = new Point(16, 38), Size = new Size(300, 24) };

    private InputForm(string title, string label, string initial)
    {
        Text = title;
        ClientSize = new Size(332, 116);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9.75f);

        Controls.Add(new Label { AutoSize = true, Location = new Point(16, 14), Text = label });
        Controls.Add(_box);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(160, 74), Size = new Size(76, 28) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(244, 74), Size = new Size(76, 28) };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        _box.Text = initial;
        ThemeService.Apply(this);
        BackColor = ThemeService.WindowBg;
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
