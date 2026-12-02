using MiniKeyboard.Abstractions;

namespace MiniKeyboard.WinForms.Ui;

/// <summary>WinForms-адаптер: постинг в UI-поток через Control.BeginInvoke.</summary>
public sealed class WinFormsUiDispatcher : IUiDispatcher
{
    private readonly Control _control;

    public WinFormsUiDispatcher(Control control) => _control = control;

    public void Post(Action action)
    {
        if (_control.IsDisposed) return;
        if (_control.InvokeRequired)
        {
            try { _control.BeginInvoke(action); }
            catch (ObjectDisposedException) { /* форма закрывается */ }
        }
        else
        {
            action();
        }
    }
}
