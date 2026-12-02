using System.Runtime.InteropServices;
using Microsoft.Win32;
using MiniKeyboard.Protocol;

namespace MiniKeyboard.Services;

/// <summary>
/// Устройство VID_1189&amp;PID_8890.
/// Обнаружение: реестр HKLM\SYSTEM\CurrentControlSet\Enum\HID → путь интерфейса
/// конструируется как \\?\HID#&lt;hw&gt;#&lt;instance&gt;#{HID-GUID} (способ проверен экспериментально).
/// Канал конфига — интерфейс MI_01 (usage page FF00). Запись: output-отчёт 65 байт, ReportID=3.
/// Детект отключения: «повисшее» overlapped-чтение — при отключении устройства завершается ошибкой.
/// </summary>
public sealed class DeviceService : IDisposable
{
    private const string DeviceHw = "VID_1189&PID_8890";
    private const string ConfigInterface = "MI_01";
    private const uint GenericReadWrite = 0xC0000000;
    private const uint FileShareReadWrite = 3;
    private const uint OpenExisting = 3;
    private const uint FileFlagOverlapped = 0x40000000;
    private const int ErrorIoPending = 997;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    private static readonly Guid HidGuid = new("4d1e55b2-f16f-11cf-88cb-001111000030");

    private IntPtr _handle = IntPtr.Zero;
    private IntPtr _readEvent;
    private byte[] _readBuf = new byte[65];
    private Overlapped _readOv;
    private bool _connected;

    public bool IsConnected => _connected;
    public string? DevicePath { get; private set; }

    /// <summary>Событие лога (строка).</summary>
    public event Action<string>? Log;

    /// <summary>Смена состояния подключения.</summary>
    public event Action<bool>? ConnectionChanged;

    [StructLayout(LayoutKind.Sequential)]
    private struct Overlapped
    {
        public IntPtr Internal;
        public IntPtr InternalHigh;
        public int Offset;
        public int OffsetHigh;
        public IntPtr hEvent;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateEvent(IntPtr sa, bool manualReset, bool initialState, IntPtr name);

    [DllImport("kernel32.dll")] private static extern bool ResetEvent(IntPtr h);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(IntPtr h, byte[] buf, int len, out uint n, ref Overlapped ov);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(IntPtr h, byte[] buf, int len, out uint n, ref Overlapped ov);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetOverlappedResult(IntPtr h, ref Overlapped ov, out uint n, bool wait);

    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr h, int ms);

    /// <summary>Вызывается по таймеру из UI: подключение/проверка живости.</summary>
    public void Tick()
    {
        if (!_connected) TryConnect();
        else CheckAlive();
    }

    private void TryConnect()
    {
        var path = FindConfigPath();
        if (path is null) return;

        var h = CreateFile(path, GenericReadWrite, FileShareReadWrite, IntPtr.Zero, OpenExisting, FileFlagOverlapped, IntPtr.Zero);
        if (h == InvalidHandleValue) return; // устройства нет — просто ждём

        // «повисшее» чтение: сигнал при отключении устройства
        var ev = CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
        var ov = new Overlapped { hEvent = ev };
        ResetEvent(ev);
        if (!ReadFile(h, _readBuf, 65, out _, ref ov) && Marshal.GetLastWin32Error() != ErrorIoPending)
        {
            CloseHandle(h);
            CloseHandle(ev);
            return;
        }

        // проба записи — подтверждаем канал конфига
        if (!WriteOn(h, BuildProbe(), out _))
        {
            CloseHandle(h);
            CloseHandle(ev);
            Log?.Invoke("Устройство найдено, но канал записи не открылся — повтор позже");
            return;
        }

        _handle = h;
        _readEvent = ev;
        _readOv = ov;
        DevicePath = path;
        _connected = true;
        Log?.Invoke($"Устройство подключено ({ShortPath(path)})");
        ConnectionChanged?.Invoke(true);
    }

    private void CheckAlive()
    {
        if (WaitForSingleObject(_readEvent, 0) != 0) return; // чтение ещё висит — всё ОК

        bool ok = GetOverlappedResult(_handle, ref _readOv, out uint n, false);
        if (ok && n > 0)
        {
            // устройство что-то прислало (vendor) — фиксируем и перевешиваем чтение
            var data = new byte[n];
            Array.Copy(_readBuf, data, (int)n);
            Log?.Invoke($"Ответ устройства: {BitConverter.ToString(data)}");
            ResetEvent(_readEvent);
            Array.Clear(_readBuf);
            if (ReadFile(_handle, _readBuf, 65, out _, ref _readOv)) return;
            var err = Marshal.GetLastWin32Error();
            if (err == ErrorIoPending) return;
        }
        else if (!ok && Marshal.GetLastWin32Error() == 995) return; // ERROR_IO_INCOMPLETE — не наше

        Disconnect("Устройство отключено");
    }

    private void Disconnect(string reason)
    {
        if (!_connected) return;
        _connected = false;
        if (_handle != IntPtr.Zero) { CloseHandle(_handle); _handle = IntPtr.Zero; }
        if (_readEvent != IntPtr.Zero) { CloseHandle(_readEvent); _readEvent = IntPtr.Zero; }
        DevicePath = null;
        Log?.Invoke(reason);
        ConnectionChanged?.Invoke(false);
    }

    /// <summary>Записать полезную нагрузку (≤8 байт) как output-отчёт 65 байт с ReportID=3.</summary>
    public bool WritePayload(byte[] payload)
    {
        if (!_connected) return false;
        var full = BuildReport(payload);
        if (!WriteOn(_handle, full, out uint written))
        {
            Log?.Invoke($"Ошибка записи: {Marshal.GetLastWin32Error()}");
            Disconnect("Запись не удалась — устройство отключено");
            return false;
        }
        return written == 65;
    }

    private static byte[] BuildReport(byte[] payload)
    {
        var full = new byte[65];
        full[0] = Pkt.ReportId;
        Array.Copy(payload, 0, full, 1, Math.Min(payload.Length, 64));
        return full;
    }

    private static byte[] BuildProbe() => BuildReport(Array.Empty<byte>());

    private static bool WriteOn(IntPtr handle, byte[] full, out uint written)
    {
        written = 0;
        var ev = CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
        try
        {
            var ov = new Overlapped { hEvent = ev };
            bool ok = WriteFile(handle, full, full.Length, out written, ref ov);
            if (!ok && Marshal.GetLastWin32Error() == ErrorIoPending)
            {
                WaitForSingleObject(ev, 2000);
                ok = GetOverlappedResult(handle, ref ov, out written, false);
            }
            return ok && written == full.Length;
        }
        finally { CloseHandle(ev); }
    }

    private static string? FindConfigPath()
    {
        try
        {
            using var hid = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\HID");
            if (hid is null) return null;
            string? fallback = null;
            foreach (var hwName in hid.GetSubKeyNames())
            {
                if (!hwName.Contains(DeviceHw, StringComparison.OrdinalIgnoreCase)) continue;
                using var hw = hid.OpenSubKey(hwName);
                if (hw is null) continue;
                foreach (var instance in hw.GetSubKeyNames())
                {
                    var path = MakePath(@"HID\" + hwName + @"\" + instance);
                    if (hwName.Contains(ConfigInterface, StringComparison.OrdinalIgnoreCase))
                        return path; // приоритет — канал конфига
                    fallback ??= path;
                }
            }
            return fallback;
        }
        catch { return null; }
    }

    private static string MakePath(string instanceId)
    {
        int bs = instanceId.LastIndexOf('\\');
        string hw = instanceId.Substring(0, bs).Replace('\\', '#');
        string inst = instanceId.Substring(bs + 1);
        return "\\\\?\\" + hw + "#" + inst + "#{" + HidGuid + "}";
    }

    private static string ShortPath(string path)
    {
        int i = path.IndexOf('#');
        return i > 0 ? path.Substring(2, Math.Min(46, path.Length - 2)) : path;
    }

    public void Dispose() => Disconnect("Служба остановлена");
}
