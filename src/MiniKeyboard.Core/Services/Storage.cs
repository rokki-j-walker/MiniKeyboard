using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using MiniKeyboard.Models;

namespace MiniKeyboard.Services;

public sealed class AppSettings
{
    public string? LastProject { get; set; }
    public string Theme { get; set; } = "dark";
    public string Language { get; set; } = "ru";
    /// <summary>Масштаб поля (MK-29): UI-настройка, в проект не пишется.</summary>
    public double FieldZoom { get; set; } = 1.0;
    /// <summary>Выбранное устройство — переживает перезапуск (MK-16).</summary>
    public string? SelectedDevicePath { get; set; }
}

/// <summary>
/// JSON-хранилище в %APPDATA%\MiniKeyboard (projects / drafts / templates / snapshots / logs / settings).
/// MK-05: имена файлов с хэшем (нет коллизий «a:b»/«a?b» → «a_b.json»), битые файлы
/// уходят в карантин corrupt/, перезапись проекта — с .bak и проверкой целостности,
/// лог пишется фоновым потребителем канала (не блокирует UI).
/// </summary>
public static class Storage
{
    public static readonly string Root =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniKeyboard");

    public static readonly string ProjectsDir = Path.Combine(Root, "projects");
    public static readonly string DraftsDir = Path.Combine(Root, "drafts");
    public static readonly string TemplatesDir = Path.Combine(Root, "templates");
    public static readonly string LogsDir = Path.Combine(Root, "logs");
    public static readonly string SnapshotsDir = Path.Combine(Root, "snapshots");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // кириллица читаемо
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly object IoLock = new();

    // ---------- Фоновая запись лога (MK-05): UI только кладёт строку в канал ----------

    private static readonly Channel<string> LogChannel = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true });

    private static readonly Task LogTask = Task.Run(async () =>
    {
        await foreach (var text in LogChannel.Reader.ReadAllAsync())
        {
            try
            {
                var file = Path.Combine(LogsDir, $"app-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(file, text + Environment.NewLine);
            }
            catch { /* лог не критичен */ }
        }
    });

    static Storage()
    {
        Directory.CreateDirectory(ProjectsDir);
        Directory.CreateDirectory(DraftsDir);
        Directory.CreateDirectory(TemplatesDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(SnapshotsDir);
        LoadSettings();

        // дописать хвост лога и отложенный черновик при выходе
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { FlushDraft(); } catch { /* не критично */ }
            LogChannel.Writer.TryComplete();
            try { LogTask.Wait(2000); } catch { /* не критично */ }
        };
    }

    // ---------- Настройки ----------

    public static AppSettings Settings { get; private set; } = new();

    private static string SettingsPath => Path.Combine(Root, "settings.json");

    private static void LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
                Settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
        }
        catch { Settings = new AppSettings(); }
    }

    public static void SaveSettings()
    {
        lock (IoLock)
        {
            try { File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Settings, JsonOpts)); }
            catch (Exception ex) { Log($"ОШИБКА настроек: {ex.Message}"); }
        }
    }

    // ---------- Проекты ----------

    public static List<Project> LoadProjects()
    {
        var result = new List<Project>();
        lock (IoLock)
        {
            foreach (var file in Directory.EnumerateFiles(ProjectsDir, "*.json").ToList())
            {
                try
                {
                    var p = JsonSerializer.Deserialize<Project>(File.ReadAllText(file), JsonOpts);
                    if (p is { Name.Length: > 0 } && ValidateProject(p)) result.Add(p);
                    else if (p is not null) Log($"Проект {Path.GetFileName(file)}: невалидная схема — пропущен", LogLevel.Warn);
                }
                catch (Exception ex)
                {
                    Log($"ОШИБКА чтения {Path.GetFileName(file)}: {ex.Message}", LogLevel.Error);
                    Quarantine(file); // MK-05: битый файл не теряем, убираем из выдачи
                }
            }
        }
        return result.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Валидация схемы проекта (MK-36): null-коллекции не должны падать в VM/UI.</summary>
    private static bool ValidateProject(Project? p)
    {
        if (p is null) return false;
        if (p.Controls is null) { p.Controls = new List<ProjectControl>(); return false; }
        foreach (var c in p.Controls)
        {
            if (c is null) { p.Controls = new List<ProjectControl>(); return false; }
            if (c.Slots is null) c.Slots = new int?[3];
        }
        if (p.Binding is null) p.Binding = new ProjectBinding();
        if (p.GridCols < 2) p.GridCols = 2;
        if (p.GridRows < 2) p.GridRows = 2;
        return true;
    }

    public static Project? Load(string name)
    {
        string? path;
        lock (IoLock) path = ResolveExisting(name, ProjectsDir, "json");
        if (path is null) return null;
        lock (IoLock)
        {
            try
            {
                var p = JsonSerializer.Deserialize<Project>(File.ReadAllText(path), JsonOpts);
                // файл мог принадлежать другому проекту из старой коллизии имён — не отдаём чужое
                if (p is null || !string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return null;
                ValidateProject(p); // MK-36
                return p;
            }
            catch (Exception ex)
            {
                Log($"ОШИБКА чтения проекта {name}: {ex.Message}", LogLevel.Error);
                Quarantine(path);
                return null;
            }
        }
    }

    public static void Save(Project project)
    {
        project.UpdatedUtc = DateTime.UtcNow;
        var modern = ModernPath(ProjectsDir, project.Name, "json");
        var legacy = LegacyPath(ProjectsDir, project.Name, "json");
        var tmp = modern + ".tmp";
        lock (IoLock)
        {
            try
            {
                var json = SerializeProject(project);

                // проверка целостности до замены (MK-05)
                Project? check;
                try { check = JsonSerializer.Deserialize<Project>(json, JsonOpts); }
                catch (Exception ex) { Log($"ОШИБКА проверки целостности «{project.Name}»: {ex.Message}"); return; }
                if (check is null || !string.Equals(check.Name, project.Name, StringComparison.OrdinalIgnoreCase))
                {
                    Log($"ОШИБКА проверки целостности «{project.Name}»: десериализация не прошла — файл не обновлён");
                    return;
                }

                if (File.Exists(modern)) File.Copy(modern, modern + ".bak", overwrite: true); // откат при порче
                File.WriteAllText(tmp, json);
                File.Move(tmp, modern, overwrite: true);

                // миграция: старый файл (без хэша) с тем же именем проекта убираем
                if (File.Exists(legacy) && LegacyMatches(legacy, project.Name))
                    File.Delete(legacy);
            }
            catch (Exception ex)
            {
                Log($"ОШИБКА сохранения «{project.Name}»: {ex.Message}", LogLevel.Error);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* мусор не критичен */ }
                return;
            }
        }
        Settings.LastProject = project.Name;
        SaveSettings();
        Log($"Сохранён проект «{project.Name}» ({project.Controls.Count} элементов)");
    }

    public static void DeleteProject(string name)
    {
        lock (IoLock)
        {
            TryDelete(ModernPath(ProjectsDir, name, "json"));
            var legacy = LegacyPath(ProjectsDir, name, "json");
            if (File.Exists(legacy) && LegacyMatches(legacy, name)) TryDelete(legacy);
            DeleteDraftCore(name);
        }
        if (string.Equals(Settings.LastProject, name, StringComparison.OrdinalIgnoreCase))
        {
            Settings.LastProject = null;
            SaveSettings();
        }
        Log($"Удалён проект «{name}»");
    }

    // ---------- Сериализация (для undo/redo, экспорта) ----------

    public static string SerializeProject(Project p) => JsonSerializer.Serialize(p, JsonOpts);

    public static Project? DeserializeProject(string json)
    {
        try { return JsonSerializer.Deserialize<Project>(json, JsonOpts); }
        catch (Exception ex) { Log($"ОШИБКА десериализации: {ex.Message}"); return null; }
    }

    // ---------- Черновики (автосохранение, debounce — MK-07) ----------

    private static Timer? _draftTimer;
    private static string? _draftName;
    private static string? _draftJson;

    /// <summary>
    /// Отложенная запись черновика: сериализация — сразу на вызывающем (UI) потоке,
    /// запись на диск — через 750 мс, с отменой при новом изменении/удалении (MK-07.3).
    /// </summary>
    public static void SaveDraft(Project project)
    {
        var name = project.Name;
        var json = SerializeProject(project);
        lock (IoLock)
        {
            _draftName = name;
            _draftJson = json;
            if (_draftTimer is null)
                _draftTimer = new Timer(_ => FlushDraftCore(), null, 750, Timeout.Infinite);
            else
                _draftTimer.Change(750, Timeout.Infinite);
        }
    }

    /// <summary>Немедленно записать отложенный черновик (если есть).</summary>
    public static void FlushDraft()
    {
        lock (IoLock) { _draftTimer?.Change(Timeout.Infinite, Timeout.Infinite); }
        FlushDraftCore();
    }

    private static void FlushDraftCore()
    {
        lock (IoLock)
        {
            var name = _draftName;
            var json = _draftJson;
            _draftName = null;
            _draftJson = null;
            if (name is null || json is null) return;
            try { File.WriteAllText(DraftPath(name), json); }
            catch (Exception ex) { Log($"ОШИБКА черновика: {ex.Message}"); }
        }
    }

    public static Project? LoadDraft(string name)
    {
        lock (IoLock)
        {
            var path = ResolveExisting(name, DraftsDir, "json");
            if (path is null) return null;
            try
            {
                var p = JsonSerializer.Deserialize<Project>(File.ReadAllText(path), JsonOpts);
                // MK-36: чужой черновик из старой коллизии имён не отдаём
                if (p is null || !string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return null;
                ValidateProject(p);
                return p;
            }
            catch
            {
                Quarantine(path);
                return null;
            }
        }
    }

    public static void DeleteDraft(string name)
    {
        lock (IoLock)
        {
            _draftTimer?.Change(Timeout.Infinite, Timeout.Infinite); // отменить отложенную запись
            _draftName = null;
            _draftJson = null;
            DeleteDraftCore(name);
        }
    }

    private static void DeleteDraftCore(string name)
    {
        TryDelete(DraftPath(name));
        var legacy = LegacyPath(DraftsDir, name, "json");
        if (File.Exists(legacy) && LegacyMatches(legacy, name)) TryDelete(legacy);
    }

    // ---------- Снапшоты заливок (история прошитых конфигураций) ----------

    public sealed record SnapshotInfo(string Path, DateTime When, string Device = "", string Hash = "");

    public static SnapshotInfo SaveFlashSnapshot(Project project)
    {
        var when = DateTime.Now;
        // MK-36: миллисекунды — два снапшота в одну секунду не перетирают друг друга
        var file = FileStem(project.Name) + $"__{when:yyyyMMdd_HHmmssfff}.json";
        var path = Path.Combine(SnapshotsDir, file);
        string json;
        lock (IoLock)
        {
            json = SerializeProject(project);
            File.WriteAllText(path, json);
        }
        // MK-18: метаданные — устройство (из привязки) и хэш содержимого
        string device = $"{project.Binding.Vid}:{project.Binding.Pid}" +
            (string.IsNullOrWhiteSpace(project.Binding.Serial) ? "" : $" · {project.Binding.Serial}");
        Log($"Снапшот заливки «{project.Name}» → {file}");
        return new SnapshotInfo(path, when, device, ShortHash(json));
    }

    /// <summary>Короткий стабильный SHA-1 (8 hex) от содержимого снапшота (MK-18).</summary>
    private static string ShortHash(string json)
    {
        var bytes = System.Security.Cryptography.SHA1.HashData(
            System.Text.Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes)[..8].ToLowerInvariant();
    }

    public static List<SnapshotInfo> ListSnapshots(string projectName)
    {
        var list = new List<SnapshotInfo>();
        lock (IoLock)
        {
            // новый префикс (с хэшем) + легаси (без хэша) — старые снапшоты не теряем
            var prefixes = new List<string> { FileStem(projectName) + "__" };
            var legacyStem = Sanitize(projectName) + "__";
            if (legacyStem != prefixes[0]) prefixes.Add(legacyStem);

            foreach (var prefix in prefixes)
                foreach (var file in Directory.EnumerateFiles(SnapshotsDir, prefix + "*.json"))
                {
                    var info = new FileInfo(file);
                    // MK-18: метаданные читаются при листинге (файлы маленькие)
                    string device = "", hash = "";
                    try
                    {
                        var json = File.ReadAllText(file);
                        hash = ShortHash(json);
                        var p = JsonSerializer.Deserialize<Project>(json, JsonOpts);
                        if (p is not null)
                            device = $"{p.Binding.Vid}:{p.Binding.Pid}" +
                                (string.IsNullOrWhiteSpace(p.Binding.Serial) ? "" : $" · {p.Binding.Serial}");
                    }
                    catch { /* битый снапшот покажем без метаданных */ }
                    list.Add(new SnapshotInfo(file, info.LastWriteTime, device, hash));
                }
        }
        return list.OrderByDescending(s => s.When).ToList();
    }

    public static Project? LoadSnapshot(string path)
    {
        lock (IoLock)
        {
            if (!File.Exists(path)) return null;
            try { return JsonSerializer.Deserialize<Project>(File.ReadAllText(path), JsonOpts); }
            catch (Exception ex) { Log($"ОШИБКА снапшота: {ex.Message}"); return null; }
        }
    }

    // ---------- Экспорт / импорт ----------

    public static void ExportProject(Project project, string path)
    {
        File.WriteAllText(path, SerializeProject(project));
        Log($"Экспорт «{project.Name}» → {path}");
    }

    public static Project? ImportProject(string path)
    {
        try
        {
            var p = JsonSerializer.Deserialize<Project>(File.ReadAllText(path), JsonOpts);
            if (p is not { Name.Length: > 0 }) { Log("Импорт: файл не похож на проект"); return null; }
            Log($"Импорт проекта «{p.Name}» из {Path.GetFileName(path)}");
            return p;
        }
        catch (Exception ex) { Log($"ОШИБКА импорта: {ex.Message}"); return null; }
    }

    // ---------- Шаблоны (встроенные + пользовательские) ----------

    public static List<DeviceTemplate> LoadTemplates()
    {
        var byId = new Dictionary<string, DeviceTemplate>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in BuiltinTemplates.All) byId[t.Id] = t;

        lock (IoLock)
        {
            foreach (var file in Directory.EnumerateFiles(TemplatesDir, "*.json").ToList())
            {
                try
                {
                    var t = JsonSerializer.Deserialize<DeviceTemplate>(File.ReadAllText(file), JsonOpts);
                    if (t is { Id.Length: > 0 }) byId[t.Id] = t; // пользовательский перекрывает встроенный
                }
                catch (Exception ex)
                {
                    Log($"ОШИБКА шаблона {Path.GetFileName(file)}: {ex.Message}");
                    Quarantine(file);
                }
            }
        }
        return byId.Values.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Сохранить/перезаписать пользовательский шаблон (MK-15).</summary>
    public static void SaveTemplate(DeviceTemplate t)
    {
        if (string.IsNullOrWhiteSpace(t.Id)) throw new ArgumentException("Шаблон без Id");
        lock (IoLock)
        {
            var path = Path.Combine(TemplatesDir, FileStem(t.Id) + ".json");
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(t, JsonOpts));
            if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
            File.Move(tmp, path, overwrite: true);
        }
        Log($"Шаблон «{t.Name}» сохранён ({t.Controls.Count} элементов)");
    }

    /// <summary>Удалить пользовательский шаблон (MK-15). Встроенные не удаляются — их Id не в templates/.</summary>
    public static void DeleteTemplate(string id)
    {
        lock (IoLock)
        {
            TryDelete(ModernPath(TemplatesDir, id, "json"));
            var legacy = LegacyPath(TemplatesDir, id, "json");
            if (File.Exists(legacy)) TryDelete(legacy);
        }
        Log($"Шаблон {id} удалён");
    }

    /// <summary>Валидация шаблона (MK-36): null-Controls не должен ломать создание проекта.</summary>
    private static bool ValidateTemplate(DeviceTemplate? t)
    {
        if (t is null) return false;
        if (t.Controls is null) { t.Controls = new List<ControlDef>(); return false; }
        foreach (var c in t.Controls)
        {
            if (c is null) { t.Controls = new List<ControlDef>(); return false; }
            if (c.Slots is null) c.Slots = new int?[3];
        }
        return true;
    }

    /// <summary>Пользовательские шаблоны (без встроенных) — для редактора (MK-15).</summary>
    public static List<DeviceTemplate> LoadUserTemplates()
    {
        var list = new List<DeviceTemplate>();
        lock (IoLock)
        {
            foreach (var file in Directory.EnumerateFiles(TemplatesDir, "*.json").ToList())
            {
                try
                {
                    var t = JsonSerializer.Deserialize<DeviceTemplate>(File.ReadAllText(file), JsonOpts);
                    if (t is { Id.Length: > 0 } && ValidateTemplate(t)) list.Add(t);
                }
                catch (Exception ex)
                {
                    Log($"ОШИБКА шаблона {Path.GetFileName(file)}: {ex.Message}", LogLevel.Error);
                    Quarantine(file);
                }
            }
        }
        return list;
    }

    // ---------- Лог (MK-23: уровни + фоновая запись) ----------

    private static readonly List<string> RecentLines = new();

    /// <summary>Уровень записи лога (MK-23).</summary>
    public enum LogLevel { Info, Warn, Error }

    public static void Log(string line) => Log(line, LogLevel.Info);

    public static void Log(string line, LogLevel level)
    {
        string prefix = level switch
        {
            LogLevel.Warn => "WARN: ",
            LogLevel.Error => "ERROR: ",
            _ => "",
        };
        var text = $"{DateTime.Now:HH:mm:ss}  {prefix}{line}";
        LogChannel.Writer.TryWrite(text); // фоновый потребитель пишет на диск (MK-05)
        lock (RecentLines)
        {
            RecentLines.Add(text);
            if (RecentLines.Count > 500) RecentLines.RemoveAt(0);
        }
    }

    public static IReadOnlyList<string> RecentLog()
    {
        lock (RecentLines) return RecentLines.ToList();
    }

    // ---------- Утилиты (MK-05) ----------

    /// <summary>
    /// Имя файла = Sanitize(name)-&lt;FNV1a-хэш8&gt;: разные имена («a:b» и «a?b»)
    /// больше не сваливаются в один «a_b.json». Хэш стабилен между запусками.
    /// </summary>
    private static string FileStem(string name)
    {
        unchecked
        {
            uint h = 2166136261; // FNV-1a 32
            foreach (var b in System.Text.Encoding.UTF8.GetBytes(name))
            {
                h ^= b;
                h *= 16777619;
            }
            return Sanitize(name) + "-" + h.ToString("x8");
        }
    }

    private static string ModernPath(string dir, string name, string ext)
        => Path.Combine(dir, FileStem(name) + "." + ext);

    /// <summary>Путь старого образца (без хэша) — для чтения/миграции.</summary>
    private static string LegacyPath(string dir, string name, string ext)
        => Path.Combine(dir, Sanitize(name) + "." + ext);

    /// <summary>Существующий файл: modern, иначе легаси; null — ничего нет.</summary>
    private static string? ResolveExisting(string name, string dir, string ext)
    {
        var modern = ModernPath(dir, name, ext);
        if (File.Exists(modern)) return modern;
        var legacy = LegacyPath(dir, name, ext);
        return File.Exists(legacy) ? legacy : null;
    }

    /// <summary>Легаси-файл действительно принадлежит этому проекту (не чужой из коллизии имён)?</summary>
    private static bool LegacyMatches(string path, string name)
    {
        try
        {
            var p = JsonSerializer.Deserialize<Project>(File.ReadAllText(path), JsonOpts);
            return p is not null && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; } // битый легаси не трогаем при миграции — его уберёт LoadProjects
    }

    /// <summary>Битый JSON → в подпапку corrupt/ с timestamp; из выдачи исчезает, не удаляется.</summary>
    private static void Quarantine(string file)
    {
        try
        {
            var dir = Path.Combine(Path.GetDirectoryName(file)!, "corrupt");
            Directory.CreateDirectory(dir);
            var target = Path.Combine(dir,
                Path.GetFileNameWithoutExtension(file) + $"-{DateTime.Now:yyyyMMdd_HHmmssfff}.json");
            File.Move(file, target, overwrite: true);
            Log($"Файл убран в карантин: {Path.GetFileName(file)} → corrupt/{Path.GetFileName(target)}");
        }
        catch (Exception ex) { Log($"ОШИБКА карантина {Path.GetFileName(file)}: {ex.Message}"); }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { Log($"ОШИБКА удаления {Path.GetFileName(path)}: {ex.Message}"); }
    }

    private static string DraftPath(string name) => ModernPath(DraftsDir, name, "json");

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var s = new string(chars).Trim();
        return s.Length > 0 ? s : "unnamed";
    }
}
