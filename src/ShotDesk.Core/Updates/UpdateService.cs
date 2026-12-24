using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace ShotDesk.Core.Updates;

public sealed record UpdateAsset(string FileName, string Url, string Sha256);

public sealed record UpdateRelease(Version Version, UpdateAsset? Asset);

public static class UpdateService
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/chojema/Chojema-ShotDesk/releases/latest";
    private const string DownloadUrlPrefix = "https://github.com/chojema/Chojema-ShotDesk/releases/download/";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>Returns the latest release when it is newer than <paramref name="current"/>; otherwise null.</summary>
    public static async Task<UpdateRelease?> CheckAsync(Version current, CancellationToken cancellationToken)
    {
        string? suffix = OperatingSystem.IsWindows() ? "-win-x64-Setup.exe"
            : OperatingSystem.IsMacOS() ? RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "-osx-arm64.dmg" : "-osx-x64.dmg"
            : null;
        return ParseRelease(await Http.GetStringAsync(LatestReleaseUrl, cancellationToken), current, suffix);
    }

    public static UpdateRelease? ParseRelease(string json, Version current, string? assetSuffix)
    {
        using var document = JsonDocument.Parse(json);
        var version = Version.Parse(document.RootElement.GetProperty("tag_name").GetString()!.TrimStart('v'));
        // Assembly versions have a fourth part that tags lack, so compare three parts.
        if (version <= new Version(current.Major, current.Minor, current.Build)) return null;

        foreach (var item in document.RootElement.GetProperty("assets").EnumerateArray())
        {
            string name = item.GetProperty("name").GetString()!;
            string url = item.GetProperty("browser_download_url").GetString()!;
            string? digest = item.TryGetProperty("digest", out var value) ? value.GetString() : null;
            if (assetSuffix is not null && name.EndsWith(assetSuffix, StringComparison.Ordinal) && name == Path.GetFileName(name) &&
                url.StartsWith(DownloadUrlPrefix, StringComparison.Ordinal) &&
                digest?.StartsWith("sha256:", StringComparison.Ordinal) == true)
                return new UpdateRelease(version, new UpdateAsset(name, url, digest["sha256:".Length..]));
        }
        return new UpdateRelease(version, null);
    }

    /// <summary>Downloads the installer to a new temporary folder and returns its path once the SHA-256 matches.</summary>
    public static async Task<string> DownloadAsync(UpdateAsset asset, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        string directory = Directory.CreateTempSubdirectory("shotdesk-update-").FullName;
        try
        {
            string path = Path.Combine(directory, asset.FileName);
            using var response = await Http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var target = File.Create(path))
            {
                long total = response.Content.Headers.ContentLength ?? 0, received = 0;
                int lastPercent = 0, read;
                var buffer = new byte[81920];
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    received += read;
                    int percent = total > 0 ? (int)(received * 100 / total) : 0;
                    if (percent != lastPercent) progress?.Report(lastPercent = percent);
                }
            }

            await using (var file = File.OpenRead(path))
            {
                string actual = Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken));
                if (!actual.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The downloaded installer does not match the published SHA-256.");
            }
            return path;
        }
        catch
        {
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ChojemaShotDesk"); // GitHub rejects requests without one.
        return client;
    }
}
