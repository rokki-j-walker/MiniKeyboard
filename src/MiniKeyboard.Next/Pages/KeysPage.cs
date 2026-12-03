using MiniKeyboard.Next.Core;

namespace MiniKeyboard.Next.Pages;

/// <summary>
/// Страница KEY — базовые клавиши. Коды = HID usage IDs (аналог BasicKeys оригинала:
/// A=4, B=5… Z=29, 1=30…0=39, Enter=40, Esc=41 … F1=58…F12=69 и т.д.).
/// Модификаторы (Ctrl/Shift/Alt/Win) убраны — они в постоянном блоке снизу (MK-53).
/// </summary>
public sealed class KeysPage : BasePage
{
    public KeysPage(KeyState state, Action changed) : base(state, changed)
    {
        // ряд 1: ESC, F1–F12, ← (стрелка влево — как в оригинале, Backspace в ряду 7)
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

        // ряд 3: цифры с символами + ↑ (как в оригинале)
        var r3 = new RowPanel();
        string[] numLabels = { "~ 、", "! 1", "@ 2", "# 3", "$ 4", "% 5", "^ 6", "＆ 7", "* 8", "( 9", ") 0", "￣－", "＋=" };
        byte[] numCodes = { 53, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 45, 46 };
        for (int i = 0; i < numLabels.Length; i++)
        {
            int idx = i;
            r3.Controls.Add(Mk(numLabels[i], () => Put(numCodes[idx], numLabels[idx]), 54));
        }
        r3.Controls.Add(Mk("↑", () => Put(82, "↑"), 46));
        Controls.Add(r3);

        // ряд 4-5: буквы (в конце ряда 4 — ↓, как в оригинале)
        var r4 = new RowPanel();
        for (char ch = 'A'; ch <= 'M'; ch++)
        {
            char c = ch;
            r4.Controls.Add(Mk(c.ToString(), () => Put((byte)(4 + c - 'A'), c.ToString()), 54));
        }
        r4.Controls.Add(Mk("↓", () => Put(81, "↓"), 46));
        Controls.Add(r4);

        var r5 = new RowPanel();
        for (char ch = 'N'; ch <= 'Z'; ch++)
        {
            char c = ch;
            r5.Controls.Add(Mk(c.ToString(), () => Put((byte)(4 + c - 'A'), c.ToString()), 54));
        }
        r5.Controls.Add(Mk("▤", () => Put(101, "Menu"), 54, 34, "Menu"));
        Controls.Add(r5);

        // ряд 6: таб/капс/нтер и знаки — коды сверены с BasicKeys оригинала
        var r6 = new RowPanel();
        r6.Controls.Add(Mk("Tab", () => Put(43, "Tab"), 70));
        r6.Controls.Add(Mk("CapsLock", () => Put(57, "Caps"), 97, 34, "Caps"));
        r6.Controls.Add(Mk("Enter", () => Put(40, "Enter"), 70));
        foreach (var (label, code) in new (string, byte)[]
        {
            ("{ [", 47), ("} ]", 48), ("| \\", 49), ("： ；", 51), ("＂ ＇", 52),
            ("＜ ，", 54), ("＞ .", 55), ("?  /", 56),
        })
            r6.Controls.Add(Mk(label, () => Put(code, label), 62));
        Controls.Add(r6);

        // ряд 7: пробел, Backspace, арифметика (Ctrl/Shift/Alt/Win убраны — MK-53)
        var r7 = new RowPanel();
        r7.Controls.Add(Mk("Space", () => Put(44, "Space"), 76));
        r7.Controls.Add(Mk("← Backspace", () => Put(42, "Bksp"), 126, 34, "Bksp"));
        r7.Controls.Add(Mk("＋", () => Put(87, "+"), 54, 34, "+"));
        r7.Controls.Add(Mk("－", () => Put(86, "-"), 54, 34, "-"));
        r7.Controls.Add(Mk("×", () => Put(85, "*"), 54, 34, "*"));
        r7.Controls.Add(Mk("÷", () => Put(84, "/"), 54, 34, "/"));
        Controls.Add(r7);

        // ряд 8: NumLock и цифровой блок
        var r8 = new RowPanel();
        r8.Controls.Add(Mk("NumLock", () => Put(83, "Num"), 97, 34, "Num"));
        for (byte n = 1; n <= 9; n++)
        {
            byte num = n;
            r8.Controls.Add(Mk(num.ToString(), () => Put((byte)(88 + num), num.ToString()), 50));
        }
        r8.Controls.Add(Mk("0", () => Put(98, "0"), 50));
        r8.Controls.Add(Mk("·", () => Put(99, "."), 50, 34, "."));
        Controls.Add(r8);
    }

    private void Put(byte code, string label)
    {
        State.AddKey(code, label);
        Changed();
    }

    public override void ApplyLanguage() { } // подписи символьные — не переводятся
}
