using SkiaSharp;

namespace ShotDesk.Core.Capture;

/// <summary>
/// Independent corner radii (in pixels) supporting asymmetric window shapes
/// such as square top corners with curved bottom corners.
/// </summary>
public readonly record struct CornerRadii(
    float TopLeft,
    float TopRight,
    float BottomRight,
    float BottomLeft)
{
    public bool IsZero =>
        TopLeft <= 0f && TopRight <= 0f && BottomRight <= 0f && BottomLeft <= 0f;

    public static CornerRadii Uniform(float radius) =>
        new(radius, radius, radius, radius);
}

public static class RoundedWindowMask
{
    /// <summary>
    /// Applies an anti-aliased per-corner alpha mask to <paramref name="bitmap"/> in-place,
    /// clearing pixels outside the rounded corners to transparent.
    /// </summary>
    public static void ApplyCornerMask(SKBitmap bitmap, CornerRadii radii)
    {
        if (bitmap is null || bitmap.Width <= 0 || bitmap.Height <= 0 || radii.IsZero)
            return;

        float maxR = Math.Min(bitmap.Width, bitmap.Height) / 2f;
        float tl = Math.Clamp(radii.TopLeft, 0f, maxR);
        float tr = Math.Clamp(radii.TopRight, 0f, maxR);
        float br = Math.Clamp(radii.BottomRight, 0f, maxR);
        float bl = Math.Clamp(radii.BottomLeft, 0f, maxR);

        using var roundRect = new SKRoundRect();
        roundRect.SetRectRadii(
            new SKRect(0, 0, bitmap.Width, bitmap.Height),
            new[]
            {
                new SKPoint(tl, tl),
                new SKPoint(tr, tr),
                new SKPoint(br, br),
                new SKPoint(bl, bl)
            });

        using var mask = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var maskCanvas = new SKCanvas(mask))
        {
            maskCanvas.Clear(SKColors.Transparent);
            using var maskPaint = new SKPaint
            {
                Color = SKColors.White,
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };
            maskCanvas.DrawRoundRect(roundRect, maskPaint);
        }

        using var canvas = new SKCanvas(bitmap);
        using var dstInPaint = new SKPaint
        {
            BlendMode = SKBlendMode.DstIn
        };
        canvas.DrawBitmap(mask, 0, 0, dstInPaint);
    }

    /// <summary>
    /// Composites a transparent-corner bitmap over a solid background color
    /// (for legacy clipboard targets that do not support alpha transparency).
    /// </summary>
    public static SKBitmap CompositeOverBackground(SKBitmap source, SKColor backgroundColor)
    {
        var output = new SKBitmap(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(output);
        canvas.Clear(backgroundColor);
        canvas.DrawBitmap(source, 0, 0);
        return output;
    }
}
