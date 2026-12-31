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

    // ---- оверлей раскладки (0.0.3): показ при смене слоя, настройки как у MCCompanion ----

    /// <summary>Показывать всплывающий оверлей при смене слоя (и при запуске).</summary>
    public static bool LayerOverlayOn { get; set; } = true;

    /// <summary>Прозрачность оверлея, % (10..95).</summary>
    public static int OverlayOpacity { get; set; } = 70;

    /// <summary>Точка привязки0..8: col = anchor%3 (0-лево,1-центр,2-право), row = anchor/3 (0-верх,1-середина,2-низ). 8 = справа снизу.</summary>
    public static int OverlayAnchor { get; set; } = 8;

    /// <summary>Сдвиг по X относительно точки привязки, px (-500..500).</summary>
    public static int OverlayOffX { get; set; }

    /// <summary>Сдвиг по Y относительно точки привязки, px (-500..500, положительное — вниз).</summary>
    public static int OverlayOffY { get; set; }

    /// <summary>Целевой монитор (DeviceName, \\.\DISPLAY1); "" — экран под курсором.</summary>
    public static string OverlayMonitor { get; set; } = "";

    /// <summary>Анимации смены слоя в оверлее (галочка в настройках оверлея).</summary>
    public static bool OverlayAnimate { get; set; } = true;

    /// <summary>Плавные анимации —60 кадров (~900мс при таймере15мс) вместо ~32.</summary>
    public static bool OverlaySmooth { get; set; } = true;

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
            if (s.LayerOverlayOn is not null) LayerOverlayOn = s.LayerOverlayOn.Value;
            if (s.OverlayOpacity is not null) OverlayOpacity = Math.Clamp(s.OverlayOpacity.Value, 10, 95);
            if (s.OverlayAnchor is not null) OverlayAnchor = Math.Clamp(s.OverlayAnchor.Value, 0, 8);
            if (s.OverlayOffX is not null) OverlayOffX = Math.Clamp(s.OverlayOffX.Value, -500, 500);
            if (s.OverlayOffY is not null) OverlayOffY = Math.Clamp(s.OverlayOffY.Value, -500, 500);
            if (s.OverlayMonitor is not null) OverlayMonitor = s.OverlayMonitor;
            if (s.OverlayAnimate is not null) OverlayAnimate = s.OverlayAnimate.Value;
            if (s.OverlaySmooth is not null) OverlaySmooth = s.OverlaySmooth.Value;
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
                LayerOverlayOn = LayerOverlayOn,
                OverlayOpacity = OverlayOpacity,
                OverlayAnchor = OverlayAnchor,
                OverlayOffX = OverlayOffX,
                OverlayOffY = OverlayOffY,
                OverlayMonitor = OverlayMonitor,
                OverlayAnimate = OverlayAnimate,
                OverlaySmooth = OverlaySmooth,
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
        public bool? LayerOverlayOn { get; set; }
        public int? OverlayOpacity { get; set; }
        public int? OverlayAnchor { get; set; }
        public int? OverlayOffX { get; set; }
        public int? OverlayOffY { get; set; }
        public string? OverlayMonitor { get; set; }
        public bool? OverlayAnimate { get; set; }
        public bool? OverlaySmooth { get; set; }
    }
}
