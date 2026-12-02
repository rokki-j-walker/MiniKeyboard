namespace MiniKeyboard.Abstractions;

/// <summary>Наблюдатель «что устройство шлёт само» — сверка (MK-22).</summary>
public interface IObserverService
{
    event Action<string, string, string>? Observed;

    void Init(IntPtr hwnd);
    void Tick();
    void OnRawInput(IntPtr lParam);
    void InvalidateDeviceCache();
    void Dispose();
}
