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
        using var f1 = CreateScrollFrame(0);
        using var f2 = CreateScrollFrame(40);

        using var stitched = ImageStitcher.StitchVertical(new[] { f1, f2 });
        Assert.NotNull(stitched);
        Assert.Equal(60, stitched.Width);
        Assert.Equal(120, stitched.Height);
        Assert.Equal(f1.GetPixel(0, 79), stitched.GetPixel(0, 79));
        Assert.Equal(f2.GetPixel(0, 40), stitched.GetPixel(0, 80));
        Assert.Equal(f2.GetPixel(0, 79), stitched.GetPixel(0, 119));
    }

    [Fact]
    public void ImageStitcher_UsesTheCorrectFrameAfterAStall()
    {
        using var first = CreateScrollFrame(0);
        using var stalled = first.Copy();
        stalled.SetPixel(0, 0, SKColors.Magenta);
        using var advanced = CreateScrollFrame(40);

        using var stitched = ImageStitcher.StitchVertical(new[] { first, stalled, advanced }, out bool partial);
        Assert.False(partial);
        Assert.Equal(120, stitched!.Height);
        Assert.Equal(advanced.GetPixel(10, 79), stitched.GetPixel(10, 119));
        Assert.False(ImageStitcher.FramesAreIdentical(first, stalled));
        first.SetPixel(1, 1, SKColors.Blue);
        stalled.SetPixel(0, 0, first.GetPixel(0, 0));
        Assert.False(ImageStitcher.FramesAreIdentical(first, stalled));

        using var ending = advanced.Copy();
        ending.SetPixel(0, 0, SKColors.Magenta);
        using var incomplete = ImageStitcher.StitchVertical(new[] { first, advanced, ending }, out partial);
        Assert.True(partial);
        Assert.Equal(120, incomplete!.Height);
    }

    [Fact]
    public void ImageStitcher_StopsAtAnUnmatchedFrameAndReportsPartial()
    {
        using var first = CreateScrollFrame(0);
        using var advanced = CreateScrollFrame(40);
        using var unrelated = new SKBitmap(60, 80, SKColorType.Bgra8888, SKAlphaType.Premul);
        unrelated.Erase(SKColors.White);

        using var stitched = ImageStitcher.StitchVertical(new[] { first, advanced, unrelated }, out bool partial);
        Assert.True(partial);
        Assert.Equal(120, stitched!.Height);
        Assert.Equal(advanced.GetPixel(10, 79), stitched.GetPixel(10, 119));
    }

    [Fact]
    public void ImageStitcher_MatchesRepeatedPixelRowsAtTheCorrectOffset()
    {
        using var first = CreateScrollFrame(0, rowsPerBand: 4);
        using var advanced = CreateScrollFrame(40, rowsPerBand: 4);

        using var stitched = ImageStitcher.StitchVertical(new[] { first, advanced }, out bool partial);
        Assert.False(partial);
        Assert.Equal(120, stitched!.Height);
        Assert.Equal(advanced.GetPixel(10, 79), stitched.GetPixel(10, 119));
    }

    private static SKBitmap CreateScrollFrame(int yOffset, int rowsPerBand = 1)
    {
        var bitmap = new SKBitmap(60, 80, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint();
        for (int y = 0; y < bitmap.Height; y++)
        {
            byte v = (byte)((y + yOffset) / rowsPerBand * rowsPerBand * 2);
            paint.Color = new SKColor(v, (byte)(255 - v), 120, 255);
            canvas.DrawLine(0, y, bitmap.Width, y, paint);
        }
        return bitmap;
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
            Assert.True(doc.Undo());
            Assert.True(doc.IsDirty);
            Assert.True(doc.Redo());
            Assert.False(doc.IsDirty);
            Assert.False(doc.FillRegionWithColor(SKRect.Empty, SKColors.Red));
            Assert.False(doc.IsDirty);
            Assert.True(doc.Undo());
            doc.AddAnnotation(new StepAnnotation { Center = new SKPoint(20, 20), StepNumber = 1 });
            Assert.True(doc.IsDirty);
            Assert.False(doc.CanRedo);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void SaveToFile_NewNamePreservesExistingImageAndFailedWriteKeepsDocumentDirty()
    {
        var directory = Directory.CreateTempSubdirectory("shotdesk-save-");
        string path = Path.Combine(directory.FullName, "capture.png");
        string occupied = Path.Combine(directory.FullName, "occupied.png");
        Directory.CreateDirectory(occupied);
        try
        {
            using var original = new EditorDocument(new SKBitmap(12, 12));
            original.BaseBitmap.Erase(SKColors.Red);
            original.SaveToFile(path, SKEncodedImageFormat.Png);
            using var capture = new EditorDocument(new SKBitmap(12, 12));
            capture.BaseBitmap.Erase(SKColors.Blue);
            capture.MarkDirty();

            Assert.ThrowsAny<IOException>(() => capture.SaveToFile(occupied, SKEncodedImageFormat.Png, overwrite: false));
            Assert.True(capture.IsDirty);
            Assert.Empty(directory.GetFiles("*.tmp"));

            string savedPath = capture.SaveToFile(path, SKEncodedImageFormat.Png, overwrite: false);
            using var red = SKBitmap.Decode(path);
            using var blue = SKBitmap.Decode(savedPath);
            Assert.NotEqual(path, savedPath);
            Assert.Equal(SKColors.Red, red.GetPixel(0, 0));
            Assert.Equal(SKColors.Blue, blue.GetPixel(0, 0));
            Assert.False(capture.IsDirty);
        }
        finally
        {
            foreach (var file in directory.EnumerateFiles()) file.Delete();
            Directory.Delete(occupied);
            directory.Delete();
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
    public void Crop_SameSizeAsImage_ReturnsFalseWithoutDirtyOrUndo()
    {
        using var bmp = new SKBitmap(200, 120);
        using var doc = new EditorDocument(bmp);

        Assert.False(doc.Crop(new SKRect(0, 0, 200, 120)));
        Assert.False(doc.CropByAnchor(400, 300, CropAnchor.Center));
        Assert.False(doc.IsDirty);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void Crop_ReversedRect_NormalizesAndCrops()
    {
        using var bmp = new SKBitmap(200, 200);
        using var doc = new EditorDocument(bmp);

        Assert.True(doc.Crop(new SKRect(160, 140, 60, 40)));
        Assert.Equal(100, doc.Width);
        Assert.Equal(100, doc.Height);
    }

    [Fact]
    public void AdjustCropRect_HandlesResizeMoveAndClamping()
    {
        var initial = new SKRect(50, 40, 250, 180);

        var resizedTopLeft = EditorDocument.AdjustCropRect(
            initial, CropHandle.TopLeft, new SKPoint(50, 40), new SKPoint(80, 60), 400, 300);
        Assert.Equal(new SKRect(80, 60, 250, 180), resizedTopLeft);

        var clampedMin = EditorDocument.AdjustCropRect(
            initial, CropHandle.Left, new SKPoint(50, 100), new SKPoint(350, 100), 400, 300, minSize: 10f);
        Assert.Equal(240f, clampedMin.Left);
        Assert.Equal(250f, clampedMin.Right);

        var moved = EditorDocument.AdjustCropRect(
            initial, CropHandle.Move, new SKPoint(100, 100), new SKPoint(350, 300), 400, 300);
        Assert.Equal(200f, moved.Width);
        Assert.Equal(140f, moved.Height);
        Assert.Equal(200f, moved.Left);
        Assert.Equal(160f, moved.Top);

        var drawn = EditorDocument.AdjustCropRect(
            initial, CropHandle.NewRect, new SKPoint(180, 150), new SKPoint(60, 30), 400, 300);
        Assert.Equal(new SKRect(60, 30, 180, 150), drawn);
    }

    [Fact]
    public void MagicWand_ContiguousAndGlobal_SelectsExpectedPixels()
    {
        using var bmp = new SKBitmap(60, 40, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(240, 240, 240, 255));
            using var blue1 = new SKPaint { Color = new SKColor(20, 100, 220, 255) };
            using var blue2 = new SKPaint { Color = new SKColor(25, 105, 215, 255) };
            canvas.DrawRect(5, 5, 10, 10, blue1);   // 100 px
            canvas.DrawRect(35, 20, 10, 10, blue2); // 100 px (similar color, separate)
        }

        var contiguous = ImageRegionOperations.CreateMagicWandMask(bmp, 8, 8, tolerance: 12, contiguous: true);
        Assert.Equal(100, contiguous.SelectedPixelCount);
        Assert.Equal(new SKRectI(5, 5, 15, 15), contiguous.Bounds);

        var global = ImageRegionOperations.CreateMagicWandMask(bmp, 8, 8, tolerance: 12, contiguous: false);
        Assert.Equal(200, global.SelectedPixelCount);
        Assert.Equal(new SKRectI(5, 5, 45, 30), global.Bounds);

        var strictGlobal = ImageRegionOperations.CreateMagicWandMask(bmp, 8, 8, tolerance: 0, contiguous: false);
        Assert.Equal(100, strictGlobal.SelectedPixelCount);
    }

    [Fact]
    public void EraseFillAndSmartFillMask_SupportUndoRedo()
    {
        using var bmp = new SKBitmap(60, 60, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(100, 150, 200, 255));
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(20, 20, 16, 16, red);
        }

        using var doc = new EditorDocument(bmp);
        var mask = ImageRegionOperations.CreateMagicWandMask(doc.BaseBitmap, 25, 25, tolerance: 8, contiguous: true);
        Assert.Equal(256, mask.SelectedPixelCount);

        Assert.True(doc.EraseMaskToTransparent(mask));
        Assert.Equal(0, doc.BaseBitmap.GetPixel(25, 25).Alpha);
        Assert.Equal(255, doc.BaseBitmap.GetPixel(5, 5).Alpha);

        Assert.True(doc.Undo());
        Assert.Equal(SKColors.Red, doc.BaseBitmap.GetPixel(25, 25));

        Assert.True(doc.FillMaskWithColor(mask, new SKColor(10, 200, 30, 255)));
        Assert.Equal(new SKColor(10, 200, 30, 255), doc.BaseBitmap.GetPixel(25, 25));

        Assert.True(doc.Undo());
        Assert.True(doc.SmartFillMask(mask));
        var filled = doc.BaseBitmap.GetPixel(25, 25);
        Assert.InRange(filled.Red, 95, 105);
        Assert.InRange(filled.Green, 145, 155);
        Assert.InRange(filled.Blue, 195, 205);
    }

    [Fact]
    public void SmartTargetSelector_ReturnsForegroundHierarchyWithoutBackgroundBleed()
    {
        var screen = new PixelRect(0, 0, 1920, 1080);
        var fgRibbon = new PixelRect(100, 100, 1000, 140);
        var fgSheet = new PixelRect(100, 240, 1000, 660);
        var fgWindow = new PixelRect(100, 100, 1000, 800);
        var bgChild = new PixelRect(120, 120, 300, 100);
        var bgWindow = new PixelRect(50, 50, 1400, 900);

        var targets = new[] { fgRibbon, fgSheet, fgWindow, default, bgChild, bgWindow, default };

        var ribbonHierarchy = SmartTargetSelector.FindHierarchyAt(targets, 200, 150, screen);
        Assert.Equal(new[] { fgRibbon, fgWindow }, ribbonHierarchy);

        var sheetHierarchy = SmartTargetSelector.FindHierarchyAt(targets, 300, 400, screen);
        Assert.Equal(new[] { fgSheet, fgWindow }, sheetHierarchy);

        // Background window area not covered by foreground window still resolves
        var bgOnly = SmartTargetSelector.FindHierarchyAt(targets, 60, 60, screen);
        Assert.Equal(new[] { bgWindow }, bgOnly);
    }

    [Fact]
    public void CursorAnnotation_MoveRemoveCropAndUndo_WorkNonDestructively()
    {
        using var bmp = new SKBitmap(200, 200, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
            canvas.Clear(SKColors.White);

        using var doc = new EditorDocument(bmp);
        var cursor = new CursorAnnotation { Position = new SKPoint(60, 50), Scale = 1f };
        doc.AddAnnotation(cursor);

        // Move cursor
        Assert.True(doc.MoveAnnotation(cursor.Id, 25f, 15f));
        var moved = Assert.IsType<CursorAnnotation>(Assert.Single(doc.Annotations));
        Assert.Equal(new SKPoint(85, 65), moved.Position);

        // Flattened render draws the dark cursor over the white base image
        using (var flat = doc.RenderFlattened())
        {
            var px = flat.GetPixel(87, 70);
            Assert.NotEqual(SKColors.White, px);
        }

        // Remove only the cursor: base image remains completely intact
        Assert.True(doc.RemoveAnnotation(cursor.Id));
        Assert.Empty(doc.Annotations);
        using (var flatAfterDelete = doc.RenderFlattened())
        {
            Assert.Equal(SKColors.White, flatAfterDelete.GetPixel(87, 70));
        }

        // Undo restores the cursor, and Crop shifts its position
        Assert.True(doc.Undo());
        Assert.Single(doc.Annotations);
        Assert.True(doc.Crop(new SKRect(20, 10, 180, 170)));
        var shifted = Assert.IsType<CursorAnnotation>(Assert.Single(doc.Annotations));
        Assert.Equal(new SKPoint(65, 55), shifted.Position);
    }

    [Fact]
    public void CursorStamp_AllKinds_RenderAndSupportMoveAndRemove()
    {
        foreach (var kind in Enum.GetValues<CursorKind>())
        {
            using var bmp = new SKBitmap(160, 160, SKColorType.Bgra8888, SKAlphaType.Premul);
            using (var canvas = new SKCanvas(bmp))
                canvas.Clear(SKColors.White);

            using var doc = new EditorDocument(bmp);
            var stamp = new CursorAnnotation
            {
                Position = new SKPoint(80, 80),
                Kind = kind,
                Scale = 1.5f,
                StrokeColor = new SKColor(239, 68, 68)
            };
            doc.AddAnnotation(stamp);
            Assert.True(stamp.GetBounds().Width > 10f && stamp.GetBounds().Height > 10f);

            using (var flat = doc.RenderFlattened())
            {
                bool drewNonWhite = false;
                for (int y = 55; y < 115 && !drewNonWhite; y++)
                    for (int x = 55; x < 115 && !drewNonWhite; x++)
                        if (flat.GetPixel(x, y) != SKColors.White)
                            drewNonWhite = true;
                Assert.True(drewNonWhite, $"CursorKind.{kind} should draw visible pixels.");
            }

            Assert.True(doc.MoveAnnotation(stamp.Id, 10f, -10f));
            Assert.True(doc.RemoveAnnotation(stamp.Id));
            Assert.Empty(doc.Annotations);
        }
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
