namespace MiniKeyboard.Next.Core;

/// <summary>
/// Состояние текущего назначения — аналог FormMain.KeyParam оригинала
/// (Data_Send_Buff[65] и индексы полей). Буфер собирается кликами по каталогу,
/// Download записывает его на устройство.
/// </summary>
public sealed class KeyState
{
    // индексы полей (как в оригинале)
    public const int IxKeyNum = 0;    // номер физической кнопки (1..21, 176=LED)
    public const int IxType = 1;      // тип действия (битовая маска)
    public const int IxGroup = 2;     // число клавиш в группе
    public const int IxKeyVal = 3;
    public const int IxFun = 4;       // модификаторы
    public const int IxChar = 5;      // начало данных клавиш (шаг 2)

    public byte[] Buff { get; } = new byte[65];

    /// <summary>Подписи для отображения: обычные клавиши (индексы 0,2,4… от IxChar).</summary>
    public string[] KeyChar { get; } = new string[100];

    /// <summary>Подписи модификаторов/функций для второго поля.</summary>
    public string[] FunKeyChar { get; } = new string[100];

    public int FunCharCount;

    /// <summary>Сколько клавиш сейчас в группе (счётчик оригинала).</summary>
    public int CharNumCursor = IxChar;

    /// <summary>Выбрана ли физическая кнопка (0 = нет).</summary>
    public int SelectedKey => Buff[IxKeyNum];

    /// <summary>Назначения всех кнопок (номер → снимок) — для подписей и предустроек (MK-53).</summary>
    private readonly Dictionary<int, Assignment> _map = new();

    public void SelectKey(int keyNum)
    {
        Commit();                      // сохраняем правку предыдущей кнопки
        Buff[IxKeyNum] = (byte)keyNum;
        ClearAssignment();
        if (_map.TryGetValue(keyNum, out var a)) Restore(a);
    }

    /// <summary>Зафиксировать текущий буфер в словаре назначений.</summary>
    public void Commit()
    {
        if (SelectedKey == 0) return;
        var a = new Assignment();
        Array.Copy(Buff, a.Buff, Buff.Length);
        Array.Copy(KeyChar, a.KeyChar, KeyChar.Length);
        Array.Copy(FunKeyChar, a.FunKeyChar, FunKeyChar.Length);
        a.FunCharCount = FunCharCount;
        a.CharNumCursor = CharNumCursor;
        _map[SelectedKey] = a;
    }

    /// <summary>Подпись назначенного действия для кнопки (пустая строка — не назначено).</summary>
    public string Describe(int keyNum)
    {
        if (keyNum == SelectedKey) Commit();
        return _map.TryGetValue(keyNum, out var a) ? a.Summary() : "";
    }

    /// <summary>
    /// Метки ТЕКУЩЕГО назначения (для подсветки команд в каталоге, MK-53):
    /// подписи модификаторов + подписи клавиш/медиа/мышь/LED.
    /// </summary>
    public HashSet<string> CurrentParts()
    {
        var parts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in FunKeyChar)
            if (!string.IsNullOrEmpty(f)) parts.Add(f);
        foreach (var k in KeyChar)
            if (!string.IsNullOrEmpty(k)) parts.Add(k);
        return parts;
    }

    /// <summary>Снимок всех назначений (для предустановки).</summary>
    public Dictionary<int, Assignment> SnapshotAll()
    {
        Commit();
        var copy = new Dictionary<int, Assignment>();
        foreach (var kv in _map) copy[kv.Key] = kv.Value.Clone();
        return copy;
    }

    /// <summary>Загрузить назначения из предустановки (текущее состояние сбрасывается).</summary>
    public void LoadAll(Dictionary<int, Assignment> src)
    {
        _map.Clear();
        foreach (var kv in src) _map[kv.Key] = kv.Value.Clone();
        Buff[IxKeyNum] = 0;
        ClearAssignment();
    }

    /// <summary>Очистить назначение (Cancel в оригинале).</summary>
    public void ClearAssignment()
    {
        for (int i = IxType; i < Buff.Length; i++) Buff[i] = 0;
        for (int i = 0; i < KeyChar.Length; i++) { KeyChar[i] = ""; FunKeyChar[i] = ""; }
        FunCharCount = 0;
        CharNumCursor = IxChar;
    }

    private void Restore(Assignment a)
    {
        Array.Copy(a.Buff, Buff, Buff.Length);
        Array.Copy(a.KeyChar, KeyChar, KeyChar.Length);
        Array.Copy(a.FunKeyChar, FunKeyChar, FunKeyChar.Length);
        FunCharCount = a.FunCharCount;
        CharNumCursor = a.CharNumCursor;
    }

    /// <summary>Обычная клавиша/группа: код + подпись (аналог General_Char_Set).</summary>
    public void AddKey(byte code, string label, string? funLabel = null)
    {
        Buff[IxType] |= 1;
        Buff[CharNumCursor] = code;
        KeyChar[CharNumCursor - IxChar] = label;
        CharNumCursor += 2;
        Buff[IxGroup]++;
        if (funLabel is not null)
        {
            FunKeyChar[FunCharCount++] = funLabel;
        }
    }

    /// <summary>
    /// Модификатор (Ctrl/Shift/Alt/Win) — байт ПЕРЕД текущим слотом клавиши,
    /// как оригинал: buff[KEY_Char_Num - 1] (курсор двигается только обычными клавишами).
    /// </summary>
    public void AddModifier(byte mask, string label)
    {
        Buff[IxType] |= 1;
        Buff[CharNumCursor - 1] |= mask;
        // без хвостового «+»: подписи склеиваются через «+» («Ctrl+C», а не «Ctrl++C»),
        // и метка совпадает с id кнопки каталога для подсветки (MK-53)
        FunKeyChar[FunCharCount++] = label.TrimEnd('+');
    }

    /// <summary>ReportID с проба устройства (0/2/3) — влияет на коды медиа (как KeyParam.ReportID).</summary>
    public byte ReportId { get; set; } = 3;

    /// <summary>
    /// Медиа (тип |= 2): код и слот зависят от ReportID — точно как MULKey оригинала
    /// (например Play: rid0→buff[5]=64, rid2→buff[6]=4, rid3→buff[5]=205).
    /// </summary>
    public void AddMedia(byte code0, int off0, byte code2, int off2, byte code3, string label)
    {
        Buff[IxType] |= 2;
        if (ReportId == 0) Buff[IxChar + off0] = code0;
        else if (ReportId == 2) Buff[IxChar + off2] = code2;
        else Buff[IxChar] = code3;
        KeyChar[0] = label;
    }

    /// <summary>
    /// Мышь (тип |= 3): пишет только переданные байты (как оригинал —
    /// кнопки/колесо 4 байта, с модификатором 5-й).
    /// </summary>
    public void AddMouse(byte[] bytes, string label)
    {
        Buff[IxType] |= 3;
        for (int i = 0; i < bytes.Length; i++) Buff[IxChar + i] = bytes[i];
        KeyChar[0] = label;
    }

    /// <summary>LED (тип |= 8): номер = 176, режим в байт 2 (как оригинал).</summary>
    public void SetLedMode(int mode)
    {
        Buff[IxKeyNum] = 176;
        Buff[IxType] |= 8;
        Buff[2] = (byte)mode;
        KeyChar[0] = $"LED_Mode{mode}";
    }

    /// <summary>Текст поля SetText — подобранные клавиши через пробел (как оригинал).</summary>
    public string KeysText => SelectedKey == 0 ? "" : string.Join(" ",
        new[] { KeyChar[0], KeyChar[2], KeyChar[4], KeyChar[6], KeyChar[8] }
            .Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>Текст поля SetFunText — модификаторы.</summary>
    public string FunsText => SelectedKey == 0 ? "" : string.Join(" ",
        FunKeyChar.Take(4).Where(s => !string.IsNullOrEmpty(s)));
}
