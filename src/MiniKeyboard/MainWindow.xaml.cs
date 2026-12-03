using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MiniKeyboard.Services;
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
        {
            src.AddHook(WindowProc);
            _vm.InitObserver(src.Handle); // Raw Input: наблюдение за нажатиями макропада
        }
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x00FF) // WM_INPUT — наблюдатель (сверка с проектом, ничего не пишет)
        {
            _vm.OnRawInput(lParam);
        }
        else if (msg == 0x0024) // WM_GETMINMAXINFO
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

    // ===== состояние =====
    private readonly ThemeService _theme = new();
    private readonly MainViewModel _vm;
    private readonly System.Windows.Threading.DispatcherTimer _timer;

    private double _cell = 104;
    private Point _dragStart;
    private bool _dragActive;
    private bool _dragOverLogged;

    // «призрак» перетаскивания и подсветка ячейки
    private DragGhostAdorner? _ghost;
    private Border? _cellHighlight;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel(new WpfUiDispatcher(), _theme);
        DataContext = _vm;
        _vm.RequestClose += () => Close();
        _vm.RequestExport += ShowExportDialog;
        _vm.RequestImport += ShowImportDialog;
        _vm.PropertyChanged += OnVmPropertyChanged;
        DragDrop.AddGiveFeedbackHandler(PaletteList, OnGiveFeedback);
        DragDrop.AddGiveFeedbackHandler(FieldItems, OnGiveFeedback);

        WpfThemeService.Attach(_theme); // применить сохранённую тему (светлая/тёмная)
        // WPF-ввод (клавиши/мышь) шлёт CommandManager.RequerySuggested → пробрасываем в Core-команды
        System.Windows.Input.CommandManager.RequerySuggested += (_, _) =>
            RelayCommand.InvalidateRequerySuggested();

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
        if (e.PropertyName is nameof(MainViewModel.GridCols) or nameof(MainViewModel.GridRows) or
            nameof(MainViewModel.FieldZoom)) // MK-39: масштаб пересчитывает клетку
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
        HideCellHighlight(); // позиции устарели
        var grid = FindChild<Grid>(FieldItems);
        if (grid is null) return;

        // панель не растягивается на вьюпорт: иначе фон-плитка рисует
        // «лишние» линии за пределами объявленных N×N колонок/строк
        grid.HorizontalAlignment = HorizontalAlignment.Left;
        grid.VerticalAlignment = VerticalAlignment.Top;

        int cols = Math.Max(1, _vm.GridCols);
        int rows = Math.Max(1, _vm.GridRows);
        double availW = FieldHost.ActualWidth - 24;
        double availH = FieldHost.ActualHeight - 24;
        if (availW < 100) availW = 600;
        if (availH < 100) availH = 400;

        double fit = Math.Min(availW / cols, availH / rows);
        _cell = Math.Max(70, fit) * _vm.FieldZoom; // MK-39: визуальный масштаб (MK-29)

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
        {
            // Ctrl+клик — множественный выбор (групповое удаление Delete)
            if (Keyboard.Modifiers == ModifierKeys.Control) _vm.ToggleExtraSelection(item);
            else _vm.SelectField(item);
        }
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
        if (item is null) return;
        if (item.InField)
        {
            _vm.Notify($"«{item.Display}» уже в поле — этот элемент добавить повторно нельзя");
            return;
        }

        _dragActive = true;
        _dragOverLogged = false;
        StartGhost(item.Display);
        _vm.Notify($"DnD: перетаскивание «{item.Display}» → поле");
        try { DragDrop.DoDragDrop(PaletteList, item, DragDropEffects.Copy); }
        finally
        {
            _dragActive = false;
            StopGhost();
            HideCellHighlight();
        }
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
        HideCellHighlight();
        e.Effects = e.Data.GetDataPresent(typeof(FieldItemVM)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void PaletteList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(FieldItemVM)) is FieldItemVM item)
        {
            _vm.Notify($"DnD: удаление «{item.Display}» (перетащено в палитру)");
            _vm.RemoveControlFromField(item.Model.Id);
        }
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
        _dragOverLogged = false;
        StartGhost(item.Display);
        _vm.Notify($"DnD: перемещение «{item.Display}» по сетке");
        try { DragDrop.DoDragDrop(FieldItems, item, DragDropEffects.Move); }
        finally
        {
            _dragActive = false;
            StopGhost();
            HideCellHighlight();
        }
    }

    private void Field_DragOver(object sender, DragEventArgs e)
    {
        // палитра → поле = Copy, внутри поля = Move (иначе сброс запрещается!)
        e.Effects = e.Data.GetDataPresent(typeof(PaletteItemVM)) ? DragDropEffects.Copy
                  : e.Data.GetDataPresent(typeof(FieldItemVM)) ? DragDropEffects.Move
                  : DragDropEffects.None;
        e.Handled = true;

        if (e.Effects == DragDropEffects.None) return;
        if (!_dragOverLogged)
        {
            _dragOverLogged = true;
            _vm.Notify("DnD: курсор над полем — отпустите для добавления/перемещения");
        }

        // подсветка целевой ячейки
        var grid = FindChild<Grid>(FieldItems);
        if (grid is null || _cell <= 0) return;
        var pos = e.GetPosition(grid);
        int cols = Math.Max(1, _vm.GridCols);
        int rows = Math.Max(1, _vm.GridRows);
        int col = Math.Clamp((int)(pos.X / _cell), 0, cols - 1);
        int row = Math.Clamp((int)(pos.Y / _cell), 0, rows - 1);
        ShowCellHighlight(col, row);

        // диагностика: позиция курсора vs позиция подсветки (DIP, с учётом скролла)
        double hx = col * _cell - FieldScroll.HorizontalOffset;
        double hy = row * _cell - FieldScroll.VerticalOffset;
        Storage.Log($"DnD pos=({pos.X:F0},{pos.Y:F0}) подсветка=({hx:F0},{hy:F0}) cell={_cell:F0} → ячейка {col + 1}×{row + 1} off=({FieldScroll.HorizontalOffset:F0},{FieldScroll.VerticalOffset:F0})");
    }

    private void Field_DragLeave(object sender, DragEventArgs e)
    {
        HideCellHighlight();
        Storage.Log("DnD: курсор покинул поле — подсветка скрыта");
    }

    private void Field_Drop(object sender, DragEventArgs e)
    {
        HideCellHighlight();
        var grid = FindChild<Grid>(FieldItems);
        if (grid is null || _cell <= 0)
        {
            _vm.Notify("DnD: сброс невозможен — сетка поля не готова");
            return;
        }

        var pos = e.GetPosition(grid);
        int cols = Math.Max(1, _vm.GridCols);
        int rows = Math.Max(1, _vm.GridRows);
        int col = Math.Clamp((int)(pos.X / _cell), 0, cols - 1);
        int row = Math.Clamp((int)(pos.Y / _cell), 0, rows - 1);

        string formats = string.Join(",", e.Data.GetFormats());
        _vm.Notify($"DnD: сброс pos=({pos.X:F0},{pos.Y:F0}) → ячейка {col + 1}×{row + 1} (данные: {formats})");

        if (e.Data.GetData(typeof(PaletteItemVM)) is PaletteItemVM palette)
            _vm.AddControlFromPalette(palette.Def.Id, col, row);
        else if (e.Data.GetData(typeof(FieldItemVM)) is FieldItemVM field)
            _vm.MoveControlInField(field.Model.Id, col, row);
        else
            _vm.Notify("DnD: сброс — непонятный формат данных: " + formats);

        e.Handled = true;
    }

    // ================= «Призрак» перетаскивания (как в проводнике) =================

    private void StartGhost(string text)
    {
        StopGhost();
        var layer = AdornerLayer.GetAdornerLayer(this);
        if (layer is null) return;

        var visual = new Border
        {
            Background = (Brush)FindResource("B.SurfaceAlt"),
            BorderBrush = (Brush)FindResource("B.Primary"),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Opacity = 0.92,
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = text,
                Foreground = (Brush)FindResource("B.Text"),
                FontSize = 13,
            },
        };
        _ghost = new DragGhostAdorner(this, visual);
        layer.Add(_ghost);
        MoveGhost();
    }

    private void MoveGhost()
    {
        if (_ghost is null) return;
        var p = Mouse.GetPosition(this);
        p.Offset(14, 10); // лёгкий сдвиг, чтобы не закрывать курсор
        _ghost.Update(p);
    }

    private void StopGhost()
    {
        if (_ghost is null) return;
        AdornerLayer.GetAdornerLayer(this)?.Remove(_ghost);
        _ghost = null;
    }

    private void OnGiveFeedback(object sender, GiveFeedbackEventArgs e) => MoveGhost();

    // ================= Подсветка целевой ячейки =================

    private void ShowCellHighlight(int col, int row)
    {
        if (_cellHighlight is null)
        {
            _cellHighlight = new Border
            {
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(55, 59, 130, 246)),
                BorderBrush = (Brush)FindResource("B.Primary"),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(4),
            };
            FieldCanvas.Children.Add(_cellHighlight);
        }

        double x = col * _cell - FieldScroll.HorizontalOffset;
        double y = row * _cell - FieldScroll.VerticalOffset;
        if (x + _cell <= 0 || y + _cell <= 0 ||
            x >= FieldScroll.ViewportWidth || y >= FieldScroll.ViewportHeight)
        {
            _cellHighlight.Visibility = Visibility.Collapsed;
            return;
        }
        _cellHighlight.Width = _cell;
        _cellHighlight.Height = _cell;
        _cellHighlight.Margin = new Thickness(x, y, 0, 0);
        _cellHighlight.Visibility = Visibility.Visible;
    }

    private void HideCellHighlight()
    {
        if (_cellHighlight is not null) _cellHighlight.Visibility = Visibility.Collapsed;
    }

    // ================= Бегунок сетки: плавное перетаскивание с любой точки трека =================

    private bool _sliderDragging;

    private void ScaleSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // если нажали на сам кружок-ползунок — пусть тащит его штатный Thumb
        if (e.OriginalSource is DependencyObject src && FindAncestor<Thumb>(src) is not null) return;

        var slider = (Slider)sender;
        _sliderDragging = true;
        slider.CaptureMouse();
        UpdateSliderFromPoint(slider, e.GetPosition(slider));
        e.Handled = true; // гасим стандартный «прыжок» — едем плавно
    }

    private void ScaleSlider_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_sliderDragging) return;
        var slider = (Slider)sender;
        if (!slider.IsMouseCaptured) { _sliderDragging = false; return; }
        UpdateSliderFromPoint(slider, e.GetPosition(slider));
    }

    private void ScaleSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_sliderDragging) return;
        var slider = (Slider)sender;
        if (slider.IsMouseCaptured) slider.ReleaseMouseCapture();
        _sliderDragging = false;
    }

    private void UpdateSliderFromPoint(Slider slider, Point p)
    {
        double t = Math.Clamp(p.X / Math.Max(slider.ActualWidth, 1), 0, 1);
        int idx = (int)Math.Round(t * (slider.Maximum - slider.Minimum) + slider.Minimum);
        if (Math.Abs(slider.Value - idx) > 0.01) slider.Value = idx; // TwoWay → VM → сетка
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T t) return t;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    // ================= Колесо = масштаб, зажатое колесо = панорама поля =================

    private void Field_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // колесо над полем меняет масштаб сетки; скролл — зажатым колесом или скроллбарами
        e.Handled = true;
        int step = e.Delta > 0 ? 1 : -1;
        _vm.ZoomIndex = Math.Clamp(_vm.ZoomIndex + step, 0, 7); // MK-39: зум, не размер сетки
    }

    private bool _panning;
    private Point _panStart;
    private double _panH, _panV;

    private void Field_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle) return; // панорама — только средней кнопкой
        _panning = true;
        ((UIElement)sender).CaptureMouse();
        _panStart = e.GetPosition(FieldScroll);
        _panH = FieldScroll.HorizontalOffset;
        _panV = FieldScroll.VerticalOffset;
        e.Handled = true;
    }

    private void Field_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_panning) return;
        var p = e.GetPosition(FieldScroll);
        FieldScroll.ScrollToHorizontalOffset(_panH - (p.X - _panStart.X));
        FieldScroll.ScrollToVerticalOffset(_panV - (p.Y - _panStart.Y));
    }

    private void Field_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || !_panning) return;
        _panning = false;
        ((UIElement)sender).ReleaseMouseCapture();
    }

    // ===== адорнер-призрак =====
    private sealed class DragGhostAdorner : Adorner
    {
        private readonly UIElement _child;
        private Point _position;

        public DragGhostAdorner(UIElement adornedElement, UIElement child) : base(adornedElement)
        {
            _child = child;
            AddVisualChild(child);
            IsHitTestVisible = false;
        }

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) => _child;

        protected override Size MeasureOverride(Size constraint)
        {
            _child.Measure(constraint);
            return _child.DesiredSize;
        }

        protected override Size ArrangeOverride(Size size)
        {
            _child.Arrange(new Rect(_position, _child.DesiredSize));
            return size;
        }

        public void Update(Point position)
        {
            _position = position;
            InvalidateArrange();
        }
    }

    // ================= Клавиатура: Delete / Undo / Redo =================

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return; // не мешать редактированию текста

        if (e.Key == Key.Delete)
        {
            if (_vm.DeleteSelectedControl()) e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (e.Key == Key.Z) // Ctrl+Z — отмена, Ctrl+Shift+Z — повтор
            {
                var cmd = shift ? _vm.RedoCommand : _vm.UndoCommand;
                if (cmd.CanExecute(null)) { cmd.Execute(null); e.Handled = true; }
            }
            else if (e.Key == Key.Y && !shift) // Ctrl+Y — повтор
            {
                if (_vm.RedoCommand.CanExecute(null)) { _vm.RedoCommand.Execute(null); e.Handled = true; }
            }
        }
    }

    // ================= Экспорт / импорт проекта =================

    private void ShowExportDialog()
    {
        if (_vm.CurrentProjectName is null) return;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = _vm.CurrentProjectName,
            Filter = "Проект MiniKeyboard (*.json)|*.json|Все файлы (*.*)|*.*",
            DefaultExt = ".json",
        };
        if (dlg.ShowDialog(this) == true) _vm.ExportCurrent(dlg.FileName);
    }

    private void ShowImportDialog()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Проект MiniKeyboard (*.json)|*.json|Все файлы (*.*)|*.*",
            DefaultExt = ".json",
        };
        if (dlg.ShowDialog(this) == true) _vm.ImportFrom(dlg.FileName);
    }

    // ================= Крестик ✕ на карточке =================

    private void CardDelete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FieldItemVM item)
            _vm.RemoveControlFromField(item.Model.Id);
    }
}
