using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using ShotDesk.App.Views;
using ShotDesk.Core.Capture;
using ShotDesk.Core.Editor;
using ShotDesk.Core.Localization;
using ShotDesk.Core.Platform;
using ShotDesk.Core.Settings;
using ShotDesk.Platform.MacOS;
using SkiaSharp;
#if WINDOWS
using ShotDesk.Platform.Windows;
#endif

namespace ShotDesk.App;

public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private TrayIcon? _trayIcon;
    private NativeMenuItem? _widgetMenuItem;
    private readonly Dictionary<int, NativeMenuItem> _delayMenuItems = new();
    private FloatingWidgetWindow? _floatingWidget;
    private EditorWindow? _editorWindow;
    private IScreenCaptureBackend? _captureBackend;
    private IGlobalHotkeyService? _hotkeyService;
    private IClipboardService? _clipboardService;
    private IOcrService? _ocrService;
    private IScrollCaptureService? _scrollService;
    private IStartupService? _startupService;
    private AppSettings _settings = new();
    private bool _isCapturing;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.Exit += OnExit;

            _settings = AppSettings.Load();
            LocalizedStrings.SetLanguage(_settings.Language);
            InitializePlatformServices();
            SetupTrayIcon();
            SyncFloatingWidgetVisibility();
            RegisterHotkeys();
            WireSingleInstance();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void InitializePlatformServices()
    {
#if WINDOWS
        if (OperatingSystem.IsWindows())
        {
            _captureBackend = new WindowsScreenCaptureBackend();
            _hotkeyService = new WindowsGlobalHotkeyService();
            _clipboardService = new WindowsClipboardService();
            _ocrService = new WindowsOcrService();
            _scrollService = new WindowsScrollCaptureService(_captureBackend);
            _startupService = new WindowsStartupService();
            return;
        }
#endif
        if (OperatingSystem.IsMacOS())
        {
            _captureBackend = new MacScreenCaptureBackend();
            _hotkeyService = new MacGlobalHotkeyService();
            _clipboardService = new MacClipboardService();
            _ocrService = new MacOcrService();
            _scrollService = new MacScrollCaptureService(_captureBackend);
            _startupService = new MacStartupService();
        }
    }

    private void SetupTrayIcon()
    {
        var L = LocalizedStrings.Current;
        var menu = new NativeMenu();

        var regionItem = new NativeMenuItem(L.TrayCaptureRegion);
        regionItem.Click += (_, _) => _ = TriggerRegionCaptureAsync();
        menu.Items.Add(regionItem);

        var fullItem = new NativeMenuItem(L.TrayCaptureFullScreen);
        fullItem.Click += (_, _) => _ = TriggerFullScreenCaptureAsync();
        menu.Items.Add(fullItem);

        var windowItem = new NativeMenuItem(L.TrayCaptureActiveWindow);
        windowItem.Click += (_, _) => _ = TriggerActiveWindowCaptureAsync();
        menu.Items.Add(windowItem);

        var scrollItem = new NativeMenuItem(L.TrayCaptureScrolling);
        scrollItem.Click += (_, _) => _ = TriggerScrollingCaptureAsync();
        menu.Items.Add(scrollItem);

        var ocrItem = new NativeMenuItem(L.TrayCaptureOcr);
        ocrItem.Click += (_, _) => _ = TriggerOcrCaptureAsync();
        menu.Items.Add(ocrItem);

        var delayRoot = new NativeMenuItem(L.TrayCaptureDelay);
        var delayMenu = new NativeMenu();
        foreach (int sec in new[] { 0, 3, 5, 10 })
        {
            string label = sec == 0 ? L.DelayNone : L.DelaySeconds(sec);
            var item = new NativeMenuItem(label)
            {
                ToggleType = NativeMenuItemToggleType.CheckBox,
                IsChecked = _settings.CaptureDelaySeconds == sec
            };
            int capturedSec = sec;
            item.Click += (_, _) => SetCaptureDelay(capturedSec);
            _delayMenuItems[sec] = item;
            delayMenu.Items.Add(item);
        }
        delayRoot.Menu = delayMenu;
        menu.Items.Add(delayRoot);

        menu.Items.Add(new NativeMenuItemSeparator());

        var editorItem = new NativeMenuItem(L.TrayOpenEditor);
        editorItem.Click += (_, _) => OpenEditor();
        menu.Items.Add(editorItem);

        var folderItem = new NativeMenuItem(L.TrayOpenCaptureFolder);
        folderItem.Click += (_, _) => OpenCaptureFolder();
        menu.Items.Add(folderItem);

        if (!OperatingSystem.IsMacOS())
        {
            _widgetMenuItem = new NativeMenuItem(L.TrayToggleWidget)
            {
                ToggleType = NativeMenuItemToggleType.CheckBox,
                IsChecked = _settings.EnableFloatingWidget
            };
            _widgetMenuItem.Click += (_, _) => SetFloatingWidgetEnabled(!_settings.EnableFloatingWidget);
            menu.Items.Add(_widgetMenuItem);
        }

        var settingsItem = new NativeMenuItem(L.TraySettings);
        settingsItem.Click += (_, _) => _ = OpenSettingsAsync(0);
        menu.Items.Add(settingsItem);

        var aboutItem = new NativeMenuItem(L.TrayAbout);
        aboutItem.Click += (_, _) => _ = OpenSettingsAsync(3);
        menu.Items.Add(aboutItem);

        menu.Items.Add(new NativeMenuItemSeparator());

        var exitItem = new NativeMenuItem(L.TrayExit);
        exitItem.Click += async (_, _) =>
        {
            if (_editorWindow is null || await _editorWindow.TryCloseAsync())
                _desktop?.Shutdown();
        };
        menu.Items.Add(exitItem);

        WindowIcon? trayBmp = null;
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://ChojemaShotDesk/Assets/shotdesk.png"));
            trayBmp = new WindowIcon(stream);
        }
        catch
        {
            // Fallback without custom icon if asset missing
        }

        _trayIcon = new TrayIcon
        {
            ToolTipText = L.AppTitle,
            Menu = menu,
            IsVisible = true,
            Icon = trayBmp
        };
        _trayIcon.Clicked += (_, _) => _ = TriggerRegionCaptureAsync();
    }

    private void RegisterHotkeys()
    {
        if (_hotkeyService is null) return;
        _hotkeyService.HotkeyPressed += (_, e) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                switch (e.ActionId)
                {
                    case "capture-region":
                        _ = TriggerRegionCaptureAsync();
                        break;
                    case "capture-screen":
                        _ = TriggerFullScreenCaptureAsync();
                        break;
                    case "capture-window":
                        _ = TriggerActiveWindowCaptureAsync();
                        break;
                    case "capture-ocr":
                        _ = TriggerOcrCaptureAsync();
                        break;
                }
            });
        };

        RegisterConfiguredHotkeys();
    }

    private void RegisterConfiguredHotkeys()
    {
        if (_hotkeyService is null) return;
        _hotkeyService.UnregisterAll();
        _hotkeyService.RegisterHotkey("capture-region", _settings.RegionHotkey);
        _hotkeyService.RegisterHotkey("capture-screen", _settings.FullScreenHotkey);
        _hotkeyService.RegisterHotkey("capture-window", _settings.ActiveWindowHotkey);
        _hotkeyService.RegisterHotkey("capture-ocr", _settings.OcrHotkey);
    }

    private void WireSingleInstance()
    {
        if (Program.InstanceGuard is null) return;
        Program.InstanceGuard.ActivationRequested += (_, cmd) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                switch (cmd)
                {
                    case "capture-region":
                        _ = TriggerRegionCaptureAsync();
                        break;
                    case "capture-screen":
                        _ = TriggerFullScreenCaptureAsync();
                        break;
                    case "capture-window":
                        _ = TriggerActiveWindowCaptureAsync();
                        break;
                    default:
                        OpenEditor();
                        break;
                }
            });
        };
        Program.InstanceGuard.StartListening();
    }

    public async Task TriggerRegionCaptureAsync()
    {
        if (_isCapturing || _captureBackend is null) return;
        if (!_captureBackend.EnsureCaptureAccess()) return;
        _isCapturing = true;
        bool restoreWidget = HideWidgetTemporarily();
        try
        {
            if (!await WaitForCaptureDelayAsync())
                return;
            var displays = _captureBackend.GetDisplays();
            var smartTargets = _captureBackend.GetSmartCaptureTargets();
            using var preSnapshot = await _captureBackend.CaptureFullScreenAsync();
            var overlay = new RegionOverlayWindow(displays, preSnapshot?.Bitmap, smartTargets, _settings.IncludeCursorInCapture);
            var region = await overlay.SelectRegionAsync();
            if (_settings.IncludeCursorInCapture != overlay.IncludeCursor)
            {
                _settings.IncludeCursorInCapture = overlay.IncludeCursor;
                _settings.Save();
            }
            if (region is null || region.Value.IsEmpty)
                return;

            // Brief delay so overlay finishes closing before screen read
            await Task.Delay(60);
            using var result = await _captureBackend.CaptureRegionAsync(region.Value);
            CursorAnnotation? cursor = null;
            if (result is not null && overlay.IncludeCursor && overlay.CursorNormalizedPosition is { } relPos)
            {
                cursor = new CursorAnnotation
                {
                    Position = new SKPoint(relPos.X * result.Bitmap.Width, relPos.Y * result.Bitmap.Height),
                    Scale = overlay.CursorScale
                };
            }
            await HandleCaptureResultAsync(result, cursor);
        }
        finally
        {
            if (restoreWidget) _floatingWidget?.Show();
            _isCapturing = false;
        }
    }

    public async Task TriggerFullScreenCaptureAsync()
    {
        if (_isCapturing || _captureBackend is null) return;
        if (!_captureBackend.EnsureCaptureAccess()) return;
        _isCapturing = true;
        bool restoreWidget = HideWidgetTemporarily();
        try
        {
            if (!await WaitForCaptureDelayAsync())
                return;
            await Task.Delay(60);
            using var result = await _captureBackend.CaptureFullScreenAsync();
            await HandleCaptureResultAsync(result);
        }
        finally
        {
            if (restoreWidget) _floatingWidget?.Show();
            _isCapturing = false;
        }
    }

    public async Task TriggerActiveWindowCaptureAsync()
    {
        if (_isCapturing || _captureBackend is null) return;
        if (!_captureBackend.EnsureCaptureAccess()) return;
        _isCapturing = true;
        bool restoreWidget = HideWidgetTemporarily();
        try
        {
            if (!await WaitForCaptureDelayAsync())
                return;
            await Task.Delay(60);
            using var result = await _captureBackend.CaptureActiveWindowAsync(
                _settings.CaptureWindowRoundedCorners,
                _settings.CaptureWindowIncludeShadow);
            await HandleCaptureResultAsync(result);
        }
        finally
        {
            if (restoreWidget) _floatingWidget?.Show();
            _isCapturing = false;
        }
    }

    public async Task TriggerOcrCaptureAsync()
    {
        if (_isCapturing || _captureBackend is null || _ocrService is null) return;
        if (!_captureBackend.EnsureCaptureAccess()) return;
        _isCapturing = true;
        bool restoreWidget = HideWidgetTemporarily();
        try
        {
            if (!await WaitForCaptureDelayAsync())
                return;
            var displays = _captureBackend.GetDisplays();
            var smartTargets = _captureBackend.GetSmartCaptureTargets();
            using var preSnapshot = await _captureBackend.CaptureFullScreenAsync();
            var overlay = new RegionOverlayWindow(displays, preSnapshot?.Bitmap, smartTargets);
            var region = await overlay.SelectRegionAsync();
            if (region is null || region.Value.IsEmpty)
                return;

            await Task.Delay(60);
            using var result = await _captureBackend.CaptureRegionAsync(region.Value);
            if (result is null) return;

            string text = await _ocrService.RecognizeTextAsync(result.Bitmap);
            if (!string.IsNullOrWhiteSpace(text) && _clipboardService is not null)
                await _clipboardService.CopyTextAsync(text);

            var dlg = new OcrResultWindow(text, _clipboardService);
            dlg.Show();
            dlg.Activate();
        }
        finally
        {
            if (restoreWidget) _floatingWidget?.Show();
            _isCapturing = false;
        }
    }

    public async Task TriggerScrollingCaptureAsync()
    {
        if (_isCapturing || _captureBackend is null || _scrollService is null) return;
        if (!_captureBackend.EnsureCaptureAccess()) return;
        _isCapturing = true;
        bool restoreWidget = HideWidgetTemporarily();
        try
        {
            if (!await WaitForCaptureDelayAsync())
                return;
            var displays = _captureBackend.GetDisplays();
            var smartTargets = _captureBackend.GetSmartCaptureTargets();
            using var preSnapshot = await _captureBackend.CaptureFullScreenAsync();
            var overlay = new RegionOverlayWindow(displays, preSnapshot?.Bitmap, smartTargets);
            var region = await overlay.SelectRegionAsync();
            if (region is null || region.Value.IsEmpty)
                return;

            await Task.Delay(80);
            using var result = await _scrollService.CaptureScrollingRegionAsync(region.Value);
            await HandleCaptureResultAsync(result);
        }
        finally
        {
            if (restoreWidget) _floatingWidget?.Show();
            _isCapturing = false;
        }
    }

    private async Task HandleCaptureResultAsync(CaptureResult? result, CursorAnnotation? initialCursor = null)
    {
        if (result is null) return;

        if (result.IsPartial)
        {
            await OpenEditor().LoadBitmapAsync(result.DetachBitmap(), statusMessage: LocalizedStrings.Current.StatusPartialScrollCapture);
            return;
        }

        if (_settings.CopyToClipboardAfterCapture && _clipboardService is not null)
        {
            if (initialCursor is not null)
            {
                using var copy = result.Bitmap.Copy();
                using (var canvas = new SKCanvas(copy))
                    EditorDocument.RenderAnnotations(canvas, result.Bitmap, new[] { initialCursor });
                await _clipboardService.CopyImageAsync(copy);
            }
            else
            {
                await _clipboardService.CopyImageAsync(result.Bitmap);
            }
        }

        if (_settings.OpenEditorAfterCapture)
        {
            var initialAnnotations = initialCursor is null ? null : new AnnotationItem[] { initialCursor };
            await OpenEditor().LoadBitmapAsync(result.DetachBitmap(), initialAnnotations: initialAnnotations);
        }
    }

    private EditorWindow OpenEditor()
    {
        if (_editorWindow is null)
        {
            _editorWindow = new EditorWindow(
                _settings,
                _clipboardService,
                TriggerRegionCaptureAsync,
                () => _ = OpenSettingsAsync(),
                _ocrService);
            _editorWindow.Closed += (_, _) =>
            {
                _editorWindow = null;
                // Reclaim unmanaged Skia/UI buffers promptly for low-memory tray residency
                GC.Collect(1, GCCollectionMode.Optimized, blocking: false);
            };
        }

        _editorWindow.Show();
        _editorWindow.Activate();
        return _editorWindow;
    }

    private async Task OpenSettingsAsync(int initialTab = 0)
    {
        var win = new SettingsWindow(_settings, initialTab);
        bool saved = _editorWindow is not null && _editorWindow.IsVisible
            ? await win.ShowDialog<bool>(_editorWindow)
            : await ShowStandaloneDialogAsync(win);

        if (saved)
        {
            if (_widgetMenuItem is not null)
                _widgetMenuItem.IsChecked = _settings.EnableFloatingWidget;
            _startupService?.SetEnabled(_settings.LaunchAtStartup);
            SyncFloatingWidgetVisibility();
            _floatingWidget?.ApplySettings();
            SyncDelayUi();
            RegisterConfiguredHotkeys();
        }
    }

    private void SetCaptureDelay(int seconds)
    {
        _settings.CaptureDelaySeconds = seconds;
        _settings.Save();
        SyncDelayUi();
    }

    private void SyncDelayUi()
    {
        foreach (var kv in _delayMenuItems)
            kv.Value.IsChecked = kv.Key == _settings.CaptureDelaySeconds;
        _floatingWidget?.UpdateDelayButton();
    }

    private async Task<bool> WaitForCaptureDelayAsync()
    {
        if (_settings.CaptureDelaySeconds <= 0)
            return true;
        var countdown = new CountdownWindow();
        return await countdown.RunCountdownAsync(_settings.CaptureDelaySeconds);
    }

    private static Task<bool> ShowStandaloneDialogAsync(SettingsWindow win)
    {
        var tcs = new TaskCompletionSource<bool>();
        win.Closed += (_, _) => tcs.TrySetResult(win.WasSaved);
        win.Show();
        win.Activate();
        return tcs.Task;
    }

    private void OpenCaptureFolder()
    {
        Directory.CreateDirectory(_settings.DefaultSaveDirectory);
        Process.Start(new ProcessStartInfo
        {
            FileName = _settings.DefaultSaveDirectory,
            UseShellExecute = true
        });
    }

    private void SetFloatingWidgetEnabled(bool enabled)
    {
        _settings.EnableFloatingWidget = enabled;
        _settings.Save();
        if (_widgetMenuItem is not null)
            _widgetMenuItem.IsChecked = enabled;
        SyncFloatingWidgetVisibility();
    }

    private void SyncFloatingWidgetVisibility()
    {
        if (OperatingSystem.IsMacOS())
            return;

        if (_settings.EnableFloatingWidget)
        {
            if (_floatingWidget is null)
            {
                _floatingWidget = new FloatingWidgetWindow(
                    _settings,
                    () => _ = TriggerRegionCaptureAsync(),
                    () => _ = TriggerFullScreenCaptureAsync(),
                    () => _ = TriggerActiveWindowCaptureAsync(),
                    () => OpenEditor(),
                    () => SetFloatingWidgetEnabled(false),
                    SetCaptureDelay);
            }
            _floatingWidget.Show();
        }
        else if (_floatingWidget is not null)
        {
            _floatingWidget.Close();
            _floatingWidget = null;
        }
    }

    private bool HideWidgetTemporarily()
    {
        if (_floatingWidget is null || !_floatingWidget.IsVisible)
            return false;
        _floatingWidget.Hide();
        return true;
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        _hotkeyService?.Dispose();
        _trayIcon?.Dispose();
        _floatingWidget?.Close();
        _editorWindow?.ForceClose();
    }
}
