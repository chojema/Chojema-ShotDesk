using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using ShotDesk.Core.Localization;
using ShotDesk.Core.Settings;

namespace ShotDesk.App.Views;

public partial class FloatingWidgetWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Action _onRegion;
    private readonly Action _onFull;
    private readonly Action _onWindow;
    private readonly Action _onEditor;
    private readonly Action _onHideToTray;
    private readonly Action<int>? _onDelayChanged;
    private readonly DispatcherTimer _fullscreenTimer;
    private readonly Grid _widgetGrid;
    private readonly Control _dragGrip;
    private readonly Button _btnRegion;
    private readonly Button _btnFull;
    private readonly Button _btnWindow;
    private readonly Button _btnEditor;
    private readonly Button _btnDelay;
    private readonly Button _btnHide;
    private bool _isDragging;
    private PixelPoint _dragStartScreen;
    private PixelPoint _windowStartPos;
    private bool _hiddenByFullscreen;

    public FloatingWidgetWindow()
        : this(new AppSettings(), () => { }, () => { }, () => { }, () => { }, () => { })
    {
    }

    public FloatingWidgetWindow(
        AppSettings settings,
        Action onRegion,
        Action onFull,
        Action onWindow,
        Action onEditor,
        Action onHideToTray,
        Action<int>? onDelayChanged = null)
    {
        _settings = settings;
        _onRegion = onRegion;
        _onFull = onFull;
        _onWindow = onWindow;
        _onEditor = onEditor;
        _onHideToTray = onHideToTray;
        _onDelayChanged = onDelayChanged;

        InitializeComponent();

        _widgetGrid = this.FindControl<Grid>("WidgetGrid")!;
        _dragGrip = this.FindControl<Border>("DragGrip")!;
        _btnRegion = this.FindControl<Button>("BtnRegion")!;
        _btnFull = this.FindControl<Button>("BtnFull")!;
        _btnWindow = this.FindControl<Button>("BtnWindow")!;
        _btnEditor = this.FindControl<Button>("BtnEditor")!;
        _btnDelay = this.FindControl<Button>("BtnDelay")!;
        _btnHide = this.FindControl<Button>("BtnHide")!;

        ApplyLocalization();
        ApplySettings();
        RestorePosition();

        _dragGrip.PointerPressed += OnGripPointerPressed;
        _dragGrip.PointerMoved += OnGripPointerMoved;
        _dragGrip.PointerReleased += OnGripPointerReleased;

        _fullscreenTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _fullscreenTimer.Tick += (_, _) => CheckFullscreenAutoHide();
        if (OperatingSystem.IsWindows() && _settings.AutoHideFloatingWidgetInFullscreen)
            _fullscreenTimer.Start();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void ApplyLocalization()
    {
        var L = LocalizedStrings.Current;
        _btnRegion.Content = L.TrayCaptureRegion;
        _btnFull.Content = L.WidgetFull;
        _btnWindow.Content = L.WidgetWindow;
        _btnEditor.Content = L.WidgetEditor;
        this.FindControl<MenuItem>("DelayOpt0")!.Header = L.DelayNone;
        this.FindControl<MenuItem>("DelayOpt3")!.Header = L.DelaySeconds(3);
        this.FindControl<MenuItem>("DelayOpt5")!.Header = L.DelaySeconds(5);
        this.FindControl<MenuItem>("DelayOpt10")!.Header = L.DelaySeconds(10);
        UpdateDelayButton();
        ToolTip.SetTip(_btnHide, L.WidgetHideToTray);
    }

    public void ApplySettings()
    {
        Topmost = _settings.FloatingWidgetTopmost;
        ApplyLayoutShape(_settings.WidgetShape);
    }

    private void ApplyLayoutShape(FloatingWidgetShape shape)
    {
        _widgetGrid.ColumnDefinitions.Clear();
        _widgetGrid.RowDefinitions.Clear();
        var items = new Control[] { _dragGrip, _btnRegion, _btnFull, _btnWindow, _btnEditor, _btnDelay, _btnHide };
        foreach (var item in items)
            item.Margin = new Thickness(3);

        switch (shape)
        {
            case FloatingWidgetShape.Vertical:
                _widgetGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                for (int r = 0; r < items.Length; r++)
                {
                    _widgetGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                    Grid.SetColumn(items[r], 0);
                    Grid.SetRow(items[r], r);
                }
                break;

            case FloatingWidgetShape.Square:
                for (int c = 0; c < 3; c++)
                    _widgetGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                for (int r = 0; r < 3; r++)
                    _widgetGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                // Top bar: grip (cols 0-1), hide (col 2)
                Grid.SetRow(_dragGrip, 0); Grid.SetColumn(_dragGrip, 0); Grid.SetColumnSpan(_dragGrip, 2);
                Grid.SetRow(_btnHide, 0); Grid.SetColumn(_btnHide, 2); Grid.SetColumnSpan(_btnHide, 1);

                // Row 1: Region, Full, Window
                Grid.SetRow(_btnRegion, 1); Grid.SetColumn(_btnRegion, 0); Grid.SetColumnSpan(_btnRegion, 1);
                Grid.SetRow(_btnFull, 1); Grid.SetColumn(_btnFull, 1); Grid.SetColumnSpan(_btnFull, 1);
                Grid.SetRow(_btnWindow, 1); Grid.SetColumn(_btnWindow, 2); Grid.SetColumnSpan(_btnWindow, 1);

                // Row 2: Editor (cols 0-1), Delay (col 2)
                Grid.SetRow(_btnEditor, 2); Grid.SetColumn(_btnEditor, 0); Grid.SetColumnSpan(_btnEditor, 2);
                Grid.SetRow(_btnDelay, 2); Grid.SetColumn(_btnDelay, 2); Grid.SetColumnSpan(_btnDelay, 1);
                break;

            default: // Horizontal
                _widgetGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                for (int c = 0; c < items.Length; c++)
                {
                    _widgetGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                    Grid.SetRow(items[c], 0);
                    Grid.SetColumn(items[c], c);
                    Grid.SetColumnSpan(items[c], 1);
                }
                break;
        }
    }

    public void UpdateDelayButton()
    {
        var L = LocalizedStrings.Current;
        _btnDelay.Content = $"{L.DelaySeconds(_settings.CaptureDelaySeconds)} ▾";
        ToolTip.SetTip(_btnDelay, L.TrayCaptureDelay);
    }

    private void OnDelayClick(object? sender, RoutedEventArgs e)
    {
        _btnDelay.Flyout?.ShowAt(_btnDelay);
    }

    private void OnDelayOptionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item && item.Tag is string s && int.TryParse(s, out int sec))
        {
            if (_onDelayChanged is not null)
                _onDelayChanged(sec);
            else
            {
                _settings.CaptureDelaySeconds = sec;
                _settings.Save();
                UpdateDelayButton();
            }
        }
    }

    private void RestorePosition()
    {
        if (_settings.FloatingWidgetX.HasValue && _settings.FloatingWidgetY.HasValue)
        {
            Position = new PixelPoint(_settings.FloatingWidgetX.Value, _settings.FloatingWidgetY.Value);
            return;
        }

        var primary = Screens.Primary;
        if (primary is not null)
        {
            int x = primary.WorkingArea.X + (primary.WorkingArea.Width - 360) / 2;
            int y = primary.WorkingArea.Y + 14;
            Position = new PixelPoint(Math.Max(0, x), Math.Max(0, y));
        }
    }

    private void OnGripPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _isDragging = true;
        _windowStartPos = Position;
        _dragStartScreen = this.PointToScreen(e.GetPosition(this));
        e.Pointer.Capture((IInputElement?)sender);
    }

    private void OnGripPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isDragging) return;
        var current = this.PointToScreen(e.GetPosition(this));
        Position = new PixelPoint(
            _windowStartPos.X + (current.X - _dragStartScreen.X),
            _windowStartPos.Y + (current.Y - _dragStartScreen.Y));
    }

    private void OnGripPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        e.Pointer.Capture(null);
        _settings.FloatingWidgetX = Position.X;
        _settings.FloatingWidgetY = Position.Y;
        _settings.Save();
    }

    private void CheckFullscreenAutoHide()
    {
        if (!OperatingSystem.IsWindows() || !_settings.AutoHideFloatingWidgetInFullscreen)
            return;

        bool fullscreenActive = IsForegroundFullscreenWindows();
        if (fullscreenActive && IsVisible)
        {
            _hiddenByFullscreen = true;
            Hide();
        }
        else if (!fullscreenActive && _hiddenByFullscreen)
        {
            _hiddenByFullscreen = false;
            Show();
        }
    }

    private static bool IsForegroundFullscreenWindows()
    {
        if (SHQueryUserNotificationState(out int state) == 0 && (state == 2 || state == 3 || state == 4))
            return true;

        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero || hwnd == GetShellWindow() || hwnd == GetDesktopWindow())
            return false;

        if (!GetWindowRect(hwnd, out RECT winRect))
            return false;

        IntPtr monitor = MonitorFromWindow(hwnd, 2);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref mi))
            return false;

        return winRect.Left <= mi.rcMonitor.Left &&
               winRect.Top <= mi.rcMonitor.Top &&
               winRect.Right >= mi.rcMonitor.Right &&
               winRect.Bottom >= mi.rcMonitor.Bottom;
    }

    private void OnRegionClick(object? sender, RoutedEventArgs e) => _onRegion();
    private void OnFullClick(object? sender, RoutedEventArgs e) => _onFull();
    private void OnWindowClick(object? sender, RoutedEventArgs e) => _onWindow();
    private void OnEditorClick(object? sender, RoutedEventArgs e) => _onEditor();
    private void OnHideClick(object? sender, RoutedEventArgs e) => _onHideToTray();

    protected override void OnClosed(EventArgs e)
    {
        _fullscreenTimer.Stop();
        base.OnClosed(e);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int pquns);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
}
