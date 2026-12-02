using MiniKeyboard.Services;
using MiniKeyboard.Models;

namespace MiniKeyboard.Abstractions;

/// <summary>
/// Адаптер статического <see cref="Storage"/> под <see cref="IStorage"/> (MK-22):
/// VM получает хранилище через конструктор, в тестах — fake.
/// </summary>
public sealed class FileStorageAdapter : IStorage
{
    public static readonly FileStorageAdapter Instance = new();

    public AppSettings Settings => Storage.Settings;
    public void SaveSettings() => Storage.SaveSettings();

    public List<Project> LoadProjects() => Storage.LoadProjects();
    public Project? Load(string name) => Storage.Load(name);
    public void Save(Project project) => Storage.Save(project);
    public void DeleteProject(string name) => Storage.DeleteProject(name);

    public string SerializeProject(Project p) => Storage.SerializeProject(p);
    public Project? DeserializeProject(string json) => Storage.DeserializeProject(json);

    public void SaveDraft(Project project) => Storage.SaveDraft(project);
    public void FlushDraft() => Storage.FlushDraft();
    public Project? LoadDraft(string name) => Storage.LoadDraft(name);
    public void DeleteDraft(string name) => Storage.DeleteDraft(name);

    public Storage.SnapshotInfo SaveFlashSnapshot(Project project) => Storage.SaveFlashSnapshot(project);
    public List<Storage.SnapshotInfo> ListSnapshots(string projectName) => Storage.ListSnapshots(projectName);
    public Project? LoadSnapshot(string path) => Storage.LoadSnapshot(path);

    public void ExportProject(Project project, string path) => Storage.ExportProject(project, path);
    public Project? ImportProject(string path) => Storage.ImportProject(path);

    public List<DeviceTemplate> LoadTemplates() => Storage.LoadTemplates();
    public void SaveTemplate(DeviceTemplate t) => Storage.SaveTemplate(t);
    public void DeleteTemplate(string id) => Storage.DeleteTemplate(id);
    public List<DeviceTemplate> LoadUserTemplates() => Storage.LoadUserTemplates();

    public void Log(string line) => Storage.Log(line);
    public IReadOnlyList<string> RecentLog() => Storage.RecentLog();
}
