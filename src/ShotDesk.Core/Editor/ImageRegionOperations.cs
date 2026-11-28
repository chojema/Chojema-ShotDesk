using SkiaSharp;

namespace ShotDesk.Core.Editor;

/// <summary>
/// Pixel-level region operations for transparent erase, solid fill, and
/// boundary-interpolated smart fill (inpainting).
/// </summary>
public static class ImageRegionOperations
{
    public static SKRectI ClampRect(SKBitmap bitmap, SKRect rect)
    {
        int left = Math.Clamp((int)Math.Floor(Math.Min(rect.Left, rect.Right)), 0, bitmap.Width);
        int top = Math.Clamp((int)Math.Floor(Math.Min(rect.Top, rect.Bottom)), 0, bitmap.Height);
        int right = Math.Clamp((int)Math.Ceiling(Math.Max(rect.Left, rect.Right)), 0, bitmap.Width);
        int bottom = Math.Clamp((int)Math.Ceiling(Math.Max(rect.Top, rect.Bottom)), 0, bitmap.Height);
        return new SKRectI(left, top, right, bottom);
    }

    public static bool EraseToTransparent(SKBitmap bitmap, SKRect rect)
    {
        var r = ClampRect(bitmap, rect);
        if (r.Width <= 0 || r.Height <= 0) return false;

        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { BlendMode = SKBlendMode.Clear };
        canvas.DrawRect(new SKRect(r.Left, r.Top, r.Right, r.Bottom), paint);
        return true;
    }

    public static bool FillWithColor(SKBitmap bitmap, SKRect rect, SKColor color)
    {
        var r = ClampRect(bitmap, rect);
        if (r.Width <= 0 || r.Height <= 0) return false;

        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint
        {
            Color = color,
            Style = SKPaintStyle.Fill,
            BlendMode = SKBlendMode.Src
        };
        canvas.DrawRect(new SKRect(r.Left, r.Top, r.Right, r.Bottom), paint);
        return true;
    }

    public static unsafe bool SmartFill(SKBitmap bitmap, SKRect rect)
    {
        var r = ClampRect(bitmap, rect);
        if (r.Width <= 0 || r.Height <= 0) return false;

        int imgW = bitmap.Width;
        int imgH = bitmap.Height;
        int w = r.Width;
        int h = r.Height;

        using var ensured = bitmap.ColorType == SKColorType.Bgra8888
            ? null
            : bitmap.Copy(SKColorType.Bgra8888);
        var target = ensured ?? bitmap;

        byte* basePtr = (byte*)target.GetPixels().ToPointer();
        int stride = target.RowBytes;

        bool hasLeft = r.Left > 0;
        bool hasRight = r.Right < imgW;
        bool hasTop = r.Top > 0;
        bool hasBottom = r.Bottom < imgH;

        if (!hasLeft && !hasRight && !hasTop && !hasBottom)
            return FillWithColor(bitmap, rect, SKColors.Transparent);

        // Work in floating-point BGRA buffers for smooth harmonic diffusion
        int total = w * h;
        var bBuf = new float[total];
        var gBuf = new float[total];
        var rBuf = new float[total];
        var aBuf = new float[total];

        // 1. Initialize interior with inverse-distance weighted interpolation from nearest 4 edges
        for (int y = 0; y < h; y++)
        {
            int sy = r.Top + y;
            byte* rowPtr = basePtr + sy * stride;

            for (int x = 0; x < w; x++)
            {
                int sx = r.Left + x;
                float sumW = 0f, accB = 0f, accG = 0f, accR = 0f, accA = 0f;

                if (hasLeft)
                {
                    float weight = 1f / (x + 1);
                    byte* p = rowPtr + (r.Left - 1) * 4;
                    accB += p[0] * weight; accG += p[1] * weight; accR += p[2] * weight; accA += p[3] * weight;
                    sumW += weight;
                }
                if (hasRight)
                {
                    float weight = 1f / (w - x);
                    byte* p = rowPtr + r.Right * 4;
                    accB += p[0] * weight; accG += p[1] * weight; accR += p[2] * weight; accA += p[3] * weight;
                    sumW += weight;
                }
                if (hasTop)
                {
                    float weight = 1f / (y + 1);
                    byte* p = basePtr + (r.Top - 1) * stride + sx * 4;
                    accB += p[0] * weight; accG += p[1] * weight; accR += p[2] * weight; accA += p[3] * weight;
                    sumW += weight;
                }
                if (hasBottom)
                {
                    float weight = 1f / (h - y);
                    byte* p = basePtr + r.Bottom * stride + sx * 4;
                    accB += p[0] * weight; accG += p[1] * weight; accR += p[2] * weight; accA += p[3] * weight;
                    sumW += weight;
                }

                int idx = y * w + x;
                bBuf[idx] = accB / sumW;
                gBuf[idx] = accG / sumW;
                rBuf[idx] = accR / sumW;
                aBuf[idx] = accA / sumW;
            }
        }

        // 2. Iterative Gauss-Seidel harmonic relaxation with fixed boundary samples
        int iterations = Math.Clamp(Math.Max(w, h) / 2, 16, 64);
        for (int iter = 0; iter < iterations; iter++)
        {
            for (int y = 0; y < h; y++)
            {
                int sy = r.Top + y;
                for (int x = 0; x < w; x++)
                {
                    int sx = r.Left + x;
                    float sb = 0f, sg = 0f, sr = 0f, sa = 0f;
                    int count = 0;

                    if (x > 0)
                    {
                        int n = y * w + (x - 1);
                        sb += bBuf[n]; sg += gBuf[n]; sr += rBuf[n]; sa += aBuf[n]; count++;
                    }
                    else if (hasLeft)
                    {
                        byte* p = basePtr + sy * stride + (r.Left - 1) * 4;
                        sb += p[0]; sg += p[1]; sr += p[2]; sa += p[3]; count++;
                    }

                    if (x + 1 < w)
                    {
                        int n = y * w + (x + 1);
                        sb += bBuf[n]; sg += gBuf[n]; sr += rBuf[n]; sa += aBuf[n]; count++;
                    }
                    else if (hasRight)
                    {
                        byte* p = basePtr + sy * stride + r.Right * 4;
                        sb += p[0]; sg += p[1]; sr += p[2]; sa += p[3]; count++;
                    }

                    if (y > 0)
                    {
                        int n = (y - 1) * w + x;
                        sb += bBuf[n]; sg += gBuf[n]; sr += rBuf[n]; sa += aBuf[n]; count++;
                    }
                    else if (hasTop)
                    {
                        byte* p = basePtr + (r.Top - 1) * stride + sx * 4;
                        sb += p[0]; sg += p[1]; sr += p[2]; sa += p[3]; count++;
                    }

                    if (y + 1 < h)
                    {
                        int n = (y + 1) * w + x;
                        sb += bBuf[n]; sg += gBuf[n]; sr += rBuf[n]; sa += aBuf[n]; count++;
                    }
                    else if (hasBottom)
                    {
                        byte* p = basePtr + r.Bottom * stride + sx * 4;
                        sb += p[0]; sg += p[1]; sr += p[2]; sa += p[3]; count++;
                    }

                    int idx = y * w + x;
                    bBuf[idx] = sb / count;
                    gBuf[idx] = sg / count;
                    rBuf[idx] = sr / count;
                    aBuf[idx] = sa / count;
                }
            }
        }

        // 3. Write blended pixels back to bitmap
        for (int y = 0; y < h; y++)
        {
            byte* rowPtr = basePtr + (r.Top + y) * stride;
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                byte* p = rowPtr + (r.Left + x) * 4;
                p[0] = (byte)Math.Clamp(MathF.Round(bBuf[idx]), 0f, 255f);
                p[1] = (byte)Math.Clamp(MathF.Round(gBuf[idx]), 0f, 255f);
                p[2] = (byte)Math.Clamp(MathF.Round(rBuf[idx]), 0f, 255f);
                p[3] = (byte)Math.Clamp(MathF.Round(aBuf[idx]), 0f, 255f);
            }
        }

        if (ensured is not null)
        {
            using var canvas = new SKCanvas(bitmap);
            using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
            canvas.DrawBitmap(ensured, 0, 0, paint);
        }

        return true;
    }

    /// <summary>
    /// Computes the bounding rectangle after trimming transparent margins or uniform border color.
    /// </summary>
    public static unsafe SKRectI? FindTrimBounds(SKBitmap bitmap, int colorTolerance = 12)
    {
        if (bitmap.Width <= 1 || bitmap.Height <= 1)
            return null;

        using var ensured = bitmap.ColorType == SKColorType.Bgra8888
            ? null
            : bitmap.Copy(SKColorType.Bgra8888);
        var src = ensured ?? bitmap;

        byte* basePtr = (byte*)src.GetPixels().ToPointer();
        int stride = src.RowBytes;
        int w = src.Width;
        int h = src.Height;

        // Top-left pixel serves as border reference when opaque; transparent pixels are always trimmed
        byte refB = basePtr[0];
        byte refG = basePtr[1];
        byte refR = basePtr[2];
        byte refA = basePtr[3];
        bool trimByColor = refA > 10;

        bool IsBorderPixel(int x, int y)
        {
            byte* p = basePtr + y * stride + x * 4;
            if (p[3] <= 8) return true;
            if (!trimByColor) return false;
            return Math.Abs(p[0] - refB) <= colorTolerance
                && Math.Abs(p[1] - refG) <= colorTolerance
                && Math.Abs(p[2] - refR) <= colorTolerance
                && Math.Abs(p[3] - refA) <= colorTolerance;
        }

        int top = 0;
        while (top < h)
        {
            bool rowEmpty = true;
            for (int x = 0; x < w; x++)
            {
                if (!IsBorderPixel(x, top)) { rowEmpty = false; break; }
            }
            if (!rowEmpty) break;
            top++;
        }
        if (top >= h) return null;

        int bottom = h - 1;
        while (bottom > top)
        {
            bool rowEmpty = true;
            for (int x = 0; x < w; x++)
            {
                if (!IsBorderPixel(x, bottom)) { rowEmpty = false; break; }
            }
            if (!rowEmpty) break;
            bottom--;
        }

        int left = 0;
        while (left < w)
        {
            bool colEmpty = true;
            for (int y = top; y <= bottom; y++)
            {
                if (!IsBorderPixel(left, y)) { colEmpty = false; break; }
            }
            if (!colEmpty) break;
            left++;
        }

        int right = w - 1;
        while (right > left)
        {
            bool colEmpty = true;
            for (int y = top; y <= bottom; y++)
            {
                if (!IsBorderPixel(right, y)) { colEmpty = false; break; }
            }
            if (!colEmpty) break;
            right--;
        }

        int newW = right - left + 1;
        int newH = bottom - top + 1;
        if (newW >= w && newH >= h) return null;
        if (newW < 4 || newH < 4) return null;

        return new SKRectI(left, top, right + 1, bottom + 1);
    }

    public static SKBitmap ResizeBitmap(SKBitmap source, int newWidth, int newHeight)
    {
        int w = Math.Max(4, newWidth);
        int h = Math.Max(4, newHeight);
        var info = new SKImageInfo(w, h, source.ColorType, source.AlphaType);
        return source.Resize(info, new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? new SKBitmap(w, h, source.ColorType, source.AlphaType);
    }

    public static SKBitmap ApplyBeautifyCard(
        SKBitmap source,
        int padding = 48,
        float cornerRadius = 14f,
        SKColor? startColor = null,
        SKColor? endColor = null)
    {
        int outW = source.Width + padding * 2;
        int outH = source.Height + padding * 2;
        var output = new SKBitmap(outW, outH, SKColorType.Bgra8888, SKAlphaType.Premul);

        using var canvas = new SKCanvas(output);
        var c1 = startColor ?? new SKColor(15, 23, 42);
        var c2 = endColor ?? new SKColor(30, 58, 138);

        using (var bgPaint = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0),
                new SKPoint(outW, outH),
                new[] { c1, c2 },
                null,
                SKShaderTileMode.Clamp)
        })
        {
            canvas.DrawRect(0, 0, outW, outH, bgPaint);
        }

        var imgRect = SKRect.Create(padding, padding, source.Width, source.Height);
        using (var shadowPaint = new SKPaint
        {
            Color = new SKColor(0, 0, 0, 140),
            IsAntialias = true,
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 18f)
        })
        {
            var shadowRect = SKRect.Create(padding, padding + 10, source.Width, source.Height);
            canvas.DrawRoundRect(shadowRect, cornerRadius, cornerRadius, shadowPaint);
        }

        canvas.Save();
        using var clipPath = new SKPath();
        clipPath.AddRoundRect(imgRect, cornerRadius, cornerRadius);
        canvas.ClipPath(clipPath, SKClipOperation.Intersect, antialias: true);
        canvas.DrawBitmap(source, padding, padding);
        canvas.Restore();

        using var borderPaint = new SKPaint
        {
            Color = new SKColor(255, 255, 255, 45),
            StrokeWidth = 1.5f,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };
        canvas.DrawRoundRect(imgRect, cornerRadius, cornerRadius, borderPaint);

        return output;
    }

    public static SKBitmap AddOuterBorder(SKBitmap source, int thickness, SKColor color)
    {
        int t = Math.Max(1, thickness);
        int outW = source.Width + t * 2;
        int outH = source.Height + t * 2;
        var output = new SKBitmap(outW, outH, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(output);
        canvas.Clear(color);
        canvas.DrawBitmap(source, t, t);
        return output;
    }

    public static SKBitmap ApplyTornEdges(SKBitmap source, TornEdgeSides sides, int depth = 10)
    {
        int w = source.Width;
        int h = source.Height;
        int d = Math.Clamp(depth, 4, Math.Max(4, Math.Min(w, h) / 6));
        var rng = new Random(42);

        var output = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(output);
        canvas.Clear(SKColors.Transparent);

        using var clipPath = BuildTornPath(w, h, sides, d, rng);
        canvas.Save();
        canvas.ClipPath(clipPath, SKClipOperation.Intersect, antialias: true);
        canvas.DrawBitmap(source, 0, 0);
        canvas.Restore();

        // Subtle paper-edge rim for crisp definition on light/dark backgrounds
        using var edgePaint = new SKPaint
        {
            Color = new SKColor(148, 163, 184, 150),
            StrokeWidth = 1.2f,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };
        canvas.DrawPath(clipPath, edgePaint);
        return output;
    }

    private static SKPath BuildTornPath(int w, int h, TornEdgeSides sides, int d, Random rng)
    {
        var path = new SKPath();
        const int step = 10;

        path.MoveTo(0, sides.HasFlag(TornEdgeSides.Top) ? d * 0.5f : 0);

        // Top edge (left -> right)
        if (sides.HasFlag(TornEdgeSides.Top))
        {
            for (int x = step; x < w; x += step)
                path.LineTo(x, (float)(rng.NextDouble() * d));
            path.LineTo(w, d * 0.5f);
        }
        else
        {
            path.LineTo(w, 0);
        }

        // Right edge (top -> bottom)
        if (sides.HasFlag(TornEdgeSides.Right))
        {
            for (int y = step; y < h; y += step)
                path.LineTo(w - (float)(rng.NextDouble() * d), y);
            path.LineTo(w - d * 0.5f, h);
        }
        else
        {
            path.LineTo(w, h);
        }

        // Bottom edge (right -> left)
        if (sides.HasFlag(TornEdgeSides.Bottom))
        {
            for (int x = w - step; x > 0; x -= step)
                path.LineTo(x, h - (float)(rng.NextDouble() * d));
            path.LineTo(0, h - d * 0.5f);
        }
        else
        {
            path.LineTo(0, h);
        }

        // Left edge (bottom -> top)
        if (sides.HasFlag(TornEdgeSides.Left))
        {
            for (int y = h - step; y > 0; y -= step)
                path.LineTo((float)(rng.NextDouble() * d), y);
        }

        path.Close();
        return path;
    }

    public static SKBitmap? CutoutAndJoin(
        SKBitmap source,
        CutoutDirection direction,
        int start,
        int end,
        CutoutSeamStyle seamStyle)
    {
        int w = source.Width;
        int h = source.Height;
        int s = Math.Min(start, end);
        int e = Math.Max(start, end);

        if (direction == CutoutDirection.Horizontal)
        {
            s = Math.Clamp(s, 1, h - 2);
            e = Math.Clamp(e, s + 2, h - 1);
            int removed = e - s;
            int outH = h - removed;
            if (outH < 8) return null;

            const int seamGap = 6;
            var output = new SKBitmap(w, outH, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(output);
            canvas.Clear(SKColors.Transparent);

            canvas.DrawBitmap(source, new SKRect(0, 0, w, s), new SKRect(0, 0, w, s));
            canvas.DrawBitmap(source, new SKRect(0, e, w, h), new SKRect(0, s, w, outH));

            DrawHorizontalSeam(canvas, w, s, seamGap, seamStyle);
            return output;
        }
        else
        {
            s = Math.Clamp(s, 1, w - 2);
            e = Math.Clamp(e, s + 2, w - 1);
            int removed = e - s;
            int outW = w - removed;
            if (outW < 8) return null;

            const int seamGap = 6;
            var output = new SKBitmap(outW, h, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(output);
            canvas.Clear(SKColors.Transparent);

            canvas.DrawBitmap(source, new SKRect(0, 0, s, h), new SKRect(0, 0, s, h));
            canvas.DrawBitmap(source, new SKRect(e, 0, w, h), new SKRect(s, 0, outW, h));

            DrawVerticalSeam(canvas, h, s, seamGap, seamStyle);
            return output;
        }
    }

    private static void DrawHorizontalSeam(SKCanvas canvas, int width, float y, int gap, CutoutSeamStyle style)
    {
        using var gapPaint = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill };
        using var linePaint = new SKPaint
        {
            Color = new SKColor(100, 116, 139),
            StrokeWidth = 1.6f,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };

        if (style == CutoutSeamStyle.Straight)
        {
            canvas.DrawRect(0, y - 1.5f, width, 3f, gapPaint);
            canvas.DrawLine(0, y - 1.5f, width, y - 1.5f, linePaint);
            canvas.DrawLine(0, y + 1.5f, width, y + 1.5f, linePaint);
            return;
        }

        using var topEdge = new SKPath();
        using var botEdge = new SKPath();
        using var fillPath = new SKPath();
        var rng = new Random(7);

        topEdge.MoveTo(0, y - gap / 2f);
        botEdge.MoveTo(0, y + gap / 2f);

        const int step = 10;
        for (int x = step; x <= width; x += step)
        {
            float offset = style == CutoutSeamStyle.Wave
                ? MathF.Sin(x * 0.08f) * 3.5f
                : (float)(rng.NextDouble() * 6.0 - 3.0);
            float px = Math.Min(x, width);
            topEdge.LineTo(px, y - gap / 2f + offset);
            botEdge.LineTo(px, y + gap / 2f + offset);
        }

        fillPath.AddPath(topEdge);
        for (int x = width; x >= 0; x -= step)
        {
            float offset = style == CutoutSeamStyle.Wave
                ? MathF.Sin(x * 0.08f) * 3.5f
                : 0f;
            if (style == CutoutSeamStyle.Wave)
                fillPath.LineTo(x, y + gap / 2f + offset);
        }
        if (style == CutoutSeamStyle.Torn)
        {
            fillPath.LineTo(width, y + gap / 2f);
            fillPath.LineTo(0, y + gap / 2f);
        }
        fillPath.Close();

        canvas.DrawPath(fillPath, gapPaint);
        canvas.DrawPath(topEdge, linePaint);
        canvas.DrawPath(botEdge, linePaint);
    }

    private static void DrawVerticalSeam(SKCanvas canvas, int height, float x, int gap, CutoutSeamStyle style)
    {
        using var gapPaint = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill };
        using var linePaint = new SKPaint
        {
            Color = new SKColor(100, 116, 139),
            StrokeWidth = 1.6f,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };

        if (style == CutoutSeamStyle.Straight)
        {
            canvas.DrawRect(x - 1.5f, 0, 3f, height, gapPaint);
            canvas.DrawLine(x - 1.5f, 0, x - 1.5f, height, linePaint);
            canvas.DrawLine(x + 1.5f, 0, x + 1.5f, height, linePaint);
            return;
        }

        using var leftEdge = new SKPath();
        using var rightEdge = new SKPath();
        using var fillPath = new SKPath();
        var rng = new Random(7);

        leftEdge.MoveTo(x - gap / 2f, 0);
        rightEdge.MoveTo(x + gap / 2f, 0);

        const int step = 10;
        for (int y = step; y <= height; y += step)
        {
            float offset = style == CutoutSeamStyle.Wave
                ? MathF.Sin(y * 0.08f) * 3.5f
                : (float)(rng.NextDouble() * 6.0 - 3.0);
            float py = Math.Min(y, height);
            leftEdge.LineTo(x - gap / 2f + offset, py);
            rightEdge.LineTo(x + gap / 2f + offset, py);
        }

        fillPath.AddPath(leftEdge);
        if (style == CutoutSeamStyle.Wave)
        {
            for (int y = height; y >= 0; y -= step)
                fillPath.LineTo(x + gap / 2f + MathF.Sin(y * 0.08f) * 3.5f, y);
        }
        else
        {
            fillPath.LineTo(x + gap / 2f, height);
            fillPath.LineTo(x + gap / 2f, 0);
        }
        fillPath.Close();

        canvas.DrawPath(fillPath, gapPaint);
        canvas.DrawPath(leftEdge, linePaint);
        canvas.DrawPath(rightEdge, linePaint);
    }
}
