using System.Windows.Media;

namespace MiniKeyboard.Services;

/// <summary>
/// Переключение темы «на лету»: палитра — это SolidColorBrush-объекты в ресурсах,
/// меняем их Color — и все StaticResource-ссылки обновляются автоматически.
/// </summary>
public static class ThemeService
{
    public static bool IsLight { get; private set; }

    public static event Action? Changed;

    private static readonly Dictionary<string, string> Light = new()
    {
        ["B.WindowBg"] = "#F4F5F7",
        ["B.Surface"] = "#FFFFFF",
        ["B.SurfaceAlt"] = "#ECEEF2",
        ["B.TitleBar"] = "#FFFFFF",
        ["B.Input"] = "#FFFFFF",
        ["B.Text"] = "#171A1F",
        ["B.TextSecondary"] = "#5B6472",
        ["B.Outline"] = "#D7DBE2",
        ["B.OutlineStrong"] = "#B9C0CB",
        ["B.Primary"] = "#2563EB",
        ["B.PrimaryHover"] = "#1D4ED8",
        ["B.Selection"] = "#D8E6FF",
        ["B.Success"] = "#16A34A",
        ["B.Danger"] = "#DC2626",
        ["B.Warning"] = "#D97706",
        ["B.Hover"] = "#14000000",
        ["B.Pressed"] = "#22000000",
        ["B.Disabled"] = "#9AA3B2",
    };

    // исходные (тёмные) значения — для возврата
    private static readonly Dictionary<string, string> Dark = new()
    {
        ["B.WindowBg"] = "#0E1628",
        ["B.Surface"] = "#16213A",
        ["B.SurfaceAlt"] = "#1C2947",
        ["B.TitleBar"] = "#121B30",
        ["B.Input"] = "#0B1220",
        ["B.Text"] = "#E6EDF7",
        ["B.TextSecondary"] = "#8FA3BF",
        ["B.Outline"] = "#2A3B5C",
        ["B.OutlineStrong"] = "#3D537C",
        ["B.Primary"] = "#3B82F6",
        ["B.PrimaryHover"] = "#2563EB",
        ["B.Selection"] = "#24406E",
        ["B.Success"] = "#34D399",
        ["B.Danger"] = "#F87171",
        ["B.Warning"] = "#FBBF24",
        ["B.Hover"] = "#22FFFFFF",
        ["B.Pressed"] = "#33FFFFFF",
        ["B.Disabled"] = "#48587A",
    };

    public static void Apply(bool light)
    {
        var map = light ? Light : Dark;
        var app = System.Windows.Application.Current;
        if (app is null) return;

        foreach (var (key, hex) in map)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            // Кисти из BAML-загрузки могут оказаться заморожены (FrozenException) —
            // тогда подменяем запись словаря; ссылки в XAML — DynamicResource, обновятся сами.
            if (app.Resources[key] is SolidColorBrush brush && !brush.IsFrozen)
                brush.Color = color;
            else
                app.Resources[key] = new SolidColorBrush(color);
        }

        IsLight = light;
        Storage.Settings.Theme = light ? "light" : "dark";
        Storage.SaveSettings();
        Storage.Log($"Тема: {(light ? "светлая" : "тёмная")} применена");
        Changed?.Invoke();
    }

    public static void Toggle() => Apply(!IsLight);
}
