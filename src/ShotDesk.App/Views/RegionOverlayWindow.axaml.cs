using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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
    private PixelRect? _hoveredTarget;
    private Point _startPoint;
    private bool _isSelecting;

    public RegionOverlayWindow() : this(Array.Empty<DisplayInfo>(), null, null)
    {
    }

    public RegionOverlayWindow(
        IReadOnlyList<DisplayInfo> displays,
        SKBitmap? snapshot = null,
        IReadOnlyList<PixelRect>? smartTargets = null)
    {
        InitializeComponent();
        _snapshot = snapshot;
        _smartTargets = smartTargets ?? Array.Empty<PixelRect>();

        if (displays.Count > 0)
        {
            int minX = displays.Min(d => d.Bounds.X);
            int minY = displays.Min(d => d.Bounds.Y);
            int maxX = displays.Max(d => d.Bounds.X + d.Bounds.Width);
            int maxY = displays.Max(d => d.Bounds.Y + d.Bounds.Height);
            _virtualBounds = new PixelRect(minX, minY, maxX - minX, maxY - minY);
            _scale = displays.FirstOrDefault(d => d.IsPrimary)?.ScaleFactor ?? 1.0;
        }
        else
        {
            _virtualBounds = new PixelRect(0, 0, 1920, 1080);
            _scale = 1.0;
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
        UpdateDimMask(null);
        var hintText = this.FindControl<TextBlock>("HintText");
        if (hintText is not null)
            hintText.Text = LocalizedStrings.Current.OverlayHint;
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public Task<PixelRect?> SelectRegionAsync()
    {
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
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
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
        if (_smartTargetBox is null || _sizeBadge is null || _sizeText is null || _smartTargets.Count == 0)
            return;

        double renderScale = DesktopScaling > 0 ? DesktopScaling : _scale;
        int sx = _virtualBounds.X + (int)Math.Round(cursor.X * renderScale);
        int sy = _virtualBounds.Y + (int)Math.Round(cursor.Y * renderScale);

        PixelRect? hit = null;
        foreach (var t in _smartTargets)
        {
            if (sx >= t.X && sx < t.X + t.Width && sy >= t.Y && sy < t.Y + t.Height)
            {
                hit = t.ClampTo(_virtualBounds);
                break;
            }
        }

        _hoveredTarget = hit;
        if (hit is not { } target || target.IsEmpty)
        {
            _smartTargetBox.IsVisible = false;
            _sizeBadge.IsVisible = false;
            UpdateDimMask(null);
            return;
        }

        double left = (target.X - _virtualBounds.X) / renderScale;
        double top = (target.Y - _virtualBounds.Y) / renderScale;
        double width = target.Width / renderScale;
        double height = target.Height / renderScale;

        _smartTargetBox.IsVisible = true;
        Canvas.SetLeft(_smartTargetBox, left);
        Canvas.SetTop(_smartTargetBox, top);
        _smartTargetBox.Width = width;
        _smartTargetBox.Height = height;
        UpdateDimMask(new Rect(left, top, width, height));

        _sizeText.Text = $"{target.Width} × {target.Height} px";
        _sizeBadge.IsVisible = true;
        Canvas.SetLeft(_sizeBadge, left);
        Canvas.SetTop(_sizeBadge, Math.Max(4, top - 30));
    }

    private unsafe void UpdateLoupe(Point cursor)
    {
        if (_snapshot is null || _loupePanel is null || _loupeImage is null || _loupeInfo is null)
            return;

        double renderScale = DesktopScaling > 0 ? DesktopScaling : _scale;
        int px = Math.Clamp((int)Math.Round(cursor.X * renderScale), 0, _snapshot.Width - 1);
        int py = Math.Clamp((int)Math.Round(cursor.Y * renderScale), 0, _snapshot.Height - 1);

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
        if (lx + 120 > Width) lx = cursor.X - 130;
        if (ly + 135 > Height) ly = cursor.Y - 145;
        Canvas.SetLeft(_loupePanel, Math.Max(4, lx));
        Canvas.SetTop(_loupePanel, Math.Max(4, ly));
    }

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
        double renderScale = DesktopScaling > 0 ? DesktopScaling : _scale;

        int x1 = _virtualBounds.X + (int)Math.Round(_startPoint.X * renderScale);
        int y1 = _virtualBounds.Y + (int)Math.Round(_startPoint.Y * renderScale);
        int x2 = _virtualBounds.X + (int)Math.Round(endPoint.X * renderScale);
        int y2 = _virtualBounds.Y + (int)Math.Round(endPoint.Y * renderScale);

        var region = PixelRect.FromPoints(x1, y1, x2, y2).ClampTo(_virtualBounds);
        if ((region.Width < 5 || region.Height < 5) && _hoveredTarget is { } smartTarget && !smartTarget.IsEmpty)
            region = smartTarget;

        Hide();
        _tcs.TrySetResult(region.Width >= 4 && region.Height >= 4 ? region : null);
        Close();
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
        group.Children.Add(new RectangleGeometry(new Rect(0, 0, Width, Height)));
        if (hole is { Width: > 0, Height: > 0 } h)
            group.Children.Add(new RectangleGeometry(h));
        _dimMask.Data = group;
    }
}
