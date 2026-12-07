using System.Text.Json;

namespace MiniKeyboard.Next.Services;

/// <summary>Настройки приложения: язык, тема, автозагрузка. Хранятся в %APPDATA%\MiniKeyboard.Next\settings.json.</summary>
public static class SettingsService
{
    public static string Lang { get; set; } = "en";
    public static string Theme { get; set; } = "light";

    /// <summary>Автозагрузка вместе с Windows (галочка в настройках, вкладка «Основная»).</summary>
    public static bool Autostart { get; set; }

    /// <summary>При запуске вместе с системой сворачивать в трей (зависит от Autostart).</summary>
    public static bool TrayOnAutostart { get; set; }

    /// <summary>Кнопка «Свернуть» в title bar сворачивает в трей (а не в панель задач).</summary>
    public static bool TrayOnMinimize { get; set; }

    /// <summary>Кнопка «Закрыть» в title bar сворачивает в трей (а не закрывает).</summary>
    public static bool TrayOnClose { get; set; }

    /// <summary>Глобальная горячая клавиша переключения слоя ("Ctrl+Alt+1"); пусто — выключена.</summary>
    public static string LayerHotkey { get; set; } = "Ctrl+Alt+1";

    /// <summary>Последний использованный пресет — подгружается при запуске.</summary>
    public static string? LastPreset { get; set; }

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
            if (s.Autostart is not null) Autostart = s.Autostart.Value;
            if (s.TrayOnAutostart is not null) TrayOnAutostart = s.TrayOnAutostart.Value;
            if (s.TrayOnMinimize is not null) TrayOnMinimize = s.TrayOnMinimize.Value;
            if (s.TrayOnClose is not null) TrayOnClose = s.TrayOnClose.Value;
            if (s.LayerHotkey is not null) LayerHotkey = s.LayerHotkey;
            if (s.LastPreset is not null) LastPreset = s.LastPreset;
        }
        catch { /* повреждённый файл — дефолты */ }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var s = new SettingsData
            {
                Lang = Lang,
                Theme = Theme,
                Autostart = Autostart,
                TrayOnAutostart = TrayOnAutostart,
                TrayOnMinimize = TrayOnMinimize,
                TrayOnClose = TrayOnClose,
                LayerHotkey = LayerHotkey,
                LastPreset = LastPreset,
            };
            File.WriteAllText(FilePath, JsonSerializer.Serialize(s,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* нет прав — не критично */ }
    }

    private sealed class SettingsData
    {
        public string? Lang { get; set; }
        public string? Theme { get; set; }
        public bool? Autostart { get; set; }
        public bool? TrayOnAutostart { get; set; }
        public bool? TrayOnMinimize { get; set; }
        public bool? TrayOnClose { get; set; }
        public string? LayerHotkey { get; set; }
        public string? LastPreset { get; set; }
    }
}
