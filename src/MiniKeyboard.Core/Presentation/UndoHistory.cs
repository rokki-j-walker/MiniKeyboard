namespace MiniKeyboard.ViewModels;

/// <summary>
/// История undo/redo в виде стеков JSON-снимков (MK-21: выделено из MainViewModel;
/// лимит — MK-07.1). Ограничение: <see cref="MaxSteps"/> самых свежих снимков.
/// </summary>
public sealed class UndoHistory
{
    /// <summary>Максимум снимков в истории (MK-07): защита от неограниченного роста.</summary>
    public const int MaxSteps = 100;

    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Очистить обе истории (смена/загрузка проекта).</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    /// <summary>Зафиксировать предыдущее состояние перед изменением; redo-история при этом сгорает.</summary>
    public void Record(string previousState)
    {
        if (previousState.Length == 0) return;
        _undo.Push(previousState);
        Trim(_undo);
        _redo.Clear();
    }

    /// <summary>Undo: снять текущее состояние в redo и вернуть предыдущее; null — отменять нечего.</summary>
    public string? PopUndo(string currentState)
    {
        if (_undo.Count == 0) return null;
        _redo.Push(currentState);
        Trim(_redo);
        return _undo.Pop();
    }

    /// <summary>Redo: снять текущее состояние в undo и вернуть отменённое; null — возвращать нечего.</summary>
    public string? PopRedo(string currentState)
    {
        if (_redo.Count == 0) return null;
        _undo.Push(currentState);
        Trim(_undo);
        return _redo.Pop();
    }

    /// <summary>Ограничить стек, отбросив самые старые снимки сверху (MK-07.1).</summary>
    private static void Trim(Stack<string> s)
    {
        if (s.Count <= MaxSteps) return;
        var keep = s.Take(MaxSteps).ToArray(); // Take идёт от верхушки (самые новые)
        s.Clear();
        for (int i = keep.Length - 1; i >= 0; i--) s.Push(keep[i]); // восстановить порядок
    }
}
