using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>Раздел вкладки «Клавиши» (MK-53/57/58: по указаниям заказчика).</summary>
public enum KeysSection
{
    Digits,    // цифровой ряд 1–0 со знаками + операции нумпада (дубли цифр убраны — MK-57)
    System,    // всё, что не буквы и не символы: ESC/F1–F12, служебные, навигация, стрелки
    Letters,   // буквы и знаки
}

/// <summary>
/// Страница KEY — базовые клавиши, разделённые на 4 вкладки (MK-53, заказчик):
/// «цифры», «num-блок», «служебные», «буквы и знаки».
/// Коды = HID usage IDs (аналог BasicKeys оригинала: A=4, B=5… Z=29, 1=30…0=39,
/// Enter=40, Esc=41 … F1=58…F12=69 и т.д.).
/// Модификаторы (Ctrl/Shift/Alt/Win) — в постоянном блоке снизу (MK-53).
/// </summary>
public sealed class KeysPage : BasePage
{
    public KeysPage(KeyState state, Action changed, KeysSection section) : base(state, changed)
    {
        switch (section)
        {
            case KeysSection.Digits: BuildDigits(); break;
            case KeysSection.System: BuildSystem(); break;
            default: BuildLetters(); break;
        }
    }

    /// <summary>
    /// Цифры: основной цифровой ряд (ряд 3 оригинала) + операции нумпада.
    /// Цифры нумпада 1…9/0/· УБРАНЫ как дубли основного ряда (MK-57).
    /// </summary>
    private void BuildDigits()
    {
        var r1 = new RowPanel();
        string[] labels = { "~ 、", "! 1", "@ 2", "# 3", "$ 4", "% 5", "^ 6", "＆ 7", "* 8", "( 9", ") 0", "￣－", "＋=" };
        byte[] codes = { 53, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 45, 46 };
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            r1.Controls.Add(Mk(labels[idx], () => Put(codes[idx], labels[idx]), 54));
        }
        Controls.Add(r1);

        // операции нумпада + NumLock (не дубли — свои HID-коды 83–87)
        var r2 = new RowPanel();
        r2.Controls.Add(Mk("NumLock", () => Put(83, "Num"), 97, 34, "Num"));
        r2.Controls.Add(Mk("＋", () => Put(87, "+"), 54, 34, "+"));
        r2.Controls.Add(Mk("－", () => Put(86, "-"), 54, 34, "-"));
        r2.Controls.Add(Mk("×", () => Put(85, "*"), 54, 34, "*"));
        r2.Controls.Add(Mk("÷", () => Put(84, "/"), 54, 34, "/"));
        Controls.Add(r2);
    }

    /// <summary>
    /// Служебные: кластеры по логике (MK-58, заказчик):
    /// F-кластер → системные → навигация Home/End/PgUp/PgDn → стрелки рядом → ввод.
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

        // кластер 5: ввод
        var r5 = new RowPanel();
        r5.Controls.Add(Mk("Tab", () => Put(43, "Tab"), 70));
        r5.Controls.Add(Mk("CapsLock", () => Put(57, "Caps"), 97, 34, "Caps"));
        r5.Controls.Add(Mk("Enter", () => Put(40, "Enter"), 70));
        r5.Controls.Add(Mk("Space", () => Put(44, "Space"), 76));
        r5.Controls.Add(Mk("← Backspace", () => Put(42, "Bksp"), 126, 34, "Bksp"));
        Controls.Add(r5);
    }

    /// <summary>Буквы и знаки: A–Z + скобки/знаки (коды сверены с BasicKeys оригинала).</summary>
    private void BuildLetters()
    {
        var r1 = new RowPanel();
        for (char ch = 'A'; ch <= 'M'; ch++)
        {
            char c = ch;
            r1.Controls.Add(Mk(c.ToString(), () => Put((byte)(4 + c - 'A'), c.ToString()), 54));
        }
        Controls.Add(r1);

        var r2 = new RowPanel();
        for (char ch = 'N'; ch <= 'Z'; ch++)
        {
            char c = ch;
            r2.Controls.Add(Mk(c.ToString(), () => Put((byte)(4 + c - 'A'), c.ToString()), 54));
        }
        Controls.Add(r2);

        var r3 = new RowPanel();
        foreach (var (label, code) in new (string, byte)[]
        {
            ("{ [", 47), ("} ]", 48), ("| \\", 49), ("： ；", 51), ("＂ ＇", 52),
            ("＜ ，", 54), ("＞ .", 55), ("?  /", 56),
        })
            r3.Controls.Add(Mk(label, () => Put(code, label), 62));
        Controls.Add(r3);
    }

    private void Put(byte code, string label)
    {
        State.AddKey(code, label);
        Changed();
    }

    public override void ApplyLanguage() { } // подписи символьные — не переводятся
}
