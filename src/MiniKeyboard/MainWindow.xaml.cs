using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MiniKeyboard.ViewModels;

namespace MiniKeyboard;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private readonly System.Windows.Threading.DispatcherTimer _timer;

    // --- состояние drag & drop ---
    private Point _dragStart;
    private bool _dragActive;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        _vm.RequestClose += () => Close();

        _timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1500),
        };
        _timer.Tick += (_, _) => _vm.TickDevice();
        _timer.Start();
        _vm.TickDevice();
    }

    // ================= Шапка окна =================

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else if (WindowState == WindowState.Normal)
        {
            DragMove();
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaxRestore_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_vm.CloseApproved) return;
        if (!_vm.TryClose()) e.Cancel = true; // есть несохранённое → оверлей подтверждения
    }

    // ================= Выбор в поле/палитре =================

    private void FieldItem_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragActive) return;
        if ((sender as FrameworkElement)?.DataContext is FieldItemVM item)
            _vm.SelectField(item);
    }

    private void Trigger_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TriggerItemVM trigger)
        {
            e.Handled = true; // не всплывать к карточке
            _vm.SelectTrigger(trigger);
        }
    }

    private void Palette_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as ListBox)?.SelectedItem is PaletteItemVM item)
            _vm.AddControlFromPalette(item.Def.Id);
    }

    private void Category_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string tag })
            _vm.SetCategory(tag);
    }

    // ================= Drag & Drop: палитра → поле, поле → палитра, reorder =================

    private void Palette_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(PaletteList);
    }

    private void Palette_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragActive) return;
        var pos = e.GetPosition(PaletteList);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var item = GetPaletteItem(e.OriginalSource as DependencyObject);
        if (item is null || item.InField) return;

        _dragActive = true;
        try { DragDrop.DoDragDrop(PaletteList, item, DragDropEffects.Copy); }
        finally { _dragActive = false; }
    }

    private PaletteItemVM? GetPaletteItem(DependencyObject? src)
    {
        if (src is null) return null;
        var container = ItemsControl.ContainerFromElement(PaletteList, src);
        return (container as ListBoxItem)?.DataContext as PaletteItemVM;
    }

    private void PaletteList_DragOver(object sender, DragEventArgs e)
    {
        // сюда можно только перетащить элемент из поля (удаление)
        e.Effects = e.Data.GetDataPresent(typeof(FieldItemVM)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void PaletteList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(FieldItemVM)) is FieldItemVM item)
            _vm.RemoveControlFromField(item.Model.Id);
        e.Handled = true;
    }

    private void FieldItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(FieldItems);
    }

    private void FieldItem_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragActive) return;
        var pos = e.GetPosition(FieldItems);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        if ((sender as FrameworkElement)?.DataContext is not FieldItemVM item) return;

        _dragActive = true;
        try { DragDrop.DoDragDrop(FieldItems, item, DragDropEffects.Move); }
        finally { _dragActive = false; }
    }

    private void Field_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(FieldItemVM)) || e.Data.GetDataPresent(typeof(PaletteItemVM))
            ? DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Field_Drop(object sender, DragEventArgs e)
    {
        var pos = e.GetPosition(FieldItems);
        int index = GetFieldIndex(pos);

        if (e.Data.GetData(typeof(PaletteItemVM)) is PaletteItemVM palette)
            _vm.AddControlFromPalette(palette.Def.Id, index);
        else if (e.Data.GetData(typeof(FieldItemVM)) is FieldItemVM field)
            _vm.MoveControlInField(field.Model.Id, index);

        e.Handled = true;
    }

    /// <summary>Индекс элемента под курсором (для вставки/перемещения).</summary>
    private int GetFieldIndex(Point p)
    {
        int count = FieldItems.Items.Count;
        for (int i = 0; i < count; i++)
        {
            if (FieldItems.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container)
                continue;
            var topLeft = container.TranslatePoint(new Point(0, 0), FieldItems);
            var rect = new Rect(topLeft, container.RenderSize);
            if (rect.Contains(p))
                return p.X > rect.X + rect.Width / 2 ? i + 1 : i;
        }
        return count;
    }
}
