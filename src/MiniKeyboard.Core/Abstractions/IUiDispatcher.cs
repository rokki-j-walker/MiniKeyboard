namespace MiniKeyboard.Abstractions;

/// <summary>
/// Постинг действия в UI-поток. В WPF — Dispatcher.BeginInvoke,
/// в WinForms — Control.BeginInvoke. ViewModel не знает о фреймворке.
/// </summary>
public interface IUiDispatcher
{
    void Post(Action action);
}
