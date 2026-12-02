using System.Windows;
using System.Windows.Media;
using MiniKeyboard.Abstractions;

namespace MiniKeyboard.Services;

/// <summary>
/// WPF-адаптер темы: подписывается на Core-<see cref="IThemeService.Changed"/>
/// и перекрашивает SolidColorBrush в ресурсах приложения из <see cref="ThemePalette"/>.
/// </summary>
public static class WpfThemeService
{
    /// <summary>Повесить адаптер на Core-сервис и сразу применить текущую тему.</summary>
    public static void Attach(IThemeService theme)
    {
        theme.Changed += () => Apply(theme.IsLight);
        Apply(theme.IsLight);
    }

    private static void Apply(bool light)
    {
        var app = Application.Current;
        if (app is null) return;

        var map = light ? ThemePalette.Light : ThemePalette.Dark;
        foreach (var (key, hex) in map)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            // кисти из BAML могут быть заморожены (FrozenException) — тогда подменяем запись словаря
            if (app.Resources[key] is SolidColorBrush brush && !brush.IsFrozen)
                brush.Color = color;
            else
                app.Resources[key] = new SolidColorBrush(color);
        }
    }
}
