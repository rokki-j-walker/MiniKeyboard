using MiniKeyboard.Services;
using MiniKeyboard.Models;

namespace MiniKeyboard.Abstractions;

/// <summary>Заливка раскладки на устройство (MK-22).</summary>
public interface IFlashService
{
    FlashOutcome Flash(Project project, Action<int, int>? onProgress = null, CancellationToken ct = default);
    List<string> BuildPlan(Project project);
    FlashOutcome SendLed(int layer, int mode);
}
