using System.Diagnostics;
using SkiaSharp;
using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.MacOS;

public sealed class MacClipboardService : IClipboardService
{
    public async Task<bool> CopyImageAsync(SKBitmap bitmap, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsMacOS() || bitmap is null || bitmap.Width <= 0 || bitmap.Height <= 0)
            return false;

        string tempFile = Path.Combine(Path.GetTempPath(), $"shotdesk_clip_{Guid.NewGuid():N}.png");
        try
        {
            using (var image = SKImage.FromBitmap(bitmap))
            using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
            await using (var fs = File.Open(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                data.SaveTo(fs);
            }

            var escaped = tempFile.Replace("\"", "\\\"");
            var psi = new ProcessStartInfo
            {
                FileName = "/usr/bin/osascript",
                Arguments = $"-e \"set the clipboard to (read (POSIX file \\\"{escaped}\\\") as «class PNGf»)\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return false;
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return proc.ExitCode == 0;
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

    public async Task<SKBitmap?> GetImageAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsMacOS())
            return null;

        string tempFile = Path.Combine(Path.GetTempPath(), $"shotdesk_paste_{Guid.NewGuid():N}.png");
        try
        {
            var escaped = tempFile.Replace("\"", "\\\"");
            var psi = new ProcessStartInfo
            {
                FileName = "/usr/bin/osascript",
                Arguments = $"-e \"set d to the clipboard as «class PNGf»\" -e \"set f to open for access (POSIX file \\\"{escaped}\\\") with write permission\" -e \"write d to f\" -e \"close access f\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return null;
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            if (proc.ExitCode != 0 || !File.Exists(tempFile))
                return null;

            await using var fs = File.OpenRead(tempFile);
            return SKBitmap.Decode(fs);
        }
        catch
        {
            return null;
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

    public async Task<bool> CopyTextAsync(string text, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsMacOS() || string.IsNullOrEmpty(text))
            return false;

        var psi = new ProcessStartInfo
        {
            FileName = "/usr/bin/pbcopy",
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var proc = Process.Start(psi);
        if (proc is null) return false;
        await proc.StandardInput.WriteAsync(text);
        proc.StandardInput.Close();
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        return proc.ExitCode == 0;
    }
}
