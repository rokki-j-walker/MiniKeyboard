using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// Окно настроек (0.0.2): кнопка-шестерёнка в title bar слева от кнопок управления окном.
/// Вкладки: «Основная» (автозагрузка, поведение кнопок окна, горячая клавиша слоя)
/// и «Интерфейс» (тема, язык — из главного окна убраны). Смена темы/языка применяется мгновенно (события
/// ThemeService.Changed / LangService.Changed), окно живое, без «Применить».
/// </summary>
public sealed class SettingsForm : ThemedDialog
{
    private static SettingsForm? _open;   // одна копия: повторное открытие фокусирует текущую

    /// <summary>Handle главного окна (для перерегистрации глобальной горячей клавиши).</summary>
    private static IntPtr MainHandle()
    {
        foreach (Form f in Application.OpenForms)
            if (f is MainForm m) return m.Handle;
        return IntPtr.Zero;
    }

    // ---- вкладки ----
    private readonly Button[] _tabButtons = new Button[2];
    private readonly string[] _tabTitles = { "Main", "Interface" };
    private readonly Panel _tabs = new() { Dock = DockStyle.Top, Height = 44, Padding = new Padding(6, 5, 6, 0) };
    private readonly Panel _host = new() { Dock = DockStyle.Fill };
    private int _tabIndex = -1;

    // ---- вкладка «Основная» ----
    private readonly CheckBox _autostart = new()
    {
        AutoSize = true,
        Location = new Point(16, 16),
        Text = "",           // задаётся в ApplyLanguage
    };
    /// <summary>Под-галочка автозагрузки: свернуть в трей при загрузке с системой (блокируется без автозагрузки).</summary>
    private readonly CheckBox _trayAutostart = new()
    {
        AutoSize = true,
        Location = new Point(38, 46),
        Text = "",
    };
    /// <summary>Кнопка «Свернуть» в title bar → в трей.</summary>
    private readonly CheckBox _trayOnMin = new()
    {
        AutoSize = true,
        Location = new Point(16, 80),
        Text = "",
    };
    /// <summary>Кнопка «Закрыть» в title bar → в трей (выход — из меню иконки).</summary>
    private readonly CheckBox _trayOnClose = new()
    {
        AutoSize = true,
        Location = new Point(16, 112),
        Text = "",
    };
    /// <summary>Глобальная горячая клавиша переключения слоя (захват комбинации).</summary>
    private readonly Label _hotkeyCaption = new() { AutoSize = true, Location = new Point(16, 152), Text = "" };
    private readonly TextBox _hotkeyBox = new()
    {
        Location = new Point(16, 176),
        Size = new Size(220, 28),
        ReadOnly = true,   // только захват нажатием
    };

    // ---- вкладка «Интерфейс» ----
    private readonly Label _themeCaption = new() { AutoSize = true, Location = new Point(16, 20), Text = "" };
    private readonly ComboBox _themeCombo = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 200,
        Location = new Point(120, 16),
    };
    private readonly Label _langCaption = new() { AutoSize = true, Location = new Point(16, 56), Text = "" };
    private readonly ComboBox _langCombo = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 200,
        Location = new Point(120, 52),
    };
    /// <summary>Кнопка отдельного окна настроек оверлея раскладки (0.0.3).</summary>
    private readonly Button _overlayBtn = new()
    {
        Size = new Size(260, 38),
        Location = new Point(16, 96),
        FlatStyle = FlatStyle.Flat,
        TabStop = false,
    };

    /// <summary>Идентификаторы тем параллельно со строками в _themeCombo
    /// (owner-draw ThemeService рисует ToString() элемента — поэтому в комбо
    /// лежат переведённые названия, а не палитры).</summary>
    private readonly List<string> _themeIds = new();

    private bool _guard;   // не реагировать на события во время заполнения списков

    /// <summary>Показать окно настроек (модально к главному). Повторное открытие — фокус существующего.</summary>
    public static void Open(IWin32Window owner)
    {
        if (_open is { IsDisposed: false })
        {
            _open.Activate();
            return;
        }
        _open = new SettingsForm();
        _open.ShowDialog(owner);
        _open = null;
    }

    private SettingsForm() : base("Settings")
    {
        ClientSize = new Size(460, 380);
        MinimumSize = new Size(480, 410);
        MaximizeBox = false;
        MinimizeBox = false;

        ThemeService.StyleCombo(_themeCombo);
        ThemeService.StyleCombo(_langCombo);
        ThemeService.StyleFlat(_overlayBtn, ThemeService.KeyIdle);

        BuildTabs();
        BuildGeneralPage();
        BuildAppearancePage();

        // мгновенная реакция на смену темы/языка из самого окна настроек
        ThemeService.Changed += OnThemeChanged;
        LangService.Changed += OnLangChanged;
        FormClosed += (_, _) =>
        {
            ThemeService.Changed -= OnThemeChanged;
            LangService.Changed -= OnLangChanged;
        };

        ApplyLanguage();
        ShowTab(0);
        ApplyDialogTheme();
    }

    // ================= Вёрстка =================

    private void BuildTabs()
    {
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            int idx = i;
            var b = new Button
            {
                Size = new Size(140, 36),
                Location = new Point(6 + i * 146, 5),   // Panel — координаты сами
                TabStop = false,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
            };
            b.Click += (_, _) => ShowTab(idx);
            _tabButtons[i] = b;
            _tabs.Controls.Add(b);
        }
        Controls.Add(_host);
        Controls.Add(_tabs);
        // title bar — ПОСЛЕДНИМ в Controls: WinForms докирует с конца коллекции,
        // только так он займёт верх (как в MainForm). Иначе вкладки всплыли поверх.
        Controls.SetChildIndex(_titleBar, Controls.Count - 1);
    }

    private void BuildGeneralPage()
    {
        var page = new Panel { Dock = DockStyle.Fill };
        page.Controls.Add(_autostart);
        page.Controls.Add(_trayAutostart);
        page.Controls.Add(_trayOnMin);
        page.Controls.Add(_trayOnClose);
        page.Controls.Add(_hotkeyCaption);
        page.Controls.Add(_hotkeyBox);

        // захват горячей клавиши: нажатие в поле → строка "Ctrl+Alt+1"
        _hotkeyBox.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true;   // не вводить символ в поле
            if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
                return;                  // сами модификаторы — ждём основную клавишу
            string text = HotkeyService.FormatHotkey(e.Control, e.Alt, e.Shift, HotkeyService.IsWinDown(), e.KeyCode);
            _hotkeyBox.Text = text;
            SettingsService.LayerHotkey = text;
            SettingsService.Save();
            HotkeyService.Register(MainHandle()); // перерегистрировать глобально
        };
        _hotkeyBox.Leave += (_, _) =>
        {
            SettingsService.LayerHotkey = _hotkeyBox.Text.Trim();
            SettingsService.Save();
            HotkeyService.Register(MainHandle());
        };

        _autostart.CheckedChanged += (_, _) =>
        {
            if (_guard) return;
            SettingsService.Autostart = _autostart.Checked;
            SettingsService.Save();
            AutostartService.Refresh();          // переписать/удалить значение реестра
            UpdateTrayAutostartState();          // под-галочка: перекраска + доступность
        };
        _trayAutostart.CheckedChanged += (_, _) =>
        {
            if (_guard) return;
            if (!SettingsService.Autostart)
            {
                // заблокировано (автозагрузка выключена) — откатываем галку
                _guard = true;
                _trayAutostart.Checked = false;
                _guard = false;
                return;
            }
            SettingsService.TrayOnAutostart = _trayAutostart.Checked;
            SettingsService.Save();             // реестр не меняем: маркер --autostart постоянен
        };
        _trayOnMin.CheckedChanged += (_, _) =>
        {
            if (_guard) return;
            SettingsService.TrayOnMinimize = _trayOnMin.Checked;
            SettingsService.Save();
        };
        _trayOnClose.CheckedChanged += (_, _) =>
        {
            if (_guard) return;
            SettingsService.TrayOnClose = _trayOnClose.Checked;
            SettingsService.Save();
        };

        _host.Controls.Add(page);
    }

    private void BuildAppearancePage()
    {
        var page = new Panel { Dock = DockStyle.Fill };
        page.Controls.Add(_themeCaption);
        page.Controls.Add(_themeCombo);
        page.Controls.Add(_langCaption);
        page.Controls.Add(_langCombo);
        page.Controls.Add(_overlayBtn);

        _overlayBtn.Click += (_, _) => OverlaySettingsForm.Open(this);

        _themeCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_guard) return;
            if (_themeCombo.SelectedIndex >= 0 && _themeCombo.SelectedIndex < _themeIds.Count)
                ThemeService.Set(_themeIds[_themeCombo.SelectedIndex]);
        };
        _langCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_guard) return;
            if (_langCombo.SelectedItem is string s && s != LangService.Current)
                LangService.SetLanguage(s);
        };

        _host.Controls.Add(page);
    }

    private void ShowTab(int index)
    {
        if (index == _tabIndex) return;
        _tabIndex = index;
        foreach (Control c in _host.Controls) c.Visible = false;
        _host.Controls[index].Visible = true;
        StyleTabs();
    }

    /// <summary>
    /// Под-галочка автозагрузки: WinForms рисует disabled-текст системным серым
    /// (на тёмном фоне не виден) — поэтому блокируем логически: галочка активна,
    /// но откатывается; подпись тускло-светлая, чтобы читалось в обеих темах.
    /// </summary>
    private void UpdateTrayAutostartState()
    {
        bool locked = !SettingsService.Autostart;
        _trayAutostart.ForeColor = locked ? ThemeService.TextSecondary : ThemeService.Text;
        if (locked && _trayAutostart.Checked)
        {
            _guard = true;
            _trayAutostart.Checked = false;
            _guard = false;
        }
    }

    private void StyleTabs()
    {
        for (int i = 0; i < _tabButtons.Length; i++)
            ThemeService.StyleFlat(_tabButtons[i],
                i == _tabIndex ? ThemeService.KeySelected : ThemeService.MenuBg,
                i == _tabIndex ? ThemeService.KeySelectedText : ThemeService.Text,
                i == _tabIndex ? ThemeService.AccentHover : null);
    }

    // ================= События смены темы/языка =================

    private void OnThemeChanged()
    {
        ApplyDialogTheme();
        StyleTabs();
        ThemeService.StyleFlat(_overlayBtn, ThemeService.KeyIdle);
        ThemeService.ApplyComboTheme(_themeCombo);
        ThemeService.ApplyComboTheme(_langCombo);
        UpdateTrayAutostartState(); // перекрасить заблокированную под-галочку
    }

    private void OnLangChanged()
    {
        ApplyLanguage();
        StyleTabs();
    }

    // ================= Тексты =================

    private void ApplyLanguage()
    {
        _guard = true;

        // тексты кнопок-вкладок
        for (int i = 0; i < _tabButtons.Length; i++)
            _tabButtons[i].Text = LangService.T(_tabTitles[i]);

        _autostart.Text = LangService.T("Start with Windows");
        _trayAutostart.Text = LangService.T("Tray on autostart");
        _trayOnMin.Text = LangService.T("Minimize button to tray");
        _trayOnClose.Text = LangService.T("Close button to tray");
        _hotkeyCaption.Text = LangService.T("Layer hotkey");
        if (_hotkeyBox.Text != SettingsService.LayerHotkey)
            _hotkeyBox.Text = SettingsService.LayerHotkey;

        // состояние из настроек (guard=true — CheckedChanged не сработают)
        _autostart.Checked = SettingsService.Autostart;
        _trayAutostart.Checked = SettingsService.TrayOnAutostart;
        _trayOnMin.Checked = SettingsService.TrayOnMinimize;
        _trayOnClose.Checked = SettingsService.TrayOnClose;
        UpdateTrayAutostartState();

        _titleLabel.Text = LangService.T("Settings");
        Text = _titleLabel.Text;

        _themeCaption.Text = LangService.T("Theme");
        _langCaption.Text = LangService.T("Language");
        _overlayBtn.Text = $"{LangService.T("Layer overlay")}…";

        // список тем — переведённые названия + параллельный список Id
        // (owner-draw рисует ToString() элемента, Format не используется)
        _themeCombo.Items.Clear();
        _themeIds.Clear();
        foreach (var p in ThemeService.All)
        {
            _themeIds.Add(p.Id);
            _themeCombo.Items.Add(LangService.T(p.NameKey));
        }
        int sel = _themeIds.IndexOf(ThemeService.Current.Id);
        _themeCombo.SelectedIndex = sel >= 0 ? sel : 0;

        _langCombo.Items.Clear();
        foreach (var code in LangService.Available()) _langCombo.Items.Add(code);
        _langCombo.SelectedItem = LangService.Current;

        _guard = false;
    }
}
