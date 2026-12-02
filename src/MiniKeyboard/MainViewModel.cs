using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using MiniKeyboard.Models;
using MiniKeyboard.Protocol;
using MiniKeyboard.Services;

namespace MiniKeyboard.ViewModels;

// ---------- Базовые классы ----------

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Predicate<object?>? _canExecute;

    public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? p) => _canExecute?.Invoke(p) ?? true;
    public void Execute(object? p) => _execute(p);

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
}

// ---------- Элементы списков ----------

public sealed class ProjectItemVM
{
    public required string Name { get; init; }
    public required string TemplateName { get; init; }
}

public sealed class PaletteItemVM : ObservableObject
{
    public required ControlDef Def { get; init; }
    private bool _inField;
    public bool InField { get => _inField; set => Set(ref _inField, value); }
    public string Display => (Def.Kind == ControlKind.Encoder ? "◎ " : "▪ ") + Def.Label;
}

public sealed class TriggerItemVM : ObservableObject
{
    public required FieldItemVM Owner { get; init; }
    public required string TriggerId { get; init; }
    public string Title => Triggers.Title(TriggerId);

    private string _actionText = "—";
    public string ActionText { get => _actionText; set => Set(ref _actionText, value); }

    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    private bool _isConfigured;
    public bool IsConfigured { get => _isConfigured; set => Set(ref _isConfigured, value); }
}

public sealed class FieldItemVM : ObservableObject
{
    public required ProjectControl Model { get; init; }

    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    public bool IsEncoder => Model.Kind == ControlKind.Encoder;
    public string Display => (IsEncoder ? "◎ " : "") + Model.Label;

    public ObservableCollection<TriggerItemVM> Triggers { get; } = new();
}

public enum OverlayKind { None, Create, Delete, Close }

// ---------- Главная модель представления ----------

public sealed class MainViewModel : ObservableObject
{
    private readonly DeviceService _device = new();
    private readonly FlashService _flash;
    private readonly List<DeviceTemplate> _templates;
    private List<Project> _projects = new();

    private Project? _current;
    private bool _isDirty;
    private int _currentLayer = 1;
    private FieldItemVM? _selectedField;
    private TriggerItemVM? _selectedTrigger;
    private bool _isFlashing;

    private string _statusLine = "Готово";
    private bool _deviceOk;
    private string _deviceText = "Устройство не подключено";

    private OverlayKind _overlay = OverlayKind.None;
    private string _newProjectName = "";
    private DeviceTemplate? _selectedNewTemplate;
    private string _overlayProjectName = "";

    private string _category = "Keys";
    private bool _lCtrl, _lShift, _lAlt, _lWin, _rCtrl, _rShift, _rAlt, _rWin;

    public MainViewModel()
    {
        _templates = Storage.LoadTemplates();
        _flash = new FlashService(_device);
        _device.Log += line =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                Storage.Log(line);
                StatusLine = line;
            });
        _device.ConnectionChanged += ok =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                DeviceOk = ok;
                DeviceText = ok ? "Устройство подключено (VID_1189&PID_8890)" : "Устройство не подключено";
            });

        AddProjectCommand = new RelayCommand(_ => ShowCreateOverlay());
        DeleteProjectCommand = new RelayCommand(_ => ShowDeleteOverlay(), _ => _current is not null);
        ConfirmPrimaryCommand = new RelayCommand(_ => ConfirmPrimary(), _ => _overlay != OverlayKind.None);
        ConfirmDangerCommand = new RelayCommand(_ => ConfirmDanger(), _ => _overlay != OverlayKind.None);
        CancelOverlayCommand = new RelayCommand(_ => Overlay = OverlayKind.None, _ => _overlay != OverlayKind.None);
        SaveAndFlashCommand = new RelayCommand(async _ => await SaveAndFlashAsync(), _ => _current is not null && !_isFlashing);
        ResetCommand = new RelayCommand(_ => Reset(), _ => _current is not null && _isDirty);
        SetLayerCommand = new RelayCommand(p => SetLayer(int.Parse((string)p!)), _ => _current is not null);
        ClearLayerCommand = new RelayCommand(_ => ClearLayer(), _ => _current is not null);
        SelectCategoryCommand = new RelayCommand(p => Category = (string)p!);
        AssignKeyCommand = new RelayCommand(p => AssignKey((string)p!), _ => CanAssign);
        AssignMediaCommand = new RelayCommand(p => AssignMedia((string)p!), _ => CanAssign);
        AssignMouseCommand = new RelayCommand(p => AssignMouse((string)p!), _ => CanAssign);
        ClearActionCommand = new RelayCommand(_ => ClearAction(), _ => CanAssign && SelectedActionText != "—");
        SendLedCommand = new RelayCommand(p => SendLed(int.Parse((string)p!)), _ => _current is not null);

        ReloadProjectsList();
        if (_projects.Count > 0) LoadProject(_projects[0].Name);
    }

    // ---------- Команды ----------

    public ICommand AddProjectCommand { get; }
    public ICommand DeleteProjectCommand { get; }
    public ICommand ConfirmPrimaryCommand { get; }
    public ICommand ConfirmDangerCommand { get; }
    public ICommand CancelOverlayCommand { get; }
    public ICommand SaveAndFlashCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand SetLayerCommand { get; }
    public ICommand ClearLayerCommand { get; }
    public ICommand SelectCategoryCommand { get; }
    public ICommand AssignKeyCommand { get; }
    public ICommand AssignMediaCommand { get; }
    public ICommand AssignMouseCommand { get; }
    public ICommand ClearActionCommand { get; }
    public ICommand SendLedCommand { get; }

    /// <summary>Запрос закрытия окна (поднимает окно, если есть несохранённое).</summary>
    public event Action? RequestClose;
    /// <summary>Окно может закрываться (после подтверждения).</summary>
    public bool CloseApproved { get; set; }

    // ---------- Состояние списка/проекта ----------

    public ObservableCollection<ProjectItemVM> Projects { get; } = new();
    public ObservableCollection<PaletteItemVM> Palette { get; } = new();
    public ObservableCollection<FieldItemVM> Field { get; } = new();

    public List<DeviceTemplate> NewTemplates => _templates;

    private ProjectItemVM? _selectedProjectItem;

    public ProjectItemVM? SelectedProjectItem
    {
        get => _selectedProjectItem;
        set
        {
            _selectedProjectItem = value;
            Raise();
            if (value is not null && !string.Equals(_current?.Name, value.Name, StringComparison.OrdinalIgnoreCase))
                LoadProject(value.Name);
        }
    }

    public bool IsProjectLoaded => _current is not null;
    public string? CurrentProjectName => _current?.Name;

    private void ReloadProjectsList()
    {
        _projects = Storage.LoadProjects();
        Projects.Clear();
        foreach (var p in _projects)
        {
            var tpl = _templates.FirstOrDefault(t => t.Id == p.TemplateId);
            Projects.Add(new ProjectItemVM { Name = p.Name, TemplateName = tpl?.Name ?? p.TemplateId });
        }
        Raise(nameof(Projects));
    }

    private void LoadProject(string name)
    {
        // приоритет у черновика (автосохранение)
        var draft = Storage.LoadDraft(name);
        var project = draft ?? Storage.Load(name);
        if (project is null) return;

        _current = project;
        IsDirty = draft is not null;
        _currentLayer = 1;
        _selectedField = null;
        _selectedTrigger = null;
        _selectedProjectItem = Projects.FirstOrDefault(
            p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        Raise(nameof(SelectedProjectItem));
        RebuildField();
        Raise(nameof(IsProjectLoaded));
        Raise(nameof(CurrentProjectName));
        StatusLine = draft is not null
            ? $"Проект «{name}» загружен (есть несохранённые изменения)"
            : $"Проект «{name}» загружен";
    }

    private void RebuildField()
    {
        Field.Clear();
        if (_current is null) { Palette.Clear(); UpdateVisuals(); return; }

        foreach (var ctrl in _current.Controls)
        {
            var item = new FieldItemVM { Model = ctrl };
            foreach (var trigger in ctrl.TriggersOf())
                item.Triggers.Add(new TriggerItemVM { Owner = item, TriggerId = trigger });
            Field.Add(item);
        }

        // палитра = элементы шаблона, которых ещё нет в поле
        var tpl = _templates.FirstOrDefault(t => t.Id == _current.TemplateId);
        Palette.Clear();
        if (tpl is not null)
            foreach (var def in tpl.Controls)
                Palette.Add(new PaletteItemVM { Def = def });

        UpdateVisuals();
    }

    // ---------- Выбор / слои ----------

    public int CurrentLayer => _currentLayer;
    public bool IsLayer1 { get => _currentLayer == 1; set { if (value) SetLayer(1); } }
    public bool IsLayer2 { get => _currentLayer == 2; set { if (value) SetLayer(2); } }
    public bool IsLayer3 { get => _currentLayer == 3; set { if (value) SetLayer(3); } }

    private void SetLayer(int layer)
    {
        if (_currentLayer == layer) return;
        _currentLayer = layer;
        Raise(nameof(IsLayer1)); Raise(nameof(IsLayer2)); Raise(nameof(IsLayer3));
        UpdateVisuals();

        // авто-отправка слоя на устройство, если слой настроен (требование)
        if (_device.IsConnected && LayerHasAssignments(layer))
        {
            _device.WritePayload(Pkt.SwLayer(layer));
            StatusLine = $"Слой {layer} — отправлен на устройство";
        }
        else StatusLine = $"Слой {layer}";
    }

    private bool LayerHasAssignments(int layer)
        => _current?.Controls.Any(c => c.HasAnyAssignment(layer)) ?? false;

    private void ClearLayer()
    {
        if (_current is null) return;
        int removed = 0;
        foreach (var ctrl in _current.Controls)
            foreach (var trigger in ctrl.TriggersOf())
                if (ctrl.GetAssignment(_currentLayer, trigger) is not null)
                {
                    ctrl.ClearAssignment(_currentLayer, trigger);
                    removed++;
                }
        if (removed == 0) { StatusLine = $"Слой {_currentLayer} и так пуст"; return; }
        MarkDirty();
        StatusLine = $"Слой {_currentLayer}: очищено назначений — {removed}";
    }

    public void SelectField(FieldItemVM item)
    {
        _selectedField = item;
        _selectedTrigger = item.Triggers.FirstOrDefault(t => t.TriggerId == Triggers.Press) ?? item.Triggers[0];
        UpdateVisuals();
    }

    public void SelectTrigger(TriggerItemVM trigger)
    {
        _selectedField = trigger.Owner;
        _selectedTrigger = trigger;
        UpdateVisuals();
    }

    private bool CanAssign => _current is not null && _selectedField is not null && _selectedTrigger is not null;

    // ---------- Назначения ----------

    private void AssignKey(string key)
    {
        if (_selectedField is null || _selectedTrigger is null) { StatusLine = "Сначала выберите кнопку"; return; }
        var action = new ActionDef
        {
            Type = ActionType.Key,
            Key = key,
            LCtrl = LCtrl, LShift = LShift, LAlt = LAlt, LWin = LWin,
            RCtrl = RCtrl, RShift = RShift, RAlt = RAlt, RWin = RWin,
        };
        ApplyAssignment(action);
    }

    private void AssignMedia(string id)
    {
        if (_selectedField is null || _selectedTrigger is null) { StatusLine = "Сначала выберите кнопку"; return; }
        ApplyAssignment(new ActionDef { Type = ActionType.Media, Media = id });
    }

    private void AssignMouse(string id)
    {
        if (_selectedField is null || _selectedTrigger is null) { StatusLine = "Сначала выберите кнопку"; return; }
        ApplyAssignment(new ActionDef { Type = ActionType.Mouse, Mouse = id });
    }

    private void ApplyAssignment(ActionDef action)
    {
        _selectedField!.Model.SetAssignment(_currentLayer, _selectedTrigger!.TriggerId, action);
        MarkDirty();
        StatusLine = $"Назначено (слой {_currentLayer}): {action.Display()}";
    }

    private void ClearAction()
    {
        if (_selectedField is null || _selectedTrigger is null) return;
        _selectedField.Model.ClearAssignment(_currentLayer, _selectedTrigger.TriggerId);
        MarkDirty();
        StatusLine = "Назначение очищено";
    }

    private void SendLed(int mode)
    {
        if (_current is null) return;
        if (!_device.IsConnected) { StatusLine = "Нет подключения — LED-команда не отправлена"; return; }
        var outcome = _flash.SendLed(_currentLayer, mode);
        foreach (var l in outcome.Lines) Storage.Log(l);
        StatusLine = outcome.Lines[^1];
    }

    // ---------- Поле / палитра (вызываются из окна: клик, DnD) ----------

    public void AddControlFromPalette(string defId, int index = -1)
    {
        if (_current is null) return;
        var tpl = _templates.FirstOrDefault(t => t.Id == _current.TemplateId);
        var def = tpl?.Controls.FirstOrDefault(c => c.Id == defId);
        if (def is null || _current.Controls.Any(c => c.Id == defId)) return;

        var ctrl = new ProjectControl
        {
            Id = def.Id,
            Label = def.Label,
            Kind = def.Kind,
            Slots = (int?[])def.Slots.Clone(),
        };
        if (index < 0 || index > _current.Controls.Count) _current.Controls.Add(ctrl);
        else _current.Controls.Insert(index, ctrl);
        MarkDirty();
        StatusLine = $"{def.Label} добавлен(а) в раскладку";
    }

    public void RemoveControlFromField(string id)
    {
        if (_current is null) return;
        var ctrl = _current.Controls.FirstOrDefault(c => c.Id == id);
        if (ctrl is null) return;
        _current.Controls.Remove(ctrl);
        if (_selectedField?.Model == ctrl) { _selectedField = null; _selectedTrigger = null; }
        MarkDirty();
        StatusLine = $"{ctrl.Label} удалён(а) из раскладки";
    }

    public void MoveControlInField(string id, int toIndex)
    {
        if (_current is null) return;
        int from = _current.Controls.FindIndex(c => c.Id == id);
        if (from < 0) return;
        if (toIndex < 0) toIndex = 0;
        if (toIndex > _current.Controls.Count - 1) toIndex = _current.Controls.Count - 1;
        if (from == toIndex) return;
        var ctrl = _current.Controls[from];
        _current.Controls.RemoveAt(from);
        _current.Controls.Insert(toIndex, ctrl);
        MarkDirty();
    }

    // ---------- Сохранение / заливка / сброс ----------

    private void MarkDirty()
    {
        if (_current is null) return;
        IsDirty = true;
        Storage.SaveDraft(_current);
        UpdateVisuals();
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task SaveAndFlashAsync()
    {
        if (_current is null || _isFlashing) return;
        _isFlashing = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            Storage.Save(_current);
            Storage.DeleteDraft(_current.Name);
            IsDirty = false;
            CommandManager.InvalidateRequerySuggested();

            if (!_device.IsConnected)
            {
                StatusLine = "Проект сохранён, но устройство не подключено — заливка пропущена";
                return;
            }

            StatusLine = "Заливка…";
            var project = _current;
            var outcome = await Task.Run(() => _flash.Flash(project));
            foreach (var line in outcome.Lines) Storage.Log(line);
            StatusLine = outcome.Success
                ? $"Заливка завершена: {outcome.Written} пакет(ов) · {outcome.Lines[^1]}"
                : outcome.Lines[^1];
        }
        finally
        {
            _isFlashing = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void Reset()
    {
        if (_current is null) return;
        Storage.DeleteDraft(_current.Name);
        var fresh = Storage.Load(_current.Name);
        if (fresh is null) return;
        _current = fresh;
        IsDirty = false;
        _selectedField = null;
        _selectedTrigger = null;
        RebuildField();
        CommandManager.InvalidateRequerySuggested();
        StatusLine = "Откат к последней сохранённой конфигурации";
    }

    // ---------- Оверлеи (создание/удаление/закрытие) ----------

    public OverlayKind Overlay
    {
        get => _overlay;
        private set
        {
            if (!Set(ref _overlay, value)) return;
            Raise(nameof(OverlayVisible));
            Raise(nameof(ShowCreateForm));
            Raise(nameof(ShowDeleteText));
            Raise(nameof(ShowCloseText));
            Raise(nameof(OverlayPrimaryText));
            Raise(nameof(OverlayDangerText));
            Raise(nameof(ShowDangerButton));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool OverlayVisible => _overlay != OverlayKind.None;
    public bool ShowCreateForm => _overlay == OverlayKind.Create;
    public bool ShowDeleteText => _overlay == OverlayKind.Delete;
    public bool ShowCloseText => _overlay == OverlayKind.Close;
    public bool ShowDangerButton => _overlay is OverlayKind.Delete or OverlayKind.Close;

    public string OverlayTitle => _overlay switch
    {
        OverlayKind.Create => "Новый проект",
        OverlayKind.Delete => "Удаление проекта",
        OverlayKind.Close => "Несохранённые изменения",
        _ => "",
    };

    public string OverlayPrimaryText => _overlay == OverlayKind.Close ? "Сохранить и выйти" : "Создать";
    public string OverlayDangerText => _overlay == OverlayKind.Close ? "Выйти без сохранения" : "Удалить";
    public string OverlayDeleteText => $"Удалить проект «{_overlayProjectName}»? Это действие нельзя отменить.";
    public string OverlayCloseText => $"В проекте «{_current?.Name}» есть несохранённые изменения. Черновик автосохранён.";

    public string NewProjectName
    {
        get => _newProjectName;
        set => Set(ref _newProjectName, value);
    }

    public DeviceTemplate? SelectedNewTemplate
    {
        get => _selectedNewTemplate;
        set => Set(ref _selectedNewTemplate, value);
    }

    private void ShowCreateOverlay()
    {
        NewProjectName = "";
        SelectedNewTemplate ??= _templates.FirstOrDefault();
        Overlay = OverlayKind.Create;
    }

    private void ShowDeleteOverlay()
    {
        if (_current is null) return;
        _overlayProjectName = _current.Name;
        Raise(nameof(OverlayDeleteText));
        Overlay = OverlayKind.Delete;
    }

    private void ConfirmPrimary()
    {
        switch (_overlay)
        {
            case OverlayKind.Create: CreateProject(); break;
            case OverlayKind.Close: SaveAndClose(); break;
        }
    }

    private void ConfirmDanger()
    {
        switch (_overlay)
        {
            case OverlayKind.Delete: DeleteProject(); break;
            case OverlayKind.Close: DiscardAndClose(); break;
        }
    }

    private void CreateProject()
    {
        var name = NewProjectName.Trim();
        if (name.Length == 0) { StatusLine = "Введите имя проекта"; return; }
        if (_projects.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            StatusLine = "Проект с таким именем уже существует";
            return;
        }
        var tpl = SelectedNewTemplate ?? _templates[0];
        var project = new Project
        {
            Name = name,
            TemplateId = tpl.Id,
            Controls = tpl.Controls.Select(c => new ProjectControl
            {
                Id = c.Id,
                Label = c.Label,
                Kind = c.Kind,
                Slots = (int?[])c.Slots.Clone(),
            }).ToList(),
        };
        Storage.Save(project);
        Overlay = OverlayKind.None;
        ReloadProjectsList();
        LoadProject(name);
        StatusLine = $"Проект «{name}» создан из шаблона «{tpl.Name}»";
    }

    private void DeleteProject()
    {
        var name = _overlayProjectName;
        Storage.DeleteProject(name);
        Overlay = OverlayKind.None;
        if (string.Equals(_current?.Name, name, StringComparison.OrdinalIgnoreCase))
        {
            _current = null;
            IsDirty = false;
            _selectedField = null;
            _selectedTrigger = null;
            Field.Clear();
            Palette.Clear();
            UpdateVisuals();
            Raise(nameof(IsProjectLoaded));
            Raise(nameof(CurrentProjectName));
            CommandManager.InvalidateRequerySuggested();
        }
        ReloadProjectsList();
        if (_projects.Count > 0 && _current is null) LoadProject(_projects[0].Name);
        StatusLine = $"Проект «{name}» удалён";
    }

    private void SaveAndClose()
    {
        if (_current is not null)
        {
            Storage.Save(_current);
            Storage.DeleteDraft(_current.Name);
            IsDirty = false;
        }
        Overlay = OverlayKind.None;
        CloseApproved = true;
        RequestClose?.Invoke();
    }

    private void DiscardAndClose()
    {
        if (_current is not null) Storage.DeleteDraft(_current.Name);
        Overlay = OverlayKind.None;
        CloseApproved = true;
        RequestClose?.Invoke();
    }

    /// <summary>Вызывается окном при попытке закрытия: true — закрывать можно.</summary>
    public bool TryClose()
    {
        if (!IsDirty) return true;
        Overlay = OverlayKind.Close;
        return false;
    }

    // ---------- Устройство / таймер ----------

    public void TickDevice() => _device.Tick();

    public bool DeviceOk
    {
        get => _deviceOk;
        private set => Set(ref _deviceOk, value);
    }

    public string DeviceText
    {
        get => _deviceText;
        private set => Set(ref _deviceText, value);
    }

    public bool IsConnected => _device.IsConnected;

    // ---------- Категория каталога ----------

    public string Category
    {
        get => _category;
        set
        {
            if (!Set(ref _category, value)) return;
            Raise(nameof(KeysVisible));
            Raise(nameof(MediaVisible));
            Raise(nameof(MouseVisible));
            Raise(nameof(LedVisible));
        }
    }

    /// <summary>Смена категории каталога (вызывается из окна).</summary>
    public void SetCategory(string category) => Category = category;

    public bool KeysVisible => _category == "Keys";
    public bool MediaVisible => _category == "Media";
    public bool MouseVisible => _category == "Mouse";
    public bool LedVisible => _category == "Led";

    // ---------- Модификаторы (чипсы) ----------

    public bool LCtrl { get => _lCtrl; set => Set(ref _lCtrl, value); }
    public bool LShift { get => _lShift; set => Set(ref _lShift, value); }
    public bool LAlt { get => _lAlt; set => Set(ref _lAlt, value); }
    public bool LWin { get => _lWin; set => Set(ref _lWin, value); }
    public bool RCtrl { get => _rCtrl; set => Set(ref _rCtrl, value); }
    public bool RShift { get => _rShift; set => Set(ref _rShift, value); }
    public bool RAlt { get => _rAlt; set => Set(ref _rAlt, value); }
    public bool RWin { get => _rWin; set => Set(ref _rWin, value); }

    // ---------- Тексты/статус ----------

    public string StatusLine
    {
        get => _statusLine;
        private set => Set(ref _statusLine, value);
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (Set(ref _isDirty, value)) Raise(nameof(DirtyBadgeText));
        }
    }

    public string DirtyBadgeText => _isDirty ? "● есть изменения" : "";

    public string SelectedInfoText
    {
        get
        {
            if (_selectedField is null || _selectedTrigger is null)
                return "Выберите кнопку в поле слева";
            return $"{_selectedField.Model.Label} · {_selectedTrigger.Title} · слой {_currentLayer}";
        }
    }

    public string SelectedActionText
    {
        get
        {
            if (_selectedField is null || _selectedTrigger is null) return "";
            var a = _selectedField.Model.GetAssignment(_currentLayer, _selectedTrigger.TriggerId);
            return a is null ? "Не назначено — выберите действие" : a.Display();
        }
    }

    // ---------- Каталоги для UI ----------

    public string[][] KeyRows => Catalog.KeyRows;
    public string[] MediaOrder => Catalog.MediaOrder;
    public string[] MouseOrder => Catalog.MouseOrder;

    // ---------- Общее обновление визуала ----------

    private void UpdateVisuals()
    {
        foreach (var item in Field)
        {
            item.IsSelected = ReferenceEquals(item, _selectedField);
            foreach (var t in item.Triggers)
            {
                var a = item.Model.GetAssignment(_currentLayer, t.TriggerId);
                t.ActionText = a?.Display() ?? "—";
                t.IsConfigured = a is not null;
                t.IsSelected = ReferenceEquals(item, _selectedField) && ReferenceEquals(t, _selectedTrigger);
            }
        }
        foreach (var p in Palette) p.InField = Field.Any(f => f.Model.Id == p.Def.Id);

        Raise(nameof(SelectedInfoText));
        Raise(nameof(SelectedActionText));
        Raise(nameof(IsLayer1)); Raise(nameof(IsLayer2)); Raise(nameof(IsLayer3));
        Raise(nameof(IsProjectLoaded));
        Raise(nameof(CurrentProjectName));
    }
}
