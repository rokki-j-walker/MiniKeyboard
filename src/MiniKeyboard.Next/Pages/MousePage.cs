using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Страница Mouse (аналог MouseKey): тип |= 3.
/// Кнопки/колесо пишут 4 байта (b0..b3), с модификатором — 5-й (b4):
/// значения сверены с декомпиляцией MouseKey.cs.
/// Длинные подписи переносятся на две строки (иначе обрезаются — MK-53).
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
            ("Mouse wheel\nUp",          new byte[] { 0, 0, 0, 1 }),
            ("Mouse wheel\nDown",        new byte[] { 0, 0, 0, 255 }),
            ("Ctrl + Mouse\nwheel Up",   new byte[] { 0, 0, 0, 1, 1 }),
            ("Ctrl + Mouse\nwheel Down", new byte[] { 0, 0, 0, 255, 1 }),
            ("Shift + Mouse\nwheel Up",   new byte[] { 0, 0, 0, 1, 2 }),
            ("Shift + Mouse\nwheel Down", new byte[] { 0, 0, 0, 255, 2 }),
            ("Alt + Mouse\nwheel Up",     new byte[] { 0, 0, 0, 1, 4 }),
            ("Alt + Mouse\nwheel Down",   new byte[] { 0, 0, 0, 255, 4 }),
        };
        foreach (var it in items)
        {
            var (label, bytes) = it;
            // подпись для отображения — без переноса; она же id для подсветки
            string show = label.Replace("\n", " ");
            r.Controls.Add(Mk(label, () => { State.AddMouse(bytes, show); Changed(); }, 140, 46, show));
        }
        Controls.Add(r);
    }
}
