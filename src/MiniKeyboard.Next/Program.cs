using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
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
}
