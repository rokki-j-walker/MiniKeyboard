namespace MiniKeyboard.Models;

/// <summary>Физический элемент устройства.</summary>
public enum ControlKind
{
    Button = 0,
    Encoder = 1,
}

/// <summary>Тип назначенного действия.</summary>
public enum ActionType
{
    None = 0,
    Key = 1,     // клавиша/комбинация (тип 1 протокола)
    Media = 2,   // медиа (тип 2)
    Mouse = 3,   // мышь (тип 3)
}

/// <summary>Идентификаторы триггеров элемента.</summary>
public static class Triggers
{
    public const string Press = "press";
    public const string Ccw = "ccw";   // поворот против часовой
    public const string Cw = "cw";     // поворот по часовой

    public static string Title(string trigger) => trigger switch
    {
        Ccw => "↺ Против часовой",
        Cw => "↻ По часовой",
        _ => "● Нажатие",
    };
}

/// <summary>Назначенное действие (одно на триггер/слой).</summary>
public sealed class ActionDef
{
    public ActionType Type { get; set; } = ActionType.None;

    // Type == Key
    public string Key { get; set; } = "";
    public bool LCtrl { get; set; }
    public bool LShift { get; set; }
    public bool LAlt { get; set; }
    public bool LWin { get; set; }
    public bool RCtrl { get; set; }
    public bool RShift { get; set; }
    public bool RAlt { get; set; }
    public bool RWin { get; set; }

    // Type == Media
    public string Media { get; set; } = "";

    // Type == Mouse
    public string Mouse { get; set; } = "";

    public byte ModifierByte()
    {
        byte m = 0;
        if (LCtrl) m |= 1;
        if (LShift) m |= 2;
        if (LAlt) m |= 4;
        if (LWin) m |= 8;
        if (RCtrl) m |= 16;
        if (RShift) m |= 32;
        if (RAlt) m |= 64;
        if (RWin) m |= 128;
        return m;
    }

    /// <summary>Отображаемое имя действия; переводится через LangService (MK-41).</summary>
    public string Display()
    {
        switch (Type)
        {
            case ActionType.Key:
            {
                var mods = new List<string>(8);
                if (LCtrl) mods.Add("Ctrl");
                if (LShift) mods.Add("Shift");
                if (LAlt) mods.Add("Alt");
                if (LWin) mods.Add("Win");
                if (RCtrl) mods.Add("RCtrl");
                if (RShift) mods.Add("RShift");
                if (RAlt) mods.Add("RAlt");
                if (RWin) mods.Add("RWin");
                return mods.Count > 0 ? string.Join("+", mods) + "+" + Key : Key;
            }
            case ActionType.Media:
                return Services.LangService.T(Protocol.Catalog.MediaLabel(Media));
            case ActionType.Mouse:
                return Services.LangService.T(Protocol.Catalog.MouseLabel(Mouse));
            default:
                return "—";
        }
    }
}

/// <summary>Элемент шаблона устройства.</summary>
public sealed class ControlDef
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public ControlKind Kind { get; set; }

    /// <summary>Слоты протокола: Button → [0]; Encoder → [0]=↺ [1]=● [2]=↻. null = слот неизвестен (не прошивается).</summary>
    public int?[] Slots { get; set; } = new int?[3];
}

/// <summary>Тип (модель) устройства — источник палитры.</summary>
public sealed class DeviceTemplate
{
    public int Schema { get; set; } = 1;
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<ControlDef> Controls { get; set; } = new();
}

/// <summary>Кнопка/энкодер в проекте (раскладка пользователя).</summary>
public sealed class ProjectControl
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public ControlKind Kind { get; set; }

    /// <summary>Слоты протокола (см. ControlDef.Slots).</summary>
    public int?[] Slots { get; set; } = new int?[3];

    /// <summary>Позиция в сетке поля: колонка/строка (0-based).</summary>
    public int Col { get; set; }

    public int Row { get; set; }

    /// <summary>Слой ("1".."3") → триггер (press/ccw/cw) → действие.</summary>
    public Dictionary<string, Dictionary<string, ActionDef>> Assignments { get; set; } = new();

    public ActionDef? GetAssignment(int layer, string trigger)
    {
        return Assignments.TryGetValue(layer.ToString(), out var byTrigger)
            && byTrigger.TryGetValue(trigger, out var a) ? a : null;
    }

    public void SetAssignment(int layer, string trigger, ActionDef action)
    {
        var key = layer.ToString();
        if (!Assignments.TryGetValue(key, out var byTrigger))
        {
            byTrigger = new Dictionary<string, ActionDef>();
            Assignments[key] = byTrigger;
        }
        byTrigger[trigger] = action;
    }

    public void ClearAssignment(int layer, string trigger)
    {
        if (Assignments.TryGetValue(layer.ToString(), out var byTrigger))
        {
            byTrigger.Remove(trigger);
            if (byTrigger.Count == 0) Assignments.Remove(layer.ToString());
        }
    }

    public bool HasAnyAssignment(int layer)
    {
        return Assignments.TryGetValue(layer.ToString(), out var byTrigger) && byTrigger.Count > 0;
    }

    public IEnumerable<string> TriggersOf()
    {
        return Kind == ControlKind.Encoder
            ? new[] { Triggers.Ccw, Triggers.Press, Triggers.Cw }
            : new[] { Triggers.Press };
    }
}

/// <summary>Привязка проекта к устройству (serial → fallback VID:PID).</summary>
public sealed class ProjectBinding
{
    public string Vid { get; set; } = "0x1189";
    public string Pid { get; set; } = "0x8890";
    public string? Serial { get; set; }
}

/// <summary>Проект — раскладка одного устройства.</summary>
public sealed class Project
{
    public int Schema { get; set; } = 1;
    public string Name { get; set; } = "";
    public string TemplateId { get; set; } = "";
    public ProjectBinding Binding { get; set; } = new();
    public List<ProjectControl> Controls { get; set; } = new();
    public DateTime UpdatedUtc { get; set; }

    /// <summary>Размер сетки поля (пресеты квадратные: 2×2…32×32).</summary>
    public int GridCols { get; set; } = 4;

    public int GridRows { get; set; } = 4;
}

/// <summary>Встроенные шаблоны. Слоты mini3-enc — рабочие предположения (KEY1-3=1..3, энкодер=K1 13/14/15 по коду оригинала); mini16: KEY13-16 и K3 — слоты неизвестны (null).</summary>
public static class BuiltinTemplates
{
    public static DeviceTemplate Mini3Enc { get; } = new()
    {
        Id = "mini3-enc",
        Name = "3 кнопки + крутилка",
        Controls = new List<ControlDef>
        {
            new() { Id = "KEY1", Label = "Кнопка 1", Kind = ControlKind.Button, Slots = new int?[] { 1 } },
            new() { Id = "KEY2", Label = "Кнопка 2", Kind = ControlKind.Button, Slots = new int?[] { 2 } },
            new() { Id = "KEY3", Label = "Кнопка 3", Kind = ControlKind.Button, Slots = new int?[] { 3 } },
            new() { Id = "ENC1", Label = "Энкодер 1", Kind = ControlKind.Encoder, Slots = new int?[] { 13, 14, 15 } },
        },
    };

    public static DeviceTemplate Mini16 { get; } = new()
    {
        Id = "mini16",
        Name = "Mini16 (16 кнопок + 3 крутилки)",
        Controls = BuildMini16(),
    };

    private static List<ControlDef> BuildMini16()
    {
        var list = new List<ControlDef>();
        for (int i = 1; i <= 16; i++)
            list.Add(new ControlDef
            {
                Id = $"KEY{i}",
                Label = $"KEY{i}",
                Kind = ControlKind.Button,
                Slots = new int?[] { i <= 12 ? i : null }, // KEY13-16: слот неизвестен
            });
        // K1/K2 — подтверждены кодом оригинала (13-18); K3 — предположение 19-21
        list.Add(new ControlDef { Id = "K1", Label = "Крутилка 1", Kind = ControlKind.Encoder, Slots = new int?[] { 13, 14, 15 } });
        list.Add(new ControlDef { Id = "K2", Label = "Крутилка 2", Kind = ControlKind.Encoder, Slots = new int?[] { 16, 17, 18 } });
        list.Add(new ControlDef { Id = "K3", Label = "Крутилка 3", Kind = ControlKind.Encoder, Slots = new int?[] { 19, 20, 21 } });
        return list;
    }

    public static List<DeviceTemplate> All { get; } = new() { Mini3Enc, Mini16 };
}
