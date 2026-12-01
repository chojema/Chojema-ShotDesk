using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System.Runtime.InteropServices;
using SkiaSharp;
using ShotDesk.Core.Capture;
using ShotDesk.Core.Localization;
using PixelRect = ShotDesk.Core.Capture.PixelRect;

namespace ShotDesk.App.Views;

public partial class RegionOverlayWindow : Window
{
    private readonly TaskCompletionSource<PixelRect?> _tcs = new();
    private readonly PixelRect _virtualBounds;
    private readonly double _scale;
    private readonly int _primaryHeight;
    private readonly SKBitmap? _snapshot;
    private readonly IReadOnlyList<PixelRect> _smartTargets;
    private WriteableBitmap? _loupeBitmap;
    private Border? _smartTargetBox;
    private Border? _selectionBox;
    private Avalonia.Controls.Shapes.Path? _dimMask;
    private Border? _sizeBadge;
    private TextBlock? _sizeText;
    private Border? _loupePanel;
    private Image? _loupeImage;
    private TextBlock? _loupeInfo;
    private Border? _hintBanner;
    private CheckBox? _includeCursorCheck;
    private PixelRect? _hoveredTarget;
    private IReadOnlyList<PixelRect> _hoveredHierarchy = Array.Empty<PixelRect>();
    private int _hoveredHierarchyIndex;
    private Point _lastCursor;
    private Point _startPoint;
    private bool _isSelecting;

    public bool IncludeCursor { get; private set; }
    public SKPoint? CursorNormalizedPosition { get; private set; }
    public float CursorScale => (float)(DesktopScaling > 0 ? DesktopScaling : _scale);

    public RegionOverlayWindow() : this(Array.Empty<DisplayInfo>(), null, null, false)
    {
    }

    public RegionOverlayWindow(
        IReadOnlyList<DisplayInfo> displays,
        SKBitmap? snapshot = null,
        IReadOnlyList<PixelRect>? smartTargets = null,
        bool includeCursor = false)
    {
        InitializeComponent();
        _snapshot = snapshot;
        _smartTargets = smartTargets ?? Array.Empty<PixelRect>();
        IncludeCursor = includeCursor;

        if (displays.Count > 0)
        {
            int minX = displays.Min(d => d.Bounds.X);
            int minY = displays.Min(d => d.Bounds.Y);
            int maxX = displays.Max(d => d.Bounds.X + d.Bounds.Width);
            int maxY = displays.Max(d => d.Bounds.Y + d.Bounds.Height);
            _virtualBounds = new PixelRect(minX, minY, maxX - minX, maxY - minY);
            var primary = displays.FirstOrDefault(d => d.IsPrimary) ?? displays[0];
            _scale = primary.ScaleFactor;
            _primaryHeight = primary.Bounds.Height;
        }
        else
        {
            _virtualBounds = new PixelRect(0, 0, 1920, 1080);
            _scale = 1.0;
            _primaryHeight = _virtualBounds.Height;
        }

        Position = new PixelPoint(_virtualBounds.X, _virtualBounds.Y);
        Width = _virtualBounds.Width / _scale;
        Height = _virtualBounds.Height / _scale;

        _smartTargetBox = this.FindControl<Border>("SmartTargetBox");
        _selectionBox = this.FindControl<Border>("SelectionBox");
        _sizeBadge = this.FindControl<Border>("SizeBadge");
        _sizeText = this.FindControl<TextBlock>("SizeText");
        _loupePanel = this.FindControl<Border>("LoupePanel");
        _loupeImage = this.FindControl<Image>("LoupeImage");
        _loupeInfo = this.FindControl<TextBlock>("LoupeInfo");
        _dimMask = this.FindControl<Avalonia.Controls.Shapes.Path>("DimMask");
        _hintBanner = this.FindControl<Border>("HintBanner");
        _includeCursorCheck = this.FindControl<CheckBox>("IncludeCursorCheck");
        UpdateDimMask(null);
        var hintText = this.FindControl<TextBlock>("HintText");
        if (hintText is not null)
            hintText.Text = LocalizedStrings.Current.OverlayHint;
        if (_includeCursorCheck is not null)
        {
            _includeCursorCheck.Content = LocalizedStrings.Current.OverlayIncludeCursor;
            _includeCursorCheck.IsChecked = IncludeCursor;
            _includeCursorCheck.IsCheckedChanged += (_, _) =>
                IncludeCursor = _includeCursorCheck.IsChecked == true;
        }
    }

    // macOS display bounds, window bounds and screencapture -R all use points, which equal Avalonia DIPs.
    private double ScreenUnitsPerDip =>
        OperatingSystem.IsMacOS() ? 1.0 : DesktopScaling > 0 ? DesktopScaling : _scale;

    // Real screen position of the canvas origin: macOS may push the window below the menu bar
    // or inset the content, so the requested Position is not reliable.
    private PixelPoint ClientOrigin => this.PointToScreen(new Point(0, 0));

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public Task<PixelRect?> SelectRegionAsync()
    {
        // A menu-bar click leaves the app inactive, and AppKit then swallows the first click on the overlay.
        if (OperatingSystem.IsMacOS())
        {
            IntPtr app = ObjcGetId(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            ObjcSetBool(app, sel_registerName("activateIgnoringOtherApps:"), true);
        }
        Show();
        Activate();
        return _tcs.Task;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            _tcs.TrySetResult(null);
            Close();
            return;
        }
        if (e.Key == Key.Tab && !_isSelecting && _hoveredHierarchy.Count > 1)
        {
            int delta = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1;
            CycleHoveredHierarchy(delta);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.C && !_isSelecting && _includeCursorCheck is not null)
        {
            _includeCursorCheck.IsChecked = !(_includeCursorCheck.IsChecked == true);
            e.Handled = true;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_isSelecting || _hoveredHierarchy.Count <= 1 || Math.Abs(e.Delta.Y) < 0.001)
            return;

        int delta = e.Delta.Y < 0 ? 1 : -1;
        CycleHoveredHierarchy(delta);
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        if (IsInsideHintBanner(e.Source))
            return;

        _isSelecting = true;
        _startPoint = e.GetPosition(this);
        if (_smartTargetBox is not null)
            _smartTargetBox.IsVisible = false;
        e.Pointer.Capture(this);
        UpdateSelectionVisual(_startPoint, _startPoint);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        UpdateLoupe(pos);
        if (!_isSelecting)
        {
            UpdateSmartHover(pos);
            return;
        }
        UpdateSelectionVisual(_startPoint, pos);
    }

    private void UpdateSmartHover(Point cursor)
    {
        _lastCursor = cursor;
        if (_smartTargetBox is null || _sizeBadge is null || _sizeText is null || _smartTargets.Count == 0)
            return;

        double renderScale = ScreenUnitsPerDip;
        var origin = ClientOrigin;
        int sx = origin.X + (int)Math.Round(cursor.X * renderScale);
        int sy = origin.Y + (int)Math.Round(cursor.Y * renderScale);

        var hierarchy = SmartTargetSelector.FindHierarchyAt(_smartTargets, sx, sy, _virtualBounds);
        bool sameInnermost = _hoveredHierarchy.Count > 0 && hierarchy.Count > 0 && _hoveredHierarchy[0] == hierarchy[0];
        _hoveredHierarchy = hierarchy;
        if (!sameInnermost)
            _hoveredHierarchyIndex = 0;
        else if (_hoveredHierarchyIndex >= hierarchy.Count)
            _hoveredHierarchyIndex = 0;

        ApplyHoveredTarget();
    }

    private void CycleHoveredHierarchy(int delta)
    {
        if (_hoveredHierarchy.Count <= 1) return;
        _hoveredHierarchyIndex = (_hoveredHierarchyIndex + delta % _hoveredHierarchy.Count + _hoveredHierarchy.Count) % _hoveredHierarchy.Count;
        ApplyHoveredTarget();
    }

    private void ApplyHoveredTarget()
    {
        if (_smartTargetBox is null || _sizeBadge is null || _sizeText is null)
            return;

        if (_hoveredHierarchy.Count == 0)
        {
            _hoveredTarget = null;
            _smartTargetBox.IsVisible = false;
            _sizeBadge.IsVisible = false;
            UpdateDimMask(null);
            return;
        }

        var target = _hoveredHierarchy[_hoveredHierarchyIndex];
        _hoveredTarget = target;

        double renderScale = ScreenUnitsPerDip;
        var origin = ClientOrigin;
        double left = (target.X - origin.X) / renderScale;
        double top = (target.Y - origin.Y) / renderScale;
        double width = target.Width / renderScale;
        double height = target.Height / renderScale;

        _smartTargetBox.IsVisible = true;
        Canvas.SetLeft(_smartTargetBox, left);
        Canvas.SetTop(_smartTargetBox, top);
        _smartTargetBox.Width = width;
        _smartTargetBox.Height = height;
        UpdateDimMask(new Rect(left, top, width, height));

        string levelSuffix = _hoveredHierarchy.Count > 1
            ? $"  [{_hoveredHierarchyIndex + 1}/{_hoveredHierarchy.Count}]"
            : string.Empty;
        _sizeText.Text = $"{target.Width} × {target.Height} px{levelSuffix}";
        _sizeBadge.IsVisible = true;
        Canvas.SetLeft(_sizeBadge, left);
        Canvas.SetTop(_sizeBadge, Math.Max(4, top - 30));
    }

    private unsafe void UpdateLoupe(Point cursor)
    {
        if (_snapshot is null || _loupePanel is null || _loupeImage is null || _loupeInfo is null)
            return;

        double renderScale = DesktopScaling > 0 ? DesktopScaling : _scale;
        var origin = ClientOrigin;
        double offX = (origin.X - _virtualBounds.X) / ScreenUnitsPerDip;
        double offY = (origin.Y - _virtualBounds.Y) / ScreenUnitsPerDip;
        int px = Math.Clamp((int)Math.Round((cursor.X + offX) * renderScale), 0, _snapshot.Width - 1);
        int py = Math.Clamp((int)Math.Round((cursor.Y + offY) * renderScale), 0, _snapshot.Height - 1);

        const int gridSize = 15; // 15x15 pixel sample zoomed in 96x96
        const int half = gridSize / 2;

        _loupeBitmap ??= new WriteableBitmap(
            new PixelSize(gridSize, gridSize),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);

        using (var locked = _loupeBitmap.Lock())
        {
            byte* dst = (byte*)locked.Address.ToPointer();
            for (int dy = -half; dy <= half; dy++)
            {
                int sy = Math.Clamp(py + dy, 0, _snapshot.Height - 1);
                for (int dx = -half; dx <= half; dx++)
                {
                    int sx = Math.Clamp(px + dx, 0, _snapshot.Width - 1);
                    var c = _snapshot.GetPixel(sx, sy);
                    int idx = ((dy + half) * gridSize + (dx + half)) * 4;
                    if (dx == 0 && dy == 0)
                    {
                        dst[idx] = 248; dst[idx + 1] = 189; dst[idx + 2] = 56; dst[idx + 3] = 255;
                    }
                    else
                    {
                        dst[idx] = c.Blue; dst[idx + 1] = c.Green; dst[idx + 2] = c.Red; dst[idx + 3] = 255;
                    }
                }
            }
        }

        _loupeImage.Source = _loupeBitmap;
        var centerColor = _snapshot.GetPixel(px, py);
        _loupeInfo.Text = $"({px},{py}) #{centerColor.Red:X2}{centerColor.Green:X2}{centerColor.Blue:X2}";
        _loupePanel.IsVisible = true;

        double lx = cursor.X + 22;
        double ly = cursor.Y + 22;
        if (lx + 120 > ClientSize.Width) lx = cursor.X - 130;
        if (ly + 135 > ClientSize.Height) ly = cursor.Y - 145;
        Canvas.SetLeft(_loupePanel, Math.Max(4, lx));
        Canvas.SetTop(_loupePanel, Math.Max(4, ly));
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (OperatingSystem.IsMacOS())
            CoverMenuBar();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (!_isSelecting && _hoveredTarget is null)
            UpdateDimMask(null);
    }

    // AppKit keeps floating windows below the menu bar; raise above it and restore the full-screen frame.
    private void CoverMenuBar()
    {
        if (TryGetPlatformHandle() is not { } handle || handle.Handle == IntPtr.Zero)
            return;
        const long NSStatusWindowLevel = 25; // menu bar is 24
        ObjcSetLong(handle.Handle, sel_registerName("setLevel:"), NSStatusWindowLevel);
        // Cocoa frames use a bottom-left origin on the primary display.
        var frame = new NSRect(
            _virtualBounds.X,
            _primaryHeight - (_virtualBounds.Y + _virtualBounds.Height),
            _virtualBounds.Width,
            _virtualBounds.Height);
        ObjcSetFrame(handle.Handle, sel_registerName("setFrame:display:"), frame, true);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NSRect(double X, double Y, double Width, double Height);

    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr sel_registerName(string name);

    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr objc_getClass(string name);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr ObjcGetId(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern void ObjcSetBool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern void ObjcSetLong(IntPtr receiver, IntPtr selector, long value);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern void ObjcSetFrame(IntPtr receiver, IntPtr selector, NSRect frame, [MarshalAs(UnmanagedType.I1)] bool display);

    protected override void OnClosed(EventArgs e)
    {
        _loupeBitmap?.Dispose();
        _loupeBitmap = null;
        base.OnClosed(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_isSelecting) return;

        _isSelecting = false;
        e.Pointer.Capture(null);

        var endPoint = e.GetPosition(this);
        double renderScale = ScreenUnitsPerDip;

        var origin = ClientOrigin;
        int x1 = origin.X + (int)Math.Round(_startPoint.X * renderScale);
        int y1 = origin.Y + (int)Math.Round(_startPoint.Y * renderScale);
        int x2 = origin.X + (int)Math.Round(endPoint.X * renderScale);
        int y2 = origin.Y + (int)Math.Round(endPoint.Y * renderScale);

        var region = PixelRect.FromPoints(x1, y1, x2, y2).ClampTo(_virtualBounds);
        bool usedSmartTarget = false;
        if ((region.Width < 5 || region.Height < 5) && _hoveredTarget is { } smartTarget && !smartTarget.IsEmpty)
        {
            region = smartTarget;
            usedSmartTarget = true;
        }

        if (IncludeCursor && region.Width >= 4 && region.Height >= 4)
        {
            float relX = (x2 - region.X) / (float)region.Width;
            float relY = (y2 - region.Y) / (float)region.Height;
            CursorNormalizedPosition = usedSmartTarget
                ? new SKPoint(Math.Clamp(relX, 0.02f, 0.96f), Math.Clamp(relY, 0.02f, 0.96f))
                : new SKPoint(Math.Clamp(relX, 0.08f, 0.90f), Math.Clamp(relY, 0.08f, 0.90f));
        }

        Hide();
        _tcs.TrySetResult(region.Width >= 4 && region.Height >= 4 ? region : null);
        Close();
    }

    private bool IsInsideHintBanner(object? source)
    {
        if (_hintBanner is null || source is not Visual visual)
            return false;
        Visual? current = visual;
        while (current is not null)
        {
            if (ReferenceEquals(current, _hintBanner))
                return true;
            current = Avalonia.VisualTree.VisualExtensions.GetVisualParent(current);
        }
        return false;
    }

    private void UpdateSelectionVisual(Point a, Point b)
    {
        if (_selectionBox is null || _sizeBadge is null || _sizeText is null)
            return;

        double left = Math.Min(a.X, b.X);
        double top = Math.Min(a.Y, b.Y);
        double width = Math.Abs(b.X - a.X);
        double height = Math.Abs(b.Y - a.Y);

        _selectionBox.IsVisible = true;
        Canvas.SetLeft(_selectionBox, left);
        Canvas.SetTop(_selectionBox, top);
        _selectionBox.Width = width;
        _selectionBox.Height = height;
        UpdateDimMask(new Rect(left, top, width, height));

        double renderScale = DesktopScaling > 0 ? DesktopScaling : _scale;
        int pxW = (int)Math.Round(width * renderScale);
        int pxH = (int)Math.Round(height * renderScale);
        _sizeText.Text = $"{pxW} × {pxH} px";
        _sizeBadge.IsVisible = width > 10 && height > 10;
        Canvas.SetLeft(_sizeBadge, left);
        Canvas.SetTop(_sizeBadge, Math.Max(4, top - 30));
    }

    private void UpdateDimMask(Rect? hole)
    {
        if (_dimMask is null) return;
        var group = new GeometryGroup { FillRule = FillRule.EvenOdd };
        group.Children.Add(new RectangleGeometry(new Rect(ClientSize)));
        if (hole is { Width: > 0, Height: > 0 } h)
            group.Children.Add(new RectangleGeometry(h));
        _dimMask.Data = group;
    }
}
