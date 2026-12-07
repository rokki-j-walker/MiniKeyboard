using System.Runtime.InteropServices;
using MiniKeyboard.Next.Core;
using MiniKeyboard.Next.Pages;
using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// Главное окно (MK-53, раскладка по картинке заказчика):
/// шапка — список устройств + статус слева, предустановки/тема/язык справа;
/// слева — блок KEY1–16 и крутилки K1–K3 (на кнопках видно назначенное действие);
/// справа — вкладки команд + каталог; подвал — Layer1–3 слева, Download/Cancel справа.
/// Клик по слою сразу пишется на устройство (окно с прогрессбаром).
/// </summary>
public class MainForm : Form
{
    private readonly KeyState _state = new();
    private readonly HidService _hid = new();

    // ================= Шапка =================
    private readonly ComboBox _deviceCombo = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 170,
        Location = new Point(96, 14),
    };
    private readonly Label _stateLabel = new() { Size = new Size(220, 26), Location = new Point(194, 15), TextAlign = ContentAlignment.MiddleCenter };

    private readonly Label _presetCaption = new() { AutoSize = true, Text = "Presets", Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly ComboBox _presetCombo = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 170,
        Anchor = AnchorStyles.Top | AnchorStyles.Right,
    };
    private readonly Button _presetSave = new() { Width = 44, Height = 28, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly Button _presetCreate = new() { Width = 44, Height = 28, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly Button _presetDelete = new() { Width = 44, Height = 28, Anchor = AnchorStyles.Top | AnchorStyles.Right };

    /// <summary>Подсказки для кнопок-иконок (MK-53).</summary>
    private readonly ToolTip _tip = new();

    /// <summary>Есть изменения назначений, не сохранённые в пресет (MK-67).</summary>
    private bool _assignmentsDirty;

    private readonly ComboBox _themeCombo = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 120,
        Anchor = AnchorStyles.Top | AnchorStyles.Right,
    };
    private readonly ComboBox _langCombo = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 90,
        Anchor = AnchorStyles.Top | AnchorStyles.Right,
    };

    // ================= Кастомный title bar (MK-53: тема/язык в заголовке окна) =================
    // высота 36 вместо32: комбо темы/языка (естественная высота 30 под шрифт 9.75)
    // не влезали в 32 и обрезались снизу (MK-63); Height комбо не держится —
    // ComboBox DropDownList сбрасывает высоту под шрифт при наследовании.
    private readonly Panel _titleBar = new() { Dock = DockStyle.Top, Height = 36 };
    private readonly PictureBox _titleIcon = new() { Size = new Size(16, 16), Location = new Point(8, 10) };
    private readonly Label _titleLabel = new() { AutoSize = true, Location = new Point(30, 9), Text = "MINI KeyBoard" };
    private readonly Button _btnMin = new() { Size = new Size(46, 36), FlatStyle = FlatStyle.Flat, TabStop = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly Button _btnMax = new() { Size = new Size(46, 36), FlatStyle = FlatStyle.Flat, TabStop = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly Button _btnClose = new() { Size = new Size(46, 36), FlatStyle = FlatStyle.Flat, TabStop = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };

    // ================= Левая колонка =================
    // высоты под полную подпись действия на кнопке (MK-55: команда видна всегда);
    // KEY1–12 =3 ряда (MK-60: KEY13–16 убраны — слотов нет)
    private readonly GroupBox _grpKeys = new() { Text = "KEY", Size = new Size(326, 238), Location = new Point(10, 8) };
    // по рамке-группе на энкодер: «один энкодер — три действия» (MK-53, заказчик)
    private readonly GroupBox[] _grpEnc = new GroupBox[3];    // K1, K2, K3
    private readonly Button[] _keyButtons = new Button[12];   // KEY1..KEY12 (слотов больше нет — MK-60)
    private readonly Button[] _encButtons = new Button[9];    // K1..K3 × Left/Centre/Right
    private static readonly string[] Sides = { "Left", "Centre", "Right" };

    // ================= Правая часть: вкладки + каталог =================
    // Вкладка LED УДАЛЕНА (MK-64): подсветка живёт в кнопках Layer1–3 подвала.
    // «Клавиши» = цифры+буквы(QWERTY)+знаки в одной вкладке (MK-62),
    // NumLock переехал в «Служебные» (MK-62)
    private readonly string[] _pageTitles = { "Keys", "SystemKeys", "Multimedia", "Mouse" };
    private readonly Button[] _tabButtons = new Button[4];
    private readonly Panel _tabs = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6, 5, 6, 0) };
    private readonly Panel _pageHost = new() { Dock = DockStyle.Fill };
    private BasePage? _page;
    private int _tabIndex = -1;
    /// <summary>Кэш страниц каталога: не пересоздаём при переключении вкладок (MK-54, п.4).</summary>
    private readonly Dictionary<int, BasePage> _pageCache = new();

    // ================= Постоянный блок модификаторов (MK-53) =================
    private FunPage? _mods;

    // ================= Подвал =================
    private readonly Button[] _layerButtons = new Button[3];
    private int _currentLayer = 1;
    private readonly Button _download = new();
    private readonly Button _cancel = new();
    private readonly Label _flashLabel = new() { AutoSize = true, Visible = false, Anchor = AnchorStyles.Left | AnchorStyles.Bottom };

    // ================= Прочее =================
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 1000 };
    private int _flashTicks;
    private readonly List<string> _devicePaths = new();
    private bool _comboGuard; // не реагировать на события во время заполнения списков

    /// <summary>Общий мелкий шрифт кнопок KEY/K:25 кнопок не плодят GDI-шрифты (MK-54).</summary>
    private static readonly Font KeyFont = new("Segoe UI", 8.25f);

    public MainForm()
    {
        Text = "MINI KeyBoard";
        // кастомный title bar: тема/язык в заголовке окна (MK-53)
        FormBorderStyle = FormBorderStyle.None;
        // высота под постоянный блок модификаторов снизу (MK-53/63):
        // 770 − titlebar 36 − шапка 52 − подвал 58 = 624 на сплит;
        // справа: вкладки 40 + модификаторы 56 → каталогу 528
        ClientSize = new Size(1240, 770);
        MinimumSize = new Size(1100, 620);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.75f);

        BuildUi();
        ApplyTheme();
        ApplyLanguage();

        LangService.Changed += () => { ApplyLanguage(); RefreshPage(); };
        ThemeService.Changed += ApplyTheme;
        _poll.Tick += (_, _) => PollDevice();
        _poll.Start();
        Load += (_, _) => ConnectDevice();
        FormClosing += (_, e) =>
        {
            // MK-67: при закрытии с несохранёнными назначениями — предложить
            // сохранить их пресетом (данные о прошивках не теряются)
            if (_assignmentsDirty && HasAnyAssignment())
            {
                var res = ConfirmForm.Ask(this,
                    LangService.T("Unsaved assignments. Save them as a preset?"),
                    LangService.T("Presets"));
                if (res == DialogResult.Cancel) { e.Cancel = true; return; }
                if (res == DialogResult.Yes)
                {
                    string? name = InputForm.Ask(this, LangService.T("Presets"), LangService.T("Preset name"));
                    if (string.IsNullOrEmpty(name)) { e.Cancel = true; return; } // передумал — не закрываем
                    SavePreset(name);
                }
            }
            _poll.Stop();
            _hid.Dispose();
        };
    }

    /// <summary>Есть ли хоть одно непустое назначение (для вопроса при закрытии, MK-67).</summary>
    private bool HasAnyAssignment()
    {
        foreach (var kv in _state.SnapshotAll())
            if (kv.Value.Buff[KeyState.IxType] != 0)
                return true;
        return false;
    }

    // ================= Вёрстка =================

    private void BuildUi()
    {
        // ---- ComboBox: owner-draw в цветах темы (MK-53: нативный рендер игнорирует BackColor) ----
        foreach (var cb in new[] { _deviceCombo, _presetCombo, _themeCombo, _langCombo })
            ThemeService.StyleCombo(cb);

        // ---- кастомный title bar (MK-53: тема/язык слева от кнопок окна) ----
        // Size ДО добавления детей: Anchor-правки считаются от текущей ширины панели
        _titleBar.Size = new Size(ClientSize.Width, 36);
        _titleIcon.Image = Icon?.ToBitmap();
        _titleLabel.ForeColor = ThemeService.Text;
        _titleLabel.Text = Text;
        BuildTitleButtons();

        int tb = ClientSize.Width;
        _btnClose.Location = new Point(tb - _btnClose.Width, 0);
        tb -= _btnClose.Width;
        _btnMax.Location = new Point(tb - _btnMax.Width, 0);
        tb -= _btnMax.Width;
        _btnMin.Location = new Point(tb - _btnMin.Width, 0);
        tb -= _btnMin.Width + 10;
        _langCombo.Location = new Point(tb - _langCombo.Width, 3); // по центру title bar 36 (комбо 30)
        tb -= _langCombo.Width + 8;
        _themeCombo.Location = new Point(tb - _themeCombo.Width, 3);

        _themeCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_comboGuard) return;
            ThemeService.Set(_themeCombo.SelectedIndex == 0 ? ThemeService.Kind.Light : ThemeService.Kind.Dark);
        };
        _langCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_comboGuard) return;
            if (_langCombo.SelectedItem is string s && s != LangService.Current) LangService.SetLanguage(s);
        };
        _titleBar.Controls.AddRange(new Control[]
        {
            _titleIcon, _titleLabel, _themeCombo, _langCombo, _btnMin, _btnMax, _btnClose,
        });

        // ---- шапка (Dock=Top, под title bar) ----
        var header = new Panel { Dock = DockStyle.Top, Height = 52, Size = new Size(ClientSize.Width, 52) };
        // подпись «Устройство» не нужна — только список (просьба заказчика)
        _deviceCombo.Location = new Point(12, 14);
        _deviceCombo.SelectedIndexChanged += (_, _) => OnDeviceSelected();
        header.Controls.Add(_deviceCombo);
        header.Controls.Add(_stateLabel);

        // правый блок шапки — только предустановки (тема/язык переехали в title bar)
        int r = ClientSize.Width - 12;
        _presetDelete.Location = new Point(r - _presetDelete.Width, 14);
        r -= _presetDelete.Width + 8;
        _presetCreate.Location = new Point(r - _presetCreate.Width, 14);
        r -= _presetCreate.Width + 8;
        _presetSave.Location = new Point(r - _presetSave.Width, 14);
        r -= _presetSave.Width + 8;
        _presetCombo.Location = new Point(r - _presetCombo.Width, 15);
        r -= _presetCombo.Width + 8;
        // подпись не должна наезжать на плашку статуса слева
        _presetCaption.Location = new Point(Math.Max(r - 90, 452), 18);

        _presetSave.Click += (_, _) => OnPresetSave();
        _presetCreate.Click += (_, _) => OnPresetCreate();
        _presetDelete.Click += (_, _) => OnPresetDelete();

        // кнопки предустроек — значки вместо надписей, текст в подсказках (MK-53)
        foreach (var b in new[] { _presetSave, _presetCreate, _presetDelete })
        {
            b.Text = "";
            b.FlatAppearance.BorderSize = 1;
            b.Cursor = Cursors.Hand;
        }
        _presetSave.Paint += (_, e) => DrawPresetGlyph(e.Graphics, _presetSave, PresetGlyph.Save);
        _presetCreate.Paint += (_, e) => DrawPresetGlyph(e.Graphics, _presetCreate, PresetGlyph.Create);
        _presetDelete.Paint += (_, e) => DrawPresetGlyph(e.Graphics, _presetDelete, PresetGlyph.Delete);
        _presetCombo.SelectedIndexChanged += (_, _) => OnPresetSelected();
        header.Controls.AddRange(new Control[]
        {
            _presetCaption, _presetCombo, _presetSave, _presetCreate, _presetDelete,
        });

        // ---- левая колонка: KEY1–12 ----
        // Кнопок ровно столько, сколько слотов в протоколе (два источника:
        // декомпиляция оригинала и rOzzy1987/MacroPad — наше устройство
        // 4489:34960,mi_01): Key1–12 → 1–12, крутилки → 13–21.
        // KEY13–16 в протоколе не существуют — убраны из UI (MK-60, заказчик).
        for (int i = 0; i < 12; i++)
        {
            int n = i + 1;
            var b = new Button
            {
                Text = $"KEY{n}",
                Size = new Size(72, 66),
                Location = new Point(10 + (i % 4) * 78, 24 + (i / 4) * 70),
                FlatStyle = FlatStyle.Flat,
                Font = KeyFont,
                TextAlign = ContentAlignment.MiddleCenter,
            };
            b.Click += (_, _) => SelectPhysical(n, b);
            _keyButtons[i] = b;
            _grpKeys.Controls.Add(b);
        }

        // ---- левая колонка: крутилки — рамка-группа на каждый энкодер (MK-53) ----
        for (int k = 0; k < 3; k++)
        {
            var grp = new GroupBox
            {
                Text = $"K{k + 1}",
                Size = new Size(326, 90),
                Location = new Point(10, 254 + k * 96), // сразу под группой KEY (заканчивается на246)
            };
            for (int s = 0; s < 3; s++)
            {
                int i = k * 3 + s;
                int num = 13 + i; // 13..21 как в оригинале
                var b = new Button
                {
                    Text = Sides[s], // префикс K1/K2/K3 уже в заголовке группы
                    Size = new Size(98, 60),
                    Location = new Point(10 + s * 104, 24),
                    FlatStyle = FlatStyle.Flat,
                    Font = KeyFont,
                    TextAlign = ContentAlignment.MiddleCenter,
                };
                b.Click += (_, _) => SelectPhysical(num, b);
                _encButtons[i] = b;
                grp.Controls.Add(b);
            }
            _grpEnc[k] = grp;
        }

        // ---- правая часть: вкладки команд (модификаторы — отдельный блок снизу) ----
        // ширины/позиции считает LayoutTabs по фактическому тексту (смена языка меняет ширину)
        for (int i = 0; i < _pageTitles.Length; i++)
        {
            int idx = i;
            var b = new Button
            {
                Text = _pageTitles[i],
                Size = new Size(100, 30),
                Location = new Point(6, 5),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0),
            };
            b.Click += (_, _) => ShowPage(idx);
            _tabButtons[i] = b;
            _tabs.Controls.Add(b);
        }
        LayoutTabs();

        var split = new SplitContainer
        {
            // Size до SplitterDistance — иначе 350 сожмётся до ширины дефолтного сплита (150)
            Size = new Size(1200, 600),
            Dock = DockStyle.Fill,
            SplitterDistance = 350,
            FixedPanel = FixedPanel.Panel1,
        };
        split.Panel1.Controls.Add(_grpKeys);
        foreach (var g in _grpEnc) split.Panel1.Controls.Add(g);

        // постоянный блок модификаторов под каталогом (MK-53: виден всегда, не зависит от вкладки).
        // MK-59: только базовый ряд одиночных модификаторов — 16 + 8×2 отступы + 16 padding = 56
        _mods = new FunPage(_state, OnPageChanged) { Dock = DockStyle.Bottom, Height = 56 };

        // в правой панели: сначала Fill (каталог), затем Top (вкладки) и Bottom (модификаторы) —
        // докинг идёт в обратном порядке добавления, Fill должен быть первым
        split.Panel2.Controls.Add(_pageHost);
        split.Panel2.Controls.Add(_tabs);
        split.Panel2.Controls.Add(_mods);
        // порядок докинга формы: сначала Fill (сплит), затем Top/Bottom — шапка и подвал не «съедают» сплит
        Controls.Add(split);
        Controls.Add(header);

        // ---- подвал ----
        // Size ДО добавления детей — иначе Anchor.Right посчитает смещение от дефолтной ширины
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 58, Size = new Size(ClientSize.Width, 58) };
        // «Подсветка 1/2/3» (MK-65): ширина 116 под русский текст («Подсветка 1» ≈100px)
        string[] layerKeys = { "Layer1", "Layer2", "Layer3" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var b = new Button
            {
                Text = layerKeys[i],
                Size = new Size(116, 34),
                Location = new Point(12 + i * 124, 12),
                FlatStyle = FlatStyle.Flat,
            };
            b.Click += (_, _) => OnLayerButton(idx + 1);
            _layerButtons[i] = b;
            footer.Controls.Add(b);
        }

        _download.Size = new Size(150, 36);
        _download.Location = new Point(ClientSize.Width - 12 - _download.Width, 11);
        _download.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _download.Click += (_, _) => OnDownload();
        _cancel.Size = new Size(110, 36);
        _cancel.Location = new Point(_download.Location.X - 8 - _cancel.Width, 11);
        _cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _cancel.Click += (_, _) => OnCancel();

        _flashLabel.Location = new Point(392, 19); // после кнопок «Подсветка» шириной 116
        footer.Controls.Add(_download);
        footer.Controls.Add(_cancel);
        footer.Controls.Add(_flashLabel);
        Controls.Add(footer);

        // группы в левой панели — без динамики (FixedPanel), Anchor только Top|Left
        _grpKeys.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        foreach (var g in _grpEnc) g.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _deviceCombo.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _stateLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _flashLabel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

        // title bar добавляется последним — при обратном порядке докинга он займёт самый верх
        Controls.Add(_titleBar);

        ShowPage(0);
        UpdateKeyLabels();
    }

    /// <summary>Кнопки свернуть/развернуть/закрыть в кастомном заголовке (MK-53).</summary>
    private void BuildTitleButtons()
    {
        foreach (var b in new[] { _btnMin, _btnMax, _btnClose })
        {
            b.Text = "";
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = ThemeService.MenuHover;
            b.FlatAppearance.MouseDownBackColor = ThemeService.MenuHover;
            b.BackColor = ThemeService.MenuBg;
            b.ForeColor = ThemeService.Text;
            b.Cursor = Cursors.Default;
        }
        _btnClose.FlatAppearance.MouseOverBackColor = ThemeService.Danger;
        _btnClose.ForeColor = ThemeService.Text;

        _btnMin.Paint += (_, e) => DrawGlyph(e.Graphics, _btnMin, GlyphKind.Min);
        _btnMax.Paint += (_, e) => DrawGlyph(e.Graphics, _btnMax,
            WindowState == FormWindowState.Maximized ? GlyphKind.Restore : GlyphKind.Max);
        _btnClose.Paint += (_, e) => DrawGlyph(e.Graphics, _btnClose, GlyphKind.Close);

        _btnMin.Click += (_, _) => WindowState = FormWindowState.Minimized;
        _btnMax.Click += (_, _) =>
            WindowState = WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal
                : FormWindowState.Maximized;
        _btnClose.Click += (_, _) => Close();

        // перетаскивание окна за заголовок
        foreach (var c in new Control[] { _titleBar, _titleLabel, _titleIcon })
            c.MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (e.Clicks == 2)
                {
                    WindowState = WindowState == FormWindowState.Maximized
                        ? FormWindowState.Normal
                        : FormWindowState.Maximized;
                    return;
                }
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN,
                    (IntPtr)NativeMethods.HTCAPTION, IntPtr.Zero);
            };
    }

    private enum GlyphKind { Min, Max, Restore, Close }

    /// <summary>Глифы оконных кнопок — рисуем линиями (шрифт-иконка не нужен).</summary>
    private static void DrawGlyph(Graphics g, Button b, GlyphKind kind)
    {
        var color = b.ForeColor;
        int cx = b.Width / 2, cy = b.Height / 2;
        using var pen = new Pen(color, 1f);
        switch (kind)
        {
            case GlyphKind.Min:
                g.DrawLine(pen, cx - 5, cy, cx + 5, cy);
                break;
            case GlyphKind.Max:
                g.DrawRectangle(pen, cx - 5, cy - 5, 10, 10);
                break;
            case GlyphKind.Restore:
                g.DrawRectangle(pen, cx - 4, cy - 1, 9, 9);
                g.DrawLine(pen, cx - 4, cy - 1, cx + 1, cy - 1);
                g.DrawLine(pen, cx + 1, cy - 1, cx + 1, cy + 4);
                g.DrawLine(pen, cx - 1, cy - 5, cx + 5, cy - 5);
                g.DrawLine(pen, cx + 5, cy - 5, cx + 5, cy + 1);
                g.DrawLine(pen, cx - 1, cy - 5, cx - 1, cy);
                g.DrawLine(pen, cx - 1, cy, cx + 4, cy);
                break;
            case GlyphKind.Close:
                g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5);
                g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5);
                break;
        }
    }

    private enum PresetGlyph { Save, Create, Delete }

    /// <summary>Значки кнопок предустроек: 💾 сохранить, ➕ создать, 🗑 удалить.</summary>
    private static void DrawPresetGlyph(Graphics g, Button b, PresetGlyph kind)
    {
        var color = b.ForeColor;
        int cx = b.Width / 2, cy = b.Height / 2;
        using var pen = new Pen(color, 1.4f);
        switch (kind)
        {
            case PresetGlyph.Save:
                // дискета: корпус + створка сверху + этикетка
                g.DrawRectangle(pen, cx - 7, cy - 7, 14, 14);
                g.DrawRectangle(pen, cx - 3, cy - 7, 6, 5);
                g.DrawRectangle(pen, cx - 5, cy + 1, 10, 5);
                break;
            case PresetGlyph.Create:
                // плюс в квадрате
                g.DrawRectangle(pen, cx - 7, cy - 7, 14, 14);
                g.DrawLine(pen, cx - 4, cy, cx + 4, cy);
                g.DrawLine(pen, cx, cy - 4, cx, cy + 4);
                break;
            case PresetGlyph.Delete:
                // корзина: крыша + корпус + ручка
                g.DrawLine(pen, cx - 6, cy - 4, cx + 6, cy - 4);   // крышка
                g.DrawLine(pen, cx - 3, cy - 7, cx + 3, cy - 7);   // ручка
                g.DrawLine(pen, cx - 5, cy - 4, cx - 4, cy + 7);
                g.DrawLine(pen, cx + 5, cy - 4, cx + 4, cy + 7);
                g.DrawLine(pen, cx - 4, cy + 7, cx + 4, cy + 7);
                g.DrawLine(pen, cx - 1, cy - 1, cx - 1, cy + 4);   // жёрдочки
                g.DrawLine(pen, cx + 1, cy - 1, cx + 1, cy + 4);
                break;
        }
    }

    private void SelectPhysical(int num, Button btn)
    {
        _state.SelectKey(num);
        UpdateKeyLabels();      // подписи + цвета (выбранная/настроенная)
        RefreshAssignment();    // подсветка команд в каталоге
    }

    /// <summary>Подписи назначенного действия на кнопках KEY/K + их выделение (MK-53/55).</summary>
    private void UpdateKeyLabels()
    {
        for (int i = 0; i < 12; i++)
        {
            int n = i + 1;
            string action = _state.Describe(n);
            bool assigned = action != "";
            // MK-55: пустое назначение → «---»; действие — целиком, без обрезки
            _keyButtons[i].Text = assigned
                ? $"KEY{n}\n{LangService.T(action)}"
                : $"KEY{n}\n{LangService.T("---")}";
            PaintKey(_keyButtons[i], n, assigned);
        }
        for (int i = 0; i < 9; i++)
        {
            int num = 13 + i;
            string name = LangService.T(Sides[i % 3]); // группа уже подписана K1/K2/K3
            string action = _state.Describe(num);
            bool assigned = action != "";
            _encButtons[i].Text = assigned
                ? $"{name}\n{LangService.T(action)}"
                : $"{name}\n{LangService.T("---")}";
            PaintKey(_encButtons[i], num, assigned);
        }
    }

    /// <summary>
    /// Цвет кнопки KEY/K: выбранная — синий акцент; с назначением — зелёный;
    /// пустая («---») — приглушённый текст; иначе — обычный.
    /// </summary>
    private void PaintKey(Button b, int keyNum, bool assigned)
    {
        bool selected = keyNum == _state.SelectedKey;
        // hover состояных кнопок — свой (MK-27): светлый KeyHover «съедал» белый текст
        if (selected) ThemeService.StyleFlat(b, ThemeService.KeySelected, ThemeService.KeySelectedText, ThemeService.AccentHover);
        else if (assigned) ThemeService.StyleFlat(b, ThemeService.KeyAssigned, ThemeService.KeyAssignedText, ThemeService.KeyAssignedHover);
        else ThemeService.StyleFlat(b, ThemeService.KeyIdle, ThemeService.TextSecondary);
    }

    // ================= Кастомное окно без рамки (MK-53) =================

    /// <summary>
    /// Ресайз и перетаскивание для FormBorderStyle=None:
    /// WM_NCHITTEST отдаёт края/углы (HTLEFT…), WM_GETMINMAXINFO ограничивает
    /// максимизацию рабочей областью монитора (не залезает на таскбар).
    /// </summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_NCHITTEST && WindowState == FormWindowState.Normal)
        {
            base.WndProc(ref m);
            if ((int)m.Result == NativeMethods.HTCLIENT)
            {
                // экранные координаты из lParam (signed short каждая половина)
                int lx = unchecked((short)(m.LParam.ToInt32() & 0xFFFF));
                int ly = unchecked((short)((m.LParam.ToInt32() >> 16) & 0xFFFF));
                var pt = PointToClient(new Point(lx, ly));
                const int zone = 8;
                bool left = pt.X < zone, right = pt.X >= Width - zone;
                bool top = pt.Y < zone, bottom = pt.Y >= Height - zone;
                int hit =
                    top && left ? NativeMethods.HTTOPLEFT :
                    top && right ? NativeMethods.HTTOPRIGHT :
                    bottom && left ? NativeMethods.HTBOTTOMLEFT :
                    bottom && right ? NativeMethods.HTBOTTOMRIGHT :
                    left ? NativeMethods.HTLEFT :
                    right ? NativeMethods.HTRIGHT :
                    top ? NativeMethods.HTTOP :
                    bottom ? NativeMethods.HTBOTTOM : NativeMethods.HTCLIENT;
                if (hit != NativeMethods.HTCLIENT) m.Result = (IntPtr)hit;
            }
            return;
        }

        if (m.Msg == NativeMethods.WM_GETMINMAXINFO)
        {
            base.WndProc(ref m);
            var mmi = (NativeMethods.MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(NativeMethods.MINMAXINFO))!;
            IntPtr monitor = NativeMethods.MonitorFromWindow(m.HWnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                var mi = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO)) };
                if (NativeMethods.GetMonitorInfo(monitor, ref mi))
                {
                    var work = mi.rcWork;
                    mmi.ptMaxPosition.x = work.left - mi.rcMonitor.left;
                    mmi.ptMaxPosition.y = work.top - mi.rcMonitor.top;
                    mmi.ptMaxSize.x = work.right - work.left;
                    mmi.ptMaxSize.y = work.bottom - work.top;
                    Marshal.StructureToPtr(mmi, m.LParam, true);
                }
            }
            return;
        }

        base.WndProc(ref m);
    }

    // ================= Устройства =================

    private void ConnectDevice()
    {
        PopulateDevices();
        TryConnectSelected();
    }

    private void PopulateDevices()
    {
        _comboGuard = true;
        _deviceCombo.Items.Clear();
        _devicePaths.Clear();
        foreach (var (path, name) in HidService.Enumerate())
        {
            _devicePaths.Add(path);
            _deviceCombo.Items.Add(name);
        }
        // по умолчанию — конфигурационный канал mi_01
        int idx = _devicePaths.FindIndex(p => p.IndexOf("mi_01", StringComparison.OrdinalIgnoreCase) >= 0);
        if (idx < 0 && _devicePaths.Count > 0) idx = 0;
        if (idx >= 0) _deviceCombo.SelectedIndex = idx;
        _comboGuard = false;
    }

    private void OnDeviceSelected()
    {
        if (_comboGuard) return;
        TryConnectSelected();
        RefreshPresets();
    }

    private void TryConnectSelected()
    {
        if (_deviceCombo.SelectedIndex < 0 || _deviceCombo.SelectedIndex >= _devicePaths.Count)
        {
            SetStatus(false);
            return;
        }
        string path = _devicePaths[_deviceCombo.SelectedIndex];
        if (_hid.Connect(path))
        {
            byte reportId = _hid.ProbeReportId();
            _state.ReportId = reportId;
            SetStatus(true, $"{LangService.T("Connected")} (ReportID={reportId})");
        }
        else SetStatus(false);
        RefreshPresets();
    }

    private void PollDevice()
    {
        if (_hid.IsConnected)
        {
            if (!_hid.CheckStillConnected()) SetStatus(false);
            else SetStatus(true);
        }
        else SetStatus(false);

        if (_flashTicks > 0 && --_flashTicks == 0) _flashLabel.Visible = false;

        // MK-54: HidLibrary.IsConnected аллоцирует ~10 КБ/тик, а бюджет Gen0 высок
        // (50 МБ) — без сборки Private растёт десятками МБ за полчаса (замер dotnet-counters).
        // Gen0-сборка на куче ~2 МБ — микросекунды; держим память плоской.
        if (++_pollTicks % 15 == 0) GC.Collect(0);
    }

    private int _pollTicks;

    private void SetStatus(bool ok, string? text = null)
    {
        _stateLabel.Text = text ?? LangService.T(ok ? "Connected" : "Not connected");
        _stateLabel.BackColor = ok ? Color.FromArgb(0, 176, 80) : Color.FromArgb(200, 50, 50);
        _stateLabel.ForeColor = Color.White;
    }

    private string CurrentDevicePath() =>
        _deviceCombo.SelectedIndex >= 0 && _deviceCombo.SelectedIndex < _devicePaths.Count
            ? _devicePaths[_deviceCombo.SelectedIndex]
            : _hid.DevicePath;

    private string CurrentDeviceType() => PresetService.DeviceTypeOf(CurrentDevicePath());

    // ================= Предустановки (MK-53) =================

    private void RefreshPresets()
    {
        _comboGuard = true;
        string? sel = _presetCombo.SelectedItem as string;
        _presetCombo.Items.Clear();
        foreach (var name in PresetService.Names(CurrentDeviceType()))
            _presetCombo.Items.Add(name);
        if (sel is not null && _presetCombo.Items.Contains(sel)) _presetCombo.SelectedItem = sel;
        _comboGuard = false;
    }

    private void OnPresetSelected()
    {
        if (_comboGuard) return;
        if (_presetCombo.SelectedItem is not string name) return;
        var preset = PresetService.Get(CurrentDeviceType(), name);
        if (preset is null) return;
        var map = new Dictionary<int, Assignment>();
        foreach (var kv in preset.Keys)
            if (int.TryParse(kv.Key, out int k)) map[k] = kv.Value;
        _state.LoadAll(map);
        UpdateKeyLabels();
        RefreshAssignment();
        _assignmentsDirty = false; // загружено из пресета (MK-67)
        ShowFlash(true, LangService.T("Preset loaded"));
    }

    private void OnPresetSave()
    {
        string? name = _presetCombo.SelectedItem as string;
        if (name is null)
        {
            name = InputForm.Ask(this, LangService.T("Presets"), LangService.T("Preset name"));
            if (string.IsNullOrEmpty(name)) return;
        }
        SavePreset(name);
    }

    private void OnPresetCreate()
    {
        string? name = InputForm.Ask(this, LangService.T("Presets"), LangService.T("Preset name"),
            $"Preset {_presetCombo.Items.Count + 1}");
        if (string.IsNullOrEmpty(name)) return;
        SavePreset(name);
    }

    private void SavePreset(string name)
    {
        var preset = new Preset { Name = name };
        foreach (var kv in _state.SnapshotAll()) preset.Keys[kv.Key.ToString()] = kv.Value;
        PresetService.Put(CurrentDeviceType(), preset);
        RefreshPresets();
        _comboGuard = true;
        _presetCombo.SelectedItem = name;
        _comboGuard = false;
        _assignmentsDirty = false; // сохранено (MK-67)
        ShowFlash(true, LangService.T("Preset saved"));
    }

    private void OnPresetDelete()
    {
        if (_presetCombo.SelectedItem is not string name) return;
        var res = ConfirmForm.Ask(this, LangService.T("Delete preset?") + $"\n{name}",
            LangService.T("Delete"));
        if (res != DialogResult.Yes) return;
        PresetService.Delete(CurrentDeviceType(), name);
        RefreshPresets();
    }

    // ================= Слои: мгновенная запись (MK-53) =================

    private void OnLayerButton(int layer)
    {
        _currentLayer = layer;
        UpdateLayerButtons();
        FlashLayer();
    }

    private void UpdateLayerButtons()
    {
        for (int i = 0; i < 3; i++)
        {
            bool active = _currentLayer == i + 1;
            ThemeService.StyleFlat(_layerButtons[i],
                active ? ThemeService.KeySelected : ThemeService.KeyIdle,
                active ? ThemeService.KeySelectedText : ThemeService.Text,
                active ? ThemeService.AccentHover : null); // MK-27: ховер не должен гасить активную кнопку
        }
    }

    /// <summary>
    /// Выбор слоя = выбрать И сразу залить данные (улучшение относительно оригинала —
    /// там слой только меняет состояние редактирования). Кнопка LayerN заливает
    /// ТИП ПОДСВЕТКИ N-1 (MK-64/65) — последовательность побайтово по оригиналу
    /// (Download, ветка типа 8 / LED):
    ///   1) Send_SwLayer: [A1, слой]         (слой 0→1, как в оригинале);
    ///   2) LED-пакет:    [176, (слой&lt;&lt;4)|8, режим]
    ///      (LEDkey: KeySet_KeyNum=176, type|=8, Buff[2]=mode=0/1/2);
    ///   3) Send_WriteFlashLED_Cmd: [AA, A1] — именно LED-сохранение
    ///      (обычный Download шлёт AA AA).
    /// </summary>
    private void FlashLayer()
    {
        if (!_hid.IsConnected) { ShowFlash(false); return; }
        byte reportId = _state.ReportId;
        byte layer = (byte)_currentLayer;       // 1..3 — как KEY_Cur_Layer оригинала
        byte mode = (byte)(_currentLayer - 1);  // Layer1→режим0, Layer2→1, Layer3→2
        bool ok = FlashForm.Run(this, LangService.T("Flashing"), report =>
        {
            report(25, LangService.T("Writing layer"));
            if (!_hid.Write(reportId, SwLayerPacket(layer))) return false;
            report(60, LangService.T("Backlight mode"));
            var led = new byte[] { 176, (byte)((layer << 4) | 8), mode, 0, 0, 0, 0, 0 };
            if (!_hid.Write(reportId, led)) return false;
            report(90, LangService.T("Flash save"));
            return _hid.Write(reportId, new byte[] { 0xAA, 0xA1 });
        });
        ShowFlash(ok, ok ? LangService.T("Layer written") : null);
    }

    private static byte[] SwLayerPacket(byte layer)
    {
        if (layer == 0) layer = 1;
        return new byte[] { 0xA1, layer };
    }

    // ================= Заливка (Download) =================

    /// <summary>
    /// Собрать пакеты Download для заданного буфера слота — побайтово по
    /// Download_Click оригинала (reference/original-t1/decompiled/HIDTester/FormMain.cs:633-749).
    /// null — нечего заливать (нет номера кнопки/неизвестный тип).
    /// </summary>
    private List<byte[]>? BuildDownloadPackets(byte[] buff)
    {
        var data = new byte[8];
        data[0] = buff[KeyState.IxKeyNum];
        if (data[0] == 0) return null;

        byte type = buff[KeyState.IxType];
        byte reportId = _state.ReportId;
        var packets = new List<byte[]>();

        if (reportId == 0)
        {
            data[1] = (byte)(type & 15);
        }
        else
        {
            packets.Add(SwLayerPacket((byte)_currentLayer));
            data[1] = (byte)((_currentLayer << 4) | type);
        }

        switch (type & 15)
        {
            case 1:
            {
                // группа клавиш: карта байтов — точно switch(b) оригинала
                data[2] = buff[KeyState.IxGroup];
                for (byte b = 0; b <= buff[KeyState.IxGroup]; b++)
                {
                    var pkt = new byte[8];
                    Array.Copy(data, pkt, 4);
                    pkt[3] = b;
                    switch (b)
                    {
                        // Кадр0 — ВСЕГДА нулевой (вариант C из hardware-аудита
                        // danieltobon/macro-key-setup §9.2): прошивка трактует
                        // элемент (маска≠0, код=0) как «удерживать модификатор
                        // навсегда» — копирование buff[4] в кадр0 (как в оригинале)
                        // даёт застрявший Ctrl/Shift до переподключения. С
                        // нулевым кадром комбинации работают (проверено на железе).
                        case 0: pkt[4] = 0; pkt[5] = 0; break;
                        case 1: pkt[4] = buff[4]; pkt[5] = buff[5]; break;
                        case 2: pkt[4] = buff[6]; pkt[5] = buff[7]; break;
                        case 3: pkt[4] = buff[8]; pkt[5] = buff[9]; break;
                        case 4: pkt[4] = buff[10]; pkt[5] = buff[11]; break;
                        case 5: pkt[4] = buff[12]; pkt[5] = buff[13]; break;
                    }
                    packets.Add(pkt);
                }
                packets.Add(new byte[] { 0xAA, 0xAA });
                break;
            }
            case 2: // медиа: array[2]=Buff[5], array[3]=Buff[6]
                data[2] = buff[5];
                data[3] = buff[6];
                packets.Add(data);
                packets.Add(new byte[] { 0xAA, 0xAA });
                break;
            case 8: // LED: array[2]=Buff[2]
                data[2] = buff[KeyState.IxGroup];
                packets.Add(data);
                packets.Add(new byte[] { 0xAA, 0xA1 });
                break;
            case 3: // мышь: array[2..6]=Buff[5..9]
                for (int i = 0; i < 5; i++) data[2 + i] = buff[5 + i];
                packets.Add(data);
                packets.Add(new byte[] { 0xAA, 0xAA });
                break;
            default:
                return null;
        }
        return packets;
    }

    /// <summary>
    /// «Записать» — заливает ВСЕ назначенные кнопки, а не только выбранную
    /// (MK-66, требование заказчика: «должны все»). Обходим слоты с назначением
    /// по номеру, собираем их пакеты в одну заливку с общим прогрессом.
    /// </summary>
    private void OnDownload()
    {
        if (!_hid.IsConnected) { ShowFlash(false); return; }

        // все слоты с непустым назначением (текущий буфер тоже коммитится)
        var all = _state.SnapshotAll();
        var buffs = new List<byte[]>();
        foreach (var kv in all)
            if (kv.Value.Buff[KeyState.IxType] != 0)
                buffs.Add(kv.Value.Buff);
        buffs.Sort((a, b) => a[KeyState.IxKeyNum].CompareTo(b[KeyState.IxKeyNum]));

        var plan = new List<byte[]>();
        foreach (var b in buffs)
        {
            var pkts = BuildDownloadPackets(b);
            if (pkts is not null) plan.AddRange(pkts);
        }
        if (plan.Count == 0)
        {
            ShowFlash(false, LangService.T("Nothing to write"));
            return;
        }

        byte reportId = _state.ReportId;
        bool ok = FlashForm.Run(this, LangService.T("Flashing"), report =>
        {
            for (int i = 0; i < plan.Count; i++)
            {
                report((i + 1) * 100 / plan.Count,
                    $"{LangService.T("Packet")} {i + 1}/{plan.Count}");
                if (!_hid.Write(reportId, plan[i])) return false;
            }
            return true;
        });
        ShowFlash(ok);
    }

    private void OnCancel()
    {
        if (_state.SelectedKey == 0) return;
        _state.ClearAssignment();
        _state.Commit();
        _assignmentsDirty = true; // очистка — тоже изменение (MK-67)
        UpdateKeyLabels();      // подписи и цвета перерисуются сами
        RefreshAssignment();    // подсветка каталога снимется
    }

    private void ShowFlash(bool ok, string? custom = null)
    {
        _flashLabel.Text = custom ?? LangService.T(ok ? "Download success" : "Download failed");
        _flashLabel.ForeColor = ok ? ThemeService.Success : ThemeService.Danger;
        _flashLabel.Visible = true;
        _flashTicks = 6; // ~6 с
    }

    // ================= Страницы =================

    private void ShowPage(int index)
    {
        _tabIndex = index;
        for (int i = 0; i < _tabButtons.Length; i++)
            if (_tabButtons[i] is not null)
                ThemeService.StyleFlat(_tabButtons[i],
                    i == index ? ThemeService.KeySelected : ThemeService.MenuBg,
                    i == index ? ThemeService.KeySelectedText : ThemeService.Text,
                    i == index ? ThemeService.AccentHover : null); // MK-27: ховер активной вкладки

        _pageHost.Controls.Clear();
        if (!_pageCache.TryGetValue(index, out var page))
        {
            page = _pageTitles[index] switch
            {
                "Keys" => new KeysPage(_state, OnPageChanged, KeysSection.Digits),
                "SystemKeys" => new KeysPage(_state, OnPageChanged, KeysSection.System),
                "Multimedia" => new MediaPage(_state, OnPageChanged),
                _ => new MousePage(_state, OnPageChanged),
            };
            page.Dock = DockStyle.Fill;
            _pageCache[index] = page;
        }
        _page = page;
        _pageHost.Controls.Add(page);
        ApplyTheme();
        ApplyLanguage();
        RefreshAssignment();
    }

    /// <summary>Ширины и позиции вкладок по фактическому тексту (при смене языка — заново).</summary>
    private void LayoutTabs()
    {
        int x = 6;
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            var b = _tabButtons[i];
            if (b is null) continue;
            // замер по исходному тексту («&&» в Text = один «&» на экране)
            string plain = b.Text.Replace("&&", "&");
            int w = TextRenderer.MeasureText(plain, Font, Size.Empty, TextFormatFlags.SingleLine).Width + 28;
            if (w < 64) w = 64;
            b.Size = new Size(w, 30);
            b.Location = new Point(x, 5);
            x += w + 6;
        }
    }

    private void OnPageChanged()
    {
        _assignmentsDirty = true; // любое изменение назначения (MK-67)
        UpdateKeyLabels();
        RefreshAssignment();
    }

    private void RefreshPage()
    {
        if (_tabIndex >= 0) ShowPage(_tabIndex);
    }

    /// <summary>
    /// Подсветка в каталоге: команды, входящие в назначение выбранной кнопки (MK-53).
    /// </summary>
    private void RefreshAssignment()
    {
        var parts = _state.SelectedKey == 0 ? new HashSet<string>() : _state.CurrentParts();
        _page?.Highlight(parts);
        _mods?.Highlight(parts);
    }

    // ================= Тема / язык =================

    private void ApplyTheme()
    {
        ThemeService.Apply(this);
        BackColor = ThemeService.WindowBg;

        _grpKeys.BackColor = ThemeService.WindowBg;
        _grpKeys.ForeColor = ThemeService.Text;
        foreach (var g in _grpEnc)
        {
            g.BackColor = ThemeService.WindowBg;
            g.ForeColor = ThemeService.Text;
        }
        _tabs.BackColor = ThemeService.WindowBg;

        // кнопки KEY/K: выбранная/настроенная/обычная — рисует UpdateKeyLabels
        UpdateKeyLabels();

        for (int i = 0; i < _tabButtons.Length; i++)
            if (_tabButtons[i] is not null)
                ThemeService.StyleFlat(_tabButtons[i],
                    i == _tabIndex ? ThemeService.KeySelected : ThemeService.MenuBg,
                    i == _tabIndex ? ThemeService.KeySelectedText : ThemeService.Text,
                    i == _tabIndex ? ThemeService.AccentHover : null);

        ThemeService.StyleAccent(_download);
        ThemeService.StyleFlat(_cancel, ThemeService.KeyIdle);
        UpdateLayerButtons();

        foreach (var c in new Control[] { _deviceCombo, _presetCombo, _themeCombo, _langCombo })
            ThemeService.ApplyComboTheme((ComboBox)c);
        foreach (var b in new[] { _presetSave, _presetCreate, _presetDelete })
            ThemeService.StyleFlat(b, ThemeService.KeyIdle);

        _presetCaption.ForeColor = ThemeService.Text;

        // ---- title bar (MK-53) ----
        _titleBar.BackColor = ThemeService.MenuBg;
        _titleLabel.ForeColor = ThemeService.Text;
        foreach (var b in new[] { _btnMin, _btnMax, _btnClose })
        {
            b.BackColor = ThemeService.MenuBg;
            b.ForeColor = ThemeService.Text;
            b.FlatAppearance.MouseOverBackColor = b == _btnClose ? ThemeService.Danger : ThemeService.MenuHover;
            b.FlatAppearance.MouseDownBackColor = b == _btnClose ? ThemeService.Danger : ThemeService.MenuHover;
            b.Invalidate(); // перерисовать глифы новым цветом
        }

        _page?.ApplyTheme();
        _mods?.ApplyTheme();
        RefreshAssignment(); // вернуть подсветку каталога после перекраски
    }

    private void ApplyLanguage()
    {
        _presetCaption.Text = LangService.T("Presets");
        // подсказки кнопок-иконок предустроек (MK-53)
        _tip.SetToolTip(_presetSave, LangService.T("Save"));
        _tip.SetToolTip(_presetCreate, LangService.T("Create"));
        _tip.SetToolTip(_presetDelete, LangService.T("Delete"));
        _presetSave.Text = LangService.T("Save");
        _presetCreate.Text = LangService.T("Create");
        _presetDelete.Text = LangService.T("Delete");
        _download.Text = LangService.T("Download");
        _cancel.Text = LangService.T("Cancel");
        for (int i = 0; i < _layerButtons.Length; i++)
            _layerButtons[i].Text = LangService.T($"Layer{i + 1}");
        for (int i = 0; i < _tabButtons.Length; i++)
            if (_tabButtons[i] is not null)
                // «&» в подписи — мнемоника WinForms: экранируем, иначе буква съедается
                _tabButtons[i].Text = LangService.T(_pageTitles[i]).Replace("&", "&&");
        LayoutTabs(); // ширины вкладок зависят от языка
        if (!_flashLabel.Visible) _flashLabel.Text = "";
        _grpKeys.Text = LangService.T("KEY");
        // заголовки групп энкодеров — K1/K2/K3, не переводятся
        SetStatus(_hid.IsConnected);
        _page?.ApplyLanguage();
        _mods?.ApplyLanguage();
        UpdateKeyLabels();

        // ---- списки темы и языка (ComboBox вместо кнопки, MK-53) ----
        _comboGuard = true;
        _themeCombo.Items.Clear();
        _themeCombo.Items.Add(LangService.T("Light"));
        _themeCombo.Items.Add(LangService.T("Dark"));
        _themeCombo.SelectedIndex = ThemeService.Current == ThemeService.Kind.Light ? 0 : 1;

        _langCombo.Items.Clear();
        foreach (var code in LangService.Available()) _langCombo.Items.Add(code);
        _langCombo.SelectedItem = LangService.Current;
        _comboGuard = false;
    }
}
