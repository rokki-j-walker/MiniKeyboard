using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        SettingsService.Load();  // язык/тема из %APPDATA% — ДО LangService
        LangService.Load();      // lang\*.json рядом с exe
        ThemeService.Load();     // тема из настроек
        PresetService.Load();    // предустановки по типу устройства (MK-53)
        Application.Run(new MainForm());
    }
}
