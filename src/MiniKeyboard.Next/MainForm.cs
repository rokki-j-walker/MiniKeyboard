using MiniKeyboard.Next.Core;
using MiniKeyboard.Next.Pages;
using MiniKeyboard.Next.Services;

namespace MiniKeyboard.Next;

/// <summary>
/// Главное окно — по макету оригинала MINI KeyBoard V02.1.1 (скриншот original-main.png):
/// статус, KEY1–16 (4×4), K1–K3 Left/Centre/Right, поля SetText/SetFunText,
/// Download/Cancel, выбор Layer1–3, левое меню страниц (KEY/Ctrl Shift Alt/Multimedia/LED/Mouse),
/// правая панель — каталог страницы. Добавлено: переключатели темы и языка.
/// </summary>
public class MainForm : Form
{
    private readonly KeyState _state = new();
    private readonly HidService _hid = new();

    // верх
    private readonly Label _stateLabel = new();
    private readonly RadioButton _layer1 = new() { Text = "Layer1", Checked = true };
    private readonly RadioButton _layer2 = new() { Text = "Layer2" };
    private readonly RadioButton _layer3 = new() { Text = "Layer3" };
    private readonly ComboBox _langCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    private readonly Button _themeBtn = new() { Width = 90 };

    // выбор физической кнопки
    private readonly Button[] _keyButtons = new Button[16];   // KEY1..KEY16
    private readonly Button[] _encButtons = new Button[9];    // K1..K3 × Left/Centre/Right

    // правый блок
    private readonly TextBox _setText = new() { ReadOnly = true, Height = 34 };
    private readonly TextBox _setFunText = new() { ReadOnly = true, Height = 34 };
    private readonly Button _download = new();
    private readonly Button _cancel = new();
    private readonly Label _flashLabel = new() { AutoSize = true, Visible = false };

    // страницы
    private readonly Panel _menu = new();
    private readonly string[] _menuTitles = { "KEY", "Ctrl Shift Alt", "Multimedia", "LED", "Mouse" };
    private readonly Button[] _menuButtons = new Button[5];
    private int _menuActiveIndex = -1;
    private readonly Panel _pageHost = new() { Dock = DockStyle.Fill };
    private BasePage? _page;

    // таймер опроса устройства (30 мс в оригинале)
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 1000 };
    private int _flashTicks;

    public MainForm()
    {
        Text = "MINI KeyBoard";
        ClientSize = new Size(1000, 640);
        MinimumSize = new Size(900, 560);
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
        FormClosing += (_, _) => { _poll.Stop(); _hid.Dispose(); };
    }

    // ================= Вёрстка =================

    private void BuildUi()
    {
        // статус
        _stateLabel.SetBounds(16, 12, 170, 30);
        _stateLabel.TextAlign = ContentAlignment.MiddleCenter;
        Controls.Add(_stateLabel);

        // слои
        _layer1.SetBounds(355, 14, 80, 22);
        _layer2.SetBounds(440, 14, 80, 22);
        _layer3.SetBounds(525, 14, 80, 22);
        foreach (var r in new[] { _layer1, _layer2, _layer3 })
        {
            r.CheckedChanged += (_, _) => { if (r.Checked) OnLayerChanged(r); };
            Controls.Add(r);
        }

        // тема/язык
        _themeBtn.SetBounds(660, 12, 110, 26);
        _themeBtn.Click += (_, _) => ThemeService.Set(
            ThemeService.Current == ThemeService.Kind.Light ? ThemeService.Kind.Dark : ThemeService.Kind.Light);
        Controls.Add(_themeBtn);
        _langCombo.SetBounds(780, 12, 100, 26);
        _langCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_langCombo.SelectedItem is string s && s != LangService.Current) LangService.SetLanguage(s);
        };
        Controls.Add(_langCombo);

        // 16 кнопок KEY (4×4)
        int kx0 = 25, ky0 = 60, kw = 66, kh = 34, kgx = 14, kgy = 14;
        for (int i = 0; i < 16; i++)
        {
            int n = i + 1;
            var b = new Button
            {
                Text = $"KEY{n}",
                Size = new Size(kw, kh),
                Location = new Point(kx0 + (i % 4) * (kw + kgx), ky0 + (i / 4) * (kh + kgy)),
                FlatStyle = FlatStyle.Flat,
            };
            b.Click += (_, _) => SelectPhysical(n, b);
            _keyButtons[i] = b;
            Controls.Add(b);
        }

        // 9 кнопок крутилки (3×3): K1/K2/K3 × Left/Centre/Right
        int ex0 = 345, ey0 = 60, ew = 74, eh = 48, egx = 8, egy = 8;
        string[] sides = { "Left", "Centre", "Right" };
        for (int i = 0; i < 9; i++)
        {
            int num = 13 + i; // 13..21 как в оригинале
            var b = new Button
            {
                Text = $"K{i / 3 + 1} {sides[i % 3]}", // одна строка, как в оригинале
                Size = new Size(ew, eh),
                Location = new Point(ex0 + (i % 3) * (ew + egx), ey0 + (i / 3) * (eh + egy)),
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font(Font.FontFamily, 7.5f), // «K1 Centre» должно влезать в 74px
            };
            b.Click += (_, _) => SelectPhysical(num, b);
            _encButtons[i] = b;
            Controls.Add(b);
        }

        // поля отображения
        _setText.SetBounds(595, 60, 385, 34);
        _setFunText.SetBounds(595, 104, 385, 34);
        Controls.Add(_setText);
        Controls.Add(_setFunText);

        // Download / Cancel
        _download.SetBounds(595, 150, 185, 50);
        _download.Click += (_, _) => OnDownload();
        _cancel.SetBounds(795, 150, 185, 50);
        _cancel.Click += (_, _) => OnCancel();
        Controls.Add(_download);
        Controls.Add(_cancel);
        _flashLabel.SetBounds(595, 206, 300, 20);
        Controls.Add(_flashLabel);

        // меню страниц (левая колонка нижнего сплита) — простые кнопки с фиксированной вёрсткой
        for (int i = 0; i < _menuTitles.Length; i++)
        {
            int idx = i;
            var b = new Button
            {
                Text = _menuTitles[i],
                Height = 40,
                Width = 176,
                Location = new Point(0, i * 44),
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 0, 0),
            };
            b.Click += (_, _) => ShowPage(idx);
            _menuButtons[i] = b;
            _menu.Controls.Add(b);
        }

        var split = new SplitContainer
        {
            Dock = DockStyle.Bottom,
            Height = 330,
            SplitterDistance = 180,
            FixedPanel = FixedPanel.Panel1,
        };
        _menu.Dock = DockStyle.Fill; // все 5 кнопок меню
        split.Panel1.Controls.Add(_menu);
        split.Panel2.Controls.Add(_pageHost);
        Controls.Add(split);

        ShowPage(0);
    }

    private void SelectPhysical(int num, Button btn)
    {
        if (_page is LedPage) return; // LED-страница в оригинале игнорирует выбор (KEY_Cur_Page==4)
        foreach (var b in _keyButtons.Concat(_encButtons)) ResetKeyColor(b);
        _state.SelectKey(num);
        btn.BackColor = ThemeService.KeySelected;
        RefreshAssignment();
    }

    private static void ResetKeyColor(Button b) => b.BackColor = ThemeService.KeyIdle;

    private void OnLayerChanged(RadioButton r)
    {
        int layer = r == _layer1 ? 1 : r == _layer2 ? 2 : 3;
        // слой участвует в отчёте при Download (байт старшей тетрады, как в оригинале)
        _currentLayer = layer;
    }
    private int _currentLayer = 1;

    // ================= Страницы =================

    private void ShowPage(int index)
    {
        _menuActiveIndex = index;
        for (int i = 0; i < _menuButtons.Length; i++)
            if (_menuButtons[i] is not null)
                _menuButtons[i].BackColor = i == index ? ThemeService.MenuHover : ThemeService.MenuBg;

        _pageHost.Controls.Clear();
        _page = _menuTitles[index] switch
        {
            "KEY" => new KeysPage(_state, RefreshAssignment),
            "Ctrl Shift Alt" => new FunPage(_state, RefreshAssignment),
            "Multimedia" => new MediaPage(_state, RefreshAssignment),
            "LED" => new LedPage(_state, RefreshAssignment),
            _ => new MousePage(_state, RefreshAssignment),
        };
        _page.Dock = DockStyle.Fill;
        _pageHost.Controls.Add(_page);
        ApplyTheme();
        ApplyLanguage();
    }

    private void RefreshPage()
    {
        if (_menuActiveIndex >= 0) ShowPage(_menuActiveIndex);
    }

    private void RefreshAssignment()
    {
        _setText.Text = _state.KeysText;
        _setFunText.Text = _state.FunsText;
    }

    // ================= Устройство =================

    private void ConnectDevice()
    {
        if (_hid.Connect())
        {
            byte reportId = _hid.ProbeReportId();
            _reportId = reportId;
            _state.ReportId = reportId;
            SetStatus(true, $"{LangService.T("Connected")} (ReportID={reportId})");
        }
        else SetStatus(false, LangService.T("Not connected"));
    }

    private void PollDevice()
    {
        if (_hid.IsConnected && !_hid.CheckStillConnected())
            SetStatus(false, LangService.T("Not connected"));
        else if (_hid.IsConnected)
            SetStatus(true, LangService.T("Connected"));

        if (_flashTicks > 0 && --_flashTicks == 0) _flashLabel.Visible = false;
    }

    private void SetStatus(bool ok, string text)
    {
        _stateLabel.Text = text;
        _stateLabel.BackColor = ok ? Color.FromArgb(0, 176, 80) : Color.FromArgb(200, 50, 50);
        _stateLabel.ForeColor = Color.White;
    }

    /// <summary>ReportID с пробы при подключении (3→0→2, как KeyBoardVersion_Check оригинала).</summary>
    private byte _reportId = 3;

    /// <summary>
    /// Залить назначение на устройство — побайтово по Download_Click оригинала
    /// (reference/original-t1/decompiled/HIDTester/FormMain.cs:633-749).
    /// </summary>
    private void OnDownload()
    {
        if (!_hid.IsConnected) { ShowFlash(false); return; }

        var pkt = new byte[8];
        pkt[0] = _state.Buff[KeyState.IxKeyNum];
        if (pkt[0] == 0) return;

        byte type = _state.Buff[KeyState.IxType];
        byte reportId = _reportId;

        if (reportId == 0)
        {
            pkt[1] = (byte)(type & 15);
        }
        else
        {
            SendSwLayer(reportId);
            pkt[1] = (byte)((_currentLayer << 4) | type);
        }

        bool ok;
        switch (type & 15)
        {
            case 1:
            {
                // группа клавиш: по одному пакету на клавишу, карта байтов —
                // точно switch(b) оригинала (case0: Buff[4],0; case1: Buff[4],Buff[5]; …)
                pkt[2] = _state.Buff[KeyState.IxGroup];
                ok = true;
                for (byte b = 0; b <= pkt[2]; b++)
                {
                    pkt[3] = b;
                    switch (b)
                    {
                        case 0: pkt[4] = _state.Buff[4]; pkt[5] = 0; break;
                        case 1: pkt[4] = _state.Buff[4]; pkt[5] = _state.Buff[5]; break;
                        case 2: pkt[4] = _state.Buff[6]; pkt[5] = _state.Buff[7]; break;
                        case 3: pkt[4] = _state.Buff[8]; pkt[5] = _state.Buff[9]; break;
                        case 4: pkt[4] = _state.Buff[10]; pkt[5] = _state.Buff[11]; break;
                        case 5: pkt[4] = _state.Buff[12]; pkt[5] = _state.Buff[13]; break;
                    }
                    ok &= _hid.Write(reportId, pkt);
                }
                ok &= WriteFlash(reportId);
                break;
            }
            case 2: // медиа: array[2]=Buff[5], array[3]=Buff[6]
                pkt[2] = _state.Buff[5];
                pkt[3] = _state.Buff[6];
                ok = _hid.Write(reportId, pkt) && WriteFlash(reportId);
                break;
            case 8: // LED: array[2]=Buff[2]
                pkt[2] = _state.Buff[KeyState.IxGroup];
                ok = _hid.Write(reportId, pkt) && WriteFlashLed(reportId);
                break;
            case 3: // мышь: array[2..6]=Buff[5..9]
                for (int i = 0; i < 5; i++) pkt[2 + i] = _state.Buff[5 + i];
                ok = _hid.Write(reportId, pkt) && WriteFlash(reportId);
                break;
            default:
                ShowFlash(false);
                return;
        }

        ShowFlash(ok);
    }

    /// <summary>Send_SwLayer оригинала: пакет 0xA1, слой (0→1), перед пакетами данных.</summary>
    private void SendSwLayer(byte reportId)
    {
        byte layer = (byte)_currentLayer;
        if (layer == 0) layer = 1;
        _hid.Write(reportId, new byte[] { 0xA1, layer });
    }

    /// <summary>Команда флеша: 0xAA 0xAA (оригинал Send_WriteFlash_Cmd).</summary>
    private bool WriteFlash(byte reportId) => _hid.Write(reportId, new byte[] { 0xAA, 0xAA });

    /// <summary>Команда флеша LED: 0xAA 0xA1 (Send_WriteFlashLED_Cmd).</summary>
    private bool WriteFlashLed(byte reportId) => _hid.Write(reportId, new byte[] { 0xAA, 0xA1 });

    private void OnCancel()
    {
        if (_state.SelectedKey == 0) return;
        _state.ClearAssignment();
        foreach (var b in _keyButtons.Concat(_encButtons)) ResetKeyColor(b);
        RefreshAssignment();
    }

    private void ShowFlash(bool ok)
    {
        _flashLabel.Text = LangService.T(ok ? "Download success" : "Download failed");
        _flashLabel.ForeColor = ok ? ThemeService.Success : ThemeService.Danger;
        _flashLabel.Visible = true;
        _flashTicks = 6; // ~6 с (20 тиков × 300 мс в оригинале)
    }

    // ================= Тема / язык =================

    private void ApplyTheme()
    {
        ThemeService.Apply(this);
        BackColor = ThemeService.WindowBg;

        // статус
        _stateLabel.ForeColor = Color.White;

        // физические кнопки (KEY1–16, K1–K3): белые/тёмные с рамкой, ховер
        foreach (var b in _keyButtons.Concat(_encButtons))
            ThemeService.StyleFlat(b, ThemeService.KeyIdle);

        // выбранная — акцент с белым текстом
        if (_state.SelectedKey > 0)
        {
            int idx = _state.SelectedKey <= 16 ? _state.SelectedKey - 1 : _state.SelectedKey - 13;
            var arr = _state.SelectedKey <= 16 ? _keyButtons : _encButtons;
            if (idx >= 0 && idx < arr.Length)
                ThemeService.StyleFlat(arr[idx], ThemeService.KeySelected, ThemeService.KeySelectedText);
        }

        // меню страниц: активный — подсветка, остальные — фон меню
        for (int i = 0; i < _menuButtons.Length; i++)
            if (_menuButtons[i] is not null)
                ThemeService.StyleFlat(_menuButtons[i],
                    i == _menuActiveIndex ? ThemeService.MenuHover : ThemeService.MenuBg);

        // Download — акцент; Cancel — обычный
        ThemeService.StyleAccent(_download);
        ThemeService.StyleFlat(_cancel, ThemeService.KeyIdle);

        // комбобокс языка и кнопка темы
        _langCombo.BackColor = ThemeService.InputBg;
        _langCombo.ForeColor = ThemeService.Text;
        ThemeService.StyleFlat(_themeBtn, ThemeService.KeyIdle);

        // радиокнопки слоёв
        foreach (var r in new[] { _layer1, _layer2, _layer3 })
        {
            r.BackColor = ThemeService.WindowBg;
            r.ForeColor = ThemeService.Text;
        }

        _page?.ApplyTheme();
    }

    private void ApplyLanguage()
    {
        _stateLabel.Text = LangService.T(_hid.IsConnected ? "Connected" : "Not connected");
        _layer1.Text = LangService.T("Layer1");
        _layer2.Text = LangService.T("Layer2");
        _layer3.Text = LangService.T("Layer3");
        _download.Text = LangService.T("Download");
        _cancel.Text = LangService.T("Cancel");
        _themeBtn.Text = LangService.T(ThemeService.Current == ThemeService.Kind.Light ? "Light" : "Dark");
        _flashLabel.Text = LangService.T("Download success");
        for (int i = 0; i < _menuButtons.Length; i++)
            if (_menuButtons[i] is not null)
                _menuButtons[i].Text = LangService.T(_menuTitles[i]);
        _page?.ApplyLanguage();
        RefreshAssignment();

        // список языков — из lang\ (плюс всегда EN) — заполняется один раз
        if (_langCombo.Items.Count == 0)
        {
            foreach (var code in LangService.Available()) _langCombo.Items.Add(code);
            _langCombo.SelectedItem = LangService.Current;
        }
        else _langCombo.SelectedItem = LangService.Current;
    }
}
