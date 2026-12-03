namespace MiniKeyboard.Protocol;

/// <summary>
/// Пакеты протокола MINI KeyBoard (восстановлены из декомпиляции оригинала, см. базу: HID-протокол).
/// Возвращаемые массивы = «полезная нагрузка» (array в оригинале); ReportID добавляет DeviceService.
/// </summary>
public static class Pkt
{
    /// <summary>Устройство принимает ТОЛЬКО ReportID=3 (проверено экспериментально: 0/2 → ошибка 87).</summary>
    public const byte ReportId = 3;

    /// <summary>Виртуальный адрес LED-команд (в оригинале всегда 176).</summary>
    public const byte LedSlot = 176;

    private static byte LayerType(int layer, byte type)
        => (byte)(((layer & 0xF) << 4) | (type & 0xF));

    /// <summary>
    /// Тип 1 — группа клавиш. Формат повторяет оригинал ПОСЛОВНО:
    /// count = число пар; отчёты b = 0..count (включительно):
    ///   b=0 → (модификатор пары 0, код 0); b≥1 → (пара b-1).
    /// </summary>
    public static IEnumerable<byte[]> KeyGroup(int slot, int layer, IReadOnlyList<(byte Mod, byte Key)> pairs)
    {
        if (pairs.Count == 0) yield break;
        if (pairs.Count > 5) throw new ArgumentException("Максимум 5 клавиш в группе");
        byte lt = LayerType(layer, 1);
        byte count = (byte)pairs.Count;
        for (byte b = 0; b <= count; b++)
        {
            byte mod = b == 0 ? pairs[0].Mod : pairs[b - 1].Mod;
            byte key = b == 0 ? (byte)0 : pairs[b - 1].Key;
            yield return new byte[] { (byte)slot, lt, count, b, mod, key };
        }
    }

    /// <summary>Тип 2 — медиа (consumer-код из ветки ReportID=3 оригинала).</summary>
    public static byte[] Media(int slot, int layer, byte code)
        => new byte[] { (byte)slot, LayerType(layer, 2), code, 0 };

    /// <summary>Тип 3 — мышь: кнопки, X, Y, колесо, модификатор колеса (0/1=Ctrl/2=Shift/4=Alt).</summary>
    public static byte[] Mouse(int slot, int layer, byte buttons, byte x, byte y, byte wheel, byte wheelMod)
        => new byte[] { (byte)slot, LayerType(layer, 3), buttons, x, y, wheel, wheelMod };

    /// <summary>Тип 8 — LED-режим (адрес 176), сохранение — SaveFlashLed.</summary>
    public static byte[] Led(int layer, int mode)
        => new byte[] { LedSlot, LayerType(layer, 8), (byte)mode };

    /// <summary>Команда смены активного слоя (0xA1). Слой 0 → 1.</summary>
    public static byte[] SwLayer(int layer)
        => new byte[] { 0xA1, (byte)Math.Clamp(layer, 1, 3) };

    /// <summary>Сохранить конфиг ключей во флеш.</summary>
    public static byte[] SaveFlash() => new byte[] { 0xAA, 0xAA };

    /// <summary>Сохранить LED-конфиг во флеш.</summary>
    public static byte[] SaveFlashLed() => new byte[] { 0xAA, 0xA1 };
}

/// <summary>Коды клавиш (USB HID Usage ID) — из таблицы в базе (HID-протокол).</summary>
public static class KeyCodes
{
    public static readonly IReadOnlyDictionary<string, int> Map = new Dictionary<string, int>
    {
        ["A"] = 4, ["B"] = 5, ["C"] = 6, ["D"] = 7, ["E"] = 8, ["F"] = 9, ["G"] = 10, ["H"] = 11,
        ["I"] = 12, ["J"] = 13, ["K"] = 14, ["L"] = 15, ["M"] = 16, ["N"] = 17, ["O"] = 18, ["P"] = 19,
        ["Q"] = 20, ["R"] = 21, ["S"] = 22, ["T"] = 23, ["U"] = 24, ["V"] = 25, ["W"] = 26, ["X"] = 27,
        ["Y"] = 28, ["Z"] = 29,
        ["1"] = 30, ["2"] = 31, ["3"] = 32, ["4"] = 33, ["5"] = 34, ["6"] = 35, ["7"] = 36, ["8"] = 37,
        ["9"] = 38, ["0"] = 39,
        ["Enter"] = 40, ["Esc"] = 41, ["Backspace"] = 42, ["Tab"] = 43, ["Space"] = 44,
        ["-"] = 45, ["="] = 46, ["["] = 47, ["]"] = 48, ["\\"] = 49,
        [";"] = 51, ["'"] = 52, ["`"] = 53, [","] = 54, ["."] = 55, ["/"] = 56,
        ["CapsLock"] = 57,
        ["F1"] = 58, ["F2"] = 59, ["F3"] = 60, ["F4"] = 61, ["F5"] = 62, ["F6"] = 63,
        ["F7"] = 64, ["F8"] = 65, ["F9"] = 66, ["F10"] = 67, ["F11"] = 68, ["F12"] = 69,
        ["PrtSc"] = 70, ["ScrollLock"] = 71, ["Pause"] = 72,
        ["Insert"] = 73, ["Home"] = 74, ["PageUp"] = 75, ["Delete"] = 76, ["End"] = 77, ["PageDown"] = 78,
        ["Right"] = 79, ["Left"] = 80, ["Down"] = 81, ["Up"] = 82,
        ["NumLock"] = 83, ["Num/"] = 84, ["Num*"] = 85, ["Num-"] = 86, ["Num+"] = 87,
        ["Num1"] = 89, ["Num2"] = 90, ["Num3"] = 91, ["Num4"] = 92, ["Num5"] = 93,
        ["Num6"] = 94, ["Num7"] = 95, ["Num8"] = 96, ["Num9"] = 97, ["Num0"] = 98, ["Num."] = 99,
        ["Menu"] = 101,
    };
}

/// <summary>Каталоги действий для UI (метки + коды).</summary>
public static class Catalog
{
    /// <summary>Строки каталога клавиш (для сетки в UI).</summary>
    public static readonly string[][] KeyRows =
    {
        new[] { "Esc", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" },
        new[] { "PrtSc", "ScrollLock", "Pause", "Insert", "Delete", "Home", "PageUp", "PageDown", "End" },
        new[] { "`", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=" },
        new[] { "Tab", "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]", "\\" },
        new[] { "CapsLock", "A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'", "Enter" },
        new[] { "Z", "X", "C", "V", "B", "N", "M", ",", ".", "/", "Backspace" },
        new[] { "Space", "Left", "Up", "Down", "Right", "Menu" },
        new[] { "NumLock", "Num/", "Num*", "Num-", "Num+", "Num7", "Num8", "Num9" },
        new[] { "Num4", "Num5", "Num6", "Num1", "Num2", "Num3", "Num0", "Num." },
    };

    /// <summary>Группа клавиш для каталога: заголовок + строки «как на клавиатуре».</summary>
    public sealed class KeyGroup
    {
        public string Title { get; init; } = "";
        public string[][] Rows { get; init; } = Array.Empty<string[]>();
    }

    /// <summary>Каталог клавиш, сгруппированный по блокам (сеткой с заголовками).</summary>
    public static readonly KeyGroup[] KeyGroups =
    {
        new()
        {
            Title = "Ряд цифр",
            Rows = new[]
            {
                new[] { "`", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=" },
            },
        },
        new()
        {
            Title = "Буквы (QWERTY)",
            Rows = new[]
            {
                new[] { "Tab", "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]", "\\" },
                new[] { "CapsLock", "A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'", "Enter" },
                new[] { "Z", "X", "C", "V", "B", "N", "M", ",", ".", "/", "Backspace" },
                new[] { "Space" },
            },
        },
        new()
        {
            Title = "Функциональные",
            Rows = new[]
            {
                new[] { "Esc", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" },
            },
        },
        new()
        {
            Title = "Служебные",
            Rows = new[]
            {
                new[] { "PrtSc", "ScrollLock", "Pause", "Insert", "Delete", "Home", "End", "PageUp", "PageDown" },
                new[] { "Left", "Up", "Down", "Right", "Menu" },
            },
        },
        new()
        {
            Title = "Цифровой блок (NumPad)",
            Rows = new[]
            {
                new[] { "NumLock", "Num/", "Num*", "Num-", "Num+" },
                new[] { "Num7", "Num8", "Num9" },
                new[] { "Num4", "Num5", "Num6" },
                new[] { "Num1", "Num2", "Num3", "Num0", "Num." },
            },
        },
    };

    public static readonly string[] MediaOrder = { "PlayPause", "Prev", "Next", "Mute", "VolUp", "VolDown" };

    /// <summary>Коды consumer page (ветка ReportID=3 оригинала).</summary>
    public static readonly IReadOnlyDictionary<string, byte> MediaCodes = new Dictionary<string, byte>
    {
        ["PlayPause"] = 205, // 0xCD
        ["Prev"] = 182,      // 0xB6
        ["Next"] = 181,      // 0xB5
        ["Mute"] = 226,      // 0xE2
        ["VolUp"] = 233,     // 0xE9
        ["VolDown"] = 234,   // 0xEA
    };

    public static string MediaLabel(string id) => id switch
    {
        // MK-41: источник — русский (как весь код); EN-перевод — в BuiltinEn
        "PlayPause" => "Воспроизведение/Пауза",
        "Prev" => "Предыдущий трек",
        "Next" => "Следующий трек",
        "Mute" => "Звук выкл.",
        "VolUp" => "Громкость+",
        "VolDown" => "Громкость−",
        _ => id,
    };

    public static readonly string[] MouseOrder =
    {
        "Left", "Right", "Centre", "WheelUp", "WheelDown",
        "CtrlWheelUp", "CtrlWheelDown", "ShiftWheelUp", "ShiftWheelDown", "AltWheelUp", "AltWheelDown",
    };

    public static string MouseLabel(string id) => id switch
    {
        // MK-41: источник — русский; EN-перевод — в BuiltinEn
        "Left" => "Мышь: левая",
        "Right" => "Мышь: правая",
        "Centre" => "Мышь: средняя",
        "WheelUp" => "Колесо мыши вверх",
        "WheelDown" => "Колесо мыши вниз",
        "CtrlWheelUp" => "Ctrl + колесо мыши вверх",
        "CtrlWheelDown" => "Ctrl + колесо мыши вниз",
        "ShiftWheelUp" => "Shift + колесо мыши вверх",
        "ShiftWheelDown" => "Shift + колесо мыши вниз",
        "AltWheelUp" => "Alt + колесо мыши вверх",
        "AltWheelDown" => "Alt + колесо мыши вниз",
        _ => id,
    };

    /// <summary>Mouse-действие → (кнопки, колесо, модификатор колеса) — по коду оригинала (MouseKey).</summary>
    public static (byte Buttons, byte Wheel, byte WheelMod) MousePayload(string id) => id switch
    {
        "Left" => (1, 0, 0),
        "Right" => (2, 0, 0),
        "Centre" => (4, 0, 0),
        "WheelUp" => (0, 1, 0),
        "WheelDown" => (0, 0xFF, 0),
        "CtrlWheelUp" => (0, 1, 1),
        "CtrlWheelDown" => (0, 0xFF, 1),
        "ShiftWheelUp" => (0, 1, 2),
        "ShiftWheelDown" => (0, 0xFF, 2),
        "AltWheelUp" => (0, 1, 4),
        "AltWheelDown" => (0, 0xFF, 4),
        _ => (0, 0, 0),
    };

    /// <summary>Готовые подписи для UI (x:Static).</summary>
    public static readonly string[] MediaLabels = MediaOrder.Select(MediaLabel).ToArray();

    public static readonly string[] MouseLabels = MouseOrder.Select(MouseLabel).ToArray();
}
