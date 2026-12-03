namespace MiniKeyboard.Next.Core;

/// <summary>
/// Снимок назначения одной кнопки: буфер Data_Send_Buff + подписи.
/// Хранится в словаре KeyState.Assignments — для отображения действия
/// на кнопках KEY/K и для предустановок (MK-53).
/// </summary>
public sealed class Assignment
{
    public byte[] Buff { get; set; } = new byte[65];

    public string[] KeyChar { get; set; } = new string[100];

    public string[] FunKeyChar { get; set; } = new string[100];

    public int FunCharCount { get; set; }

    public int CharNumCursor { get; set; } = KeyState.IxChar;

    public Assignment Clone()
    {
        var a = new Assignment();
        Array.Copy(Buff, a.Buff, Buff.Length);
        Array.Copy(KeyChar, a.KeyChar, KeyChar.Length);
        Array.Copy(FunKeyChar, a.FunKeyChar, FunKeyChar.Length);
        a.FunCharCount = FunCharCount;
        a.CharNumCursor = CharNumCursor;
        return a;
    }

    public void CopyFrom(Assignment a)
    {
        Array.Copy(a.Buff, Buff, Buff.Length);
        Array.Copy(a.KeyChar, KeyChar, KeyChar.Length);
        Array.Copy(a.FunKeyChar, FunKeyChar, FunKeyChar.Length);
        FunCharCount = a.FunCharCount;
        CharNumCursor = a.CharNumCursor;
    }

    /// <summary>Короткая подпись для кнопки: «Ctrl+B», «Play/Pause», «LED_Mode1».</summary>
    public string Summary()
    {
        var parts = new List<string>(6);
        foreach (var f in FunKeyChar)
        {
            if (string.IsNullOrEmpty(f)) continue;
            // модификаторы храним без хвостового «+» — иначе склейка даёт «Ctrl++C»
            parts.Add(f.TrimEnd('+'));
            if (parts.Count >= 4) break;
        }
        for (int i = 0; i < KeyChar.Length; i += 2)
        {
            var k = KeyChar[i];
            if (!string.IsNullOrEmpty(k)) parts.Add(k);
        }
        return parts.Count == 0 ? "" : string.Join("+", parts);
    }
}
