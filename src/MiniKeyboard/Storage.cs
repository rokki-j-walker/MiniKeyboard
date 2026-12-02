using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiniKeyboard.Models;

namespace MiniKeyboard.Services;

/// <summary>JSON-хранилище в %APPDATA%\MiniKeyboard (projects / drafts / templates / logs).</summary>
public static class Storage
{
    public static readonly string Root =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniKeyboard");

    public static readonly string ProjectsDir = Path.Combine(Root, "projects");
    public static readonly string DraftsDir = Path.Combine(Root, "drafts");
    public static readonly string TemplatesDir = Path.Combine(Root, "templates");
    public static readonly string LogsDir = Path.Combine(Root, "logs");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // кириллица читаемо
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly object IoLock = new();

    static Storage()
    {
        Directory.CreateDirectory(ProjectsDir);
        Directory.CreateDirectory(DraftsDir);
        Directory.CreateDirectory(TemplatesDir);
        Directory.CreateDirectory(LogsDir);
    }

    // ---------- Проекты ----------

    public static List<Project> LoadProjects()
    {
        var result = new List<Project>();
        lock (IoLock)
        {
            foreach (var file in Directory.EnumerateFiles(ProjectsDir, "*.json"))
            {
                try
                {
                    var p = JsonSerializer.Deserialize<Project>(File.ReadAllText(file), JsonOpts);
                    if (p is { Name.Length: > 0 }) result.Add(p);
                }
                catch (Exception ex)
                {
                    Log($"ОШИБКА чтения {Path.GetFileName(file)}: {ex.Message}");
                }
            }
        }
        return result.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static Project? Load(string name)
    {
        var path = ProjectPath(name);
        lock (IoLock)
        {
            if (!File.Exists(path)) return null;
            try
            {
                return JsonSerializer.Deserialize<Project>(File.ReadAllText(path), JsonOpts);
            }
            catch (Exception ex)
            {
                Log($"ОШИБКА чтения проекта {name}: {ex.Message}");
                return null;
            }
        }
    }

    public static void Save(Project project)
    {
        project.UpdatedUtc = DateTime.UtcNow;
        var path = ProjectPath(project.Name);
        var tmp = path + ".tmp";
        lock (IoLock)
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(project, JsonOpts));
            File.Move(tmp, path, overwrite: true);
        }
        Log($"Сохранён проект «{project.Name}» ({project.Controls.Count} элементов)");
    }

    public static void DeleteProject(string name)
    {
        lock (IoLock)
        {
            var path = ProjectPath(name);
            if (File.Exists(path)) File.Delete(path);
            var draft = DraftPath(name);
            if (File.Exists(draft)) File.Delete(draft);
        }
        Log($"Удалён проект «{name}»");
    }

    // ---------- Черновики (автосохранение) ----------

    public static void SaveDraft(Project project)
    {
        var path = DraftPath(project.Name);
        lock (IoLock)
        {
            try
            {
                File.WriteAllText(path, JsonSerializer.Serialize(project, JsonOpts));
            }
            catch (Exception ex) { Log($"ОШИБКА черновика: {ex.Message}"); }
        }
    }

    public static Project? LoadDraft(string name)
    {
        var path = DraftPath(name);
        lock (IoLock)
        {
            if (!File.Exists(path)) return null;
            try { return JsonSerializer.Deserialize<Project>(File.ReadAllText(path), JsonOpts); }
            catch { return null; }
        }
    }

    public static void DeleteDraft(string name)
    {
        lock (IoLock)
        {
            var path = DraftPath(name);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    // ---------- Шаблоны (встроенные + пользовательские) ----------

    public static List<DeviceTemplate> LoadTemplates()
    {
        var byId = new Dictionary<string, DeviceTemplate>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in BuiltinTemplates.All) byId[t.Id] = t;

        lock (IoLock)
        {
            foreach (var file in Directory.EnumerateFiles(TemplatesDir, "*.json"))
            {
                try
                {
                    var t = JsonSerializer.Deserialize<DeviceTemplate>(File.ReadAllText(file), JsonOpts);
                    if (t is { Id.Length: > 0 }) byId[t.Id] = t; // пользовательский перекрывает встроенный
                }
                catch (Exception ex) { Log($"ОШИБКА шаблона {Path.GetFileName(file)}: {ex.Message}"); }
            }
        }
        return byId.Values.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---------- Лог ----------

    private static readonly List<string> RecentLines = new();

    public static void Log(string line)
    {
        var text = $"{DateTime.Now:HH:mm:ss}  {line}";
        lock (IoLock)
        {
            try
            {
                var file = Path.Combine(LogsDir, $"app-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(file, text + Environment.NewLine);
            }
            catch { /* лог не критичен */ }
        }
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

    // ---------- Утилиты ----------

    private static string ProjectPath(string name) => Path.Combine(ProjectsDir, Sanitize(name) + ".json");
    private static string DraftPath(string name) => Path.Combine(DraftsDir, Sanitize(name) + ".json");

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var s = new string(chars).Trim();
        return s.Length > 0 ? s : "unnamed";
    }
}
