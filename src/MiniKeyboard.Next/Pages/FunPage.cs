using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Блок модификаторов (аналог FunKey) — ПОСТОЯННЫЙ блок снизу под каталогом,
/// виден всегда, независимо от вкладки (MK-53).
/// MK-59 (указание заказчика): только базовые одиночные модификаторы —
/// готовые комбинации («Ctrl+Shift+»…) убраны (собираются кликами подряд),
/// Shift+символы убраны («вообще не нужны»).
/// Каждая кнопка ставит СВОЙ бит (|=, как FunKey оригинала).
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
}
