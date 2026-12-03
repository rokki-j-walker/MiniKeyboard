using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Блок модификаторов (аналог FunKey) — ПОСТОЯННЫЙ блок снизу под каталогом,
/// виден всегда, независимо от вкладки (MK-53).
/// Одиночные и комбинации; Shift + символы — коды из FunKey оригинала.
/// </summary>
public sealed class FunPage : BasePage
{
    public FunPage(KeyState state, Action changed) : base(state, changed)
    {
        // одиночные модификаторы; id = подпись без «+» (так она хранится в назначении)
        var r1 = new RowPanel();
        foreach (var (label, mask) in new (string, byte)[]
        {
            ("Ctrl+", 0x01), ("Shift+", 0x02), ("Alt+", 0x04), ("Win+", 0x08),
            ("Right Ctrl+", 0x10), ("Right Shift+", 0x20), ("Right Alt+", 0x40), ("Right Win+", 0x80),
        })
        {
            var (l, m) = (label, mask);
            string id = l.TrimEnd('+');
            r1.Controls.Add(Mk(l, () => { State.AddModifier(m, id); Changed(); }, WidthOf(l), 34, id));
        }
        Controls.Add(r1);

        // комбинации — каждая ставит СВОИ биты (как FunKey оригинала), не все четыре.
        // id = все составляющие: подсветится, только если ВСЕ присутствуют в назначении.
        var r2 = new RowPanel();
        (string label, string[] names)[] combos =
        {
            ("Ctrl+Alt+",           new[] { "Ctrl", "Alt" }),
            ("Ctrl+Shift+",         new[] { "Ctrl", "Shift" }),
            ("Alt+Shift+",          new[] { "Alt", "Shift" }),
            ("Shift+Win+",          new[] { "Shift", "Win" }),
            ("Ctrl+Shift+Alt+",     new[] { "Ctrl", "Shift", "Alt" }),
            ("Ctrl+Alt+Win+",       new[] { "Ctrl", "Alt", "Win" }),
            ("Ctrl+Alt+Shift+Win+", new[] { "Ctrl", "Alt", "Shift", "Win" }),
        };
        foreach (var (label, names) in combos)
        {
            var (l, ns) = (label, names);
            r2.Controls.Add(Mk(l, () =>
            {
                // модификаторы пишутся по одному — как в оригинале (FunKey: |= бит, FunKeyChar, счётчик)
                foreach (var n in ns) State.AddModifier(MaskOf(n), n);
                Changed();
            }, WidthOf(l), 34, ns));
        }
        Controls.Add(r2);

        // Shift + цифры/знаки — коды взяты из FunKey оригинала (KEY_Shift_And_1…21).
        // Ширина 36: 21 кнопка × (36+4) = 840 ≤ 870 — весь ряд в одну строку
        var r3 = new RowPanel();
        string[] labels = { "～", "！", "@", "#", "$", "%", "∧", "＆", "*", "(", ")", "￣", "＋", "{", "}", "|", "：", "＂", "＜", "＞", "？" };
        byte[] codes = { 53, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 45, 46, 47, 48, 49, 51, 52, 54, 55, 56 };
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            r3.Controls.Add(Mk(labels[idx], () =>
            {
                State.AddModifier(0x02, "Shift");
                State.AddKey(codes[idx], labels[idx]);
                Changed();
            }, 36, 34, labels[idx]));
        }
        Controls.Add(r3);
    }

    /// <summary>
    /// Ширина кнопки по тексту (+14 на рамку/отступ) — без обрезки подписи.
    /// Шрифт задаём явно: Font контрола до привязки к окну — не шрифт формы,
    /// замер «не тем» шрифтом даёт узкие кнопки и обрезку (MK-53).
    /// </summary>
    private int WidthOf(string text)
    {
        using var font = new Font("Segoe UI", 9.75f);
        return TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.SingleLine).Width + 14;
    }

    private static byte MaskOf(string name) => name switch
    {
        "Ctrl" => 0x01,
        "Shift" => 0x02,
        "Alt" => 0x04,
        "Win" => 0x08,
        _ => 0,
    };
}
