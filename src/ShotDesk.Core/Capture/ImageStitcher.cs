using SkiaSharp;

namespace ShotDesk.Core.Capture;

/// <summary>
/// Stitches sequentially captured vertical scroll frames by detecting overlap
/// via row-level pixel similarity.
/// </summary>
public static class ImageStitcher
{
    public static bool FramesAreIdentical(SKBitmap previous, SKBitmap current) =>
        previous.Width == current.Width && previous.Height == current.Height &&
        previous.ColorType == current.ColorType && previous.AlphaType == current.AlphaType &&
        previous.RowBytes == current.RowBytes &&
        previous.GetPixelSpan().SequenceEqual(current.GetPixelSpan());

    public static SKBitmap? StitchVertical(IReadOnlyList<SKBitmap> frames) => StitchVertical(frames, out _);

    public static SKBitmap? StitchVertical(IReadOnlyList<SKBitmap> frames, out bool isPartial)
    {
        isPartial = false;
        if (frames.Count == 0) return null;
        if (frames.Count == 1) return frames[0].Copy();

        var previous = frames[0];
        int width = previous.Width;
        int totalHeight = previous.Height;
        var segments = new List<(SKBitmap Frame, int NewRows)>();

        for (int i = 1; i < frames.Count; i++)
        {
            var current = frames[i];
            int? newRows = FindNewBottomRows(previous, current);
            if (newRows is null)
            {
                isPartial = true;
                break;
            }
            if (newRows == 0)
            {
                isPartial |= !FramesAreIdentical(previous, current);
                continue;
            }

            segments.Add((current, newRows.Value));
            totalHeight = checked(totalHeight + newRows.Value);
            previous = current;
            isPartial = false;
        }

        if (segments.Count == 0)
            return frames[0].Copy();

        var stitched = new SKBitmap(width, totalHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(stitched);
        canvas.DrawBitmap(frames[0], 0, 0);

        int yCursor = frames[0].Height;
        foreach (var (frame, newRows) in segments)
        {
            var srcRect = new SKRect(0, frame.Height - newRows, width, frame.Height);
            var dstRect = new SKRect(0, yCursor, width, yCursor + newRows);
            canvas.DrawBitmap(frame, srcRect, dstRect);
            yCursor += newRows;
        }

        return stitched;
    }

    private static unsafe int? FindNewBottomRows(SKBitmap prev, SKBitmap curr)
    {
        int w = prev.Width;
        int height = prev.Height;
        if (w <= 0 || height < 24 || curr.Width != w || curr.Height != height ||
            prev.ColorType != curr.ColorType || prev.ColorType is not (SKColorType.Bgra8888 or SKColorType.Rgba8888))
            return null;

        // Ignore scrollbars and side borders when comparing the overlap band.
        int xStart = Math.Max(0, w / 10);
        int xEnd = Math.Min(w, w - w / 10);
        int bandHeight = Math.Clamp(height / 4, 16, 120);
        int prevBandTop = height - bandHeight;

        byte* pPrev = (byte*)prev.GetPixels().ToPointer();
        byte* pCurr = (byte*)curr.GetPixels().ToPointer();
        if (pPrev == null || pCurr == null) return null;
        int prevStride = prev.RowBytes;
        int currStride = curr.RowBytes;
        const int rowStep = 3;
        const int columnStep = 4;

        int bestY = -1;
        int lastBestY = -1;
        long bestSad = long.MaxValue;

        for (int y = 0; y <= prevBandTop; y++)
        {
            long sad = 0;
            // Different strides avoid sampling a single phase of common 4-pixel repeating rows.
            for (int dy = 0; dy < bandHeight; dy += rowStep)
            {
                byte* r1 = pPrev + (prevBandTop + dy) * prevStride;
                byte* r2 = pCurr + (y + dy) * currStride;
                for (int x = xStart; x < xEnd; x += columnStep)
                {
                    int idx = x * 4;
                    sad += Math.Abs(r1[idx] - r2[idx])
                         + Math.Abs(r1[idx + 1] - r2[idx + 1])
                         + Math.Abs(r1[idx + 2] - r2[idx + 2]);
                }
                if (sad > bestSad) break;
            }

            if (sad < bestSad)
            {
                bestSad = sad;
                bestY = y;
                lastBestY = y;
            }
            else if (sad == bestSad)
                lastBestY = y;
        }

        if (bestSad == 0 && lastBestY == prevBandTop) return 0;

        // shortcut: a local pixel threshold does not model moving or sticky content, revisit with real capture fixtures.
        long samples = (long)((xEnd - xStart + columnStep - 1) / columnStep) *
            ((bandHeight + rowStep - 1) / rowStep);
        if (bestY < 0 || lastBestY - bestY > 2 || bestSad > samples * 3 * 12)
            return null;

        int newRows = prevBandTop - bestY;
        return newRows > 4 ? newRows : 0;
    }
}
