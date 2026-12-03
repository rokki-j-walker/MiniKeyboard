using MiniKeyboard.Next.Core;
using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next.Pages;

/// <summary>База страницы-каталога: ряды кнопок сверху вниз, тема, язык.</summary>
public abstract class BasePage : FlowLayoutPanel
{
    protected readonly KeyState State;
    protected readonly Action Changed;

    protected BasePage(KeyState state, Action changed)
    {
        State = state;
        Changed = changed;
        FlowDirection = FlowDirection.TopDown;   // ряды сверху вниз
        WrapContents = false;                    // без переноса рядов
        AutoScroll = true;
        Padding = new Padding(8);
    }

    /// <summary>Создать кнопку каталога с обработчиком действия.</summary>
    protected Button Mk(string text, Action onClick, int w = 90, int h = 34)
    {
        var b = new Button
        {
            Text = text,
            Size = new Size(w, h),
            Margin = new Padding(3),
            FlatStyle = FlatStyle.Flat,
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    /// <summary>Применить тему ко всем кнопкам страницы (рекурсивно — ряды внутри).</summary>
    public virtual void ApplyTheme() => ApplyThemeTo(this);

    private static void ApplyThemeTo(Control root)
    {
        root.BackColor = root is FlowLayoutPanel && root is not BasePage
            ? Color.Transparent
            : root is BasePage ? ThemeService.Surface : root.BackColor;
        foreach (Control c in root.Controls)
        {
            if (c is Button b) ThemeService.StyleFlat(b, ThemeService.KeyIdle);
            else if (c is FlowLayoutPanel) ApplyThemeTo(c);
            else c.ForeColor = ThemeService.Text;
        }
    }

    /// <summary>Перевести подписи страницы.</summary>
    public virtual void ApplyLanguage() { }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyTheme();
    }
}

/// <summary>Панель ряда кнопок (горизонтальный ряд с переносом).</summary>
public sealed class RowPanel : FlowLayoutPanel
{
    public RowPanel()
    {
        FlowDirection = FlowDirection.LeftToRight;
        WrapContents = true;
        AutoSize = true;
        Margin = new Padding(0, 0, 0, 4);
        BackColor = Color.Transparent;
    }
}
