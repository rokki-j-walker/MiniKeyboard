using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Services;

/// <summary>
/// Слои: 3 под-пресета в ОДНОМ пресете — БЕЗ отношения к подсветке.
/// Каждый слой — свой набор назначений кнопок; переключение слоя подменяет
/// назначения в редакторе. Выключенный слой недоступен по горячей клавише,
/// но клик по его кнопке разрешён всегда (иначе выключенный слой нельзя
/// вернуть в работу — галочка действует на текущий слой).
/// Хранение — в пресете (Preset.Current + Preset.Layers): при сохранении
/// пресета слои пишутся вместе с ним, при загрузке — читаются из него.
/// </summary>
public static class LayerService
{
    public const int Count = 3;

    /// <summary>Состояние одного слоя.</summary>
    public sealed class Layer
    {
        /// <summary>Разрешён к использованию (галочка «Разрешить слой»).</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Назначения: номер кнопки → снимок.</summary>
        public Dictionary<int, Assignment> Keys { get; set; } = new();
    }

    /// <summary>Слои 1..3 (всегда существуют).</summary>
    public static Dictionary<int, Layer> Layers { get; private set; } = MakeDefaults();

    /// <summary>Номер текущего (редактируемого) слоя (1..3).</summary>
    public static int Current { get; private set; } = 1;

    /// <summary>
    /// Номер слоя, залитого на устройство (0 — неизвестно/не залито нами).
    /// Это НЕ текущий слой редактирования: подсвечивается (зелёным) именно залитый,
    /// меняется только при реальной заливке. Сохраняется в пресете.
    /// </summary>
    public static int Flashed { get; private set; }

    /// <summary>Слой залит на прибор?</summary>
    public static bool IsFlashed(int index) => index == Flashed;

    /// <summary>Запомнить: текущий слой залит (вызывается после успешной заливки).</summary>
    public static void MarkFlashed() => Flashed = Current;

    /// <summary>
    /// Сброс в состояние по умолчанию: 3 пустых разрешённых слоя.
    /// Flashed НЕ трогаем — это знание о содержимом прибора, а не о редакторе.
    /// </summary>
    public static void ResetDefaults()
    {
        Layers = MakeDefaults();
        Current = 1;
    }

    /// <summary>Слой разрешён к использованию?</summary>
    public static bool IsEnabled(int index) =>
        Layers.TryGetValue(index, out var l) && l.Enabled;

    /// <summary>Включить/выключить слой (галочка «Разрешить слой» — действует на текущий).</summary>
    public static void SetEnabled(int index, bool enabled)
    {
        if (!Layers.TryGetValue(index, out var l)) { l = new Layer(); Layers[index] = l; }
        l.Enabled = enabled;
    }

    /// <summary>
    /// Переключиться на слой: текущие назначения уходят в текущий слой,
    /// Current меняется. false — тот же слой/некорректный номер.
    /// </summary>
    public static bool SwitchTo(int index, Dictionary<int, Assignment> currentAssignments)
    {
        if (index < 1 || index > Count || index == Current) return false;
        StoreCurrent(currentAssignments);
        Current = index;
        return true;
    }

    /// <summary>Сохранить текущие назначения в текущий слой.</summary>
    public static void StoreCurrent(Dictionary<int, Assignment> currentAssignments)
    {
        if (!Layers.TryGetValue(Current, out var l)) { l = new Layer(); Layers[Current] = l; }
        l.Keys = Clone(currentAssignments);
    }

    /// <summary>Назначения слоя (копия) — для загрузки в редактор.</summary>
    public static Dictionary<int, Assignment> AssignmentsOf(int index) =>
        Layers.TryGetValue(index, out var l) ? Clone(l.Keys) : new Dictionary<int, Assignment>();

    /// <summary>Следующий РАЗРЕШЁННЫЙ слой по кругу (для горячей клавиши); 0 — нет доступных.</summary>
    public static int NextEnabled()
    {
        for (int step = 1; step <= Count; step++)
        {
            int idx = ((Current - 1 + step) % Count) + 1;
            if (idx != Current && IsEnabled(idx)) return idx;
        }
        return 0;
    }

    // ================= Чтение/запись пресета =================

    /// <summary>
    /// Загрузить слои из пресета (копии). Легаси-пресеты без Layers:
    /// назначения из Keys становятся слоем 1 (разрешён), слои 2/3 пустые
    /// и разрешённые; активный слой — 1.
    /// </summary>
    public static void LoadFrom(Preset preset)
    {
        ResetDefaults();
        Flashed = Math.Clamp(preset.Flashed, 0, Count); // что залито — из пресета

        if (preset.Layers.Count > 0)
        {
            foreach (var kv in preset.Layers)
            {
                if (!int.TryParse(kv.Key, out int n) || n < 1 || n > Count) continue;
                Layers[n] = new Layer
                {
                    Enabled = kv.Value.Enabled,
                    Keys = Clone(kv.Value.Keys),
                };
            }
        }
        else if (preset.Keys.Count > 0)
        {
            // старый формат: одно «плоское» назначение пресета → слой 1
            foreach (var kv in preset.Keys)
                if (int.TryParse(kv.Key, out int n))
                    Layers[1].Keys[n] = kv.Value.Clone();
        }

        Current = Math.Clamp(preset.Current, 1, Count);
    }

    /// <summary>Записать слои в пресет (копии); легаси-поле Keys очищается.</summary>
    public static void ApplyTo(Preset preset)
    {
        preset.Current = Current;
        preset.Flashed = Flashed;
        preset.Layers = new Dictionary<string, Layer>();
        for (int i = 1; i <= Count; i++)
        {
            var l = Layers[i];
            preset.Layers[i.ToString()] = new Layer
            {
                Enabled = l.Enabled,
                Keys = Clone(l.Keys),
            };
        }
        preset.Keys = new Dictionary<string, Assignment>(); // данные теперь в Layers
    }

    private static Dictionary<int, Layer> MakeDefaults()
    {
        var d = new Dictionary<int, Layer>();
        for (int i = 1; i <= Count; i++) d[i] = new Layer();
        return d;
    }

    private static Dictionary<int, Assignment> Clone(Dictionary<int, Assignment> src)
    {
        var copy = new Dictionary<int, Assignment>();
        foreach (var kv in src) copy[kv.Key] = kv.Value.Clone();
        return copy;
    }
}
