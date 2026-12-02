using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MiniKeyboard.Services;

/// <summary>
/// Наблюдатель «что устройство шлёт само» — для сверки с проектом:
///  • consumer-интерфейс (MI_02&Col02): медиа-кадры вида 02 &lt;usage&gt; 00;
///  • Raw Input (клавиатура/мышь) с фильтром по VID устройства — нажатия кнопок.
/// Ничего не пишет в устройство, только читает.
/// </summary>
public sealed class ObserverService : IDisposable
{
    private const string DeviceHw = "VID_1189&PID_8890";
    private const string ConsumerHw = "MI_02&COL02";

    private IntPtr _consHandle = IntPtr.Zero;
    private IntPtr _consEvent;
    private readonly byte[] _consBuf = new byte[3];
    private Overlapped _consOv;
    private bool _consArmed;

    private IntPtr _hwnd;
    private bool _rawRegistered;
    private readonly Dictionary<long, bool> _isTarget = new();

    /// <summary>Человекочитаемое наблюдение: (категория, код, подпись).</summary>
    public event Action<string, string, string>? Observed;

    [StructLayout(LayoutKind.Sequential)]
    private struct Overlapped
    {
        public IntPtr Internal;
        public IntPtr InternalHigh;
        public int Offset;
        public int OffsetHigh;
        public IntPtr hEvent;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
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
    private static extern bool GetOverlappedResult(IntPtr h, ref Overlapped ov, out uint n, bool wait);

    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr h, int ms);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices([MarshalAs(UnmanagedType.LPArray)] RawInputDevice[] p, uint n, uint size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr data, ref uint size, uint headerSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceInfo(IntPtr dev, uint cmd, IntPtr data, ref uint size);

    /// <summary>Вызвать из окна после создания хэндла (нужен hwnd для Raw Input).</summary>
    public void Init(IntPtr hwnd)
    {
        _hwnd = hwnd;
        try
        {
            var rids = new[]
            {
                new RawInputDevice { UsagePage = 1, Usage = 2, Flags = 0x100, Target = hwnd }, // мышь
                new RawInputDevice { UsagePage = 1, Usage = 5, Flags = 0x100, Target = hwnd }, // клавиатура
            };
            _rawRegistered = RegisterRawInputDevices(rids, 2, (uint)Marshal.SizeOf<RawInputDevice>());
        }
        catch { _rawRegistered = false; }
    }

    /// <summary>Поллинг: открыть consumer-интерфейс и снимать входящие отчёты.</summary>
    public void Tick()
    {
        if (!_consArmed) TryOpenConsumer();
        if (!_consArmed) return;

        if (WaitForSingleObject(_consEvent, 0) != 0) return;

        bool ok = GetOverlappedResult(_consHandle, ref _consOv, out uint n, false);
        if (ok && n >= 2 && _consBuf[0] == 0x02)
        {
            byte usage = _consBuf[1];
            var (code, label) = DecodeConsumer(usage);
            if (code is not null)
                Observed?.Invoke("media", code!, label!);
        }
        else if (!ok && Marshal.GetLastWin32Error() != 995)
        {
            // устройство отключилось — закроется в DeviceService, здесь просто перестаём слушать
            CloseConsumer();
            return;
        }

        ResetEvent(_consEvent);
        Array.Clear(_consBuf);
        _consArmed = ReadFile(_consHandle, _consBuf, 3, out _, ref _consOv)
                     || Marshal.GetLastWin32Error() == 997;
    }

    private void TryOpenConsumer()
    {
        try
        {
            using var hid = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\HID");
            if (hid is null) return;
            foreach (var hwName in hid.GetSubKeyNames())
            {
                if (!hwName.Contains(DeviceHw, StringComparison.OrdinalIgnoreCase)) continue;
                if (!hwName.Contains(ConsumerHw, StringComparison.OrdinalIgnoreCase)) continue;
                using var hw = hid.OpenSubKey(hwName);
                if (hw is null) continue;
                foreach (var instance in hw.GetSubKeyNames())
                {
                    var path = MakePath(@"HID\" + hwName + @"\" + instance);
                    var h = CreateFile(path, 0xC0000000u, 3u, IntPtr.Zero, 3u, 0x40000000u, IntPtr.Zero);
                    if (h == new IntPtr(-1)) continue; // призрачный инстанс

                    var ev = CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
                    var ov = new Overlapped { hEvent = ev };
                    ResetEvent(ev);
                    if (!ReadFile(h, _consBuf, 3, out _, ref ov) && Marshal.GetLastWin32Error() != 997)
                    {
                        CloseHandle(h);
                        CloseHandle(ev);
                        continue;
                    }
                    _consHandle = h;
                    _consEvent = ev;
                    _consOv = ov;
                    _consArmed = true;
                    Storage.Log("Наблюдатель: consumer-интерфейс открыт");
                    return;
                }
            }
        }
        catch (Exception ex) { Storage.Log($"Наблюдатель: {ex.Message}"); }
    }

    private void CloseConsumer()
    {
        if (_consHandle != IntPtr.Zero) { CloseHandle(_consHandle); _consHandle = IntPtr.Zero; }
        if (_consEvent != IntPtr.Zero) { CloseHandle(_consEvent); _consEvent = IntPtr.Zero; }
        _consArmed = false;
    }

    private static (string? Code, string? Label) DecodeConsumer(byte usage) => usage switch
    {
        0xB5 => ("B5", "Next Song"),
        0xB6 => ("B6", "Prev Song"),
        0xCD => ("CD", "Play/Pause"),
        0xE9 => ("E9", "Volume+"),
        0xEA => ("EA", "Volume−"),
        0xE2 => ("E2", "Mute"),
        _ => (null, null), // 0x00 = отпускание и прочее — не показываем
    };

    /// <summary>Вызвать из WndProc окна при msg == WM_INPUT (0x00FF).</summary>
    public void OnRawInput(IntPtr lParam)
    {
        if (!_rawRegistered) return;
        try
        {
            uint hdr = (uint)(8 + 2 * IntPtr.Size);
            uint size = 0;
            GetRawInputData(lParam, 0x10000003, IntPtr.Zero, ref size, hdr);
            if (size == 0 || size >= 1024) return;

            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (GetRawInputData(lParam, 0x10000003, buf, ref size, hdr) == 0) return;
                uint dwType = (uint)Marshal.ReadInt32(buf, 0);
                long hDev = Marshal.ReadInt64(buf, 8);
                if (hDev == 0 || !IsTargetDevice(hDev)) return; // только наш макропад

                if (dwType == 0) // клавиатура
                {
                    int vkey = Marshal.ReadInt16(buf, (int)hdr + 6);
                    int flags = Marshal.ReadInt16(buf, (int)hdr + 2);
                    if ((flags & 1) == 0 && vkey > 0) // только нажатия
                        Observed?.Invoke("key", $"VK{vkey:X2}", KeyName(vkey));
                }
                else if (dwType == 1) // мышь
                {
                    ushort usFlags = (ushort)Marshal.ReadInt16(buf, (int)hdr);
                    if ((usFlags & 0x0800) != 0) // колесо
                    {
                        short delta = Marshal.ReadInt16(buf, (int)hdr + 4);
                        Observed?.Invoke("mouse", delta > 0 ? "wheel-up" : "wheel-down",
                            delta > 0 ? "Колесо вверх" : "Колесо вниз");
                    }
                    else
                    {
                        uint buttons = (uint)Marshal.ReadInt32(buf, (int)hdr + 8);
                        if ((buttons & 0x0001) != 0) Observed?.Invoke("mouse", "left", "ЛКМ");
                        else if ((buttons & 0x0004) != 0) Observed?.Invoke("mouse", "right", "ПКМ");
                        else if ((buttons & 0x0010) != 0) Observed?.Invoke("mouse", "middle", "СКМ");
                    }
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch { /* наблюдение не должно ломать окно */ }
    }

    private bool IsTargetDevice(long h)
    {
        lock (_isTarget)
        {
            if (_isTarget.TryGetValue(h, out bool v)) return v;
            uint sz = 0;
            GetRawInputDeviceInfo((IntPtr)h, 0x2000, IntPtr.Zero, ref sz);
            string name = "";
            if (sz > 0)
            {
                IntPtr b = Marshal.AllocHGlobal((int)(sz * 2) + 16);
                try
                {
                    if (GetRawInputDeviceInfo((IntPtr)h, 0x2000, b, ref sz) > 0)
                        name = Marshal.PtrToStringUni(b) ?? "";
                }
                finally { Marshal.FreeHGlobal(b); }
            }
            bool target = name.IndexOf("vid_1189", StringComparison.OrdinalIgnoreCase) >= 0;
            _isTarget[h] = target;
            return target;
        }
    }

    private static string KeyName(int vk) => vk switch
    {
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),           // 0-9
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),           // A-Z
        >= 0x70 and <= 0x79 => "F" + (vk - 0x6F),               // F1-F10
        0x7A => "F11", 0x7B => "F12",
        0x0D => "Enter", 0x1B => "Esc", 0x08 => "Backspace", 0x09 => "Tab",
        0x20 => "Space", 0x2E => "Delete", 0x2D => "Insert",
        0x25 => "Left", 0x26 => "Up", 0x27 => "Right", 0x28 => "Down",
        0x70 - 1 => "Pause",
        _ => $"VK 0x{vk:X2}",
    };

    private static string MakePath(string instanceId)
    {
        int bs = instanceId.LastIndexOf('\\');
        string hw = instanceId.Substring(0, bs).Replace('\\', '#');
        string inst = instanceId.Substring(bs + 1);
        return "\\\\?\\" + hw + "#" + inst + "#{" + "4d1e55b2-f16f-11cf-88cb-001111000030" + "}";
    }

    public void Dispose() => CloseConsumer();
}
