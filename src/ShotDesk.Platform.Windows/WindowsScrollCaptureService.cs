using System.Runtime.InteropServices;
using SkiaSharp;
using ShotDesk.Core.Capture;
using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.Windows;

public sealed class WindowsScrollCaptureService : IScrollCaptureService
{
    private readonly IScreenCaptureBackend _backend;

    public WindowsScrollCaptureService(IScreenCaptureBackend backend)
    {
        _backend = backend;
    }

    public async Task<CaptureResult?> CaptureScrollingRegionAsync(PixelRect region, int maxFrames = 10, CancellationToken ct = default)
    {
        if (region.IsEmpty) return null;

        var frames = new List<SKBitmap>();
        try
        {
            int centerX = region.X + region.Width / 2;
            int centerY = region.Y + region.Height / 2;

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
                SetCursorPos(centerX, centerY);
                mouse_event(MOUSEEVENTF_WHEEL, 0, 0, -360, UIntPtr.Zero);
                await Task.Delay(260, ct).ConfigureAwait(false);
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

    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint dwFlags, uint dx, uint dy, int dwData, UIntPtr dwExtraInfo);
}
