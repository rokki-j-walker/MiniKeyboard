using System.Runtime.InteropServices;
using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

static class Program
{
    /// <summary>Заголовок главного окна — по нему ищем уже запущенную копию.</summary>
    internal const string AppWindowTitle = "MINI KeyBoard";

    /// <summary>
    /// Системное сообщение «покажи себя»: вторая копия шлёт его первой
    /// (PostMessage одинаков в обоих процессах благодаря RegisterWindowMessage).
    /// </summary>
    internal static readonly uint WmShowMe = RegisterWindowMessage("MiniKeyboard.Next.ShowMe");

    private const string SingleInstanceMutex = @"Local\MiniKeyboard.Next.SingleInstance";

    [STAThread]
    static void Main(string[] args)
    {
        // Запрет нескольких копий: вторая сразу активирует первую (сообщение
        // ловит MainForm — восстановит окно даже из-под трея) и выходит.
        using var mutex = new Mutex(true, SingleInstanceMutex, out bool isNewInstance);
        if (!isNewInstance)
        {
            ActivateExisting();
            return;
        }

        ApplicationConfiguration.Initialize();
        SettingsService.Load();  // язык/тема/автозагрузка из %APPDATA% — ДО LangService
        AutostartService.SyncFromRegistry(); // реестр — источник истины по автозагрузке
        if (SettingsService.Autostart) AutostartService.Refresh(); // освежить путь к exe
        LangService.Load();      // lang\*.json рядом с exe
        ThemeService.Load();     // тема из настроек
        PresetService.Load();    // предустановки по типу устройства

        // старт в трее: автозапуск (--autostart из реестра) → галочка «при автозагрузке»
        bool fromAutostart = Array.Exists(args, a =>
            string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase));
        bool startInTray = fromAutostart && SettingsService.TrayOnAutostart;

        Application.Run(new MainForm { StartInTray = startInTray });
    }

    /// <summary>
    /// Попросить уже запущенную копию показать окно (обработчик — MainForm.WndProc)
    /// и поднять его наверх. ShowWindow/SetForegroundWindow — из этой, только что
    /// запущенной пользователем копии: у неё есть права на foreground, у фоновой —
    /// нет (Windows не даёт фоновым процессам воровать фокус).
    /// </summary>
    private static void ActivateExisting()
    {
        var h = FindWindow(null, AppWindowTitle);
        if (h == IntPtr.Zero) return;
        PostMessage(h, WmShowMe, IntPtr.Zero, IntPtr.Zero);      // показать (в т.ч. из трея)
        if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
        SetForegroundWindow(h);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    private const int SW_RESTORE = 9;
}
