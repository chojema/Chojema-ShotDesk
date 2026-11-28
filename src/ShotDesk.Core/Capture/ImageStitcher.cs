using SkiaSharp;

namespace ShotDesk.Core.Capture;

/// <summary>
/// Stitches sequentially captured vertical scroll frames by detecting overlap
/// via row-level pixel similarity.
/// </summary>
public static class ImageStitcher
{
    public static unsafe SKBitmap? StitchVertical(IReadOnlyList<SKBitmap> frames)
    {
        if (frames.Count == 0) return null;
        if (frames.Count == 1) return frames[0].Copy();

        int width = frames[0].Width;
        var offsets = new List<int>(frames.Count);
        int totalHeight = frames[0].Height;

        for (int i = 1; i < frames.Count; i++)
        {
            var prev = frames[i - 1];
            var curr = frames[i];
            if (prev.Width != width || curr.Width != width)
                continue;

            int newRows = FindNewBottomRows(prev, curr);
            if (newRows <= 0)
                continue;

            offsets.Add(newRows);
            totalHeight += newRows;
        }

        if (offsets.Count == 0)
            return frames[0].Copy();

        var stitched = new SKBitmap(width, totalHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(stitched);
        canvas.DrawBitmap(frames[0], 0, 0);

        int yCursor = frames[0].Height;
        int offsetIdx = 0;
        for (int i = 1; i < frames.Count && offsetIdx < offsets.Count; i++)
        {
            var curr = frames[i];
            if (curr.Width != width) continue;

            int newRows = offsets[offsetIdx++];
            int srcTop = Math.Max(0, curr.Height - newRows);
            var srcRect = new SKRect(0, srcTop, width, curr.Height);
            var dstRect = new SKRect(0, yCursor, width, yCursor + newRows);
            canvas.DrawBitmap(curr, srcRect, dstRect);
            yCursor += newRows;
        }

        return stitched;
    }

    private static unsafe int FindNewBottomRows(SKBitmap prev, SKBitmap curr)
    {
        int w = prev.Width;
        int prevH = prev.Height;
        int currH = curr.Height;
        int minH = Math.Min(prevH, currH);
        if (minH < 24) return 0;

        // Ignore potential sticky top/bottom 10% chrome when matching overlap band
        int xStart = Math.Max(0, w / 10);
        int xEnd = Math.Min(w, w - w / 10);
        int bandHeight = Math.Clamp(minH / 4, 16, 120);
        int prevBandTop = prevH - bandHeight;
        if (prevBandTop < 0) return 0;

        byte* pPrev = (byte*)prev.GetPixels().ToPointer();
        byte* pCurr = (byte*)curr.GetPixels().ToPointer();
        int prevStride = prev.RowBytes;
        int currStride = curr.RowBytes;

        int bestY = -1;
        long bestSad = long.MaxValue;
        int maxSearchY = currH - bandHeight;

        for (int y = 0; y <= maxSearchY; y++)
        {
            long sad = 0;
            // Sample every 4th row and 4th column for fast, accurate matching
            for (int dy = 0; dy < bandHeight; dy += 4)
            {
                byte* r1 = pPrev + (prevBandTop + dy) * prevStride;
                byte* r2 = pCurr + (y + dy) * currStride;
                for (int x = xStart; x < xEnd; x += 4)
                {
                    int idx = x * 4;
                    sad += Math.Abs(r1[idx] - r2[idx])
                         + Math.Abs(r1[idx + 1] - r2[idx + 1])
                         + Math.Abs(r1[idx + 2] - r2[idx + 2]);
                }
                if (sad >= bestSad) break;
            }

            if (sad < bestSad)
            {
                bestSad = sad;
                bestY = y;
            }
        }

        if (bestY < 0) return 0;

        // If the bottom band of prev matches at the exact same Y in curr, nothing scrolled
        if (bestY >= prevBandTop - 2)
            return 0;

        int overlapBottomInCurr = bestY + bandHeight;
        int newRows = currH - overlapBottomInCurr;
        return newRows > 4 ? newRows : 0;
    }
}
