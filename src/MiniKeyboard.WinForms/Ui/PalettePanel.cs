using System.Collections.Specialized;
using System.ComponentModel;
using MiniKeyboard.Services;
using MiniKeyboard.ViewModels;

namespace MiniKeyboard.WinForms.Ui;

/// <summary>
/// Палитра элементов (owner-draw): плитки 76×76, InField → полупрозрачность,
/// двойной клик — добавить в поле, перетаскивание — источник DnD (DoDragDrop).
/// </summary>
public sealed class PalettePanel : Panel
{
    private const int Tile = 76;
    private const int Gap = 6;

    private IReadOnlyList<PaletteItemVM> _items = Array.Empty<PaletteItemVM>();
    private int _hover = -1;
    private Point _dragStart;
    private bool _dragPending;
    private int _scrollY; // MK-09.3: вертикальный скролл (mini16 = 25 плиток)

    /// <summary>Двойной клик по плитке → добавить элемент (id из Def.Id).</summary>
    public event Action<string>? TileDoubleClicked;

    public PalettePanel()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        AllowDrop = true;
    }

    /// <summary>Общая высота содержимого (для проверки «есть куда скроллить»).</summary>
    private int ContentHeight
    {
        get
        {
            if (_items.Count == 0) return 0;
            int perRow = Math.Max(1, (Width - 4) / (Tile + Gap));
            int rows = (_items.Count + perRow - 1) / perRow;
            return 4 + rows * (Tile + Gap);
        }
    }

    private int MaxScroll => Math.Max(0, ContentHeight - Height);

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int next = Math.Clamp(_scrollY - e.Delta / 3, 0, MaxScroll);
        if (next != _scrollY) { _scrollY = next; Invalidate(); }
    }

    public void SetItems(IReadOnlyList<PaletteItemVM> items)
    {
        // отписаться от старых
        foreach (var old in _items) old.PropertyChanged -= OnItemChanged;
        _items = items;
        foreach (var it in _items) it.PropertyChanged += OnItemChanged;
        _scrollY = 0; // новый набор — начинаем сверху
        Invalidate();
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PaletteItemVM.InField)) Invalidate();
    }

    public void ApplyTheme() => Invalidate();

    private Rectangle TileRect(int index)
    {
        int perRow = Math.Max(1, (Width - 4) / (Tile + Gap));
        int col = index % perRow, row = index / perRow;
        return new Rectangle(2 + col * (Tile + Gap), 2 + row * (Tile + Gap) - _scrollY, Tile, Tile);
    }

    private int TileAt(Point p)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            var r = TileRect(i);
            if (r.Bottom < 0 || r.Top > Height) continue; // скрыто скроллом — не хиттестим
            if (r.Contains(p)) return i;
        }
        return -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var t = WinFormsThemeService.Current;
        var surfaceAlt = t?.Get("B.SurfaceAlt") ?? Color.FromArgb(28, 41, 71);
        var outline = t?.Get("B.Outline") ?? Color.FromArgb(42, 59, 92);
        var text = t?.Get("B.Text") ?? Color.FromArgb(230, 237, 247);

        for (int i = 0; i < _items.Count; i++)
        {
            var r = TileRect(i);
            if (r.Bottom < 0 || r.Top > Height) continue; // вне видимой области (скролл)
            var item = _items[i];
            float alpha = item.InField ? 0.4f : 1f;

            using var bg = new SolidBrush(Blend(surfaceAlt, BackColor, alpha));
            using var pen = new Pen(Blend(outline, BackColor, alpha));
            using var path = CardPanel.RoundedRect(r, 6);
            g.FillPath(bg, path);
            g.DrawPath(pen, path);

            if (i == _hover && !item.InField)
            {
                using var hoverPen = new Pen(t?.Get("B.Primary") ?? Color.FromArgb(59, 130, 246));
                g.DrawPath(hoverPen, path);
            }

            var textRect = new Rectangle(r.X + 4, r.Y + 4, r.Width - 8, r.Height - 8);
            var font = new Font(Font.FontFamily, 9f);
            try
            {
                // MK-41: префикс — символ, переводится только Label
                string disp = (item.Def.Kind == Models.ControlKind.Encoder ? "◎ " : "▪ ")
                    + LangService.T(item.Def.Label);
                TextRenderer.DrawText(g, disp, font, textRect, Blend(text, BackColor, alpha),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            }
            finally { font.Dispose(); }
        }

        // MK-40: индикатор вертикальной прокрутки (видно, что есть скрытые плитки)
        int maxScroll = MaxScroll;
        if (maxScroll > 0)
        {
            int trackX = Width - 6;
            using var track = new SolidBrush(Color.FromArgb(60, 128, 128, 128));
            g.FillRectangle(track, trackX, 2, 4, Height - 4);
            int thumbH = Math.Max(24, (int)((double)(Height - 4) * Height / ContentHeight));
            int thumbY = 2 + (int)((double)(Height - 4 - thumbH) * _scrollY / maxScroll);
            using var thumb = new SolidBrush(t?.Get("B.TextSecondary") ?? Color.FromArgb(143, 163, 191));
            g.FillRectangle(thumb, trackX, thumbY, 4, thumbH);
        }
    }

    private static Color Blend(Color over, Color under, float alpha)
    {
        if (alpha >= 1f) return over;
        return Color.FromArgb(
            (int)(over.R * alpha + under.R * (1 - alpha)),
            (int)(over.G * alpha + under.G * (1 - alpha)),
            (int)(over.B * alpha + under.B * (1 - alpha)));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int idx = TileAt(e.Location);
        if (idx != _hover) { _hover = idx; Invalidate(); }

        // старт перетаскивания (после порога)
        if (_dragPending && e.Button == MouseButtons.Left)
        {
            var delta = SystemInformation.DragSize;
            if (Math.Abs(e.X - _dragStart.X) >= delta.Width / 2 ||
                Math.Abs(e.Y - _dragStart.Y) >= delta.Height / 2)
            {
                _dragPending = false;
                if (idx >= 0 && !_items[idx].InField)
                {
                    string disp = (_items[idx].Def.Kind == Models.ControlKind.Encoder ? "◎ " : "▪ ")
                        + LangService.T(_items[idx].Def.Label); // MK-41
                    FieldCanvas.DragWithGhost(this, _items[idx], DragDropEffects.Copy, disp);
                }
            }
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _dragStart = e.Location;
            _dragPending = TileAt(e.Location) >= 0;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragPending = false;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        int idx = TileAt(e.Location);
        if (idx >= 0) TileDoubleClicked?.Invoke(_items[idx].Def.Id);
    }

    // ===== приём перетаскивания из поля = удаление (как в WPF) =====

    /// <summary>Элемент поля перетащили в палитру → удалить.</summary>
    public event Action<FieldItemVM>? FieldDropped;

    protected override void OnDragEnter(DragEventArgs e)
    {
        e.Effect = e.Data is not null && e.Data.GetDataPresent(typeof(FieldItemVM))
            ? DragDropEffects.Move : DragDropEffects.None;
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        e.Effect = e.Data is not null && e.Data.GetDataPresent(typeof(FieldItemVM))
            ? DragDropEffects.Move : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        if (e.Data?.GetData(typeof(FieldItemVM)) is FieldItemVM item)
            FieldDropped?.Invoke(item);
        e.Effect = DragDropEffects.None;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        Invalidate();
    }
}
