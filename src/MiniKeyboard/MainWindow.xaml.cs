using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MiniKeyboard.ViewModels;

namespace MiniKeyboard;

public partial class MainWindow : Window
{
    // ===== ограничение максимизации рабочей областью (не залезать под панель задач) =====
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

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource src)
            src.AddHook(WindowProc);
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0024) // WM_GETMINMAXINFO
        {
            var mmi = Marshal.PtrToStructure<NativeMinMaxInfo>(lParam);
            IntPtr monitor = MonitorFromWindow(hwnd, 0x00000002); // MONITOR_DEFAULTTONEAREST
            if (monitor != IntPtr.Zero)
            {
                var mi = new NativeMonitorInfo { cbSize = Marshal.SizeOf<NativeMonitorInfo>() };
                if (GetMonitorInfo(monitor, ref mi))
                {
                    mmi.ptMaxPosition.X = mi.rcWork.Left;
                    mmi.ptMaxPosition.Y = mi.rcWork.Top;
                    mmi.ptMaxSize.X = mi.rcWork.Right - mi.rcWork.Left;
                    mmi.ptMaxSize.Y = mi.rcWork.Bottom - mi.rcWork.Top;
                    Marshal.StructureToPtr(mmi, lParam, false);
                }
            }
        }
        return IntPtr.Zero;
    }

    private readonly MainViewModel _vm = new();
    private readonly System.Windows.Threading.DispatcherTimer _timer;

    // ===== состояние сетки и drag & drop =====
    private double _cell = 104;
    private Point _dragStart;
    private bool _dragActive;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        _vm.RequestClose += () => Close();
        _vm.PropertyChanged += OnVmPropertyChanged;

        _timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1500),
        };
        _timer.Tick += (_, _) => _vm.TickDevice();
        _timer.Start();
        _vm.TickDevice();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.GridCols) or nameof(MainViewModel.GridRows))
            UpdateGridLayout();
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

    // ================= Сетка поля =================

    private void FieldHost_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateGridLayout();

    /// <summary>
    /// Размер ячейки: вписывается в поле, но не мельче 70px (дальше — скролл).
    /// Линии сетки — фоновая плитка размера ячейки.
    /// </summary>
    private void UpdateGridLayout()
    {
        var grid = FindChild<Grid>(FieldItems);
        if (grid is null) return;

        int cols = Math.Max(1, _vm.GridCols);
        int rows = Math.Max(1, _vm.GridRows);
        double availW = FieldHost.ActualWidth - 24;
        double availH = FieldHost.ActualHeight - 24;
        if (availW < 100) availW = 600;
        if (availH < 100) availH = 400;

        double fit = Math.Min(availW / cols, availH / rows);
        _cell = Math.Max(70, fit);

        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        for (int i = 0; i < cols; i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_cell) });
        for (int i = 0; i < rows; i++)
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(_cell) });

        grid.Background = new DrawingBrush
        {
            Drawing = new GeometryDrawing(
                Brushes.Transparent,
                new Pen(new SolidColorBrush(Color.FromArgb(45, 70, 110, 165)), 1),
                new RectangleGeometry(new Rect(0, 0, _cell, _cell))),
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, _cell, _cell),
            ViewportUnits = BrushMappingMode.Absolute,
        };
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is null) return null;
        int n = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T t) return t;
            var nested = FindChild<T>(child);
            if (nested is not null) return nested;
        }
        return null;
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

    // ================= Drag & Drop: палитра → поле, поле → палитра, перемещение по ячейкам =================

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
        // палитра → поле = Copy, внутри поля = Move (иначе сброс запрещается!)
        e.Effects = e.Data.GetDataPresent(typeof(PaletteItemVM)) ? DragDropEffects.Copy
                  : e.Data.GetDataPresent(typeof(FieldItemVM)) ? DragDropEffects.Move
                  : DragDropEffects.None;
        e.Handled = true;
    }

    private void Field_Drop(object sender, DragEventArgs e)
    {
        var grid = FindChild<Grid>(FieldItems);
        if (grid is null || _cell <= 0) return;

        var pos = e.GetPosition(grid);
        int cols = Math.Max(1, _vm.GridCols);
        int rows = Math.Max(1, _vm.GridRows);
        int col = Math.Clamp((int)(pos.X / _cell), 0, cols - 1);
        int row = Math.Clamp((int)(pos.Y / _cell), 0, rows - 1);

        if (e.Data.GetData(typeof(PaletteItemVM)) is PaletteItemVM palette)
            _vm.AddControlFromPalette(palette.Def.Id, col, row);
        else if (e.Data.GetData(typeof(FieldItemVM)) is FieldItemVM field)
            _vm.MoveControlInField(field.Model.Id, col, row);

        e.Handled = true;
    }
}
