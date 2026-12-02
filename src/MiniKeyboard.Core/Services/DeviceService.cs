using MiniKeyboard.Abstractions;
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
public sealed class DeviceService : IDeviceService, IDisposable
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
    private volatile bool _connected;

    // MK-02: все операции с handle под одним lock; пока идёт заливка (_busy),
    // UI-Tick вообще не трогает устройство — UI не блокируется на ожидании
    private readonly object _sync = new();
    private volatile bool _busy;

    public bool IsConnected => _connected;
    public string? DevicePath { get; private set; }

    /// <summary>Заливка активна: Tick пропускает шаг (MK-02).</summary>
    public void SetBusy(bool busy) => _busy = busy;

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
        if (_busy) return; // идёт заливка — не мешаем и не блокируем UI (MK-02)
        lock (_sync)
        {
            if (!_connected) TryConnect();
            else CheckAlive();
        }
    }

    private bool _diagNoPathLogged;
    private bool _diagOpenFailedLogged;

    private void TryConnect()
    {
        try
        {
            var paths = FindConfigPaths();
            if (paths.Count == 0)
            {
                if (!_diagNoPathLogged)
                {
                    _diagNoPathLogged = true;
                    Log?.Invoke("Диаг: интерфейс VID_1189&PID_8890&MI_01 не найден в реестре Enum\\HID");
                }
                return;
            }
            _diagNoPathLogged = false;

            foreach (var path in paths)
            {
                var h = CreateFile(path, GenericReadWrite, FileShareReadWrite, IntPtr.Zero, OpenExisting, FileFlagOverlapped, IntPtr.Zero);
                if (h == InvalidHandleValue)
                    continue; // «призрачный» инстанс старого порта — пробуем следующий

                // «повисшее» чтение: сигнал при отключении устройства
                var ev = CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
                var ov = new Overlapped { hEvent = ev };
                ResetEvent(ev);
                if (!ReadFile(h, _readBuf, 65, out _, ref ov) && Marshal.GetLastWin32Error() != ErrorIoPending)
                {
                    CloseHandle(h);
                    CloseHandle(ev);
                    continue;
                }

                // проба записи — подтверждаем канал конфига
                if (!WriteOn(h, BuildProbe(), out _))
                {
                    CloseHandle(h);
                    CloseHandle(ev);
                    continue;
                }

                _handle = h;
                _readEvent = ev;
                _readOv = ov;
                DevicePath = path;
                _connected = true;
                _diagOpenFailedLogged = false;
                Log?.Invoke($"Устройство подключено ({ShortPath(path)})");
                ConnectionChanged?.Invoke(true);
                return;
            }

            if (!_diagOpenFailedLogged)
            {
                _diagOpenFailedLogged = true;
                Log?.Invoke($"Диаг: интерфейсов найдено {paths.Count}, но ни один не открылся (устройство отключено?)");
            }
        }
        catch (Exception ex)
        {
            Log?.Invoke($"Диаг: исключение в TryConnect: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void CheckAlive()
    {
        try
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
        catch (Exception ex)
        {
            Log?.Invoke($"Диаг: исключение в CheckAlive: {ex.GetType().Name}: {ex.Message}");
            Disconnect("Устройство отключено (ошибка)");
        }
    }

    private void Disconnect(string reason)
    {
        lock (_sync) // реентерабельно: вызывается и из Tick/WritePayload под тем же lock
        {
            if (!_connected) return;
            _connected = false;
            if (_handle != IntPtr.Zero) { CloseHandle(_handle); _handle = IntPtr.Zero; }
            if (_readEvent != IntPtr.Zero) { CloseHandle(_readEvent); _readEvent = IntPtr.Zero; }
            DevicePath = null;
            Log?.Invoke(reason);
        }
        ConnectionChanged?.Invoke(false); // вне lock — обработчик может вернуться в сервис
    }

    /// <summary>Записать полезную нагрузку (≤8 байт) как output-отчёт 65 байт с ReportID=3.</summary>
    public bool WritePayload(byte[] payload)
    {
        lock (_sync)
        {
            if (!_connected) return false;
            var full = BuildReport(payload);
            if (!WriteOn(_handle, full, out uint written))
            {
                int err = Marshal.GetLastWin32Error();
                Log?.Invoke($"Ошибка записи (Win32 {err})");
                Disconnect("Запись не удалась — устройство отключено");
                return false;
            }
            return written == 65;
        }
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

    /// <summary>Кандидат интерфейса конфига (один инстанс MI_01 = одно физическое устройство).</summary>
    /// <param name="Path">Путь интерфейса.</param>
    /// <param name="Label">Метка для списка.</param>
    /// <param name="Serial">Серийный идентификатор (инстанс устройства) — для привязки проекта (MK-16).</param>
    public sealed record DeviceCandidate(string Path, string Label, string Serial);

    /// <summary>Выбранный в списке путь устройства; null = любое доступное.</summary>
    public string? SelectedPath { get; set; }

    /// <summary>
    /// Все кандидаты каналов конфига. В реестре под одним hw-ключом может лежать
    /// несколько инстансов (включая «призрачные» от старых подключений) — их надо
    /// перебирать CreateFile'ом, пока не откроется реально присутствующий.
    /// </summary>
    public List<string> FindConfigPaths()
    {
        var result = new List<string>();
        try
        {
            using var hid = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\HID");
            if (hid is null) return result;
            foreach (var hwName in hid.GetSubKeyNames())
            {
                if (!hwName.Contains(DeviceHw, StringComparison.OrdinalIgnoreCase)) continue;
                if (!hwName.Contains(ConfigInterface, StringComparison.OrdinalIgnoreCase)) continue; // только канал конфига
                using var hw = hid.OpenSubKey(hwName);
                if (hw is null) continue;
                foreach (var instance in hw.GetSubKeyNames())
                    result.Add(MakePath(@"HID\" + hwName + @"\" + instance));
            }
        }
        catch { /* вернётся пусто — залогируется в TryConnect */ }

        // выбранное пользователем устройство — первым в очереди
        if (SelectedPath is not null)
            result.Sort((a, b) =>
                string.Equals(a, SelectedPath, StringComparison.OrdinalIgnoreCase) ? -1 :
                string.Equals(b, SelectedPath, StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        return result;
    }

    /// <summary>Список присутствующих устройств для UI (призрачные инстансы реестра отсекаются пробным открытием).</summary>
    public List<DeviceCandidate> GetCandidates()
    {
        var list = new List<DeviceCandidate>();
        foreach (var path in FindConfigPaths())
        {
            var probe = CreateFile(path, GenericReadWrite, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (probe == InvalidHandleValue) continue; // инстанс из старого порта / устройства нет
            CloseHandle(probe);

            int a = path.IndexOf('#', 4);
            int b = a > 0 ? path.IndexOf('#', a + 1) : -1;
            int c = b > 0 ? path.IndexOf('#', b + 1) : -1;
            string instance = (b > 0 && c > b) ? path.Substring(b + 1, c - b - 1) : path;
            var parts = instance.Split('&');
            string tag = parts.Length > 1 ? parts[1] : instance;
            list.Add(new DeviceCandidate(path, $"Макропад {tag}", instance)); // MK-16: instance = серийный идентификатор
        }
        return list;
    }

    /// <summary>Выбор устройства из списка: меняем цель; от текущего отключаемся, Tick переподключит.</summary>
    public void SelectDevice(string path)
    {
        if (string.Equals(SelectedPath, path, StringComparison.OrdinalIgnoreCase)) return;
        SelectedPath = path;
        if (_connected) Disconnect("Смена выбранного устройства");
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
        // \\?\HID#<hw>#<instance>#{guid} → HID#<hw>#<instance> (без префикса и GUID)
        string s = path.StartsWith(@"\\?\") ? path[4..] : path;
        int g = s.IndexOf("#{", StringComparison.Ordinal);
        return g > 0 ? s[..g] : s;
    }

    public void Dispose() => Disconnect("Служба остановлена");
}
