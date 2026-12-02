using MiniKeyboard.Abstractions;

namespace MiniKeyboard.Services;

/// <summary>WPF-адаптер: постинг в UI-поток через Dispatcher приложения.</summary>
public sealed class WpfUiDispatcher : IUiDispatcher
{
    public void Post(Action action)
        => System.Windows.Application.Current?.Dispatcher.BeginInvoke(action);
}
