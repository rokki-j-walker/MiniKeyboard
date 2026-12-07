using System.Runtime.InteropServices;

namespace MiniKeyboard.Next.Services;

/// <summary>
/// Глобальная горячая клавиша переключения слоя: RegisterHotKey — работает даже
/// когда приложение свёрнуто в трей. Приём WM_HOTKEY — в MainForm.WndProc.
/// Строки: "Ctrl+Alt+1", "RCtrl+RShift+L" (стороны L/R), "LCtrl+…".
/// Сторона важна ТОЛЬКО если явно указана (L*/R*): RegisterHotKey стороны не
/// различает — при срабатывании проверяем их через GetAsyncKeyState, иначе
/// (сторона не указана) валидна любая.
/// </summary>
public static class HotkeyService
{
    private const int HOTKEY_ID = 0x4D4B; // 'MK'
    private const uint WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004, MOD_WIN = 0x0008;

    // VK-коды сторон модификаторов
    private const uint VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1;
    private const uint VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
    private const uint VK_LMENU = 0xA4, VK_RMENU = 0xA5;      // Alt
    private const uint VK_LWIN = 0x5B, VK_RWIN = 0x5C;

    /// <summary>Нажата горячая клавиша слоя.</summary>
    public static event Action? Pressed;

    private static IntPtr _hwnd;
    private static bool _registered;
    private static uint _mods;
    private static uint _vk;

    /// <summary>Требуемые стороны (VK L*/R* из строки); пусто — стороны не важны.</summary>
    private static uint[] _sides = Array.Empty<uint>();

    /// <summary>Зарегистрировать/перерегистрировать по текущей настройке. true — ок.</summary>
    public static bool Register(IntPtr hwnd)
    {
        Unregister();
        _hwnd = hwnd;
        if (!TryParse(SettingsService.LayerHotkey, out _mods, out _vk, out _sides)) return false;
        if (hwnd == IntPtr.Zero) return false;
        bool ok = RegisterHotKey(hwnd, HOTKEY_ID, _mods, _vk);
        _registered = ok;
        return ok;
    }

    public static void Unregister()
    {
        if (_registered && _hwnd != IntPtr.Zero) UnregisterHotKey(_hwnd, HOTKEY_ID);
        _registered = false;
        _sides = Array.Empty<uint>();
    }

    /// <summary>Вызов из WndProc при WM_HOTKEY: фильтр по сторонам → Pressed.</summary>
    public static void Process(uint id)
    {
        if (id != HOTKEY_ID) return;
        // RegisterHotKey не различает левую/правую сторону: если в строке указаны
        // L*/R* — проверяем, что именно они нажаты; иначе (сторона не указана) — валидна любая
        foreach (var vk in _sides)
            if (!IsDown(vk)) return;   // нажата «не та» сторона — игнорируем
        Pressed?.Invoke();
    }

    /// <summary>Разбор "RCtrl+RShift+L" → модификаторы, клавиша и требуемые стороны.</summary>
    public static bool TryParse(string? text, out uint mods, out uint vk, out uint[] sides)
    {
        mods = 0; vk = 0; sides = Array.Empty<uint>();
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;
        var sideList = new List<uint>(4);
        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl" or "control": mods |= MOD_CONTROL; break;
                case "lctrl" or "lcontrol": mods |= MOD_CONTROL; sideList.Add(VK_LCONTROL); break;
                case "rctrl" or "rcontrol": mods |= MOD_CONTROL; sideList.Add(VK_RCONTROL); break;
                case "alt": mods |= MOD_ALT; break;
                case "lalt": mods |= MOD_ALT; sideList.Add(VK_LMENU); break;
                case "ralt": mods |= MOD_ALT; sideList.Add(VK_RMENU); break;
                case "shift": mods |= MOD_SHIFT; break;
                case "lshift": mods |= MOD_SHIFT; sideList.Add(VK_LSHIFT); break;
                case "rshift": mods |= MOD_SHIFT; sideList.Add(VK_RSHIFT); break;
                case "win" or "windows": mods |= MOD_WIN; break;
                case "lwin": mods |= MOD_WIN; sideList.Add(VK_LWIN); break;
                case "rwin": mods |= MOD_WIN; sideList.Add(VK_RWIN); break;
                default: return false;
            }
        }
        vk = KeyFromName(parts[^1]);
        if (vk == 0) return false;
        sides = sideList.ToArray();
        return true;
    }

    /// <summary>Совместимость: разбор без сторон.</summary>
    public static bool TryParse(string? text, out uint mods, out uint vk) =>
        TryParse(text, out mods, out vk, out _);

    /// <summary>Название клавиши → VK-код (буквы/цифры/F-клавиши/пробел и т.п.).</summary>
    public static uint KeyFromName(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return 0;
        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if (c is >= 'A' and <= 'Z') return c;
            if (c is >= '0' and <= '9') return c;
        }
        if (name.Length >= 2 && (name[0] == 'F' || name[0] == 'f') &&
            int.TryParse(name[1..], out int f) && f is >= 1 and <= 24)
            return (uint)(0x70 + f - 1); // VK_F1 = 0x70
        return name.ToLowerInvariant() switch
        {
            "space" => 0x20,
            "tab" => 0x09,
            "enter" or "return" => 0x0D,
            "esc" or "escape" => 0x1B,
            "home" => 0x24,
            "end" => 0x23,
            "pgup" or "pageup" => 0x21,
            "pgdn" or "pagedown" => 0x22,
            "insert" => 0x2D,
            "delete" => 0x2E,
            _ => 0,
        };
    }

    /// <summary>
    /// Строка хоткея из WinForms KeyEventArgs (захват в настройках).
    /// Сторона модификатора определяется по факту: нажат только правый → "R…",
    /// только левый → "L…", оба → без стороны (сторона не важна).
    /// </summary>
    public static string FormatHotkey(bool ctrl, bool alt, bool shift, bool win, Keys key)
    {
        var parts = new List<string>(4);
        if (ctrl) parts.Add(SideName(VK_LCONTROL, VK_RCONTROL, "Ctrl"));
        if (alt) parts.Add(SideName(VK_LMENU, VK_RMENU, "Alt"));
        if (shift) parts.Add(SideName(VK_LSHIFT, VK_RSHIFT, "Shift"));
        if (win) parts.Add(SideName(VK_LWIN, VK_RWIN, "Win"));
        uint vk = key switch
        {
            >= Keys.D0 and <= Keys.D9 => (uint)('0' + (key - Keys.D0)),
            _ => (uint)key,
        };
        parts.Add(NameFromVk(vk));
        return string.Join("+", parts);
    }

    /// <summary>Имя модификатора с учётом нажатой стороны (L/R/без стороны).</summary>
    private static string SideName(uint leftVk, uint rightVk, string plain)
    {
        bool l = IsDown(leftVk), r = IsDown(rightVk);
        if (l && !r) return "L" + plain;
        if (r && !l) return "R" + plain;
        return plain;   // оба или не различимы — сторона не важна
    }

    /// <summary>Нажата ли клавиша сейчас (GetAsyncKeyState).</summary>
    public static bool IsDown(uint vk) => (GetAsyncKeyState((int)vk) & 0x8000) != 0;

    /// <summary>Нажата ли Win-клавиша сейчас.</summary>
    public static bool IsWinDown() => IsDown(VK_LWIN) || IsDown(VK_RWIN);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private static string NameFromVk(uint vk)
    {
        if (vk is >= (uint)'A' and <= (uint)'Z') return ((char)vk).ToString();
        if (vk is >= (uint)'0' and <= (uint)'9') return ((char)vk).ToString();
        if (vk is >= 0x70 and <= 0x87) return "F" + (vk - 0x70 + 1);
        return vk switch
        {
            0x20 => "Space",
            0x09 => "Tab",
            0x0D => "Enter",
            0x1B => "Esc",
            0x24 => "Home",
            0x23 => "End",
            0x21 => "PgUp",
            0x22 => "PgDn",
            0x2D => "Insert",
            0x2E => "Delete",
            _ => $"0x{vk:X2}",
        };
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
