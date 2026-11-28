using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using ShotDesk.Core.Editor;

namespace ShotDesk.App.Controls;

public sealed class SkiaEditorCanvas : Control
{
    private EditorDocument? _document;
    private WriteableBitmap? _previewBitmap;
    private AnnotationItem? _inProgressAnnotation;
    private SKRect? _selectionRect;
    private SKPoint _dragStart;
    private SKPoint _dragCurrent;
    private readonly List<SKPoint> _freehandPoints = new();
    private bool _isDragging;
    private double _zoomFactor = 1.0;

    public AnnotationTool ActiveTool { get; set; } = AnnotationTool.Select;
    public SKColor ActiveColor { get; set; } = new(239, 68, 68);
    public float ActiveStrokeWidth { get; set; } = 3.5f;
    public bool HasSelection => _selectionRect is { Width: >= 2, Height: >= 2 };
    public SKRect? SelectionRect => _selectionRect;
    public double ZoomFactor => _zoomFactor;

    public event EventHandler? DocumentChanged;
    public event EventHandler? SelectionChanged;
    public event EventHandler<double>? ZoomChanged;
    public event EventHandler<SKColor>? ColorPicked;
    public Func<Task<string?>>? RequestTextAsync { get; set; }

    public EditorDocument? Document => _document;

    public void SetZoomFactor(double zoom)
    {
        double clamped = Math.Clamp(zoom, 0.1, 8.0);
        if (Math.Abs(_zoomFactor - clamped) < 0.001) return;
        _zoomFactor = clamped;
        InvalidateMeasure();
        InvalidateVisual();
        ZoomChanged?.Invoke(this, _zoomFactor);
    }

    public void SetDocument(EditorDocument? document)
    {
        _document?.Dispose();
        _document = document;
        _inProgressAnnotation = null;
        _selectionRect = null;
        RebuildPreview();
        InvalidateMeasure();
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        DocumentChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearSelection()
    {
        if (_selectionRect is null) return;
        _selectionRect = null;
        RebuildPreview();
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool EraseSelectionToTransparent()
    {
        if (_document is null || _selectionRect is not { } rect || !HasSelection) return false;
        if (!_document.EraseRegionToTransparent(rect)) return false;
        _selectionRect = null;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        RefreshCanvas();
        return true;
    }

    public bool FillSelectionWithColor()
    {
        if (_document is null || _selectionRect is not { } rect || !HasSelection) return false;
        if (!_document.FillRegionWithColor(rect, ActiveColor)) return false;
        _selectionRect = null;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        RefreshCanvas();
        return true;
    }

    public bool SmartFillSelection()
    {
        if (_document is null || _selectionRect is not { } rect || !HasSelection) return false;
        if (!_document.SmartFillRegion(rect)) return false;
        _selectionRect = null;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        RefreshCanvas();
        return true;
    }

    public void RefreshCanvas()
    {
        RebuildPreview();
        InvalidateMeasure();
        InvalidateVisual();
        DocumentChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_document is null)
            return new Size(640, 400);
        return new Size(_document.Width * _zoomFactor, _document.Height * _zoomFactor);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_previewBitmap is null || _document is null)
            return;

        context.DrawImage(_previewBitmap, new Rect(0, 0, _document.Width * _zoomFactor, _document.Height * _zoomFactor));
    }

    private SKPoint ToImagePoint(Point controlPoint) =>
        ClampPoint(new SKPoint((float)(controlPoint.X / _zoomFactor), (float)(controlPoint.Y / _zoomFactor)));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_document is null || ActiveTool == AnnotationTool.Pan) return;

        var skPt = ToImagePoint(e.GetPosition(this));

        if (ActiveTool == AnnotationTool.StepNumber)
        {
            _document.AddAnnotation(new StepAnnotation
            {
                Center = skPt,
                StepNumber = _document.NextStepNumber,
                StrokeColor = ActiveColor,
                StrokeWidth = ActiveStrokeWidth
            });
            RefreshCanvas();
            return;
        }

        if (ActiveTool == AnnotationTool.Text)
        {
            _ = HandleTextClickAsync(skPt);
            return;
        }

        if (ActiveTool == AnnotationTool.Eyedropper)
        {
            int px = Math.Clamp((int)skPt.X, 0, _document.Width - 1);
            int py = Math.Clamp((int)skPt.Y, 0, _document.Height - 1);
            var picked = _document.BaseBitmap.GetPixel(px, py);
            ActiveColor = picked;
            ColorPicked?.Invoke(this, picked);
            return;
        }

        _isDragging = true;
        _dragStart = skPt;
        _dragCurrent = skPt;
        _freehandPoints.Clear();
        _freehandPoints.Add(skPt);
        if (ActiveTool == AnnotationTool.Select)
            _selectionRect = null;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_isDragging || _document is null) return;

        _dragCurrent = ToImagePoint(e.GetPosition(this));

        if (ActiveTool == AnnotationTool.Select)
        {
            _selectionRect = new SKRect(
                Math.Min(_dragStart.X, _dragCurrent.X),
                Math.Min(_dragStart.Y, _dragCurrent.Y),
                Math.Max(_dragStart.X, _dragCurrent.X),
                Math.Max(_dragStart.Y, _dragCurrent.Y));
            RebuildPreview();
            InvalidateVisual();
            return;
        }

        if (ActiveTool == AnnotationTool.Freehand)
            _freehandPoints.Add(_dragCurrent);

        _inProgressAnnotation = BuildCurrentAnnotation();
        RebuildPreview();
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_isDragging || _document is null) return;

        _isDragging = false;
        e.Pointer.Capture(null);

        if (ActiveTool == AnnotationTool.Select)
        {
            if (!HasSelection)
                _selectionRect = null;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            RebuildPreview();
            InvalidateVisual();
            return;
        }

        if (ActiveTool == AnnotationTool.Crop)
        {
            var rect = new SKRect(
                Math.Min(_dragStart.X, _dragCurrent.X),
                Math.Min(_dragStart.Y, _dragCurrent.Y),
                Math.Max(_dragStart.X, _dragCurrent.X),
                Math.Max(_dragStart.Y, _dragCurrent.Y));
            _inProgressAnnotation = null;
            if (rect.Width >= 8 && rect.Height >= 8)
                _document.Crop(rect);
            RefreshCanvas();
            return;
        }

        var item = BuildCurrentAnnotation();
        _inProgressAnnotation = null;
        if (item is not null)
            _document.AddAnnotation(item);

        RefreshCanvas();
    }

    private async Task HandleTextClickAsync(SKPoint point)
    {
        if (_document is null || RequestTextAsync is null) return;
        var text = await RequestTextAsync();
        if (string.IsNullOrWhiteSpace(text)) return;

        _document.AddAnnotation(new TextAnnotation
        {
            Position = point,
            Text = text,
            StrokeColor = ActiveColor,
            StrokeWidth = ActiveStrokeWidth,
            FontSize = 20f,
            HasBackgroundPill = true
        });
        RefreshCanvas();
    }

    private AnnotationItem? BuildCurrentAnnotation()
    {
        var rect = new SKRect(_dragStart.X, _dragStart.Y, _dragCurrent.X, _dragCurrent.Y);
        return ActiveTool switch
        {
            AnnotationTool.Rectangle or AnnotationTool.Ellipse or AnnotationTool.Highlight or AnnotationTool.Blur =>
                new ShapeAnnotation
                {
                    Kind = ActiveTool,
                    Rect = rect,
                    StrokeColor = ActiveColor,
                    StrokeWidth = ActiveStrokeWidth
                },
            AnnotationTool.Arrow or AnnotationTool.Line =>
                new LineAnnotation
                {
                    HasArrowHead = ActiveTool == AnnotationTool.Arrow,
                    Start = _dragStart,
                    End = _dragCurrent,
                    StrokeColor = ActiveColor,
                    StrokeWidth = ActiveStrokeWidth
                },
            AnnotationTool.Freehand when _freehandPoints.Count > 1 =>
                new FreehandAnnotation
                {
                    Points = _freehandPoints.ToArray(),
                    StrokeColor = ActiveColor,
                    StrokeWidth = ActiveStrokeWidth
                },
            AnnotationTool.Crop =>
                new ShapeAnnotation
                {
                    Kind = AnnotationTool.Rectangle,
                    Rect = rect,
                    StrokeColor = new SKColor(56, 189, 248),
                    StrokeWidth = 2f
                },
            _ => null
        };
    }

    private SKPoint ClampPoint(SKPoint p)
    {
        if (_document is null) return p;
        return new SKPoint(
            Math.Clamp(p.X, 0, _document.Width),
            Math.Clamp(p.Y, 0, _document.Height));
    }

    private unsafe void RebuildPreview()
    {
        if (_document is null)
        {
            _previewBitmap?.Dispose();
            _previewBitmap = null;
            return;
        }

        int w = _document.Width;
        int h = _document.Height;
        if (_previewBitmap is null || _previewBitmap.PixelSize.Width != w || _previewBitmap.PixelSize.Height != h)
        {
            _previewBitmap?.Dispose();
            _previewBitmap = new WriteableBitmap(
                new PixelSize(w, h),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);
        }

        using var surface = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(surface))
        {
            DrawCheckerboard(canvas, w, h);
            canvas.DrawBitmap(_document.BaseBitmap, 0, 0);
            var list = _inProgressAnnotation is null
                ? _document.Annotations
                : _document.Annotations.Concat(new[] { _inProgressAnnotation });
            EditorDocument.RenderAnnotations(canvas, _document.BaseBitmap, list);

            if (_selectionRect is { } sel && sel.Width >= 2 && sel.Height >= 2)
            {
                using var fill = new SKPaint { Color = new SKColor(56, 189, 248, 35), Style = SKPaintStyle.Fill };
                using var border = new SKPaint
                {
                    Color = new SKColor(56, 189, 248),
                    StrokeWidth = 1.5f,
                    Style = SKPaintStyle.Stroke,
                    PathEffect = SKPathEffect.CreateDash(new[] { 6f, 4f }, 0f)
                };
                canvas.DrawRect(sel, fill);
                canvas.DrawRect(sel, border);
            }
        }

        using var locked = _previewBitmap.Lock();
        long byteCount = (long)w * h * 4;
        Buffer.MemoryCopy(surface.GetPixels().ToPointer(), locked.Address.ToPointer(), byteCount, byteCount);
    }

    private static void DrawCheckerboard(SKCanvas canvas, int width, int height)
    {
        const int cell = 12;
        canvas.Clear(new SKColor(30, 41, 59));
        using var altPaint = new SKPaint { Color = new SKColor(51, 65, 85), Style = SKPaintStyle.Fill };
        for (int y = 0; y < height; y += cell)
        {
            int row = y / cell;
            for (int x = (row % 2) * cell; x < width; x += cell * 2)
                canvas.DrawRect(x, y, Math.Min(cell, width - x), Math.Min(cell, height - y), altPaint);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        _document?.Dispose();
        _document = null;
    }
}
