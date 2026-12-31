namespace MiniKeyboard.Next;

/// <summary>
/// Визуальный выбор позиции оверлея (перенесён из MCCompanion).
/// Рисует «экран» (реальный WorkingArea монитора) с9 точками привязки —
/// углы, середины сторон и центр. Клик по ячейке3×3 выбирает точку привязки;
/// сдвиг X/Y задаётся ползунками снаружи, здесь показывается предпросмотр
/// оверлея в итоговой позиции (точка привязки + сдвиг, с ограничением
/// по экрану, чтобы маркер не уезжал за пределы прямоугольника).
/// </summary>
public sealed class PositionPicker : Control
{
    private int _anchor = 8; // 0..8: col = anchor%3, row = anchor/3
    private int _offX;
    private int _offY;
    private int _hover = -1; // зона под курсором (для подсветки)

    /// <summary>Точка привязки0..8 (не путать с Control.Anchor — это layout-якорь).</summary>
    public new int Anchor
    {
        get => _anchor;
        set
        {
            value = Math.Clamp(value, 0, 8);
            if (_anchor == value) return;
            _anchor = value;
            Invalidate();
        }
    }

    /// <summary>Сдвиг по X, px (-500..500).</summary>
    public int OffX
    {
        get => _offX;
        set
        {
            value = Math.Clamp(value, -500, 500);
            if (_offX == value) return;
            _offX = value;
            Invalidate();
        }
    }

    /// <summary>Сдвиг по Y, px (-500..500; положительное — вниз).</summary>
    public int OffY
    {
        get => _offY;
        set
        {
            value = Math.Clamp(value, -500, 500);
            if (_offY == value) return;
            _offY = value;
            Invalidate();
        }
    }

    /// <summary>Цвет «внутри экрана».</summary>
    public Color ScreenBack { get; set; } = Color.FromArgb(24, 24, 26);

    /// <summary>Рамка экрана и границы зон.</summary>
    public Color ScreenBorder { get; set; } = Color.FromArgb(90, 90, 96);

    /// <summary>Заливка невыбранных точек привязки.</summary>
    public Color ZoneBack { get; set; } = Color.FromArgb(70, 70, 78);

    /// <summary>Акцент (выбранная точка, предпросмотр оверлея).</summary>
    public Color Accent { get; set; } = Color.FromArgb(0, 120, 255);

    /// <summary>
    /// Монитор для предпросмотра (null = экран этого окна). Когда в настройках
    /// выбран конкретный монитор — пикер показывает его рабочую область.
    /// </summary>
    public Screen? TargetScreen { get; set; }

    /// <summary>Клик выбрал новую точку привязки.</summary>
    public event Action<int>? AnchorPicked;

    public PositionPicker()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw,
            true);
        Size = new Size(380, 214);
        Cursor = Cursors.Hand;
    }

    /// <summary>Прямоугольник экрана, вписанный в контрол с сохранением пропорций.</summary>
    private Rectangle ScreenRect
    {
        get
        {
            var wa = (TargetScreen ?? Screen.FromControl(this)).WorkingArea;
            double scale = Math.Min((Width - 8.0) / wa.Width, (Height - 8.0) / wa.Height);
            int w = Math.Max(40, (int)(wa.Width * scale));
            int h = Math.Max(24, (int)(wa.Height * scale));
            return new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
        }
    }

    /// <summary>Точка привязки col/row на прямоугольнике экрана.</summary>
    private static Point AnchorPoint(Rectangle sr, int col, int row) => new(
        sr.Left + col * sr.Width / 2,
        sr.Top + row * sr.Height / 2);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        Rectangle sr = ScreenRect;

        using (var bg = new SolidBrush(ScreenBack))
            g.FillRectangle(bg, sr);
        using (var pen = new Pen(ScreenBorder))
            g.DrawRectangle(pen, sr);

        var wa = (TargetScreen ?? Screen.FromControl(this)).WorkingArea;
        double sx = (double)sr.Width / wa.Width;
        double sy = (double)sr.Height / wa.Height;

        // --- зоны3×3: сетка ячеек + подсветка текущей/под курсором ---
        int cw = sr.Width / 3, ch = sr.Height / 3;
        int curCol = Anchor % 3, curRow = Anchor / 3;
        int hovCol = _hover % 3, hovRow = _hover / 3;

        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                var cell = new Rectangle(sr.Left + col * cw, sr.Top + row * ch, cw, ch);
                bool isCur = col == curCol && row == curRow;
                bool isHov = _hover >= 0 && col == hovCol && row == hovRow;
                if (isCur || isHov)
                {
                    using var b = new SolidBrush(Color.FromArgb(isCur ? 85 : 45, Accent));
                    g.FillRectangle(b, cell);
                }
            }
        }

        // сетка зон (тонкие пунктирные линии — видно, где границы клика)
        using (var grid = new Pen(Color.FromArgb(70, ScreenBorder)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
        {
            for (int i = 1; i < 3; i++)
            {
                g.DrawLine(grid, sr.Left + i * cw, sr.Top, sr.Left + i * cw, sr.Bottom);
                g.DrawLine(grid, sr.Left, sr.Top + i * ch, sr.Right, sr.Top + i * ch);
            }
        }

        // Маркеры точек привязки: текущая — сплошной акцент с белой рамкой,
        // под курсором — полупрозрачный акцент, остальные — нейтральные.
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                bool current = col == curCol && row == curRow;
                bool hover = _hover >= 0 && col == hovCol && row == hovRow;
                bool edge = col == 1 || row == 1; // середина стороны
                int sz = current ? 16 : edge ? 12 : 14;
                Point p = AnchorPoint(sr, col, row);
                var r = new Rectangle(p.X - sz / 2, p.Y - sz / 2, sz, sz);
                Color fill = current ? Accent
                    : hover ? Color.FromArgb(150, Accent)
                    : ZoneBack;
                using (var b = new SolidBrush(fill))
                    g.FillRectangle(b, r);
                using (var pen = new Pen(current ? Color.White : ScreenBorder))
                    g.DrawRectangle(pen, r);
            }
        }

        // Предпросмотр оверлея: реальный размер тоста ~260×44, масштабируется
        // к экрану; позиция = точка привязки + сдвиг, с ограничением по экрану.
        int tw = Math.Max(36, (int)(260 * sx));
        int th = Math.Max(12, (int)(44 * sy));
        int col2 = Anchor % 3, row2 = Anchor / 3;
        int x = col2 == 0 ? sr.Left
              : col2 == 1 ? sr.Left + (sr.Width - tw) / 2
              : sr.Right - tw;
        int y = row2 == 0 ? sr.Top
              : row2 == 1 ? sr.Top + (sr.Height - th) / 2
              : sr.Bottom - th;
        x += (int)(_offX * sx);
        y += (int)(_offY * sy);
        x = Math.Max(sr.Left, Math.Min(x, sr.Right - tw));
        y = Math.Max(sr.Top, Math.Min(y, sr.Bottom - th));

        var toast = new Rectangle(x, y, tw, th);
        using (var b = new SolidBrush(Color.FromArgb(215, Accent)))
            g.FillRectangle(b, toast);
        using (var pen = new Pen(Color.White, 2f))
            g.DrawRectangle(pen, toast);
    }

    /// <summary>Зона (0..8) под точкой, или -1 если вне экрана — та же математика, что в клике.</summary>
    private int ZoneAt(Point p)
    {
        Rectangle sr = ScreenRect;
        if (!sr.Contains(p)) return -1;
        int col = Math.Clamp((p.X - sr.Left) * 3 / (sr.Width + 1), 0, 2);
        int row = Math.Clamp((p.Y - sr.Top) * 3 / (sr.Height + 1), 0, 2);
        return row * 3 + col;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int z = ZoneAt(e.Location);
        if (z != _hover)
        {
            _hover = z;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != -1)
        {
            _hover = -1;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int anchor = ZoneAt(e.Location);
        if (anchor < 0 || anchor == _anchor) return;

        Anchor = anchor; // инвалидирует перерисовку
        AnchorPicked?.Invoke(anchor);
    }
}
