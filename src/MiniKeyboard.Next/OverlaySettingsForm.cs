using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// Отдельное окно настроек оверлея раскладки (0.0.3) — открывается кнопкой
/// из настроек. Настройки живые (применяются и сохраняются мгновенно), состав
/// и поведение — как в MCCompanion: вкл/выкл, прозрачность, позиция (эскиз
/// экрана с9 точками + сдвиги), монитор, кнопка тестового показа.
/// </summary>
public sealed class OverlaySettingsForm : ThemedDialog
{
    private static OverlaySettingsForm? _open;   // одна копия: повторное открытие фокусирует текущее

    private readonly CheckBox _on;
    private readonly Label _opacityLabel;
    private readonly TrackBar _opacityTrack;
    private readonly Label _opacityValue;
    private readonly Label _anchorLabel;
    private readonly TrackBar _offYTrack;
    private readonly PositionPicker _picker;
    private readonly TrackBar _offXTrack;
    private readonly Label _offXLabel;
    private readonly NumericUpDown _offX;
    private readonly NumericUpDown _offY;
    private readonly Label _pxLabel;
    private readonly Label _monitorLabel;
    private readonly ComboBox _monitorCombo;
    private readonly Button _testBtn;
    private readonly Button _doneBtn;

    private readonly Control[] _dependent;   // контролы, живущие с галкой вкл/выкл
    private bool _loading;                   // не реагировать на события при заполнении
    private LayerOverlayForm? _testOverlay;  // живёт до закрытия окна (скрывается по таймеру)
    private Screen[] _screens = Array.Empty<Screen>();   // параллельно items комбо (индекс0 = авто)

    /// <summary>Показать окно настроек оверлея (модально к настройкам).</summary>
    public static void Open(IWin32Window owner)
    {
        if (_open is { IsDisposed: false })
        {
            _open.Activate();
            return;
        }
        _open = new OverlaySettingsForm();
        _open.ShowDialog(owner);
        _open = null;
    }

    private OverlaySettingsForm() : base("Layer overlay")
    {
        ClientSize = new Size(500, 664);
        MinimumSize = new Size(520, 700);
        MaximizeBox = false;
        MinimizeBox = false;

        _on = new CheckBox
        {
            AutoSize = true,
            Location = new Point(16, 66),
            Text = "",   // задаётся в ApplyLanguage
        };

        _opacityLabel = new Label
        {
            Location = new Point(16, 100),
            Size = new Size(130, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _opacityTrack = new TrackBar
        {
            Location = new Point(150, 96),
            Size = new Size(240, 56),   // нативный минимум толщины TrackBar (~56 по DPI)
            Minimum = 10,
            Maximum = 95,
            TickFrequency = 10,
            LargeChange = 10,
            SmallChange = 5,
        };
        _opacityValue = new Label
        {
            Location = new Point(396, 100),
            Size = new Size(60, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _anchorLabel = new Label
        {
            Location = new Point(16, 158),
            Size = new Size(440, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _offYTrack = new TrackBar
        {
            // вертикальный: вверх = оверлей вверх (Value = -OffY: у вертикального
            // ползунка минимум снизу, а положительный OffY — это вниз)
            Location = new Point(16, 186),
            Size = new Size(56, 214),
            Orientation = Orientation.Vertical,
            Minimum = -500,
            Maximum = 500,
            TickFrequency = 100,
            LargeChange = 50,
            SmallChange = 10,
        };

        _picker = new PositionPicker
        {
            Location = new Point(80, 186),
            Size = new Size(380, 214),
        };

        _offXTrack = new TrackBar
        {
            Location = new Point(80, 406),
            Size = new Size(380, 56),
            Minimum = -500,
            Maximum = 500,
            TickFrequency = 100,
            LargeChange = 50,
            SmallChange = 10,
        };

        _offXLabel = new Label
        {
            Location = new Point(16, 470),
            Size = new Size(110, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _offX = new NumericUpDown
        {
            Location = new Point(126, 468),
            Size = new Size(70, 24),
            Minimum = -500,
            Maximum = 500,
        };
        _offY = new NumericUpDown
        {
            Location = new Point(204, 468),
            Size = new Size(70, 24),
            Minimum = -500,
            Maximum = 500,
        };
        _pxLabel = new Label
        {
            Location = new Point(280, 470),
            Size = new Size(40, 23),
            Text = "px",
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _monitorLabel = new Label
        {
            Location = new Point(16, 508),
            Size = new Size(90, 23),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _monitorCombo = new ComboBox
        {
            Location = new Point(110, 506),
            Size = new Size(350, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
        };

        _testBtn = new Button
        {
            Location = new Point(16, 548),
            Size = new Size(300, 36),
            FlatStyle = FlatStyle.Flat,
            TabStop = false,
        };

        _doneBtn = new Button
        {
            Location = new Point(500 - 16 - 96, 606),
            Size = new Size(96, 38),
            FlatStyle = FlatStyle.Flat,
            TabStop = false,
            DialogResult = DialogResult.OK,
        };

        _dependent = new Control[]
        {
            _opacityLabel, _opacityTrack, _opacityValue, _anchorLabel,
            _offYTrack, _picker, _offXTrack, _offXLabel, _offX, _offY, _pxLabel,
            _monitorLabel, _monitorCombo, _testBtn,
        };

        foreach (Control c in new Control[] { _on, _opacityLabel, _opacityTrack, _opacityValue,
            _anchorLabel, _offYTrack, _picker, _offXTrack, _offXLabel, _offX, _offY, _pxLabel,
            _monitorLabel, _monitorCombo, _testBtn, _doneBtn })
            Controls.Add(c);

        BuildMonitorList();
        WireEvents();
        LoadFromSettings();

        ThemeService.StyleFlat(_testBtn, ThemeService.KeyIdle);
        ThemeService.StyleFlat(_doneBtn, ThemeService.Accent, ThemeService.OnAccent);
        ThemeService.StyleCombo(_monitorCombo);
        ApplyDialogTheme();
        ApplyLanguage();

        FormClosed += (_, _) =>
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

        _opacityTrack.Scroll += (_, _) =>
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

        _offXTrack.Scroll += (_, _) =>
        {
            if (_loading) return;
            SettingsService.OverlayOffX = _offXTrack.Value;
            _picker.OffX = _offXTrack.Value;
            if ((int)_offX.Value != _offXTrack.Value) _offX.Value = _offXTrack.Value;
            SettingsService.Save();
        };
        _offYTrack.Scroll += (_, _) =>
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

    /// <summary>
    /// Показать тестовый оверлей текущими настройками. Два показа подряд
    /// (через350мс) — видна анимация смены: свайп при одинаковом размере.
    /// </summary>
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

    /// <summary>Оверлей выключен — остальные настройки недоступны.</summary>
    private void UpdateEnabled()
    {
        foreach (Control c in _dependent) c.Enabled = _on.Checked;
    }

    private void ApplyLanguage()
    {
        _loading = true;
        _on.Text = LangService.T("Show layer overlay");
        _opacityLabel.Text = LangService.T("Opacity:");
        _anchorLabel.Text = LangService.T("Position (click on screen):");
        _offXLabel.Text = LangService.T("Offset X / Y:");
        _monitorLabel.Text = LangService.T("Monitor:");
        _testBtn.Text = LangService.T("Show test overlay");
        _doneBtn.Text = LangService.T("Done");
        if (_monitorCombo.Items.Count > 0)
            _monitorCombo.Items[0] = LangService.T("Under the cursor");
        _loading = false;
    }
}
