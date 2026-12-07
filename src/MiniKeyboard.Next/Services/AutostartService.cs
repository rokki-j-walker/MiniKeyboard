using Microsoft.Win32;

namespace MiniKeyboard.Next.Services;

/// <summary>
/// Автозагрузка вместе с Windows: значение в HKCU\...\CurrentVersion\Run.
/// Формат: "путь\к\exe" --autostart — маркер говорит приложению, что это
/// запуск с системой (для выбора «свернуть в трей при автозагрузке»).
/// Путь переписывается при каждом изменении настроек (portable-сборку могут
/// перенести — освежаем).
/// </summary>
public static class AutostartService
{
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MiniKeyboard.Next";
    private const string Arg = "--autostart";

    /// <summary>Сейчас добавлено в автозагрузку?</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            return key?.GetValue(ValueName) is not null;
        }
        catch { return false; }
    }

    /// <summary>Переписать значение реестра по текущим настройкам (вкл → запись, выкл → удаление).</summary>
    public static void Refresh()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (key is null) return;
            if (SettingsService.Autostart)
            {
                string exe = Environment.ProcessPath
                    ?? Application.ExecutablePath;         // путь к текущему exe
                key.SetValue(ValueName, $"\"{exe}\" {Arg}"); // кавычки — путь может содержать пробелы
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch { /* нет прав — не критично, галочка вернётся по факту при следующем открытии */ }
    }

    /// <summary>Синхронизировать флаг настроек с фактическим состоянием реестра (вызывается при старте).</summary>
    public static void SyncFromRegistry()
    {
        SettingsService.Autostart = IsEnabled();
    }
}
