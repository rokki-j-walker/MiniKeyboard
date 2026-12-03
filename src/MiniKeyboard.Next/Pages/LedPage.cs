using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>Страница LED (аналог LEDkey): номер 176, режим в байт 2.</summary>
public sealed class LedPage : BasePage
{
    public LedPage(KeyState state, Action changed) : base(state, changed)
    {
        var r = new RowPanel();
        for (int mode = 0; mode <= 2; mode++)
        {
            int m = mode;
            r.Controls.Add(Mk($"LED_Mode{m}", () => { State.SetLedMode(m); Changed(); }, 110));
        }
        Controls.Add(r);
    }
}
