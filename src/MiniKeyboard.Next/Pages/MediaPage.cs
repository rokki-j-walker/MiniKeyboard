using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Страница Multimedia (аналог MULKey): коды и слоты различаются по ReportID —
/// значения сверены с декомпиляцией MULKey.cs (для рабочего ReportID=3 — ветка else).
/// (label, code0, off0, code2, off2, code3)
/// </summary>
public sealed class MediaPage : BasePage
{
    public MediaPage(KeyState state, Action changed) : base(state, changed)
    {
        var r = new RowPanel();
        (string label, byte c0, int o0, byte c2, int o2, byte c3)[] items =
        {
            ("Play/Pause",   64, 0,   4, 1, 205),
            ("Prev Song",   128, 0,  11, 1, 182),
            ("Next Song",     1, 1,  10, 1, 181),
            ("Mute",          4, 0,   1, 1, 226),
            ("Volume+",       2, 0,  64, 0, 233),
            ("Volume-",       1, 0, 128, 0, 234),
        };
        foreach (var it in items)
        {
            var (label, c0, o0, c2, o2, c3) = it;
            r.Controls.Add(Mk(label, () =>
            {
                State.AddMedia(c0, o0, c2, o2, c3, label);
                Changed();
            }, 110));
        }
        Controls.Add(r);
    }
}
