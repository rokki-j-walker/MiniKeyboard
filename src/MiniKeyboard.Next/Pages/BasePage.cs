using MiniKeyboard.Next.Core;
using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next.Pages;

/// <summary>База страницы-каталога: ряды кнопок сверху вниз, тема, язык, подсветка.</summary>
public abstract class BasePage : FlowLayoutPanel
{
    protected readonly KeyState State;
    protected readonly Action Changed;

    /// <summary>Кнопки каталога и их метки для сопоставления с назначением (MK-53).</summary>
    private readonly List<(Button Button, string[] Ids)> _catalog = new();

    /// <summary>Метки текущего назначения (null — подсветка выключена).</summary>
    private HashSet<string>? _highlight;

    protected BasePage(KeyState state, Action changed)
    {
        State = state;
        Changed = changed;
        FlowDirection = FlowDirection.TopDown;   // ряды сверху вниз
        WrapContents = false;                    // без переноса рядов
        AutoScroll = true;
        Padding = new Padding(8);
    }

    /// <summary>
    /// Создать кнопку каталога с обработчиком действия.
    /// ids — метки, которые кнопка кладёт в назначение (по умолчанию — текст кнопки);
    /// по ним кнопка выделяется, когда эти метки есть в текущем назначении (MK-53).
    /// </summary>
    protected Button Mk(string text, Action onClick, int w = 90, int h = 34, params string[] ids)
    {
        var b = new Button
        {
            Text = text,
            Size = new Size(w, h),
            // Margin 2 вместо 3 — иначе ряды не влезают по ширине в панель каталога
            Margin = new Padding(2),
            FlatStyle = FlatStyle.Flat,
        };
        b.Click += (_, _) => onClick();
        _catalog.Add((b, ids.Length == 0 ? new[] { text } : ids));
        return b;
    }

    /// <summary>
    /// Выделить кнопки, все метки которых есть в назначении выбранной кнопки (MK-53).
    /// Пустой набор — снять выделение.
    /// </summary>
    public void Highlight(HashSet<string> parts)
    {
        _highlight = parts;
        PaintHighlight();
    }

    private void PaintHighlight()
    {
        foreach (var (b, ids) in _catalog)
        {
            bool on = _highlight is not null && ids.Length > 0 && Array.TrueForAll(ids, id => _highlight!.Contains(id));
            ThemeService.StyleFlat(b,
                on ? ThemeService.KeyAssigned : ThemeService.KeyIdle,
                on ? ThemeService.KeyAssignedText : null,
                on ? ThemeService.KeyAssignedHover : null); // MK-27: зелёный не гаснет на ховере
        }
    }

    /// <summary>Применить тему ко всем кнопкам страницы (рекурсивно — ряды внутри).</summary>
    public virtual void ApplyTheme()
    {
        ApplyThemeTo(this);
        PaintHighlight(); // тема сбрасывает цвета — вернуть подсветку
    }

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
