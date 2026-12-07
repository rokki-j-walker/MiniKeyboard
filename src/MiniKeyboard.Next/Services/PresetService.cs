using System.Text.Json;

namespace MiniKeyboard.Next.Services;

/// <summary>
/// Предустановки: именованные наборы назначений всех кнопок,
/// привязанные к ТИПУ устройства (vid:pid). Хранятся в
/// %APPDATA%\MiniKeyboard.Next\presets.json.
/// </summary>
public static class PresetService
{
    private static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniKeyboard.Next");
    private static string FilePath => Path.Combine(Dir, "presets.json");

    private static Dictionary<string, List<Preset>> _data = new();

    /// <summary>Тип устройства из пути HID (vid_xxxx&pid_xxxx) — ключ привязки.</summary>
    public static string DeviceTypeOf(string devicePath)
    {
        var lower = devicePath.ToLowerInvariant();
        int v = lower.IndexOf("vid_", StringComparison.Ordinal);
        int p = lower.IndexOf("pid_", StringComparison.Ordinal);
        if (v < 0 || p < 0) return "unknown";
        var vid = lower.Substring(v + 4, 4);
        var pid = lower.Substring(p + 4, 4);
        return $"{vid}:{pid}";
    }

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                _data = JsonSerializer.Deserialize<Dictionary<string, List<Preset>>>(
                           File.ReadAllText(FilePath)) ?? new();
        }
        catch { _data = new(); }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(_data,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* нет прав — не критично */ }
    }

    /// <summary>Имена предустановок для типа устройства.</summary>
    public static List<string> Names(string deviceType) =>
        _data.TryGetValue(deviceType, out var list) ? list.Select(p => p.Name).ToList() : new();

    public static Preset? Get(string deviceType, string name) =>
        _data.TryGetValue(deviceType, out var list) ? list.FirstOrDefault(p => p.Name == name) : null;

    /// <summary>Сохранить/перезаписать предустановку.</summary>
    public static void Put(string deviceType, Preset preset)
    {
        if (!_data.TryGetValue(deviceType, out var list))
        {
            list = new List<Preset>();
            _data[deviceType] = list;
        }
        int i = list.FindIndex(p => p.Name == preset.Name);
        if (i >= 0) list[i] = preset; else list.Add(preset);
        Save();
    }

    public static void Delete(string deviceType, string name)
    {
        if (!_data.TryGetValue(deviceType, out var list)) return;
        list.RemoveAll(p => p.Name == name);
        if (list.Count == 0) _data.Remove(deviceType);
        Save();
    }
}

/// <summary>Именованный набор назначений.</summary>
public sealed class Preset
{
    public string Name { get; set; } = "";
    /// <summary>Назначения: номер кнопки → снимок (ЛЕГАСИ: формат без слоёв; читается в LayerService.LoadFrom).</summary>
    public Dictionary<string, Core.Assignment> Keys { get; set; } = new();
    /// <summary>Активный слой при загрузке пресета (1..3).</summary>
    public int Current { get; set; } = 1;
    /// <summary>Какой слой залит на устройство (0 — неизвестно/не залито нами). Не трогается правками.</summary>
    public int Flashed { get; set; }
    /// <summary>Слои пресета: "1"/"2"/"3" → состояние слоя (назначения + включён ли).</summary>
    public Dictionary<string, Services.LayerService.Layer> Layers { get; set; } = new();
}
