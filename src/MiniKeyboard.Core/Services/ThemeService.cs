using MiniKeyboard.Abstractions;

namespace MiniKeyboard.Services;

/// <summary>
/// Состояние темы в Core: считывает/сохраняет выбор в settings.json,
/// пишет в лог и шлёт <see cref="Changed"/>. Цвета применяет адаптер
/// UI-фреймворка, подписанный на событие.
/// </summary>
public sealed class ThemeService : IThemeService
{
    public bool IsLight { get; private set; }

    public event Action? Changed;

    public ThemeService()
    {
        IsLight = Storage.Settings.Theme == "light";
    }

    public void Apply(bool light)
    {
        IsLight = light;
        Storage.Settings.Theme = light ? "light" : "dark";
        Storage.SaveSettings();
        Storage.Log($"Тема: {(light ? "светлая" : "тёмная")} применена");
        Changed?.Invoke();
    }

    public void Toggle() => Apply(!IsLight);
}
