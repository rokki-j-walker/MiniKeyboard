using System.Runtime.InteropServices;
using MiniKeyboard.Next.Core;
using MiniKeyboard.Next.Pages;
using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// Главное окно:
/// шапка — список устройств + статус слева, предустановки/тема/язык справа;
/// слева — блок KEY1–16 и крутилки K1–K3 (на кнопках видно назначенное действие);
/// справа — вкладки команд + каталог; подвал — Led1–3 (подсветка) слева,
/// Очистить / Сброс / Записать справа.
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
        Width = 240,   // заметно шире (было 170): +41% — просили шире список устройств
        Location = new Point(96, 14),
    };
    private readonly Label _stateLabel = new() { Size = new Size(220, 30), Location = new Point(264, 13), TextAlign = ContentAlignment.MiddleCenter };

    private readonly Label _presetCaption = new() { AutoSize = true, Text = "Presets", Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly ComboBox _presetCombo = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 170,
        Anchor = AnchorStyles.Top | AnchorStyles.Right,
    };
    // ширины под RU-текст при DPI 125% («Сохранить» = 94px) + запас,
    // высота 34: строка 23px + внутренние отступы кнопки (~6px) не влезали в 28
    private readonly Button _presetSave = new() { Width = 114, Height = 40, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly Button _presetCreate = new() { Width = 94, Height = 40, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly Button _presetDelete = new() { Width = 94, Height = 40, Anchor = AnchorStyles.Top | AnchorStyles.Right };

    /// <summary>Есть изменения назначений, не сохранённые в пресет.</summary>
    private bool _assignmentsDirty;

    /// <summary>
    /// База для кнопки «Сброс»: последний загруженный/сохранённый пресет
    /// (вместе со слоями). null — пресета не было, «Сброс» чистит всё.
    /// </summary>
    private Preset? _baseline;

    // ================= Кастомный title bar =================
    // высота52 — «под рост», как в Reframe (заказчик): крупная иконка32 + текст
    private readonly Panel _titleBar = new() { Dock = DockStyle.Top, Height = 52 };
    private readonly PictureBox _titleIcon = new()
    {
        Size = new Size(32, 32),
        Location = new Point(10, 10),
        // иконка-картинка больше панельки и обрезалась (режим по умолчанию
        // Normal = кроп) — масштабируем влезть
        SizeMode = PictureBoxSizeMode.Zoom,
    };
    private readonly Label _titleLabel = new()
    {
        AutoSize = true,
        Location = new Point(50, 15),
        Text = "MINI KeyBoard",
        Font = new Font("Segoe UI", 12f, FontStyle.Bold),
    };
    private readonly Button _btnSettings = new() { Size = new Size(116, 52), FlatStyle = FlatStyle.Flat, TabStop = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly Button _btnMin = new() { Size = new Size(46, 52), FlatStyle = FlatStyle.Flat, TabStop = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly Button _btnMax = new() { Size = new Size(46, 52), FlatStyle = FlatStyle.Flat, TabStop = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private readonly Button _btnClose = new() { Size = new Size(46, 52), FlatStyle = FlatStyle.Flat, TabStop = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };

    // ================= Левая колонка =================
    // высоты под полную подпись действия на кнопке;
    // KEY1–12 =3 ряда
    private readonly GroupBox _grpKeys = new() { Text = "KEY", Size = new Size(326, 238), Location = new Point(10, 8) };
    // по рамке-группе на энкодер: «один энкодер — три действия»
    private readonly GroupBox[] _grpEnc = new GroupBox[3];    // K1, K2, K3
    private readonly Button[] _keyButtons = new Button[12];   // KEY1..KEY12 (слотов больше нет)
    private readonly Button[] _encButtons = new Button[9];    // K1..K3 × Left/Centre/Right
    private static readonly string[] Sides = { "Left", "Centre", "Right" };

    // ================= Правая часть: вкладки + каталог =================
    // Вкладка LED УДАЛЕНА: подсветка живёт в кнопках Led1–3 подвала.
    // «Клавиши» = цифры+буквы(QWERTY)+знаки в одной вкладке,
    // NumLock переехал в «Служебные»
    private readonly string[] _pageTitles = { "Keys", "SystemKeys", "Multimedia", "Mouse" };
    private readonly Button[] _tabButtons = new Button[4];
    private readonly Panel _tabs = new() { Dock = DockStyle.Top, Height = 44, Padding = new Padding(6, 5, 6, 0) };
    private readonly Panel _pageHost = new() { Dock = DockStyle.Fill };
    private BasePage? _page;
    private int _tabIndex = -1;
    /// <summary>Кэш страниц каталога: не пересоздаём при переключении вкладок.</summary>
    private readonly Dictionary<int, BasePage> _pageCache = new();

    // ================= Слои: карточка над вкладками =================
    // 3 кнопки слоёв + галочка «Включить слой» справа. Слой = под-пресет
    // назначений внутри пресета (к подсветке не имеет отношения).
    private readonly Panel _layerBar = new() { Dock = DockStyle.Top, Height = 48, Padding = new Padding(6, 7, 6, 0) };
    private readonly Button[] _layerButtons = new Button[LayerService.Count];
    private readonly CheckBox _layerEnabled = new()
    {
        AutoSize = true,
        Text = "",   // задаётся в ApplyLanguage
    };

    // ================= Постоянный блок модификаторов =================
    private FunPage? _mods;

    // ================= Подвал =================
    private readonly Button[] _ledButtons = new Button[3];
    private int _currentLed = 1;
    private readonly Button _download = new();
    private readonly Button _reset = new();    // «Сброс» — откат к базе-пресету
    private readonly Button _clear = new();    // «Очистить» — сбросить всё сразу
    private readonly Label _flashLabel = new() { AutoSize = true, Visible = false, Anchor = AnchorStyles.Left | AnchorStyles.Bottom };

    // ---- оверлей раскладки (0.0.3): показ при смене слоя и при запуске ----
    private LayerOverlayForm? _layerOverlay;

    // ---- прогресс заливки в подвале (вместо модального окна) ----
    // трек по центру футера: тёмная «рельса» + акцентная заливка в стиле приложения
    private readonly Panel _progressTrack = new()
    {
        Visible = false,
        Size = new Size(240, 12),
        Padding = new Padding(2),
    };
    private readonly Panel _progressFill = new() { Dock = DockStyle.Left, Width = 0 };
    private readonly Label _progressStage = new()
    {
        Visible = false,
        Size = new Size(240, 15),
        TextAlign = ContentAlignment.MiddleCenter,
        Font = new Font("Segoe UI", 8.25f),
    };

    // ================= Прочее =================
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 1000 };
    private int _flashTicks;
    private readonly List<string> _devicePaths = new();
    private bool _comboGuard; // не реагировать на события во время заполнения списков

    /// <summary>Общий мелкий шрифт кнопок KEY/K:25 кнопок не плодят GDI-шрифты.</summary>
    private static readonly Font KeyFont = new("Segoe UI", 9.75f);   // под дизайн Reframe (было 8.25)

    // ================= Трей =================
    /// <summary>Стартовать свёрнутым в трей (из Program: автозагрузка + галочка).</summary>
    public bool StartInTray { get; set; }

    /// <summary>Иконка в трее — видна всегда, пока работает приложение.</summary>
    private NotifyIcon? _tray;

    /// <summary>Пункты меню трея — обновляются при смене языка.</summary>
    private ToolStripMenuItem? _trayRestore, _trayExit;

    public MainForm()
    {
        Text = Program.AppWindowTitle;
        // иконка приложения: Form.Icon ДО создания handle отдаёт системную
        // «старую» иконку — в трее и заголовке была не наша; берём явно из exe
        try
        {
            var exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (exeIcon is not null) Icon = exeIcon;
        }
        catch { /* не критично — останется дефолт */ }
        // кастомный title bar: тема/язык в заголовке окна
        FormBorderStyle = FormBorderStyle.None;
        // высота под постоянный блок модификаторов снизу:
        // 710 − titlebar 52 − шапка 56 − подвал 58 = 544 на сплит;
        // справа: вкладки 44 + модификаторы 60 → каталогу 340
        // (710 выбрано по расчёту: KEY 238 + K1–K3 282 + отступы ≈ 540 —
        //  влезает впритык, лишней пустоты сверху/снизу нет — просьба заказчика)
        ClientSize = new Size(1240, 710);
        MinimumSize = new Size(1100, 620);
        // пусть Windows решает, где открывать окно (заказчик: не привязываться
        // ко второму монитору — CenterScreen всегда центрировал на одном экране)
        StartPosition = FormStartPosition.WindowsDefaultLocation;
        Font = new Font("Segoe UI", 10.5f);   // под дизайн Reframe (крупнее9.75)
        // 1px контрастная рамка (как у диалогов): форма = цвет рамки, Padding
        // отступает докинг-детей — окно не сливается с рабочим столом/окнами
        Padding = new Padding(1);

        BuildUi();
        ApplyTheme();
        ApplyLanguage();

        LangService.Changed += () => { ApplyLanguage(); RefreshPage(); };
        ThemeService.Changed += ApplyTheme;
        _poll.Tick += (_, _) => PollDevice();
        _poll.Start();
        Load += (_, _) =>
        {
            ConnectDevice();
            if (StartInTray)
            {
                // WinForms показывает форму после Load: гасим сразу (прозрачность — без
                // мелькания), скрываем после первого кадра; кнопки в панели задач нет
                Opacity = 0;
                ShowInTaskbar = false;
                BeginInvoke(new Action(Hide));
            }
            // глобальная горячая клавиша слоя — регистрируем после создания handle
            HotkeyService.Register(Handle);
            HotkeyService.Pressed += OnLayerHotkey;
            // оверлей раскладки при запуске — после прогрузки пресета/слоёв
            BeginInvoke(new Action(ShowLayerOverlay));
        };
        BuildTray();
        FormClosed += (_, _) => { _tray?.Dispose(); _layerOverlay?.Dispose(); };
        FormClosing += (_, e) =>
        {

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
            HotkeyService.Unregister();
            HotkeyService.Pressed -= OnLayerHotkey;
            // запомнить назначения текущего слоя при выходе
            LayerService.StoreCurrent(_state.SnapshotAll());
        };
    }

    /// <summary>Есть ли хоть одно непустое назначение (для вопроса при закрытии, ).</summary>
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
        // ---- ComboBox: owner-draw в цветах темы ----
        foreach (var cb in new[] { _deviceCombo, _presetCombo })
            ThemeService.StyleCombo(cb);

        // ---- кастомный title bar ----
        // Size ДО добавления детей: Anchor-правки считаются от текущей ширины панели
        _titleBar.Size = new Size(ClientSize.Width, 52);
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
        tb -= _btnMin.Width;
        // слева от кнопок управления окном — кнопка настроек
        _btnSettings.Location = new Point(tb - _btnSettings.Width, 0);

        _btnSettings.Click += (_, _) => SettingsForm.Open(this);

        _titleBar.Controls.AddRange(new Control[]
        {
            _titleIcon, _titleLabel, _btnSettings, _btnMin, _btnMax, _btnClose,
        });

        // ---- шапка (Dock=Top, под title bar) ----
        var header = new Panel { Dock = DockStyle.Top, Height = 56, Size = new Size(ClientSize.Width, 56) };
        // подпись «Устройство» не нужна — только список (просьба заказчика)
        _deviceCombo.Location = new Point(12, 11);
        _deviceCombo.SelectedIndexChanged += (_, _) => OnDeviceSelected();
        header.Controls.Add(_deviceCombo);
        header.Controls.Add(_stateLabel);

        // правый блок шапки — только предустановки (тема/язык переехали в title bar)
        int r = ClientSize.Width - 12;
        _presetDelete.Location = new Point(r - _presetDelete.Width, 8);
        r -= _presetDelete.Width + 8;
        _presetCreate.Location = new Point(r - _presetCreate.Width, 8);
        r -= _presetCreate.Width + 8;
        _presetSave.Location = new Point(r - _presetSave.Width, 8);
        r -= _presetSave.Width + 8;
        _presetCombo.Location = new Point(r - _presetCombo.Width, 11);
        r -= _presetCombo.Width + 8;
        // подпись не должна наезжать на плашку статуса слева
        _presetCaption.Location = new Point(Math.Max(r - 96, 452), 18);

        _presetSave.Click += (_, _) => OnPresetSave();
        _presetCreate.Click += (_, _) => OnPresetCreate();
        _presetDelete.Click += (_, _) => OnPresetDelete();

        // кнопки предустроек — обычный текст (глифы-иконки убраны: текст
        // накладывался под глиф и «мыл» иконку; места в шапке достаточно)
        foreach (var b in new[] { _presetSave, _presetCreate, _presetDelete })
        {
            b.FlatAppearance.BorderSize = 1;
            b.Cursor = Cursors.Hand;
        }
        _presetCombo.SelectedIndexChanged += (_, _) => OnPresetSelected();
        header.Controls.AddRange(new Control[]
        {
            _presetCaption, _presetCombo, _presetSave, _presetCreate, _presetDelete,
        });

        // ---- левая колонка: KEY1–12 ----
        // Кнопок ровно столько, сколько слотов в протоколе (два источника:
        // декомпиляция оригинала и независимая реализация протокола — наше устройство
        // 4489:34960,mi_01): Key1–12 → 1–12, крутилки → 13–21.
        // KEY13–16 в протоколе не существуют — убраны из UI.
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

        // ---- левая колонка: крутилки — рамка-группа на каждый энкодер ----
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

        // ---- карточка слоёв над вкладками ----
        BuildLayerBar();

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
        // группы крутилок прижимаем к низу панели: нижний край K3 = нижний край панели
        // (= низ блока модификаторов справа) — условная «линия по низу» идёт ровно,
        // без ступеньки (просьба заказчика); при нехватке места — фикс-позиции
        split.Panel1.Resize += (_, _) => LayoutEncoderGroups(split.Panel1);
        LayoutEncoderGroups(split.Panel1);

        // постоянный блок модификаторов под каталогом.
        // 60 = Padding 8 + кнопка 40 + margin 4 + Padding 8 — симметрично
        // сверху/снизу, кнопки ровно по центру блока (64 было не по центру)
        _mods = new FunPage(_state, OnPageChanged) { Dock = DockStyle.Bottom, Height = 60 };

        // в правой панели: сначала Fill (каталог), затем Top (вкладки) и Bottom (модификаторы) —
        // докинг идёт в обратном порядке добавления, Fill должен быть первым.
        // _layerBar — последней: она займёт самый верх (над вкладками).
        split.Panel2.Controls.Add(_pageHost);
        split.Panel2.Controls.Add(_tabs);
        split.Panel2.Controls.Add(_mods);
        split.Panel2.Controls.Add(_layerBar);
        // порядок докинга формы: сначала Fill (сплит), затем Top/Bottom — шапка и подвал не «съедают» сплит
        Controls.Add(split);
        Controls.Add(header);

        // ---- подвал ----
        // Size ДО добавления детей — иначе Anchor.Right посчитает смещение от дефолтной ширины
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 58, Size = new Size(ClientSize.Width, 58) };
        // «Подсветка 1/2/3»: ширина 130 — при 116 текст не влезал (заказчик)
        string[] ledKeys = { "Led1", "Led2", "Led3" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var b = new Button
            {
                Text = ledKeys[i],
                Size = new Size(130, 44),
                Location = new Point(12 + i * 138, 7),   // как кнопки справа (единая линия)
                FlatStyle = FlatStyle.Flat,
            };
            b.Click += (_, _) => OnLedButton(idx + 1);
            _ledButtons[i] = b;
            footer.Controls.Add(b);
        }

        // прогресс заливки — по центру подвала (рельса + stage-подпись сверху)
        _progressTrack.Controls.Add(_progressFill);
        footer.Controls.Add(_progressTrack);
        footer.Controls.Add(_progressStage);
        void CenterProgress()
        {
            _progressTrack.Location = new Point((footer.Width - _progressTrack.Width) / 2, 29);
            _progressStage.Location = new Point((footer.Width - _progressStage.Width) / 2, 10);
        }
        CenterProgress();          // первая раскладка
        footer.Resize += (_, _) => CenterProgress();   // ресайз окна

        _download.Size = new Size(150, 44);
        _download.Location = new Point(ClientSize.Width - 12 - _download.Width, 7);
        _download.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _download.Click += (_, _) => OnDownload();
        // порядок справа налево: Записать → Сброс → Очистить
        _reset.Size = new Size(116, 44);
        _reset.Location = new Point(_download.Location.X - 8 - _reset.Width, 7);
        _reset.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _reset.Click += (_, _) => OnReset();
        _clear.Size = new Size(116, 44);
        _clear.Location = new Point(_reset.Location.X - 8 - _clear.Width, 7);
        _clear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _clear.Click += (_, _) => OnClear();

        _flashLabel.Location = new Point(426, 17); // после кнопок «Подсветка» шириной 130
        footer.Controls.Add(_download);
        footer.Controls.Add(_reset);
        footer.Controls.Add(_clear);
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

    /// <summary>Кнопки свернуть/развернуть/закрыть в кастомном заголовке.</summary>
    private void BuildTitleButtons()
    {
        foreach (var b in new[] { _btnSettings, _btnMin, _btnMax, _btnClose })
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

        _btnMin.Click += (_, _) =>
        {
            // переназначение в настройках: «Свернуть» → трей (иначе — панель задач)
            if (SettingsService.TrayOnMinimize) ToTray();
            else WindowState = FormWindowState.Minimized;
        };
        _btnMax.Click += (_, _) =>
            WindowState = WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal
                : FormWindowState.Maximized;
        _btnClose.Click += (_, _) =>
        {
            // переназначение в настройках: «Закрыть» → трей (выход — из меню иконки)
            if (SettingsService.TrayOnClose) ToTray();
            else Close();
        };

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

    // ================= Трей =================

    /// <summary>
    /// Иконка в трее: видна всегда, пока работает приложение.
    /// Двойной клик — восстановить; контекстное меню — Восстановить/Выход.
    /// </summary>
    private void BuildTray()
    {
        var menu = new ContextMenuStrip();
        _trayRestore = new ToolStripMenuItem(LangService.T("Restore"));
        _trayRestore.Click += (_, _) => RestoreFromTray();
        _trayExit = new ToolStripMenuItem(LangService.T("Exit"));
        _trayExit.Click += (_, _) => Close();   // FormClosing — штатный вопрос о сохранении
        menu.Items.Add(_trayRestore);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_trayExit);

        _tray = new NotifyIcon
        {
            Icon = Icon ?? SystemIcons.Application,
            Text = Text,
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => RestoreFromTray();
    }

    /// <summary>Свернуть окно в трей (окно скрыто, приложение живёт).</summary>
    private void ToTray()
    {
        Hide();
        WindowState = FormWindowState.Normal; // чтобы восстановление было «обычным»
    }

    /// <summary>Восстановить окно из трея.</summary>
    private void RestoreFromTray()
    {
        ShowInTaskbar = true;   // могло быть выключено при старте в трее
        Opacity = 1;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }

    private void SelectPhysical(int num, Button btn)
    {
        _state.SelectKey(num);
        UpdateKeyLabels();      // подписи + цвета (выбранная/настроенная)
        RefreshAssignment();    // подсветка команд в каталоге
    }

    /// <summary>Подписи назначенного действия на кнопках KEY/K + их выделение.</summary>
    private void UpdateKeyLabels()
    {
        for (int i = 0; i < 12; i++)
        {
            int n = i + 1;
            string action = _state.Describe(n);
            bool assigned = action != "";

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
        // hover состояных кнопок — свой: светлый KeyHover «съедал» белый текст
        if (selected) ThemeService.StyleFlat(b, ThemeService.KeySelected, ThemeService.KeySelectedText, ThemeService.AccentHover);
        else if (assigned) ThemeService.StyleFlat(b, ThemeService.KeyAssigned, ThemeService.KeyAssignedText, ThemeService.KeyAssignedHover);
        else ThemeService.StyleFlat(b, ThemeService.KeyIdle, ThemeService.TextSecondary);
    }

    // ================= Кастомное окно без рамки =================

    /// <summary>
    /// Ресайз и перетаскивание для FormBorderStyle=None:
    /// WM_NCHITTEST отдаёт края/углы (HTLEFT…), WM_GETMINMAXINFO ограничивает
    /// максимизацию рабочей областью монитора (не залезает на таскбар).
    /// </summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) HotkeyService.Process((uint)(long)m.WParam); // WM_HOTKEY — глобальная клавиша слоя

        // вторая копия запускалась — покажем эту (из трея, если она там)
        if (m.Msg == Program.WmShowMe)
        {
            if (!Visible || WindowState == FormWindowState.Minimized)
                RestoreFromTray();
            else
            {
                Activate();
                BringToFront();
            }
        }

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

    // ================= Предустановки =================

    private void RefreshPresets()
    {
        _comboGuard = true;
        string? sel = _presetCombo.SelectedItem as string;
        _presetCombo.Items.Clear();
        foreach (var name in PresetService.Names(CurrentDeviceType()))
            _presetCombo.Items.Add(name);
        if (sel is not null && _presetCombo.Items.Contains(sel)) _presetCombo.SelectedItem = sel;
        _comboGuard = false;

        // автозагрузка последнего использованного пресета (старт/подключение
        // устройства): выбор триггерит OnPresetSelected — слои и база «Сброса» подтянутся
        if (_presetCombo.SelectedItem is null &&
            !string.IsNullOrEmpty(SettingsService.LastPreset) &&
            _presetCombo.Items.Contains(SettingsService.LastPreset))
            _presetCombo.SelectedItem = SettingsService.LastPreset;
    }

    private void OnPresetSelected()
    {
        if (_comboGuard) return;
        if (_presetCombo.SelectedItem is not string name) return;
        var preset = PresetService.Get(CurrentDeviceType(), name);
        if (preset is null) return;
        LayerService.LoadFrom(preset);                       // слои пресета (+легаси-миграция)
        _state.LoadAll(LayerService.AssignmentsOf(LayerService.Current));
        _baseline = new Preset { Name = preset.Name };        // база «Сброса» — вместе со слоями (копия)
        LayerService.ApplyTo(_baseline);
        UpdateKeyLabels();
        RefreshAssignment();
        UpdateLayerBar();
        _assignmentsDirty = false; // загружено из пресета
        SettingsService.LastPreset = name; // запомнить для автозагрузки при следующем старте
        SettingsService.Save();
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
        LayerService.StoreCurrent(_state.SnapshotAll()); // слои запоминают текущую правку
        var preset = new Preset { Name = name };
        LayerService.ApplyTo(preset);                    // активный слой + все слои (включая выключенные)
        PresetService.Put(CurrentDeviceType(), preset);
        _baseline = new Preset { Name = name };           // база «Сброса» — копия только что сохранённого
        LayerService.ApplyTo(_baseline);
        RefreshPresets();
        _comboGuard = true;
        _presetCombo.SelectedItem = name;
        _comboGuard = false;
        _assignmentsDirty = false; // сохранено
        SettingsService.LastPreset = name; // сохранённый — тоже «последний использованный»
        SettingsService.Save();
        ShowFlash(true, LangService.T("Preset saved"));
    }

    private void OnPresetDelete()
    {
        if (_presetCombo.SelectedItem is not string name) return;
        var res = ConfirmForm.Ask(this, LangService.T("Delete preset?") + $"\n{name}",
            LangService.T("Delete"));
        if (res != DialogResult.Yes) return;
        PresetService.Delete(CurrentDeviceType(), name);
        if (SettingsService.LastPreset == name)
        {
            SettingsService.LastPreset = null; // удалили последний — не подгружать
            SettingsService.Save();
        }
        RefreshPresets();
    }

    // ================= Слои: мгновенная запись =================

    private void OnLedButton(int led)
    {
        _currentLed = led;
        UpdateLedButtons();
        FlashLed();
    }

    private void UpdateLedButtons()
    {
        for (int i = 0; i < 3; i++)
        {
            bool active = _currentLed == i + 1;
            ThemeService.StyleFlat(_ledButtons[i],
                active ? ThemeService.KeySelected : ThemeService.KeyIdle,
                active ? ThemeService.KeySelectedText : ThemeService.Text,
                active ? ThemeService.AccentHover : null);
        }
    }

    /// <summary>
    /// Кнопка LedN («Подсветка N») = выбрать канал подсветки И сразу залить
    /// режим N-1 (улучшение относительно оригинала — там выбор только меняет
    /// состояние редактирования). Побайтово по оригиналу (Download, ветка типа 8 / LED):
    ///   1) LedSelectPacket: [A1, led]         (led 0→1, как Send_SwLayer оригинала);
    ///   2) LED-пакет:       [176, (led<<4)|8, режим]
    ///      (LEDkey: KeySet_KeyNum=176, type|=8, Buff[2]=mode=0/1/2);
    ///   3) Send_WriteFlashLED_Cmd: [AA, A1] — именно LED-сохранение
    ///      (обычный Download шлёт AA AA).
    /// Имена «led»/«Led» вместо исторических «layer»: в оригинале параметр
    /// назывался слоем (KEY_Cur_Layer), но по факту это канал подсветки.
    /// </summary>
    private async void FlashLed()
    {
        if (!_hid.IsConnected) { ShowFlash(false); return; }
        byte reportId = _state.ReportId;
        byte led = (byte)_currentLed;         // 1..3 — как KEY_Cur_Layer оригинала (там это называлось layer)
        byte mode = (byte)(_currentLed - 1);  // Led1→режим0, Led2→1, Led3→2
        bool ok = await RunFlashAsync(LangService.T("Flashing"), report =>
        {
            report(25, LangService.T("Writing led"));
            if (!_hid.Write(reportId, LedSelectPacket(led))) return false;
            report(60, LangService.T("Backlight mode"));
            var ledPkt = new byte[] { 176, (byte)((led << 4) | 8), mode, 0, 0, 0, 0, 0 };
            if (!_hid.Write(reportId, ledPkt)) return false;
            report(90, LangService.T("Flash save"));
            return _hid.Write(reportId, new byte[] { 0xAA, 0xA1 });
        });
        ShowFlash(ok, ok ? LangService.T("Led written") : null);
    }

    private static byte[] LedSelectPacket(byte led)
    {
        if (led == 0) led = 1;
        return new byte[] { 0xA1, led };
    }

    // ================= Заливка (Download) =================

    /// <summary>
    /// Собрать пакеты Download для заданного буфера слота — побайтово по
    /// Download_Click оригинала (декомпиляция оригинала (Download_Click)).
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
            packets.Add(LedSelectPacket((byte)_currentLed));
            data[1] = (byte)((_currentLed << 4) | type);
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
                        // независимая проверка протокола): прошивка трактует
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
    /// Собрать план «Записать» для всех назначенных кнопок (текущий слой):
    /// обходим слоты с непустым назначением по номеру.
    /// null — нечего заливать.
    /// </summary>
    private List<byte[]>? BuildFlashPlan()
    {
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
        return plan.Count == 0 ? null : plan;
    }

    /// <summary>Записать пакеты плана; report — прогресс (null — тихо).</summary>
    private bool WritePlan(List<byte[]> plan, Action<int, string>? report)
    {
        byte reportId = _state.ReportId;
        for (int i = 0; i < plan.Count; i++)
        {
            report?.Invoke((i + 1) * 100 / plan.Count,
                $"{LangService.T("Packet")} {i + 1}/{plan.Count}");
            if (!_hid.Write(reportId, plan[i])) return false;
        }
        return true;
    }

    /// <summary>
    /// «Записать» — заливает ВСЕ назначенные кнопки (текущий слой),
    /// одной операцией с общим прогрессом.
    /// </summary>
    private async void OnDownload()
    {
        if (!_hid.IsConnected) { ShowFlash(false); return; }

        var plan = BuildFlashPlan();
        if (plan is null)
        {
            ShowFlash(false, LangService.T("Nothing to write"));
            return;
        }

        bool ok = await RunFlashAsync(LangService.T("Flashing"), report => WritePlan(plan, report));
        if (ok) RememberFlashed();
        ShowFlash(ok);
    }

    /// <summary>
    /// Успешная заливка: запомнить залитый слой — в памяти (зелёная полоса),
    /// в пресете на диске (переживает перезапуск) и в базе «Сброса».
    /// </summary>
    private void RememberFlashed()
    {
        LayerService.MarkFlashed();
        UpdateLayerBar();
        if (_baseline is not null) _baseline.Flashed = LayerService.Flashed;
        string? name = _presetCombo.SelectedItem as string ?? _baseline?.Name;
        if (name is null) return;
        var p = PresetService.Get(CurrentDeviceType(), name);
        if (p is null) return;
        p.Flashed = LayerService.Flashed;
        PresetService.Put(CurrentDeviceType(), p);
    }

    /// <summary>
    /// Нажата глобальная горячая клавиша слоя: циклическое переключение на
    /// следующий РАЗРЕШЁННЫЙ слой + тихая заливка нового слоя на прибор.
    /// </summary>
    private void OnLayerHotkey()
    {
        if (IsDisposed) return;
        // WM_HOTKEY приходит в UI-поток окна — Invoke не нужен
        int next = LayerService.NextEnabled();
        if (next == 0) return;
        if (!SwitchLayer(next)) return;
        FlashLayerSilently();
    }

    /// <summary>Тихая заливка текущего слоя (без модального прогресса — окно может быть в трее).</summary>
    private void FlashLayerSilently()
    {
        if (!_hid.IsConnected) return;
        var plan = BuildFlashPlan();
        if (plan is null) return;               // пустой слой — нечего заливать
        bool ok = WritePlan(plan, null);
        if (ok) RememberFlashed();
        ShowFlash(ok);
    }

    /// <summary>
    /// «Сброс» — откат к последнему сохранённому состоянию (база-пресет сессии):
    /// база фиксируется при загрузке и при сохранении пресета. Базы нет
    /// (пресет не сохранялся) — просто сбросить всё.
    /// </summary>
    private void OnReset()
    {
        if (_baseline is not null)
        {
            LayerService.LoadFrom(_baseline);   // откат слоёв к базе-пресету (копиями)
            // состояние снова соответствует пресету — вернуть его в комбо,
            // если «Очистить» его снимал (событие выбора не дёргаем — уже загружено)
            if (_presetCombo.SelectedItem is null && _baseline.Name.Length > 0 &&
                _presetCombo.Items.Contains(_baseline.Name))
            {
                _comboGuard = true;
                _presetCombo.SelectedItem = _baseline.Name;
                _comboGuard = false;
            }
        }
        else
            LayerService.ResetDefaults();       // пресета не было — сбросить всё
        _state.LoadAll(LayerService.AssignmentsOf(LayerService.Current));
        _assignmentsDirty = false; // вернулись к базе (или в пустое состояние)
        UpdateKeyLabels();         // подписи и цвета перерисуются сами
        RefreshAssignment();       // подсветка каталога обновится
        UpdateLayerBar();
    }

    /// <summary>
    /// «Очистить» — сразу сбросить ВСЕ назначения: все слои пресета + текущий вид.
    /// Комбо предустроек очищается: состояние больше не соответствует пресету,
    /// иначе комбо «врало» (показывало пресет при пустом редакторе, повторный
    /// клик по тому же пункту не перезагружал его — событие не стреляет).
    /// </summary>
    private void OnClear()
    {
        LayerService.ResetDefaults();
        _state.LoadAll(new Dictionary<int, Assignment>());
        _comboGuard = true;
        _presetCombo.SelectedIndex = -1;
        _comboGuard = false;
        _assignmentsDirty = true; // очистка — тоже изменение
        UpdateKeyLabels();
        RefreshAssignment();
        UpdateLayerBar();
    }

    private void ShowFlash(bool ok, string? custom = null)
    {
        _flashLabel.Text = custom ?? LangService.T(ok ? "Download success" : "Download failed");
        _flashLabel.ForeColor = ok ? ThemeService.Success : ThemeService.Danger;
        _flashLabel.Visible = true;
        _flashTicks = 6; // ~6 с
    }

    /// <summary>
    /// Заливка с прогрессом в ПОДВАЛЕ (вместо модального окна): полоска по центру
    /// футера, окно заблокировано на время операции. work получает отчёт
    /// (процент 0–100, текст этапа) и возвращает успех; работает в фоне,
    /// UI живой — отчёты приходят через BeginInvoke.
    /// </summary>
    private async Task<bool> RunFlashAsync(string title, Func<Action<int, string>, bool> work)
    {
        _flashTicks = 0;
        _flashLabel.Visible = false;      // статус убираем — его место занимает прогресс
        _progressFill.Width = 0;
        _progressStage.Text = title;
        _progressStage.Visible = true;
        _progressTrack.Visible = true;
        Enabled = false;                  // блокировка UI, как у модального окна
        try
        {
            return await Task.Run(() =>
            {
                try { return work((p, s) => ReportProgress(p, s)); }
                catch { return false; }
            });
        }
        finally
        {
            Enabled = true;
            _progressStage.Visible = false;
            _progressTrack.Visible = false;
        }
    }

    /// <summary>Отчёт прогресса из фонового потока → в полоску в футере.</summary>
    private void ReportProgress(int percent, string stage)
    {
        try
        {
            if (!IsHandleCreated || IsDisposed) return;
            BeginInvoke(() =>
            {
                if (IsDisposed) return;
                _progressFill.Width = _progressTrack.ClientSize.Width * Math.Clamp(percent, 0, 100) / 100;
                _progressStage.Text = stage;
            });
        }
        catch { /* окно закрывается */ }
    }

    // ================= Слои =================

    /// <summary>
    /// Карточка слоёв над вкладками: 3 кнопки (текущая — акцентная заливка +
    /// зелёное подчёркивание снизу; выключенные — приглушённый текст) +
    /// галочка «Включить слой» справа (действует на выбранный слой).
    /// </summary>
    private void BuildLayerBar()
    {
        for (int i = 0; i < LayerService.Count; i++)
        {
            int idx = i + 1;
            var b = new Button
            {
                Size = new Size(90, 36),   // строка 23px при DPI 125% + отступы кнопки
                Location = new Point(6 + i * 98, 7),
                TabStop = false,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
            };
            b.Click += (_, _) => SwitchLayer(idx);
            // залитый на прибор слой — зелёная полоска снизу (это НЕ текущий
            // слой редактирования: тот подсвечивается акцентной заливкой)
            b.Paint += (_, e) =>
            {
                if (LayerService.IsFlashed(idx))
                {
                    using var brush = new SolidBrush(ThemeService.Success);
                    e.Graphics.FillRectangle(brush, 0, b.ClientSize.Height - 3, b.ClientSize.Width, 3);
                }
            };
            _layerButtons[i] = b;
            _layerBar.Controls.Add(b);
        }
        _layerEnabled.Location = new Point(700, 12);
        _layerEnabled.CheckedChanged += (_, _) =>
        {
            if (_comboGuard) return;
            LayerService.SetEnabled(LayerService.Current, _layerEnabled.Checked);
            UpdateLayerBar();
        };
        _layerBar.Controls.Add(_layerEnabled);
        // Anchor=Right на докинг-панели считает от ширины в момент добавления
        // (до докинга) и «уезжает» за пределы окна — позиционируем сами при ресайзе
        _layerBar.Resize += (_, _) => PlaceLayerCheck();
        PlaceLayerCheck();
        UpdateLayerBar();
    }

    /// <summary>Прижать галочку «Включить слой» к правому краю панели слоёв.</summary>
    private void PlaceLayerCheck()
    {
        _layerEnabled.Location = new Point(
            Math.Max(_layerBar.ClientSize.Width - _layerEnabled.Width - 16, 320), 12);
    }

    /// <summary>
    /// Переключить слой (клик по кнопке — только редактор; на устройство слой
    /// уходит по горячей клавише и по «Записать»). false — тот же слой.
    /// </summary>
    private bool SwitchLayer(int index)
    {
        if (!LayerService.SwitchTo(index, _state.SnapshotAll())) return false; // тот же слой
        _state.LoadAll(LayerService.AssignmentsOf(index));
        UpdateKeyLabels();
        RefreshAssignment();
        UpdateLayerBar();
        SetStatus(_hid.IsConnected); // статус не менялся, но на всякий случай перерисовать
        ShowLayerOverlay();          // всплывающий оверлей новой раскладки (0.0.3)
        return true;
    }

    /// <summary>
    /// Показать оверлей текущей раскладки (0.0.3): номер слоя, действия назначенных
    /// клавиш капсулой в строку и действия крутилок — по одной на строку. Вызывается
    /// при смене слоя и при запуске; настройки — вкладка «Оверлей» в настройках.
    /// </summary>
    private void ShowLayerOverlay()
    {
        if (!SettingsService.LayerOverlayOn) return;
        _layerOverlay ??= new LayerOverlayForm();

        // только назначенные: пустые («---») в оверлей не попадают;
        // глиф: кнопка = квадратик, поворот крутилки = кружок со стрелкой,
        // нажатие крутилки (Centre) = закрашенный кружок
        var keys = new List<(string Text, OverlayGlyph Glyph)>();
        for (int n = 1; n <= 12; n++)
        {
            string action = _state.Describe(n);
            if (action != "") keys.Add((LangService.T(action), OverlayGlyph.Key));
        }
        var enc = new List<(string Text, OverlayGlyph Glyph)>();
        for (int i = 0; i < 9; i++)
        {
            string action = _state.Describe(13 + i);
            if (action == "") continue;
            // i%3: 0=Left (поворот влево), 1=Centre (нажатие), 2=Right (поворот вправо)
            enc.Add((LangService.T(action), (i % 3) switch
            {
                0 => OverlayGlyph.TurnLeft,
                1 => OverlayGlyph.Press,
                _ => OverlayGlyph.TurnRight,
            }));
        }

        _layerOverlay.ShowLayer(
            LayerService.Current,
            keys,
            enc,
            SettingsService.OverlayOpacity,
            SettingsService.OverlayAnimate,
            SettingsService.OverlaySmooth,
            SettingsService.OverlayAnchor,
            SettingsService.OverlayOffX,
            SettingsService.OverlayOffY,
            MonitorOf(SettingsService.OverlayMonitor));
    }

    /// <summary>Монитор по DeviceName ("" и не найден → null = экран под курсором).</summary>
    private static Screen? MonitorOf(string deviceName)
    {
        foreach (var s in Screen.AllScreens)
            if (string.Equals(s.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase))
                return s;
        return null;
    }

    /// <summary>Перерисовать кнопки слоёв и галочку по текущему состоянию LayerService.</summary>
    private void UpdateLayerBar()
    {
        _comboGuard = true;
        for (int i = 0; i < _layerButtons.Length; i++)
        {
            int n = i + 1;
            bool current = n == LayerService.Current;
            bool enabled = LayerService.IsEnabled(n);
            var b = _layerButtons[i];
            b.Text = LangService.T($"Layer {n}");
            // выключенный слой — приглушённый текст; текущий — акцентная заливка
            ThemeService.StyleFlat(b,
                current ? ThemeService.KeySelected : ThemeService.MenuBg,
                !enabled ? ThemeService.TextSecondary
                    : current ? ThemeService.KeySelectedText : ThemeService.Text,
                current ? ThemeService.AccentHover : null);
            b.Invalidate(); // перерисовать зелёную полоску залитого слоя
        }
        _layerEnabled.Text = LangService.T("Allow layer");
        _layerEnabled.Checked = LayerService.IsEnabled(LayerService.Current);
        _comboGuard = false;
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
                    i == index ? ThemeService.AccentHover : null);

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

    /// <summary>
    /// Прижать группы крутилок K1–K3 к низу левой панели: нижний край K3 совпадает
    /// с нижним краем панели — а это тот же низ, что у блока модификаторов справа
    /// (Dock=Bottom): условная «линия по низу» идёт ровно, без ступеньки.
    /// При нехватке места (минимальное окно) — остаются на фиксированных позициях.
    /// </summary>
    private void LayoutEncoderGroups(Panel panel)
    {
        int y3 = Math.Max(panel.ClientSize.Height - _grpEnc[2].Height, 446);
        _grpEnc[2].Location = new Point(10, y3);
        _grpEnc[1].Location = new Point(10, y3 - 96);
        _grpEnc[0].Location = new Point(10, y3 - 192);
    }

    /// <summary>Ширины и позиции вкладок по фактическому тексту (при смене языка — заново).</summary>
    private void LayoutTabs()    {
        int x = 6;
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            var b = _tabButtons[i];
            if (b is null) continue;
            // замер по исходному тексту («&&» в Text = один «&» на экране)
            string plain = b.Text.Replace("&&", "&");
            int w = TextRenderer.MeasureText(plain, Font, Size.Empty, TextFormatFlags.SingleLine).Width + 28;
            if (w < 64) w = 64;
            b.Size = new Size(w, 34);
            b.Location = new Point(x, 5);
            x += w + 6;
        }
    }

    private void OnPageChanged()
    {
        _assignmentsDirty = true; // любое изменение назначения
        LayerService.StoreCurrent(_state.SnapshotAll()); // слой запоминает правку сразу
        UpdateKeyLabels();
        RefreshAssignment();
    }

    private void RefreshPage()
    {
        if (_tabIndex >= 0) ShowPage(_tabIndex);
    }

    /// <summary>
    /// Подсветка в каталоге: команды, входящие в назначение выбранной кнопки.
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
        BackColor = ThemeService.TextSecondary; // цвет контрастной рамки (1px через Padding)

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
        ThemeService.StyleFlat(_reset, ThemeService.KeyIdle);
        ThemeService.StyleFlat(_clear, ThemeService.KeyIdle);
        UpdateLedButtons();

        // прогресс заливки в футере — в цветах темы (рельса + акцентная заливка)
        _progressTrack.BackColor = ThemeService.KeyIdle;
        _progressFill.BackColor = ThemeService.Accent;
        _progressStage.ForeColor = ThemeService.TextSecondary;

        foreach (var c in new Control[] { _deviceCombo, _presetCombo })
            ThemeService.ApplyComboTheme((ComboBox)c);
        foreach (var b in new[] { _presetSave, _presetCreate, _presetDelete })
            ThemeService.StyleFlat(b, ThemeService.KeyIdle);

        _presetCaption.ForeColor = ThemeService.Text;

        // ---- title bar ----
        _titleBar.BackColor = ThemeService.MenuBg;
        _titleLabel.ForeColor = ThemeService.Text;
        foreach (var b in new[] { _btnSettings, _btnMin, _btnMax, _btnClose })
        {
            b.BackColor = ThemeService.MenuBg;
            b.ForeColor = ThemeService.Text;
            b.FlatAppearance.MouseOverBackColor = b == _btnClose ? ThemeService.Danger : ThemeService.MenuHover;
            b.FlatAppearance.MouseDownBackColor = b == _btnClose ? ThemeService.Danger : ThemeService.MenuHover;
            b.Invalidate(); // перерисовать глифы новым цветом
        }

        _page?.ApplyTheme();
        _mods?.ApplyTheme();
        UpdateLayerBar();   // кнопки слоёв в цветах темы
        RefreshAssignment(); // вернуть подсветку каталога после перекраски
    }

    private void ApplyLanguage()
    {
        _presetCaption.Text = LangService.T("Presets");
        // кнопки предустроек — подпись текстом (глифы убраны)
        _presetSave.Text = LangService.T("Save");
        _presetCreate.Text = LangService.T("Create");
        _presetDelete.Text = LangService.T("Delete");
        _download.Text = LangService.T("Download");
        _btnSettings.Text = LangService.T("Settings");
        _reset.Text = LangService.T("Reset");
        _clear.Text = LangService.T("Clear");
        for (int i = 0; i < _ledButtons.Length; i++)
            _ledButtons[i].Text = LangService.T($"Led{i + 1}");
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
        UpdateLayerBar(); // подписи кнопок слоёв и галочки

        // ---- пункты меню трея ----
        if (_trayRestore is not null) _trayRestore.Text = LangService.T("Restore");
        if (_trayExit is not null) _trayExit.Text = LangService.T("Exit");
    }
}
