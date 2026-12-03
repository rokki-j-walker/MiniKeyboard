using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Страница Mouse (аналог MouseKey): тип |= 3,
/// байты [0..3] = кнопка/колесо, [4] = модификатор (0/1=Ctrl/2=Shift/4=Alt).
/// </summary>
public sealed class MousePage : BasePage
{
    public MousePage(KeyState state, Action changed) : base(state, changed)
    {
        var r = new RowPanel();
        (string label, byte b0, byte b1, byte b2, byte b3, byte b4)[] items =
        {
            ("Mouse Left",    1, 0, 0, 0, 0),
            ("Mouse Right",   2, 0, 0, 0, 0),
            ("Mouse Centre",  4, 0, 0, 0, 0),
            ("Mouse wheel Up",   0, 0, 0, 1, 0),
            ("Mouse wheel Down", 0, 0, 0, 255, 0),
            ("Ctrl + Mouse wheel Up",   0, 0, 0, 1, 1),
            ("Ctrl + Mouse wheel Down", 0, 0, 0, 255, 1),
            ("Shift + Mouse wheel Up",   0, 0, 0, 1, 2),
            ("Shift + Mouse wheel Down", 0, 0, 0, 255, 2),
            ("Alt + Mouse wheel Up",   0, 0, 0, 1, 4),
            ("Alt + Mouse wheel Down", 0, 0, 0, 255, 4),
        };
        foreach (var it in items)
        {
            var (label, b0, b1, b2, b3, b4) = it;
            r.Controls.Add(Mk(label, () => { State.AddMouse(b0, b1, b2, b3, b4, label); Changed(); }, 150));
        }
        Controls.Add(r);
    }
}
