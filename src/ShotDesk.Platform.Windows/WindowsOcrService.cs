using System.Runtime.InteropServices.WindowsRuntime;
using SkiaSharp;
using ShotDesk.Core.Platform;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace ShotDesk.Platform.Windows;

public sealed class WindowsOcrService : IOcrService
{
    public async Task<string> RecognizeTextAsync(SKBitmap bitmap, CancellationToken ct = default)
    {
        if (bitmap is null || bitmap.Width <= 0 || bitmap.Height <= 0)
            return string.Empty;

        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? OcrEngine.TryCreateFromLanguage(new global::Windows.Globalization.Language("en-US"));
        if (engine is null)
            return string.Empty;

        using var bgra = bitmap.ColorType == SKColorType.Bgra8888
            ? null
            : bitmap.Copy(SKColorType.Bgra8888);
        var src = bgra ?? bitmap;

        byte[] bytes = src.Bytes;
        using var softwareBitmap = SoftwareBitmap.CreateCopyFromBuffer(
            bytes.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            src.Width,
            src.Height,
            BitmapAlphaMode.Premultiplied);

        var result = await engine.RecognizeAsync(softwareBitmap).AsTask(ct).ConfigureAwait(false);
        if (result?.Lines is null || result.Lines.Count == 0)
            return string.Empty;

        return string.Join(Environment.NewLine, result.Lines.Select(l => l.Text));
    }
}
