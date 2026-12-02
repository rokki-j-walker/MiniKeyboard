using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiniKeyboard.Services;

/// <summary>
/// Языки: файлы %APPDATA%\MiniKeyboard\langs\*.json ({ "name", "strings": {ru→lokal} }).
/// Источник строк — русский (коды в коде = RU); другие языки переводят по словарю,
/// при отсутствии перевода возвращается оригинал. Смена языка → событие <see cref="Changed"/>.
/// </summary>
public static class LangService
{
    public sealed record LangInfo(string Code, string Name);

    private sealed class LangFile
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("strings")] public Dictionary<string, string> Strings { get; set; } = new();
    }

    private static readonly Dictionary<string, Dictionary<string, string>> _all = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _lock = new();

    /// <summary>Доступные языки (из файлов).</summary>
    public static IReadOnlyList<LangInfo> Languages { get; private set; } = Array.Empty<LangInfo>();

    /// <summary>Код текущего языка ("ru", "en", …).</summary>
    public static string Current { get; private set; } = "ru";

    /// <summary>Английский — только код en (раньше любое не-ru считалось английским — MK-08).</summary>
    public static bool IsEnglish => string.Equals(Current, "en", StringComparison.OrdinalIgnoreCase);

    public static event Action? Changed;

    // кэш regex для шаблонов с плейсхолдерами (MK-08: не строить regex на каждый вызов T)
    private static readonly Dictionary<string, System.Text.RegularExpressions.Regex> _patternCache = new();
    private static readonly object _patternLock = new();

    static LangService()
    {
        try { LoadLanguages(); }
        catch { Languages = Array.Empty<LangInfo>(); }
        Current = string.IsNullOrWhiteSpace(Storage.Settings.Language) ? "ru" : Storage.Settings.Language;
    }

    private static string Dir
    {
        get
        {
            var dir = Path.Combine(Storage.Root, "langs");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private static void LoadLanguages()
    {
        // файлы по умолчанию — при первом запуске
        EnsureDefault("ru", "Русский", new Dictionary<string, string>()); // источник: без перевода
        EnsureDefault("en", "English", BuiltinEn);

        var list = new List<LangInfo>();
        var found = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(Dir, "*.json"))
        {
            try
            {
                var doc = JsonSerializer.Deserialize<LangFile>(File.ReadAllText(file));
                var code = Path.GetFileNameWithoutExtension(file);
                if (doc is null || code.Length == 0) continue;
                found[code] = doc.Strings;
                list.Add(new LangInfo(code, string.IsNullOrWhiteSpace(doc.Name) ? code : doc.Name));
            }
            catch (Exception ex)
            {
                MiniKeyboard.Services.Storage.Log($"ОШИБКА языкового файла {Path.GetFileName(file)}: {ex.Message}");
            }
        }

        // дополняем en встроенными ключами, которых нет в файле (файл мог быть создан раньше)
        bool enMerged = false;
        if (found.TryGetValue("en", out var en))
        {
            foreach (var kv in BuiltinEn)
                if (!en.ContainsKey(kv.Key)) { en[kv.Key] = kv.Value; enMerged = true; }
        }

        lock (_lock) _all.Clear();
        lock (_lock)
        {
            foreach (var kv in found) _all[kv.Key] = kv.Value;
        }
        lock (_patternLock) _patternCache.Clear(); // словари обновились — кэш шаблонов устарел

        // MK-08: файл на диске дополняем, чтобы en.json всегда совпадал с BuiltinEn
        if (enMerged && found.ContainsKey("en"))
            WriteLangFile("en", "English", en!);

        Languages = list.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void WriteLangFile(string code, string name, Dictionary<string, string> strings)
    {
        try
        {
            var doc = new LangFile { Name = name, Strings = strings };
            File.WriteAllText(Path.Combine(Dir, code + ".json"), JsonSerializer.Serialize(doc, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }));
        }
        catch (Exception ex) { Storage.Log($"ОШИБКА записи языкового файла {code}.json: {ex.Message}"); }
    }

    private static void EnsureDefault(string code, string name, Dictionary<string, string> strings)
    {
        var path = Path.Combine(Dir, code + ".json");
        if (File.Exists(path)) return;
        var doc = new LangFile { Name = name, Strings = strings };
        File.WriteAllText(path, JsonSerializer.Serialize(doc, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }));
    }

    /// <summary>
    /// Перевод: ru → как есть; иные языки → точный словарь, иначе шаблон с
    /// плейсхолдерами ({0}, {1}… → регэксп-совпадение), иначе оригинал.
    /// </summary>
    public static string T(string text)
    {
        if (string.Equals(Current, "ru", StringComparison.OrdinalIgnoreCase)) return text;
        lock (_lock)
        {
            if (!_all.TryGetValue(Current, out var dict)) return text;
            if (dict.TryGetValue(text, out var translated)) return translated;

            // динамические строки: "Слой 2 — отправлен…" → шаблон "Слой {0} — отправлен…"
            foreach (var kv in dict)
            {
                if (kv.Key.IndexOf('{') < 0) continue;
                var m = Pattern(kv.Key).Match(text);
                if (!m.Success) continue;
                var args = new string[m.Groups.Count - 1];
                for (int i = 0; i < args.Length; i++) args[i] = m.Groups[i + 1].Value;
                try { return string.Format(kv.Value, args); }
                catch { return kv.Value; }
            }
        }
        return text;
    }

    /// <summary>Regex шаблона с плейсхолдерами — строится один раз на ключ (MK-08).</summary>
    private static System.Text.RegularExpressions.Regex Pattern(string key)
    {
        lock (_patternLock)
        {
            if (_patternCache.TryGetValue(key, out var rx)) return rx;
            var pattern = "^" + System.Text.RegularExpressions.Regex.Escape(key)
                .Replace(@"\{0\}", "(.*?)").Replace(@"\{1\}", "(.*?)") + "$";
            rx = new System.Text.RegularExpressions.Regex(pattern,
                System.Text.RegularExpressions.RegexOptions.Compiled);
            _patternCache[key] = rx;
            return rx;
        }
    }

    /// <summary>Перевод многострочного текста (построчно).</summary>
    public static string TMulti(string text)
    {
        if (string.Equals(Current, "ru", StringComparison.OrdinalIgnoreCase)) return text;
        return string.Join('\n', text.Split('\n').Select(line => T(line)));
    }

    /// <summary>Сменить язык по коду (из списка).</summary>
    public static void Select(string code)
    {
        if (string.Equals(Current, code, StringComparison.OrdinalIgnoreCase)) return;
        if (Languages.All(l => !string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase))) return;
        Current = code;
        Storage.Settings.Language = code;
        Storage.SaveSettings();
        Changed?.Invoke();
    }

    /// <summary>Быстрое переключение ru⇄en (кнопка-тумблер).</summary>
    public static void Toggle() => Select(IsEnglish ? "ru" : "en");

    // ================= Встроенные переводы (en по умолчанию) =================

    private static readonly Dictionary<string, string> BuiltinEn = new()
    {
        // статусы/сообщения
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
        ["Откат к последней сохранённой конфигурации"] = "Revert to last saved configuration",
        ["Выделение снято"] = "Selection cleared",
        ["Поле очищено"] = "Field cleared",
        ["Нечего заливать — нет назначений"] = "Nothing to flash — no assignments",
        // паспорт
        ["Шаблон:"] = "Template:",
        ["Назначено:"] = "Assigned:",
        ["Слои:"] = "Layers:",
        ["Привязка:"] = "Binding:",
        ["Обновлён:"] = "Updated:",
        ["Снапшоты:"] = "Snapshots:",
        // секции
        ["ПРОЕКТЫ"] = "PROJECTS",
        ["СВОДКА"] = "SUMMARY",
        ["ДОСТУПНЫЕ КНОВКИ"] = "AVAILABLE KEYS",
        ["ПАСПОРТ"] = "SUMMARY",
        ["ПАЛИТРА"] = "AVAILABLE KEYS",
        ["ГОРЯЧИЕ КЛАВИШИ"] = "HOTKEYS",
        ["НАЗНАЧЕНИЕ"] = "ACTION",
        ["СВЕРКА С УСТРОЙСТВОМ"] = "DEVICE CHECK",
        ["Очистить действие"] = "Clear action",
        ["Слой:"] = "Layer:",
        ["Сетка:"] = "Grid:",
        ["✕ Очистить слой"] = "✕ Clear layer",
        // категории
        ["Клавиши"] = "Keys",
        ["Медиа"] = "Media",
        ["Мышь"] = "Mouse",
        ["Модификаторы (для комбинаций):"] = "Modifiers (for combos):",
        // подвал
        ["💾 Сохранить и залить"] = "💾 Save && flash",
        ["↶ Отмена"] = "↶ Undo",
        ["↷ Повтор"] = "↷ Redo",
        ["⬆ Экспорт"] = "⬆ Export",
        ["⬇ Импорт"] = "⬇ Import",
        ["🕘 История"] = "🕘 History",
        ["Отмена"] = "Cancel",
        // горячие клавиши
        ["Delete — удалить выбранное"] = "Delete — remove selection",
        ["Ctrl+клик — выбрать несколько"] = "Ctrl+click — multi-select",
        ["Ctrl+Z / Ctrl+Y — отмена / повтор"] = "Ctrl+Z / Ctrl+Y — undo / redo",
        ["Колесо — масштаб сетки"] = "Wheel — grid zoom",
        ["СКМ — панорама поля"] = "MMB — pan the field",
        ["Двойной клик — добавить из палитры"] = "Double-click — add from palette",
        // поле
        ["Пусто. Перетащите элементы из палитры слева (или дважды щёлкните)"]
            = "Empty. Drag items from the palette on the left (or double-click)",
        // подсказки
        ["Пересканировать устройства"] = "Rescan devices",
        ["Язык интерфейса (RU / EN)"] = "Interface language",
        ["Тёмная / светлая тема"] = "Dark / light theme",
        ["Свернуть"] = "Minimize",
        ["Развернуть / восстановить"] = "Maximize / restore",
        ["Закрыть"] = "Close",
        ["Новый проект"] = "New project",
        ["Удалить выбранный проект"] = "Delete selected project",
        ["Сохранить проект и отправить раскладку на устройство (сначала покажет план заливки)"]
            = "Save project and send layout to device (shows a flash plan first)",
        ["Ctrl+Z — отменить последнее действие"] = "Ctrl+Z — undo last action",
        ["Ctrl+Y / Ctrl+Shift+Z — вернуть"] = "Ctrl+Y / Ctrl+Shift+Z — redo",
        ["Сохранить копию проекта в файл"] = "Save a copy of the project to file",
        ["Загрузить проект из файла"] = "Load a project from file",
        ["Снапшоты прошитых конфигураций"] = "Snapshots of flashed configurations",
        ["Удалить все назначения текущего слоя"] = "Remove all assignments of the current layer",
        ["Поиск клавиши (например: vol, f5, esc)"] = "Search key (e.g.: vol, f5, esc)",
        // оверлей
        ["Имя проекта"] = "Project name",
        ["Шаблон устройства (можно без шаблона)"] = "Device template (can be empty)",
        ["Создать"] = "Create",
        ["Удалить"] = "Delete",
        ["Закрыть"] = "Close",
        ["Загрузить"] = "Load",
        ["Залить"] = "Flash",
        ["Сохранить и выйти"] = "Save and exit",
        ["Выйти без сохранения"] = "Exit without saving",
        ["Завершённые снапшоты"] = "Completed snapshots",
        // статусы с плейсхолдерами (динамические)
        ["Найдено устройств: {0}"] = "Devices found: {0}",
        ["Слой {0}"] = "Layer {0}",
        ["Слой {0} — отправлен на устройство"] = "Layer {0} — sent to device",
        ["Слой {0}: очищено назначений — {1}"] = "Layer {0}: {1} assignment(s) cleared",
        ["Слой {0} и так пуст"] = "Layer {0} is already empty",
        ["Проект «{0}» загружен"] = "Project “{0}” loaded",
        ["Проект «{0}» загружен (есть несохранённые изменения)"] = "Project “{0}” loaded (unsaved changes)",
        ["Проект «{0}» создан без шаблона — перетаскивайте плитки «Кнопка»/«Крутилка»"]
            = "Project “{0}” created without template — drag the “Button”/“Encoder” tiles",
        ["Проект «{0}» создан из шаблона «{1}»"] = "Project “{0}” created from template “{1}”",
        ["Проект «{0}» удалён"] = "Project “{0}” deleted",
        ["Элемент удалён из раскладки"] = "Element removed from layout",
        ["Удалено элементов: {0}"] = "{0} element(s) removed",
        ["Скопировано: 1 элемент"] = "Copied: 1 element",
        ["Скопировано элементов: {0}"] = "{0} element(s) copied",
        ["Вырезано: 1 элемент"] = "Cut: 1 element",
        ["Вырезано элементов: {0}"] = "{0} element(s) cut",
        ["Вставлено: 1 элемент"] = "Pasted: 1 element",
        ["Вставлено элементов: {0}"] = "{0} element(s) pasted",
        ["Вставка невозможна: поле заполнено ({0}×{1})"] = "Cannot paste: field is full ({0}×{1})",
        ["Поле заполнено ({0}×{1}) — элемент не добавлен. Увеличьте сетку или освободите ячейку."]
            = "Field is full ({0}×{1}) — element not added. Enlarge the grid or free a cell.",
        ["Поле очищено: удалено элементов — {0} (Ctrl+Z вернёт)"]
            = "Field cleared: {0} element(s) removed (Ctrl+Z restores)",
        ["Выделено рамкой: {0}"] = "{0} selected by marquee",
        ["Рамка не захватила элементов"] = "Marquee caught no elements",
        ["Выбрано элементов: {0}"] = "{0} element(s) selected",
        ["Назначено (слой {0}): {1}"] = "Assigned (layer {0}): {1}",
        ["Сетка {0}×{1} — разведено элементов из дублей: {2}"]
            = "Grid {0}×{1} — moved {2} element(s) out of duplicates",
        ["Сетка {0}"] = "Grid {0}",
        ["Перетащите элементы из палитры"] = "Drag items from the palette",
        // каталог/группы
        ["Ряд цифр"] = "Number row",
        ["Буквы (QWERTY)"] = "Letters (QWERTY)",
        ["Функциональные"] = "Function keys",
        ["Служебные"] = "Navigation",
        ["Медиа"] = "Media",
        // триггеры
        ["● Нажатие"] = "● Press",
        ["↺ Против часовой"] = "↺ Counter-clockwise",
        ["↻ По часовой"] = "↻ Clockwise",
        // слоты
        ["слот {0}"] = "slot {0}",
        ["слоты {0}/{1}/{2}"] = "slots {0}/{1}/{2}",
        // шаблоны и ручные элементы
        ["— Без шаблона —"] = "— No template —",
        ["Без шаблона"] = "No template",
        ["3 кнопки + крутилка"] = "3 buttons + encoder",
        ["Mini16 (16 кнопок + 3 крутилки)"] = "Mini16 (16 buttons + 3 encoders)",
        ["Кнопка"] = "Button",
        ["Крутилка"] = "Encoder",
        ["Энкодер"] = "Encoder",
        ["Кнопка {0}"] = "Button {0}",
        ["Крутилка {0}"] = "Encoder {0}",
        ["● есть изменения"] = "● unsaved changes",
        ["Слой {0} — отправлен на устройство"] = "Layer {0} — sent to device",
        ["Подключено"] = "Connected",
        ["Подключено: {0}"] = "Connected: {0}",
        ["Найдено устройств: {0}"] = "Devices found: {0}",
        // заголовки оверлеев
        ["Новый проект"] = "New project",
        ["Удаление проекта"] = "Delete project",
        ["Несохранённые изменения"] = "Unsaved changes",
        ["Заливка на устройство"] = "Flash to device",
        ["История заливок"] = "Flash history",
        ["Удалить проект «{0}»? Это действие нельзя отменить."]
            = "Delete project “{0}”? This cannot be undone.",
        ["В проекте «{0}» есть несохранённые изменения. Черновик автосохранён."]
            = "Project “{0}” has unsaved changes. A draft was autosaved.",
    };
}
