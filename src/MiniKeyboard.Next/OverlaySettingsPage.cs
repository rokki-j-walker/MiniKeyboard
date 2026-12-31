using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// Страница настроек оверлея раскладки (0.0.3a) — вкладка «Оверлей» в окне
/// настроек. Состав и поведение — как в MCCompanion: вкл/выкл, анимации,
/// прозрачность, позиция (эскиз экрана с9 точками + сдвиги), монитор,
/// кнопка тестового показа. Настройки живые (применяются и сохраняются
/// мгновенно), хранятся в settings.json.
/// </summary>
public sealed class OverlaySettingsPage : UserControl
{
    private readonly CheckBox _on;
    private readonly CheckBox _animateCheck;   // вкл/выкл анимации смены слоя
    private readonly CheckBox _smoothCheck;    // «плавные» —60 кадров
    private readonly Label _opacityLabel;
    private readonly ThemeTrackBar _opacityTrack;
    private readonly Label _opacityValue;
    private readonly Label _anchorLabel;
    private readonly ThemeTrackBar _offYTrack;
    private readonly PositionPicker _picker;
    private readonly ThemeTrackBar _offXTrack;
    private readonly Label _offXLabel;
    private readonly NumericUpDown _offX;
    private readonly NumericUpDown _offY;
    private readonly Label _pxLabel;
    private readonly Label _monitorLabel;
    private readonly ComboBox _monitorCombo;
    private readonly Button _testBtn;

    private readonly Control[] _dependent;   // контролы, живущие с галкой вкл/выкл
    private bool _loading;                   // не реагировать на события при заполнении
    private LayerOverlayForm? _testOverlay;  // живёт до закрытия окна настроек
    private Screen[] _screens = Array.Empty<Screen>();   // параллельно items комбо (индекс0 = авто)

    public OverlaySettingsPage()
    {
        Size = new Size(500, 600);
        BackColor = Color.Transparent;

        _on = new CheckBox
        {
            AutoSize = true,
            Location = new Point(16, 8),
            Text = "",   // задаётся в ApplyLanguage
        };

        _animateCheck = new CheckBox
        {
            AutoSize = true,
            Location = new Point(16, 38),
            Text = "",
        };
        _smoothCheck = new CheckBox
        {
            AutoSize = true,
            Location = new Point(16, 68),
            Text = "",
        };

        _opacityLabel = new Label
        {
            Location = new Point(16, 102),
            Size = new Size(130, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _opacityTrack = new ThemeTrackBar
        {
            Location = new Point(150, 98),
            Size = new Size(240, 56),
            Minimum = 10,
            Maximum = 95,
        };
        _opacityValue = new Label
        {
            Location = new Point(396, 102),
            Size = new Size(60, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _anchorLabel = new Label
        {
            Location = new Point(16, 160),
            Size = new Size(440, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _offYTrack = new ThemeTrackBar
        {
            // вертикальный: вверх = оверлей вверх (Value = -OffY: у вертикального
            // ползунка минимум снизу, а положительный OffY — это вниз)
            Location = new Point(16, 188),
            Size = new Size(56, 214),
            Orientation = Orientation.Vertical,
            Minimum = -500,
            Maximum = 500,
        };

        _picker = new PositionPicker
        {
            Location = new Point(80, 188),
            Size = new Size(380, 214),
        };

        _offXTrack = new ThemeTrackBar
        {
            Location = new Point(80, 408),
            Size = new Size(380, 56),
            Minimum = -500,
            Maximum = 500,
        };

        _offXLabel = new Label
        {
            Location = new Point(16, 472),
            Size = new Size(110, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _offX = new NumericUpDown
        {
            Location = new Point(126, 470),
            Size = new Size(70, 24),
            Minimum = -500,
            Maximum = 500,
        };
        _offY = new NumericUpDown
        {
            Location = new Point(204, 470),
            Size = new Size(70, 24),
            Minimum = -500,
            Maximum = 500,
        };
        _pxLabel = new Label
        {
            Location = new Point(280, 472),
            Size = new Size(40, 23),
            Text = "px",
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _monitorLabel = new Label
        {
            Location = new Point(16, 510),
            Size = new Size(90, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _monitorCombo = new ComboBox
        {
            Location = new Point(110, 508),
            Size = new Size(350, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
        };

        _testBtn = new Button
        {
            Location = new Point(16, 550),
            Size = new Size(300, 36),
            FlatStyle = FlatStyle.Flat,
            TabStop = false,
        };

        _dependent = new Control[]
        {
            _opacityLabel, _opacityTrack, _opacityValue, _anchorLabel,
            _offYTrack, _picker, _offXTrack, _offXLabel, _offX, _offY, _pxLabel,
            _monitorLabel, _monitorCombo, _testBtn,
        };

        foreach (Control c in new Control[] { _on, _animateCheck, _smoothCheck, _opacityLabel, _opacityTrack, _opacityValue,
            _anchorLabel, _offYTrack, _picker, _offXTrack, _offXLabel, _offX, _offY, _pxLabel,
            _monitorLabel, _monitorCombo, _testBtn })
            Controls.Add(c);

        BuildMonitorList();
        WireEvents();
        LoadFromSettings();
        ApplyTheme();
        ApplyLanguage();

        Disposed += (_, _) =>
        {
            _testOverlay?.Dispose();
            _testOverlay = null;
        };
    }

    // ================= Список мониторов =================

    private Screen[] FindMonitors() => Screen.AllScreens;

    private void BuildMonitorList()
    {
        _screens = FindMonitors();
        _monitorCombo.Items.Clear();
        _monitorCombo.Items.Add("");   // индекс0 = автоматически (под курсором)
        foreach (var s in _screens)
            _monitorCombo.Items.Add(s.DeviceName);
    }

    private Screen? FindMonitor(string deviceName)
    {
        foreach (var s in FindMonitors())
            if (string.Equals(s.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase))
                return s;
        return null;
    }

    // ================= События (живые настройки) =================

    private void WireEvents()
    {
        _on.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            SettingsService.LayerOverlayOn = _on.Checked;
            SettingsService.Save();
            UpdateEnabled();
        };

        _animateCheck.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            SettingsService.OverlayAnimate = _animateCheck.Checked;
            SettingsService.Save();
            UpdateEnabled();
        };
        _smoothCheck.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            SettingsService.OverlaySmooth = _smoothCheck.Checked;
            SettingsService.Save();
        };

        _opacityTrack.Scroll += () =>
        {
            if (_loading) return;
            SettingsService.OverlayOpacity = _opacityTrack.Value;
            _opacityValue.Text = $"{_opacityTrack.Value}%";
            SettingsService.Save();
        };

        _picker.AnchorPicked += anchor =>
        {
            if (_loading) return;
            SettingsService.OverlayAnchor = anchor;
            SettingsService.Save();
        };

        _offXTrack.Scroll += () =>
        {
            if (_loading) return;
            SettingsService.OverlayOffX = _offXTrack.Value;
            _picker.OffX = _offXTrack.Value;
            if ((int)_offX.Value != _offXTrack.Value) _offX.Value = _offXTrack.Value;
            SettingsService.Save();
        };
        _offYTrack.Scroll += () =>
        {
            if (_loading) return;
            SettingsService.OverlayOffY = -_offYTrack.Value;   // вверх по ползунку = отрицательный OffY
            _picker.OffY = -_offYTrack.Value;
            if ((int)_offY.Value != -_offYTrack.Value) _offY.Value = -_offYTrack.Value;
            SettingsService.Save();
        };
        _offX.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            SettingsService.OverlayOffX = (int)_offX.Value;
            _picker.OffX = (int)_offX.Value;
            if (_offXTrack.Value != (int)_offX.Value) _offXTrack.Value = (int)_offX.Value;
            SettingsService.Save();
        };
        _offY.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            SettingsService.OverlayOffY = (int)_offY.Value;
            _picker.OffY = (int)_offY.Value;
            if (_offYTrack.Value != -(int)_offY.Value) _offYTrack.Value = -(int)_offY.Value;
            SettingsService.Save();
        };

        _monitorCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_loading) return;
            int i = _monitorCombo.SelectedIndex;
            string name = i <= 0 || i > _screens.Length ? "" : _screens[i - 1].DeviceName;
            SettingsService.OverlayMonitor = name;
            _picker.TargetScreen = FindMonitor(name);
            SettingsService.Save();
        };

        _testBtn.Click += (_, _) => ShowTest();
    }

    /// <summary>Показать тестовый оверлей текущими настройками. Два показа подряд — видна анимация.</summary>
    private void ShowTest()
    {
        _testOverlay ??= new LayerOverlayForm();
        ShowTestState(2);
        var t = new System.Windows.Forms.Timer { Interval = 350 };
        t.Tick += (_, _) =>
        {
            t.Stop();
            t.Dispose();
            if (_testOverlay is { IsDisposed: false }) ShowTestState(3);
        };
        t.Start();
    }

    /// <summary>Одно состояние теста (тексты одни и те же — размер не меняется, идёт свайп).</summary>
    private void ShowTestState(int layer)
    {
        _testOverlay!.ShowLayer(
            layer,
            new (string, OverlayGlyph)[]
            {
                (LangService.T("Prev"), OverlayGlyph.Key),
                (LangService.T("Play/Pause"), OverlayGlyph.Key),
                (LangService.T("Next"), OverlayGlyph.Key),
            },
            new (string, OverlayGlyph)[]
            {
                (LangService.T("Volume-"), OverlayGlyph.TurnLeft),
                (LangService.T("Mute"), OverlayGlyph.Press),
                (LangService.T("Volume+"), OverlayGlyph.TurnRight),
                (LangService.T("Prev"), OverlayGlyph.Press),
                (LangService.T("Play/Pause"), OverlayGlyph.TurnRight),
            },
            SettingsService.OverlayOpacity,
            SettingsService.OverlayAnimate,
            SettingsService.OverlaySmooth,
            SettingsService.OverlayAnchor,
            SettingsService.OverlayOffX,
            SettingsService.OverlayOffY,
            FindMonitor(SettingsService.OverlayMonitor));
    }

    // ================= Загрузка/применение =================

    private void LoadFromSettings()
    {
        _loading = true;
        _on.Checked = SettingsService.LayerOverlayOn;
        _animateCheck.Checked = SettingsService.OverlayAnimate;
        _smoothCheck.Checked = SettingsService.OverlaySmooth;
        _opacityTrack.Value = Math.Clamp(SettingsService.OverlayOpacity, 10, 95);
        _opacityValue.Text = $"{_opacityTrack.Value}%";
        _picker.Anchor = Math.Clamp(SettingsService.OverlayAnchor, 0, 8);
        _picker.OffX = Math.Clamp(SettingsService.OverlayOffX, -500, 500);
        _picker.OffY = Math.Clamp(SettingsService.OverlayOffY, -500, 500);
        _offX.Value = Math.Clamp(SettingsService.OverlayOffX, -500, 500);
        _offY.Value = Math.Clamp(SettingsService.OverlayOffY, -500, 500);
        _offXTrack.Value = Math.Clamp(SettingsService.OverlayOffX, -500, 500);
        _offYTrack.Value = Math.Clamp(-SettingsService.OverlayOffY, -500, 500);

        int idx = -1;
        for (int i = 0; i < _screens.Length; i++)
            if (string.Equals(_screens[i].DeviceName, SettingsService.OverlayMonitor, StringComparison.OrdinalIgnoreCase))
                idx = i + 1;
        _monitorCombo.SelectedIndex = idx >= 0 ? idx : 0;
        _picker.TargetScreen = FindMonitor(SettingsService.OverlayMonitor);

        _loading = false;
        UpdateEnabled();
    }

    /// <summary>Оверлей выключен — остальные настройки недоступны; анимации выключены — «плавные» недоступны.</summary>
    private void UpdateEnabled()
    {
        foreach (Control c in _dependent) c.Enabled = _on.Checked;
        _smoothCheck.Enabled = _on.Checked && _animateCheck.Checked;
    }

    /// <summary>Перекрасить элементы в цвета текущей темы (вызывается из окна настроек).</summary>
    public void ApplyTheme()
    {
        ThemeService.StyleFlat(_testBtn, ThemeService.KeyIdle);
        ThemeService.StyleCombo(_monitorCombo);

        // фон полосок — в цвет окна темы (иначе системный светлый)
        foreach (var t in new[] { _opacityTrack, _offXTrack, _offYTrack })
            t.BackColor = ThemeService.WindowBg;

        // числовые поля — в цвета ввода текущей темы
        foreach (var n in new[] { _offX, _offY })
        {
            n.BackColor = ThemeService.InputBg;
            n.ForeColor = ThemeService.Text;
        }

        // эскиз позиции — цвета текущей темы (в светлой — светлый, в тёмной — тёмный)
        _picker.ScreenBack = ThemeService.WindowBg;
        _picker.ScreenBorder = ThemeService.Outline;
        _picker.ZoneBack = ThemeService.KeyIdle;
        _picker.Accent = ThemeService.Accent;
        _picker.BackColor = ThemeService.WindowBg;
        _picker.Invalidate();
    }

    /// <summary>Обновить подписи (вызывается при смене языка).</summary>
    public void ApplyLanguage()
    {
        _loading = true;
        _on.Text = LangService.T("Show layer overlay");
        _animateCheck.Text = LangService.T("Animate layer changes");
        _smoothCheck.Text = LangService.T("Smooth animations (60 frames)");
        _opacityLabel.Text = LangService.T("Opacity:");
        _anchorLabel.Text = LangService.T("Position (click on screen):");
        _offXLabel.Text = LangService.T("Offset X / Y:");
        _monitorLabel.Text = LangService.T("Monitor:");
        _testBtn.Text = LangService.T("Show test overlay");
        if (_monitorCombo.Items.Count > 0)
            _monitorCombo.Items[0] = LangService.T("Under the cursor");
        _loading = false;
    }
}
