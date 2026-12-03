using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiniKeyboard.Services;

/// <summary>
/// Языки: файлы переводов в папке <b>lang</b> рядом с exe (MK-42):
/// lang/*.json = { "name", "strings": {ru→lokal} }.
/// Источник строк — русский (коды в коде = RU); другие языки переводят по словарю,
/// при отсутствии перевода возвращается оригинал. Выбранный язык — settings.json;
/// если файла языка нет → запуск на английском (MK-42.6).
/// Смена языка → событие <see cref="Changed"/>.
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
        Current = ResolveCurrentLanguage();
    }

    /// <summary>
    /// Текущий язык: settings.Language, если его файл есть в lang/; иначе — en (MK-42.6).
    /// Настройка не перезаписывается — файл может появиться позже.
    /// </summary>
    private static string ResolveCurrentLanguage()
    {
        var wanted = Storage.Settings.Language;
        if (string.IsNullOrWhiteSpace(wanted)) return "ru"; // первый запуск: ru.json создан
        lock (_lock)
        {
            if (_all.ContainsKey(wanted)) return wanted;
        }
        Storage.Log($"Языковой файл «{wanted}» не найден — запуск на английском (MK-42)");
        return "en";
    }

    /// <summary>Папка языков: lang/ рядом с exe (MK-42). Нет прав на запись → %APPDATA%.</summary>
    private static string Dir
    {
        get
        {
            var local = Path.Combine(AppContext.BaseDirectory, "lang");
            try
            {
                Directory.CreateDirectory(local);
                return local;
            }
            catch (Exception ex)
            {
                // Program Files и т.п. — fallback в профиль (MK-42.7)
                Storage.Log($"Папка lang недоступна ({ex.Message}) — использую %APPDATA%\\MiniKeyboard\\langs");
                var appData = Path.Combine(Storage.Root, "langs");
                Directory.CreateDirectory(appData);
                return appData;
            }
        }
    }

    private static void LoadLanguages()
    {
        var dir = Dir;

        // MK-42.3: миграция из старого места (%APPDATA%\langs), если там были файлы,
        // а в новой папке ещё ничего нет
        try
        {
            var old = Path.Combine(Storage.Root, "langs");
            if (Directory.Exists(old) &&
                !Directory.EnumerateFiles(dir, "*.json").Any() &&
                Directory.EnumerateFiles(old, "*.json").Any())
            {
                foreach (var f in Directory.EnumerateFiles(old, "*.json"))
                    File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), overwrite: false);
                Storage.Log($"Языковые файлы перенесены из %APPDATA%\\MiniKeyboard\\langs в {dir}");
            }
        }
        catch (Exception ex) { Storage.Log($"Миграция языков не удалась: {ex.Message}"); }

        // файлы по умолчанию — при первом запуске
        EnsureDefault(dir, "ru", "Русский", new Dictionary<string, string>()); // источник: без перевода
        EnsureDefault(dir, "en", "English", BuiltinEn);

        var list = new List<LangInfo>();
        var found = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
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
                Storage.Log($"ОШИБКА языкового файла {Path.GetFileName(file)}: {ex.Message}");
            }
        }

        // дополняем en встроенными ключами, которых нет в файле (файл мог быть создан раньше)
        bool enMerged = false;
        if (found.TryGetValue("en", out var en))
        {
            foreach (var kv in BuiltinEn)
                if (!en.ContainsKey(kv.Key)) { en[kv.Key] = kv.Value; enMerged = true; }
        }
        else
        {
            // en.json создать не удалось (нет прав) — английский всё равно работает из BuiltinEn (MK-42.6)
            found["en"] = new Dictionary<string, string>(BuiltinEn);
        }

        lock (_lock) _all.Clear();
        lock (_lock)
        {
            foreach (var kv in found) _all[kv.Key] = kv.Value;
        }
        lock (_patternLock) _patternCache.Clear(); // словари обновились — кэш шаблонов устарел

        // MK-08/MK-42: файл на диске дополняем, чтобы en.json всегда совпадал с BuiltinEn
        if (enMerged && found.ContainsKey("en"))
            WriteLangFile(dir, "en", "English", en!);

        Languages = list.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void WriteLangFile(string dir, string code, string name, Dictionary<string, string> strings)
    {
        try
        {
            var doc = new LangFile { Name = name, Strings = strings };
            File.WriteAllText(Path.Combine(dir, code + ".json"), JsonSerializer.Serialize(doc, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }));
        }
        catch (Exception ex) { Storage.Log($"ОШИБКА записи языкового файла {code}.json: {ex.Message}"); }
    }

    private static void EnsureDefault(string dir, string code, string name, Dictionary<string, string> strings)
    {
        var path = Path.Combine(dir, code + ".json");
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
            // MK-30: Regex.Escape НЕ экранирует '}', поэтому "{0}" даёт "\{0}",
            // а не "\{0\}" — старая замена не срабатывала и regex искал литерал "{0}".
            var pattern = "^" + System.Text.RegularExpressions.Regex.Escape(key)
                .Replace(@"\{0}", "(.*?)").Replace(@"\{1}", "(.*?)") + "$";
            rx = new System.Text.RegularExpressions.Regex(pattern,
                System.Text.RegularExpressions.RegexOptions.Compiled);
            _patternCache[key] = rx;
            return rx;
        }
    }

    /// <summary>Перевод многострочного текста (построчно; учитывает \r\n — MK-30.3).</summary>
    public static string TMulti(string text)
    {
        if (string.Equals(Current, "ru", StringComparison.OrdinalIgnoreCase)) return text;
        return string.Join("\n", text.Split('\n').Select(line => T(line.TrimEnd('\r'))));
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
        ["Удаление"] = "Deletion",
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
        // триггеры
        ["● Нажатие"] = "● Press",
        ["↺ Против часовой"] = "↺ Counter-clockwise",
        ["↻ По часовой"] = "↻ Clockwise",
        // план заливки (MK-41)
        ["L{0} · {1} · {2} → {3}"] = "L{0} · {1} · {2} → {3}",
        ["L{0} · {1} · {2} → {3}  [{4} отч.]"] = "L{0} · {1} · {2} → {3}  [{4} rep.]",
        // медиа/мышь (MK-41: источник — русский в Protocol.cs)
        ["Воспроизведение/Пауза"] = "Play/Pause",
        ["Предыдущий трек"] = "Prev track",
        ["Следующий трек"] = "Next track",
        ["Звук выкл."] = "Mute",
        ["Громкость+"] = "Volume+",
        ["Громкость−"] = "Volume−",
        ["Мышь: левая"] = "Mouse: left",
        ["Мышь: правая"] = "Mouse: right",
        ["Мышь: средняя"] = "Mouse: middle",
        ["Колесо мыши вверх"] = "Mouse wheel up",
        ["Колесо мыши вниз"] = "Mouse wheel down",
        ["Ctrl + колесо мыши вверх"] = "Ctrl + mouse wheel up",
        ["Ctrl + колесо мыши вниз"] = "Ctrl + mouse wheel down",
        ["Shift + колесо мыши вверх"] = "Shift + mouse wheel up",
        ["Shift + колесо мыши вниз"] = "Shift + mouse wheel down",
        ["Alt + колесо мыши вверх"] = "Alt + mouse wheel up",
        ["Alt + колесо мыши вниз"] = "Alt + mouse wheel down",
        // сверка (MK-41)
        ["{0}: {1} ({2})"] = "{0}: {1} ({2})",
        ["Заливка… {0}/{1}"] = "Flashing… {0}/{1}",
        ["Ожидание действий с устройства…"] = "Waiting for device actions…",
        ["— в проекте не назначено"] = "— not assigned in the project",
        ["✓ совпадает с назначением"] = "✓ matches the assignment",
        ["✗ в проекте: {0}"] = "✗ in project: {0}",
        // прочие сырые строки (MK-31)
        ["Масштаб:"] = "Scale:",
        ["⚠ другое устройство"] = "⚠ different device",
        ["Масштаб отображения — раскладку не меняет. Размер сетки — правый клик по полю"]
            = "Display scale — layout unchanged. Grid size — right-click the field",
        ["Масштаб"] = "Scale",
        ["Клавиша"] = "Key",
        ["Вырезать"] = "Cut",
        ["Копировать"] = "Copy",
        ["Вставить"] = "Paste",
        ["Размер сетки"] = "Grid size",
        ["Привязать к выбранному устройству"] = "Bind to the selected device",
        ["Снять привязку по серийнику"] = "Unbind by serial number",
        ["Привязка проекта к устройству — правый клик"] = "Project-device binding — right click",
        ["Устройство (полное имя — в списке)"] = "Device (full name — in the list)",
        ["Устройство"] = "Device",
        ["Список проектов"] = "Project list",
        ["Поиск клавиши"] = "Key search",
        ["Поле раскладки"] = "Layout field",
        ["Редактор шаблонов"] = "Template editor",
        ["⚙ Редактор шаблонов"] = "⚙ Template editor",
        ["Шаблоны"] = "Templates",
        ["Имя шаблона"] = "Template name",
        ["Состав (кнопки и крутилки)"] = "Contents (buttons and encoders)",
        ["＋ Новый"] = "+ New",
        ["＋ Кнопка"] = "+ Button",
        ["＋ Крутилка"] = "+ Encoder",
        ["− Убрать"] = "− Remove",
        ["В шаблоне нет элементов — добавьте кнопку или крутилку"]
            = "No controls in the template — add a button or encoder",
        ["Шаблон с таким именем уже есть"] = "A template with this name already exists",
        ["Введите имя шаблона"] = "Enter a template name",
        ["Конфликт слота {0}: «{1}» и «{2}»"] = "Slot {0} conflict: “{1}” and “{2}”",
        ["Удалить шаблон «{0}»?"] = "Delete template “{0}”?",
        ["Есть несохранённые изменения шаблона. Закрыть без сохранения?"]
            = "The template has unsaved changes. Close without saving?",
        ["Переименовать элемент"] = "Rename control",
        ["ОК"] = "OK",
        ["LED-режимы отправляются на устройство сразу — не привязываются к кнопке."]
            = "LED modes are sent to the device immediately — not bound to a button.",
        ["Заливка…"] = "Flashing…",
        ["Действие не задано"] = "No action set",
        ["неизвестная клавиша «{0}»"] = "unknown key “{0}”",
        ["неизвестное медиа-действие «{0}»"] = "unknown media action “{0}”",
        ["слот неизвестен — пропущен"] = "unknown slot — skipped",
        ["⚠ L{0} · {1} · {2}: слот неизвестен — пропущен"] = "⚠ L{0} · {1} · {2}: unknown slot — skipped",
        ["⚠ L{0} · {1}: {2}"] = "⚠ L{0} · {1}: {2}",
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
        ["Подключено"] = "Connected",
        ["Подключено: {0}"] = "Connected: {0}",
        // заголовки оверлеев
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
