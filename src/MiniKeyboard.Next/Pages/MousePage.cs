using MiniKeyboard.Next.Core;
using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Страница Mouse (аналог MouseKey): тип |= 3.
/// Состав — по указанию заказчика (MK-56): клик левой, клик правой, клик по
/// колесу, скролл +, скролл −. Кнопки/колесо пишут 4 байта (b0..b3) —
/// значения сверены с декомпиляцией MouseKey.cs.
/// Отображение — через T(); в назначение (KeyChar) пишется EN-id,
/// чтобы подсветка и Summary не зависели от языка.
/// </summary>
public sealed class MousePage : BasePage
{
    private readonly List<(Button Button, string Id)> _items = new();

    public MousePage(KeyState state, Action changed) : base(state, changed)
    {
        var r = new RowPanel();
        // (EN-id = стабильный ключ перевода, байты как в MouseKey оригинала)
        (string id, byte[] bytes)[] items =
        {
            ("Left click",   new byte[] { 1, 0, 0, 0 }),
            ("Right click",  new byte[] { 2, 0, 0, 0 }),
            ("Middle click", new byte[] { 4, 0, 0, 0 }),
            ("Wheel up",     new byte[] { 0, 0, 0, 1 }),
            ("Wheel down",   new byte[] { 0, 0, 0, 255 }),
        };
        foreach (var it in items)
        {
            var (id, bytes) = it;
            string show = LangService.T(id); // подпись на текущем языке
            // id — явно: по умолчанию Mk взял бы переведённый текст и сломал бы подсветку/Summary
            // ширина по замеру текста: RU «Клик по колесу» = 129 px — фикс 130 обрезал (MK-56)
            var b = Mk(show, () => { State.AddMouse(bytes, id); Changed(); }, WidthOf(show), 40, id);
            _items.Add((b, id));
            r.Controls.Add(b);
        }
        Controls.Add(r);
    }

    /// <summary>Ширина по тексту (+24 на рамку/отступ), шрифт явный — Font до привязки к окну не тот.</summary>
    private static int WidthOf(string text)
    {
        using var font = new Font("Segoe UI", 9.75f);
        return TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.SingleLine).Width + 24;
    }

    /// <summary>Страница живёт в кэше (MK-54) — при смене языка перечитываем подписи и ширины.</summary>
    public override void ApplyLanguage()
    {
        foreach (var (b, id) in _items)
        {
            b.Text = LangService.T(id);
            b.Width = WidthOf(b.Text);
        }
    }
}
