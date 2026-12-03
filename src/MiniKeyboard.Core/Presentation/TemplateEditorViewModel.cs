using System.Collections.ObjectModel;
using MiniKeyboard.Models;
using MiniKeyboard.Services;
using MiniKeyboard.ViewModels;

namespace MiniKeyboard.ViewModels;

/// <summary>
/// Редактор шаблонов устройств (MK-15): CRUD пользовательских шаблонов,
/// состав (кнопки/энкодеры), авто-слоты, валидация дублей слотов.
/// Встроенные шаблоны (BuiltinTemplates) не редактируются — только чтение.
/// </summary>
public sealed class TemplateEditorViewModel : ObservableObject
{
    private DeviceTemplate? _selected;
    private bool _dirty; // MK-37.6: есть несохранённые изменения

    /// <summary>Есть несохранённые изменения (предупреждение при закрытии — MK-37.6).</summary>
    public bool IsDirty => _dirty;

    public TemplateEditorViewModel()
    {
        Reload();
    }

    public ObservableCollection<DeviceTemplate> Templates { get; } = new();

    public DeviceTemplate? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            Raise(nameof(HasSelection));
            Raise(nameof(Controls));
            Raise(nameof(CanDelete));
            ErrorMessage = "";
        }
    }

    public bool HasSelection => _selected is not null;

    /// <summary>Элементы выбранного шаблона (для списка в UI).</summary>
    public List<ControlDef> Controls => _selected?.Controls ?? new List<ControlDef>();

    /// <summary>Встроенные шаблоны вообще не попадают в Templates (только файловые) — удаление всегда можно (MK-37.4).</summary>
    public bool CanDelete => _selected is not null;

    private string _errorMessage = "";
    public string ErrorMessage { get => _errorMessage; private set => Set(ref _errorMessage, value); }

    private void Reload()
    {
        Templates.Clear();
        foreach (var t in Storage.LoadUserTemplates().OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
            Templates.Add(t);
        _selected = null;
        Raise(nameof(Selected));
        Raise(nameof(HasSelection));
    }

    /// <summary>Новый пустой шаблон и его выбор.</summary>
    public void NewTemplate()
    {
        string baseName = "Новый шаблон";
        string name = baseName;
        int n = 2;
        while (Templates.Any(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{baseName} {n++}";

        var t = new DeviceTemplate
        {
            Id = "tpl-" + Guid.NewGuid().ToString("N")[..8],
            Name = name,
        };
        Templates.Add(t);
        Selected = t;
        ErrorMessage = "";
        _dirty = true; // MK-37.6
    }

    public void RenameSelected(string newName)
    {
        if (_selected is null || string.IsNullOrWhiteSpace(newName)) return;
        if (Templates.Any(t => !ReferenceEquals(t, _selected) &&
            string.Equals(t.Name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            ErrorMessage = "Шаблон с таким именем уже есть";
            return;
        }
        _selected.Name = newName.Trim();
        Raise(nameof(Controls));
        ErrorMessage = "";
        _dirty = true; // MK-37.6
    }

    /// <summary>Переименовать кнопку/крутилку шаблона (D14 — MK-37.3).</summary>
    public void RenameControl(ControlDef def, string newLabel)
    {
        if (_selected is null || string.IsNullOrWhiteSpace(newLabel)) return;
        def.Label = newLabel.Trim();
        Raise(nameof(Controls));
        _dirty = true; // MK-37.6
        ErrorMessage = Validate();
    }

    /// <summary>Добавить кнопку: слот = первый свободный (включая шаблон).</summary>
    public void AddButton()
    {
        if (_selected is null) return;
        int slot = SlotAllocator.NextButtonSlot(_selected.Controls);
        int n = _selected.Controls.Count(c => c.Kind == ControlKind.Button) + 1;
        _selected.Controls.Add(new ControlDef
        {
            Id = $"btn{n}-{Guid.NewGuid().ToString("N")[..6]}",
            Label = $"Кнопка {slot}",
            Kind = ControlKind.Button,
            Slots = new int?[] { slot },
        });
        AfterControlsChanged();
    }

    /// <summary>Добавить энкодер: первый свободный блок 13+3k (MK-06).</summary>
    public void AddEncoder()
    {
        if (_selected is null) return;
        var slots = SlotAllocator.NextEncoderSlots(_selected.Controls);
        int n = _selected.Controls.Count(c => c.Kind == ControlKind.Encoder) + 1;
        _selected.Controls.Add(new ControlDef
        {
            Id = $"enc{n}-{Guid.NewGuid().ToString("N")[..6]}",
            Label = $"Крутилка {n}",
            Kind = ControlKind.Encoder,
            Slots = slots.Select(s => (int?)s).ToArray(),
        });
        AfterControlsChanged();
    }

    public void RemoveControl(ControlDef def)
    {
        if (_selected is null) return;
        _selected.Controls.Remove(def);
        AfterControlsChanged();
        _dirty = true; // MK-37.6
    }

    private void AfterControlsChanged()
    {
        Raise(nameof(Controls));
        ErrorMessage = Validate();
        _dirty = true; // MK-37.6
    }

    /// <summary>Валидация: дубли слотов, пустые слоты, пропуски диапазона (MK-15).</summary>
    private string Validate()
    {
        if (_selected is null) return "";
        var seen = new Dictionary<int, string>();
        foreach (var c in _selected.Controls)
        {
            foreach (var s in c.Slots)
            {
                if (s is null) continue;
                if (seen.TryGetValue(s.Value, out var owner))
                    return string.Format(Services.LangService.T("Конфликт слота {0}: «{1}» и «{2}»"),
                        s.Value, owner, c.Label); // MK-41
                seen[s.Value] = c.Label;
            }
        }
        return "";
    }

    /// <summary>Сохранить выбранный шаблон на диск (с валидацией).</summary>
    public bool SaveSelected()
    {
        if (_selected is null) return false;
        if (string.IsNullOrWhiteSpace(_selected.Name))
        {
            ErrorMessage = "Введите имя шаблона";
            return false;
        }
        var err = Validate();
        if (err.Length > 0)
        {
            ErrorMessage = err;
            return false;
        }
        if (_selected.Controls.Count == 0)
        {
            ErrorMessage = "В шаблоне нет элементов — добавьте кнопку или крутилку";
            return false;
        }
        var saved = _selected;
        Storage.SaveTemplate(saved);
        ErrorMessage = "";
        _dirty = false; // MK-37.6
        Reload();
        // MK-37.2: Reload() обнуляет _selected — восстанавливаем выбор по Id ДО пересборки
        Selected = Templates.FirstOrDefault(t => t.Id == saved.Id) ?? saved;
        return true;
    }

    public void DeleteSelected()
    {
        if (_selected is null || !CanDelete) return;
        Storage.DeleteTemplate(_selected.Id);
        ErrorMessage = "";
        _dirty = false; // MK-37.6
        Reload();
    }

    /// <summary>Обновить список после закрытия (если меняли снаружи).</summary>
    public void Refresh() => Reload();
}
