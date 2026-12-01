using SkiaSharp;

namespace ShotDesk.Core.Capture;

public enum CaptureMode
{
    Region,
    FullScreen,
    ActiveWindow
}

public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public static PixelRect FromPoints(int x1, int y1, int x2, int y2)
    {
        int left = Math.Min(x1, x2);
        int top = Math.Min(y1, y2);
        int width = Math.Abs(x2 - x1);
        int height = Math.Abs(y2 - y1);
        return new PixelRect(left, top, width, height);
    }

    public PixelRect ClampTo(PixelRect bounds)
    {
        int left = Math.Max(bounds.X, X);
        int top = Math.Max(bounds.Y, Y);
        int right = Math.Min(bounds.X + bounds.Width, X + Width);
        int bottom = Math.Min(bounds.Y + bounds.Height, Y + Height);
        return new PixelRect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    public bool Contains(int x, int y) =>
        x >= X && x < X + Width && y >= Y && y < Y + Height;

    public long Area => (long)Width * Height;
}

public static class SmartTargetSelector
{
    /// <summary>
    /// Returns the nested hierarchy of targets (innermost UI part -> outer panels -> top-level window)
    /// at (x, y) from a Z-ordered target list, stopping before any background window's child elements.
    /// </summary>
    public static IReadOnlyList<PixelRect> FindHierarchyAt(
        IReadOnlyList<PixelRect> zOrderedTargets,
        int x,
        int y,
        PixelRect clampBounds)
    {
        var results = new List<PixelRect>();
        long lastArea = -1;

        foreach (var raw in zOrderedTargets)
        {
            if (raw.IsEmpty)
            {
                if (results.Count > 0)
                    break;
                continue;
            }

            if (!raw.Contains(x, y))
                continue;

            var clamped = raw.ClampTo(clampBounds);
            if (clamped.IsEmpty)
                continue;

            long area = clamped.Area;
            if (results.Count == 0)
            {
                results.Add(clamped);
                lastArea = area;
                continue;
            }

            if (area < lastArea)
                break;

            if (clamped != results[^1])
            {
                results.Add(clamped);
                lastArea = area;
            }
        }

        return results;
    }
}

public sealed record DisplayInfo(
    string Id,
    string Name,
    PixelRect Bounds,
    double ScaleFactor,
    bool IsPrimary);

/// <summary>
/// Owns the captured SKBitmap until transferred to the editor or disposed.
/// Disposing immediately releases unmanaged Skia pixel memory.
/// </summary>
public sealed class CaptureResult : IDisposable
{
    private SKBitmap? _bitmap;
    private bool _disposed;

    public CaptureResult(SKBitmap bitmap, CaptureMode mode, PixelRect bounds, bool isPartial = false)
    {
        _bitmap = bitmap ?? throw new ArgumentNullException(nameof(bitmap));
        Mode = mode;
        Bounds = bounds;
        IsPartial = isPartial;
        CapturedAt = DateTimeOffset.Now;
    }

    public CaptureMode Mode { get; }
    public PixelRect Bounds { get; }
    public bool IsPartial { get; }
    public DateTimeOffset CapturedAt { get; }

    public SKBitmap Bitmap => _disposed
        ? throw new ObjectDisposedException(nameof(CaptureResult))
        : _bitmap ?? throw new InvalidOperationException("Bitmap ownership was transferred.");

    public SKBitmap DetachBitmap()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(CaptureResult));
        if (_bitmap is null)
            throw new InvalidOperationException("Bitmap ownership was already transferred.");

        var bmp = _bitmap;
        _bitmap = null;
        return bmp;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _bitmap?.Dispose();
        _bitmap = null;
    }
}
