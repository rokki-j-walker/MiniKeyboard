using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace MiniKeyboard.Services;

/// <summary>Событие Raw Input: (категория, код, подпись) — формат ObserverService.Observed.</summary>
public readonly record struct RawInputEvent(string Category, string Code, string Label);

/// <summary>
/// Чистый разбор RAWINPUT-кадров, без P/Invoke (вынесен из ObserverService — MK-01).
/// Смещения считаются от StructLayout-структур winuser.h через Marshal.OffsetOf,
/// поэтому не разъезжаются между x86/x64. RAWINPUTHEADER на x64 = 24 байта
/// (DWORD dwType + DWORD dwSize + HANDLE + WPARAM) — проверено замером 2026-12-02.
/// </summary>
public static class RawInputParser
{
    // ---- структуры winuser.h (только для размеров/смещений, буфер разбираем вручную) ----

    [StructLayout(LayoutKind.Sequential)]
    public struct RawInputHeader
    {
        public uint DwType;
        public uint DwSize;
        public IntPtr HDevice;
        public IntPtr WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawKeyboard
    {
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VKey;
        public uint Message;
        public uint ExtraInformation;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawMouse
    {
        public ushort UsFlags;
        public ushort PadToUnion;     // в C union ULONG выравнивается на 4
        public ushort UsButtonFlags;
        public ushort UsButtonData;
        public uint UlRawButtons;
        public int LLastX;
        public int LLastY;
        public uint UlExtraInformation;
    }

    // ---- типы устройств Raw Input (winuser.h: RIM_TYPEMOUSE=0, RIM_TYPEKEYBOARD=1) ----

    public const uint RimTypeMouse = 0;
    public const uint RimTypeKeyboard = 1;

    // RAWMOUSE.usButtonFlags (winuser.h)
    public const ushort RiMouseLeftDown = 0x0001;
    public const ushort RiMouseRightDown = 0x0004;
    public const ushort RiMouseMiddleDown = 0x0010;
    public const ushort RiMouseWheel = 0x0400;   // RI_MOUSE_WHEEL, не 0x0800 (это HWHEEL)

    // RAWKEYBOARD.Flags (winuser.h)
    public const ushort RiKeyBreak = 0x0001;     // отпускание — пропускаем

    /// <summary>Размер RAWINPUTHEADER для GetRawInputData (24 на x64, 16 на x86).</summary>
    public static int HeaderSize { get; } = Marshal.SizeOf<RawInputHeader>();

    private static readonly int OffHDevice = (int)Marshal.OffsetOf<RawInputHeader>(nameof(RawInputHeader.HDevice));
    private static readonly int OffKbFlags = HeaderSize + (int)Marshal.OffsetOf<RawKeyboard>(nameof(RawKeyboard.Flags));
    private static readonly int OffKbVKey = HeaderSize + (int)Marshal.OffsetOf<RawKeyboard>(nameof(RawKeyboard.VKey));
    private static readonly int OffMuBtnFlags = HeaderSize + (int)Marshal.OffsetOf<RawMouse>(nameof(RawMouse.UsButtonFlags));
    private static readonly int OffMuBtnData = HeaderSize + (int)Marshal.OffsetOf<RawMouse>(nameof(RawMouse.UsButtonData));

    /// <summary>hDevice из заголовка кадра — для фильтрации «наше устройство».</summary>
    public static long GetDeviceHandle(ReadOnlySpan<byte> data)
    {
        if (data.Length < OffHDevice + IntPtr.Size) return 0;
        var span = data.Slice(OffHDevice, IntPtr.Size);
        return IntPtr.Size == 8
            ? BinaryPrimitives.ReadInt64LittleEndian(span)
            : BinaryPrimitives.ReadInt32LittleEndian(span);
    }

    /// <summary>
    /// Разобрать кадр Raw Input. null — неинтересно (отпускание, движение мыши,
    /// неизвестный тип). Категории: "key" / "mouse".
    /// </summary>
    public static RawInputEvent? Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize + 4) return null;
        uint dwType = BinaryPrimitives.ReadUInt32LittleEndian(data);

        if (dwType == RimTypeKeyboard)
        {
            if (data.Length < OffKbVKey + 2) return null;
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(OffKbFlags, 2));
            ushort vkey = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(OffKbVKey, 2));
            if ((flags & RiKeyBreak) != 0 || vkey == 0) return null; // только нажатия
            return new RawInputEvent("key", $"VK{vkey:X2}", KeyName(vkey));
        }

        if (dwType == RimTypeMouse)
        {
            if (data.Length < OffMuBtnData + 2) return null;
            ushort btn = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(OffMuBtnFlags, 2));
            if ((btn & RiMouseWheel) != 0)
            {
                short delta = (short)BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(OffMuBtnData, 2));
                return new RawInputEvent("mouse", delta > 0 ? "wheel-up" : "wheel-down",
                    delta > 0 ? "Колесо вверх" : "Колесо вниз");
            }
            if ((btn & RiMouseLeftDown) != 0) return new RawInputEvent("mouse", "left", "ЛКМ");
            if ((btn & RiMouseRightDown) != 0) return new RawInputEvent("mouse", "right", "ПКМ");
            if ((btn & RiMouseMiddleDown) != 0) return new RawInputEvent("mouse", "middle", "СКМ");
            return null; // движение/отпускание — не показываем
        }

        return null; // HID и прочее не разбираем
    }

    /// <summary>Человекочитаемое имя VK-кода (winuser.h).</summary>
    public static string KeyName(int vk) => vk switch
    {
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),           // 0-9
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),           // A-Z
        >= 0x70 and <= 0x79 => "F" + (vk - 0x6F),               // F1-F10
        0x7A => "F11", 0x7B => "F12",
        0x0D => "Enter", 0x1B => "Esc", 0x08 => "Backspace", 0x09 => "Tab",
        0x20 => "Space", 0x2E => "Delete", 0x2D => "Insert",
        0x25 => "Left", 0x26 => "Up", 0x27 => "Right", 0x28 => "Down",
        0x13 => "Pause",                                       // VK_PAUSE, не 0x6F
        0x6F => "Num /",                                       // VK_DIVIDE
        _ => $"VK 0x{vk:X2}",
    };

    /// <summary>
    /// Consumer-usage кадра вида 02 &lt;usage&gt; … (ReportID=2) → (код, подпись).
    /// null/null — отпускание и прочее не показываем.
    /// </summary>
    public static (string? Code, string? Label) DecodeConsumerUsage(byte usage) => usage switch
    {
        0xB5 => ("B5", "Next Song"),
        0xB6 => ("B6", "Prev Song"),
        0xCD => ("CD", "Play/Pause"),
        0xE9 => ("E9", "Volume+"),
        0xEA => ("EA", "Volume−"),
        0xE2 => ("E2", "Mute"),
        _ => (null, null),
    };
}
