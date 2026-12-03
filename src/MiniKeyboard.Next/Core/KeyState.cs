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

    public void SelectKey(int keyNum)
    {
        Buff[IxKeyNum] = (byte)keyNum;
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
        FunKeyChar[FunCharCount++] = label;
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
