using System.Text.Json;

namespace MiniKeyboard.Next.Services;

/// <summary>
/// Языковые файлы: папка lang\ рядом с exe (ru.json, en.json).
/// Правила: язык из настроек, файла нет → EN; нет en.json → встроенный словарь (EN).
/// Формат JSON: плоский словарь "ключ" → "перевод".
/// </summary>
public static class LangService
{
    private static Dictionary<string, string> _map = new();
    private static Dictionary<string, string> _builtin = new(); // встроенный EN — страховка

    /// <summary>Текущий язык ("en", "ru", …).</summary>
    public static string Current { get; private set; } = "en";

    /// <summary>Сменен язык — UI перечитывает подписи.</summary>
    public static event Action? Changed;

    private static string Dir => Path.Combine(AppContext.BaseDirectory, "lang");

    /// <summary>Загрузка при старте: язык из настроек, фолбэки по правилам </summary>
    public static void Load()
    {
        Current = SettingsService.Lang;
        _builtin = LoadFile(Path.Combine(Dir, "en.json")) ?? DefaultEn();
        _map = LoadFile(Path.Combine(Dir, $"{Current}.json")) ?? (Current == "en" ? _builtin : new(_builtin));
    }

    /// <summary>Смена языка из UI.</summary>
    public static void SetLanguage(string lang)
    {
        if (string.IsNullOrWhiteSpace(lang)) return;
        Current = lang;
        SettingsService.Lang = lang;
        SettingsService.Save();
        _map = LoadFile(Path.Combine(Dir, $"{lang}.json")) ?? (lang == "en" ? _builtin : new(_builtin));
        Changed?.Invoke();
    }

    /// <summary>Доступные языки: en.json + все *.json из lang\.</summary>
    public static List<string> Available()
    {
        var list = new List<string> { "en" };
        try
        {
            if (Directory.Exists(Dir))
                foreach (var f in Directory.GetFiles(Dir, "*.json"))
                {
                    var code = Path.GetFileNameWithoutExtension(f);
                    if (!list.Contains(code)) list.Add(code);
                }
        }
        catch { }
        return list;
    }

    /// <summary>Перевод ключа. Нет ключа → возвращает сам ключ (EN-исходник).</summary>
    public static string T(string key)
    {
        if (string.IsNullOrEmpty(key)) return key;
        if (_map.TryGetValue(key, out var s)) return s;
        if (_builtin.TryGetValue(key, out var b)) return b;
        return key;
    }

    private static Dictionary<string, string>? LoadFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
        }
        catch { return null; }
    }

    /// <summary>Встроенный EN — на случай отсутствия lang\en.json.</summary>
    private static Dictionary<string, string> DefaultEn() => new()
    {
        ["Connected"] = "Connected",
        ["Not connected"] = "Not connected",
        ["Download"] = "Write",
        ["Cancel"] = "Cancel",
        ["Reset"] = "Reset",
        ["Clear"] = "Clear",
        ["Settings"] = "Settings",
        ["Main"] = "Main",
        ["Interface"] = "Interface",
        ["Layer 1"] = "Layer 1",
        ["Layer 2"] = "Layer 2",
        ["Layer 3"] = "Layer 3",
        ["Allow layer"] = "Enable layer",
        ["Layer hotkey"] = "Layer hotkey",
        ["Start with Windows"] = "Start with Windows",
        ["Tray on autostart"] = "Minimize to tray on system startup",
        ["Minimize button to tray"] = "Minimize button minimizes to tray",
        ["Close button to tray"] = "Close button minimizes to tray",
        ["Restore"] = "Restore",
        ["Exit"] = "Exit",
        ["Ocean"] = "Ocean",
        ["Forest"] = "Forest",
        ["Sunset"] = "Sunset",
        ["Violet"] = "Violet",
        ["Led1"] = "Backlight 1",
        ["Led2"] = "Backlight 2",
        ["Led3"] = "Backlight 3",
        ["Download success"] = "Download success",
        ["Download failed"] = "Download failed",
        ["Theme"] = "Theme",
        ["Language"] = "Language",
        ["Light"] = "Light",
        ["Dark"] = "Dark",
        ["KEY"] = "KEY",
        ["Ctrl Shift Alt"] = "Ctrl Shift Alt",
        ["Multimedia"] = "Multimedia",
        ["LED"] = "LED",
        ["Mouse"] = "Mouse",
        ["Keys"] = "Keys",
        ["Reserved for encoders"] = "Reserved for encoders K1/K2 (as in the original)",
        ["Digits"] = "Digits",
        ["NumPad"] = "NumPad",
        ["SystemKeys"] = "System keys",
        ["Letters"] = "Letters & symbols",
        ["Left"] = "Left",
        ["Centre"] = "Centre",
        ["Right"] = "Right",
        ["---"] = "---",
        ["Yes"] = "Yes",
        ["No"] = "No",
        ["Left click"] = "Left click",
        ["Right click"] = "Right click",
        ["Middle click"] = "Middle click",
        ["Wheel up"] = "Wheel up",
        ["Wheel down"] = "Wheel down",
        ["Device"] = "Device",
        ["Encoders"] = "Encoders",
        ["Presets"] = "Presets",
        ["Save"] = "Save",
        ["Create"] = "Create",
        ["Delete"] = "Delete",
        ["Preset name"] = "Preset name",
        ["Delete preset?"] = "Delete preset?",
        ["Preset loaded"] = "Preset loaded",
        ["Preset saved"] = "Preset saved",
        ["Flashing"] = "Flashing…",
        ["Writing led"] = "Writing backlight…",
        ["Backlight mode"] = "Backlight mode…",
        ["Flash save"] = "Flash save…",
        ["Packet"] = "Packet",
        ["Led written"] = "Backlight written",
        ["Nothing to write"] = "Nothing to write",
        ["Unsaved assignments. Save them as a preset?"] = "Unsaved assignments. Save them as a preset?",
    };
}
