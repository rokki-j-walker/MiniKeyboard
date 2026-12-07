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

    /// <summary>Назначения всех кнопок (номер → снимок) — для подписей и предустроек.</summary>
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
    /// Метки ТЕКУЩЕГО назначения (для подсветки команд в каталоге, ):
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

    /// <summary>
    /// Загрузить назначения из предустановки (текущее состояние сбрасывается).
    /// Старые подписи модификаторов («Ctrl», «Right Ctrl») мигрируют в L/R-имена.
    /// </summary>
    public void LoadAll(Dictionary<int, Assignment> src)
    {
        _map.Clear();
        foreach (var kv in src)
        {
            var a = kv.Value.Clone();
            for (int i = 0; i < a.FunCharCount && i < a.FunKeyChar.Length; i++)
                a.FunKeyChar[i] = ModernizeModLabel(a.FunKeyChar[i]);
            _map[kv.Key] = a;
        }
        Buff[IxKeyNum] = 0;
        ClearAssignment();
    }

    /// <summary>Легаси-подписи модификаторов → явные L/R-имена (премоды до L/R).</summary>
    private static string ModernizeModLabel(string s)
    {
        string t = s.TrimEnd('+');
        return t switch
        {
            "Ctrl" => "LCtrl", "Shift" => "LShift", "Alt" => "LAlt", "Win" => "LWin",
            "Right Ctrl" => "RCtrl", "Right Shift" => "RShift",
            "Right Alt" => "RAlt", "Right Win" => "RWin",
            _ => t,
        };
    }

    /// <summary>Очистить назначение (Cancel в оригинале).</summary>
    public void ClearAssignment()
    {
        for (int i = IxType; i < Buff.Length; i++) Buff[i] = 0;
        for (int i = 0; i < KeyChar.Length; i++) { KeyChar[i] = ""; FunKeyChar[i] = ""; }
        FunCharCount = 0;
        CharNumCursor = IxChar;
    }

    /// <summary>Метка текущего действия (пустая строка — действия нет).</summary>
    private string ActionLabel()
    {
        foreach (var k in KeyChar)
            if (!string.IsNullOrEmpty(k)) return k;
        return "";
    }

    /// <summary>Сколько подписей действия в буфере (0 — действия нет).</summary>
    private int ActionCount()
    {
        int n = 0;
        foreach (var k in KeyChar)
            if (!string.IsNullOrEmpty(k)) n++;
        return n;
    }

    /// <summary>
    /// Убрать текущее действие, СОХРАНИВ модификаторы: байты данных обнуляются,
    /// курсор/группа сбрасываются, тип становится «действия нет» (0).
    /// Байт модификатора (IxFun) и подписи FunKeyChar не трогаются.
    /// </summary>
    private void ClearAction()
    {
        for (int i = IxChar; i < Buff.Length; i++) Buff[i] = 0;
        for (int i = 0; i < KeyChar.Length; i++) KeyChar[i] = "";
        CharNumCursor = IxChar;
        Buff[IxGroup] = 0;
        Buff[IxType] = 0;
    }

    private void Restore(Assignment a)
    {
        Array.Copy(a.Buff, Buff, Buff.Length);
        Array.Copy(a.KeyChar, KeyChar, KeyChar.Length);
        Array.Copy(a.FunKeyChar, FunKeyChar, FunKeyChar.Length);
        FunCharCount = a.FunCharCount;
        CharNumCursor = a.CharNumCursor;
    }

    /// <summary>
    /// Обычная клавиша: ОДНО действие на кнопку — повторный клик по тому же
    /// действию снимает его, клик по другому заменяет (модификаторы сохраняются).
    /// Код + подпись — в первый слот данных (аналог General_Char_Set оригинала).
    /// </summary>
    public void AddKey(byte code, string label, string? funLabel = null)
    {
        // повторный клик по текущему действию — снять выбор
        if (ActionCount() == 1 && ActionLabel() == label) { ClearAction(); return; }

        ClearAction();      // новое действие заменяет старое (1 действие на кнопку)
        Buff[IxType] = 1;
        Buff[CharNumCursor] = code;
        KeyChar[CharNumCursor - IxChar] = label;
        CharNumCursor += 2;
        Buff[IxGroup] = 1;
        if (funLabel is not null)
        {
            FunKeyChar[FunCharCount++] = funLabel;
        }
    }

    /// <summary>
    /// Модификатор (LCtrl/RCtrl/Shift/…): повторный клик по той же кнопке
    /// снимает выбор (маска и подпись убираются), новый — добавляет;
    /// модификаторов может быть несколько, и они НЕ зависят от действия.
    /// Бит пишется ВСЕГДА в байт IxFun (перед первым кодом клавиши): кадр 1
    /// группы отправляет именно его — писать в CharNumCursor-1 после действия
    /// значило бы маску во второй слот, который на устройство не уходит.
    /// Тип (IxType) модификатор не трогает — тип описывает только действие.
    /// </summary>
    public void AddModifier(byte mask, string label)
    {
        string id = label.TrimEnd('+');

        // повторный клик — снять модификатор
        for (int i = 0; i < FunCharCount; i++)
        {
            if (FunKeyChar[i] != id) continue;
            for (int j = i; j < FunCharCount - 1; j++) FunKeyChar[j] = FunKeyChar[j + 1];
            FunCharCount--;
            FunKeyChar[FunCharCount] = "";
            Buff[IxFun] &= (byte)~mask;
            return;
        }

        // без хвостового «+»: подписи склеиваются через «+» («LCtrl+C», а не «LCtrl++C»),
        // и метка совпадает с id кнопки каталога для подсветки
        Buff[IxFun] |= mask;
        FunKeyChar[FunCharCount++] = id;
    }

    /// <summary>ReportID с проба устройства (0/2/3) — влияет на коды медиа (как KeyParam.ReportID).</summary>
    public byte ReportId { get; set; } = 3;

    /// <summary>
    /// Медиа (тип = 2): код и слот зависят от ReportID — точно как MULKey оригинала
    /// (например Play: rid0→buff[5]=64, rid2→buff[6]=4, rid3→buff[5]=205).
    /// Повторный клик по тому же действию снимает его, другое действие заменяет.
    /// </summary>
    public void AddMedia(byte code0, int off0, byte code2, int off2, byte code3, string label)
    {
        if (ActionCount() == 1 && ActionLabel() == label) { ClearAction(); return; }

        ClearAction();      // 1 действие на кнопку
        Buff[IxType] = 2;
        if (ReportId == 0) Buff[IxChar + off0] = code0;
        else if (ReportId == 2) Buff[IxChar + off2] = code2;
        else Buff[IxChar] = code3;
        KeyChar[0] = label;
    }

    /// <summary>
    /// Мышь (тип = 3): пишет только переданные байты (как оригинал —
    /// кнопки/колесо 4 байта, с модификатором 5-й).
    /// Повторный клик по тому же действию снимает его, другое действие заменяет.
    /// </summary>
    public void AddMouse(byte[] bytes, string label)
    {
        if (ActionCount() == 1 && ActionLabel() == label) { ClearAction(); return; }

        ClearAction();      // 1 действие на кнопку
        Buff[IxType] = 3;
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
