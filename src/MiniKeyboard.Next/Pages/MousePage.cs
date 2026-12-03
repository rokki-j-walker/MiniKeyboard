using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Страница Mouse (аналог MouseKey): тип |= 3.
/// Кнопки/колесо пишут 4 байта (b0..b3), с модификатором — 5-й (b4):
/// значения сверены с декомпиляцией MouseKey.cs.
/// </summary>
public sealed class MousePage : BasePage
{
    public MousePage(KeyState state, Action changed) : base(state, changed)
    {
        var r = new RowPanel();
        (string label, byte[] bytes)[] items =
        {
            ("Mouse Left",              new byte[] { 1, 0, 0, 0 }),
            ("Mouse Right",             new byte[] { 2, 0, 0, 0 }),
            ("Mouse Centre",            new byte[] { 4, 0, 0, 0 }),
            ("Mouse wheel Up",          new byte[] { 0, 0, 0, 1 }),
            ("Mouse wheel Down",        new byte[] { 0, 0, 0, 255 }),
            ("Ctrl + Mouse wheel Up",   new byte[] { 0, 0, 0, 1, 1 }),
            ("Ctrl + Mouse wheel Down", new byte[] { 0, 0, 0, 255, 1 }),
            ("Shift + Mouse wheel Up",   new byte[] { 0, 0, 0, 1, 2 }),
            ("Shift + Mouse wheel Down", new byte[] { 0, 0, 0, 255, 2 }),
            ("Alt + Mouse wheel Up",     new byte[] { 0, 0, 0, 1, 4 }),
            ("Alt + Mouse wheel Down",   new byte[] { 0, 0, 0, 255, 4 }),
        };
        foreach (var it in items)
        {
            var (label, bytes) = it;
            r.Controls.Add(Mk(label, () => { State.AddMouse(bytes, label); Changed(); }, 150));
        }
        Controls.Add(r);
    }
}
