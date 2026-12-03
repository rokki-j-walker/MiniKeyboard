using System.Collections.Specialized;
using System.ComponentModel;
using MiniKeyboard.Models;
using MiniKeyboard.Services;
using MiniKeyboard.ViewModels;

namespace MiniKeyboard.WinForms.Ui;

/// <summary>
/// Поле раскладки (аналог WPF- ItemsControl+Grid+ScrollViewer): сетка N×N с линиями,
/// карточки элементов, триггеры, выделение, подсветка ячейки при DnD,
/// колесо = масштаб, СКМ = панорама. Всё рисуется в OnPaint (один контрол).
/// </summary>
public sealed class FieldCanvas : Panel
{
    private const int MinCell = 70;
    private const int Pad = 12;

    private readonly MainViewModel _vm;
    private double _cell = 104;

    // подсветка целевой ячейки DnD (-1 = нет)
    private int _hlCol = -1, _hlRow = -1;

    // состояние рамки множественного выбора (marquee)
    private bool _marquee;
    private Point _marqueeStart;

    // тултип карточки: полная раскладка триггеров, когда текст обрезан (MK-09.2)
    private readonly ToolTip _tip = new();
    private int _tipIndex = -1;

    public FieldCanvas(MainViewModel vm)
    {
        _vm = vm;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        AllowDrop = true;
        AutoScroll = true;

        _vm.PropertyChanged += OnVmPropertyChanged;
        _vm.Field.CollectionChanged += OnFieldCollectionChanged;
        foreach (var item in _vm.Field) Subscribe(item);

        DragDrop += HandleDrop; // WinForms: OnDrop не переопределяется — это событие
        _tip.Active = true;
        Disposed += (_, _) => _tip.Dispose();

        // MK-29: размер сетки проекта — отдельно от масштаба (контекстное меню поля)
        BuildGridMenu();
    }

    private void BuildGridMenu()
    {
        var menu = new ContextMenuStrip { BackColor = Color.FromArgb(14, 22, 40), ForeColor = Color.FromArgb(230, 237, 247) };

        // MK-13: буфер обмена поля
        var miCut = new ToolStripMenuItem(LangService.T("Вырезать"));    miCut.ShortcutKeyDisplayString = "Ctrl+X";
        var miCopy = new ToolStripMenuItem(LangService.T("Копировать")); miCopy.ShortcutKeyDisplayString = "Ctrl+C";
        var miPaste = new ToolStripMenuItem(LangService.T("Вставить"));  miPaste.ShortcutKeyDisplayString = "Ctrl+V";
        var miDelete = new ToolStripMenuItem(LangService.T("Удалить"));  miDelete.ShortcutKeyDisplayString = "Del";
        miCut.Click += (_, _) => ExecuteVm(_vm.CutCommand);
        miCopy.Click += (_, _) => ExecuteVm(_vm.CopyCommand);
        miPaste.Click += (_, _) => ExecuteVm(_vm.PasteCommand);
        miDelete.Click += (_, _) => ExecuteVm(_vm.DeleteSelectedCommand);
        menu.Items.Add(miCut);
        menu.Items.Add(miCopy);
        menu.Items.Add(miPaste);
        menu.Items.Add(miDelete);
        menu.Items.Add(new ToolStripSeparator());

        menu.Opening += (_, e) =>
        {
            miCut.Enabled = _vm.CutCommand.CanExecute(null);
            miCopy.Enabled = _vm.CopyCommand.CanExecute(null);
            miPaste.Enabled = _vm.PasteCommand.CanExecute(null);
            miDelete.Enabled = _vm.DeleteSelectedCommand.CanExecute(null);
            bool grid = _vm.IsProjectLoaded;
            foreach (ToolStripItem it in menu.Items)
                if (it is ToolStripMenuItem mi && mi.Tag as string == "grid") mi.Enabled = grid;
            e.Cancel = false;
        };

        // размер сетки (MK-29) — отдельный раздел
        menu.Items.Add(new ToolStripSeparator());
        var sizeHeader = new ToolStripMenuItem(LangService.T("Размер сетки")) { Enabled = false };
        menu.Items.Add(sizeHeader);
        foreach (var preset in MainViewModel.GridPresets)
        {
            var item = preset;
            var mi = new ToolStripMenuItem(item) { Tag = "grid" };
            mi.Click += (_, _) =>
            {
                _vm.SelectedGridPreset = item; // единственное место, где меняется GridCols/Rows
                Recalculate();
            };
            menu.Items.Add(mi);
        }
        ContextMenuStrip = menu;
    }

    private void ExecuteVm(System.Windows.Input.ICommand cmd)
    {
        if (cmd.CanExecute(null)) cmd.Execute(null);
    }

    private void Subscribe(FieldItemVM item) => item.PropertyChanged += OnItemPropertyChanged;

    private void OnFieldCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (FieldItemVM it in e.OldItems) it.PropertyChanged -= OnItemPropertyChanged;
        if (e.NewItems is not null)
            foreach (FieldItemVM it in e.NewItems) Subscribe(it);
        UpdateScroll();
        Invalidate();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FieldItemVM.Col) or nameof(FieldItemVM.Row) or
            nameof(FieldItemVM.IsSelected) or nameof(FieldItemVM.Display))
            Invalidate();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.GridCols) or nameof(MainViewModel.GridRows) or
            nameof(MainViewModel.CurrentLayer) or nameof(MainViewModel.IsProjectLoaded) or
            nameof(MainViewModel.FieldZoom)) // MK-29: масштаб изменился — пересчитать клетку
        {
            UpdateScroll();
            Invalidate();
        }
        else if (e.PropertyName is nameof(MainViewModel.SelectedInfoText) or
                 nameof(MainViewModel.SelectedActionText) or
                 nameof(MainViewModel.SelectedTriggerId)) // MK-12
        {
            Invalidate(); // перерисовать действие в карточке
        }
    }

    // ================= Геометрия =================

    /// <summary>Размер ячейки: вписывается в вьюпорт, но не меньше MinCell (дальше скролл); × масштаб (MK-29).</summary>
    private void RecalcCell()
    {
        int cols = Math.Max(1, _vm.GridCols), rows = Math.Max(1, _vm.GridRows);
        double availW = Math.Max(100, ClientSize.Width - Pad * 2);
        double availH = Math.Max(100, ClientSize.Height - Pad * 2);
        double fit = Math.Min(availW / cols, availH / rows);
        _cell = Math.Max(MinCell, fit) * _vm.FieldZoom;
    }

    private void UpdateScroll()
    {
        RecalcCell();
        int cols = Math.Max(1, _vm.GridCols), rows = Math.Max(1, _vm.GridRows);
        AutoScrollMinSize = new Size((int)(cols * _cell) + Pad * 2, (int)(rows * _cell) + Pad * 2);
    }

    /// <summary>Экранная точка → (колонка, строка); -1,-1 если мимо сетки.</summary>
    private (int Col, int Row) CellAt(Point screenPt)
    {
        var p = ToLogical(screenPt);
        p.X -= Pad; p.Y -= Pad;
        if (p.X < 0 || p.Y < 0) return (-1, -1);
        int cols = Math.Max(1, _vm.GridCols), rows = Math.Max(1, _vm.GridRows);
        int col = (int)(p.X / _cell), row = (int)(p.Y / _cell);
        if (col >= cols || row >= rows) return (-1, -1);
        return (col, row);
    }

    private Point ToLogical(Point screen) =>
        new(screen.X - AutoScrollPosition.X, screen.Y - AutoScrollPosition.Y);

    private Rectangle CellRect(int col, int row) =>
        new(Pad + (int)(col * _cell), Pad + (int)(row * _cell), (int)_cell, (int)_cell);

    /// <summary>Прямоугольник карточки внутри ячейки (с отступом 4).</summary>
    private Rectangle CardRect(FieldItemVM item) =>
        new(Pad + (int)(item.Col * _cell) + 4, Pad + (int)(item.Row * _cell) + 4,
            (int)_cell - 8, (int)_cell - 8);

    // ================= Отрисовка =================

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Color.FromArgb(14, 22, 40));

        // ВАЖНО: без TranslateTransform — TextRenderer (GDI) не видит GDI+-трансформ.
        // Все координаты логические; смещение скролла добавляем вручную.
        int ox = AutoScrollPosition.X, oy = AutoScrollPosition.Y;

        var t = WinFormsThemeService.Current;
        var gridLine = t?.Get("B.Outline") ?? Color.FromArgb(42, 59, 92);
        int cols = Math.Max(1, _vm.GridCols), rows = Math.Max(1, _vm.GridRows);

        // линии сетки
        using (var pen = new Pen(gridLine))
        {
            for (int c = 0; c <= cols; c++)
            {
                int x = Pad + (int)(c * _cell) + ox;
                g.DrawLine(pen, x, Pad + oy, x, Pad + (int)(rows * _cell) + oy);
            }
            for (int r = 0; r <= rows; r++)
            {
                int y = Pad + (int)(r * _cell) + oy;
                g.DrawLine(pen, Pad + ox, y, Pad + (int)(cols * _cell) + ox, y);
            }
        }

        // пустая подсказка (MK-41: через T)
        if (_vm.Field.Count == 0)
        {
            var hint = LangService.T("Пусто. Перетащите элементы из палитры слева (или дважды щёлкните)");
            var font = new Font(Font.FontFamily, 9f);
            try
            {
                var rect = new Rectangle(Pad + ox, Pad + oy, (int)(cols * _cell), (int)(rows * _cell));
                TextRenderer.DrawText(g, hint, font, rect,
                    t?.Get("B.TextSecondary") ?? Color.FromArgb(143, 163, 191),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            }
            finally { font.Dispose(); }
        }

        // подсветка ячейки при DnD
        if (_hlCol >= 0)
        {
            var rc = CellRect(_hlCol, _hlRow);
            var r = new Rectangle(rc.X + ox, rc.Y + oy, rc.Width, rc.Height);
            using (var fill = new SolidBrush(Color.FromArgb(55, 59, 130, 246)))
                g.FillRectangle(fill, r);
            using (var pen = new Pen(t?.Get("B.Primary") ?? Color.FromArgb(59, 130, 246), 2))
                g.DrawRectangle(pen, r);
        }

        // карточки
        foreach (var item in _vm.Field)
            DrawCard(g, item, t, ox, oy);

        // рамка множественного выбора
        if (_marquee)
        {
            var cur = PointToClient(Cursor.Position);
            var r = MarqueeRect(cur);
            var rs = new Rectangle(r.X + ox, r.Y + oy, r.Width, r.Height);
            using (var fill = new SolidBrush(Color.FromArgb(40, 59, 130, 246)))
                g.FillRectangle(fill, rs);
            using (var pen = new Pen(t?.Get("B.Primary") ?? Color.FromArgb(59, 130, 246), 1.5f))
            {
                pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                g.DrawRectangle(pen, rs);
            }
        }
    }

    private void DrawCard(Graphics g, FieldItemVM item, WinFormsThemeService? t, int ox, int oy)
    {
        var rc = CardRect(item);
        var r = new Rectangle(rc.X + ox, rc.Y + oy, rc.Width, rc.Height);
        if (r.Width < 20 || r.Height < 20) return;

        bool selected = item.IsSelected;
        var bg = selected ? (t?.Get("B.Selection") ?? Color.FromArgb(36, 64, 110))
            : (t?.Get("B.Surface") ?? Color.FromArgb(22, 33, 58));
        var border = selected ? (t?.Get("B.Primary") ?? Color.FromArgb(59, 130, 246))
            : (t?.Get("B.Outline") ?? Color.FromArgb(42, 59, 92));
        var text = t?.Get("B.Text") ?? Color.FromArgb(230, 237, 247);
        var text2 = t?.Get("B.TextSecondary") ?? Color.FromArgb(143, 163, 191);

        using (var path = CardPanel.RoundedRect(r, 8))
        {
            using (var b = new SolidBrush(bg)) g.FillPath(b, path);
            using (var p = new Pen(border, selected ? 2f : 1f)) g.DrawPath(p, path);
        }

        int x = r.X + 8, y = r.Y + 6;
        int innerW = r.Width - 16;
        if (innerW < 20) return; // ячейка мельче — контент не рисуем

        // имя (MK-41: префикс — символ, переводится только Label)
        string name = (item.IsEncoder ? "◎ " : "") + LangService.T(item.Model.Label);
        var nameRect = new Rectangle(x, y, Math.Max(0, innerW - 26), 16);
        TextRenderer.DrawText(g, name, Font, nameRect, text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        y += 17;

        // слоты
        var slotRect = new Rectangle(x, y, innerW, 13);
        var slotFont = new Font(Font.FontFamily, 9f);
        try
        {
            TextRenderer.DrawText(g, LangService.T(item.SlotsText), slotFont, slotRect, text2,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
        finally { slotFont.Dispose(); }
        y += 15;

        // триггеры: в узкой карточке (4×4 и мельче) — только иконка ●/↺/↻,
        // больше места под действие (MK-09.2)
        bool compact = innerW < 150;
        int titleW = compact ? 18 : Math.Min(70, innerW / 2);
        var trigFont = new Font(Font.FontFamily, 9f);
        try
        {
            foreach (var trg in item.Triggers)
            {
                if (y + 16 > r.Bottom - 4) break;
                var row = new Rectangle(x, y, innerW, 16);

                // фон строки: выделенный триггер
                if (trg.IsSelected)
                {
                    using (var b = new SolidBrush(t?.Get("B.Selection") ?? Color.FromArgb(36, 64, 110)))
                    {
                        var rr = Rectangle.Inflate(row, -2, -1);
                        using var path = CardPanel.RoundedRect(rr, 4);
                        g.FillPath(b, path);
                    }
                }

                string title = LangService.T(trg.Title);
                if (compact && title.Length > 0) title = title[..1]; // только иконка
                var titleRect = new Rectangle(row.X + 4, row.Y, titleW, row.Height);
                TextRenderer.DrawText(g, title, trigFont, titleRect, text2,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                // действие — строго внутри карточки (без отрицательных ширин!)
                int actX = row.X + titleW + 8;
                int actW = row.Right - actX;
                if (actW >= 12)
                {
                    var actRect = new Rectangle(actX, row.Y, actW, row.Height);
                    TextRenderer.DrawText(g, LangService.T(trg.ActionText), trigFont, actRect,
                        trg.IsConfigured ? text : text2,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }

                y += 17;
            }
        }
        finally { trigFont.Dispose(); }

        // ✕ удаление (верхний правый угол) — с учётом смещения скролла
        var delL = DeleteRect(item); // логические координаты
        var del = new Rectangle(delL.X + ox, delL.Y + oy, delL.Width, delL.Height);
        var delHover = del.Contains(new Point(
            PointToClient(Cursor.Position).X, PointToClient(Cursor.Position).Y));
        var delColor = delHover ? (t?.Get("B.Danger") ?? Color.FromArgb(248, 113, 113)) : text2;
        TextRenderer.DrawText(g, "✕", Font, del, delColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private Rectangle DeleteRect(FieldItemVM item)
    {
        var r = CardRect(item);
        return new Rectangle(r.Right - 26, r.Y + 3, 22, 22);
    }

    // ================= Ввод: выбор, триггеры, удаление =================

    private FieldItemVM? HitCard(Point p)
    {
        var lp = ToLogical(p);
        foreach (var item in _vm.Field)
            if (CardRect(item).Contains(lp)) return item;
        return null;
    }

    /// <summary>Попадание в строку триггера: возвращает индекс или -1.</summary>
    private int HitTrigger(FieldItemVM item, Point logical)
    {
        var r = CardRect(item);
        int y = r.Y + 6 + 17 + 15; // имя + слоты
        for (int i = 0; i < item.Triggers.Count; i++)
        {
            var row = new Rectangle(r.X + 8, y, r.Width - 16, 17);
            if (row.Contains(logical)) return i;
            y += 17;
        }
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (e.Button == MouseButtons.Middle)
        {
            _panning = true;
            Capture = true;
            _panStart = PointToClient(Cursor.Position);
            _panOrigin = new Point(-AutoScrollPosition.X, -AutoScrollPosition.Y);
            return;
        }

        if (e.Button != MouseButtons.Left) return;
        Focus();
        var lp = ToLogical(e.Location);

        var item = HitCard(e.Location);
        if (item is null)
        {
            // клик по пустому месту → снять выделение / начать рамку
            _vm.ClearSelection();
            _marquee = true;
            _marqueeStart = lp;
            Invalidate();
            return;
        }

        // ✕?
        if (DeleteRect(item).Contains(lp))
        {
            _vm.RemoveControlFromField(item.Model.Id);
            return;
        }

        // триггер?
        int ti = HitTrigger(item, lp);
        if (ti >= 0)
        {
            _vm.SelectTrigger(item.Triggers[ti]);
            return;
        }

        // карточка: Ctrl+клик — множественный выбор
        if ((ModifierKeys & Keys.Control) != 0) _vm.ToggleExtraSelection(item);
        else _vm.SelectField(item);

        // кандидат на перетаскивание
        _dragItem = item;
        _dragStart = e.Location;
        _dragReady = true;
    }

    private FieldItemVM? _dragItem;
    private Point _dragStart;
    private bool _dragReady;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_panning)
        {
            var p = PointToClient(Cursor.Position);
            int nx = _panOrigin.X - (p.X - _panStart.X);
            int ny = _panOrigin.Y - (p.Y - _panStart.Y);
            // AutoScrollPosition: геттер отрицательный, сеттер принимает положительные
            AutoScrollPosition = new Point(Math.Max(0, nx), Math.Max(0, ny));
            return;
        }

        if (_marquee && e.Button == MouseButtons.Left)
        {
            Invalidate(); // рамка множественного выбора
            return;
        }

        // старт перетаскивания карточки по сетке (после порога)
        if (_dragReady && e.Button == MouseButtons.Left && _dragItem is not null)
        {
            var d = SystemInformation.DragSize;
            if (Math.Abs(e.X - _dragStart.X) >= d.Width / 2 ||
                Math.Abs(e.Y - _dragStart.Y) >= d.Height / 2)
            {
                _dragReady = false;
                var item = _dragItem;
                _dragItem = null;
                DragWithGhost(item, DragDropEffects.Move);
                return;
            }
        }

        // подсветка ✕ под курсором
        if (_vm.Field.Count > 0) Invalidate();

        UpdateCardTip(e.Location); // MK-09.2: полная раскладка карточки по наведению
    }

    /// <summary>Тултип карточки: имя, слоты и все действия триггеров целиком (MK-09.2).</summary>
    private void UpdateCardTip(Point p)
    {
        int idx = -1;
        for (int i = 0; i < _vm.Field.Count; i++)
            if (CardRect(_vm.Field[i]).Contains(p)) { idx = i; break; }

        if (idx == _tipIndex) return;
        _tipIndex = idx;
        if (idx < 0) { _tip.SetToolTip(this, ""); return; }

        var item = _vm.Field[idx];
        var lines = new List<string>
        {
            $"{(item.IsEncoder ? "◎ " : "") + LangService.T(item.Model.Label)} · {LangService.T(item.SlotsText)}",
        };
        foreach (var trg in item.Triggers)
            lines.Add($"{LangService.T(trg.Title)} → {LangService.T(trg.ActionText)}");
        _tip.SetToolTip(this, string.Join(Environment.NewLine, lines));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragReady = false;
        _dragItem = null;

        if (e.Button == MouseButtons.Middle && _panning)
        {
            _panning = false;
            Capture = false;
            return;
        }

        if (e.Button == MouseButtons.Left && _marquee)
        {
            var cur = PointToClient(Cursor.Position);
            var rect = MarqueeRect(cur);
            _marquee = false;

            if (rect.Width > 6 && rect.Height > 6)
            {
                // рамка → ячейки → выделение
                int c0 = (int)Math.Floor((rect.X - Pad) / _cell);
                int r0 = (int)Math.Floor((rect.Y - Pad) / _cell);
                int c1 = (int)Math.Floor((rect.Right - 1 - Pad) / _cell);
                int r1 = (int)Math.Floor((rect.Bottom - 1 - Pad) / _cell);
                c0 = Math.Clamp(c0, 0, _vm.GridCols - 1);
                r0 = Math.Clamp(r0, 0, _vm.GridRows - 1);
                c1 = Math.Clamp(c1, 0, _vm.GridCols - 1);
                r1 = Math.Clamp(r1, 0, _vm.GridRows - 1);
                _vm.SelectInRectangle(c0, r0, c1, r1, additive: (ModifierKeys & Keys.Control) != 0);
            }
            Invalidate();
        }
    }

    private Rectangle MarqueeRect(Point cur)
    {
        var a = ToLogical(_marqueeStart);
        var b = ToLogical(cur);
        int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        return new Rectangle(x, y, Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
    }

    // ================= Колесо = масштаб, СКМ = панорама =================

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        // колесо меняет МАСШТАБ (не размер сетки — MK-29), не скроллит (скролл — полосами/панорамой)
        int step = e.Delta > 0 ? 1 : -1;
        _vm.ZoomIndex = Math.Clamp(_vm.ZoomIndex + step, 0, 7);
        Invalidate();
    }

    private bool _panning;
    private Point _panStart;
    private Point _panOrigin;

    // ================= DnD: приём из палитры/поля =================

    protected override void OnDragEnter(DragEventArgs e) => UpdateDrag(e);

    protected override void OnDragOver(DragEventArgs e) => UpdateDrag(e);

    private void UpdateDrag(DragEventArgs e)
    {
        if (e.Data is null) { e.Effect = DragDropEffects.None; return; }
        bool fromPalette = e.Data.GetDataPresent(typeof(PaletteItemVM));
        bool fromField = e.Data.GetDataPresent(typeof(FieldItemVM));
        if (!fromPalette && !fromField)
        {
            e.Effect = DragDropEffects.None;
            _hlCol = -1;
            Invalidate();
            return;
        }

        e.Effect = fromPalette ? DragDropEffects.Copy : DragDropEffects.Move;
        var pt = PointToClient(new Point(e.X, e.Y));
        var (col, row) = CellAt(pt);
        if (col != _hlCol || row != _hlRow)
        {
            _hlCol = col; _hlRow = row;
            Invalidate();
        }
    }

    protected override void OnDragLeave(EventArgs e)
    {
        _hlCol = -1;
        Invalidate();
        base.OnDragLeave(e);
    }

    private void HandleDrop(object? sender, DragEventArgs e)
    {
        var pt = PointToClient(new Point(e.X, e.Y));
        var (col, row) = CellAt(pt);
        _hlCol = -1;
        Invalidate();
        if (col < 0 || e.Data is null) return;

        if (e.Data.GetData(typeof(PaletteItemVM)) is PaletteItemVM pal)
            _vm.AddControlFromPalette(pal.Def.Id, col, row);
        else if (e.Data.GetData(typeof(FieldItemVM)) is FieldItemVM fld)
            _vm.MoveControlInField(fld.Model.Id, col, row);
    }

    /// <summary>Начать перетаскивание карточки поля (вызывает MainForm при drag-пороге).</summary>
    public void StartFieldDrag(FieldItemVM item) => DoDragDrop(item, DragDropEffects.Move);

    /// <summary>Перетаскивание с «призраком» за курсором (DragGhostForm).</summary>
    internal static void DragWithGhost(Control source, object data, DragDropEffects effect, string text)
    {
        DragGhostForm? ghost = null;
        void OnFeedback(object? s, GiveFeedbackEventArgs e)
        {
            e.UseDefaultCursors = false;
            System.Windows.Forms.Cursor.Current = Cursors.Hand; // призрак следует за курсором
            ghost?.Follow();
        }
        try
        {
            ghost = new DragGhostForm(text);
            ghost.Show(); // без активации — просто визуал
            source.GiveFeedback += OnFeedback;
            source.DoDragDrop(data, effect);
        }
        finally
        {
            source.GiveFeedback -= OnFeedback;
            if (ghost is not null) { ghost.Hide(); ghost.Dispose(); }
            System.Windows.Forms.Cursor.Current = Cursors.Default;
        }
    }

    internal void DragWithGhost(FieldItemVM item, DragDropEffects effect)
        => DragWithGhost(this, item, effect, item.Display);

    /// <summary>Пересчитать размер ячейки (вызывается при ресайзе окна).</summary>
    public void Recalculate()
    {
        UpdateScroll();
        Invalidate();
    }

    /// <summary>Скролл → полная перерисовка (иначе остаются призраки старого содержимого).</summary>
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int WM_HSCROLL = 0x0114, WM_VSCROLL = 0x0115, WM_MOUSEWHEEL = 0x020A;
        if (m.Msg is WM_HSCROLL or WM_VSCROLL or WM_MOUSEWHEEL)
            Invalidate();
    }
}
