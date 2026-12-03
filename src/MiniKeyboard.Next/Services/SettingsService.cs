using System.Text.Json;

namespace MiniKeyboard.Next.Services;

/// <summary>Настройки приложения: язык, тема. Хранятся в %APPDATA%\MiniKeyboard.Next\settings.json.</summary>
public static class SettingsService
{
    public static string Lang { get; set; } = "en";
    public static string Theme { get; set; } = "light";

    private static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniKeyboard.Next");
    private static string FilePath => Path.Combine(Dir, "settings.json");

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var s = JsonSerializer.Deserialize<SettingsData>(File.ReadAllText(FilePath));
            if (s is null) return;
            if (!string.IsNullOrWhiteSpace(s.Lang)) Lang = s.Lang;
            if (!string.IsNullOrWhiteSpace(s.Theme)) Theme = s.Theme;
        }
        catch { /* повреждённый файл — дефолты */ }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var s = new SettingsData { Lang = Lang, Theme = Theme };
            File.WriteAllText(FilePath, JsonSerializer.Serialize(s,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* нет прав — не критично */ }
    }

    private sealed class SettingsData
    {
        public string? Lang { get; set; }
        public string? Theme { get; set; }
    }
}
