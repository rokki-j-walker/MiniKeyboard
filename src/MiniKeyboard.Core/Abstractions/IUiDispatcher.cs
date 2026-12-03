namespace MiniKeyboard.Abstractions;

/// <summary>
/// Постинг действия в UI-поток: асинхронная постановка в очередь UI.
/// ViewModel не знает о конкретном UI-фреймворке.
/// </summary>
public interface IUiDispatcher
{
    void Post(Action action);
}
