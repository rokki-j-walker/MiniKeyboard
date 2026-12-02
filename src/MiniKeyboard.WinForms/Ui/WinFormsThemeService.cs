using MiniKeyboard.Abstractions;

namespace MiniKeyboard.WinForms.Ui;

/// <summary>
/// WinForms-адаптер темы: подписывается на Core-<see cref="IThemeService.Changed"/>
/// и перекрашивает форму + шлёт событие <see cref="ThemeApplied"/> для owner-draw контролов
/// (те вызывают Invalidate()).
/// </summary>
public sealed class WinFormsThemeService
{
    /// <summary>Активный адаптер (создаётся до первых FlatButton).</summary>
    public static WinFormsThemeService? Current { get; set; }

    private readonly IThemeService _theme;

    /// <summary>Тема применена — owner-draw контролы должны перерисоваться.</summary>
    public event Action? ThemeApplied;

    /// <summary>Активная палитра (токен → hex) для текущей темы.</summary>
    public IReadOnlyDictionary<string, string> Palette =>
        _theme.IsLight ? ThemePalette.Light : ThemePalette.Dark;

    public WinFormsThemeService(IThemeService theme)
    {
        _theme = theme;
        _theme.Changed += () => ThemeApplied?.Invoke();
    }

    /// <summary>Цвет по токену (B.* → Color); в палитре hex уже с '#': #RRGGBB или #AARRGGBB.</summary>
    public Color Get(string token)
    {
        var hex = Palette.TryGetValue(token, out var h) ? h : "#FF000000";
        return ColorTranslator.FromHtml(hex);
    }

    public string Hex(string token) => Palette.TryGetValue(token, out var h) ? h : "#000000";

    /// <summary>Немедленно применить тему к окну (BackColor/ForeColor + событие).</summary>
    public void ApplyTo(Form form)
    {
        form.BackColor = Get("B.WindowBg");
        form.ForeColor = Get("B.Text");
        NotifyApplied();
    }

    /// <summary>Сообщить owner-draw контролов, что тема изменилась (событие извне не вызвать).</summary>
    public void NotifyApplied() => ThemeApplied?.Invoke();
}
