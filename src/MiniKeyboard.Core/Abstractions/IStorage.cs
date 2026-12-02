using MiniKeyboard.Services;
using MiniKeyboard.Models;

namespace MiniKeyboard.Abstractions;

/// <summary>
/// Хранилище данных приложения (MK-22): VM зависит от интерфейса,
/// в тестах подменяется fake вместо файловой системы.
/// </summary>
public interface IStorage
{
    AppSettings Settings { get; }
    void SaveSettings();

    List<Project> LoadProjects();
    Project? Load(string name);
    void Save(Project project);
    void DeleteProject(string name);

    string SerializeProject(Project p);
    Project? DeserializeProject(string json);

    void SaveDraft(Project project);
    void FlushDraft();
    Project? LoadDraft(string name);
    void DeleteDraft(string name);

    Storage.SnapshotInfo SaveFlashSnapshot(Project project);
    List<Storage.SnapshotInfo> ListSnapshots(string projectName);
    Project? LoadSnapshot(string path);

    void ExportProject(Project project, string path);
    Project? ImportProject(string path);

    List<DeviceTemplate> LoadTemplates();
    void SaveTemplate(DeviceTemplate t);
    void DeleteTemplate(string id);
    List<DeviceTemplate> LoadUserTemplates();

    void Log(string line);
    IReadOnlyList<string> RecentLog();
}
