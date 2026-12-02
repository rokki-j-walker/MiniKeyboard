using MiniKeyboard.Services;
using MiniKeyboard.Models;

namespace MiniKeyboard.Abstractions;

/// <summary>Устройство HID (MK-22): подключение, кандидаты, запись отчётов.</summary>
public interface IDeviceService
{
    bool IsConnected { get; }
    string? DevicePath { get; }

    event Action<string>? Log;
    event Action<bool>? ConnectionChanged;

    void Tick();
    void SetBusy(bool busy);
    bool WritePayload(byte[] payload);
    List<DeviceService.DeviceCandidate> GetCandidates();
    void SelectDevice(string path);
    void Dispose();
}
