using MiniKeyboard.Models;

namespace MiniKeyboard.Services;

/// <summary>
/// Аллокация слотов ручных элементов (MK-06).
/// Раньше слот энкодера считался как 13 + encCount*3 по ТЕКУЩЕМУ числу энкодеров:
/// после удаления энкодера из середины счётчик уменьшался и новый энкодер
/// получал слоты, уже занятые существующим. Теперь слот ищется по фактической
/// занятости всех слотов проекта/шаблона.
/// </summary>
public static class SlotAllocator
{
    /// <summary>Все занятые слоты проекта (кнопки + энкодеры, включая шаблонные).</summary>
    public static HashSet<int> UsedSlots(IEnumerable<ProjectControl> controls)
        => UsedSlotsCore(controls.SelectMany(c => c.Slots));

    /// <summary>Все занятые слоты шаблона (MK-15).</summary>
    public static HashSet<int> UsedSlots(IEnumerable<ControlDef> controls)
        => UsedSlotsCore(controls.SelectMany(c => c.Slots));

    private static HashSet<int> UsedSlotsCore(IEnumerable<int?> slots)
    {
        var used = new HashSet<int>();
        foreach (var s in slots)
            if (s is not null) used.Add(s.Value);
        return used;
    }

    /// <summary>
    /// Свободный слот для новой кнопки: первый после максимального занятого
    /// слота кнопок, вверх по свободным (не задевает слоты энкодеров).
    /// </summary>
    public static int NextButtonSlot(IEnumerable<ProjectControl> controls)
        => NextButtonSlotCore(controls.Select(c => (c.Kind, c.Slots)));

    /// <summary>Свободный слот для кнопки в шаблоне (MK-15).</summary>
    public static int NextButtonSlot(IEnumerable<ControlDef> controls)
        => NextButtonSlotCore(controls.Select(c => (c.Kind, c.Slots)));

    private static int NextButtonSlotCore(IEnumerable<(ControlKind Kind, int?[] Slots)> items)
    {
        var list = items.ToList();
        var used = UsedSlotsCore(list.SelectMany(i => i.Slots));
        int maxBtn = list
            .Where(i => i.Kind == ControlKind.Button)
            .SelectMany(i => i.Slots)
            .Where(s => s is not null)
            .Select(s => s!.Value)
            .DefaultIfEmpty(0)
            .Max();
        int slot = maxBtn + 1;
        while (used.Contains(slot)) slot++; // не наступаем на чужие слоты (в т.ч. энкодеров)
        return slot;
    }

    /// <summary>
    /// Первый свободный блок из трёх слотов 13+3k для энкодера:
    /// проверяются ВСЕ три слота блока против всех занятых слотов проекта/шаблона.
    /// </summary>
    public static int[] NextEncoderSlots(IEnumerable<ProjectControl> controls)
        => NextEncoderSlotsCore(controls.SelectMany(c => c.Slots));

    /// <summary>Блок слотов энкодера в шаблоне (MK-15).</summary>
    public static int[] NextEncoderSlots(IEnumerable<ControlDef> controls)
        => NextEncoderSlotsCore(controls.SelectMany(c => c.Slots));

    private static int[] NextEncoderSlotsCore(IEnumerable<int?> slots)
    {
        var used = UsedSlotsCore(slots);
        for (int b = 13; ; b += 3)
            if (!used.Contains(b) && !used.Contains(b + 1) && !used.Contains(b + 2))
                return new[] { b, b + 1, b + 2 };
    }
}
