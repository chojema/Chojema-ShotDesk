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

        var windows = new List<(int Pid, PixelRect Bounds)>();
        IntPtr windowList = CGWindowListCopyWindowInfo(kCGWindowListOptionOnScreenOnly | kCGWindowListExcludeDesktopElements, 0);
        if (windowList == IntPtr.Zero)
            return Array.Empty<PixelRect>();

        int currentPid = Environment.ProcessId;
        try
        {
            long count = CFArrayGetCount(windowList);
            IntPtr keyBounds = CFStringCreateWithCString(IntPtr.Zero, "kCGWindowBounds", kCFStringEncodingUTF8);
            IntPtr keyLayer = CFStringCreateWithCString(IntPtr.Zero, "kCGWindowLayer", kCFStringEncodingUTF8);
            IntPtr keyOwnerPid = CFStringCreateWithCString(IntPtr.Zero, "kCGWindowOwnerPID", kCFStringEncodingUTF8);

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

                    int pid = 0;
                    if (keyOwnerPid != IntPtr.Zero)
                    {
                        IntPtr pidNum = CFDictionaryGetValue(dict, keyOwnerPid);
                        if (pidNum != IntPtr.Zero)
                            CFNumberGetValue(pidNum, kCFNumberIntType, out pid);
                    }
                    if (pid == currentPid)
                        continue;

                    IntPtr boundsDict = keyBounds != IntPtr.Zero ? CFDictionaryGetValue(dict, keyBounds) : IntPtr.Zero;
                    if (boundsDict != IntPtr.Zero && CGRectMakeWithDictionaryRepresentation(boundsDict, out CGRect rect))
                    {
                        var r = new PixelRect((int)Math.Round(rect.X), (int)Math.Round(rect.Y), (int)Math.Round(rect.Width), (int)Math.Round(rect.Height));
                        if (r.Width >= 24 && r.Height >= 24)
                            windows.Add((pid, r));
                    }
                }
            }
            finally
            {
                if (keyBounds != IntPtr.Zero) CFRelease(keyBounds);
                if (keyLayer != IntPtr.Zero) CFRelease(keyLayer);
                if (keyOwnerPid != IntPtr.Zero) CFRelease(keyOwnerPid);
            }
        }
        finally
        {
            CFRelease(windowList);
        }

        bool axTrusted = false;
        try { axTrusted = AXIsProcessTrusted(); } catch { }

        var targets = new List<PixelRect>();
        int scannedWindows = 0;
        foreach (var (pid, wRect) in windows)
        {
            if (axTrusted && pid > 0 && scannedWindows < 6)
            {
                scannedWindows++;
                var childElements = new List<PixelRect>();
                CollectAxWindowElements(pid, wRect, childElements, maxCount: 140, maxDepth: 4);

                targets.AddRange(childElements
                    .Where(r => Math.Abs(r.Width - wRect.Width) > 6 || Math.Abs(r.Height - wRect.Height) > 6)
                    .Distinct()
                    .OrderBy(r => (long)r.Width * r.Height));
            }

            targets.Add(wRect);
            targets.Add(default);
        }

        return targets;
    }

    private static void CollectAxWindowElements(int pid, PixelRect windowBounds, List<PixelRect> output, int maxCount, int maxDepth)
    {
        IntPtr app = AXUIElementCreateApplication(pid);
        if (app == IntPtr.Zero) return;

        IntPtr attrWindows = CFStringCreateWithCString(IntPtr.Zero, "AXWindows", kCFStringEncodingUTF8);
        IntPtr attrChildren = CFStringCreateWithCString(IntPtr.Zero, "AXChildren", kCFStringEncodingUTF8);
        IntPtr attrPosition = CFStringCreateWithCString(IntPtr.Zero, "AXPosition", kCFStringEncodingUTF8);
        IntPtr attrSize = CFStringCreateWithCString(IntPtr.Zero, "AXSize", kCFStringEncodingUTF8);

        try
        {
            if (AXUIElementCopyAttributeValue(app, attrWindows, out IntPtr axWindows) != 0 || axWindows == IntPtr.Zero)
                return;

            IntPtr matchedWindow = IntPtr.Zero;
            int bestDiff = int.MaxValue;

            try
            {
                long winCount = CFArrayGetCount(axWindows);
                for (long i = 0; i < winCount; i++)
                {
                    IntPtr win = CFArrayGetValueAtIndex(axWindows, i);
                    if (win == IntPtr.Zero) continue;
                    if (!TryGetAxRect(win, attrPosition, attrSize, out PixelRect axRect)) continue;

                    int diff = Math.Abs(axRect.X - windowBounds.X) + Math.Abs(axRect.Y - windowBounds.Y)
                             + Math.Abs(axRect.Width - windowBounds.Width) + Math.Abs(axRect.Height - windowBounds.Height);
                    if (diff < bestDiff)
                    {
                        bestDiff = diff;
                        matchedWindow = win;
                    }
                }

                if (matchedWindow == IntPtr.Zero || bestDiff > 80)
                    return;

                // BFS over AXChildren up to maxDepth to capture toolbars, ribbons, sidebars, content panes, etc.
                var queue = new Queue<(IntPtr Element, int Depth, bool Owned)>();
                queue.Enqueue((matchedWindow, 0, false));

                while (queue.Count > 0 && output.Count < maxCount)
                {
                    var (current, depth, owned) = queue.Dequeue();
                    try
                    {
                        if (depth >= maxDepth) continue;
                        if (AXUIElementCopyAttributeValue(current, attrChildren, out IntPtr childrenArr) != 0 || childrenArr == IntPtr.Zero)
                            continue;

                        try
                        {
                            long childCount = CFArrayGetCount(childrenArr);
                            int limit = depth switch
                            {
                                0 => 40,
                                1 => 30,
                                2 => 20,
                                _ => 12
                            };
                            long take = Math.Min(childCount, limit);

                            for (long i = 0; i < take && output.Count < maxCount; i++)
                            {
                                IntPtr child = CFArrayGetValueAtIndex(childrenArr, i);
                                if (child == IntPtr.Zero) continue;
                                if (!TryGetAxRect(child, attrPosition, attrSize, out PixelRect rawRect)) continue;

                                var rect = rawRect.ClampTo(windowBounds);
                                if (rect.Width >= 24 && rect.Height >= 20)
                                {
                                    output.Add(rect);
                                    if (depth + 1 < maxDepth && rect.Width >= 60 && rect.Height >= 40)
                                    {
                                        CFRetain(child);
                                        queue.Enqueue((child, depth + 1, true));
                                    }
                                }
                            }
                        }
                        finally
                        {
                            CFRelease(childrenArr);
                        }
                    }
                    finally
                    {
                        if (owned) CFRelease(current);
                    }
                }

                while (queue.Count > 0)
                {
                    var (leftover, _, owned) = queue.Dequeue();
                    if (owned) CFRelease(leftover);
                }
            }
            finally
            {
                CFRelease(axWindows);
            }
        }
        catch
        {
            // Graceful fallback to window-level bounds if AX inspection fails
        }
        finally
        {
            if (attrWindows != IntPtr.Zero) CFRelease(attrWindows);
            if (attrChildren != IntPtr.Zero) CFRelease(attrChildren);
            if (attrPosition != IntPtr.Zero) CFRelease(attrPosition);
            if (attrSize != IntPtr.Zero) CFRelease(attrSize);
            CFRelease(app);
        }
    }

    private static bool TryGetAxRect(IntPtr element, IntPtr attrPosition, IntPtr attrSize, out PixelRect rect)
    {
        rect = default;
        if (AXUIElementCopyAttributeValue(element, attrPosition, out IntPtr posVal) != 0 || posVal == IntPtr.Zero)
            return false;

        try
        {
            if (AXUIElementCopyAttributeValue(element, attrSize, out IntPtr sizeVal) != 0 || sizeVal == IntPtr.Zero)
                return false;

            try
            {
                if (!AXValueGetValue(posVal, kAXValueTypeCGPoint, out CGPoint pt) ||
                    !AXValueGetValue(sizeVal, kAXValueTypeCGSize, out CGSize sz))
                    return false;

                if (double.IsNaN(pt.X) || double.IsNaN(pt.Y) || double.IsNaN(sz.Width) || double.IsNaN(sz.Height))
                    return false;

                rect = new PixelRect(
                    (int)Math.Round(pt.X),
                    (int)Math.Round(pt.Y),
                    (int)Math.Round(sz.Width),
                    (int)Math.Round(sz.Height));
                return rect.Width > 0 && rect.Height > 0;
            }
            finally
            {
                CFRelease(sizeVal);
            }
        }
        finally
        {
            CFRelease(posVal);
        }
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
    private struct CGPoint
    {
        public double X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGSize
    {
        public double Width, Height;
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
    private const int kAXValueTypeCGPoint = 1;
    private const int kAXValueTypeCGSize = 2;

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXIsProcessTrusted();

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    private static extern IntPtr AXUIElementCreateApplication(int pid);

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    private static extern int AXUIElementCopyAttributeValue(IntPtr element, IntPtr attribute, out IntPtr value);

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXValueGetValue(IntPtr value, int type, out CGPoint point);

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXValueGetValue(IntPtr value, int type, out CGSize size);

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
    private static extern IntPtr CFRetain(IntPtr cf);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(IntPtr cf);
}
