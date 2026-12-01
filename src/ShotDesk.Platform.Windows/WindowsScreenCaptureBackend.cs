using System.Runtime.InteropServices;
using SkiaSharp;
using ShotDesk.Core.Capture;
using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.Windows;

public sealed class WindowsScreenCaptureBackend : IScreenCaptureBackend
{
    public IReadOnlyList<DisplayInfo> GetDisplays()
    {
        var list = new List<DisplayInfo>();
        int index = 0;

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(hMonitor, ref mi))
            {
                var r = mi.rcMonitor;
                var bounds = new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                double scale = 1.0;
                if (GetDpiForMonitor(hMonitor, 0, out uint dpiX, out _) == 0 && dpiX > 0)
                    scale = dpiX / 96.0;

                list.Add(new DisplayInfo(
                    $"display-{index}",
                    mi.szDevice,
                    bounds,
                    scale,
                    (mi.dwFlags & 1) != 0));
                index++;
            }
            return true;
        }, IntPtr.Zero);

        return list;
    }

    public IReadOnlyList<PixelRect> GetSmartCaptureTargets()
    {
        var targets = new List<PixelRect>();
        var windowRects = new List<(IntPtr Hwnd, PixelRect Rect, bool IsShell)>();
        uint currentPid = (uint)Environment.ProcessId;

        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
                return true;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == currentPid)
                return true;

            if (DwmGetWindowAttributeInt(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;

            string className = GetWindowClassName(hwnd);
            if (className is "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow")
                return true;

            bool isShell = className is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

            RECT rect;
            if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<RECT>()) != 0)
            {
                if (!GetWindowRect(hwnd, out rect))
                    return true;
            }

            var bounds = new PixelRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
            if (bounds.Width >= 24 && bounds.Height >= 24)
                windowRects.Add((hwnd, bounds, isShell));

            return true;
        }, IntPtr.Zero);

        // Preserve Z-order: for each top-level window front-to-back, emit its internal UI regions
        // (smallest first) immediately followed by the full window bounds so background windows
        // never bleed through foreground windows.
        IUIAutomation? uia = TryCreateUia();
        int scannedAppWindows = 0;

        foreach (var (hwnd, wRect, isShell) in windowRects)
        {
            if (!isShell && scannedAppWindows < 6)
            {
                scannedAppWindows++;
                var childElements = new List<PixelRect>();

                EnumChildWindows(hwnd, (childHwnd, _) =>
                {
                    if (!IsWindowVisible(childHwnd)) return true;
                    if (GetWindowRect(childHwnd, out RECT cr))
                    {
                        var cb = new PixelRect(cr.Left, cr.Top, cr.Right - cr.Left, cr.Bottom - cr.Top).ClampTo(wRect);
                        if (cb.Width >= 24 && cb.Height >= 20)
                            childElements.Add(cb);
                    }
                    return childElements.Count < 120;
                }, IntPtr.Zero);

                if (uia is not null)
                    CollectUiaElements(uia, hwnd, wRect, childElements, maxCount: 160, maxDepth: 4);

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

    private static IUIAutomation? TryCreateUia()
    {
        try
        {
            var uiaType = Type.GetTypeFromCLSID(new Guid("FF48DBA4-60EF-4201-AA87-54103EEF594E"));
            return uiaType is null ? null : Activator.CreateInstance(uiaType) as IUIAutomation;
        }
        catch
        {
            return null;
        }
    }

    private static void CollectUiaElements(
        IUIAutomation uia,
        IntPtr hwnd,
        PixelRect windowBounds,
        List<PixelRect> output,
        int maxCount,
        int maxDepth)
    {
        try
        {
            var root = uia.ElementFromHandle(hwnd);
            if (root is null) return;

            var cond = uia.ControlViewCondition;
            var queue = new Queue<(IUIAutomationElement Element, int Depth)>();
            queue.Enqueue((root, 0));

            while (queue.Count > 0 && output.Count < maxCount)
            {
                var (current, depth) = queue.Dequeue();
                if (depth >= maxDepth) continue;

                IUIAutomationElementArray? children;
                try
                {
                    children = current.FindAll(TreeScope.TreeScope_Children, cond);
                }
                catch
                {
                    continue;
                }

                if (children is null) continue;

                int limit = depth switch
                {
                    0 => 40,
                    1 => 30,
                    2 => 20,
                    _ => 12
                };
                int count = Math.Min(children.Length, limit);
                for (int i = 0; i < count && output.Count < maxCount; i++)
                {
                    IUIAutomationElement? el;
                    try
                    {
                        el = children.GetElement(i);
                        if (el is null || el.CurrentIsOffscreen != 0)
                            continue;

                        var r = el.CurrentBoundingRectangle;
                        var rect = new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top).ClampTo(windowBounds);
                        if (rect.Width >= 24 && rect.Height >= 20)
                        {
                            output.Add(rect);
                            if (depth + 1 < maxDepth && rect.Width >= 60 && rect.Height >= 40)
                                queue.Enqueue((el, depth + 1));
                        }
                    }
                    catch
                    {
                        // Skip transient or inaccessible COM elements
                    }
                }
            }
        }
        catch
        {
            // Graceful fallback to HWND/DWM window list if UIA is unavailable
        }
    }

    private static string GetWindowClassName(IntPtr hwnd)
    {
        var buffer = new char[128];
        int len = GetClassName(hwnd, buffer, buffer.Length);
        return len > 0 ? new string(buffer, 0, len) : string.Empty;
    }

    public Task<CaptureResult?> CaptureFullScreenAsync(CancellationToken ct = default)
    {
        int x = GetSystemMetrics(SM_XVIRTUALSCREEN);
        int y = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int w = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        int h = GetSystemMetrics(SM_CYVIRTUALSCREEN);
        if (w <= 0 || h <= 0)
            return Task.FromResult<CaptureResult?>(null);

        var bounds = new PixelRect(x, y, w, h);
        var bmp = CaptureRectInternal(bounds);
        return Task.FromResult<CaptureResult?>(bmp is null ? null : new CaptureResult(bmp, CaptureMode.FullScreen, bounds));
    }

    public Task<CaptureResult?> CaptureActiveWindowAsync(bool roundedCorners = true, bool includeShadow = false, CancellationToken ct = default)
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return Task.FromResult<CaptureResult?>(null);

        RECT rect;
        int hr = DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<RECT>());
        if (hr != 0)
            GetWindowRect(hwnd, out rect);

        var bounds = new PixelRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
        if (bounds.IsEmpty)
            return Task.FromResult<CaptureResult?>(null);

        var bmp = CaptureRectInternal(bounds);
        if (bmp is null)
            return Task.FromResult<CaptureResult?>(null);

        if (roundedCorners)
        {
            var radii = DetectWindowCornerRadii(hwnd, bounds);
            RoundedWindowMask.ApplyCornerMask(bmp, radii);
        }

        return Task.FromResult<CaptureResult?>(new CaptureResult(bmp, CaptureMode.ActiveWindow, bounds));
    }

    private static CornerRadii DetectWindowCornerRadii(IntPtr hwnd, PixelRect bounds)
    {
        if (IsZoomed(hwnd))
            return CornerRadii.Uniform(0f);

        uint dpi = GetDpiForWindow(hwnd);
        float scale = dpi > 0 ? dpi / 96f : 1f;

        float baseRadius = 0f;
        if (DwmGetWindowAttributeInt(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, out int pref, sizeof(int)) == 0)
        {
            baseRadius = pref switch
            {
                DWMWCP_DONOTROUND => 0f,
                DWMWCP_ROUNDSMALL => 4f * scale,
                DWMWCP_ROUND => 8f * scale,
                DWMWCP_DEFAULT when OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) => 8f * scale,
                _ => 0f
            };
        }
        else if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            baseRadius = 8f * scale;
        }

        // Check per-corner HRGN so asymmetric windows (e.g., square top, curved bottom) are respected
        IntPtr hrgn = CreateRectRgn(0, 0, 0, 0);
        if (hrgn != IntPtr.Zero)
        {
            try
            {
                int rgnType = GetWindowRgn(hwnd, hrgn);
                if (rgnType == SIMPLEREGION || rgnType == COMPLEXREGION)
                {
                    float r = baseRadius > 0f ? baseRadius : 8f * scale;
                    float tl = PtInRegion(hrgn, 0, 0) ? 0f : r;
                    float tr = PtInRegion(hrgn, Math.Max(0, bounds.Width - 1), 0) ? 0f : r;
                    float br = PtInRegion(hrgn, Math.Max(0, bounds.Width - 1), Math.Max(0, bounds.Height - 1)) ? 0f : r;
                    float bl = PtInRegion(hrgn, 0, Math.Max(0, bounds.Height - 1)) ? 0f : r;
                    return new CornerRadii(tl, tr, br, bl);
                }
            }
            finally
            {
                DeleteObject(hrgn);
            }
        }

        return CornerRadii.Uniform(baseRadius);
    }

    public Task<CaptureResult?> CaptureRegionAsync(PixelRect region, CancellationToken ct = default)
    {
        if (region.IsEmpty)
            return Task.FromResult<CaptureResult?>(null);

        var bmp = CaptureRectInternal(region);
        return Task.FromResult<CaptureResult?>(bmp is null ? null : new CaptureResult(bmp, CaptureMode.Region, region));
    }

    private static unsafe SKBitmap? CaptureRectInternal(PixelRect bounds)
    {
        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldObj = IntPtr.Zero;

        try
        {
            screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return null;

            memDc = CreateCompatibleDC(screenDc);
            if (memDc == IntPtr.Zero) return null;

            hBitmap = CreateCompatibleBitmap(screenDc, bounds.Width, bounds.Height);
            if (hBitmap == IntPtr.Zero) return null;

            oldObj = SelectObject(memDc, hBitmap);
            if (!BitBlt(memDc, 0, 0, bounds.Width, bounds.Height, screenDc, bounds.X, bounds.Y, SRCCOPY | CAPTUREBLT))
                return null;

            var skBitmap = new SKBitmap(bounds.Width, bounds.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var bmi = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = bounds.Width,
                    biHeight = -bounds.Height, // top-down DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = BI_RGB
                }
            };

            IntPtr pixels = skBitmap.GetPixels();
            int scanLines = GetDIBits(memDc, hBitmap, 0, (uint)bounds.Height, pixels, ref bmi, DIB_RGB_COLORS);
            if (scanLines == 0)
            {
                skBitmap.Dispose();
                return null;
            }

            // Ensure opaque alpha channel for standard desktop capture
            byte* ptr = (byte*)pixels.ToPointer();
            int totalBytes = bounds.Width * bounds.Height * 4;
            for (int i = 3; i < totalBytes; i += 4)
                ptr[i] = 255;

            return skBitmap;
        }
        finally
        {
            if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero)
                SelectObject(memDc, oldObj);
            if (hBitmap != IntPtr.Zero)
                DeleteObject(hBitmap);
            if (memDc != IntPtr.Zero)
                DeleteDC(memDc);
            if (screenDc != IntPtr.Zero)
                ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;
    private const int SRCCOPY = 0x00CC0020;
    private const int CAPTUREBLT = 0x40000000;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_CLOAKED = 14;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_DEFAULT = 0;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const int DWMWCP_ROUNDSMALL = 3;
    private const int SIMPLEREGION = 2;
    private const int COMPLEXREGION = 3;
    private const uint BI_RGB = 0;
    private const uint DIB_RGB_COLORS = 0;

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private enum TreeScope
    {
        TreeScope_Children = 2
    }

    [ComImport, Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        void CompareElements();
        void CompareRuntimeIds();
        IUIAutomationElement GetRootElement();
        IUIAutomationElement ElementFromHandle(IntPtr hwnd);
        void ElementFromPoint();
        void GetFocusedElement();
        void GetRootElementBuildCache();
        void ElementFromHandleBuildCache();
        void ElementFromPointBuildCache();
        void GetFocusedElementBuildCache();
        void CreateTreeWalker();
        object ControlViewWalker { get; }
        object ContentViewWalker { get; }
        object RawViewWalker { get; }
        object RawViewCondition { get; }
        object ControlViewCondition { get; }
    }

    [ComImport, Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElement
    {
        void SetFocus();
        void GetRuntimeId();
        IUIAutomationElement FindFirst(TreeScope scope, object condition);
        IUIAutomationElementArray FindAll(TreeScope scope, object condition);
        void FindFirstBuildCache();
        void FindAllBuildCache();
        void BuildUpdatedCache();
        object GetCurrentPropertyValue(int propertyId);
        void GetCurrentPropertyValueEx();
        void GetCachedPropertyValue();
        void GetCachedPropertyValueEx();
        void GetCurrentPatternAs();
        void GetCachedPatternAs();
        void GetCurrentPattern();
        void GetCachedPattern();
        void GetCachedParent();
        void GetCachedChildren();
        int CurrentProcessId { get; }
        int CurrentControlType { get; }
        string CurrentLocalizedControlType { get; }
        string CurrentName { get; }
        string CurrentAcceleratorKey { get; }
        string CurrentAccessKey { get; }
        int CurrentHasKeyboardFocus { get; }
        int CurrentIsKeyboardFocusable { get; }
        int CurrentIsEnabled { get; }
        string CurrentAutomationId { get; }
        string CurrentClassName { get; }
        string CurrentHelpText { get; }
        string CurrentCulture { get; }
        int CurrentIsControlElement { get; }
        int CurrentIsContentElement { get; }
        int CurrentIsPassword { get; }
        IntPtr CurrentNativeWindowHandle { get; }
        string CurrentItemType { get; }
        int CurrentIsOffscreen { get; }
        int CurrentOrientation { get; }
        string CurrentFrameworkId { get; }
        int CurrentIsRequiredForForm { get; }
        string CurrentItemStatus { get; }
        RECT CurrentBoundingRectangle { get; }
    }

    [ComImport, Guid("14314595-B4BC-4055-95F2-58F2E42C9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElementArray
    {
        int Length { get; }
        IUIAutomationElement GetElement(int index);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, [Out] char[] lpClassName, int nMaxCount);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(IntPtr hWnd, IntPtr hRgn);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(IntPtr hrgn, int x, int y);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int DwmGetWindowAttributeInt(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines, IntPtr lpvBits, ref BITMAPINFO lpbi, uint uUsage);
}
