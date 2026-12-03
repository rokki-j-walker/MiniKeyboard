using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Страница Multimedia (аналог MULKey): коды различаются по ReportID —
/// рабочий (3): Play=205, Prev=182, Next=181, Mute=226?, Vol+=179?…
/// (значения из декомпиляции оригинала для ReportID=3 — ветка else).
/// </summary>
public sealed class MediaPage : BasePage
{
    public MediaPage(KeyState state, Action changed) : base(state, changed)
    {
        var r = new RowPanel();
        // (подпись, код для ReportID 0, код для ReportID 2, код для рабочего ReportID)
        (string label, byte c0, byte c2, byte c3)[] items =
        {
            ("Play/Pause", 64, 4, 205),
            ("Prev Song", 128, 11, 182),
            ("Next Song", 0, 1, 181),
            ("Mute", 0, 0, 226),
            ("Volume+", 0, 0, 179),
            ("Volume-", 0, 0, 180),
        };
        foreach (var it in items)
        {
            var (label, c0, c2, c3) = it;
            r.Controls.Add(Mk(label, () => { State.AddMedia(3, c0, c2, label); Changed(); }, 110));
        }
        Controls.Add(r);
    }
}
