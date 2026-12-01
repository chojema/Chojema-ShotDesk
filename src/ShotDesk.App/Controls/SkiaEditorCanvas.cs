using System.Globalization;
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
    private static readonly IBrush CropScrimBrush = new SolidColorBrush(Color.FromArgb(145, 15, 23, 42));
    private static readonly IBrush CropHandleFill = Brushes.White;
    private static readonly IBrush CropBadgeFill = new SolidColorBrush(Color.FromArgb(215, 15, 23, 42));
    private static readonly Pen CropBorderOuterPen = new(new SolidColorBrush(Color.FromArgb(180, 15, 23, 42)), 3.0);
    private static readonly Pen CropBorderPen = new(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 2.0);
    private static readonly Pen CropGridPen = new(new SolidColorBrush(Color.FromArgb(90, 248, 250, 252)), 1.0);
    private static readonly Pen CropHandleStroke = new(new SolidColorBrush(Color.FromRgb(2, 132, 199)), 1.8);
    private static readonly Pen CropCornerAccentPen = new(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 3.0);

    private EditorDocument? _document;
    private WriteableBitmap? _previewBitmap;
    private AnnotationItem? _inProgressAnnotation;
    private AnnotationTool _activeTool = AnnotationTool.Select;
    private SKRect? _selectionRect;
    private SelectionMask? _selectionMask;
    private Guid? _selectedCursorId;
    private bool _isDraggingCursor;
    private SKPoint _cursorDragDelta;
    private (int X, int Y)? _lastWandSeed;
    private int _magicWandTolerance = 24;
    private bool _magicWandContiguous = true;
    private SKRect? _cropRect;
    private SKRect _cropInitialRect;
    private CropHandle _activeCropHandle = CropHandle.None;
    private SKPoint _dragStart;
    private SKPoint _dragCurrent;
    private readonly List<SKPoint> _freehandPoints = new();
    private bool _isDragging;
    private double _zoomFactor = 1.0;

    public SkiaEditorCanvas()
    {
        ClipToBounds = false;
    }

    public AnnotationTool ActiveTool
    {
        get => _activeTool;
        set
        {
            bool wasCrop = _activeTool == AnnotationTool.Crop || _cropRect is not null;
            _activeTool = value;

            if (value == AnnotationTool.Crop)
            {
                if (_selectionRect is not null)
                    ClearSelection();
                _cropRect = _document is not null ? new SKRect(0, 0, _document.Width, _document.Height) : null;
                _activeCropHandle = CropHandle.None;
                InvalidateVisual();
                CropModeChanged?.Invoke(this, EventArgs.Empty);
            }
            else if (wasCrop)
            {
                _cropRect = null;
                _activeCropHandle = CropHandle.None;
                Cursor = value == AnnotationTool.MagicWand ? new Cursor(StandardCursorType.Cross) : null;
                InvalidateVisual();
                CropModeChanged?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                Cursor = value == AnnotationTool.MagicWand ? new Cursor(StandardCursorType.Cross) : null;
            }
        }
    }

    public SKColor ActiveColor { get; set; } = new(239, 68, 68);
    public float ActiveStrokeWidth { get; set; } = 3.5f;
    public CursorKind ActiveCursorKind { get; set; } = CursorKind.Pointer;
    public bool HasSelection => (_selectionRect is { Width: >= 2, Height: >= 2 }) || (_selectionMask is { IsEmpty: false });
    public bool HasCursorAnnotation => _document?.Annotations.OfType<CursorAnnotation>().Any() == true;
    public bool HasSelectedCursor => _selectedCursorId is { } id && FindCursorById(id) is not null;
    public SKRect? SelectionRect => _selectionRect;
    public SelectionMask? SelectionMask => _selectionMask;
    public int MagicWandTolerance => _magicWandTolerance;
    public bool MagicWandContiguous => _magicWandContiguous;
    public bool IsCropActive => _activeTool == AnnotationTool.Crop && _cropRect is not null && _document is not null;
    public SKRect? CropRect => _cropRect;
    public bool HasPendingCropChanges =>
        _cropRect is { } r && _document is not null &&
        (r.Left > 0.5f || r.Top > 0.5f || r.Right < _document.Width - 0.5f || r.Bottom < _document.Height - 0.5f);
    public double ZoomFactor => _zoomFactor;

    public event EventHandler? DocumentChanged;
    public event EventHandler? SelectionChanged;
    public event EventHandler? CropModeChanged;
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
        _selectionMask = null;
        _selectedCursorId = null;
        _isDraggingCursor = false;
        _cursorDragDelta = SKPoint.Empty;
        _lastWandSeed = null;
        _cropRect = _activeTool == AnnotationTool.Crop && document is not null
            ? new SKRect(0, 0, document.Width, document.Height)
            : null;
        _activeCropHandle = CropHandle.None;
        RebuildPreview();
        InvalidateMeasure();
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        CropModeChanged?.Invoke(this, EventArgs.Empty);
        DocumentChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetMagicWandOptions(int tolerance, bool contiguous)
    {
        int clamped = Math.Clamp(tolerance, 0, 255);
        if (_magicWandTolerance == clamped && _magicWandContiguous == contiguous)
            return;

        _magicWandTolerance = clamped;
        _magicWandContiguous = contiguous;

        if (_document is not null && _lastWandSeed is { } seed && _selectionMask is not null)
            SelectMagicWandAt(seed.X, seed.Y);
    }

    public void SelectMagicWandAt(int x, int y)
    {
        if (_document is null) return;
        int px = Math.Clamp(x, 0, _document.Width - 1);
        int py = Math.Clamp(y, 0, _document.Height - 1);
        _selectionRect = null;
        _lastWandSeed = (px, py);
        var mask = ImageRegionOperations.CreateMagicWandMask(
            _document.BaseBitmap, px, py, _magicWandTolerance, _magicWandContiguous);
        _selectionMask = mask.IsEmpty ? null : mask;
        RebuildPreview();
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool ApplyCrop()
    {
        if (_document is null || _cropRect is not { } rect)
            return false;

        bool cropped = _document.Crop(rect);
        _cropRect = null;
        _activeCropHandle = CropHandle.None;
        _selectionRect = null;
        _activeTool = AnnotationTool.Select;
        Cursor = null;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        CropModeChanged?.Invoke(this, EventArgs.Empty);

        if (cropped)
            RefreshCanvas();
        else
            InvalidateVisual();

        return cropped;
    }

    public void CancelCrop()
    {
        if (_activeTool != AnnotationTool.Crop && _cropRect is null)
            return;

        _cropRect = null;
        _activeCropHandle = CropHandle.None;
        _activeTool = AnnotationTool.Select;
        Cursor = null;
        InvalidateVisual();
        CropModeChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearSelection()
    {
        if (_selectionRect is null && _selectionMask is null && _selectedCursorId is null) return;
        _selectionRect = null;
        _selectionMask = null;
        _selectedCursorId = null;
        _isDraggingCursor = false;
        _cursorDragDelta = SKPoint.Empty;
        _lastWandSeed = null;
        RebuildPreview();
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool RemoveCursorAnnotation()
    {
        if (_document is null) return false;
        Guid? targetId = HasSelectedCursor
            ? _selectedCursorId
            : _document.Annotations.OfType<CursorAnnotation>().LastOrDefault()?.Id;
        if (targetId is not { } id || !_document.RemoveAnnotation(id))
            return false;

        _selectedCursorId = null;
        _isDraggingCursor = false;
        _cursorDragDelta = SKPoint.Empty;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        RefreshCanvas();
        return true;
    }

    public bool EraseSelectionToTransparent()
    {
        if (_document is null || !HasSelection) return false;
        bool ok = _selectionMask is { IsEmpty: false } mask
            ? _document.EraseMaskToTransparent(mask)
            : _selectionRect is { } rect && _document.EraseRegionToTransparent(rect);
        if (!ok) return false;
        _selectionRect = null;
        _selectionMask = null;
        _selectedCursorId = null;
        _isDraggingCursor = false;
        _cursorDragDelta = SKPoint.Empty;
        _lastWandSeed = null;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        RefreshCanvas();
        return true;
    }

    public bool FillSelectionWithColor()
    {
        if (_document is null || !HasSelection) return false;
        bool ok = _selectionMask is { IsEmpty: false } mask
            ? _document.FillMaskWithColor(mask, ActiveColor)
            : _selectionRect is { } rect && _document.FillRegionWithColor(rect, ActiveColor);
        if (!ok) return false;
        _selectionRect = null;
        _selectionMask = null;
        _selectedCursorId = null;
        _isDraggingCursor = false;
        _cursorDragDelta = SKPoint.Empty;
        _lastWandSeed = null;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        RefreshCanvas();
        return true;
    }

    public bool SmartFillSelection()
    {
        if (_document is null || !HasSelection) return false;
        bool ok = _selectionMask is { IsEmpty: false } mask
            ? _document.SmartFillMask(mask)
            : _selectionRect is { } rect && _document.SmartFillRegion(rect);
        if (!ok) return false;
        _selectionRect = null;
        _selectionMask = null;
        _selectedCursorId = null;
        _isDraggingCursor = false;
        _cursorDragDelta = SKPoint.Empty;
        _lastWandSeed = null;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        RefreshCanvas();
        return true;
    }

    public void RefreshCanvas()
    {
        if (_selectionMask is not null && (_document is null || _selectionMask.Width != _document.Width || _selectionMask.Height != _document.Height))
        {
            _selectionMask = null;
            _lastWandSeed = null;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
        if (_cropRect is not null)
        {
            _cropRect = _document is not null
                ? new SKRect(0, 0, _document.Width, _document.Height)
                : null;
            CropModeChanged?.Invoke(this, EventArgs.Empty);
        }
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

        if (IsCropActive && _cropRect is { } cropRect)
            DrawCropOverlay(context, cropRect);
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

        if (ActiveTool == AnnotationTool.CursorStamp)
        {
            float scale = ActiveStrokeWidth <= 2.5f ? 1.25f : ActiveStrokeWidth <= 5f ? 1.85f : 2.6f;
            var stamp = new CursorAnnotation
            {
                Position = skPt,
                Kind = ActiveCursorKind,
                Scale = scale,
                StrokeColor = ActiveColor,
                StrokeWidth = ActiveStrokeWidth
            };
            _document.AddAnnotation(stamp);
            _selectedCursorId = stamp.Id;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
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

        if (ActiveTool == AnnotationTool.MagicWand)
        {
            SelectMagicWandAt((int)skPt.X, (int)skPt.Y);
            return;
        }

        if (ActiveTool == AnnotationTool.Crop)
        {
            if (_cropRect is null)
                _cropRect = new SKRect(0, 0, _document.Width, _document.Height);
            var hit = HitTestCropHandle(e.GetPosition(this));
            if (e.ClickCount >= 2 && hit == CropHandle.Move && HasPendingCropChanges)
            {
                ApplyCrop();
                e.Handled = true;
                return;
            }
            _activeCropHandle = hit;
            _cropInitialRect = _cropRect.Value;
            _dragStart = skPt;
            _dragCurrent = skPt;
            _isDragging = true;
            e.Pointer.Capture(this);
            UpdateCropCursor(_activeCropHandle);
            return;
        }

        _isDragging = true;
        _dragStart = skPt;
        _dragCurrent = skPt;
        _freehandPoints.Clear();
        _freehandPoints.Add(skPt);
        if (ActiveTool == AnnotationTool.Select)
        {
            var hitCursor = HitTestCursor(skPt);
            if (hitCursor is not null)
            {
                _selectionRect = null;
                _selectionMask = null;
                _lastWandSeed = null;
                _selectedCursorId = hitCursor.Id;
                _isDraggingCursor = true;
                _dragStart = skPt;
                _dragCurrent = skPt;
                _cursorDragDelta = SKPoint.Empty;
                e.Pointer.Capture(this);
                Cursor = new Cursor(StandardCursorType.SizeAll);
                RebuildPreview();
                InvalidateVisual();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            _selectedCursorId = null;
            _selectionRect = null;
            _selectionMask = null;
            _lastWandSeed = null;
        }
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_document is null) return;

        if (_isDraggingCursor)
        {
            _dragCurrent = ToImagePoint(e.GetPosition(this));
            _cursorDragDelta = new SKPoint(_dragCurrent.X - _dragStart.X, _dragCurrent.Y - _dragStart.Y);
            RebuildPreview();
            InvalidateVisual();
            return;
        }

        if (!_isDragging)
        {
            if (IsCropActive)
                UpdateCropCursor(HitTestCropHandle(e.GetPosition(this)));
            else if (ActiveTool == AnnotationTool.Select)
                Cursor = HitTestCursor(ToImagePoint(e.GetPosition(this))) is not null
                    ? new Cursor(StandardCursorType.SizeAll)
                    : null;
            return;
        }

        _dragCurrent = ToImagePoint(e.GetPosition(this));

        if (ActiveTool == AnnotationTool.Crop && _cropRect is not null)
        {
            _cropRect = EditorDocument.AdjustCropRect(
                _cropInitialRect,
                _activeCropHandle,
                _dragStart,
                _dragCurrent,
                _document.Width,
                _document.Height);
            InvalidateVisual();
            CropModeChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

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
        if (_isDraggingCursor && _document is not null)
        {
            _isDraggingCursor = false;
            e.Pointer.Capture(null);
            if (_selectedCursorId is { } cursorId &&
                (MathF.Abs(_cursorDragDelta.X) >= 0.5f || MathF.Abs(_cursorDragDelta.Y) >= 0.5f))
            {
                _document.MoveAnnotation(cursorId, _cursorDragDelta.X, _cursorDragDelta.Y);
                _cursorDragDelta = SKPoint.Empty;
                RefreshCanvas();
            }
            else
            {
                _cursorDragDelta = SKPoint.Empty;
                RebuildPreview();
                InvalidateVisual();
            }
            return;
        }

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
            _dragCurrent = ToImagePoint(e.GetPosition(this));
            var updated = EditorDocument.AdjustCropRect(
                _cropInitialRect,
                _activeCropHandle,
                _dragStart,
                _dragCurrent,
                _document.Width,
                _document.Height);
            _cropRect = _activeCropHandle == CropHandle.NewRect && (updated.Width < 8f || updated.Height < 8f)
                ? _cropInitialRect
                : updated;
            _activeCropHandle = CropHandle.None;
            UpdateCropCursor(HitTestCropHandle(e.GetPosition(this)));
            InvalidateVisual();
            CropModeChanged?.Invoke(this, EventArgs.Empty);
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
            _ => null
        };
    }

    private CropHandle HitTestCropHandle(Point p)
    {
        if (_cropRect is not { } r)
            return CropHandle.None;

        double l = r.Left * _zoomFactor;
        double t = r.Top * _zoomFactor;
        double ri = r.Right * _zoomFactor;
        double b = r.Bottom * _zoomFactor;

        const double cornerHit = 14.0;
        const double edgeHit = 12.0;

        if (IsNear(p, l, t, cornerHit)) return CropHandle.TopLeft;
        if (IsNear(p, ri, t, cornerHit)) return CropHandle.TopRight;
        if (IsNear(p, l, b, cornerHit)) return CropHandle.BottomLeft;
        if (IsNear(p, ri, b, cornerHit)) return CropHandle.BottomRight;

        if (Math.Abs(p.Y - t) <= edgeHit && p.X >= l && p.X <= ri) return CropHandle.Top;
        if (Math.Abs(p.Y - b) <= edgeHit && p.X >= l && p.X <= ri) return CropHandle.Bottom;
        if (Math.Abs(p.X - l) <= edgeHit && p.Y >= t && p.Y <= b) return CropHandle.Left;
        if (Math.Abs(p.X - ri) <= edgeHit && p.Y >= t && p.Y <= b) return CropHandle.Right;

        if (p.X > l && p.X < ri && p.Y > t && p.Y < b)
            return HasPendingCropChanges ? CropHandle.Move : CropHandle.NewRect;

        return CropHandle.NewRect;
    }

    private static bool IsNear(Point p, double x, double y, double radius) =>
        Math.Abs(p.X - x) <= radius && Math.Abs(p.Y - y) <= radius;

    private void UpdateCropCursor(CropHandle handle)
    {
        Cursor = handle switch
        {
            CropHandle.TopLeft or CropHandle.BottomRight => new Cursor(StandardCursorType.TopLeftCorner),
            CropHandle.TopRight or CropHandle.BottomLeft => new Cursor(StandardCursorType.TopRightCorner),
            CropHandle.Top or CropHandle.Bottom => new Cursor(StandardCursorType.SizeNorthSouth),
            CropHandle.Left or CropHandle.Right => new Cursor(StandardCursorType.SizeWestEast),
            CropHandle.Move => new Cursor(StandardCursorType.SizeAll),
            CropHandle.NewRect => new Cursor(StandardCursorType.Cross),
            _ => null
        };
    }

    private void DrawCropOverlay(DrawingContext context, SKRect cropRect)
    {
        if (_document is null) return;

        double totalW = _document.Width * _zoomFactor;
        double totalH = _document.Height * _zoomFactor;
        double l = cropRect.Left * _zoomFactor;
        double t = cropRect.Top * _zoomFactor;
        double ri = cropRect.Right * _zoomFactor;
        double b = cropRect.Bottom * _zoomFactor;
        double cw = Math.Max(0, ri - l);
        double ch = Math.Max(0, b - t);

        // Darken outside regions that will be removed
        if (t > 0)
            context.FillRectangle(CropScrimBrush, new Rect(0, 0, totalW, t));
        if (b < totalH)
            context.FillRectangle(CropScrimBrush, new Rect(0, b, totalW, totalH - b));
        if (l > 0 && ch > 0)
            context.FillRectangle(CropScrimBrush, new Rect(0, t, l, ch));
        if (ri < totalW && ch > 0)
            context.FillRectangle(CropScrimBrush, new Rect(ri, t, totalW - ri, ch));

        var box = new Rect(l, t, cw, ch);

        // Rule-of-thirds guides
        if (cw >= 48 && ch >= 48)
        {
            double x1 = l + cw / 3.0;
            double x2 = l + cw * 2.0 / 3.0;
            double y1 = t + ch / 3.0;
            double y2 = t + ch * 2.0 / 3.0;
            context.DrawLine(CropGridPen, new Point(x1, t), new Point(x1, b));
            context.DrawLine(CropGridPen, new Point(x2, t), new Point(x2, b));
            context.DrawLine(CropGridPen, new Point(l, y1), new Point(ri, y1));
            context.DrawLine(CropGridPen, new Point(l, y2), new Point(ri, y2));
        }

        // High-contrast crop border
        context.DrawRectangle(null, CropBorderOuterPen, box);
        context.DrawRectangle(null, CropBorderPen, box);

        // Corner accent brackets
        double arm = Math.Min(16.0, Math.Min(cw, ch) / 3.0);
        if (arm >= 4.0)
        {
            context.DrawLine(CropCornerAccentPen, new Point(l, t + arm), new Point(l, t));
            context.DrawLine(CropCornerAccentPen, new Point(l, t), new Point(l + arm, t));

            context.DrawLine(CropCornerAccentPen, new Point(ri - arm, t), new Point(ri, t));
            context.DrawLine(CropCornerAccentPen, new Point(ri, t), new Point(ri, t + arm));

            context.DrawLine(CropCornerAccentPen, new Point(l, b - arm), new Point(l, b));
            context.DrawLine(CropCornerAccentPen, new Point(l, b), new Point(l + arm, b));

            context.DrawLine(CropCornerAccentPen, new Point(ri - arm, b), new Point(ri, b));
            context.DrawLine(CropCornerAccentPen, new Point(ri, b), new Point(ri, b - arm));
        }

        // 4 corner handles + 4 edge midpoint handles
        const double cornerSize = 10.0;
        DrawHandleRect(context, l, t, cornerSize, cornerSize);
        DrawHandleRect(context, ri, t, cornerSize, cornerSize);
        DrawHandleRect(context, l, b, cornerSize, cornerSize);
        DrawHandleRect(context, ri, b, cornerSize, cornerSize);

        double mx = (l + ri) / 2.0;
        double my = (t + b) / 2.0;
        double hBarW = Math.Min(24.0, Math.Max(10.0, cw - 24.0));
        double vBarH = Math.Min(24.0, Math.Max(10.0, ch - 24.0));
        DrawHandleRect(context, mx, t, hBarW, 7.0);
        DrawHandleRect(context, mx, b, hBarW, 7.0);
        DrawHandleRect(context, l, my, 7.0, vBarH);
        DrawHandleRect(context, ri, my, 7.0, vBarH);

        // Live pixel dimensions badge
        int pxW = Math.Max(1, (int)Math.Round(cropRect.Width));
        int pxH = Math.Max(1, (int)Math.Round(cropRect.Height));
        var label = new FormattedText(
            $"{pxW} × {pxH} px",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Inter", FontStyle.Normal, FontWeight.SemiBold),
            12,
            Brushes.White);
        double padX = 8.0;
        double padY = 4.0;
        double badgeW = label.Width + padX * 2;
        double badgeH = label.Height + padY * 2;
        double badgeX = Math.Clamp(l + 10.0, 4.0, Math.Max(4.0, totalW - badgeW - 4.0));
        double badgeY = t + 10.0;
        if (badgeY + badgeH > b - 4.0)
            badgeY = Math.Max(4.0, t - badgeH - 8.0);

        context.DrawRectangle(CropBadgeFill, null, new Rect(badgeX, badgeY, badgeW, badgeH), 5, 5);
        context.DrawText(label, new Point(badgeX + padX, badgeY + padY));
    }

    private static void DrawHandleRect(DrawingContext context, double cx, double cy, double w, double h)
    {
        var rect = new Rect(cx - w / 2.0, cy - h / 2.0, w, h);
        context.DrawRectangle(CropHandleFill, CropHandleStroke, rect, 2, 2);
    }

    private CursorAnnotation? FindCursorById(Guid id) =>
        _document?.Annotations.OfType<CursorAnnotation>().FirstOrDefault(c => c.Id == id);

    private CursorAnnotation? HitTestCursor(SKPoint imagePoint)
    {
        if (_document is null) return null;
        for (int i = _document.Annotations.Count - 1; i >= 0; i--)
        {
            if (_document.Annotations[i] is not CursorAnnotation cursor) continue;
            var bounds = cursor.GetBounds();
            bounds.Inflate(6f, 6f);
            if (bounds.Contains(imagePoint))
                return cursor;
        }
        return null;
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
            var baseList = _isDraggingCursor && _selectedCursorId is { } dragId
                ? _document.Annotations.Select(a => a.Id == dragId ? a.Translate(_cursorDragDelta.X, _cursorDragDelta.Y) : a)
                : _document.Annotations;
            var list = _inProgressAnnotation is null
                ? baseList
                : baseList.Concat(new[] { _inProgressAnnotation });
            EditorDocument.RenderAnnotations(canvas, _document.BaseBitmap, list);

            if (_selectedCursorId is { } selCursorId && FindCursorById(selCursorId) is { } selCursor)
            {
                var movedCursor = _isDraggingCursor
                    ? (CursorAnnotation)selCursor.Translate(_cursorDragDelta.X, _cursorDragDelta.Y)
                    : selCursor;
                var cb = movedCursor.GetBounds();
                cb.Inflate(4f, 4f);
                using var cursorBorder = new SKPaint
                {
                    Color = new SKColor(56, 189, 248),
                    StrokeWidth = 1.5f,
                    Style = SKPaintStyle.Stroke,
                    PathEffect = SKPathEffect.CreateDash(new[] { 4f, 3f }, 0f)
                };
                canvas.DrawRect(cb, cursorBorder);
            }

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

        if (_selectionMask is { IsEmpty: false } selMask && selMask.Width == w && selMask.Height == h)
            DrawSelectionMaskOverlay(surface, selMask);

        using var locked = _previewBitmap.Lock();
        long byteCount = (long)w * h * 4;
        Buffer.MemoryCopy(surface.GetPixels().ToPointer(), locked.Address.ToPointer(), byteCount, byteCount);
    }

    private static unsafe void DrawSelectionMaskOverlay(SKBitmap surface, SelectionMask mask)
    {
        byte* basePtr = (byte*)surface.GetPixels().ToPointer();
        int stride = surface.RowBytes;
        int w = mask.Width;
        int h = mask.Height;
        var b = mask.Bounds;
        var m = mask.Mask;

        for (int y = b.Top; y < b.Bottom; y++)
        {
            byte* rowPtr = basePtr + y * stride;
            int rowIdx = y * w;
            for (int x = b.Left; x < b.Right; x++)
            {
                int idx = rowIdx + x;
                if (m[idx] == 0) continue;

                bool isEdge = x == 0 || x == w - 1 || y == 0 || y == h - 1
                    || m[idx - 1] == 0 || m[idx + 1] == 0
                    || m[idx - w] == 0 || m[idx + w] == 0;

                byte* p = rowPtr + x * 4;
                if (isEdge)
                {
                    bool dashLight = (((x + y) / 4) & 1) == 0;
                    if (dashLight)
                    {
                        p[0] = 255; p[1] = 255; p[2] = 255; p[3] = 255;
                    }
                    else
                    {
                        p[0] = 248; p[1] = 189; p[2] = 56; p[3] = 255;
                    }
                }
                else
                {
                    // Soft sky-blue tint (#38BDF8 at ~28% opacity)
                    p[0] = (byte)((p[0] * 184 + 248 * 71) / 255);
                    p[1] = (byte)((p[1] * 184 + 189 * 71) / 255);
                    p[2] = (byte)((p[2] * 184 + 56 * 71) / 255);
                    p[3] = 255;
                }
            }
        }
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
