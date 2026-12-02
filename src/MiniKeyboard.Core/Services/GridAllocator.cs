using MiniKeyboard.Models;

namespace MiniKeyboard.Services;

/// <summary>
/// Поиск свободной ячейки сетки (MK-06): возвращает null, если места нет —
/// вызывающий обязан обработать отказ (раньше возвращалась занятая/вне диапазона
/// ячейка «(n % cols, n / cols)», что давало наложения).
/// </summary>
public static class GridAllocator
{
    /// <summary>Первая свободная ячейка (слева направо, сверху вниз) или null.</summary>
    public static (int Col, int Row)? FindFreeCell(IReadOnlyList<ProjectControl> controls, int cols, int rows)
    {
        cols = Math.Max(1, cols);
        rows = Math.Max(1, rows);
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                if (controls.All(x => x.Col != c || x.Row != r))
                    return (c, r);
        return null; // поле заполнено целиком
    }
}
