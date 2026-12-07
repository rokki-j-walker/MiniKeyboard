using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// Модальное окно с прогрессбаром на время заливки на устройство (MK-53).
/// Показывается для Download и для авто-записи слоя; UI заблокирован до завершения.
/// Темизировано (MK-68) — общий title bar вместо системного.
/// </summary>
public sealed class FlashForm : ThemedDialog
{
    private readonly ProgressBar _bar = new()
    {
        Location = new Point(20, 76), // 44 + 32 (title bar)
        Size = new Size(380, 22),
        Style = ProgressBarStyle.Continuous,
    };
    private readonly Label _stage = new()
    {
        AutoSize = false,
        Location = new Point(20, 48),
        Size = new Size(380, 22),
        TextAlign = ContentAlignment.MiddleLeft,
    };

    private bool _ok;

    private FlashForm(string title) : base(title)
    {
        ClientSize = new Size(420, 142); // 110 + 32 (title bar)
        Controls.Add(_stage);
        Controls.Add(_bar);
        ApplyDialogTheme();
        _stage.ForeColor = ThemeService.Text;
    }

    /// <summary>
    /// Показать прогресс и выполнить работу в фоне.
    /// work получает отчёт (процент 0–100, текст этапа) и возвращает успех.
    /// </summary>
    public static bool Run(IWin32Window owner, string title, Func<Action<int, string>, bool> work)
    {
        using var f = new FlashForm(title);
        f.Shown += (_, _) =>
        {
            Task.Run(() =>
            {
                bool ok;
                try
                {
                    ok = work((p, s) =>
                    {
                        try
                        {
                            if (f.IsHandleCreated && !f.IsDisposed)
                                f.BeginInvoke(() => f.Report(p, s));
                        }
                        catch { /* окно закрывается */ }
                    });
                }
                catch { ok = false; }
                try
                {
                    if (f.IsHandleCreated && !f.IsDisposed)
                        f.BeginInvoke(() => { f._ok = ok; f.Close(); });
                }
                catch { }
            });
        };
        f.ShowDialog(owner);
        return f._ok;
    }

    private void Report(int percent, string stage)
    {
        _bar.Value = Math.Clamp(percent, 0, 100);
        _stage.Text = stage;
    }
}
