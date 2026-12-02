using MiniKeyboard.Services;

namespace MiniKeyboard.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // глобальные обработчики → лог (до создания формы)
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Storage.Log($"ИСКЛЮЧЕНИЕ (UI): {e.Exception}");
            MessageBox.Show(e.Exception.Message, "MiniKeyboard — ошибка",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) Storage.Log($"ИСКЛЮЧЕНИЕ (домен): {ex}");
        };

        ApplicationConfiguration.Initialize(); // high-DPI (PerMonitorV2) + visual styles + fonts
        Application.Run(new MainForm());
    }
}
