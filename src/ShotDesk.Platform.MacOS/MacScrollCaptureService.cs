using System.Runtime.InteropServices;
using SkiaSharp;
using ShotDesk.Core.Capture;
using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.MacOS;

public sealed class MacScrollCaptureService : IScrollCaptureService
{
    private readonly IScreenCaptureBackend _backend;

    public MacScrollCaptureService(IScreenCaptureBackend backend)
    {
        _backend = backend;
    }

    public async Task<CaptureResult?> CaptureScrollingRegionAsync(PixelRect region, int maxFrames = 10, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsMacOS() || region.IsEmpty)
            return null;

        var frames = new List<SKBitmap>();
        try
        {
            double centerX = region.X + region.Width / 2.0;
            double centerY = region.Y + region.Height / 2.0;

            for (int i = 0; i < maxFrames; i++)
            {
                ct.ThrowIfCancellationRequested();
                using var frame = await _backend.CaptureRegionAsync(region, ct).ConfigureAwait(false);
                if (frame is null) break;

                var bmp = frame.DetachBitmap();
                if (frames.Count > 0 && BitmapsIdentical(frames[^1], bmp))
                {
                    bmp.Dispose();
                    break;
                }
                frames.Add(bmp);

                if (i + 1 >= maxFrames) break;
                CGWarpMouseCursorPosition(new CGPoint { X = centerX, Y = centerY });
                IntPtr scrollEvt = CGEventCreateScrollWheelEvent2(IntPtr.Zero, kCGScrollEventUnitLine, 1, -5, 0, 0);
                if (scrollEvt != IntPtr.Zero)
                {
                    CGEventPost(kCGHIDEventTap, scrollEvt);
                    CFRelease(scrollEvt);
                }
                await Task.Delay(300, ct).ConfigureAwait(false);
            }

            if (frames.Count == 0)
                return null;

            var stitched = ImageStitcher.StitchVertical(frames);
            if (stitched is null)
                return null;

            return new CaptureResult(stitched, CaptureMode.Region, new PixelRect(region.X, region.Y, stitched.Width, stitched.Height));
        }
        finally
        {
            foreach (var f in frames)
                f.Dispose();
        }
    }

    private static unsafe bool BitmapsIdentical(SKBitmap a, SKBitmap b)
    {
        if (a.Width != b.Width || a.Height != b.Height) return false;
        long total = Math.Min(a.ByteCount, b.ByteCount);
        byte* pa = (byte*)a.GetPixels().ToPointer();
        byte* pb = (byte*)b.GetPixels().ToPointer();
        for (long i = 0; i < total; i += 16)
        {
            if (pa[i] != pb[i]) return false;
        }
        return true;
    }

    private const uint kCGScrollEventUnitLine = 1;
    private const uint kCGHIDEventTap = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct CGPoint
    {
        public double X;
        public double Y;
    }

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern int CGWarpMouseCursorPosition(CGPoint newCursorPosition);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern IntPtr CGEventCreateScrollWheelEvent2(IntPtr source, uint units, uint wheelCount, int wheel1, int wheel2, int wheel3);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern void CGEventPost(uint tap, IntPtr evt);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(IntPtr cf);
}
