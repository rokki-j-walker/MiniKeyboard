using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>Раздел вкладки «Клавиши» (MK-53/57/58/62: по указаниям заказчика).</summary>
public enum KeysSection
{
    Digits, // «Клавиши»: цифры + буквы QWERTY + знаки — одна вкладка (MK-62)
    System,  // служебные кластеры; сюда же переехал NumLock (MK-62)
}

/// <summary>
/// Страница KEY — базовые клавиши. Состав по указаниям заказчика (MK-62):
/// одна вкладка «Клавиши» = цифровой ряд → операции → буквы в порядке
/// стандартной раскладки (QWERTY) → знаки с обеих прежних вкладок.
/// Коды = HID usage IDs (аналог BasicKeys оригинала).
/// Модификаторы (Ctrl/Shift/Alt/Win) — в постоянном блоке снизу (MK-53).
/// </summary>
public sealed class KeysPage : BasePage
{
    public KeysPage(KeyState state, Action changed, KeysSection section) : base(state, changed)
    {
        switch (section)
        {
            case KeysSection.System: BuildSystem(); break;
            default: BuildKeys(); break;
        }
    }

    /// <summary>Вкладка «Клавиши»: цифры, операции нумпада, буквы QWERTY, знаки (MK-62).</summary>
    private void BuildKeys()
    {
        // цифровой ряд со знаками (ряд 3 оригинала)
        var r1 = new RowPanel();
        string[] labels = { "~ 、", "! 1", "@ 2", "# 3", "$ 4", "% 5", "^ 6", "＆ 7", "* 8", "( 9", ") 0", "￣－", "＋=" };
        byte[] codes = { 53, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 45, 46 };
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            r1.Controls.Add(Mk(labels[idx], () => Put(codes[idx], labels[idx]), 54));
        }
        Controls.Add(r1);

        // операции нумпада (NumLock переехал в «Служебные» — MK-62)
        var r2 = new RowPanel();
        r2.Controls.Add(Mk("＋", () => Put(87, "+"), 54, 34, "+"));
        r2.Controls.Add(Mk("－", () => Put(86, "-"), 54, 34, "-"));
        r2.Controls.Add(Mk("×", () => Put(85, "*"), 54, 34, "*"));
        r2.Controls.Add(Mk("÷", () => Put(84, "/"), 54, 34, "/"));
        Controls.Add(r2);

        // буквы в порядке стандартной раскладки QWERTY (MK-62):
        // HID-коды букв идут по алфавиту (A=4 … Z=29), порядок — визуальный
        var r3 = new RowPanel();
        foreach (var (ch, code) in new (char, byte)[]
        {
            ('Q', 20), ('W', 26), ('E', 8), ('R', 21), ('Y', 28),
            ('U', 24), ('I', 12), ('O', 18), ('P', 19),
        })
            r3.Controls.Add(Mk(ch.ToString(), () => Put(code, ch.ToString()), 54));
        Controls.Add(r3);

        var r4 = new RowPanel();
        foreach (var (ch, code) in new (char, byte)[]
        {
            ('A', 4), ('S', 22), ('D', 7), ('F', 9), ('G', 10),
            ('H', 11), ('J', 13), ('K', 14), ('L', 15),
        })
            r4.Controls.Add(Mk(ch.ToString(), () => Put(code, ch.ToString()), 54));
        Controls.Add(r4);

        var r5 = new RowPanel();
        foreach (var (ch, code) in new (char, byte)[]
        {
            ('Z', 29), ('X', 27), ('C', 6), ('V', 25), ('B', 5), ('N', 17), ('M', 16),
        })
            r5.Controls.Add(Mk(ch.ToString(), () => Put(code, ch.ToString()), 54));
        Controls.Add(r5);

        // знаки — объединение символов прежних вкладок «Цифры» и «Буквы и знаки» (MK-62)
        var r6 = new RowPanel();
        foreach (var (label, code) in new (string, byte)[]
        {
            ("{ [", 47), ("} ]", 48), ("| \\", 49), ("： ；", 51), ("＂ ＇", 52),
            ("＜ ，", 54), ("＞ .", 55), ("?  /", 56),
        })
            r6.Controls.Add(Mk(label, () => Put(code, label), 62));
        Controls.Add(r6);
    }

    /// <summary>
    /// Служебные: кластеры по логике (MK-58):
    /// F-кластер → системные → навигация → стрелки → ввод (+ NumLock — MK-62).
    /// </summary>
    private void BuildSystem()
    {
        // кластер 1: ESC, F1–F12
        var r1 = new RowPanel();
        r1.Controls.Add(Mk("ESC", () => Put(41, "ESC"), 60));
        for (byte i = 0; i < 12; i++)
        {
            byte code = (byte)(58 + i);
            r1.Controls.Add(Mk($"F{i + 1}", () => Put(code, $"F{i + 1}"), 52));
        }
        Controls.Add(r1);

        // кластер 2: системные (печати) + Insert/Delete/Menu
        var r2 = new RowPanel();
        foreach (var (label, code, w) in new (string, byte, int)[]
        {
            ("PrtScSysRq", 70, 109), ("ScrollLock", 71, 101), ("PauseBreak", 72, 112),
            ("Insert", 73, 69), ("Delete", 76, 75), ("Menu", 101, 76),
        })
        {
            var b = Mk(label, () => Put(code, label), w);
            b.Margin = new Padding(1);
            r2.Controls.Add(b);
        }
        Controls.Add(r2);

        // кластер 3: навигация — Home/End/PageUp/PageDown рядом (MK-58)
        var r3 = new RowPanel();
        foreach (var (label, code, w) in new (string, byte, int)[]
        {
            ("Home", 74, 72), ("End", 77, 55), ("Page Up", 75, 90), ("Page Down", 78, 112),
        })
        {
            var b = Mk(label, () => Put(code, label), w);
            b.Margin = new Padding(1);
            r3.Controls.Add(b);
        }
        Controls.Add(r3);

        // кластер 4: стрелки рядом (MK-58)
        var r4 = new RowPanel();
        r4.Controls.Add(Mk("←", () => Put(80, "←"), 46));
        r4.Controls.Add(Mk("↑", () => Put(82, "↑"), 46));
        r4.Controls.Add(Mk("↓", () => Put(81, "↓"), 46));
        r4.Controls.Add(Mk("→", () => Put(79, "→"), 46));
        Controls.Add(r4);

        // кластер 5: ввод + NumLock (переехал из «Цифров» — MK-62)
        var r5 = new RowPanel();
        r5.Controls.Add(Mk("NumLock", () => Put(83, "Num"), 97, 34, "Num"));
        r5.Controls.Add(Mk("Tab", () => Put(43, "Tab"), 70));
        r5.Controls.Add(Mk("CapsLock", () => Put(57, "Caps"), 97, 34, "Caps"));
        r5.Controls.Add(Mk("Enter", () => Put(40, "Enter"), 70));
        r5.Controls.Add(Mk("Space", () => Put(44, "Space"), 76));
        r5.Controls.Add(Mk("← Backspace", () => Put(42, "Bksp"), 126, 34, "Bksp"));
        Controls.Add(r5);
    }

    private void Put(byte code, string label)
    {
        State.AddKey(code, label);
        Changed();
    }

    public override void ApplyLanguage() { } // подписи символьные — не переводятся
}
