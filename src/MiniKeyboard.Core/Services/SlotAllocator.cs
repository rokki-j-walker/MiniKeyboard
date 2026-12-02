using MiniKeyboard.Models;

namespace MiniKeyboard.Services;

/// <summary>
/// Аллокация слотов ручных элементов (MK-06).
/// Раньше слот энкодера считался как 13 + encCount*3 по ТЕКУЩЕМУ числу энкодеров:
/// после удаления энкодера из середины счётчик уменьшался и новый энкодер
/// получал слоты, уже занятые существующим. Теперь слот ищется по фактической
/// занятости всех слотов проекта.
/// </summary>
public static class SlotAllocator
{
    /// <summary>Все занятые слоты проекта (кнопки + энкодеры, включая шаблонные).</summary>
    public static HashSet<int> UsedSlots(IEnumerable<ProjectControl> controls)
    {
        var used = new HashSet<int>();
        foreach (var c in controls)
            foreach (var s in c.Slots)
                if (s is not null) used.Add(s.Value);
        return used;
    }

    /// <summary>
    /// Свободный слот для новой кнопки: первый после максимального занятого
    /// слота кнопок, вверх по свободным (не задевает слоты энкодеров).
    /// </summary>
    public static int NextButtonSlot(IEnumerable<ProjectControl> controls)
    {
        var list = controls as IList<ProjectControl> ?? controls.ToList();
        var used = UsedSlots(list);
        int maxBtn = list
            .Where(c => c.Kind == ControlKind.Button)
            .SelectMany(c => c.Slots)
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
    /// проверяются ВСЕ три слота блока против всех занятых слотов проекта.
    /// </summary>
    public static int[] NextEncoderSlots(IEnumerable<ProjectControl> controls)
    {
        var used = UsedSlots(controls);
        for (int b = 13; ; b += 3)
            if (!used.Contains(b) && !used.Contains(b + 1) && !used.Contains(b + 2))
                return new[] { b, b + 1, b + 2 };
    }
}
