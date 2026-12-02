namespace MiniKeyboard.Services;

/// <summary>
/// Переключатель языка RU/EN «на лету»: словарь переводов для текстов,
/// которые живут в коде (статусы, подсказки). Разметка XAML при желании
/// тоже может пользоваться T() через биндинги.
/// </summary>
public static class LangService
{
    public static bool IsEnglish => Storage.Settings.Language == "en";

    public static event Action? Changed;

    private static readonly Dictionary<string, string> RuToEn = new(StringComparer.Ordinal)
    {
        // --- статусы/общее ---
        ["Готово"] = "Ready",
        ["Устройство не подключено"] = "Device not connected",
        ["Нет подключения — команда не отправлена"] = "Not connected — command not sent",
        ["Нет подключения — LED-команда не отправлена"] = "Not connected — LED command not sent",
        ["Назначение очищено"] = "Action cleared",
        ["Сначала выберите кнопку"] = "Select a button first",
        ["Отменять нечего"] = "Nothing to undo",
        ["Возвращать нечего"] = "Nothing to redo",
        ["Отменено (Undo)"] = "Undone (Undo)",
        ["Возвращено (Redo)"] = "Redone (Redo)",
        ["Выберите кнопку в поле слева"] = "Select a button in the field on the left",
        ["Не назначено — выберите действие"] = "Not assigned — pick an action",
        ["Снапшот не прочитан"] = "Snapshot could not be read",
        ["Импорт не удался — файл не похож на проект"] = "Import failed — file is not a project",
        ["Устройства не найдены — подключите и нажмите ↻"] = "No devices found — plug in and press ↻",
        ["Слой {0}"] = "Layer {0}",
        ["Слой {0} — отправлен на устройство"] = "Layer {0} — sent to device",
        ["Слой {0}: очищено назначений — {1}"] = "Layer {0}: {1} assignment(s) cleared",
        ["Слой {0} и так пуст"] = "Layer {0} is already empty",
        ["Откат к последней сохранённой конфигурации"] = "Reverted to last saved configuration",
        ["Проект «{0}» загружен"] = "Project “{0}” loaded",
        ["Проект «{0}» загружен (есть несохранённые изменения)"] = "Project “{0}” loaded (unsaved changes)",
        ["Проект сохранён, но устройство не подключено — заливка пропущена"] = "Project saved, device not connected — flash skipped",
        ["Проект сохранён. Нечего заливать — нет назначений"] = "Project saved. Nothing to flash — no assignments",
        ["Заливка…"] = "Flashing…",
        ["Заливка завершена: {0} пакет(ов) · {1}"] = "Flash complete: {0} packet(s) · {1}",
        ["Сетка {0}"] = "Grid {0}",
        ["Введите имя проекта"] = "Enter a project name",
        ["Проект с таким именем уже существует"] = "A project with this name already exists",
        ["Удалить проект «{0}»? Это действие нельзя отменить."] = "Delete project “{0}”? This cannot be undone.",
        ["В проекте «{0}» есть несохранённые изменения. Черновик автосохранён."] = "Project “{0}” has unsaved changes. A draft was autosaved.",
        ["Экспорт → {0}"] = "Export → {0}",
        ["Импорт выполнен: «{0}»"] = "Imported: “{0}”",
        ["Элемент уже в поле"] = "Already in the field",
        ["Копирование доступно только для добавляемых вручную элементов — шаблонные слоты уникальны"]
            = "Copy is only available for manually added controls — template slots are unique",
        ["Выбрано элементов: {0}"] = "{0} item(s) selected",
        ["Ожидание действий с устройства…"] = "Waiting for device actions…",
        ["— в проекте не назначено"] = "— not assigned in project",
        ["✓ совпадает с назначением"] = "✓ matches the assignment",
        ["Наблюдение:"] = "Observed:",
        ["Наблюдатель: consumer-интерфейс открыт"] = "Observer: consumer interface opened",
    };

    /// <summary>Перевод строки: RU→EN (если включён EN), иначе — как есть.</summary>
    public static string T(string text)
    {
        if (!IsEnglish) return text;
        // поддержка плейсхолдеров {0}: переводим шаблон целиком
        return RuToEn.TryGetValue(text, out var en) ? en : text;
    }

    public static void Toggle()
    {
        Storage.Settings.Language = IsEnglish ? "ru" : "en";
        Storage.SaveSettings();
        Changed?.Invoke();
    }
}
