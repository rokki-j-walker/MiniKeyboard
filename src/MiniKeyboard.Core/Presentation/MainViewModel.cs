using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using MiniKeyboard.Abstractions;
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

    /// <summary>Замена WPF CommandManager: общий сигнал «пересчитать CanExecute».</summary>
    public static event EventHandler? RequerySuggested;

    public static void InvalidateRequerySuggested() => RequerySuggested?.Invoke(null, EventArgs.Empty);

    public event EventHandler? CanExecuteChanged
    {
        add => RequerySuggested += value;
        remove => RequerySuggested -= value;
    }
}

// ---------- Элементы списков ----------

public sealed class ProjectItemVM
{
    public required string Name { get; init; }
    public required string TemplateName { get; init; }

    /// <summary>UIA-имя элемента списка (раньше = имя типа, что ломало доступность/автотесты).</summary>
    public override string ToString() => Name;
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

    public int Col => Model.Col;
    public int Row => Model.Row;

    public void RaisePosition()
    {
        Raise(nameof(Col));
        Raise(nameof(Row));
    }

    public string SlotsText => Model.Kind == ControlKind.Button
        ? (Model.Slots[0] is int s ? $"слот {s}" : "слот ?")
        : $"слоты {(Model.Slots[0] is int a ? a.ToString() : "?")}/{(Model.Slots[1] is int b ? b.ToString() : "?")}/{(Model.Slots[2] is int c ? c.ToString() : "?")}";

    public ObservableCollection<TriggerItemVM> Triggers { get; } = new();
}

public sealed class SnapshotItemVM
{
    public required string Path { get; init; }
    public required string WhenText { get; init; }

    /// <summary>Метаданные: устройство и хэш (MK-18); пусто — не показывать.</summary>
    public string MetaText { get; init; } = "";

    /// <summary>Строка для списка истории: дата [+ устройство + хэш].</summary>
    public string Display => MetaText.Length > 0 ? $"{WhenText}  ·  {MetaText}" : WhenText;
}

public enum OverlayKind { None, Create, Delete, Close, FlashConfirm, History }

// ---------- Главная модель представления ----------

public sealed class MainViewModel : ObservableObject
{
    private readonly IUiDispatcher _dispatcher;
    private readonly IThemeService _theme;
    private readonly IStorage _storage;          // MK-22: DI, в тестах — fake
    private readonly IDeviceService _device;     // MK-22
    private readonly IFlashService _flash;       // MK-22
    private readonly IObserverService _observer; // MK-22
    private readonly List<DeviceTemplate> _templates;
    private readonly DeviceTemplate _noTemplate = new() { Id = "", Name = "— Без шаблона —" };
    private List<DeviceTemplate>? _newTemplates;
    private List<Project> _projects = new();

    private Project? _current;
    private bool _isDirty;
    private int _currentLayer = 1;
    private FieldItemVM? _selectedField;
    private TriggerItemVM? _selectedTrigger;
    private readonly HashSet<string> _extraSelected = new();

    // буфер обмена поля (копии выделенных элементов; работает с группой)
    private readonly List<ProjectControl> _clipboard = new();
    private bool _isFlashing;

    private string _statusRaw = "Готово";
    private string _statusLine = "Готово";
    private bool _deviceOk;
    private string _deviceTextRaw = "Устройство не подключено"; // исходник до перевода (для смены языка)
    private string _deviceText = "Устройство не подключено";
    private DeviceService.DeviceCandidate? _selectedDevice;

    private OverlayKind _overlay = OverlayKind.None;
    private string _newProjectName = "";
    private DeviceTemplate? _selectedNewTemplate;
    private string _overlayProjectName = "";

    private string _category = "Keys";
    private string _keyFilter = "";
    private bool _lCtrl, _lShift, _lAlt, _lWin, _rCtrl, _rShift, _rAlt, _rWin;

    // undo/redo — в UndoHistory (MK-21: выделено из VM; лимит MK-07)
    private readonly UndoHistory _history = new();
    private string _lastState = "";

    // наблюдатель (сверка «что залито»)
    private string? _lastObsCat;
    private string? _lastObsCode;
    private string? _lastObsLabel;
    private string _observedLine = "Ожидание действий с устройства…";

    // план заливки (dry-run)
    private List<string> _flashPlan = new();
    private CancellationTokenSource? _flashCts; // MK-04: отмена идущей заливки
    private int _flashDone, _flashTotal;        // MK-04: прогресс в оверлее
    private ObservableCollection<SnapshotItemVM> _snapshotItems = new();

    /// <summary>Пресеты размера сетки (квадратные).</summary>
    public static readonly string[] GridPresets = { "2×2", "3×3", "4×4", "6×6", "8×8", "12×12", "16×16", "32×32" };

    public const string NewButtonTile = "__new_button__";
    public const string NewEncoderTile = "__new_encoder__";

    /// <summary>DI-конструктор (MK-22): по умолчанию — реальные сервисы; в тестах подменяются fake.</summary>
    public MainViewModel(IUiDispatcher dispatcher, IThemeService theme,
        IStorage? storage = null, IDeviceService? device = null,
        IFlashService? flash = null, IObserverService? observer = null)
    {
        _dispatcher = dispatcher;
        _theme = theme;
        _storage = storage ?? FileStorageAdapter.Instance;
        _device = device ?? new DeviceService();
        _observer = observer ?? new ObserverService();
        _flash = flash ?? new FlashService(_device);
        _templates = _storage.LoadTemplates();

        _device.Log += line => RunOnUi(() =>
        {
            _storage.Log(line);
            StatusLine = line;
        });
        _device.ConnectionChanged += ok => RunOnUi(() =>
        {
            DeviceOk = ok;
            _observer.InvalidateDeviceCache(); // hDevice мог смениться при переподключении (MK-01)
            ApplyDeviceText();
            RefreshDevices();
        });
        _observer.Observed += (cat, code, label) => RunOnUi(() => HandleObserved(cat, code, label));
        LangService.Changed += RefreshLanguage;

        AddProjectCommand = new RelayCommand(_ => ShowCreateOverlay());
        DeleteProjectCommand = new RelayCommand(_ => ShowDeleteOverlay(), _ => _current is not null);
        ConfirmPrimaryCommand = new RelayCommand(_ => ConfirmPrimary(), _ => _overlay != OverlayKind.None);
        ConfirmDangerCommand = new RelayCommand(_ => ConfirmDanger(), _ => _overlay != OverlayKind.None);
        CancelOverlayCommand = new RelayCommand(_ =>
        {
            if (_isFlashing) CancelFlash(); // MK-04: Esc/«Отмена» во время заливки = отмена заливки
            else Overlay = OverlayKind.None;
        }, _ => _overlay != OverlayKind.None);
        SaveAndFlashCommand = new RelayCommand(_ => PrepareSaveAndFlash(), _ => _current is not null && !_isFlashing);
        ResetCommand = new RelayCommand(_ => Reset(), _ => _current is not null && _isDirty);
        UndoCommand = new RelayCommand(_ => Undo(), _ => _current is not null && _history.CanUndo);
        RedoCommand = new RelayCommand(_ => Redo(), _ => _current is not null && _history.CanRedo);
        SetLayerCommand = new RelayCommand(p => SetLayer(int.Parse((string)p!)), _ => _current is not null);
        ClearLayerCommand = new RelayCommand(_ => ClearLayer(), _ => _current is not null);
        SelectCategoryCommand = new RelayCommand(p => Category = (string)p!);
        AssignKeyCommand = new RelayCommand(p => AssignKey((string)p!), _ => CanAssign);
        AssignMediaCommand = new RelayCommand(p => AssignMedia((string)p!), _ => CanAssign);
        AssignMouseCommand = new RelayCommand(p => AssignMouse((string)p!), _ => CanAssign);
        ClearActionCommand = new RelayCommand(_ => ClearAction(), _ => CanAssign);
        SendLedCommand = new RelayCommand(p => SendLed(int.Parse((string)p!)), _ => _current is not null);
        AddManualButtonCommand = new RelayCommand(_ => AddManualControl(ControlKind.Button), _ => _current is not null);
        AddManualEncoderCommand = new RelayCommand(_ => AddManualControl(ControlKind.Encoder), _ => _current is not null);
        RefreshDevicesCommand = new RelayCommand(_ => RefreshDevices());
        ShowHistoryCommand = new RelayCommand(_ => OpenHistoryOverlay(), _ => _current is not null);
        ExportProjectCommand = new RelayCommand(_ => RequestExport?.Invoke(), _ => _current is not null);
        ImportProjectCommand = new RelayCommand(_ => RequestImport?.Invoke());
        LoadSnapshotCommand = new RelayCommand(p => LoadSnapshot((string)p!), _ => _current is not null);
        ThemeCommand = new RelayCommand(_ => _theme.Toggle());
        LangCommand = new RelayCommand(_ => LangService.Toggle());
        ClearFieldCommand = new RelayCommand(_ => ClearField(), _ => _current is { Controls.Count: > 0 });
        CopyCommand = new RelayCommand(_ => CopySelection(), _ => SelectedCount > 0);
        CutCommand = new RelayCommand(_ => CutSelection(), _ => SelectedCount > 0);
        PasteCommand = new RelayCommand(_ => PasteClipboard(), _ => _clipboard.Count > 0 && _current is not null);
        ClearSelectionCommand = new RelayCommand(_ => ClearSelection(), _ => SelectedCount > 0);
        DeleteSelectedCommand = new RelayCommand(_ => DeleteSelectedControl(), _ => SelectedCount > 0);

        ReloadProjectsList();
        RefreshDevices();
        InitZoom(); // MK-29: масштаб из настроек (не из проекта)

        // открываем последний проект (иначе первый)
        var last = _storage.Settings.LastProject;
        if (last is not null && _projects.Any(p => string.Equals(p.Name, last, StringComparison.OrdinalIgnoreCase)))
            LoadProject(last);
        else if (_projects.Count > 0)
            LoadProject(_projects[0].Name);
    }

    private void RunOnUi(Action action) => _dispatcher.Post(action);

    // ---------- Команды ----------

    public ICommand AddProjectCommand { get; }
    public ICommand DeleteProjectCommand { get; }
    public ICommand ConfirmPrimaryCommand { get; }
    public ICommand ConfirmDangerCommand { get; }
    public ICommand CancelOverlayCommand { get; }
    public ICommand SaveAndFlashCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand RedoCommand { get; }
    public ICommand SetLayerCommand { get; }
    public ICommand ClearLayerCommand { get; }
    public ICommand SelectCategoryCommand { get; }
    public ICommand AssignKeyCommand { get; }
    public ICommand AssignMediaCommand { get; }
    public ICommand AssignMouseCommand { get; }
    public ICommand ClearActionCommand { get; }
    public ICommand SendLedCommand { get; }
    public ICommand AddManualButtonCommand { get; }
    public ICommand AddManualEncoderCommand { get; }
    public ICommand RefreshDevicesCommand { get; }
    public ICommand ShowHistoryCommand { get; }
    public ICommand LoadSnapshotCommand { get; }
    public ICommand ExportProjectCommand { get; }
    public ICommand ImportProjectCommand { get; }
    public ICommand ThemeCommand { get; }
    public ICommand LangCommand { get; }
    public ICommand ClearFieldCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand CutCommand { get; }
    public ICommand PasteCommand { get; }
    public ICommand ClearSelectionCommand { get; }
    public ICommand DeleteSelectedCommand { get; }

    public event Action? RequestClose;

    /// <summary>Запрос к окну: показать диалог сохранения (экспорт) / открытия (импорт).</summary>
    public event Action? RequestExport;
    public event Action? RequestImport;
    public bool CloseApproved { get; set; }

    public void InitObserver(IntPtr hwnd) => _observer.Init(hwnd);

    /// <summary>WM_INPUT из окна → наблюдатель (сверка «что залито»).</summary>
    public void OnRawInput(IntPtr lParam) => _observer.OnRawInput(lParam);

    // ---------- Устройства (список в шапке) ----------

    public ObservableCollection<DeviceService.DeviceCandidate> Devices { get; } = new();

    public DeviceService.DeviceCandidate? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (!Set(ref _selectedDevice, value)) return;
            _observer.InvalidateDeviceCache(); // выбрано другое устройство → перепроверить фильтр VID (MK-01)
            if (value is not null)
            {
                _device.SelectDevice(value.Path);
                // MK-16: выбор переживает перезапуск
                if (!string.Equals(_storage.Settings.SelectedDevicePath, value.Path, StringComparison.OrdinalIgnoreCase))
                {
                    _storage.Settings.SelectedDevicePath = value.Path;
                    _storage.SaveSettings();
                }
            }
            RecalcPassport(); // MK-16: индикация несовпадения привязки
        }
    }

    private void RefreshDevices()
    {
        _observer.InvalidateDeviceCache(); // список устройств обновился → кэш Raw Input мог устареть (MK-01)
        var list = _device.GetCandidates();
        Devices.Clear();
        foreach (var d in list) Devices.Add(d);

        ApplyDeviceSelection(list); // MK-16: привязка проекта → сохранённый путь → текущий → первый
        RecalcPassport(); // MK-16: привязка могла «найтись»

        StatusLine = list.Count > 0
            ? $"Найдено устройств: {list.Count}"
            : "Устройства не найдены — подключите и нажмите ↻";
    }

    /// <summary>
    /// Выбрать устройство: приоритет — привязка текущего проекта (Serial) →
    /// сохранённый путь (MK-16) → текущий выбор → первый доступный.
    /// </summary>
    private void ApplyDeviceSelection(List<DeviceService.DeviceCandidate>? list = null)
    {
        list ??= _device.GetCandidates();
        DeviceService.DeviceCandidate? sel = null;

        var serial = _current?.Binding.Serial;
        if (!string.IsNullOrWhiteSpace(serial))
            sel = list.FirstOrDefault(d => string.Equals(d.Serial, serial, StringComparison.OrdinalIgnoreCase));
        if (sel is null && !string.IsNullOrWhiteSpace(_storage.Settings.SelectedDevicePath))
            sel = list.FirstOrDefault(d => string.Equals(d.Path, _storage.Settings.SelectedDevicePath, StringComparison.OrdinalIgnoreCase));
        if (sel is null && _selectedDevice is not null)
            sel = list.FirstOrDefault(d => string.Equals(d.Path, _selectedDevice.Path, StringComparison.OrdinalIgnoreCase));
        sel ??= list.FirstOrDefault();

        _selectedDevice = sel;
        Raise(nameof(SelectedDevice));
        if (sel is not null) _device.SelectDevice(sel.Path);
    }

    // ---------- Состояние списка/проекта ----------

    public ObservableCollection<ProjectItemVM> Projects { get; } = new();
    public ObservableCollection<PaletteItemVM> Palette { get; } = new();
    public ObservableCollection<FieldItemVM> Field { get; } = new();

    public List<DeviceTemplate> NewTemplates
        => _newTemplates ??= new List<DeviceTemplate> { _noTemplate }.Concat(_templates).ToList();

    /// <summary>Перечитать шаблоны после редактора (MK-15): сбросить кэш и обновить список.</summary>
    public void ReloadTemplates()
    {
        _templates.Clear();
        _templates.AddRange(_storage.LoadTemplates());
        _newTemplates = null;
        Raise(nameof(NewTemplates));
        // MK-37.5: текущее поле/палитра могли ссылаться на изменённые ControlDef
        if (_current is not null)
        {
            RebuildField();
            UpdateVisuals();
        }
        RecalcPassport(); // MK-21: имена шаблонов могли измениться
    }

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

    public bool IsTemplateEmpty => string.IsNullOrEmpty(_current?.TemplateId);

    // ---------- Сетка ----------

    public string[] GridPresetList => GridPresets;
    public int GridCols => _current?.GridCols ?? 4;
    public int GridRows => _current?.GridRows ?? 4;

    // ---------- MK-29: масштаб — чисто визуальный, проект не меняется ----------

    /// <summary>Уровни масштаба (тики ползунка 0–7).</summary>
    public static readonly double[] ZoomLevels = { 0.5, 0.6, 0.8, 1.0, 1.2, 1.5, 2.0, 3.0 };

    private double _fieldZoom = 1.0;

    /// <summary>Масштаб отображения поля (0.5–3.0); в JSON проекта не пишется.</summary>
    public double FieldZoom => _fieldZoom;

    /// <summary>Текст масштаба для ползунка («100%»).</summary>
    public string ZoomPercent => $"{(int)Math.Round(_fieldZoom * 100)}%";

    /// <summary>Индекс масштаба для ползунка/колеса (0–7): меняет только отображение.</summary>
    public int ZoomIndex
    {
        get
        {
            int idx = Array.FindIndex(ZoomLevels, z => Math.Abs(z - _fieldZoom) < 0.001);
            return idx >= 0 ? idx : 3;
        }
        set
        {
            value = Math.Clamp(value, 0, ZoomLevels.Length - 1);
            double z = ZoomLevels[value];
            if (Math.Abs(z - _fieldZoom) < 0.001) return;
            _fieldZoom = z;
            _storage.Settings.FieldZoom = z;
            _storage.SaveSettings();
            Raise(nameof(ZoomIndex));
            Raise(nameof(FieldZoom));
            Raise(nameof(ZoomPercent));
        }
    }

    /// <summary>Восстановить масштаб из настроек при загрузке VM.</summary>
    public void InitZoom()
    {
        double z = _storage.Settings.FieldZoom;
        _fieldZoom = ZoomLevels.Contains(z) ? z : 1.0;
        Raise(nameof(ZoomIndex));
        Raise(nameof(FieldZoom));
        Raise(nameof(ZoomPercent));
    }

    public string SelectedGridPreset
    {
        get => _current is null ? "" : $"{_current.GridCols}×{_current.GridRows}";
        set
        {
            if (_current is null || string.IsNullOrEmpty(value)) return;
            var parts = value.Split('×', 'x', 'X');
            if (parts.Length != 2 || !int.TryParse(parts[0], out int n) || n < 2) return;
            if (_current.GridCols == n && _current.GridRows == n) return;
            _current.GridCols = n;
            _current.GridRows = n;
            foreach (var c in _current.Controls)
            {
                c.Col = Math.Min(c.Col, n - 1);
                c.Row = Math.Min(c.Row, n - 1);
            }
            int moved = EnsureNoOverlaps(); // clamp мог сложить несколько элементов в одну ячейку
            MarkDirty();
            StatusLine = moved > 0
                ? $"Сетка {n}×{n} — разведено элементов из дублей: {moved}"
                : $"Сетка {n}×{n}";
        }
    }

    /// <summary>Индекс пресета сетки для бегунка (0=2×2 … 7=32×32).</summary>
    public int GridPresetIndex
    {
        get
        {
            if (_current is null) return 2;
            int idx = Array.IndexOf(GridPresets, $"{_current.GridCols}×{_current.GridRows}");
            return idx >= 0 ? idx : 2;
        }
        set
        {
            if (_current is null) return;
            value = Math.Clamp(value, 0, GridPresets.Length - 1);
            SelectedGridPreset = GridPresets[value];
            Raise(nameof(GridPresetIndex));
        }
    }

    private void ReloadProjectsList()
    {
        _projects = _storage.LoadProjects();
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
        var draft = _storage.LoadDraft(name);
        var project = draft ?? _storage.Load(name);
        if (project is null) return;

        _current = project;
        IsDirty = draft is not null;
        _currentLayer = 1;
        _selectedField = null;
        _selectedTrigger = null;
        _extraSelected.Clear();
        _history.Clear();
        _lastState = _storage.SerializeProject(project);
        _selectedProjectItem = Projects.FirstOrDefault(
            p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        Raise(nameof(SelectedProjectItem));
        RebuildField();
        Raise(nameof(IsProjectLoaded));
        Raise(nameof(CurrentProjectName));
        ApplyDeviceSelection(); // MK-16: применить привязку проекта (Serial)
        RecalcPassport(); // MK-21
        StatusLine = draft is not null
            ? $"Проект «{name}» загружен (есть несохранённые изменения)"
            : $"Проект «{name}» загружен";
    }

    private void RebuildField()
    {
        Field.Clear();
        if (_current is null) { Palette.Clear(); UpdateVisuals(); return; }

        // миграция старых проектов (до сетки): все элементы в (0,0) → раскладываем потоком
        if (_current.Controls.Count > 1 && _current.Controls.All(c => c.Col == 0 && c.Row == 0))
        {
            int cols = Math.Max(1, _current.GridCols);
            for (int i = 0; i < _current.Controls.Count; i++)
            {
                _current.Controls[i].Col = i % cols;
                _current.Controls[i].Row = i / cols;
            }
        }

        EnsureNoOverlaps(); // страховка: одна ячейка — один элемент (старые файлы/снапшоты)

        foreach (var ctrl in _current.Controls)
        {
            var item = new FieldItemVM { Model = ctrl };
            foreach (var trigger in ctrl.TriggersOf())
                item.Triggers.Add(new TriggerItemVM { Owner = item, TriggerId = trigger });
            Field.Add(item);
        }

        var tpl = _templates.FirstOrDefault(t => t.Id == _current.TemplateId);
        Palette.Clear();
        if (tpl is not null)
        {
            foreach (var def in tpl.Controls)
                Palette.Add(new PaletteItemVM { Def = def });
        }
        else
        {
            Palette.Add(new PaletteItemVM
            {
                Def = new ControlDef { Id = NewButtonTile, Label = "Кнопка", Kind = ControlKind.Button },
            });
            Palette.Add(new PaletteItemVM
            {
                Def = new ControlDef { Id = NewEncoderTile, Label = "Крутилка", Kind = ControlKind.Encoder },
            });
        }

        UpdateVisuals();
    }

    // ---------- Паспорт проекта (левая колонка) ----------
    // Расчёт — PassportService (MK-21); здесь только кэш + Raise.

    private PassportData _passport = PassportService.Compute(null, Array.Empty<DeviceTemplate>(), null, 0);

    private void RecalcPassport()
    {
        _passport = PassportService.Compute(_current, _templates,
            _selectedDevice?.Serial,
            _current is null ? 0 : _storage.ListSnapshots(_current.Name).Count);
        Raise(nameof(PassportTemplateName));
        Raise(nameof(PassportTotal));
        Raise(nameof(PassportAssigned));
        Raise(nameof(PassportAssignedText));
        Raise(nameof(PassportL1));
        Raise(nameof(PassportL2));
        Raise(nameof(PassportL3));
        Raise(nameof(PassportLayers));
        Raise(nameof(PassportUpdated));
        Raise(nameof(PassportBinding));
        Raise(nameof(PassportSnapshots));
    }

    // PassportTemplateName объявлен рядом с DirtyBadgeText (перевод через T — MK-08)

    public int PassportTotal => _passport.Total;

    public int PassportAssigned => _passport.Assigned;

    public string PassportAssignedText => _passport.AssignedText;

    public int PassportL1 => _passport.L1;
    public int PassportL2 => _passport.L2;
    public int PassportL3 => _passport.L3;

    public string PassportLayers => _passport.Layers;

    public string PassportUpdated => _passport.Updated;

    public string PassportBinding => _passport.Binding;

    /// <summary>Привязать текущий проект к выбранному устройству (MK-16).</summary>
    public void BindToSelectedDevice()
    {
        if (_current is null || _selectedDevice is null) return;
        _current.Binding.Serial = _selectedDevice.Serial;
        MarkDirty();
        RecalcPassport();
        StatusLine = $"Проект привязан к «{_selectedDevice.Label}»";
    }

    /// <summary>Снять привязку по серийнику (остаётся VID:PID) (MK-16).</summary>
    public void UnbindDevice()
    {
        if (_current is null || _current.Binding.Serial is null) return;
        _current.Binding.Serial = null;
        MarkDirty();
        RecalcPassport();
        StatusLine = "Привязка по серийнику снята";
    }

    public int PassportSnapshots => _passport.Snapshots;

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

    /// <summary>
    /// Триггеры выбранного элемента для панели «НАЗНАЧЕНИЕ» (MK-12):
    /// 3 строки ●/↺/↻ с назначенными действиями; null — ничего не выбрано.
    /// </summary>
    public IReadOnlyList<TriggerItemVM>? SelectedTriggers => _selectedField?.Triggers;

    /// <summary>Id выбранного триггера (подсветка активной строки панели, MK-12).</summary>
    public string? SelectedTriggerId => _selectedTrigger?.TriggerId;

    /// <summary>Ctrl+клик — множественный выбор (для группового удаления).</summary>
    public void ToggleExtraSelection(FieldItemVM item)
    {
        if (!_extraSelected.Remove(item.Model.Id)) _extraSelected.Add(item.Model.Id);
        if (_selectedField is null)
        {
            _selectedField = item;
            _selectedTrigger = item.Triggers.FirstOrDefault(t => t.TriggerId == Triggers.Press) ?? item.Triggers[0];
        }
        UpdateVisuals();
        StatusLine = $"Выбрано элементов: {SelectedCount}";
    }

    private int SelectedCount
    {
        get
        {
            int extra = _selectedField is null ? _extraSelected.Count : _extraSelected.Count(id => id != _selectedField.Model.Id);
            return (_selectedField is null ? 0 : 1) + extra;
        }
    }

    /// <summary>Выбор рамкой: выделить все элементы в ячейках [c0..c1]×[r0..r1].
    /// additive=true (Ctrl+рамка) — добавить к текущему выделению, иначе заменить.</summary>
    public void SelectInRectangle(int c0, int r0, int c1, int r1, bool additive)
    {
        if (_current is null) return;
        int minC = Math.Min(c0, c1), maxC = Math.Max(c0, c1);
        int minR = Math.Min(r0, r1), maxR = Math.Max(r0, r1);

        if (!additive)
        {
            _extraSelected.Clear();
            _selectedField = null;
            _selectedTrigger = null;
        }

        int n = 0;
        foreach (var item in Field)
        {
            if (item.Col < minC || item.Col > maxC || item.Row < minR || item.Row > maxR) continue;
            _extraSelected.Add(item.Model.Id);
            n++;
        }

        // основной элемент для правой панели — первый из выделенных
        if (_selectedField is null || !_extraSelected.Contains(_selectedField.Model.Id))
            _selectedField = Field.FirstOrDefault(f => _extraSelected.Contains(f.Model.Id));
        if (_selectedField is not null)
            _selectedTrigger = _selectedField.Triggers.FirstOrDefault(t => t.TriggerId == Triggers.Press)
                               ?? _selectedField.Triggers[0];

        UpdateVisuals();
        RelayCommand.InvalidateRequerySuggested();
        StatusLine = SelectedCount > 0 ? $"Выделено рамкой: {SelectedCount}" : "Рамка не захватила элементов";
    }

    /// <summary>Снять выделение (клик по пустому месту).</summary>
    public void ClearSelection()
    {
        if (_selectedField is null && _extraSelected.Count == 0) return;
        _selectedField = null;
        _selectedTrigger = null;
        _extraSelected.Clear();
        UpdateVisuals();
        RelayCommand.InvalidateRequerySuggested();
        StatusLine = "Выделение снято";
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
        if (_isFlashing) { StatusLine = "Идёт заливка — LED-команда не отправлена"; return; } // MK-02
        if (!_device.IsConnected) { StatusLine = "Нет подключения — LED-команда не отправлена"; return; }
        var outcome = _flash.SendLed(_currentLayer, mode);
        foreach (var l in outcome.Lines) _storage.Log(l);
        StatusLine = outcome.Lines[^1];
    }

    // ---------- Наблюдатель (сверка «что залито») ----------

    public string ObservedLine => _lastObsLabel is null && _observedLine == "Ожидание действий с устройства…"
        ? LangService.T("Ожидание действий с устройства…") // MK-41
        : _observedLine;

    public string ObservedVerdict
    {
        get
        {
            if (_lastObsLabel is null) return "";
            var sel = _selectedField?.Model.GetAssignment(_currentLayer, _selectedTrigger?.TriggerId ?? Triggers.Press);
            if (sel is null || sel.Type == ActionType.None) return LangService.T("— в проекте не назначено");

            bool match = sel.Type switch
            {
                ActionType.Media => string.Equals(Catalog.MediaCodes.TryGetValue(sel.Media, out var mc)
                    ? mc.ToString("X2") : "", _lastObsCode, StringComparison.OrdinalIgnoreCase),
                ActionType.Key => string.Equals(sel.Key, _lastObsLabel, StringComparison.OrdinalIgnoreCase),
                ActionType.Mouse => _lastObsLabel.Contains(sel.Mouse.Replace("-", "").Replace("Mouse ", ""),
                    StringComparison.OrdinalIgnoreCase)
                                    || sel.Mouse.Replace("-", "").Contains(_lastObsCode?.Replace("-", "") ?? "!", StringComparison.OrdinalIgnoreCase),
                _ => false,
            };
            // MK-41: шаблон-перевод + отдельное действие
            return match ? LangService.T("✓ совпадает с назначением")
                : string.Format(LangService.T("✗ в проекте: {0}"), sel.Display());
        }
    }

    private void HandleObserved(string cat, string code, string label)
    {
        _lastObsCat = cat;
        _lastObsCode = code;
        _lastObsLabel = label;
        // MK-41: формат через шаблон-перевод (иначе интерполяция не переводится)
        string catRu = cat switch { "media" => "Медиа", "key" => "Клавиша", "mouse" => "Мышь", _ => cat };
        _observedLine = string.Format(LangService.T("{0}: {1} ({2})"),
            LangService.T(catRu), label, code);
        _storage.Log($"Наблюдение: {catRu} {label} ({code})");
        Raise(nameof(ObservedLine));
        Raise(nameof(ObservedVerdict));
    }

    // ---------- Поле / палитра (сетка) ----------

    public void AddControlFromPalette(string defId, int col = -1, int row = -1)
    {
        if (_current is null) { Notify("DnD: нет загруженного проекта"); return; }

        if (_current.Controls.Count >= GridCols * GridRows)
        {
            Notify($"Поле заполнено ({GridCols}×{GridRows}) — элемент не добавлен. Увеличьте сетку или освободите ячейку.");
            return;
        }

        if (defId == NewButtonTile || defId == NewEncoderTile)
        {
            AddManualControl(defId == NewButtonTile ? ControlKind.Button : ControlKind.Encoder, col, row);
            return;
        }

        var tpl = _templates.FirstOrDefault(t => t.Id == _current.TemplateId);
        var def = tpl?.Controls.FirstOrDefault(c => c.Id == defId);
        if (def is null || _current.Controls.Any(c => c.Id == defId))
        {
            string why = tpl is null ? "в проекте нет шаблона — используйте плитки «Кнопка»/«Крутилка»"
                : _current.Controls.Any(c => c.Id == defId) ? "элемент уже в поле"
                : "элемент не найден в шаблоне";
            Notify($"Добавление пропущено: {why}");
            return;
        }

        if (col < 0 || row < 0)
        {
            var free = FindFreeCell();
            if (free is null) { Notify($"Поле заполнено ({GridCols}×{GridRows}) — элемент не добавлен. Увеличьте сетку."); return; }
            (col, row) = free.Value;
        }
        col = Math.Clamp(col, 0, GridCols - 1);
        row = Math.Clamp(row, 0, GridRows - 1);

        FreeCellIfOccupied(col, row, except: null);
        var ctrl = new ProjectControl
        {
            Id = def.Id,
            Label = def.Label,
            Kind = def.Kind,
            Slots = (int?[])def.Slots.Clone(),
            Col = col,
            Row = row,
        };
        _current.Controls.Add(ctrl);
        AddFieldItem(ctrl);
        MarkDirty();
        StatusLine = $"{def.Label} → ячейка {col + 1}×{row + 1}";
    }

    /// <summary>Копирование элемента (Ctrl+перетаскивание) — только для ручных (авто-слоты).</summary>
    public void DuplicateControl(int col, int row)
    {
        if (_selectedField is null) return;
        var src = _selectedField.Model;
        if (!src.Id.StartsWith("mb") && !src.Id.StartsWith("me"))
        {
            Notify("Копирование доступно только для добавляемых вручную элементов — шаблонные слоты уникальны");
            return;
        }
        AddManualControl(src.Kind, col, row);
    }

    private void AddFieldItem(ProjectControl ctrl)
    {
        var item = new FieldItemVM { Model = ctrl };
        foreach (var trigger in ctrl.TriggersOf())
            item.Triggers.Add(new TriggerItemVM { Owner = item, TriggerId = trigger });
        Field.Add(item);
    }

    private void AddManualControl(ControlKind kind, int col = -1, int row = -1)
    {
        if (_current is null) return;
        if (_current.Controls.Count >= GridCols * GridRows)
        {
            Notify($"Поле заполнено ({GridCols}×{GridRows}) — элемент не добавлен. Увеличьте сетку или освободите ячейку.");
            return;
        }
        if (col < 0 || row < 0)
        {
            var free = FindFreeCell();
            if (free is null)
            {
                Notify($"Поле заполнено ({GridCols}×{GridRows}) — элемент не добавлен. Увеличьте сетку или освободите ячейку.");
                return;
            }
            (col, row) = free.Value;
        }
        else
        {
            col = Math.Clamp(col, 0, GridCols - 1);
            row = Math.Clamp(row, 0, GridRows - 1);
            FreeCellIfOccupied(col, row, except: null);
        }

        if (kind == ControlKind.Button)
        {
            int slot = SlotAllocator.NextButtonSlot(_current.Controls);
            var ctrl = new ProjectControl
            {
                Id = "mb" + Guid.NewGuid().ToString("N")[..8],
                Label = $"Кнопка {slot}", Kind = ControlKind.Button,
                Slots = new int?[] { slot }, Col = col, Row = row,
            };
            _current.Controls.Add(ctrl);
            AddFieldItem(ctrl);
            MarkDirty();
            StatusLine = $"{ctrl.Label} добавлена (слот {slot}) → {col + 1}×{row + 1}";
        }
        else
        {
            var slots = SlotAllocator.NextEncoderSlots(_current.Controls); // MK-06: первый свободный блок 13+3k
            var ctrl = new ProjectControl
            {
                Id = "me" + Guid.NewGuid().ToString("N")[..8],
                Label = $"Крутилка {slots[0] - 12}", Kind = ControlKind.Encoder,
                Slots = slots.Select(s => (int?)s).ToArray(), Col = col, Row = row,
            };
            _current.Controls.Add(ctrl);
            AddFieldItem(ctrl);
            MarkDirty();
            StatusLine = $"{ctrl.Label} добавлена (слоты {slots[0]}/{slots[1]}/{slots[2]}) → {col + 1}×{row + 1}";
        }
    }

    /// <summary>Удаление всех выделенных элементов поля (Delete/✕/меню).</summary>
    public bool DeleteSelectedControl()
    {
        var ids = SelectedIds();
        if (ids.Count == 0) return false;
        foreach (var id in ids) RemoveControlFromField(id);
        StatusLine = ids.Count == 1 ? "Элемент удалён из раскладки" : $"Удалено элементов: {ids.Count}";
        return true;
    }

    /// <summary>Очистка всего поля (кнопка «Очистить поле»; откатывается Undo).</summary>
    private void ClearField()
    {
        if (_current is null || _current.Controls.Count == 0) return;
        int n = _current.Controls.Count;
        _current.Controls.Clear();
        Field.Clear();
        _extraSelected.Clear();
        _selectedField = null;
        _selectedTrigger = null;
        MarkDirty();
        StatusLine = $"Поле очищено: удалено элементов — {n} (Ctrl+Z вернёт)";
    }

    // ---------- Буфер обмена поля (копировать/вырезать/вставить) ----------

    /// <summary>Id всех выделенных элементов (основной + доп. выделение).</summary>
    private List<string> SelectedIds()
    {
        var ids = new List<string>();
        if (_selectedField is not null) ids.Add(_selectedField.Model.Id);
        foreach (var id in _extraSelected)
            if (!ids.Contains(id)) ids.Add(id);
        return ids;
    }

    /// <summary>Копировать выделенное в буфер (группа поддерживается).</summary>
    public void CopySelection()
    {
        if (_current is null) return;
        var ids = SelectedIds();
        if (ids.Count == 0) return;
        _clipboard.Clear();
        foreach (var id in ids)
        {
            var src = _current.Controls.FirstOrDefault(c => c.Id == id);
            if (src is not null) _clipboard.Add(CloneControl(src));
        }
        RelayCommand.InvalidateRequerySuggested();
        StatusLine = _clipboard.Count == 1 ? "Скопировано: 1 элемент" : $"Скопировано элементов: {_clipboard.Count}";
    }

    /// <summary>Вырезать выделенное: копия в буфер + удаление из поля.</summary>
    public void CutSelection()
    {
        if (_current is null) return;
        var ids = SelectedIds();
        if (ids.Count == 0) return;
        _clipboard.Clear();
        foreach (var id in ids)
        {
            var src = _current.Controls.FirstOrDefault(c => c.Id == id);
            if (src is not null) _clipboard.Add(CloneControl(src));
        }
        foreach (var id in ids) RemoveControlFromField(id);
        RelayCommand.InvalidateRequerySuggested();
        StatusLine = _clipboard.Count == 1 ? "Вырезано: 1 элемент" : $"Вырезано элементов: {_clipboard.Count}";
    }

    /// <summary>Вставить из буфера в свободные ячейки (шаблонные-дубли пропускаются, ручным — новые Id/слоты).</summary>
    public void PasteClipboard()
    {
        if (_current is null || _clipboard.Count == 0) return;
        if (_current.Controls.Count >= GridCols * GridRows)
        {
            StatusLine = $"Вставка невозможна: поле заполнено ({GridCols}×{GridRows})";
            return;
        }

        int pasted = 0, skipped = 0;
        foreach (var src in _clipboard)
        {
            if (_current.Controls.Count >= GridCols * GridRows) { skipped++; continue; }

            ProjectControl ctrl;
            bool manual = src.Id.StartsWith("mb") || src.Id.StartsWith("me");
            if (manual)
            {
                // ручной элемент: свежий Id и свежие авто-слоты (иначе дубль слота при заливке)
                ctrl = CloneControl(src);
                if (src.Kind == ControlKind.Button)
                {
                    int slot = SlotAllocator.NextButtonSlot(_current.Controls); // MK-06
                    ctrl.Id = "mb" + Guid.NewGuid().ToString("N")[..8];
                    ctrl.Label = $"Кнопка {slot}";
                    ctrl.Slots = new int?[] { slot };
                }
                else
                {
                    var slots = SlotAllocator.NextEncoderSlots(_current.Controls); // MK-06
                    ctrl.Id = "me" + Guid.NewGuid().ToString("N")[..8];
                    ctrl.Label = $"Крутилка {slots[0] - 12}";
                    ctrl.Slots = slots.Select(s => (int?)s).ToArray();
                }
            }
            else
            {
                // шаблонный: уникален — если уже в поле, пропускаем
                if (_current.Controls.Any(c => c.Id == src.Id)) { skipped++; continue; }
                ctrl = CloneControl(src);
            }

            var free = FindFreeCell(); // MK-06: null = места нет
            if (free is null) { skipped++; continue; }
            (ctrl.Col, ctrl.Row) = free.Value;
            _current.Controls.Add(ctrl);
            AddFieldItem(ctrl);
            pasted++;
        }

        MarkDirty();
        RelayCommand.InvalidateRequerySuggested();
        StatusLine = skipped > 0
            ? $"Вставлено: {pasted}, пропущено (занято/дубль): {skipped}"
            : pasted == 1 ? "Вставлено: 1 элемент" : $"Вставлено элементов: {pasted}";
    }

    private static ProjectControl CloneControl(ProjectControl src) => new()
    {
        Id = src.Id,
        Label = src.Label,
        Kind = src.Kind,
        Slots = (int?[])src.Slots.Clone(),
        Col = src.Col,
        Row = src.Row,
        Assignments = src.Assignments.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.ToDictionary(t => t.Key, t => CloneAction(t.Value))),
    };

    private static ActionDef CloneAction(ActionDef a) => new()
    {
        Type = a.Type,
        Key = a.Key,
        LCtrl = a.LCtrl, LShift = a.LShift, LAlt = a.LAlt, LWin = a.LWin,
        RCtrl = a.RCtrl, RShift = a.RShift, RAlt = a.RAlt, RWin = a.RWin,
        Media = a.Media,
        Mouse = a.Mouse,
    };

    public void RemoveControlFromField(string id)
    {
        if (_current is null) return;
        var ctrl = _current.Controls.FirstOrDefault(c => c.Id == id);
        if (ctrl is null) return;
        _current.Controls.Remove(ctrl);
        _extraSelected.Remove(id);
        var vm = Field.FirstOrDefault(f => ReferenceEquals(f.Model, ctrl));
        if (vm is not null) Field.Remove(vm);
        if (_selectedField?.Model == ctrl) { _selectedField = null; _selectedTrigger = null; }
        MarkDirty();
        StatusLine = $"{ctrl.Label} удалён(а) из раскладки";
    }

    public void MoveControlInField(string id, int col, int row)
    {
        if (_current is null) return;
        var ctrl = _current.Controls.FirstOrDefault(c => c.Id == id);
        if (ctrl is null) return;
        col = Math.Clamp(col, 0, GridCols - 1);
        row = Math.Clamp(row, 0, GridRows - 1);
        if (ctrl.Col == col && ctrl.Row == row) return;

        var occupant = _current.Controls.FirstOrDefault(c => !ReferenceEquals(c, ctrl) && c.Col == col && c.Row == row);
        if (occupant is not null)
        {
            occupant.Col = ctrl.Col;
            occupant.Row = ctrl.Row;
        }
        ctrl.Col = col;
        ctrl.Row = row;
        MarkDirty();
        StatusLine = $"{ctrl.Label} → ячейка {col + 1}×{row + 1}";
    }

    /// <summary>Первая свободная ячейка или null (MK-06: места нет — отказ, не дубль).</summary>
    private (int Col, int Row)? FindFreeCell()
        => _current is null ? null : GridAllocator.FindFreeCell(_current.Controls, GridCols, GridRows);

    private void FreeCellIfOccupied(int col, int row, ProjectControl? except)
    {
        if (_current is null) return;
        var occupant = _current.Controls.FirstOrDefault(
            c => !ReferenceEquals(c, except) && c.Col == col && c.Row == row);
        if (occupant is null) return;
        var free = FindFreeCell();
        if (free is null)
        {
            // поле заполнено целиком — некуда двигать; оставляем, EnsureNoOverlaps разведёт/залогирует
            return;
        }
        var (fc, fr) = free.Value;
        if (fc == col && fr == row)
        {
            for (int r = 0; r < GridRows && fc == col && fr == row; r++)
                for (int c = 0; c < GridCols && fc == col && fr == row; c++)
                    if ((c != col || r != row) &&
                        _current.Controls.All(x => ReferenceEquals(x, occupant) || x.Col != c || x.Row != r))
                    { fc = c; fr = r; }
        }
        occupant.Col = fc;
        occupant.Row = fr;
    }

    /// <summary>
    /// Гарантия «одна ячейка — один элемент»: если два и более элемента делят ячейку,
    /// лишние переставляются в первые свободные. Возвращает число перемещённых.
    /// </summary>
    private int EnsureNoOverlaps()
    {
        if (_current is null) return 0;
        int cols = Math.Max(1, GridCols), rows = Math.Max(1, GridRows);
        var taken = new HashSet<(int, int)>();
        int moved = 0;

        foreach (var c in _current.Controls)
        {
            c.Col = Math.Clamp(c.Col, 0, cols - 1);
            c.Row = Math.Clamp(c.Row, 0, rows - 1);
            if (taken.Add((c.Col, c.Row))) continue;

            // ячейка занята — ищем первую свободную
            bool placed = false;
            for (int r = 0; r < rows && !placed; r++)
                for (int cc = 0; cc < cols && !placed; cc++)
                    if (taken.Add((cc, r)))
                    {
                        c.Col = cc; c.Row = r;
                        placed = true;
                        moved++;
                    }
            if (!placed)
            {
                // MK-06: поле физически переполнено — дубль не развести, честно логируем
                taken.Add((c.Col, c.Row));
                _storage.Log($"EnsureNoOverlaps: нет свободной ячейки для «{c.Label}» ({_current.Controls.Count} элементов на {cols}×{rows}) — увеличьте сетку");
            }
        }

        if (moved > 0)
            foreach (var f in Field) f.RaisePosition();
        return moved;
    }

    // ---------- Undo / Redo ----------

    public void Undo()
    {
        var json = _current is null ? null : _history.PopUndo(_lastState);
        if (_current is null || json is null) { StatusLine = "Отменять нечего"; return; }
        var restored = _storage.DeserializeProject(json);
        if (restored is null) return;
        _current = restored;
        _lastState = _storage.SerializeProject(restored);
        IsDirty = true;
        _selectedField = null;
        _selectedTrigger = null;
        _extraSelected.Clear();
        RebuildField();
        RelayCommand.InvalidateRequerySuggested();
        StatusLine = "Отменено (Undo)";
    }

    public void Redo()
    {
        var json = _current is null ? null : _history.PopRedo(_lastState);
        if (_current is null || json is null) { StatusLine = "Возвращать нечего"; return; }
        var restored = _storage.DeserializeProject(json);
        if (restored is null) return;
        _current = restored;
        _lastState = _storage.SerializeProject(restored);
        IsDirty = true;
        _selectedField = null;
        _selectedTrigger = null;
        _extraSelected.Clear();
        RebuildField();
        RelayCommand.InvalidateRequerySuggested();
        StatusLine = "Возвращено (Redo)";
    }

    // ---------- Сохранение / заливка / сброс ----------

    private void MarkDirty()
    {
        if (_current is null) return;
        if (_lastState.Length > 0)
        {
            _history.Record(_lastState); // MK-07: лимит внутри UndoHistory
        }
        _lastState = _storage.SerializeProject(_current);
        IsDirty = true;
        _storage.SaveDraft(_current); // MK-07: запись отложенная (debounce в Storage)
        UpdateVisuals();
        RelayCommand.InvalidateRequerySuggested();
    }

    /// <summary>Шаг 1 «Сохранить и залить»: сохранить файл и показать план заливки.</summary>
    private void PrepareSaveAndFlash()
    {
        if (_current is null || _isFlashing) return;

        _storage.Save(_current);
        _storage.DeleteDraft(_current.Name);
        IsDirty = false;
        RelayCommand.InvalidateRequerySuggested();

        if (!_device.IsConnected)
        {
            StatusLine = "Проект сохранён, но устройство не подключено — заливка пропущена";
            return;
        }

        _flashPlan = _flash.BuildPlan(_current);
        if (_flashPlan.Count == 0)
        {
            StatusLine = "Проект сохранён. Нечего заливать — нет назначений";
            return;
        }
        Overlay = OverlayKind.FlashConfirm;
    }

    /// <summary>Шаг 2 — непосредственная заливка (после подтверждения плана).
    /// MK-04: управляемая операция — прогресс в оверлее, отмена, ошибки в лог/статус,
    /// полное поглощение исключений (нет unobserved task), защита от повторного запуска.</summary>
    private async Task ExecuteFlashAsync()
    {
        if (_current is null || _isFlashing) return;
        _isFlashing = true;
        _flashCts = new CancellationTokenSource();
        _flashDone = 0;
        _flashTotal = 0;
        _device.SetBusy(true); // MK-02: UI-Tick не трогает устройство во время заливки
        Raise(nameof(OverlayPrimaryText));  // кнопка оверлея → «Отмена»
        Raise(nameof(OverlayFlashText));    // показать строку прогресса
        RelayCommand.InvalidateRequerySuggested();
        try
        {
            StatusLine = "Заливка…";
            var project = _current;
            var ct = _flashCts.Token;
            var outcome = await Task.Run(() => _flash.Flash(project, (d, t) => RunOnUi(() =>
            {
                _flashDone = d;
                _flashTotal = t;
                Raise(nameof(OverlayFlashText));
                StatusLine = string.Format(LangService.T("Заливка… {0}/{1}"), d, t); // MK-41
            }), ct), ct);

            foreach (var line in outcome.Lines) _storage.Log(line);
            if (outcome.Success)
            {
                _storage.SaveFlashSnapshot(project);
                RecalcPassport(); // MK-21: +1 снапшот
            }
            string last = outcome.Lines.Count > 0 ? outcome.Lines[^1] : "нет событий";
            StatusLine = outcome.Success
                ? $"Заливка завершена: {outcome.Written} действий · {last}"
                : last;
        }
        catch (OperationCanceledException)
        {
            _storage.Log("Заливка отменена пользователем");
            StatusLine = "Заливка отменена";
        }
        catch (Exception ex)
        {
            _storage.Log($"Ошибка заливки: {ex.GetType().Name}: {ex.Message}");
            StatusLine = $"Ошибка заливки: {ex.Message}";
        }
        finally
        {
            _flashCts?.Dispose();
            _flashCts = null;
            _isFlashing = false;
            _device.SetBusy(false);
            Overlay = OverlayKind.None; // оверлей закрывается по завершении (а не до)
            Raise(nameof(OverlayPrimaryText));
            Raise(nameof(OverlayFlashText));
            RelayCommand.InvalidateRequerySuggested();
        }
    }

    /// <summary>Отмена идущей заливки (кнопка «Отмена» в оверлее).</summary>
    private void CancelFlash()
    {
        _flashCts?.Cancel();
        StatusLine = "Отмена заливки…";
    }

    private void Reset()
    {
        if (_current is null) return;
        _storage.DeleteDraft(_current.Name);
        var fresh = _storage.Load(_current.Name);
        if (fresh is null) return;
        _current = fresh;
        _lastState = _storage.SerializeProject(fresh);
        IsDirty = false;
        _selectedField = null;
        _selectedTrigger = null;
        _extraSelected.Clear();
        RebuildField();
        RelayCommand.InvalidateRequerySuggested();
        StatusLine = "Откат к последней сохранённой конфигурации";
    }

    // ---------- Снапшоты заливок (история) ----------

    public ObservableCollection<SnapshotItemVM> SnapshotItems => _snapshotItems;

    private void OpenHistoryOverlay()
    {
        if (_current is null) return;
        _snapshotItems.Clear();
        foreach (var s in _storage.ListSnapshots(_current.Name))
        {
            // MK-18: дата + устройство + хэш содержимого
            string meta = string.Join(" · ", new[] { s.Device, s.Hash }.Where(x => x.Length > 0));
            _snapshotItems.Add(new SnapshotItemVM
            {
                Path = s.Path,
                WhenText = s.When.ToString("dd.MM.yyyy HH:mm:ss"),
                MetaText = meta,
            });
        }
        Overlay = OverlayKind.History;
    }

    private void LoadSnapshot(string path)
    {
        var snap = _storage.LoadSnapshot(path);
        if (snap is null) { StatusLine = "Снапшот не прочитан"; return; }
        _current = snap;
        _lastState = _storage.SerializeProject(snap);
        IsDirty = true;
        _selectedField = null;
        _selectedTrigger = null;
        _extraSelected.Clear();
        _history.Clear(); // MK-35: снапшот — новый документ, история не смешивается
        RebuildField();
        ApplyDeviceSelection(); // MK-35: применить привязку снапшота (Serial)
        RecalcPassport();       // MK-35: паспорт по снапшоту
        Overlay = OverlayKind.None;
        RelayCommand.InvalidateRequerySuggested();
        StatusLine = $"Снапшот загружен ({snap.Controls.Count} элементов) — проверьте и залейте";
    }

    // ---------- Экспорт / импорт ----------

    public void ExportCurrent(string path)
    {
        if (_current is null) return;
        _storage.ExportProject(_current, path);
        StatusLine = $"Экспорт → {System.IO.Path.GetFileName(path)}";
    }

    public void ImportFrom(string path)
    {
        var p = _storage.ImportProject(path);
        if (p is null) { StatusLine = "Импорт не удался — файл не похож на проект"; return; }

        string name = p.Name;
        int n = 2;
        while (_projects.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{p.Name} ({n++})";
        p.Name = name;
        _storage.Save(p);
        Overlay = OverlayKind.None;
        ReloadProjectsList();
        LoadProject(name);
        StatusLine = $"Импорт выполнен: «{name}»";
    }

    // ---------- Оверлеи ----------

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
            Raise(nameof(ShowFlashText));
            Raise(nameof(ShowHistory));
            Raise(nameof(OverlayTitle));
            Raise(nameof(OverlayPrimaryText));
            Raise(nameof(OverlayDangerText));
            Raise(nameof(ShowDangerButton));
            RelayCommand.InvalidateRequerySuggested();
        }
    }

    public bool OverlayVisible => _overlay != OverlayKind.None;
    public bool ShowCreateForm => _overlay == OverlayKind.Create;
    public bool ShowDeleteText => _overlay == OverlayKind.Delete;
    public bool ShowCloseText => _overlay == OverlayKind.Close;
    public bool ShowFlashText => _overlay == OverlayKind.FlashConfirm;
    public bool ShowHistory => _overlay == OverlayKind.History;
    public bool ShowDangerButton => _overlay is OverlayKind.Delete or OverlayKind.Close;

    // Оверлеи: тексты переводятся через T() (MK-08 — раньше возвращали русский напрямую)

    public string OverlayTitle => LangService.T(_overlay switch
    {
        OverlayKind.Create => "Новый проект",
        OverlayKind.Delete => "Удаление проекта",
        OverlayKind.Close => "Несохранённые изменения",
        OverlayKind.FlashConfirm => "Заливка на устройство",
        OverlayKind.History => "История заливок",
        _ => "",
    });

    public string OverlayPrimaryText => LangService.T(_overlay switch
    {
        OverlayKind.Close => "Сохранить и выйти",
        OverlayKind.FlashConfirm => _isFlashing ? "Отмена" : "Залить", // MK-04
        OverlayKind.History => "Закрыть",
        _ => "Создать",
    });

    public string OverlayDangerText => LangService.T(_overlay == OverlayKind.Close ? "Выйти без сохранения" : "Удалить");
    public string OverlayDeleteText => LangService.T($"Удалить проект «{_overlayProjectName}»? Это действие нельзя отменить.");
    public string OverlayCloseText => LangService.T($"В проекте «{_current?.Name}» есть несохранённые изменения. Черновик автосохранён.");
    public string OverlayFlashText => _isFlashing
        ? string.Format(LangService.T("Заливка… {0}/{1}"), _flashDone, _flashTotal) + "\n\n" // MK-41
          + string.Join(Environment.NewLine, _flashPlan)
        : string.Join(Environment.NewLine, _flashPlan);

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
            case OverlayKind.FlashConfirm:
                // MK-04: оверлей НЕ закрываем до завершения — он показывает прогресс;
                // повторный клик при идущей заливке = отмена
                if (_isFlashing) CancelFlash();
                else _ = ExecuteFlashAsync();
                break;
            case OverlayKind.History: Overlay = OverlayKind.None; break;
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

        var tpl = SelectedNewTemplate;
        bool empty = tpl is null || tpl.Id.Length == 0;
        var project = new Project
        {
            Name = name,
            TemplateId = empty ? "" : tpl!.Id,
            Controls = empty
                ? new List<ProjectControl>()
                : tpl!.Controls.Select(c => new ProjectControl
                {
                    Id = c.Id,
                    Label = c.Label,
                    Kind = c.Kind,
                    Slots = (int?[])c.Slots.Clone(),
                }).ToList(),
        };

        // сетка под размер шаблона: mini16 (19 элементов) не влезает в 4×4
        if (project.Controls.Count > 0)
        {
            int needed = project.Controls.Count;
            int side = GridPresets
                .Select(p => int.Parse(p.Split('×')[0]))
                .First(s => s * s >= needed);
            project.GridCols = side;
            project.GridRows = side;
        }

        for (int i = 0; i < project.Controls.Count; i++)
        {
            project.Controls[i].Col = i % Math.Max(1, project.GridCols);
            project.Controls[i].Row = i / Math.Max(1, project.GridCols);
        }

        _storage.Save(project);
        Overlay = OverlayKind.None;
        ReloadProjectsList();
        LoadProject(name);
        StatusLine = empty
            ? $"Проект «{name}» создан без шаблона — перетаскивайте плитки «Кнопка»/«Крутилка»"
            : $"Проект «{name}» создан из шаблона «{tpl!.Name}»";
    }

    private void DeleteProject()
    {
        var name = _overlayProjectName;
        _storage.DeleteProject(name);
        Overlay = OverlayKind.None;
        if (string.Equals(_current?.Name, name, StringComparison.OrdinalIgnoreCase))
        {
            _current = null;
            IsDirty = false;
            _selectedField = null;
            _selectedTrigger = null;
            _extraSelected.Clear();
            Field.Clear();
            Palette.Clear();
            UpdateVisuals();
            Raise(nameof(IsProjectLoaded));
            Raise(nameof(CurrentProjectName));
            RelayCommand.InvalidateRequerySuggested();
        }
        ReloadProjectsList();
        if (_projects.Count > 0 && _current is null)
        {
            var last = _storage.Settings.LastProject;
            LoadProject(last is not null && _projects.Any(p => string.Equals(p.Name, last, StringComparison.OrdinalIgnoreCase))
                ? last
                : _projects[0].Name);
        }
        StatusLine = $"Проект «{name}» удалён";
    }

    private void SaveAndClose()
    {
        if (_current is not null)
        {
            _storage.Save(_current);
            _storage.DeleteDraft(_current.Name);
            IsDirty = false;
        }
        Overlay = OverlayKind.None;
        CloseApproved = true;
        RequestClose?.Invoke();
    }

    private void DiscardAndClose()
    {
        if (_current is not null) _storage.DeleteDraft(_current.Name);
        Overlay = OverlayKind.None;
        CloseApproved = true;
        RequestClose?.Invoke();
    }

    public bool TryClose()
    {
        if (_isFlashing) // MK-04: окно не закрывается молча во время заливки
        {
            StatusLine = "Идёт заливка — дождитесь завершения или нажмите «Отмена»";
            return false;
        }
        if (!IsDirty) return true;
        Overlay = OverlayKind.Close;
        return false;
    }

    // ---------- Устройство / таймер ----------

    public void TickDevice()
    {
        _device.Tick();
        _observer.Tick();
    }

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

    private void ApplyDeviceText()
    {
        // MK-10: имя устройства — только в списке (комбо); статус — без имени
        _deviceTextRaw = _deviceOk ? "Подключено" : "Устройство не подключено";
        DeviceText = LangService.T(_deviceTextRaw);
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

    public void SetCategory(string category) => Category = category;

    public bool KeysVisible => _category == "Keys";
    public bool MediaVisible => _category == "Media";
    public bool MouseVisible => _category == "Mouse";
    public bool LedVisible => _category == "Led";

    // ---------- Фильтр каталога клавиш ----------

    public string KeyFilter
    {
        get => _keyFilter;
        set
        {
            if (Set(ref _keyFilter, value)) Raise(nameof(FilteredKeyGroups));
        }
    }

    public Catalog.KeyGroup[] FilteredKeyGroups
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_keyFilter)) return Catalog.KeyGroups;
            var f = _keyFilter.Trim();
            var list = new List<Catalog.KeyGroup>();
            foreach (var g in Catalog.KeyGroups)
            {
                var matched = g.Rows.SelectMany(r => r)
                    .Where(k => k.Contains(f, StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (matched.Length == 0) continue;
                var rows = matched.Chunk(8).Select(c => c.ToArray()).ToArray();
                list.Add(new Catalog.KeyGroup { Title = g.Title, Rows = rows });
            }
            return list.ToArray();
        }
    }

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

    public void Notify(string message)
    {
        _storage.Log(message);
        StatusLine = message;
    }

    /// <summary>Смена языка — перевести текущие текстовые поля.</summary>
    public void RefreshLanguage()
    {
        StatusLine = _statusRaw;
        ApplyDeviceText();
        Raise(nameof(LangButtonText));
        Raise(nameof(DirtyBadgeText)); // MK-08: бейдж тоже переводится
        Raise(nameof(OverlayTitle));
        Raise(nameof(OverlayPrimaryText));
        Raise(nameof(OverlayDangerText));
        Raise(nameof(OverlayDeleteText));
        Raise(nameof(OverlayCloseText));
        Raise(nameof(OverlayFlashText));
        RecalcPassport(); // MK-21: «Без шаблона» и имена шаблонов
        UpdateVisuals();
    }

    /// <summary>Текст кнопки переключения языка (RU ⇄ EN).</summary>
    public string LangButtonText => LangService.IsEnglish ? "EN" : "RU";

    public string StatusLine
    {
        get => _statusLine;
        private set
        {
            _statusRaw = value;
            Set(ref _statusLine, LangService.T(value));
        }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (Set(ref _isDirty, value)) Raise(nameof(DirtyBadgeText));
        }
    }

    public string DirtyBadgeText => _isDirty ? LangService.T("● есть изменения") : "";

    public string PassportTemplateName => _current is null
        ? "—"
        : LangService.T(_templates.FirstOrDefault(t => t.Id == _current.TemplateId)?.Name ?? "Без шаблона");

    public string SelectedInfoText
    {
        get
        {
            if (_selectedField is null || _selectedTrigger is null)
                return LangService.T("Выберите кнопку в поле слева");
            // MK-41: собираем из переведённых частей (интерполяция до T не переводится)
            return $"{LangService.T(_selectedField.Model.Label)} · {LangService.T(_selectedTrigger.Title)} · {LangService.T($"слой {_currentLayer}")}";
        }
    }

    public string SelectedActionText
    {
        get
        {
            if (_selectedField is null || _selectedTrigger is null) return "";
            var a = _selectedField.Model.GetAssignment(_currentLayer, _selectedTrigger.TriggerId);
            return a is null ? LangService.T("Не назначено — выберите действие") : a.Display();
        }
    }

    // ---------- Каталоги для UI ----------

    public Catalog.KeyGroup[] KeyGroups => Catalog.KeyGroups;
    public string[] MediaOrder => Catalog.MediaOrder;
    public string[] MouseOrder => Catalog.MouseOrder;

    // ---------- Общее обновление визуала ----------

    private void UpdateVisuals()
    {
        foreach (var item in Field)
        {
            item.IsSelected = ReferenceEquals(item, _selectedField) || _extraSelected.Contains(item.Model.Id);
            item.RaisePosition();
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
        Raise(nameof(SelectedTriggers)); // MK-12: панель строк-триггеров
        Raise(nameof(SelectedTriggerId));
        Raise(nameof(IsLayer1)); Raise(nameof(IsLayer2)); Raise(nameof(IsLayer3));
        Raise(nameof(IsProjectLoaded));
        Raise(nameof(CurrentProjectName));
        Raise(nameof(IsTemplateEmpty));
        Raise(nameof(GridCols)); Raise(nameof(GridRows));
        Raise(nameof(SelectedGridPreset));
        Raise(nameof(GridPresetIndex));
        RecalcPassport(); // MK-21: расчёт в PassportService

        Raise(nameof(ObservedVerdict));
    }
}
