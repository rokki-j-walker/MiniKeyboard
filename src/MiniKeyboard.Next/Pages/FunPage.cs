using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>Страница модификаторов (аналог FunKey): одиночные и комбинации.</summary>
public sealed class FunPage : BasePage
{
    public FunPage(KeyState state, Action changed) : base(state, changed)
    {
        // одиночные модификаторы
        var r1 = new RowPanel();
        foreach (var (label, mask) in new (string, byte)[]
        {
            ("Ctrl+", 0x01), ("Shift+", 0x02), ("Alt+", 0x04), ("Win+", 0x08),
            ("Right Ctrl+", 0x10), ("Right Shift+", 0x20), ("Right Alt+", 0x40), ("Right Win+", 0x80),
        })
        {
            var (l, m) = (label, mask);
            r1.Controls.Add(Mk(l, () => { State.AddModifier(m, l); Changed(); }, 110));
        }
        Controls.Add(r1);

        // комбинации
        var r2 = new RowPanel();
        foreach (var label in new[] { "Ctrl+Alt+", "Ctrl+Shift+", "Alt+Shift+", "Shift+Win+", "Ctrl+Shift+Alt+", "Ctrl+Alt+Win+", "Ctrl+Alt+Shift+Win+" })
        {
            var l = label;
            r2.Controls.Add(Mk(l, () =>
            {
                State.AddModifier(0x01, "Ctrl"); State.AddModifier(0x04, "Alt");
                State.AddModifier(0x02, "Shift"); State.AddModifier(0x08, "Win");
                Changed();
            }, 150));
        }
        Controls.Add(r2);

        // Shift + цифры/знаки (как в оригинале)
        var r3 = new RowPanel();
        string[] labels = { "～", "！", "@", "#", "$", "%", "∧", "＆", "*", "(", ")", "＃", "＋", "{", "}", "|", "：", "＂", "＜", "＞", "？" };
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            r3.Controls.Add(Mk(labels[idx], () =>
            {
                State.AddModifier(0x02, "Shift");
                State.AddKey((byte)(30 + (idx % 10)), labels[idx]);
                Changed();
            }, 46));
        }
        Controls.Add(r3);
    }
}
