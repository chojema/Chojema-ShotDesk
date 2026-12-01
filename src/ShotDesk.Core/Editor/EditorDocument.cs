using SkiaSharp;

namespace ShotDesk.Core.Editor;

public enum CropAnchor
{
    TopLeft,
    TopCenter,
    TopRight,
    MiddleLeft,
    Center,
    MiddleRight,
    BottomLeft,
    BottomCenter,
    BottomRight
}

public enum CropHandle
{
    None,
    TopLeft,
    Top,
    TopRight,
    Right,
    BottomRight,
    Bottom,
    BottomLeft,
    Left,
    Move,
    NewRect
}

[Flags]
public enum TornEdgeSides
{
    None = 0,
    Top = 1,
    Right = 2,
    Bottom = 4,
    Left = 8,
    All = Top | Right | Bottom | Left
}

public enum CutoutDirection
{
    Horizontal,
    Vertical
}

public enum CutoutSeamStyle
{
    Straight,
    Wave,
    Torn
}

/// <summary>
/// Manages the base image, non-destructive annotation layers, undo/redo history,
/// and Skia-based flattening/export. Designed to dispose all pixel buffers on close.
/// </summary>
public sealed class EditorDocument : IDisposable
{
    private sealed record UndoState(SKBitmap? BitmapSnapshot, List<AnnotationItem> Annotations, long Revision) : IDisposable
    {
        public void Dispose() => BitmapSnapshot?.Dispose();
    }

    private SKBitmap _baseBitmap;
    private readonly List<AnnotationItem> _annotations = new();
    private readonly Stack<UndoState> _undoStack = new();
    private readonly Stack<UndoState> _redoStack = new();
    private long _revision;
    private long _savedRevision;
    private long _nextRevision;
    private bool _disposed;

    public EditorDocument(SKBitmap baseBitmap)
    {
        _baseBitmap = baseBitmap ?? throw new ArgumentNullException(nameof(baseBitmap));
    }

    public int Width => _baseBitmap.Width;
    public int Height => _baseBitmap.Height;
    public SKBitmap BaseBitmap => _baseBitmap;
    public IReadOnlyList<AnnotationItem> Annotations => _annotations;
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public bool IsDirty => _revision != _savedRevision;
    public int NextStepNumber => _annotations.OfType<StepAnnotation>().Select(s => s.StepNumber).DefaultIfEmpty(0).Max() + 1;

    public void MarkDirty() => _revision = ++_nextRevision;
    public void MarkSaved() => _savedRevision = _revision;

    public void AddAnnotation(AnnotationItem item)
    {
        ThrowIfDisposed();
        PushUndo(includeBitmap: false);
        _annotations.Add(item);
        ClearStack(_redoStack);
    }

    public bool MoveAnnotation(Guid id, float dx, float dy)
    {
        ThrowIfDisposed();
        if (MathF.Abs(dx) < 0.01f && MathF.Abs(dy) < 0.01f) return false;
        int idx = _annotations.FindIndex(a => a.Id == id);
        if (idx < 0) return false;

        PushUndo(includeBitmap: false);
        _annotations[idx] = _annotations[idx].Translate(dx, dy);
        ClearStack(_redoStack);
        return true;
    }

    public bool RemoveAnnotation(Guid id)
    {
        ThrowIfDisposed();
        int idx = _annotations.FindIndex(a => a.Id == id);
        if (idx < 0) return false;

        PushUndo(includeBitmap: false);
        _annotations.RemoveAt(idx);
        ClearStack(_redoStack);
        return true;
    }

    public void RemoveLastAnnotation()
    {
        ThrowIfDisposed();
        if (_annotations.Count == 0) return;
        PushUndo(includeBitmap: false);
        _annotations.RemoveAt(_annotations.Count - 1);
        ClearStack(_redoStack);
    }

    public void ClearAnnotations()
    {
        ThrowIfDisposed();
        if (_annotations.Count == 0) return;
        PushUndo(includeBitmap: false);
        _annotations.Clear();
        ClearStack(_redoStack);
    }

    public bool EraseRegionToTransparent(SKRect region)
    {
        ThrowIfDisposed();
        PushUndo(includeBitmap: true);
        if (!ImageRegionOperations.EraseToTransparent(_baseBitmap, region))
        {
            CancelUndo();
            return false;
        }
        ClearStack(_redoStack);
        return true;
    }

    public bool FillRegionWithColor(SKRect region, SKColor color)
    {
        ThrowIfDisposed();
        PushUndo(includeBitmap: true);
        if (!ImageRegionOperations.FillWithColor(_baseBitmap, region, color))
        {
            CancelUndo();
            return false;
        }
        ClearStack(_redoStack);
        return true;
    }

    public bool SmartFillRegion(SKRect region)
    {
        ThrowIfDisposed();
        PushUndo(includeBitmap: true);
        if (!ImageRegionOperations.SmartFill(_baseBitmap, region))
        {
            CancelUndo();
            return false;
        }
        ClearStack(_redoStack);
        return true;
    }

    public bool EraseMaskToTransparent(SelectionMask mask)
    {
        ThrowIfDisposed();
        PushUndo(includeBitmap: true);
        if (!ImageRegionOperations.EraseMaskToTransparent(_baseBitmap, mask))
        {
            CancelUndo();
            return false;
        }
        ClearStack(_redoStack);
        return true;
    }

    public bool FillMaskWithColor(SelectionMask mask, SKColor color)
    {
        ThrowIfDisposed();
        PushUndo(includeBitmap: true);
        if (!ImageRegionOperations.FillMaskWithColor(_baseBitmap, mask, color))
        {
            CancelUndo();
            return false;
        }
        ClearStack(_redoStack);
        return true;
    }

    public bool SmartFillMask(SelectionMask mask)
    {
        ThrowIfDisposed();
        PushUndo(includeBitmap: true);
        if (!ImageRegionOperations.SmartFillMask(_baseBitmap, mask))
        {
            CancelUndo();
            return false;
        }
        ClearStack(_redoStack);
        return true;
    }

    public bool Undo()
    {
        ThrowIfDisposed();
        if (_undoStack.Count == 0) return false;
        var state = _undoStack.Pop();
        _redoStack.Push(new UndoState(state.BitmapSnapshot is not null ? _baseBitmap.Copy() : null, new List<AnnotationItem>(_annotations), _revision));
        if (state.BitmapSnapshot is not null)
        {
            _baseBitmap.Dispose();
            _baseBitmap = state.BitmapSnapshot;
        }
        _annotations.Clear();
        _annotations.AddRange(state.Annotations);
        _revision = state.Revision;
        return true;
    }

    public bool Redo()
    {
        ThrowIfDisposed();
        if (_redoStack.Count == 0) return false;
        var state = _redoStack.Pop();
        _undoStack.Push(new UndoState(state.BitmapSnapshot is not null ? _baseBitmap.Copy() : null, new List<AnnotationItem>(_annotations), _revision));
        if (state.BitmapSnapshot is not null)
        {
            _baseBitmap.Dispose();
            _baseBitmap = state.BitmapSnapshot;
        }
        _annotations.Clear();
        _annotations.AddRange(state.Annotations);
        _revision = state.Revision;
        return true;
    }

    public bool Crop(SKRect cropRect)
    {
        ThrowIfDisposed();
        var normalized = NormalizeRect(cropRect);
        int left = Math.Clamp((int)Math.Floor(normalized.Left), 0, _baseBitmap.Width);
        int top = Math.Clamp((int)Math.Floor(normalized.Top), 0, _baseBitmap.Height);
        int right = Math.Clamp((int)Math.Ceiling(normalized.Right), 0, _baseBitmap.Width);
        int bottom = Math.Clamp((int)Math.Ceiling(normalized.Bottom), 0, _baseBitmap.Height);
        int w = right - left;
        int h = bottom - top;
        if (w < 4 || h < 4) return false;
        if (left == 0 && top == 0 && right == _baseBitmap.Width && bottom == _baseBitmap.Height) return false;

        PushUndo(includeBitmap: true);

        var cropped = new SKBitmap(w, h, _baseBitmap.ColorType, _baseBitmap.AlphaType);
        using (var canvas = new SKCanvas(cropped))
        {
            canvas.DrawBitmap(_baseBitmap, new SKRect(left, top, right, bottom), new SKRect(0, 0, w, h));
        }

        _baseBitmap.Dispose();
        _baseBitmap = cropped;

        var shifted = _annotations.Select(a => a.Translate(-left, -top)).ToList();
        _annotations.Clear();
        _annotations.AddRange(shifted);
        ClearStack(_redoStack);
        return true;
    }

    public static SKRect AdjustCropRect(
        SKRect initialRect,
        CropHandle handle,
        SKPoint startPoint,
        SKPoint currentPoint,
        int imageWidth,
        int imageHeight,
        float minSize = 8f)
    {
        if (imageWidth <= 0 || imageHeight <= 0)
            return SKRect.Empty;

        float minW = Math.Min(minSize, imageWidth);
        float minH = Math.Min(minSize, imageHeight);
        var rect = NormalizeRect(initialRect);

        if (handle == CropHandle.NewRect)
        {
            float l = Math.Clamp(Math.Min(startPoint.X, currentPoint.X), 0f, imageWidth);
            float t = Math.Clamp(Math.Min(startPoint.Y, currentPoint.Y), 0f, imageHeight);
            float r = Math.Clamp(Math.Max(startPoint.X, currentPoint.X), 0f, imageWidth);
            float b = Math.Clamp(Math.Max(startPoint.Y, currentPoint.Y), 0f, imageHeight);
            return new SKRect(l, t, r, b);
        }

        float dx = currentPoint.X - startPoint.X;
        float dy = currentPoint.Y - startPoint.Y;

        if (handle == CropHandle.Move)
        {
            float maxLeft = Math.Max(0f, imageWidth - rect.Width);
            float maxTop = Math.Max(0f, imageHeight - rect.Height);
            float l = Math.Clamp(rect.Left + dx, 0f, maxLeft);
            float t = Math.Clamp(rect.Top + dy, 0f, maxTop);
            return SKRect.Create(l, t, rect.Width, rect.Height);
        }

        float left = rect.Left;
        float top = rect.Top;
        float right = rect.Right;
        float bottom = rect.Bottom;

        if (handle is CropHandle.TopLeft or CropHandle.Left or CropHandle.BottomLeft)
            left = Math.Clamp(rect.Left + dx, 0f, rect.Right - minW);
        if (handle is CropHandle.TopRight or CropHandle.Right or CropHandle.BottomRight)
            right = Math.Clamp(rect.Right + dx, rect.Left + minW, imageWidth);
        if (handle is CropHandle.TopLeft or CropHandle.Top or CropHandle.TopRight)
            top = Math.Clamp(rect.Top + dy, 0f, rect.Bottom - minH);
        if (handle is CropHandle.BottomLeft or CropHandle.Bottom or CropHandle.BottomRight)
            bottom = Math.Clamp(rect.Bottom + dy, rect.Top + minH, imageHeight);

        return new SKRect(left, top, right, bottom);
    }

    public static SKRect ComputeAnchorCropRect(int imageWidth, int imageHeight, int targetWidth, int targetHeight, CropAnchor anchor)
    {
        int w = Math.Clamp(targetWidth, 4, imageWidth);
        int h = Math.Clamp(targetHeight, 4, imageHeight);

        int x = anchor switch
        {
            CropAnchor.TopCenter or CropAnchor.Center or CropAnchor.BottomCenter => (imageWidth - w) / 2,
            CropAnchor.TopRight or CropAnchor.MiddleRight or CropAnchor.BottomRight => imageWidth - w,
            _ => 0
        };

        int y = anchor switch
        {
            CropAnchor.MiddleLeft or CropAnchor.Center or CropAnchor.MiddleRight => (imageHeight - h) / 2,
            CropAnchor.BottomLeft or CropAnchor.BottomCenter or CropAnchor.BottomRight => imageHeight - h,
            _ => 0
        };

        return SKRect.Create(x, y, w, h);
    }

    public bool CropByAnchor(int targetWidth, int targetHeight, CropAnchor anchor)
    {
        ThrowIfDisposed();
        var rect = ComputeAnchorCropRect(_baseBitmap.Width, _baseBitmap.Height, targetWidth, targetHeight, anchor);
        return Crop(rect);
    }

    public bool AutoTrim(int tolerance = 12)
    {
        ThrowIfDisposed();
        var bounds = ImageRegionOperations.FindTrimBounds(_baseBitmap, tolerance);
        if (bounds is not { } b) return false;
        return Crop(new SKRect(b.Left, b.Top, b.Right, b.Bottom));
    }

    public bool Resize(int newWidth, int newHeight)
    {
        ThrowIfDisposed();
        if (newWidth < 4 || newHeight < 4 || (newWidth == _baseBitmap.Width && newHeight == _baseBitmap.Height))
            return false;

        PushUndo(includeBitmap: true);
        var resized = ImageRegionOperations.ResizeBitmap(_baseBitmap, newWidth, newHeight);
        _baseBitmap.Dispose();
        _baseBitmap = resized;
        ClearStack(_redoStack);
        return true;
    }

    public void ApplyBeautify(int padding = 48, float cornerRadius = 14f)
    {
        ThrowIfDisposed();
        PushUndo(includeBitmap: true);
        var card = ImageRegionOperations.ApplyBeautifyCard(_baseBitmap, padding, cornerRadius);
        _baseBitmap.Dispose();
        _baseBitmap = card;
        var shifted = _annotations.Select(a => a.Translate(padding, padding)).ToList();
        _annotations.Clear();
        _annotations.AddRange(shifted);
        ClearStack(_redoStack);
    }

    public bool AddBorder(int thickness, SKColor color)
    {
        ThrowIfDisposed();
        if (thickness <= 0) return false;
        PushUndo(includeBitmap: true);
        var bordered = ImageRegionOperations.AddOuterBorder(_baseBitmap, thickness, color);
        _baseBitmap.Dispose();
        _baseBitmap = bordered;
        var shifted = _annotations.Select(a => a.Translate(thickness, thickness)).ToList();
        _annotations.Clear();
        _annotations.AddRange(shifted);
        ClearStack(_redoStack);
        return true;
    }

    public bool ApplyTornEdge(TornEdgeSides sides, int depth = 10)
    {
        ThrowIfDisposed();
        if (sides == TornEdgeSides.None) return false;
        PushUndo(includeBitmap: true);
        var torn = ImageRegionOperations.ApplyTornEdges(_baseBitmap, sides, depth);
        _baseBitmap.Dispose();
        _baseBitmap = torn;
        ClearStack(_redoStack);
        return true;
    }

    public bool CutoutStrip(CutoutDirection direction, int start, int end, CutoutSeamStyle seamStyle)
    {
        ThrowIfDisposed();
        PushUndo(includeBitmap: true);
        var cut = ImageRegionOperations.CutoutAndJoin(_baseBitmap, direction, start, end, seamStyle);
        if (cut is null)
        {
            CancelUndo();
            return false;
        }
        _baseBitmap.Dispose();
        _baseBitmap = cut;
        ClearStack(_redoStack);
        return true;
    }

    public SKBitmap RenderFlattened()
    {
        ThrowIfDisposed();
        var output = new SKBitmap(_baseBitmap.Width, _baseBitmap.Height, _baseBitmap.ColorType, _baseBitmap.AlphaType);
        using var canvas = new SKCanvas(output);
        canvas.DrawBitmap(_baseBitmap, 0, 0);
        RenderAnnotations(canvas, _baseBitmap, _annotations);
        return output;
    }

    public string SaveToFile(string filePath, SKEncodedImageFormat format, int quality = 92, bool overwrite = true)
    {
        ThrowIfDisposed();
        string fullPath = Path.GetFullPath(filePath);
        string directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        using var flattened = RenderFlattened();
        using var image = SKImage.FromBitmap(flattened);
        using var data = image.Encode(format, quality) ?? throw new IOException("The image could not be encoded.");
        string temporaryPath = Path.Combine(directory, $".shotdesk-{Guid.NewGuid():N}.tmp");
        bool temporaryFileCreated = false;
        try
        {
            using (var stream = File.Open(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryFileCreated = true;
                data.SaveTo(stream);
                stream.Flush(flushToDisk: true);
            }

            string destination = fullPath;
            for (int suffix = 2; ; suffix++)
            {
                try
                {
                    File.Move(temporaryPath, destination, overwrite);
                    temporaryFileCreated = false;
                    MarkSaved();
                    return destination;
                }
                catch (IOException) when (!overwrite && File.Exists(destination))
                {
                    destination = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(fullPath)}_{suffix}{Path.GetExtension(fullPath)}");
                }
            }
        }
        finally
        {
            if (temporaryFileCreated)
            {
                try { File.Delete(temporaryPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    public static void RenderAnnotations(SKCanvas canvas, SKBitmap sourceForBlur, IEnumerable<AnnotationItem> items)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case ShapeAnnotation shape when shape.Kind == AnnotationTool.Blur:
                    DrawPixelatedBlur(canvas, sourceForBlur, shape.Rect, shape.BlurPixelSize);
                    break;
                case ShapeAnnotation shape when shape.Kind == AnnotationTool.Highlight:
                    using (var paint = new SKPaint
                    {
                        Color = shape.StrokeColor.WithAlpha(90),
                        Style = SKPaintStyle.Fill,
                        IsAntialias = true
                    })
                    {
                        canvas.DrawRect(NormalizeRect(shape.Rect), paint);
                    }
                    break;
                case ShapeAnnotation shape:
                    using (var paint = new SKPaint
                    {
                        Color = shape.StrokeColor,
                        StrokeWidth = shape.StrokeWidth,
                        Style = shape.Filled ? SKPaintStyle.Fill : SKPaintStyle.Stroke,
                        IsAntialias = true
                    })
                    {
                        var r = NormalizeRect(shape.Rect);
                        if (shape.Kind == AnnotationTool.Ellipse)
                            canvas.DrawOval(r, paint);
                        else
                            canvas.DrawRoundRect(r, 4f, 4f, paint);
                    }
                    break;
                case LineAnnotation line:
                    DrawLineOrArrow(canvas, line);
                    break;
                case FreehandAnnotation freehand when freehand.Points.Count > 1:
                    using (var paint = new SKPaint
                    {
                        Color = freehand.StrokeColor,
                        StrokeWidth = freehand.StrokeWidth,
                        Style = SKPaintStyle.Stroke,
                        StrokeCap = SKStrokeCap.Round,
                        StrokeJoin = SKStrokeJoin.Round,
                        IsAntialias = true
                    })
                    {
                        using var path = new SKPath();
                        path.MoveTo(freehand.Points[0]);
                        for (int i = 1; i < freehand.Points.Count; i++)
                            path.LineTo(freehand.Points[i]);
                        canvas.DrawPath(path, paint);
                    }
                    break;
                case TextAnnotation text when !string.IsNullOrWhiteSpace(text.Text):
                    DrawText(canvas, text);
                    break;
                case StepAnnotation step:
                    DrawStepBadge(canvas, step);
                    break;
                case CursorAnnotation cursor:
                    DrawCursor(canvas, cursor);
                    break;
            }
        }
    }

    private static void DrawCursor(SKCanvas canvas, CursorAnnotation cursor)
    {
        float s = Math.Max(0.5f, cursor.Scale);
        float x = cursor.Position.X;
        float y = cursor.Position.Y;

        switch (cursor.Kind)
        {
            case CursorKind.Hand:
                DrawHandCursor(canvas, x, y, s);
                return;
            case CursorKind.Move:
                DrawMoveCursor(canvas, x, y, s);
                return;
            case CursorKind.IBeam:
                DrawIBeamCursor(canvas, x, y, s);
                return;
            case CursorKind.Crosshair:
                DrawCrosshairCursor(canvas, x, y, s);
                return;
            case CursorKind.ClickRing:
                DrawClickRing(canvas, x, y, s, cursor.StrokeColor);
                DrawPointerArrow(canvas, x, y, s);
                return;
            case CursorKind.LeftClick:
                DrawMouseAction(canvas, x, y, s, cursor.StrokeColor, CursorKind.LeftClick);
                return;
            case CursorKind.DoubleClick:
                DrawMouseAction(canvas, x, y, s, cursor.StrokeColor, CursorKind.DoubleClick);
                return;
            case CursorKind.RightClick:
                DrawMouseAction(canvas, x, y, s, cursor.StrokeColor, CursorKind.RightClick);
                return;
            case CursorKind.WheelScroll:
                DrawMouseAction(canvas, x, y, s, cursor.StrokeColor, CursorKind.WheelScroll);
                return;
            default:
                DrawPointerArrow(canvas, x, y, s);
                return;
        }
    }

    private static void DrawCursorPathWithShadow(SKCanvas canvas, SKPath path, float s, SKColor fillColor, SKColor outlineColor, float outlineWidth = 2.6f)
    {
        using var shadow = new SKPaint
        {
            Color = new SKColor(0, 0, 0, 95),
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.8f * s)
        };
        canvas.Save();
        canvas.Translate(1.2f * s, 1.8f * s);
        canvas.DrawPath(path, shadow);
        canvas.Restore();

        using var outline = new SKPaint
        {
            Color = outlineColor,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = outlineWidth * s,
            StrokeJoin = SKStrokeJoin.Round,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        using var fill = new SKPaint
        {
            Color = fillColor,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };

        canvas.DrawPath(path, outline);
        canvas.DrawPath(path, fill);
    }

    private static void DrawPointerArrow(SKCanvas canvas, float x, float y, float s)
    {
        using var path = new SKPath();
        path.MoveTo(x, y);
        path.LineTo(x, y + 18.5f * s);
        path.LineTo(x + 4.4f * s, y + 14.4f * s);
        path.LineTo(x + 7.6f * s, y + 21.4f * s);
        path.LineTo(x + 10.3f * s, y + 20.1f * s);
        path.LineTo(x + 7.1f * s, y + 13.2f * s);
        path.LineTo(x + 13.0f * s, y + 13.2f * s);
        path.Close();
        DrawCursorPathWithShadow(canvas, path, s, new SKColor(15, 23, 42), SKColors.White);
    }

    private static void DrawClickRing(SKCanvas canvas, float x, float y, float s, SKColor accent)
    {
        using var outerFill = new SKPaint
        {
            Color = accent.WithAlpha(55),
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };
        using var outerStroke = new SKPaint
        {
            Color = accent.WithAlpha(220),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.0f * s,
            IsAntialias = true
        };
        using var innerStroke = new SKPaint
        {
            Color = accent,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.6f * s,
            IsAntialias = true
        };
        canvas.DrawCircle(x, y, 11.5f * s, outerFill);
        canvas.DrawCircle(x, y, 11.5f * s, outerStroke);
        canvas.DrawCircle(x, y, 6.0f * s, innerStroke);
    }

    private static void DrawHandCursor(SKCanvas canvas, float x, float y, float s)
    {
        using var path = new SKPath();
        // Index finger pointing up at (x, y)
        path.MoveTo(x - 1.5f * s, y + 1.0f * s);
        path.LineTo(x - 1.5f * s, y + 11.5f * s);
        path.LineTo(x - 4.5f * s, y + 9.2f * s);
        path.LineTo(x - 6.8f * s, y + 11.0f * s);
        path.LineTo(x - 1.5f * s, y + 18.8f * s);
        path.LineTo(x + 1.0f * s, y + 21.5f * s);
        path.LineTo(x + 9.2f * s, y + 21.5f * s);
        path.LineTo(x + 11.5f * s, y + 16.5f * s);
        path.LineTo(x + 11.5f * s, y + 9.8f * s);
        path.LineTo(x + 9.0f * s, y + 8.5f * s);
        path.LineTo(x + 7.2f * s, y + 9.8f * s);
        path.LineTo(x + 7.2f * s, y + 8.2f * s);
        path.LineTo(x + 4.8f * s, y + 7.5f * s);
        path.LineTo(x + 4.8f * s, y + 9.0f * s);
        path.LineTo(x + 2.5f * s, y + 8.5f * s);
        path.LineTo(x + 2.5f * s, y + 1.0f * s);
        path.QuadTo(x + 0.5f * s, y - 1.2f * s, x - 1.5f * s, y + 1.0f * s);
        path.Close();
        DrawCursorPathWithShadow(canvas, path, s, SKColors.White, new SKColor(15, 23, 42), outlineWidth: 2.2f);
    }

    private static void DrawMoveCursor(SKCanvas canvas, float x, float y, float s)
    {
        float arm = 11.5f * s;
        float head = 4.2f * s;
        float shaft = 1.6f * s;
        using var path = new SKPath();
        // Top arrow
        path.MoveTo(x, y - arm);
        path.LineTo(x + head, y - arm + head);
        path.LineTo(x + shaft, y - arm + head);
        path.LineTo(x + shaft, y - shaft);
        // Right arrow
        path.LineTo(x + arm - head, y - shaft);
        path.LineTo(x + arm - head, y - head);
        path.LineTo(x + arm, y);
        path.LineTo(x + arm - head, y + head);
        path.LineTo(x + arm - head, y + shaft);
        path.LineTo(x + shaft, y + shaft);
        // Bottom arrow
        path.LineTo(x + shaft, y + arm - head);
        path.LineTo(x + head, y + arm - head);
        path.LineTo(x, y + arm);
        path.LineTo(x - head, y + arm - head);
        path.LineTo(x - shaft, y + arm - head);
        path.LineTo(x - shaft, y + shaft);
        // Left arrow
        path.LineTo(x - arm + head, y + shaft);
        path.LineTo(x - arm + head, y + head);
        path.LineTo(x - arm, y);
        path.LineTo(x - arm + head, y - head);
        path.LineTo(x - arm + head, y - shaft);
        path.LineTo(x - shaft, y - shaft);
        path.LineTo(x - shaft, y - arm + head);
        path.LineTo(x - head, y - arm + head);
        path.Close();
        DrawCursorPathWithShadow(canvas, path, s, new SKColor(15, 23, 42), SKColors.White, outlineWidth: 2.2f);
    }

    private static void DrawIBeamCursor(SKCanvas canvas, float x, float y, float s)
    {
        float halfH = 10.5f * s;
        float serif = 4.6f * s;
        using var path = new SKPath();
        path.MoveTo(x - serif, y - halfH);
        path.LineTo(x + serif, y - halfH);
        path.MoveTo(x, y - halfH);
        path.LineTo(x, y + halfH);
        path.MoveTo(x - serif, y + halfH);
        path.LineTo(x + serif, y + halfH);

        using var outline = new SKPaint
        {
            Color = SKColors.White,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 4.4f * s,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        using var inner = new SKPaint
        {
            Color = new SKColor(15, 23, 42),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.0f * s,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        canvas.DrawPath(path, outline);
        canvas.DrawPath(path, inner);
    }

    private static void DrawCrosshairCursor(SKCanvas canvas, float x, float y, float s)
    {
        float outer = 11.0f * s;
        float gap = 3.2f * s;
        using var path = new SKPath();
        path.MoveTo(x - outer, y);
        path.LineTo(x - gap, y);
        path.MoveTo(x + gap, y);
        path.LineTo(x + outer, y);
        path.MoveTo(x, y - outer);
        path.LineTo(x, y - gap);
        path.MoveTo(x, y + gap);
        path.LineTo(x, y + outer);

        using var outline = new SKPaint
        {
            Color = SKColors.White,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 4.2f * s,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        using var inner = new SKPaint
        {
            Color = new SKColor(15, 23, 42),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.9f * s,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        canvas.DrawPath(path, outline);
        canvas.DrawPath(path, inner);
        canvas.DrawCircle(x, y, 1.3f * s, inner);
    }

    private static void DrawMouseAction(SKCanvas canvas, float x, float y, float s, SKColor accent, CursorKind kind)
    {
        float bodyW = 20f * s;
        float bodyH = 28f * s;
        var bodyRect = SKRect.Create(x - bodyW / 2f, y - bodyH / 2f, bodyW, bodyH);
        float radius = 10f * s;
        float splitY = bodyRect.Top + 12f * s;

        using var shadow = new SKPaint
        {
            Color = new SKColor(0, 0, 0, 85),
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.0f * s)
        };
        canvas.Save();
        canvas.Translate(1.2f * s, 2.0f * s);
        canvas.DrawRoundRect(bodyRect, radius, radius, shadow);
        canvas.Restore();

        using var bodyFill = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill, IsAntialias = true };
        using var bodyStroke = new SKPaint
        {
            Color = new SKColor(15, 23, 42),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.0f * s,
            IsAntialias = true
        };
        using var dividerStroke = new SKPaint
        {
            Color = new SKColor(100, 116, 139),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.4f * s,
            IsAntialias = true
        };
        using var accentFill = new SKPaint { Color = accent, Style = SKPaintStyle.Fill, IsAntialias = true };
        using var accentStroke = new SKPaint
        {
            Color = accent,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.0f * s,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };

        canvas.DrawRoundRect(bodyRect, radius, radius, bodyFill);

        // Clip inside body to highlight left or right button cleanly
        if (kind is CursorKind.LeftClick or CursorKind.DoubleClick or CursorKind.RightClick)
        {
            canvas.Save();
            using var clipPath = new SKPath();
            clipPath.AddRoundRect(bodyRect, radius, radius);
            canvas.ClipPath(clipPath, antialias: true);
            var btnRect = kind == CursorKind.RightClick
                ? new SKRect(x, bodyRect.Top, bodyRect.Right, splitY)
                : new SKRect(bodyRect.Left, bodyRect.Top, x, splitY);
            canvas.DrawRect(btnRect, accentFill);
            canvas.Restore();
        }

        // Button divider lines
        canvas.DrawLine(bodyRect.Left + 1f * s, splitY, bodyRect.Right - 1f * s, splitY, dividerStroke);
        canvas.DrawLine(x, bodyRect.Top + 1f * s, x, splitY, dividerStroke);

        // Center scroll wheel
        var wheelRect = SKRect.Create(x - 2.0f * s, bodyRect.Top + 4.0f * s, 4.0f * s, 6.2f * s);
        using var wheelPaint = new SKPaint
        {
            Color = kind == CursorKind.WheelScroll ? accent : new SKColor(51, 65, 85),
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };
        canvas.DrawRoundRect(wheelRect, 2f * s, 2f * s, wheelPaint);

        // Outer body outline
        canvas.DrawRoundRect(bodyRect, radius, radius, bodyStroke);

        // Action indicators
        if (kind == CursorKind.LeftClick)
        {
            using var arc = new SKPath();
            arc.AddArc(SKRect.Create(bodyRect.Left - 5f * s, bodyRect.Top - 5f * s, 12f * s, 12f * s), 165f, 95f);
            canvas.DrawPath(arc, accentStroke);
        }
        else if (kind == CursorKind.DoubleClick)
        {
            using var arc1 = new SKPath();
            arc1.AddArc(SKRect.Create(bodyRect.Left - 4.5f * s, bodyRect.Top - 4.5f * s, 11f * s, 11f * s), 165f, 95f);
            using var arc2 = new SKPath();
            arc2.AddArc(SKRect.Create(bodyRect.Left - 8.0f * s, bodyRect.Top - 8.0f * s, 18f * s, 18f * s), 165f, 95f);
            canvas.DrawPath(arc1, accentStroke);
            canvas.DrawPath(arc2, accentStroke);

            // "x2" pill badge at top-right
            float bx = bodyRect.Right + 2.5f * s;
            float by = bodyRect.Top + 1.5f * s;
            float br = 6.2f * s;
            canvas.DrawCircle(bx, by, br, accentFill);
            using var whiteRing = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f * s, IsAntialias = true };
            canvas.DrawCircle(bx, by, br, whiteRing);
            using var font = new SKFont(SKTypeface.Default, 7.6f * s);
            using var txt = new SKPaint { Color = SKColors.White, IsAntialias = true };
            string badge = "×2";
            float tw = font.MeasureText(badge);
            canvas.DrawText(badge, bx - tw / 2f, by + 2.7f * s, SKTextAlign.Left, font, txt);
        }
        else if (kind == CursorKind.RightClick)
        {
            using var arc = new SKPath();
            arc.AddArc(SKRect.Create(bodyRect.Right - 7f * s, bodyRect.Top - 5f * s, 12f * s, 12f * s), -80f, 95f);
            canvas.DrawPath(arc, accentStroke);
        }
        else if (kind == CursorKind.WheelScroll)
        {
            // Up & down scroll arrows above and below the mouse body
            float topY = bodyRect.Top - 5.5f * s;
            float botY = bodyRect.Bottom + 5.5f * s;
            using var up = new SKPath();
            up.MoveTo(x - 3.6f * s, topY + 2.8f * s);
            up.LineTo(x, topY - 1.2f * s);
            up.LineTo(x + 3.6f * s, topY + 2.8f * s);
            using var down = new SKPath();
            down.MoveTo(x - 3.6f * s, botY - 2.8f * s);
            down.LineTo(x, botY + 1.2f * s);
            down.LineTo(x + 3.6f * s, botY - 2.8f * s);
            canvas.DrawPath(up, accentStroke);
            canvas.DrawPath(down, accentStroke);
        }
    }

    private static void DrawLineOrArrow(SKCanvas canvas, LineAnnotation line)
    {
        using var paint = new SKPaint
        {
            Color = line.StrokeColor,
            StrokeWidth = line.StrokeWidth,
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        canvas.DrawLine(line.Start, line.End, paint);

        if (!line.HasArrowHead) return;

        float dx = line.End.X - line.Start.X;
        float dy = line.End.Y - line.Start.Y;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1f) return;

        float angle = MathF.Atan2(dy, dx);
        float headLen = Math.Max(12f, line.StrokeWidth * 4f);
        float spread = 0.45f;

        var p1 = new SKPoint(
            line.End.X - headLen * MathF.Cos(angle - spread),
            line.End.Y - headLen * MathF.Sin(angle - spread));
        var p2 = new SKPoint(
            line.End.X - headLen * MathF.Cos(angle + spread),
            line.End.Y - headLen * MathF.Sin(angle + spread));

        using var fillPaint = new SKPaint
        {
            Color = line.StrokeColor,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };
        using var headPath = new SKPath();
        headPath.MoveTo(line.End);
        headPath.LineTo(p1);
        headPath.LineTo(p2);
        headPath.Close();
        canvas.DrawPath(headPath, fillPaint);
    }

    private static void DrawText(SKCanvas canvas, TextAnnotation text)
    {
        using var font = new SKFont(SKTypeface.Default, text.FontSize);
        using var textPaint = new SKPaint
        {
            Color = text.HasBackgroundPill ? SKColors.White : text.StrokeColor,
            IsAntialias = true
        };

        float width = font.MeasureText(text.Text);
        if (text.HasBackgroundPill)
        {
            using var bgPaint = new SKPaint
            {
                Color = text.StrokeColor.WithAlpha(230),
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };
            var bgRect = SKRect.Create(
                text.Position.X - 8f,
                text.Position.Y - text.FontSize - 2f,
                width + 16f,
                text.FontSize * 1.35f);
            canvas.DrawRoundRect(bgRect, 6f, 6f, bgPaint);
        }

        canvas.DrawText(text.Text, text.Position.X, text.Position.Y, SKTextAlign.Left, font, textPaint);
    }

    private static void DrawStepBadge(SKCanvas canvas, StepAnnotation step)
    {
        using var fill = new SKPaint
        {
            Color = step.StrokeColor,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };
        using var border = new SKPaint
        {
            Color = SKColors.White,
            StrokeWidth = 2.5f,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };
        canvas.DrawCircle(step.Center, step.Radius, fill);
        canvas.DrawCircle(step.Center, step.Radius, border);

        using var font = new SKFont(SKTypeface.Default, step.Radius * 1.1f);
        using var numPaint = new SKPaint
        {
            Color = SKColors.White,
            IsAntialias = true
        };
        string label = step.StepNumber.ToString();
        float w = font.MeasureText(label);
        canvas.DrawText(label, step.Center.X - w / 2f, step.Center.Y + step.Radius * 0.38f, SKTextAlign.Left, font, numPaint);
    }

    private static void DrawPixelatedBlur(SKCanvas canvas, SKBitmap source, SKRect rect, int blockSize)
    {
        var r = NormalizeRect(rect);
        int left = Math.Clamp((int)r.Left, 0, source.Width);
        int top = Math.Clamp((int)r.Top, 0, source.Height);
        int right = Math.Clamp((int)r.Right, 0, source.Width);
        int bottom = Math.Clamp((int)r.Bottom, 0, source.Height);
        int w = right - left;
        int h = bottom - top;
        if (w <= 0 || h <= 0) return;

        int step = Math.Max(4, blockSize);
        int downW = Math.Max(1, w / step);
        int downH = Math.Max(1, h / step);

        using var tiny = new SKBitmap(downW, downH, source.ColorType, source.AlphaType);
        using (var tinyCanvas = new SKCanvas(tiny))
        {
            tinyCanvas.DrawBitmap(source, new SKRect(left, top, right, bottom), new SKRect(0, 0, downW, downH));
        }

        using var paint = new SKPaint();
        canvas.DrawBitmap(tiny, new SKRect(0, 0, downW, downH), new SKRect(left, top, right, bottom), paint);
    }

    private static SKRect NormalizeRect(SKRect r) =>
        new(Math.Min(r.Left, r.Right), Math.Min(r.Top, r.Bottom), Math.Max(r.Left, r.Right), Math.Max(r.Top, r.Bottom));

    private void PushUndo(bool includeBitmap)
    {
        _undoStack.Push(new UndoState(
            includeBitmap ? _baseBitmap.Copy() : null,
            new List<AnnotationItem>(_annotations), _revision));
        MarkDirty();
    }

    private void CancelUndo()
    {
        using var state = _undoStack.Pop();
        _revision = state.Revision;
    }

    private static void ClearStack(Stack<UndoState> stack)
    {
        while (stack.Count > 0)
            stack.Pop().Dispose();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(EditorDocument));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ClearStack(_undoStack);
        ClearStack(_redoStack);
        _annotations.Clear();
        _baseBitmap.Dispose();
    }
}
