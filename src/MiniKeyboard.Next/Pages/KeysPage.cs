using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>Раздел вкладки «Клавиши» (MK-53: заказчик разделил «Клавиши» на 4 вкладки).</summary>
public enum KeysSection
{
    Digits,    // цифровой ряд 1–0 со знаками
    NumPad,    // NumLock + 1…9/0/. + арифметика нумпада
    System,    // всё, что не буквы и не символы: ESC/F1–F12, служебные, пробел, стрелки…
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
            case KeysSection.NumPad: BuildNumPad(); break;
            case KeysSection.System: BuildSystem(); break;
            default: BuildLetters(); break;
        }
    }

    /// <summary>Цифры: цифровой ряд (ряд 3 оригинала).</summary>
    private void BuildDigits()
    {
        var r = new RowPanel();
        string[] labels = { "~ 、", "! 1", "@ 2", "# 3", "$ 4", "% 5", "^ 6", "＆ 7", "* 8", "( 9", ") 0", "￣－", "＋=" };
        byte[] codes = { 53, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 45, 46 };
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            r.Controls.Add(Mk(labels[idx], () => Put(codes[idx], labels[idx]), 54));
        }
        Controls.Add(r);
    }

    /// <summary>Num-блок: NumLock + цифры нумпада + операции (ряд 8 оригинала).</summary>
    private void BuildNumPad()
    {
        var r1 = new RowPanel();
        r1.Controls.Add(Mk("NumLock", () => Put(83, "Num"), 97, 34, "Num"));
        for (byte n = 1; n <= 9; n++)
        {
            byte num = n;
            r1.Controls.Add(Mk(num.ToString(), () => Put((byte)(88 + num), num.ToString()), 50));
        }
        r1.Controls.Add(Mk("0", () => Put(98, "0"), 50));
        r1.Controls.Add(Mk("·", () => Put(99, "."), 50, 34, "."));
        Controls.Add(r1);

        // операции нумпада (коды 84–87 — из ряда 7 оригинала)
        var r2 = new RowPanel();
        r2.Controls.Add(Mk("＋", () => Put(87, "+"), 54, 34, "+"));
        r2.Controls.Add(Mk("－", () => Put(86, "-"), 54, 34, "-"));
        r2.Controls.Add(Mk("×", () => Put(85, "*"), 54, 34, "*"));
        r2.Controls.Add(Mk("÷", () => Put(84, "/"), 54, 34, "/"));
        Controls.Add(r2);
    }

    /// <summary>Служебные: всё, что не буквы и не символы (строки 1, 2, части 6–7 оригинала).</summary>
    private void BuildSystem()
    {
        // ряд 1: ESC, F1–F12, ← (стрелка влево — как в оригинале)
        var r1 = new RowPanel();
        r1.Controls.Add(Mk("ESC", () => Put(41, "ESC"), 60));
        for (byte i = 0; i < 12; i++)
        {
            byte code = (byte)(58 + i);
            r1.Controls.Add(Mk($"F{i + 1}", () => Put(code, $"F{i + 1}"), 52));
        }
        r1.Controls.Add(Mk("←", () => Put(80, "←"), 46));
        Controls.Add(r1);

        // ряд 2: служебные + →. Ширины по замеру TextRenderer (+16), Margin 1 —
        // весь ряд влезает в каталог одной строкой (836 + 20 = 856 ≤ 870)
        var r2 = new RowPanel();
        foreach (var (label, code, w) in new (string, byte, int)[]
        {
            ("PrtScSysRq", 70, 109), ("ScrollLock", 71, 101), ("PauseBreak", 72, 112),
            ("Insert", 73, 69), ("Delete", 76, 75), ("Home", 74, 72),
            ("Page Up", 75, 90), ("Page Down", 78, 112), ("End", 77, 55),
            ("→", 79, 41),
        })
        {
            var b = Mk(label, () => Put(code, label), w);
            b.Margin = new Padding(1);
            r2.Controls.Add(b);
        }
        Controls.Add(r2);

        // ряд 3: Tab/CapsLock/Enter/пробел/Backspace/Menu + оставшиеся стрелки ↑↓
        var r3 = new RowPanel();
        r3.Controls.Add(Mk("Tab", () => Put(43, "Tab"), 70));
        r3.Controls.Add(Mk("CapsLock", () => Put(57, "Caps"), 97, 34, "Caps"));
        r3.Controls.Add(Mk("Enter", () => Put(40, "Enter"), 70));
        r3.Controls.Add(Mk("Space", () => Put(44, "Space"), 76));
        r3.Controls.Add(Mk("← Backspace", () => Put(42, "Bksp"), 126, 34, "Bksp"));
        r3.Controls.Add(Mk("▤", () => Put(101, "Menu"), 54, 34, "Menu"));
        r3.Controls.Add(Mk("↑", () => Put(82, "↑"), 46));
        r3.Controls.Add(Mk("↓", () => Put(81, "↓"), 46));
        Controls.Add(r3);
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
