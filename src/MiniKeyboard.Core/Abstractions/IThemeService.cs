namespace MiniKeyboard.Abstractions;

/// <summary>
/// Переключатель темы. Состояние и сохранение — здесь (Core),
/// применение цветов к контролам — за счёт адаптера UI-фреймворка
/// (подписывается на <see cref="Changed"/>).
/// </summary>
public interface IThemeService
{
    bool IsLight { get; }

    /// <summary>Применить тему: сохранить выбор и уведомить адаптер.</summary>
    void Apply(bool light);

    void Toggle();

    /// <summary>Сработало при смене темы — адаптер перекрашивает UI.</summary>
    event Action? Changed;
}
