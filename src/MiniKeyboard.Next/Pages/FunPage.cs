using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Блок модификаторов (аналог FunKey) — ПОСТОЯННЫЙ блок снизу под каталогом,
/// виден всегда, независимо от вкладки.
/// Парные модификаторы разделены на левые/правые (LCtrl/RCtrl/…).
/// Каждый модификатор — переключатель: клик выбрал, повторный клик снял;
/// модификаторов может быть несколько (выбираются независимо от действия).
/// </summary>
public sealed class FunPage : BasePage
{
    public FunPage(KeyState state, Action changed) : base(state, changed)
    {
        // одиночные модификаторы; id = подпись, она же хранится в назначении
        var r1 = new RowPanel();
        foreach (var (label, mask) in new (string, byte)[]
        {
            ("LCtrl", 0x01), ("LShift", 0x02), ("LAlt", 0x04), ("LWin", 0x08),
            ("RCtrl", 0x10), ("RShift", 0x20), ("RAlt", 0x40), ("RWin", 0x80),
        })
        {
            var (l, m) = (label, mask);
            r1.Controls.Add(Mk(l, () => { State.AddModifier(m, l); Changed(); }, WidthOf(l), 40, l));
        }
        Controls.Add(r1);
    }

    /// <summary>
    /// Ширина кнопки по тексту (+14 на рамку/отступ) — без обрезки подписи.
    /// Шрифт задаём явно: Font контрола до привязки к окну — не шрифт формы,
    /// замер «не тем» шрифтом даёт узкие кнопки и обрезку.
    /// </summary>
    private int WidthOf(string text)
    {
        using var font = new Font("Segoe UI", 10.5f);
        return TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.SingleLine).Width + 14;
    }
}
