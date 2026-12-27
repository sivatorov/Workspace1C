using System.Text.Json;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

public class LiteUpdateAssetSelectionTests
{
    private const string ReleaseWithAllFourAssets = """
    {
      "tag_name": "v1.0.2.38",
      "assets": [
        { "name": "Workspace1C-lite.exe", "size": 24543831, "browser_download_url": "https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.38/Workspace1C-lite.exe" },
        { "name": "Workspace1C.exe", "size": 84980291, "browser_download_url": "https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.38/Workspace1C.exe" },
        { "name": "Workspace1C-linux-x64-lite", "size": 33858014, "browser_download_url": "https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.38/Workspace1C-linux-x64-lite" },
        { "name": "Workspace1C-linux-x64", "size": 53734507, "browser_download_url": "https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.38/Workspace1C-linux-x64" }
      ]
    }
    """;

    private const string LegacyReleaseWithoutLite = """
    {
      "tag_name": "v1.0.2.36",
      "assets": [
        { "name": "Workspace1C.exe", "size": 84962006, "browser_download_url": "https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.36/Workspace1C.exe" },
        { "name": "Workspace1C-linux-x64", "size": 53720363, "browser_download_url": "https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.36/Workspace1C-linux-x64" }
      ]
    }
    """;

    [Fact]
    public void FindAsset_LiteBuild_SelectsLiteAsset()
    {
        using var doc = JsonDocument.Parse(ReleaseWithAllFourAssets);
        var (url, size) = GitHubReleaseService.FindAsset(doc.RootElement, isLite: true);

        Assert.EndsWith("/" + GitHubReleaseService.LiteAssetName, url);
        Assert.True(size > 0);
    }

    [Fact]
    public void FindAsset_FullBuild_SelectsFullAssetEvenWhenLiteIsFirst()
    {
        using var doc = JsonDocument.Parse(ReleaseWithAllFourAssets);
        var (url, size) = GitHubReleaseService.FindAsset(doc.RootElement, isLite: false);

        Assert.EndsWith("/" + GitHubReleaseService.FullAssetName, url);
        Assert.True(size > 0);
    }

    [Fact]
    public void FindAsset_LiteBuild_FallsBackToFullWhenReleaseHasNoLite()
    {
        using var doc = JsonDocument.Parse(LegacyReleaseWithoutLite);
        var (url, size) = GitHubReleaseService.FindAsset(doc.RootElement, isLite: true);

        Assert.EndsWith("/" + GitHubReleaseService.FullAssetName, url);
        Assert.True(size > 0);
    }

    [Fact]
    public void BuildDownloadUrl_MatchesRequestedDeploymentMode()
    {
        var liteUrl = GitHubReleaseService.BuildDownloadUrl("v1.0.2.38", isLite: true);
        var fullUrl = GitHubReleaseService.BuildDownloadUrl("v1.0.2.38", isLite: false);

        Assert.Equal("https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.38/" + GitHubReleaseService.LiteAssetName, liteUrl);
        Assert.Equal("https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.38/" + GitHubReleaseService.FullAssetName, fullUrl);
    }
}
