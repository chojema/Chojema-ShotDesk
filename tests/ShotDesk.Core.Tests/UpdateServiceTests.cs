using ShotDesk.Core.Updates;
using Xunit;

namespace ShotDesk.Core.Tests;

public class UpdateServiceTests
{
    private const string Suffix = "-osx-arm64.dmg";
    private const string Repo = "https://github.com/chojema/Chojema-ShotDesk/releases/download/";

    private static string Json(string tag, string url = Repo + "x/App-osx-arm64.dmg", string digest = "\"sha256:ab12\"") =>
        $$"""{"tag_name":"{{tag}}","assets":[{"name":"App-osx-x64.dmg","browser_download_url":"{{Repo}}x/App-osx-x64.dmg","digest":"sha256:00"},{"name":"App-osx-arm64.dmg","browser_download_url":"{{url}}","digest":{{digest}}}]}""";

    [Theory]
    [InlineData("v0.2.12", false)]
    [InlineData("v0.2.9", false)]
    [InlineData("v0.2.13", true)]
    [InlineData("v0.10.0", true)]
    public void ParseRelease_ReportsOnlyNewerVersions(string tag, bool newer) =>
        Assert.Equal(newer, UpdateService.ParseRelease(Json(tag), new Version(0, 2, 12, 0), Suffix) is not null);

    [Fact]
    public void ParseRelease_PicksAssetForPlatform() =>
        Assert.Equal(new UpdateAsset("App-osx-arm64.dmg", Repo + "x/App-osx-arm64.dmg", "ab12"),
            UpdateService.ParseRelease(Json("v1.0.0"), new Version(0, 2, 12, 0), Suffix)!.Asset);

    [Fact]
    public void ParseRelease_RejectsMissingForeignOrUnverifiableAssets()
    {
        var current = new Version(0, 2, 12, 0);
        Assert.Null(UpdateService.ParseRelease(Json("v1.0.0"), current, "-win-x64-Setup.exe")!.Asset);
        Assert.Null(UpdateService.ParseRelease(Json("v1.0.0", url: "https://example.com/App-osx-arm64.dmg"), current, Suffix)!.Asset);
        Assert.Null(UpdateService.ParseRelease(Json("v1.0.0", digest: "null"), current, Suffix)!.Asset);
    }
}
