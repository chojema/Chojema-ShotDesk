using SkiaSharp;
using ShotDesk.Core.Capture;
using ShotDesk.Core.Editor;
using Xunit;

namespace ShotDesk.Core.Tests;

public class EditorDocumentTests
{
    [Fact]
    public void AddUndoRedo_RestoresAnnotationState()
    {
        using var bmp = new SKBitmap(200, 120);
        using var doc = new EditorDocument(bmp);

        doc.AddAnnotation(new StepAnnotation
        {
            Center = new SKPoint(40, 40),
            StepNumber = doc.NextStepNumber
        });

        Assert.Single(doc.Annotations);
        Assert.Equal(2, doc.NextStepNumber);
        Assert.True(doc.CanUndo);

        Assert.True(doc.Undo());
        Assert.Empty(doc.Annotations);
        Assert.True(doc.CanRedo);

        Assert.True(doc.Redo());
        Assert.Single(doc.Annotations);
    }

    [Fact]
    public void Crop_UpdatesDimensionsAndShiftsAnnotations()
    {
        using var bmp = new SKBitmap(200, 200);
        using var doc = new EditorDocument(bmp);

        doc.AddAnnotation(new StepAnnotation
        {
            Center = new SKPoint(100, 100),
            StepNumber = 1
        });

        bool cropped = doc.Crop(new SKRect(50, 50, 150, 150));

        Assert.True(cropped);
        Assert.Equal(100, doc.Width);
        Assert.Equal(100, doc.Height);
        var step = Assert.IsType<StepAnnotation>(doc.Annotations[0]);
        Assert.Equal(new SKPoint(50, 50), step.Center);
    }

    [Fact]
    public void PixelRect_FromPointsAndClamp_NormalizesCoordinates()
    {
        var rect = PixelRect.FromPoints(150, 120, 50, 20);
        Assert.Equal(new PixelRect(50, 20, 100, 100), rect);

        var clamped = rect.ClampTo(new PixelRect(0, 0, 100, 100));
        Assert.Equal(new PixelRect(50, 20, 50, 80), clamped);
    }

    [Fact]
    public void RoundedWindowMask_SupportsAsymmetricCorners()
    {
        using var bmp = new SKBitmap(100, 100, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(30, 60, 90, 255));
        }

        // Square top corners, curved bottom corners
        RoundedWindowMask.ApplyCornerMask(bmp, new CornerRadii(0f, 0f, 16f, 16f));

        Assert.Equal(255, bmp.GetPixel(0, 0).Alpha);
        Assert.Equal(255, bmp.GetPixel(99, 0).Alpha);
        Assert.Equal(0, bmp.GetPixel(0, 99).Alpha);
        Assert.Equal(0, bmp.GetPixel(99, 99).Alpha);
        Assert.Equal(255, bmp.GetPixel(50, 50).Alpha);
    }

    [Fact]
    public void EraseAndFillRegion_SupportUndoRedo()
    {
        using var bmp = new SKBitmap(80, 80, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(10, 20, 30, 255));
        }
        using var doc = new EditorDocument(bmp);

        Assert.True(doc.EraseRegionToTransparent(new SKRect(20, 20, 40, 40)));
        Assert.Equal(0, doc.BaseBitmap.GetPixel(30, 30).Alpha);

        Assert.True(doc.Undo());
        Assert.Equal(255, doc.BaseBitmap.GetPixel(30, 30).Alpha);

        Assert.True(doc.FillRegionWithColor(new SKRect(20, 20, 40, 40), new SKColor(200, 50, 50, 255)));
        Assert.Equal(new SKColor(200, 50, 50, 255), doc.BaseBitmap.GetPixel(30, 30));
    }

    [Fact]
    public void SmartFillRegion_InterpolatesSurroundingBackground()
    {
        using var bmp = new SKBitmap(60, 60, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(100, 150, 200, 255));
            using var patch = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(20, 20, 20, 20, patch);
        }
        using var doc = new EditorDocument(bmp);

        Assert.True(doc.SmartFillRegion(new SKRect(20, 20, 40, 40)));
        var filled = doc.BaseBitmap.GetPixel(30, 30);
        Assert.InRange(filled.Red, 95, 105);
        Assert.InRange(filled.Green, 145, 155);
        Assert.InRange(filled.Blue, 195, 205);
        Assert.Equal(255, filled.Alpha);
    }

    [Fact]
    public void AutoTrim_RemovesUniformBorderAndSupportsUndo()
    {
        using var bmp = new SKBitmap(100, 100, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.White);
            using var content = new SKPaint { Color = SKColors.Navy };
            canvas.DrawRect(20, 30, 50, 40, content);
        }
        using var doc = new EditorDocument(bmp);

        Assert.True(doc.AutoTrim());
        Assert.Equal(50, doc.Width);
        Assert.Equal(40, doc.Height);

        Assert.True(doc.Undo());
        Assert.Equal(100, doc.Width);
        Assert.Equal(100, doc.Height);
    }

    [Fact]
    public void ResizeAndBeautify_UpdateDimensionsAndPreserveUndo()
    {
        using var bmp = new SKBitmap(100, 60, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var doc = new EditorDocument(bmp);

        Assert.True(doc.Resize(50, 30));
        Assert.Equal(50, doc.Width);
        Assert.Equal(30, doc.Height);

        doc.ApplyBeautify(padding: 20);
        Assert.Equal(90, doc.Width);
        Assert.Equal(70, doc.Height);

        Assert.True(doc.Undo());
        Assert.Equal(50, doc.Width);
        Assert.Equal(30, doc.Height);
    }

    [Fact]
    public void ImageStitcher_StitchesOverlappingVerticalFrames()
    {
        using var f1 = new SKBitmap(60, 80, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var f2 = new SKBitmap(60, 80, SKColorType.Bgra8888, SKAlphaType.Premul);

        // Draw unique horizontal color bands at y=0..159 across two overlapping 80px frames (offset = 40px)
        void PaintBands(SKBitmap bmp, int yOffset)
        {
            using var c = new SKCanvas(bmp);
            for (int y = 0; y < bmp.Height; y++)
            {
                byte v = (byte)((y + yOffset) * 2);
                using var p = new SKPaint { Color = new SKColor(v, (byte)(255 - v), 120, 255) };
                c.DrawLine(0, y, bmp.Width, y, p);
            }
        }

        PaintBands(f1, 0);
        PaintBands(f2, 40);

        using var stitched = ImageStitcher.StitchVertical(new[] { f1, f2 });
        Assert.NotNull(stitched);
        Assert.Equal(60, stitched.Width);
        Assert.Equal(120, stitched.Height);
    }

    [Fact]
    public void IsDirty_TracksEditsAndResetsOnSave()
    {
        using var bmp = new SKBitmap(50, 50);
        using var doc = new EditorDocument(bmp);

        Assert.False(doc.IsDirty);
        doc.AddAnnotation(new StepAnnotation { Center = new SKPoint(10, 10), StepNumber = 1 });
        Assert.True(doc.IsDirty);

        string tempFile = Path.Combine(Path.GetTempPath(), $"shotdesk_test_{Guid.NewGuid():N}.png");
        try
        {
            doc.SaveToFile(tempFile, SKEncodedImageFormat.Png);
            Assert.False(doc.IsDirty);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void CropByAnchor_TopLeftAndCenter_CropsExactRegions()
    {
        using var bmp = new SKBitmap(1000, 800, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Gray);
            using var tlPaint = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, 600, 300, tlPaint);
            using var cPaint = new SKPaint { Color = SKColors.Blue };
            canvas.DrawRect(350, 250, 300, 300, cPaint);
        }

        using var doc = new EditorDocument(bmp);
        Assert.True(doc.CropByAnchor(300, 300, CropAnchor.Center));
        Assert.Equal(300, doc.Width);
        Assert.Equal(300, doc.Height);
        Assert.Equal(SKColors.Blue, doc.BaseBitmap.GetPixel(150, 150));

        Assert.True(doc.Undo());
        Assert.True(doc.CropByAnchor(600, 300, CropAnchor.TopLeft));
        Assert.Equal(600, doc.Width);
        Assert.Equal(300, doc.Height);
        Assert.Equal(SKColors.Red, doc.BaseBitmap.GetPixel(10, 10));
    }

    [Fact]
    public void AddBorderTornEdgeAndCutout_TransformBitmapAndSupportUndo()
    {
        using var bmp = new SKBitmap(200, 160, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Navy);
        }
        using var doc = new EditorDocument(bmp);

        Assert.True(doc.AddBorder(10, SKColors.Red));
        Assert.Equal(220, doc.Width);
        Assert.Equal(180, doc.Height);
        Assert.Equal(SKColors.Red, doc.BaseBitmap.GetPixel(2, 2));

        Assert.True(doc.CutoutStrip(CutoutDirection.Horizontal, 60, 100, CutoutSeamStyle.Wave));
        Assert.Equal(220, doc.Width);
        Assert.Equal(140, doc.Height);

        Assert.True(doc.ApplyTornEdge(TornEdgeSides.Bottom, depth: 12));
        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.Equal(220, doc.Width);
        Assert.Equal(180, doc.Height);
    }
}
