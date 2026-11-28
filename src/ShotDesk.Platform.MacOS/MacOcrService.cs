using System.Diagnostics;
using SkiaSharp;
using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.MacOS;

public sealed class MacOcrService : IOcrService
{
    public async Task<string> RecognizeTextAsync(SKBitmap bitmap, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsMacOS() || bitmap is null || bitmap.Width <= 0 || bitmap.Height <= 0)
            return string.Empty;

        string tempFile = Path.Combine(Path.GetTempPath(), $"shotdesk_ocr_{Guid.NewGuid():N}.png");
        try
        {
            using (var image = SKImage.FromBitmap(bitmap))
            using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
            await using (var fs = File.Open(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                data.SaveTo(fs);
            }

            const string swiftCode = """
import Foundation
import Vision
import AppKit

let path = CommandLine.arguments[1]
guard let img = NSImage(contentsOfFile: path),
      let cgImg = img.cgImage(forProposedRect: nil, context: nil, hints: nil) else {
    exit(1)
}
let req = VNRecognizeTextRequest()
req.recognitionLevel = .accurate
req.usesLanguageCorrection = true
let handler = VNImageRequestHandler(cgImage: cgImg, options: [:])
try handler.perform([req])
let lines = (req.results ?? []).compactMap { $0.topCandidates(1).first?.string }
print(lines.joined(separator: "\n"))
""";

            var psi = new ProcessStartInfo
            {
                FileName = "/usr/bin/swift",
                Arguments = $"- \"{tempFile}\"",
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return string.Empty;
            await proc.StandardInput.WriteAsync(swiftCode);
            proc.StandardInput.Close();
            string output = await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return proc.ExitCode == 0 ? output.Trim() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
        finally
        {
            try
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
            catch { }
        }
    }
}
