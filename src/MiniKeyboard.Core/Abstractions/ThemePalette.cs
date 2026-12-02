namespace MiniKeyboard.Abstractions;

/// <summary>
/// Палитра тем (только данные: токен → hex/ARGB). Фреймворк-нейтральна:
/// WPF-адаптер превращает в SolidColorBrush, WinForms — в Color.
/// Токены повторяют ключи ресурсов WPF-темы (B.*).
/// </summary>
public static class ThemePalette
{
    public static readonly IReadOnlyDictionary<string, string> Dark = new Dictionary<string, string>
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

    public static readonly IReadOnlyDictionary<string, string> Light = new Dictionary<string, string>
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
}
