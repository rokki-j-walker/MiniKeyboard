using MiniKeyboard.Protocol;
using MiniKeyboard.Services;
using MiniKeyboard.ViewModels;

namespace MiniKeyboard.WinForms.Ui;

/// <summary>
/// Каталог действий (owner-draw): группы/ряды клавиш, модификаторы, медиа/мышь/LED.
/// Главный источник экономии памяти: рисуются только видимые строки, НЕ создаётся ~175 кнопок.
/// </summary>
public sealed class CatalogPanel : Panel
{
    private readonly MainViewModel _vm;

    // предвычисленная раскладка строк (пересчитывается при смене данных/ширины)
    private readonly List<Row> _rows = new();
    private string _layoutKey = "";

    private sealed class Row
    {
        public string? Title;           // заголовок группы или заметка (отдельная строка)
        public int Y;
        public int H;
        public bool IsNote;             // заметка (мелкий шрифт) — не зависит от языка (MK-41)
    }

    private int _hoverIndex = -1;       // индекс кнопки под курсором (-1 = нет)
    private readonly List<(Rectangle Rect, string Value, string Display, bool Enabled)> _buttons = new();
    private readonly ToolTip _tip = new(); // MK-13: полное название кнопки
    private string _tipText = "";

    public CatalogPanel(MainViewModel vm)
    {
        _vm = vm;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Disposed += (_, _) => _tip.Dispose();

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.Category) or
                nameof(MainViewModel.KeyFilter) or
                nameof(MainViewModel.SelectedInfoText) or
                nameof(MainViewModel.SelectedActionText) or
                nameof(MainViewModel.IsLayer1) or nameof(MainViewModel.IsLayer2) or nameof(MainViewModel.IsLayer3) or
                nameof(MainViewModel.LCtrl) or nameof(MainViewModel.LShift) or
                nameof(MainViewModel.LAlt) or nameof(MainViewModel.LWin) or
                nameof(MainViewModel.RCtrl) or nameof(MainViewModel.RShift) or
                nameof(MainViewModel.RAlt) or nameof(MainViewModel.RWin))
            {
                _layoutKey = ""; // данные изменились → пересобрать раскладку
                Invalidate();
            }
        };
        // смена языка → пересобрать заголовки групп
        LangService.Changed += () => { _layoutKey = ""; if (IsHandleCreated) Invalidate(); };
    }

    public void ApplyTheme() { _layoutKey = ""; Invalidate(); }

    /// <summary>При скролле Windows шлёт WM_PAINT только для новой полосы —
    /// без полной перерисовки остаются «призраки» старого содержимого.</summary>
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int WM_HSCROLL = 0x0114, WM_VSCROLL = 0x0115, WM_MOUSEWHEEL = 0x020A;
        if (m.Msg is WM_HSCROLL or WM_VSCROLL or WM_MOUSEWHEEL)
            Invalidate(); // полный клиент — без призраков
    }

    // ================= Раскладка =================

    private void RebuildLayout()
    {
        _rows.Clear();
        _buttons.Clear();
        int w = Math.Max(50, ClientSize.Width);
        int y = 0;
        var capH = 18;

        if (_vm.KeysVisible)
        {
            // модификаторы-чипсы рисуем как строки кнопок
            AddGroupTitle(LangService.T("Модификаторы (для комбинаций):"), ref y, capH);
            AddButtonRow(new[] { "Ctrl", "Shift", "Alt", "Win", "R Ctrl", "R Shift", "R Alt", "R Win" }, ref y, w, modRow: true);
            y += 6;

            foreach (var g in _vm.FilteredKeyGroups)
            {
                AddGroupTitle(LangService.T(g.Title), ref y, capH);
                foreach (var row in g.Rows) AddButtonRow(row, ref y, w);
                y += 6;
            }
        }
        else if (_vm.MediaVisible)
        {
            AddGroupTitle(LangService.T("Медиа"), ref y, capH);
            AddButtonRow(_vm.MediaOrder, ref y, w,
                display: v => LangService.T(Catalog.MediaLabel(v))); // MK-41: id → подпись → перевод
        }
        else if (_vm.MouseVisible)
        {
            AddGroupTitle(LangService.T("Мышь"), ref y, capH);
            AddButtonRow(_vm.MouseOrder, ref y, w,
                display: v => LangService.T(Catalog.MouseLabel(v))); // MK-41
        }
        else if (_vm.LedVisible)
        {
            AddGroupTitle("LED (глобально, адрес 176)", ref y, capH);
            AddButtonRow(new[] { "LED_Mode0", "LED_Mode1", "LED_Mode2" }, ref y, w, media: true);
            y += 6;
            var note = LangService.T("LED-режимы отправляются на устройство сразу — не привязываются к кнопке.");
            _rows.Add(new Row { Title = note, Y = y, H = capH + 6, IsNote = true });
            y += capH + 10;
        }

        AutoScrollMinSize = new Size(0, y + 10);
    }

    private void AddGroupTitle(string title, ref int y, int h)
    {
        _rows.Add(new Row { Title = title, Y = y, H = h });
        y += h;
    }

    private void AddButtonRow(string[] items, ref int y, int width, bool modRow = false, bool media = false,
        Func<string, string>? display = null)
    {
        const int btnH = 30;
        const int gap = 4;
        int x = 0;
        var font = new Font(Font.FontFamily, 9f);
        try
        {
            foreach (var item in items)
            {
                string text = display?.Invoke(item) ?? item; // MK-41: id → подпись
                var sz = TextRenderer.MeasureText(text, font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                int bw = Math.Max(38, sz.Width + 16);

                if (x + bw > width && x > 0)
                {
                    y += btnH + gap;
                    x = 0;
                }
                _buttons.Add((new Rectangle(x, y, bw, btnH), item, text, true));
                x += bw + gap;
            }
        }
        finally { font.Dispose(); }
        y += btnH + gap;
    }

    // ================= Отрисовка =================

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Color.FromArgb(14, 22, 40));

        // ВАЖНО: без TranslateTransform! TextRenderer (GDI) не видит GDI+-трансформ,
        // текст оставался бы на месте при скролле. Смещаем координаты вручную.
        int ox = AutoScrollPosition.X, oy = AutoScrollPosition.Y;

        var key = $"{_vm.Category}|{_vm.KeyFilter}|{ClientSize.Width}|{_vm.SelectedInfoText}|{_vm.CurrentLayer}";
        if (key != _layoutKey)
        {
            _layoutKey = key;
            RebuildLayout();
        }

        var t = WinFormsThemeService.Current;
        var text = t?.Get("B.Text") ?? Color.FromArgb(230, 237, 247);
        var text2 = t?.Get("B.TextSecondary") ?? Color.FromArgb(143, 163, 191);
        var section = t?.Get("B.Text") ?? Color.FromArgb(230, 237, 247);
        var surfaceAlt = t?.Get("B.SurfaceAlt") ?? Color.FromArgb(28, 41, 71);
        var outline = t?.Get("B.Outline") ?? Color.FromArgb(42, 59, 92);
        var selection = t?.Get("B.Selection") ?? Color.FromArgb(36, 64, 110);
        var primary = t?.Get("B.Primary") ?? Color.FromArgb(59, 130, 246);
        var disabled = t?.Get("B.Disabled") ?? Color.FromArgb(72, 88, 122);

        // заголовки групп
        var titleFont = new Font(Font.FontFamily, 9f, FontStyle.Bold);
        var noteFont = new Font(Font.FontFamily, 9f);
        try
        {
            foreach (var row in _rows)
            {
                if (row.Title is null) continue;
                var rect = new Rectangle(ox, row.Y + oy, ClientSize.Width, row.H);
                bool isNote = row.IsNote; // MK-41: флаг, а не префикс строки
                TextRenderer.DrawText(g, row.Title, isNote ? noteFont : titleFont, rect,
                    isNote ? text2 : section,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }
        finally { titleFont.Dispose(); noteFont.Dispose(); }

        // кнопки
        bool canAssign = _vm.AssignKeyCommand.CanExecute(null);
        var btnFont = new Font(Font.FontFamily, 9f);
        try
        {
            for (int i = 0; i < _buttons.Count; i++)
            {
                var (rect0, _, display, _) = _buttons[i];
                var rect = new Rectangle(rect0.X + ox, rect0.Y + oy, rect0.Width, rect0.Height);
                bool hover = i == _hoverIndex && canAssign;
                bool modActive = IsModifier(_buttons[i].Value);

                Color bg = modActive ? primary : hover ? selection : surfaceAlt;
                Color border = modActive ? primary : outline;
                Color fg = modActive ? Color.White : canAssign ? text : disabled;

                using var path = CardPanel.RoundedRect(rect, 6);
                using (var b = new SolidBrush(bg)) g.FillPath(b, path);
                using (var p = new Pen(border)) g.DrawPath(p, path);

                TextRenderer.DrawText(g, display, btnFont, rect, fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }
        finally { btnFont.Dispose(); }
    }

    private bool IsModifier(string value) => value switch
    {
        "Ctrl" => _vm.LCtrl, "Shift" => _vm.LShift, "Alt" => _vm.LAlt, "Win" => _vm.LWin,
        "R Ctrl" => _vm.RCtrl, "R Shift" => _vm.RShift, "R Alt" => _vm.RAlt, "R Win" => _vm.RWin,
        _ => false,
    };

    // ================= Ввод =================

    private int ButtonAt(Point p)
    {
        var lp = new Point(p.X - AutoScrollPosition.X, p.Y - AutoScrollPosition.Y);
        for (int i = 0; i < _buttons.Count; i++)
            if (_buttons[i].Rect.Contains(lp)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int idx = ButtonAt(e.Location);
        if (idx != _hoverIndex)
        {
            _hoverIndex = idx;
            Cursor = idx >= 0 && _vm.AssignKeyCommand.CanExecute(null) ? Cursors.Hand : Cursors.Default;
            Invalidate();

            // MK-13/MK-41: тултип с полным названием действия (переведённое)
            string tip = idx >= 0 ? _buttons[idx].Display : "";
            if (tip != _tipText)
            {
                _tipText = tip;
                _tip.SetToolTip(this, tip);
            }
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1) { _hoverIndex = -1; Invalidate(); }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        int idx = ButtonAt(e.Location);
        if (idx < 0) return;

        string value = _buttons[idx].Value;
        if (_vm.Category == "Keys")
        {
            // модификаторы — переключение чипсов, остальное — назначение
            if (IsModifier(value))
            {
                ToggleModifier(value);
                Invalidate();
                return;
            }
            Execute(_vm.AssignKeyCommand, value);
        }
        else if (_vm.Category == "Media") Execute(_vm.AssignMediaCommand, value);
        else if (_vm.Category == "Mouse") Execute(_vm.AssignMouseCommand, value);
        else if (_vm.Category == "Led") Execute(_vm.SendLedCommand, value[^1..]); // "LED_Mode2" → "2"
    }

    private void Execute(System.Windows.Input.ICommand cmd, string param)
    {
        if (cmd.CanExecute(param)) cmd.Execute(param);
    }

    private void ToggleModifier(string value)
    {
        switch (value)
        {
            case "Ctrl": _vm.LCtrl = !_vm.LCtrl; break;
            case "Shift": _vm.LShift = !_vm.LShift; break;
            case "Alt": _vm.LAlt = !_vm.LAlt; break;
            case "Win": _vm.LWin = !_vm.LWin; break;
            case "R Ctrl": _vm.RCtrl = !_vm.RCtrl; break;
            case "R Shift": _vm.RShift = !_vm.RShift; break;
            case "R Alt": _vm.RAlt = !_vm.RAlt; break;
            case "R Win": _vm.RWin = !_vm.RWin; break;
        }
    }
}
