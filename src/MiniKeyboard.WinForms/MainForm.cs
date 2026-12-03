using System.Runtime.InteropServices;
using System.Windows.Input;
using MiniKeyboard.Models;
using MiniKeyboard.Services;
using MiniKeyboard.ViewModels;
using MiniKeyboard.WinForms.Ui;

namespace MiniKeyboard.WinForms;

/// <summary>
/// Главное окно WinForms: кастомный заголовок, 3 колонки, подвал, оверлей-хост,
/// таймер устройства, Raw Input. Вёрстка — ручной OnResize (фиксированные колонки
/// 190 / * / 600 как в WPF-эталоне).
/// </summary>
public partial class MainForm : Form
{
    private const int HeaderH = 48;
    private const int FooterH = 52;
    private const int LeftW = 190;
    private const int RightW = 600;

    private readonly ThemeService _theme;
    private readonly WinFormsThemeService _themeUi;
    private readonly WinFormsUiDispatcher _dispatcher;
    private readonly MainViewModel _vm;
    private readonly System.Windows.Forms.Timer _timer;

    // шапка
    private Panel _header = null!;
    private Label _lblTitle = null!;
    private Label _lblVersion = null!;
    private ComboBox _deviceCombo = null!;
    private FlatButton _btnRefresh = null!;
    private Panel _statusDot = null!;
    private Label _deviceText = null!;
    private ComboBox _langCombo = null!;
    private FlatButton _btnTheme = null!;
    private FlatButton _btnMin = null!;
    private FlatButton _btnMax = null!;
    private FlatButton _btnClose = null!;

    // колонки
    private Panel _left = null!;
    private Panel _center = null!;
    private Panel _right = null!;

    // левая колонка
    private Label _lblProjects = null!;
    private FlatButton _btnAddProj = null!;
    private FlatButton _btnDelProj = null!;
    private ProjectsList _projectsList = null!;
    private CardPanel _passport = null!;
    private Label _ppTitle = null!;
    private readonly List<Label> _ppKeys = new();   // ключи паспорта («Шаблон:» …)
    private readonly List<Label> _ppValues = new(); // значения паспорта
    private Label _lblPalette = null!;
    private PalettePanel _palette = null!;
    private CardPanel _hotkeys = null!;
    private Label _hkTitle = null!;
    private Label _hkText = null!;

    // подвал
    private Panel _footer = null!;
    private Label _status = null!;
    private readonly List<FlatButton> _footerBtns = new();

    // центр: слои + сетка + поле
    private Label _lblLayer = null!;
    private readonly ChipButton[] _layerChips = new ChipButton[3];
    private FlatButton _btnClearLayer = null!;
    private Label _dirtyBadge = null!;
    private Label _lblGrid = null!;
    private FlatSlider _gridSlider = null!;
    private Label _gridValue = null!;
    private FieldCanvas _field = null!;

    // правая колонка
    private Label _assignTitle = null!;
    private Label _assignInfo = null!;
    private Label _assignAction = null!;
    private FlatButton _btnClearAction = null!;
    private Panel[] _trigRows = Array.Empty<Panel>();       // MK-12: строки-триггеры ●/↺/↻
    private Label[] _trigTitles = Array.Empty<Label>();
    private Label[] _trigActions = Array.Empty<Label>();
    private Label _obsTitle = null!;
    private Label _obsLine = null!;
    private Label _obsVerdict = null!;
    private readonly RadioButton[] _catTabs = new RadioButton[4];
    private TextBox _keyFilter = null!;
    private CatalogPanel _catalog = null!;

    // оверлей
    private Panel _overlay = null!;
    private Panel _card = null!;
    private Label _ovTitle = null!;
    private Panel _createPanel = null!;
    private TextBox _txtName = null!;
    private ThemedListBox _lstTpl = null!;
    private Label _ovMsg = null!;
    private TextBox _ovFlash = null!;
    private Panel _historyPanel = null!;
    private ThemedListBox _lstHistory = null!;
    private FlatButton _btnLoadSnap = null!;
    private FlatButton _btnPrimary = null!;
    private FlatButton _btnDanger = null!;
    private FlatButton _btnCancel = null!;

    // шрифты (общие, освобождаются при закрытии)
    private readonly Font _fontTitle = new("Segoe UI", 13.5f, FontStyle.Bold);
    private readonly Font _fontSection = new("Segoe UI", 11.25f, FontStyle.Bold);
    private readonly Font _fontCaption = new("Segoe UI", 9f); // MK-13: было 8.25 — мелкий текст

    private readonly List<(Control Ctrl, string? Back, string? Fore)> _themed = new();
    private readonly List<(Button Btn, ICommand Cmd)> _bindings = new();
    private readonly ToolTip _tip = new() { InitialDelay = 400, AutoPopDelay = 8000 };
    private bool _syncing;

    public MainForm()
    {
        _theme = new ThemeService();
        _themeUi = new WinFormsThemeService(_theme);
        WinFormsThemeService.Current = _themeUi; // до создания FlatButton
        _dispatcher = new WinFormsUiDispatcher(this);
        _vm = new MainViewModel(_dispatcher, _theme);

        // ---- свойства окна ----
        Text = "MiniKeyboard 0.1.0";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1120, 720);
        Size = new Size(1280, 800);
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.75f);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

        BuildHeader();
        BuildBody();
        BuildLeftColumn();
        BuildCenter();
        BuildRight();
        BuildFooter();
        BuildOverlay();
        LayoutParts();

        // ---- события VM ----
        _vm.PropertyChanged += OnVmPropertyChanged;
        _vm.RequestClose += Close;
        _vm.RequestExport += ExportDialog;
        _vm.RequestImport += ImportDialog;
        RelayCommand.RequerySuggested += OnRequery;
        LangService.Changed += ApplyLanguage;
        _theme.Changed += ApplyTheme;

        _deviceCombo.DataSource = _vm.Devices;
        _deviceCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing) return;
            if (_deviceCombo.SelectedItem is DeviceService.DeviceCandidate c) _vm.SelectedDevice = c;
        };

        // ---- таймер устройства ----
        _timer = new System.Windows.Forms.Timer { Interval = 1500 };
        _timer.Tick += (_, _) => _vm.TickDevice();
        _timer.Start();
        _vm.TickDevice();

        ApplyTheme();
        ApplyLanguage();
        UpdatePassport(); // первичное заполнение паспорта
        Storage.Log($"язык: Current={LangService.Current}, файлов={LangService.Languages.Count} ({string.Join(",", LangService.Languages.Select(l => l.Code))})");
    }

    // ================= Построение UI =================

    private void BuildHeader()
    {
        _header = new Panel { Height = HeaderH, BackColor = _themeUi.Get("B.TitleBar") };

        _lblTitle = new Label
        {
            Text = "⌨ MiniKeyboard",
            Font = _fontTitle,
            AutoSize = true,
            ForeColor = _themeUi.Get("B.Text"),
            BackColor = Color.Transparent,
        };
        _lblVersion = new Label
        {
            Text = "0.1.0",
            Font = _fontCaption,
            AutoSize = true,
            ForeColor = _themeUi.Get("B.TextSecondary"),
            BackColor = Color.Transparent,
        };

        _deviceCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 170,
            Height = 32,
            FlatStyle = FlatStyle.Flat,
            BackColor = _themeUi.Get("B.Input"),
            ForeColor = _themeUi.Get("B.Text"),
            Font = Font,
            DisplayMember = "Label",
            DrawMode = DrawMode.OwnerDrawFixed, // тёмная отрисовка списка
            AccessibleName = "Устройство", // MK-14: UIA
        };
        _deviceCombo.DrawItem += (_, e) =>
        {
            var t = WinFormsThemeService.Current;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            var bg = sel ? (t?.Get("B.Selection") ?? Color.FromArgb(36, 64, 110))
                : (t?.Get("B.Input") ?? Color.FromArgb(11, 18, 32));
            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);

            // e.Index < 0 → закрытая часть комбокса (иначе остаётся белой)
            string label = "";
            if (e.Index >= 0 && e.Index < _deviceCombo.Items.Count)
                label = (_deviceCombo.Items[e.Index] as DeviceService.DeviceCandidate)?.Label ?? "";
            else if (_deviceCombo.SelectedItem is DeviceService.DeviceCandidate dc)
                label = dc.Label;

            if (label.Length > 0)
                TextRenderer.DrawText(e.Graphics, label, e.Font, e.Bounds,
                    t?.Get("B.Text") ?? Color.FromArgb(230, 237, 247),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPadding | TextFormatFlags.HidePrefix);
        };

        _btnRefresh = new FlatButton { Style = FlatButton.Variant.Default, Width = 32, Height = 32, Text = "↻", CornerRadius = 6 };
        Bind(_btnRefresh, _vm.RefreshDevicesCommand);
        TT(_btnRefresh, "Пересканировать устройства");

        _statusDot = new Panel { Size = new Size(8, 8) };
        _statusDot.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var b = new SolidBrush(_vm.DeviceOk ? _themeUi.Get("B.Success") : _themeUi.Get("B.Danger"));
            e.Graphics.FillEllipse(b, 0, 0, 7, 7);
        };

        _deviceText = new Label
        {
            Text = _vm.DeviceText,
            AutoSize = false,
            Width = 160, // MK-10: только статус («Подключено»/«Не подключено»), без имени
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = _themeUi.Get("B.Text"),
            BackColor = Color.Transparent,
            Font = Font,
        };
        TT(_deviceCombo, "Устройство (полное имя — в списке)"); // MK-10

        // язык — выпадающий список (в будущем можно добавить больше языков в langs/*.json)
        _langCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 110,
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = _themeUi.Get("B.Input"),
            ForeColor = _themeUi.Get("B.Text"),
            Font = Font,
            DisplayMember = "Name",
            DrawMode = DrawMode.OwnerDrawFixed,
            AccessibleName = "Язык интерфейса", // MK-14: UIA
        };
        _langCombo.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= _langCombo.Items.Count) return;
            var t = WinFormsThemeService.Current;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            var bg = sel ? (t?.Get("B.Selection") ?? Color.FromArgb(36, 64, 110))
                : (t?.Get("B.Input") ?? Color.FromArgb(11, 18, 32));
            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);
            var name = (LangService.Languages[e.Index] is var li) ? li.Name : "";
            TextRenderer.DrawText(e.Graphics, name, e.Font, e.Bounds,
                t?.Get("B.Text") ?? Color.FromArgb(230, 237, 247),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding | TextFormatFlags.HidePrefix);
        };
        foreach (var lang in LangService.Languages) _langCombo.Items.Add(lang);
        _langCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing) return;
            if (_langCombo.SelectedItem is LangService.LangInfo li) LangService.Select(li.Code);
        };
        TT(_langCombo, "Язык интерфейса (файлы в %APPDATA%\\MiniKeyboard\\langs)");

        _btnTheme = new FlatButton { Style = FlatButton.Variant.Ghost, Width = 34, Height = 32, Text = "◐", Font = new Font("Segoe UI", 10f) };
        Bind(_btnTheme, _vm.ThemeCommand);
        TT(_btnTheme, "Тёмная / светлая тема");

        _btnMin = new FlatButton { Style = FlatButton.Variant.TitleBar, Width = 46, Height = HeaderH, Text = "─" };
        _btnMin.Click += (_, _) => WindowState = FormWindowState.Minimized;
        TT(_btnMin, "Свернуть");

        _btnMax = new FlatButton { Style = FlatButton.Variant.TitleBar, Width = 46, Height = HeaderH, Text = "□" };
        _btnMax.Click += (_, _) => ToggleMaximize();
        TT(_btnMax, "Развернуть / восстановить");

        _btnClose = new FlatButton { Style = FlatButton.Variant.TitleBarClose, Width = 46, Height = HeaderH, Text = "✕" };
        _btnClose.Click += (_, _) => Close();
        TT(_btnClose, "Закрыть");

        _header.Controls.AddRange(new Control[]
        {
            _lblTitle, _lblVersion, _deviceCombo, _btnRefresh, _statusDot, _deviceText,
            _langCombo, _btnTheme, _btnMin, _btnMax, _btnClose,
        });

        // перетаскивание заголовка + двойной клик = максимизация
        _header.MouseDown += Header_MouseDown;
        _header.MouseDoubleClick += (_, _) => ToggleMaximize();

        Controls.Add(_header);
    }

    private void BuildBody()
    {
        _left = new Panel { BackColor = _themeUi.Get("B.WindowBg"), Padding = new Padding(12, 12, 0, 12) };
        _center = new Panel { BackColor = _themeUi.Get("B.WindowBg"), Padding = new Padding(12) };
        _right = new Panel { BackColor = _themeUi.Get("B.WindowBg"), Padding = new Padding(0, 12, 12, 12) };

        Controls.Add(_left);
        Controls.Add(_center);
        Controls.Add(_right);
    }

    private void BuildLeftColumn()
    {
        // ---- ПРОЕКТЫ ----
        _lblProjects = MakeSectionLabel("ПРОЕКТЫ");
        _btnAddProj = new FlatButton { Style = FlatButton.Variant.Default, Width = 34, Height = 34, Text = "＋" };
        _btnAddProj.Click += (_, _) =>
        {
            if (_vm.AddProjectCommand.CanExecute(null)) _vm.AddProjectCommand.Execute(null);
        };
        TT(_btnAddProj, "Новый проект");
        _btnDelProj = new FlatButton { Style = FlatButton.Variant.Ghost, Width = 34, Height = 34, Text = "−" };
        Bind(_btnDelProj, _vm.DeleteProjectCommand);
        TT(_btnDelProj, "Удалить выбранный проект");

        _projectsList = new ProjectsList();
        _projectsList.AccessibleName = "Список проектов"; // MK-14: UIA-имя
        _projectsList.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing) return;
            if (_projectsList.SelectedItem is ProjectItemVM p) _vm.SelectedProjectItem = p;
        };

        // ---- СВОДКА (бывш. ПАСПОРТ) ----
        _passport = new CardPanel();
        _ppTitle = MakeSectionLabel("СВОДКА");
        _passport.Controls.Add(_ppTitle);
        // как в WPF: ключи только у первых двух строк, остальные — на всю ширину
        string[] ppKeys = { "Шаблон:", "Назначено:" };
        foreach (var key in ppKeys)
        {
            var lbl = new Label
            {
                Font = _fontCaption,
                AutoSize = true,
                ForeColor = _themeUi.Get("B.TextSecondary"),
                BackColor = Color.Transparent,
            };
            T(lbl, key);
            _passport.Controls.Add(lbl);
            _ppKeys.Add(lbl);
        }
        for (int i = 0; i < 6; i++)
        {
            var val = new Label
            {
                Text = "—",
                Font = _fontCaption,
                AutoSize = false,
                AutoEllipsis = true,
                ForeColor = _themeUi.Get("B.Text"),
                BackColor = Color.Transparent,
            };
            _passport.Controls.Add(val);
            _ppValues.Add(val);
        }

        // MK-16: привязка проекта к устройству — контекстное меню по строке «Привязка»
        var bindMenu = new ContextMenuStrip { BackColor = Color.FromArgb(14, 22, 40), ForeColor = Color.FromArgb(230, 237, 247) };
        var miBind = new ToolStripMenuItem(LangService.T("Привязать к выбранному устройству"));
        miBind.Click += (_, _) => _vm.BindToSelectedDevice();
        var miUnbind = new ToolStripMenuItem(LangService.T("Снять привязку по серийнику"));
        miUnbind.Click += (_, _) => _vm.UnbindDevice();
        bindMenu.Items.Add(miBind);
        bindMenu.Items.Add(miUnbind);
        bindMenu.Opening += (_, _) =>
        {
            miBind.Enabled = _vm.IsProjectLoaded && _vm.SelectedDevice is not null;
            miUnbind.Enabled = _vm.IsProjectLoaded;
        };
        _ppValues[3].ContextMenuStrip = bindMenu;
        _ppValues[3].Cursor = Cursors.Hand;
        TT(_ppValues[3], "Привязка проекта к устройству — правый клик");

        // ---- ДОСТУПНЫЕ КНОВКИ (бывш. ПАЛИТРА) ----
        _lblPalette = MakeSectionLabel("ДОСТУПНЫЕ КНОВКИ");
        _palette = new PalettePanel();
        _palette.TileDoubleClicked += id => _vm.AddControlFromPalette(id);

        // ---- ГОРЯЧИЕ КЛАВИШИ ----
        _hotkeys = new CardPanel();
        _hkTitle = MakeSectionLabel("ГОРЯЧИЕ КЛАВИШИ");
        _hkText = new Label
        {
            Font = _fontCaption,
            AutoSize = false,
            ForeColor = _themeUi.Get("B.TextSecondary"),
            BackColor = Color.Transparent,
        };
        T(_hkText, "Delete — удалить выбранное\n" +
                   "Ctrl+клик — выбрать несколько\n" +
                   "Ctrl+Z / Ctrl+Y — отмена / повтор\n" +
                   "Колесо — масштаб сетки\n" +
                   "СКМ — панорама поля\n" +
                   "Двойной клик — добавить из палитры");
        _hotkeys.Controls.Add(_hkTitle);
        _hotkeys.Controls.Add(_hkText);

        _left.Controls.AddRange(new Control[]
        {
            _lblProjects, _btnAddProj, _btnDelProj, _projectsList,
            _passport, _lblPalette, _palette, _hotkeys,
        });

        // подписки на коллекции VM
        _vm.Projects.CollectionChanged += (_, _) => RefreshProjects();
        _vm.Palette.CollectionChanged += (_, _) => _palette.SetItems(_vm.Palette);
        // перетащили элемент поля в палитру → удаление (как в WPF)
        _palette.FieldDropped += item => _vm.RemoveControlFromField(item.Model.Id);
        RefreshProjects();
        _palette.SetItems(_vm.Palette);
    }

    private Label MakeSectionLabel(string text)
    {
        var lbl = new Label
        {
            Font = _fontSection,
            AutoSize = true,
            ForeColor = _themeUi.Get("B.Text"),
            BackColor = Color.Transparent,
        };
        T(lbl, text); // с регистрацией перевода
        return lbl;
    }

    /// <summary>
    /// Заголовок секции в узкой колонке: если не влезает — ellipsis + тултип
    /// с полным текстом (MK-09.4). Работает и после смены языка.
    /// </summary>
    private void FitSectionLabel(Label lbl, int w)
    {
        if (w <= 0) return;
        if (lbl.AutoSize && lbl.PreferredSize.Width > w)
        {
            int h = lbl.Height;
            lbl.AutoSize = false;
            lbl.AutoEllipsis = true;
            lbl.Height = h;
        }
        if (!lbl.AutoSize)
        {
            lbl.Width = w;
            _tip.SetToolTip(lbl, lbl.Text); // полный текст по наведению
        }
    }

    private void RefreshProjects()
    {
        _syncing = true;
        try
        {
            _projectsList.BeginUpdate();
            _projectsList.Items.Clear();
            foreach (var p in _vm.Projects) _projectsList.Items.Add(p);
            if (_vm.SelectedProjectItem is not null)
                _projectsList.SelectedItem = _vm.SelectedProjectItem;
            _projectsList.EndUpdate();
        }
        finally { _syncing = false; }
    }

    private void BuildCenter()
    {
        // ---- строка слоёв ----
        _lblLayer = MakeSectionLabel("Слой:");
        _lblLayer.Font = Font;
        for (int i = 0; i < 3; i++)
        {
            int layer = i + 1;
            var chip = new ChipButton { Width = 76, Height = 28, Font = Font };
            T(chip, $"Слой {layer}"); // MK-08: «Слой 1» / «Layer 1» — через словарь
            chip.Click += (_, _) =>
            {
                if (_vm.SetLayerCommand.CanExecute(layer)) _vm.SetLayerCommand.Execute(layer);
                SyncLayerChips();
            };
            _layerChips[i] = chip;
            _center.Controls.Add(chip);
        }
        _btnClearLayer = new FlatButton { Style = FlatButton.Variant.Ghost, Height = 28, Width = 130, Font = Font };
        T(_btnClearLayer, "✕ Очистить слой");
        Bind(_btnClearLayer, _vm.ClearLayerCommand);
        TT(_btnClearLayer, "Удалить все назначения текущего слоя");

        _dirtyBadge = new Label
        {
            Font = _fontCaption,
            AutoSize = true,
            ForeColor = _themeUi.Get("B.Warning"),
            BackColor = Color.Transparent,
            Text = "",
        };

        _center.Controls.AddRange(new Control[] { _lblLayer, _btnClearLayer, _dirtyBadge });

        // ---- строка масштаба (MK-29: ползунок = зум, не размер сетки) ----
        _lblGrid = MakeSectionLabel("Масштаб:");
        _lblGrid.Font = Font;
        _gridSlider = new FlatSlider { Width = 240 };
        TT(_gridSlider, "Масштаб отображения — раскладку не меняет. Размер сетки — правый клик по полю");
        _gridSlider.ValueChanged += () =>
        {
            // MK-29: ползунок = масштаб отображения (проект не меняется)
            _syncing = true;
            try { _vm.ZoomIndex = _gridSlider.Value; }
            finally { _syncing = false; }
            _gridValue.Text = _vm.ZoomPercent;
            _field?.Recalculate();
        };
        _gridValue = new Label
        {
            Font = Font,
            AutoSize = true,
            ForeColor = _themeUi.Get("B.Text"),
            BackColor = Color.Transparent,
            Text = _vm.ZoomPercent,
        };
        _center.Controls.AddRange(new Control[] { _lblGrid, _gridSlider, _gridValue });

        // ---- поле ----
        _field = new FieldCanvas(_vm);
        _field.AccessibleName = "Поле раскладки"; // MK-14: UIA
        _center.Controls.Add(_field);

        SyncLayerChips();
    }

    private void SyncLayerChips()
    {
        _syncing = true;
        try
        {
            _layerChips[0].Checked = _vm.IsLayer1;
            _layerChips[1].Checked = _vm.IsLayer2;
            _layerChips[2].Checked = _vm.IsLayer3;
            foreach (var c in _layerChips) c.Invalidate();
        }
        finally { _syncing = false; }
    }

    private bool _badgeCompact; // MK-09.6: узкая строка → бейдж без текста

    /// <summary>Клик по строке-триггеру → выбор триггера (MK-12).</summary>
    private void SelectTriggerRow(int idx)
    {
        var trgs = _vm.SelectedTriggers;
        if (trgs is null || idx < 0 || idx >= trgs.Count) return;
        _vm.SelectTrigger(trgs[idx]);
    }

    /// <summary>Обновить панель строк-триггеров: видимость, подписи, подсветка, цвет действия (MK-12).</summary>
    private void UpdateTriggerRows()
    {
        var trgs = _vm.SelectedTriggers;
        var sel = trgs is null ? null : _vm.SelectedTriggerId;
        for (int i = 0; i < _trigRows.Length; i++)
        {
            bool show = trgs is not null && i < trgs.Count;
            _trigRows[i].Visible = show;
            if (!show || trgs is null) continue;

            var trg = trgs[i];
            _trigTitles[i].Text = LangService.T(trg.Title);
            _trigActions[i].Text = trg.ActionText;
            _trigActions[i].ForeColor = trg.IsConfigured
                ? _themeUi.Get("B.Success") : _themeUi.Get("B.TextSecondary");
            bool active = trg.TriggerId == sel;
            _trigRows[i].BackColor = active
                ? _themeUi.Get("B.Selection") : _themeUi.Get("B.Input");
            _trigTitles[i].ForeColor = active
                ? _themeUi.Get("B.Text") : _themeUi.Get("B.TextSecondary");
        }
    }

    /// <summary>Бейдж «есть изменения»: полный текст, либо «●» при нехватке места (MK-09.6).</summary>
    private void UpdateDirtyBadge(bool compact)
    {
        _badgeCompact = compact;
        _dirtyBadge.Text = _vm.DirtyBadgeText == "" ? ""
            : compact ? "●" : _vm.DirtyBadgeText;
        _tip.SetToolTip(_dirtyBadge, compact ? LangService.T("● есть изменения") : "");
    }

    private void BuildRight()
    {
        // ---- карточка «НАЗНАЧЕНИЕ» ----
        var assignCard = new CardPanel();
        _assignTitle = MakeSectionLabel("НАЗНАЧЕНИЕ");        _assignInfo = new Label
        {
            Font = _fontCaption,
            AutoSize = false,
            Height = 16,
            ForeColor = _themeUi.Get("B.TextSecondary"),
            BackColor = Color.Transparent,
            Text = _vm.SelectedInfoText,
        };
        _assignAction = new Label
        {
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            AutoSize = false,
            Height = 38,
            ForeColor = _themeUi.Get("B.Text"),
            BackColor = _themeUi.Get("B.Input"),
            BorderStyle = BorderStyle.FixedSingle,
            Text = _vm.SelectedActionText,
            Padding = new Padding(8, 6, 8, 6),
        };
        _btnClearAction = new FlatButton { Style = FlatButton.Variant.Ghost, Height = 26, Width = 140, Font = Font };
        T(_btnClearAction, "Очистить действие");
        Bind(_btnClearAction, _vm.ClearActionCommand);

        // ---- MK-12: панель строк-триггеров ●/↺/↻: название + назначенное действие ----
        // (клик = выбор триггера; активная строка подсвечена; действие — зелёным если назначено)
        _trigRows = new Panel[3];
        _trigTitles = new Label[3];
        _trigActions = new Label[3];
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var row = new Panel
            {
                Height = 30,
                Visible = false,
                BackColor = _themeUi.Get("B.Input"),
                BorderStyle = BorderStyle.FixedSingle,
                Cursor = Cursors.Hand,
            };
            var title = new Label
            {
                Font = Font,
                AutoSize = true,
                ForeColor = _themeUi.Get("B.TextSecondary"),
                BackColor = Color.Transparent,
                Location = new Point(8, 6),
            };
            var action = new Label
            {
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = _themeUi.Get("B.TextSecondary"),
                BackColor = Color.Transparent,
            };
            row.Controls.Add(title);
            row.Controls.Add(action);
            void SelectRow(object? s, EventArgs e) => SelectTriggerRow(idx);
            row.Click += SelectRow;
            title.Click += SelectRow;
            action.Click += SelectRow;
            _trigRows[i] = row;
            _trigTitles[i] = title;
            _trigActions[i] = action;
            assignCard.Controls.Add(row);
        }

        // сверка с устройством
        var obsCard = new Panel { BackColor = _themeUi.Get("B.Input"), BorderStyle = BorderStyle.FixedSingle };
        _obsTitle = new Label
        {
            Font = new Font(Font.FontFamily, 9f, FontStyle.Bold),
            AutoSize = true,
            ForeColor = _themeUi.Get("B.Text"),
            BackColor = Color.Transparent,
        };
        T(_obsTitle, "СВЕРКА С УСТРОЙСТВОМ");
        _obsLine = new Label
        {
            Font = _fontCaption,
            AutoSize = false,
            Height = 14,
            ForeColor = _themeUi.Get("B.TextSecondary"),
            BackColor = Color.Transparent,
            Text = "",
        };
        _obsVerdict = new Label
        {
            Font = new Font(Font.FontFamily, 9f, FontStyle.Bold),
            AutoSize = false,
            Height = 14,
            ForeColor = _themeUi.Get("B.Success"),
            BackColor = Color.Transparent,
            Text = "",
        };
        obsCard.Controls.AddRange(new Control[] { _obsTitle, _obsLine, _obsVerdict });
        assignCard.Controls.AddRange(new Control[] { _assignTitle, _assignInfo, _assignAction, _btnClearAction, obsCard });
        _right.Controls.Add(assignCard);

        // ---- категории ----
        string[] cats = { "Клавиши", "Медиа", "Мышь", "LED" };
        string[] tags = { "Keys", "Media", "Mouse", "Led" };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var rb = new RadioButton
            {
                Tag = tags[i],
                Font = Font,
                AutoSize = true,
                ForeColor = _themeUi.Get("B.TextSecondary"),
                BackColor = _themeUi.Get("B.WindowBg"),
                FlatStyle = FlatStyle.Flat,
                Appearance = Appearance.Button,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 8, 0),
                Padding = new Padding(10, 6, 10, 6),
            };
            T(rb, cats[i]);
            rb.FlatAppearance.BorderColor = _themeUi.Get("B.Outline");
            rb.FlatAppearance.BorderSize = 1;
            rb.Click += (_, _) =>
            {
                if (_syncing) return;
                _vm.SetCategory((string)rb.Tag!);
                SyncCategoryTabs();
                _keyFilter.Visible = _vm.KeysVisible;
                _catalog.PerformLayout();
                _catalog.Invalidate();
            };
            _catTabs[i] = rb;
            _right.Controls.Add(rb);
        }

        // ---- фильтр клавиш ----
        _keyFilter = new TextBox
        {
            Font = Font,
            Height = 30,
            BackColor = _themeUi.Get("B.Input"),
            ForeColor = _themeUi.Get("B.Text"),
            BorderStyle = BorderStyle.FixedSingle,
            Visible = true,
            AccessibleName = "Поиск клавиши", // MK-14: UIA
        };
        _keyFilter.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            _vm.KeyFilter = _keyFilter.Text;
            _catalog.Invalidate();
        };
        _right.Controls.Add(_keyFilter);

        // ---- каталог ----
        _catalog = new CatalogPanel(_vm);
        _right.Controls.Add(_catalog);

        SyncCategoryTabs();
    }

    private void SyncCategoryTabs()
    {
        _syncing = true;
        try
        {
            foreach (var rb in _catTabs)
            {
                bool isChecked = (string)rb.Tag! == _vm.Category;
                rb.Checked = isChecked;
                rb.BackColor = isChecked ? _themeUi.Get("B.Selection") : _themeUi.Get("B.WindowBg");
                rb.ForeColor = isChecked ? _themeUi.Get("B.Text") : _themeUi.Get("B.TextSecondary");
                rb.FlatAppearance.BorderColor = isChecked
                    ? _themeUi.Get("B.Primary") : _themeUi.Get("B.Outline");
                rb.Invalidate();
            }
        }
        finally { _syncing = false; }
    }

    private void BuildFooter()
    {
        _footer = new Panel { Height = FooterH, BackColor = _themeUi.Get("B.TitleBar") };

        // кнопки слева (порядок как в WPF): заливка, отмена/повтор, экспорт/импорт, сброс, история
        var btnSave = MakeFooterBtn("💾 Сохранить и залить", FlatButton.Variant.Primary, 205, _vm.SaveAndFlashCommand);
        TT(btnSave, "Сохранить проект и отправить раскладку на устройство (сначала покажет план заливки)");
        var btnUndo = MakeFooterBtn("↶ Отмена", FlatButton.Variant.Default, 90, _vm.UndoCommand);
        TT(btnUndo, "Ctrl+Z — отменить последнее действие");
        var btnRedo = MakeFooterBtn("↷ Повтор", FlatButton.Variant.Default, 90, _vm.RedoCommand);
        TT(btnRedo, "Ctrl+Y / Ctrl+Shift+Z — вернуть");
        var btnExport = MakeFooterBtn("⬆ Экспорт", FlatButton.Variant.Ghost, 96, _vm.ExportProjectCommand);
        TT(btnExport, "Сохранить копию проекта в файл");
        var btnImport = MakeFooterBtn("⬇ Импорт", FlatButton.Variant.Ghost, 90, _vm.ImportProjectCommand);
        TT(btnImport, "Загрузить проект из файла");
        var btnReset = MakeFooterBtn("↩", FlatButton.Variant.Ghost, 36, _vm.ResetCommand);
        TT(btnReset, "Откат к последней сохранённой конфигурации");
        var btnHistory = MakeFooterBtn("🕘 История", FlatButton.Variant.Ghost, 96, _vm.ShowHistoryCommand);
        TT(btnHistory, "Снапшоты прошитых конфигураций");

        _status = new Label
        {
            Text = _vm.StatusLine,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = _themeUi.Get("B.TextSecondary"),
            BackColor = Color.Transparent,
            Font = _fontCaption,
            AutoEllipsis = true,
        };
        _footer.Controls.Add(_status);
        Controls.Add(_footer);
    }

    private FlatButton MakeFooterBtn(string text, FlatButton.Variant variant, int width, ICommand cmd)
    {
        var btn = new FlatButton { Style = variant, Height = 34, Width = width, Font = Font };
        T(btn, text);          // текст + регистрация перевода
        btn.Tag = text;        // оригинал для ApplyStaticTexts
        Bind(btn, cmd);
        _footerBtns.Add(btn);
        _footer.Controls.Add(btn);
        return btn;
    }

    private void BuildOverlay()
    {
        _overlay = new Panel { Visible = false, BackColor = Color.FromArgb(204, 7, 12, 22) };

        _card = new Panel { BackColor = _themeUi.Get("B.Surface"), Padding = new Padding(22) };

        _ovTitle = new Label { Font = _fontSection, AutoSize = true, ForeColor = _themeUi.Get("B.Text"), BackColor = Color.Transparent };

        // --- форма создания проекта ---
        _createPanel = new Panel { Visible = false, BackColor = Color.Transparent };
        var lblName = new Label { Font = _fontCaption, AutoSize = true, ForeColor = _themeUi.Get("B.TextSecondary"), BackColor = Color.Transparent };
        T(lblName, "Имя проекта");
        _txtName = new TextBox { Height = 30, Font = Font, BackColor = _themeUi.Get("B.Input"), ForeColor = _themeUi.Get("B.Text"), BorderStyle = BorderStyle.FixedSingle };
        _txtName.TextChanged += (_, _) => { if (!_syncing) _vm.NewProjectName = _txtName.Text; };
        var lblTpl = new Label { Font = _fontCaption, AutoSize = true, ForeColor = _themeUi.Get("B.TextSecondary"), BackColor = Color.Transparent };
        T(lblTpl, "Шаблон устройства (можно без шаблона)");
        _lstTpl = new ThemedListBox { Height = 130, Font = Font, BorderStyle = BorderStyle.FixedSingle, DisplayMember = "Name", TranslateItems = true };
        _lstTpl.ApplyTheme();
        _lstTpl.SelectedIndexChanged += (_, _) => { if (!_syncing && _lstTpl.SelectedItem is DeviceTemplate t) _vm.SelectedNewTemplate = t; };
        // MK-15: редактор шаблонов устройств
        var btnTplEditor = new Button
        {
            Text = LangService.T("⚙ Редактор шаблонов"),
            Height = 26,
            FlatStyle = FlatStyle.Flat,
            BackColor = _themeUi.Get("B.Input"),
            ForeColor = _themeUi.Get("B.Text"),
            Font = _fontCaption,
            Cursor = Cursors.Hand,
        };
        btnTplEditor.FlatAppearance.BorderColor = _themeUi.Get("B.Outline");
        _btnTplEditor = btnTplEditor; // MK-41: для пересчёта при смене языка
        btnTplEditor.Click += (_, _) =>
        {
            using var dlg = new TemplateEditorForm();
            dlg.ShowDialog(this);
            // шаблоны могли измениться — перечитать в VM нельзя (readonly), пересоздадим список
            _vm.ReloadTemplates();
            _syncing = true;
            try
            {
                _lstTpl.DataSource = null;
                _lstTpl.DataSource = _vm.NewTemplates;
            }
            finally { _syncing = false; }
        };
        _createPanel.Controls.AddRange(new Control[] { lblName, _txtName, lblTpl, _lstTpl, btnTplEditor });

        // --- текстовые оверлеи (удаление/закрытие) ---
        _ovMsg = new Label { Visible = false, Font = Font, ForeColor = _themeUi.Get("B.Text"), BackColor = Color.Transparent, AutoSize = false };

        // --- план заливки ---
        _ovFlash = new TextBox
        {
            Visible = false,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = _themeUi.Get("B.Input"),
            ForeColor = _themeUi.Get("B.Text"),
            Font = _fontCaption,
        };

        // --- история снапшотов ---
        _historyPanel = new Panel { Visible = false, BackColor = Color.Transparent };
        _lstHistory = new ThemedListBox { Height = 170, Font = Font, BorderStyle = BorderStyle.FixedSingle, DisplayMember = "Display" };
        _lstHistory.ApplyTheme();
        _btnLoadSnap = new FlatButton { Style = FlatButton.Variant.Default, Height = 30, Width = 110 };
        T(_btnLoadSnap, "Загрузить");
        _btnLoadSnap.Click += (_, _) =>
        {
            if (_lstHistory.SelectedItem is SnapshotItemVM s)
                if (_vm.LoadSnapshotCommand.CanExecute(s.Path)) _vm.LoadSnapshotCommand.Execute(s.Path);
        };
        _historyPanel.Controls.AddRange(new Control[] { _lstHistory, _btnLoadSnap });

        // --- кнопки ---
        _btnPrimary = new FlatButton { Style = FlatButton.Variant.Primary, Height = 34, Width = 150 };
        Bind(_btnPrimary, _vm.ConfirmPrimaryCommand);
        _btnDanger = new FlatButton { Style = FlatButton.Variant.Danger, Height = 34, Width = 160, Visible = false };
        Bind(_btnDanger, _vm.ConfirmDangerCommand);
        _btnCancel = new FlatButton { Style = FlatButton.Variant.Ghost, Height = 34, Width = 90 };
        T(_btnCancel, "Отмена");
        Bind(_btnCancel, _vm.CancelOverlayCommand);

        _card.Controls.AddRange(new Control[]
        {
            _ovTitle, _createPanel, _ovMsg, _ovFlash, _historyPanel,
            // MK-09.8: _btnLoadSnap ТОЛЬКО в _historyPanel — иначе WinForms reparent
            // переносит её в _card и она видна поверх заголовка оверлея
            _btnPrimary, _btnDanger, _btnCancel,
        });

        _overlay.Controls.Add(_card);
        Controls.Add(_overlay);
    }

    private void Bind(Button btn, ICommand cmd)
    {
        _bindings.Add((btn, cmd));
        btn.Enabled = cmd.CanExecute(null);
        btn.Click += (_, _) => { if (cmd.CanExecute(null)) cmd.Execute(null); };
    }

    // ================= Раскладка =================

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_header is null) return;
        LayoutParts();
    }

    private void LayoutParts()
    {
        int w = ClientSize.Width, h = ClientSize.Height;

        _header.SetBounds(0, 0, w, HeaderH);
        _footer.SetBounds(0, h - FooterH, w, FooterH);

        int bodyTop = HeaderH;
        int bodyH = h - HeaderH - FooterH;
        _left.SetBounds(0, bodyTop, LeftW, bodyH);
        _right.SetBounds(w - RightW, bodyTop, RightW, bodyH);
        _center.SetBounds(LeftW, bodyTop, w - LeftW - RightW, bodyH);

        _overlay.SetBounds(0, 0, w, h);

        LayoutHeader(w);
        LayoutFooter(w);
        LayoutOverlay();
        LayoutLeft();
        LayoutCenter();
        LayoutRight();
    }

    /// <summary>Явный порядок раскладки карточки «НАЗНАЧЕНИЕ» (MK-32).</summary>
    private IEnumerable<Control> LayoutOrder(Control card)
    {
        yield return _assignTitle;
        yield return _assignInfo;
        foreach (var row in _trigRows) yield return row;
        yield return _assignAction;
        yield return _btnClearAction;
        // сверка — последняя панель, не из числа строк-триггеров
        foreach (Control c in card.Controls)
            if (c is Panel && Array.IndexOf(_trigRows, c) < 0)
                yield return c;
    }

    /// <summary>Правая колонка: карточка назначения (фикс) → категории → фильтр → каталог (растёт).</summary>
    private void LayoutRight()
    {
        if (_catalog is null) return;
        int w = _right.ClientSize.Width;
        int h = _right.ClientSize.Height;
        if (w < 60 || h < 150) return;

        int y = 0;
        // карточка назначения + сверка — последовательная раскладка (MK-09.7:
        // кнопка очистки больше не перекрывается «СВЕРКОЙ», высота = фактической)
        int cardH;
        var card = _right.Controls.OfType<CardPanel>().FirstOrDefault();
        if (card is not null)
        {
            int pad = 10, cx = pad, cw = w - pad * 2;
            int cy = 8;
            // MK-32: явный порядок (порядок ControlCollection ненадёжен — строки-триггеры
            // добавлены в коллекцию раньше заголовка):
            // заголовок → инфо → строки триггеров → поле действия → очистка → сверка
            foreach (var c in LayoutOrder(card))
            {
                if (ReferenceEquals(c, _assignTitle)) { c.Location = new Point(cx, cy); cy += c.Height + 4; }
                else if (ReferenceEquals(c, _assignInfo)) { c.SetBounds(cx, cy, cw, 16); cy += 18; }
                else if (Array.IndexOf(_trigRows, c) is int ri && ri >= 0) // MK-12: строки-триггеры
                {
                    if (!c.Visible) continue;
                    c.SetBounds(cx, cy, cw, 30);
                    int tw = _trigTitles[ri].PreferredSize.Width + 8;
                    _trigTitles[ri].Location = new Point(8, 6);
                    _trigActions[ri].SetBounds(tw + 8, 4, Math.Max(40, cw - tw - 24), 22);
                    cy += 30 + 4;
                }
                else if (ReferenceEquals(c, _assignAction)) { c.SetBounds(cx, cy, cw, 38); cy += 44; }
                else if (ReferenceEquals(c, _btnClearAction)) { c.Location = new Point(cx, cy); cy += c.Height + 8; }
                else if (c is Panel obs) // сверка: только если есть что показывать
                {
                    obs.Visible = _obsLine.Text.Length > 0 || _obsVerdict.Text.Length > 0;
                    if (obs.Visible)
                    {
                        obs.SetBounds(cx, cy, cw, 56);
                        _obsTitle.Location = new Point(6, 5);
                        _obsLine.SetBounds(6, 22, obs.Width - 12, 16);
                        _obsVerdict.SetBounds(6, 39, obs.Width - 12, 16);
                        cy += 56 + 6;
                    }
                }
            }
            cardH = cy + 8;
            card.SetBounds(0, y, w, cardH);
            y += cardH + 8;
        }
        else cardH = 0;

        // категории — по ФАКТИЧЕСКОЙ высоте табов (MK-09.1: AutoSize + Padding ~47px,
        // раньше отступ 30+6 жал каталог внутрь табов)
        int tx = 0;
        int tabH = 30;
        foreach (var rb in _catTabs)
        {
            rb.Location = new Point(tx, y);
            tx += rb.PreferredSize.Width + 8;
            tabH = Math.Max(tabH, Math.Max(rb.Height, rb.PreferredSize.Height));
        }
        y += tabH + 6;

        // фильтр (только «Клавиши»)
        _keyFilter.Visible = _vm.KeysVisible;
        if (_keyFilter.Visible)
        {
            _keyFilter.SetBounds(0, y, w, 30);
            y += 30 + 6;
        }

        // каталог растёт
        _catalog.SetBounds(0, y, w, h - y);
        _catalog.PerformLayout();
        _catalog.Invalidate();
    }

    /// <summary>Центр: строка слоёв → строка сетки → поле (растёт).</summary>
    private void LayoutCenter()
    {
        if (_field is null) return;
        int w = _center.ClientSize.Width;
        int h = _center.ClientSize.Height;
        if (w < 60 || h < 120) return;

        int y = 0;
        // строка слоёв — адаптивная (MK-09.6): при 1120px центр ~330px,
        // всё подряд не влезает; жмём по приоритету: чипы > кнопка > подпись > бейдж
        int btnW = 130, chipGap = 6, chipW = 76;
        bool showLayerLabel = true;
        bool compactBadge = false;

        int RowNeed(int cw, bool lbl, bool fullBadge)
            => (lbl ? _lblLayer.Width + 8 : 0) + 3 * cw + 2 * chipGap + 8
               + (fullBadge ? Math.Max(_dirtyBadge.Width, 70) : 14) + 8 + btnW;

        if (RowNeed(chipW, showLayerLabel, true) > w) showLayerLabel = false;
        if (RowNeed(chipW, showLayerLabel, true) > w) compactBadge = true;
        if (RowNeed(60, showLayerLabel, compactBadge) > w) chipW = 60;
        if (RowNeed(chipW, showLayerLabel, compactBadge) > w) compactBadge = false; // бейдж — первым под нож

        _lblLayer.Visible = showLayerLabel;
        if (showLayerLabel) _lblLayer.Location = new Point(0, y + 5);
        int x = showLayerLabel ? _lblLayer.Right + 8 : 0;
        foreach (var chip in _layerChips)
        {
            chip.Width = chipW;
            chip.Location = new Point(x, y);
            x += chipW + chipGap;
        }

        // кнопка — всегда к правому краю; бейдж слева от неё (как в WPF)
        _btnClearLayer.Location = new Point(Math.Max(x, w - btnW), y);
        UpdateDirtyBadge(compactBadge);
        int badgeRight = _btnClearLayer.Left - 10;
        _dirtyBadge.Location = new Point(Math.Max(x, badgeRight - _dirtyBadge.Width), y + 6);
        y += 34 + 8;

        // строка сетки
        _lblGrid.Location = new Point(0, y + 3);
        _gridSlider.Location = new Point(_lblGrid.Right + 10, y);
        _gridValue.Location = new Point(Math.Min(_gridSlider.Right + 14, w - 60), y + 3);
        y += 30 + 8;

        // поле
        _field.SetBounds(0, y, w, h - y);
        _field.Recalculate();
    }

    /// <summary>Левая колонка сверху вниз: ПРОЕКТЫ → список → СВОДКА → ДОСТУПНЫЕ КНОВКИ → плитки → ГОРЯЧИЕ КЛАВИШИ.</summary>
    private void LayoutLeft()
    {
        if (_projectsList is null) return;
        int w = _left.ClientSize.Width;
        int h = _left.ClientSize.Height;
        if (w < 40 || h < 300) return;

        int y = 0;
        _lblProjects.Location = new Point(0, y); y += _lblProjects.Height + 6;
        FitSectionLabel(_lblProjects, w); // MK-09.4
        _btnAddProj.Location = new Point(0, y);
        _btnDelProj.Location = new Point(40, y);
        y += 34 + 10;
        int listTop = y;

        // снизу вверх: горячие клавиши → плитки палитры → подпись «ДОСТУПНЫЕ КНОВКИ»
        int hkH = 180; // MK-40: было 245 — текст влезает, освобождено место палитре
        int hkY = h - hkH;
        _hotkeys.SetBounds(0, hkY, w, hkH);
        _hkTitle.Location = new Point(10, 8);
        FitSectionLabel(_hkTitle, w - 20); // MK-09.4 (в EN HOTKEYS переносился на 2 строки)
        _hkText.SetBounds(10, 8 + _hkTitle.Height + 4, w - 20, hkH - _hkTitle.Height - 20);

        const int palH = 164; // MK-40: 2 ряда плиток (76+6) — mini3-enc виден целиком
        int palTop = hkY - 8 - palH;
        _palette.SetBounds(0, palTop, w, palH);
        _palette.Invalidate(); // индикатор прокрутки пересчитывается от новой высоты
        int palLabelH = _lblPalette.Height;
        _lblPalette.Location = new Point(0, palTop - 6 - palLabelH);
        FitSectionLabel(_lblPalette, w); // MK-09.4

        // паспорт — фиксирован над подписью палитры
        int ppH = 150;
        int ppY = _lblPalette.Top - 8 - ppH;
        _passport.SetBounds(0, ppY, w, ppH);
        LayoutPassport();

        // список проектов растёт между кнопками и паспортом
        int listH = Math.Max(60, ppY - 8 - listTop);
        _projectsList.SetBounds(0, listTop, w, listH);
    }

    /// <summary>Раскладка паспорта: заголовок; 2 строки «ключ+значение»; 4 строки на всю ширину.</summary>
    private void LayoutPassport()
    {
        int pad = 10;
        int w = _passport.ClientSize.Width;
        _ppTitle.Location = new Point(pad, 8);
        FitSectionLabel(_ppTitle, w - pad * 2); // MK-09.4
        int y = 8 + _ppTitle.Height + 6;
        int rowH = 16;

        // строки 0-1: ключ слева, значение справа
        for (int i = 0; i < _ppKeys.Count; i++)
        {
            _ppKeys[i].Location = new Point(pad, y);
            _ppValues[i].SetBounds(pad + 76, y, w - pad - 76 - pad, rowH);
            y += rowH + 2;
        }
        // строки 2-5: на всю ширину
        for (int i = _ppKeys.Count; i < _ppValues.Count; i++)
        {
            _ppValues[i].SetBounds(pad, y, w - 2 * pad, rowH);
            y += rowH + 2;
        }
    }

    private void LayoutHeader(int w)
    {
        // слева: логотип + версия
        _lblTitle.Location = new Point(14, (HeaderH - _lblTitle.Height) / 2);
        _lblVersion.Location = new Point(_lblTitle.Right + 8, HeaderH - _lblVersion.Height - 8);

        // справа налево: [─][□][✕] [◐][RU] [● текст] [↻] [комбо]
        int x = w;
        x -= _btnClose.Width; _btnClose.Location = new Point(x, 0);
        x -= _btnMax.Width; _btnMax.Location = new Point(x, 0);
        x -= _btnMin.Width; _btnMin.Location = new Point(x, 0);
        x -= 10 + _btnTheme.Width; _btnTheme.Location = new Point(x, (HeaderH - _btnTheme.Height) / 2);
        x -= 6 + _langCombo.Width; _langCombo.Location = new Point(x, (HeaderH - _langCombo.Height) / 2);
        x -= 12 + _deviceText.Width; _deviceText.Location = new Point(x, (HeaderH - _deviceText.Height) / 2);
        x -= 8 + _statusDot.Width; _statusDot.Location = new Point(x, (HeaderH - 8) / 2);
        x -= 8 + _btnRefresh.Width; _btnRefresh.Location = new Point(x, (HeaderH - _btnRefresh.Height) / 2);
        x -= 8 + _deviceCombo.Width; _deviceCombo.Location = new Point(x, (HeaderH - 32) / 2);
    }

    private void LayoutFooter(int w)
    {
        // кнопки слева, статус справа
        int x = 12;
        foreach (var b in _footerBtns)
        {
            b.Location = new Point(x, (FooterH - b.Height) / 2);
            x += b.Width + 6;
        }
        int statusX = Math.Max(x + 12, w - 480 - 12);
        _status.SetBounds(statusX, 0, w - statusX - 12, FooterH);
    }

    private void LayoutOverlay()
    {
        if (_overlay is null || !_overlay.Visible) return;

        int pad = 22;
        int cardW = 440;
        _card.Size = new Size(cardW, _card.Height);

        int y = pad;
        _ovTitle.Location = new Point(pad, y);
        y += _ovTitle.Height + 12;

        // тело
        int bodyH = 0;
        if (_createPanel.Visible)
        {
            // MK-38: высота под содержимое (5 контролов в 240 не влезали — кнопка обрезалась)
            _createPanel.SetBounds(pad, y, cardW - 2 * pad, 270);
            int cy = 0;
            foreach (Control c in _createPanel.Controls)
            {
                c.SetBounds(0, cy, _createPanel.Width, c is TextBox ? 30 : c is ListBox ? 130 : c.Height);
                cy += c.Height + (c is TextBox ? 8 : 6);
            }
            bodyH = cy;
        }
        else if (_ovMsg.Visible)
        {
            _ovMsg.SetBounds(pad, y, cardW - 2 * pad, 60);
            bodyH = 60;
        }
        else if (_ovFlash.Visible)
        {
            _ovFlash.SetBounds(pad, y, cardW - 2 * pad, 260);
            bodyH = 260;
        }
        else if (_historyPanel.Visible)
        {
            _historyPanel.SetBounds(pad, y, cardW - 2 * pad, 210);
            _lstHistory.SetBounds(0, 0, _historyPanel.Width, 170);
            _btnLoadSnap.Location = new Point(0, 178);
            bodyH = 210;
        }

        y += bodyH + 18;

        // кнопки справа
        int bx = cardW - pad;
        bx -= _btnCancel.Width; _btnCancel.Location = new Point(bx, y);
        if (_btnDanger.Visible) { bx -= 8 + _btnDanger.Width; _btnDanger.Location = new Point(bx, y); }
        bx -= 8 + _btnPrimary.Width; _btnPrimary.Location = new Point(bx, y);
        y += 34 + pad;

        _card.Height = y;
        _card.Location = new Point((_overlay.Width - cardW) / 2, Math.Max(0, (_overlay.Height - _card.Height) / 2));
    }

    // ================= Взаимодействие с VM =================

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.StatusLine):
                _status.Text = _vm.StatusLine;
                break;
            case nameof(MainViewModel.DeviceText):
                _deviceText.Text = _vm.DeviceText;
                break;
            case nameof(MainViewModel.DeviceOk):
                _statusDot.Invalidate();
                break;
            case nameof(MainViewModel.LangButtonText):
                SyncLangCombo();
                break;
            case nameof(MainViewModel.SelectedDevice):
                _syncing = true;
                try { _deviceCombo.SelectedItem = _vm.SelectedDevice; }
                finally { _syncing = false; }
                // MK-10: полное имя выбранного устройства — в тултипе
                _tip.SetToolTip(_deviceCombo, _vm.SelectedDevice?.Label ?? "Устройство (полное имя — в списке)");
                break;
            case nameof(MainViewModel.OverlayVisible):
            case nameof(MainViewModel.OverlayTitle):
            case nameof(MainViewModel.OverlayPrimaryText):
            case nameof(MainViewModel.OverlayDangerText):
            case nameof(MainViewModel.ShowDangerButton):
            case nameof(MainViewModel.ShowCreateForm):
            case nameof(MainViewModel.ShowDeleteText):
            case nameof(MainViewModel.ShowCloseText):
            case nameof(MainViewModel.ShowFlashText):
            case nameof(MainViewModel.ShowHistory):
                UpdateOverlay();
                break;
            case nameof(MainViewModel.OverlayFlashText): // прогресс заливки (MK-04)
                if (_vm.ShowFlashText) _ovFlash.Text = _vm.OverlayFlashText;
                break;
            case nameof(MainViewModel.PassportTemplateName):
            case nameof(MainViewModel.PassportAssignedText):
            case nameof(MainViewModel.PassportLayers):
            case nameof(MainViewModel.PassportBinding):
            case nameof(MainViewModel.PassportUpdated):
            case nameof(MainViewModel.PassportSnapshots):
                UpdatePassport();
                break;
            case nameof(MainViewModel.SelectedProjectItem):
                _syncing = true;
                try
                {
                    if (_vm.SelectedProjectItem is not null)
                        _projectsList.SelectedItem = _vm.SelectedProjectItem;
                }
                finally { _syncing = false; }
                break;
            case nameof(MainViewModel.IsLayer1):
            case nameof(MainViewModel.IsLayer2):
            case nameof(MainViewModel.IsLayer3):
                SyncLayerChips();
                break;
            case nameof(MainViewModel.DirtyBadgeText):
                UpdateDirtyBadge(_badgeCompact); // MK-09.6
                _dirtyBadge.Visible = _vm.DirtyBadgeText != "";
                LayoutCenter(); // ширина бейджа изменилась — пересчитать позиции
                break;
            case nameof(MainViewModel.GridPresetIndex):
            case nameof(MainViewModel.SelectedGridPreset):
            case nameof(MainViewModel.ZoomIndex): // MK-29
            case nameof(MainViewModel.ZoomPercent):
                _syncing = true;
                try { _gridSlider.Value = _vm.ZoomIndex; }
                finally { _syncing = false; }
                _gridValue.Text = _vm.ZoomPercent;
                _field?.Recalculate();
                break;
            case nameof(MainViewModel.SelectedInfoText):
                _assignInfo.Text = _vm.SelectedInfoText;
                break;
            case nameof(MainViewModel.SelectedActionText):
                _assignAction.Text = _vm.SelectedActionText;
                // MK-31.4: сравнение не с русской строкой, а через T (переводится одинаково)
                _assignAction.ForeColor = _vm.SelectedActionText.Length == 0 ||
                    _vm.SelectedActionText == LangService.T("Не назначено — выберите действие")
                    ? _themeUi.Get("B.TextSecondary") : _themeUi.Get("B.Text");
                UpdateTriggerRows(); // MK-12: действия в строках могли измениться
                break;
            case nameof(MainViewModel.SelectedTriggers): // MK-12
            case nameof(MainViewModel.SelectedTriggerId):
                UpdateTriggerRows();
                LayoutRight();
                break;
            case nameof(MainViewModel.ObservedLine):
                _obsLine.Text = _vm.ObservedLine;
                LayoutRight(); // MK-09.7: сверка могла стать видимой/невидимой
                break;
            case nameof(MainViewModel.ObservedVerdict):
                _obsVerdict.Text = _vm.ObservedVerdict;
                _obsVerdict.ForeColor = _vm.ObservedVerdict.StartsWith("✓")
                    ? _themeUi.Get("B.Success") : _themeUi.Get("B.Danger");
                LayoutRight();
                break;
            case nameof(MainViewModel.Category):
                SyncCategoryTabs();
                _keyFilter.Visible = _vm.KeysVisible;
                LayoutRight();
                break;
            case nameof(MainViewModel.KeyFilter):
                if (!_syncing && _keyFilter.Text != _vm.KeyFilter)
                {
                    _syncing = true;
                    try { _keyFilter.Text = _vm.KeyFilter; }
                    finally { _syncing = false; }
                }
                break;
        }
    }

    private void UpdatePassport()
    {
        if (_ppValues.Count < 6) return;
        _ppValues[0].Text = _vm.PassportTemplateName;
        _ppValues[1].Text = _vm.PassportAssignedText;
        _ppValues[2].Text = _vm.PassportLayers;
        _ppValues[3].Text = _vm.PassportBinding;
        _ppValues[4].Text = _vm.PassportUpdated;
        _ppValues[5].Text = _vm.PassportSnapshots > 0 ? _vm.PassportSnapshots.ToString() : "—";
        LayoutPassport();
    }

    private void UpdateOverlay()
    {
        bool show = _vm.OverlayVisible;
        _overlay.Visible = show;
        if (!show) return;
        _overlay.BringToFront();

        _ovTitle.Text = _vm.OverlayTitle;
        _createPanel.Visible = _vm.ShowCreateForm;
        _ovMsg.Visible = _vm.ShowDeleteText || _vm.ShowCloseText;
        _ovMsg.Text = _vm.ShowDeleteText ? _vm.OverlayDeleteText : _vm.ShowCloseText ? _vm.OverlayCloseText : "";
        _ovFlash.Visible = _vm.ShowFlashText;
        if (_vm.ShowFlashText) _ovFlash.Text = _vm.OverlayFlashText;
        _historyPanel.Visible = _vm.ShowHistory;
        if (_vm.ShowHistory)
        {
            _syncing = true;
            try
            {
                _lstHistory.Items.Clear();
                foreach (var s in _vm.SnapshotItems) _lstHistory.Items.Add(s);
                if (_lstHistory.Items.Count > 0) _lstHistory.SelectedIndex = 0;
            }
            finally { _syncing = false; }
        }
        if (_vm.ShowCreateForm)
        {
            _syncing = true;
            try
            {
                _txtName.Text = _vm.NewProjectName;
                _lstTpl.Items.Clear();
                foreach (var t in _vm.NewTemplates) _lstTpl.Items.Add(t);
                if (_vm.SelectedNewTemplate is not null) _lstTpl.SelectedItem = _vm.SelectedNewTemplate;
            }
            finally { _syncing = false; }
        }

        _btnPrimary.Text = _vm.OverlayPrimaryText;
        _btnDanger.Visible = _vm.ShowDangerButton;
        _btnDanger.Text = _vm.OverlayDangerText;

        OnRequery(this, EventArgs.Empty);
        LayoutOverlay();
        _btnPrimary.Focus();
    }

    private void OnRequery(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        foreach (var (btn, cmd) in _bindings) btn.Enabled = cmd.CanExecute(null);
    }

    // ================= Тема / язык =================

    private void ApplyTheme()
    {
        if (IsDisposed) return;

        BackColor = _themeUi.Get("B.WindowBg");
        ForeColor = _themeUi.Get("B.Text");
        _header.BackColor = _themeUi.Get("B.TitleBar");
        _footer.BackColor = _themeUi.Get("B.TitleBar");
        _left.BackColor = _themeUi.Get("B.WindowBg");
        _center.BackColor = _themeUi.Get("B.WindowBg");
        _right.BackColor = _themeUi.Get("B.WindowBg");
        _card.BackColor = _themeUi.Get("B.Surface");

        _lblTitle.ForeColor = _themeUi.Get("B.Text");
        _lblVersion.ForeColor = _themeUi.Get("B.TextSecondary");
        _deviceText.ForeColor = _themeUi.Get("B.Text");
        _status.ForeColor = _themeUi.Get("B.TextSecondary");
        _ovTitle.ForeColor = _themeUi.Get("B.Text");
        _ovMsg.ForeColor = _themeUi.Get("B.Text");

        _deviceCombo.BackColor = _themeUi.Get("B.Input");
        _deviceCombo.ForeColor = _themeUi.Get("B.Text");
        _txtName.BackColor = _themeUi.Get("B.Input");
        _txtName.ForeColor = _themeUi.Get("B.Text");
        _lstTpl.ApplyTheme();
        _lstHistory.ApplyTheme();
        _ovFlash.BackColor = _themeUi.Get("B.Input");
        _ovFlash.ForeColor = _themeUi.Get("B.Text");

        _statusDot.Invalidate();
        _themeUi.NotifyApplied(); // перерисовать FlatButton

        // левая колонка
        _lblProjects.ForeColor = _themeUi.Get("B.Text");
        _lblPalette.ForeColor = _themeUi.Get("B.Text");
        _ppTitle.ForeColor = _themeUi.Get("B.Text");
        _hkTitle.ForeColor = _themeUi.Get("B.Text");
        _hkText.ForeColor = _themeUi.Get("B.TextSecondary");
        foreach (var k in _ppKeys) k.ForeColor = _themeUi.Get("B.TextSecondary");
        foreach (var v in _ppValues) v.ForeColor = _themeUi.Get("B.Text");
        _projectsList.ApplyTheme();
        _palette.ApplyTheme();
        _catalog?.ApplyTheme();
        _passport.Invalidate();
        _hotkeys.Invalidate();

        // центр
        _lblLayer.ForeColor = _themeUi.Get("B.Text");
        _lblGrid.ForeColor = _themeUi.Get("B.Text");
        _gridValue.ForeColor = _themeUi.Get("B.Text");
        _dirtyBadge.ForeColor = _themeUi.Get("B.Warning");
        _field.Invalidate();
        foreach (var c in _layerChips) c.Invalidate();

        foreach (var (ctrl, back, fore) in _themed)
        {
            if (back is not null) ctrl.BackColor = _themeUi.Get(back);
            if (fore is not null) ctrl.ForeColor = _themeUi.Get(fore);
            ctrl.Invalidate();
        }
    }

    private void ApplyLanguage()
    {
        if (IsDisposed) return;
        SyncLangCombo();
        _status.Text = _vm.StatusLine;
        _deviceText.Text = _vm.DeviceText;
        ApplyStaticTexts(); // перевести статические подписи формы
        // MK-41: тултипы и кнопка редактора пересчитываются
        foreach (var (ctrl, ru) in _i18nTips)
            if (!ctrl.IsDisposed) _tip.SetToolTip(ctrl, LangService.T(ru));
        if (_btnTplEditor is { IsDisposed: false })
            _btnTplEditor.Text = LangService.T("⚙ Редактор шаблонов");
        UpdateOverlay();    // MK-08: тексты оверлея пересчитываются через T()
        UpdatePassport();   // MK-08: «Без шаблона» и пр.
        _dirtyBadge.Text = _vm.DirtyBadgeText;
        SyncCategoryTabs(); // подписи категорий
        UpdateTriggerRows(); // MK-12: подписи триггеров
        // MK-09.4: после смены языка ширина заголовков изменилась — вернуть AutoSize/ellipsis
        foreach (var lbl in new[] { _lblProjects, _lblPalette, _ppTitle, _hkTitle })
        {
            lbl.AutoSize = true;
            lbl.AutoEllipsis = false;
        }
        LayoutLeft();
    }

    /// <summary>Синхронизация списка языков с текущим выбором VM.</summary>
    private void SyncLangCombo()
    {
        _syncing = true;
        try
        {
            for (int i = 0; i < LangService.Languages.Count; i++)
                if (string.Equals(LangService.Languages[i].Code, LangService.Current, StringComparison.OrdinalIgnoreCase))
                { _langCombo.SelectedIndex = i; break; }
        }
        finally { _syncing = false; }
    }

    /// <summary>Статические подписи формы: русский оригинал в Tag → перевод при смене языка.</summary>
    private void ApplyStaticTexts()
    {
        foreach (var (ctrl, ru) in _i18n)
            ctrl.Text = LangService.TMulti(ru); // многострочные — построчно
        // кнопки подвала и оверлея хранят оригинал в Tag
        foreach (var b in _footerBtns)
            if (b.Tag is string ru) b.Text = LangService.T(ru);
        if (_btnCancel.Tag is string ruCancel) _btnCancel.Text = LangService.T(ruCancel);
    }

    private readonly List<(Control Ctrl, string Ru)> _i18n = new();

    /// <summary>Тултипы: (контрол, русский ключ) — пересчитываются при смене языка (MK-41).</summary>
    private readonly List<(Control Ctrl, string Ru)> _i18nTips = new();
    private Button? _btnTplEditor; // MK-41: кнопка редактора шаблонов (пересчёт текста)

    /// <summary>Задать тултип с регистрацией для перевода при смене языка (MK-41).</summary>
    private void TT(Control ctrl, string ru)
    {
        _tip.SetToolTip(ctrl, LangService.T(ru));
        _i18nTips.Add((ctrl, ru));
    }

    /// <summary>Задать текст с регистрацией для перевода при смене языка.</summary>
    private void T(Control ctrl, string ru)
    {
        ctrl.Text = ru;
        _i18n.Add((ctrl, ru));
    }

    // ================= Окно: перетаскивание, ресайз, максимизация =================

    private void Header_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (WindowState != FormWindowState.Normal) return;
        ReleaseCapture();
        SendMessage(Handle, 0x0112, (IntPtr)0xA001, IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == FormWindowState.Maximized
            ? FormWindowState.Normal
            : FormWindowState.Maximized;
    }

    // ===== максимизация по рабочей области (не залезать под панель задач) =====
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMinMaxInfo
    {
        public NativePoint ptReserved;
        public NativePoint ptMaxSize;
        public NativePoint ptMaxPosition;
        public NativePoint ptMinTrackSize;
        public NativePoint ptMaxTrackSize;
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_GETMINMAXINFO = 0x0024;
        const int WM_NCHITTEST = 0x0084;
        const int WM_INPUT = 0x00FF;

        if (m.Msg == WM_INPUT)
        {
            _vm.OnRawInput(m.LParam);
        }
        else if (m.Msg == WM_GETMINMAXINFO)
        {
            var mmi = Marshal.PtrToStructure<NativeMinMaxInfo>(m.LParam);
            IntPtr monitor = MonitorFromWindow(Handle, 0x00000002); // MONITOR_DEFAULTTONEAREST
            if (monitor != IntPtr.Zero)
            {
                var mi = new NativeMonitorInfo { cbSize = Marshal.SizeOf<NativeMonitorInfo>() };
                if (GetMonitorInfo(monitor, ref mi))
                {
                    mmi.ptMaxPosition.X = mi.rcWork.Left;
                    mmi.ptMaxPosition.Y = mi.rcWork.Top;
                    mmi.ptMaxSize.X = mi.rcWork.Right - mi.rcWork.Left;
                    mmi.ptMaxSize.Y = mi.rcWork.Bottom - mi.rcWork.Top;
                    Marshal.StructureToPtr(mmi, m.LParam, false);
                }
            }
        }
        else if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
        {
            base.WndProc(ref m);
            if ((long)m.Result == 1) // HTCLIENT → границы = ресайз
            {
                int border = Math.Max(4, 6 * DeviceDpi / 96);
                Point p = PointToClient(new Point(
                    (short)(m.LParam.ToInt32() & 0xFFFF),
                    (short)((m.LParam.ToInt32() >> 16) & 0xFFFF)));

                // кнопки окна (─ □ ✕) в правом верхнем углу — не перехватывать их клики ресайзом
                var overButton = p.Y < HeaderH && p.X >= Width - (_btnClose.Width + _btnMax.Width + _btnMin.Width);
                if (overButton) return; // HTCLIENT — клик уйдёт кнопке

                bool left = p.X <= border, right = p.X >= Width - border;
                bool top = p.Y <= border, bottom = p.Y >= Height - border;
                if (top && left) m.Result = (IntPtr)13;        // HTTOPLEFT
                else if (top && right) m.Result = (IntPtr)14;  // HTTOPRIGHT
                else if (bottom && left) m.Result = (IntPtr)16; // HTBOTTOMLEFT
                else if (bottom && right) m.Result = (IntPtr)17; // HTBOTTOMRIGHT
                else if (top) m.Result = (IntPtr)12;           // HTTOP
                else if (bottom) m.Result = (IntPtr)15;        // HTBOTTOM
                else if (left) m.Result = (IntPtr)10;          // HTLEFT
                else if (right) m.Result = (IntPtr)11;         // HTRIGHT
            }
            return;
        }

        base.WndProc(ref m);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMonitorInfo
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref NativeMonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    // ================= Клавиатура =================

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        bool ctrl = (keyData & Keys.Control) != 0;
        bool shift = (keyData & Keys.Shift) != 0;
        Keys key = keyData & Keys.KeyCode;

        // не мешать TextBox (копирование/вставка/отмена текста)
        bool inTextBox = ActiveControl is TextBox || (ActiveControl is Panel p && p.GetChildAtPoint(p.PointToClient(Cursor.Position)) is TextBox);

        if (key == Keys.Delete && !inTextBox)
        {
            if (_vm.DeleteSelectedControl()) return true;
        }
        else if (ctrl && !shift && key == Keys.Z && !inTextBox) // MK-34: в TextBox — undo текста
        {
            if (_vm.UndoCommand.CanExecute(null)) { _vm.UndoCommand.Execute(null); return true; }
        }
        else if (ctrl && !shift && key == Keys.Y && !inTextBox) // MK-34
        {
            if (_vm.RedoCommand.CanExecute(null)) { _vm.RedoCommand.Execute(null); return true; }
        }
        else if (ctrl && shift && key == Keys.Z && !inTextBox) // MK-34: Ctrl+Shift+Z
        {
            if (_vm.RedoCommand.CanExecute(null)) { _vm.RedoCommand.Execute(null); return true; }
        }
        else if (keyData == (Keys.G | Keys.Control | Keys.Alt | Keys.Shift))
        {
            // диагностика памяти: полный GC + статус в строку (для замеров)
            long before = GC.GetTotalMemory(false);
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            long after = GC.GetTotalMemory(true);
            long ws = System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64;
            _vm.Notify($"GC: {before / 1048576.0:N1} → {after / 1048576.0:N1} МБ managed, WS={ws / 1048576.0:N1} МБ");
            return true;
        }
        else if (ctrl && !shift && key == Keys.C && !inTextBox)
        {
            if (_vm.CopyCommand.CanExecute(null)) { _vm.CopyCommand.Execute(null); return true; }
        }
        else if (ctrl && !shift && key == Keys.X && !inTextBox)
        {
            if (_vm.CutCommand.CanExecute(null)) { _vm.CutCommand.Execute(null); return true; }
        }
        else if (ctrl && !shift && key == Keys.V && !inTextBox)
        {
            if (_vm.PasteCommand.CanExecute(null)) { _vm.PasteCommand.Execute(null); return true; }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ================= Диалоги =================

    private void ExportDialog()
    {
        if (_vm.CurrentProjectName is null) return;
        using var dlg = new SaveFileDialog
        {
            FileName = _vm.CurrentProjectName,
            Filter = "Проект MiniKeyboard (*.json)|*.json|Все файлы (*.*)|*.*",
            DefaultExt = "json",
        };
        if (dlg.ShowDialog(this) == DialogResult.OK) _vm.ExportCurrent(dlg.FileName);
    }

    private void ImportDialog()
    {
        using var dlg = new OpenFileDialog
        {
            Filter = "Проект MiniKeyboard (*.json)|*.json|Все файлы (*.*)|*.*",
            DefaultExt = "json",
        };
        if (dlg.ShowDialog(this) == DialogResult.OK) _vm.ImportFrom(dlg.FileName);
    }

    // ================= Закрытие =================

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_vm.CloseApproved && !_vm.TryClose())
        {
            e.Cancel = true; // VM показал оверлей подтверждения
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _vm.InitObserver(Handle); // Raw Input: наблюдение за нажатиями макропада
        ApplyDarkScrollbars();
    }

    // ===== тёмные нативные скроллбары/рамки (uxtheme) =====
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hWnd, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private void ApplyDarkScrollbars()
    {
        try
        {
            // сама форма + все дочерние окна (скроллбары — отдельные нативные окна)
            SetWindowTheme(Handle, "DarkMode_Explorer", null);
            EnumChildWindows(Handle, (h, _) =>
            {
                SetWindowTheme(h, "DarkMode_Explorer", null);
                return true;
            }, IntPtr.Zero);
        }
        catch { /* uxtheme может быть недоступен — не критично */ }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        _timer.Dispose();
        _tip.Dispose();
        RelayCommand.RequerySuggested -= OnRequery;
        LangService.Changed -= ApplyLanguage;
        _theme.Changed -= ApplyTheme;
        _fontTitle.Dispose();
        _fontSection.Dispose();
        _fontCaption.Dispose();
        base.OnFormClosed(e);
    }
}
