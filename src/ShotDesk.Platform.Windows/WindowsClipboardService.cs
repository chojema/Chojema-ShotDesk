using System.Runtime.InteropServices;
using SkiaSharp;
using ShotDesk.Core.Capture;
using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.Windows;

public sealed class WindowsClipboardService : IClipboardService
{
    public unsafe Task<bool> CopyImageAsync(SKBitmap bitmap, CancellationToken ct = default)
    {
        if (bitmap is null || bitmap.Width <= 0 || bitmap.Height <= 0)
            return Task.FromResult(false);

        using var bgra = bitmap.ColorType == SKColorType.Bgra8888
            ? null
            : bitmap.Copy(SKColorType.Bgra8888);
        var src = bgra ?? bitmap;

        // Composite over white for legacy CF_DIB consumers so transparent rounded corners don't turn black
        using var opaqueForDib = RoundedWindowMask.CompositeOverBackground(src, SKColors.White);

        byte[]? pngBytes = null;
        using (var img = SKImage.FromBitmap(src))
        using (var data = img.Encode(SKEncodedImageFormat.Png, 100))
        {
            if (data is not null)
                pngBytes = data.ToArray();
        }

        int headerSize = Marshal.SizeOf<BITMAPINFOHEADER>();
        int pixelBytes = opaqueForDib.Width * opaqueForDib.Height * 4;
        nuint totalSize = (nuint)(headerSize + pixelBytes);

        if (!OpenClipboard(IntPtr.Zero))
            return Task.FromResult(false);

        IntPtr hGlobalDib = IntPtr.Zero;
        IntPtr hGlobalPng = IntPtr.Zero;
        try
        {
            EmptyClipboard();
            hGlobalDib = GlobalAlloc(GMEM_MOVEABLE, totalSize);
            if (hGlobalDib == IntPtr.Zero)
                return Task.FromResult(false);

            IntPtr ptr = GlobalLock(hGlobalDib);
            if (ptr == IntPtr.Zero)
                return Task.FromResult(false);

            try
            {
                var header = new BITMAPINFOHEADER
                {
                    biSize = (uint)headerSize,
                    biWidth = opaqueForDib.Width,
                    biHeight = -opaqueForDib.Height, // top-down
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = BI_RGB,
                    biSizeImage = (uint)pixelBytes
                };
                Marshal.StructureToPtr(header, ptr, false);
                Buffer.MemoryCopy(opaqueForDib.GetPixels().ToPointer(), (byte*)ptr.ToPointer() + headerSize, pixelBytes, pixelBytes);
            }
            finally
            {
                GlobalUnlock(hGlobalDib);
            }

            if (SetClipboardData(CF_DIB, hGlobalDib) == IntPtr.Zero)
                return Task.FromResult(false);
            hGlobalDib = IntPtr.Zero;

            if (pngBytes is not null && pngBytes.Length > 0)
            {
                uint cfPng = RegisterClipboardFormat("PNG");
                if (cfPng != 0)
                {
                    hGlobalPng = GlobalAlloc(GMEM_MOVEABLE, (nuint)pngBytes.Length);
                    if (hGlobalPng != IntPtr.Zero)
                    {
                        IntPtr pngPtr = GlobalLock(hGlobalPng);
                        if (pngPtr != IntPtr.Zero)
                        {
                            try
                            {
                                Marshal.Copy(pngBytes, 0, pngPtr, pngBytes.Length);
                            }
                            finally
                            {
                                GlobalUnlock(hGlobalPng);
                            }
                            if (SetClipboardData(cfPng, hGlobalPng) != IntPtr.Zero)
                                hGlobalPng = IntPtr.Zero;
                        }
                    }
                }
            }

            return Task.FromResult(true);
        }
        finally
        {
            if (hGlobalDib != IntPtr.Zero)
                GlobalFree(hGlobalDib);
            if (hGlobalPng != IntPtr.Zero)
                GlobalFree(hGlobalPng);
            CloseClipboard();
        }
    }

    public unsafe Task<SKBitmap?> GetImageAsync(CancellationToken ct = default)
    {
        if (!OpenClipboard(IntPtr.Zero))
            return Task.FromResult<SKBitmap?>(null);

        try
        {
            uint cfPng = RegisterClipboardFormat("PNG");
            if (cfPng != 0 && IsClipboardFormatAvailable(cfPng))
            {
                IntPtr hPng = GetClipboardData(cfPng);
                if (hPng != IntPtr.Zero)
                {
                    nuint size = GlobalSize(hPng);
                    IntPtr ptr = GlobalLock(hPng);
                    if (ptr != IntPtr.Zero && size > 0)
                    {
                        try
                        {
                            byte[] bytes = new byte[(int)size];
                            Marshal.Copy(ptr, bytes, 0, bytes.Length);
                            var decoded = SKBitmap.Decode(bytes);
                            if (decoded is not null)
                                return Task.FromResult<SKBitmap?>(decoded);
                        }
                        finally
                        {
                            GlobalUnlock(hPng);
                        }
                    }
                }
            }

            if (IsClipboardFormatAvailable(CF_DIB))
            {
                IntPtr hDib = GetClipboardData(CF_DIB);
                if (hDib != IntPtr.Zero)
                {
                    IntPtr ptr = GlobalLock(hDib);
                    if (ptr != IntPtr.Zero)
                    {
                        try
                        {
                            var header = Marshal.PtrToStructure<BITMAPINFOHEADER>(ptr);
                            if (header.biBitCount == 32 && header.biWidth > 0 && header.biHeight != 0)
                            {
                                int w = header.biWidth;
                                int h = Math.Abs(header.biHeight);
                                bool topDown = header.biHeight < 0;
                                byte* srcBase = (byte*)ptr.ToPointer() + header.biSize;
                                var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
                                byte* dstBase = (byte*)bmp.GetPixels().ToPointer();
                                int rowBytes = w * 4;
                                for (int y = 0; y < h; y++)
                                {
                                    int srcY = topDown ? y : (h - 1 - y);
                                    Buffer.MemoryCopy(srcBase + srcY * rowBytes, dstBase + y * rowBytes, rowBytes, rowBytes);
                                }
                                return Task.FromResult<SKBitmap?>(bmp);
                            }
                        }
                        finally
                        {
                            GlobalUnlock(hDib);
                        }
                    }
                }
            }

            return Task.FromResult<SKBitmap?>(null);
        }
        finally
        {
            CloseClipboard();
        }
    }

    public unsafe Task<bool> CopyTextAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(text))
            return Task.FromResult(false);

        if (!OpenClipboard(IntPtr.Zero))
            return Task.FromResult(false);

        IntPtr hGlobal = IntPtr.Zero;
        try
        {
            EmptyClipboard();
            int byteCount = (text.Length + 1) * sizeof(char);
            hGlobal = GlobalAlloc(GMEM_MOVEABLE, (nuint)byteCount);
            if (hGlobal == IntPtr.Zero)
                return Task.FromResult(false);

            IntPtr ptr = GlobalLock(hGlobal);
            if (ptr == IntPtr.Zero)
                return Task.FromResult(false);

            try
            {
                fixed (char* src = text)
                {
                    Buffer.MemoryCopy(src, ptr.ToPointer(), byteCount, byteCount);
                }
            }
            finally
            {
                GlobalUnlock(hGlobal);
            }

            if (SetClipboardData(CF_UNICODETEXT, hGlobal) == IntPtr.Zero)
                return Task.FromResult(false);

            hGlobal = IntPtr.Zero;
            return Task.FromResult(true);
        }
        finally
        {
            if (hGlobal != IntPtr.Zero)
                GlobalFree(hGlobal);
            CloseClipboard();
        }
    }

    private const uint CF_DIB = 8;
    private const uint CF_UNICODETEXT = 13;
    private const uint BI_RGB = 0;
    private const uint GMEM_MOVEABLE = 0x0002;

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

    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern uint RegisterClipboardFormat(string lpszFormat);
    [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint uFormat);
    [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint uFlags, nuint dwBytes);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(IntPtr hMem);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr hMem);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr hMem);
}
