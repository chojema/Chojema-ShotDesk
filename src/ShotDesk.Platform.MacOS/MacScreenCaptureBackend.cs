using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;
using ShotDesk.Core.Capture;
using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.MacOS;

public sealed class MacScreenCaptureBackend : IScreenCaptureBackend
{
    public IReadOnlyList<DisplayInfo> GetDisplays()
    {
        if (!OperatingSystem.IsMacOS())
            return Array.Empty<DisplayInfo>();

        var result = new List<DisplayInfo>();
        try
        {
            uint maxDisplays = 16;
            uint[] displayIds = new uint[maxDisplays];
            if (CGGetActiveDisplayList(maxDisplays, displayIds, out uint count) == 0)
            {
                uint mainId = CGMainDisplayID();
                for (int i = 0; i < count; i++)
                {
                    uint id = displayIds[i];
                    CGRect rect = CGDisplayBounds(id);
                    result.Add(new DisplayInfo(
                        $"display-{id}",
                        id == mainId ? "Primary Display" : $"Display {i + 1}",
                        new PixelRect((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height),
                        1.0,
                        id == mainId));
                }
            }
        }
        catch
        {
            // Fallback if CoreGraphics query is restricted
        }

        return result;
    }

    public IReadOnlyList<PixelRect> GetSmartCaptureTargets()
    {
        if (!OperatingSystem.IsMacOS())
            return Array.Empty<PixelRect>();

        var targets = new List<PixelRect>();
        IntPtr windowList = CGWindowListCopyWindowInfo(kCGWindowListOptionOnScreenOnly | kCGWindowListExcludeDesktopElements, 0);
        if (windowList == IntPtr.Zero)
            return targets;

        try
        {
            long count = CFArrayGetCount(windowList);
            IntPtr keyBounds = CFStringCreateWithCString(IntPtr.Zero, "kCGWindowBounds", kCFStringEncodingUTF8);
            IntPtr keyLayer = CFStringCreateWithCString(IntPtr.Zero, "kCGWindowLayer", kCFStringEncodingUTF8);

            try
            {
                for (long i = 0; i < count; i++)
                {
                    IntPtr dict = CFArrayGetValueAtIndex(windowList, i);
                    if (dict == IntPtr.Zero) continue;

                    if (keyLayer != IntPtr.Zero)
                    {
                        IntPtr layerNum = CFDictionaryGetValue(dict, keyLayer);
                        if (layerNum != IntPtr.Zero && CFNumberGetValue(layerNum, kCFNumberIntType, out int layer) && layer != 0)
                            continue;
                    }

                    IntPtr boundsDict = keyBounds != IntPtr.Zero ? CFDictionaryGetValue(dict, keyBounds) : IntPtr.Zero;
                    if (boundsDict != IntPtr.Zero && CGRectMakeWithDictionaryRepresentation(boundsDict, out CGRect rect))
                    {
                        var r = new PixelRect((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height);
                        if (r.Width >= 24 && r.Height >= 24)
                            targets.Add(r);
                    }
                }
            }
            finally
            {
                if (keyBounds != IntPtr.Zero) CFRelease(keyBounds);
                if (keyLayer != IntPtr.Zero) CFRelease(keyLayer);
            }
        }
        finally
        {
            CFRelease(windowList);
        }

        return targets;
    }

    private static bool _accessRequested;

    public bool EnsureCaptureAccess()
    {
        if (!OperatingSystem.IsMacOS() || CGPreflightScreenCaptureAccess())
            return true;

        // The first request shows the system prompt; afterwards macOS stays silent, so open the settings pane.
        if (!_accessRequested)
        {
            _accessRequested = true;
            if (CGRequestScreenCaptureAccess())
                return true;
        }
        else
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "/usr/bin/open",
                Arguments = "\"x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture\"",
                UseShellExecute = false
            })?.Dispose();
        }
        return false;
    }

    public Task<CaptureResult?> CaptureFullScreenAsync(CancellationToken ct = default) =>
        RunScreenCaptureAsync("-x -t png", CaptureMode.FullScreen, new PixelRect(0, 0, 0, 0), ct);

    public Task<CaptureResult?> CaptureActiveWindowAsync(bool roundedCorners = true, bool includeShadow = false, CancellationToken ct = default)
    {
        string args = includeShadow ? "-x -w -t png" : "-x -w -o -t png";
        return RunScreenCaptureAsync(args, CaptureMode.ActiveWindow, new PixelRect(0, 0, 0, 0), ct);
    }

    public Task<CaptureResult?> CaptureRegionAsync(PixelRect region, CancellationToken ct = default)
    {
        if (region.IsEmpty)
            return RunScreenCaptureAsync("-x -i -t png", CaptureMode.Region, region, ct);

        string args = $"-x -R{region.X},{region.Y},{region.Width},{region.Height} -t png";
        return RunScreenCaptureAsync(args, CaptureMode.Region, region, ct);
    }

    private static async Task<CaptureResult?> RunScreenCaptureAsync(
        string arguments,
        CaptureMode mode,
        PixelRect requestedBounds,
        CancellationToken ct)
    {
        if (!OperatingSystem.IsMacOS())
            return null;

        string tempFile = Path.Combine(Path.GetTempPath(), $"shotdesk_{Guid.NewGuid():N}.png");
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "/usr/sbin/screencapture",
                Arguments = $"{arguments} \"{tempFile}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return null;
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);

            if (proc.ExitCode != 0 || !File.Exists(tempFile))
                return null;

            await using var stream = File.OpenRead(tempFile);
            var bitmap = SKBitmap.Decode(stream);
            if (bitmap is null)
                return null;

            var bounds = requestedBounds.IsEmpty
                ? new PixelRect(0, 0, bitmap.Width, bitmap.Height)
                : requestedBounds;

            return new CaptureResult(bitmap, mode, bounds);
        }
        finally
        {
            try
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
            catch
            {
                // Ignore temp cleanup errors
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGRect
    {
        public double X, Y, Width, Height;
    }

    private const uint kCGWindowListOptionOnScreenOnly = 1;
    private const uint kCGWindowListExcludeDesktopElements = 16;
    private const uint kCFStringEncodingUTF8 = 0x08000100;
    private const int kCFNumberIntType = 9;

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGPreflightScreenCaptureAccess();

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGRequestScreenCaptureAccess();

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern uint CGMainDisplayID();

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern int CGGetActiveDisplayList(uint maxDisplays, [Out] uint[] activeDisplays, out uint displayCount);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern CGRect CGDisplayBounds(uint display);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern IntPtr CGWindowListCopyWindowInfo(uint option, uint relativeToWindow);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern bool CGRectMakeWithDictionaryRepresentation(IntPtr dict, out CGRect rect);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern long CFArrayGetCount(IntPtr theArray);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern IntPtr CFArrayGetValueAtIndex(IntPtr theArray, long idx);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern IntPtr CFDictionaryGetValue(IntPtr theDict, IntPtr key);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern IntPtr CFStringCreateWithCString(IntPtr alloc, string cStr, uint encoding);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern bool CFNumberGetValue(IntPtr number, int theType, out int valuePtr);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(IntPtr cf);
}
