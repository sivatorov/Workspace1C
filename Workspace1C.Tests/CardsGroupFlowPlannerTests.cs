using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

public class CardsGroupFlowPlannerTests
{
    [Fact]
    public void ComputeCompactGroupWidth_LeafGroupsFitSideBySideOnWideScreen()
    {
        // Сценарий со скриншота: 3 подгруппы (1 + 2 + 2 карточки) на широком экране (1600px).
        const double cardW = 276.0;
        const double gap = 14.0;
        const double available = 1600.0;

        var w1 = CardsGroupFlowPlanner.ComputeCompactGroupWidth(true, true, 1, 0, cardW, gap, available);
        var w2 = CardsGroupFlowPlanner.ComputeCompactGroupWidth(true, true, 2, 0, cardW, gap, available);
        var w3 = CardsGroupFlowPlanner.ComputeCompactGroupWidth(true, true, 2, 0, cardW, gap, available);

        Assert.NotNull(w1);
        Assert.NotNull(w2);
        Assert.NotNull(w3);

        var rows = CardsGroupFlowPlanner.PackRows(new[] { w1, w2, w3 }, available);
        // Все 3 группы помещаются в ОДНУ строку!
        Assert.Single(rows);
        Assert.Equal(new[] { 0, 1, 2 }, rows[0]);
    }

    [Fact]
    public void ComputeCompactGroupWidth_WrapsOnNarrowerScreen()
    {
        const double cardW = 276.0;
        const double gap = 14.0;
        const double available = 1000.0;

        var w1 = CardsGroupFlowPlanner.ComputeCompactGroupWidth(true, true, 1, 0, cardW, gap, available);
        var w2 = CardsGroupFlowPlanner.ComputeCompactGroupWidth(true, true, 2, 0, cardW, gap, available);
        var w3 = CardsGroupFlowPlanner.ComputeCompactGroupWidth(true, true, 2, 0, cardW, gap, available);

        var rows = CardsGroupFlowPlanner.PackRows(new[] { w1, w2, w3 }, available);
        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { 0, 1 }, rows[0]);
        Assert.Equal(new[] { 2 }, rows[1]);
    }

    [Fact]
    public void ComputeCompactGroupWidth_GroupWithChildrenAlwaysFullWidth()
    {
        var w = CardsGroupFlowPlanner.ComputeCompactGroupWidth(true, true, 1, 3, 276.0, 14.0, 1600.0);
        Assert.Null(w);
    }

    [Fact]
    public void ComputeCompactGroupWidth_CollapsedGroupWithChildrenStillCompacts()
    {
        // Issue #245: свёрнутая группа с подгруппами (например, Mobile 4/7) сжимается по ширине заголовка.
        var w = CardsGroupFlowPlanner.ComputeCompactGroupWidth(true, false, 4, 2, 276.0, 14.0, 1600.0);
        Assert.Equal(276.0, w);
    }

    [Fact]
    public void ComputeCompactGroupWidth_DisabledReturnsNull()
    {
        var w = CardsGroupFlowPlanner.ComputeCompactGroupWidth(false, true, 1, 0, 276.0, 14.0, 1600.0);
        Assert.Null(w);
    }

    [Fact]
    public void ResolveTargetLiteMode_RespectsAutoFullLite()
    {
        Assert.False(GitHubReleaseService.ResolveTargetLiteMode("Auto", currentIsLite: false));
        Assert.True(GitHubReleaseService.ResolveTargetLiteMode("Auto", currentIsLite: true));
        Assert.True(GitHubReleaseService.ResolveTargetLiteMode("Lite", currentIsLite: false));
        Assert.False(GitHubReleaseService.ResolveTargetLiteMode("Full", currentIsLite: true));
    }

    [Fact]
    public void ReleaseInfo_SelectVariant_SwitchesBetweenFullAndLite()
    {
        var release = new ReleaseInfo
        {
            FullDownloadUrl = "https://example.com/Workspace1C.exe",
            FullAssetSize = 86_000_000,
            LiteDownloadUrl = "https://example.com/Workspace1C-lite.exe",
            LiteAssetSize = 24_000_000
        };

        Assert.True(release.HasBothVariants);
        Assert.True(release.SelectVariant(lite: true));
        Assert.Equal("https://example.com/Workspace1C-lite.exe", release.DownloadUrl);
        Assert.Equal(24_000_000, release.AssetSize);

        Assert.True(release.SelectVariant(lite: false));
        Assert.Equal("https://example.com/Workspace1C.exe", release.DownloadUrl);
        Assert.Equal(86_000_000, release.AssetSize);
    }

    [Fact]
    public void DotNetRuntimeDetector_ParsesDotNet10ListRuntimes()
    {
        const string sample =
            "Microsoft.AspNetCore.App 8.0.10 [C:\\Program Files\\dotnet\\shared\\Microsoft.AspNetCore.App]\n" +
            "Microsoft.NETCore.App 10.0.4 [C:\\Program Files\\dotnet\\shared\\Microsoft.NETCore.App]\n" +
            "Microsoft.WindowsDesktop.App 10.0.4 [C:\\Program Files\\dotnet\\shared\\Microsoft.WindowsDesktop.App]\n";

        Assert.Equal("10.0.4", DotNetRuntimeDetector.ParseDotNetListRuntimes(sample, "Microsoft.WindowsDesktop.App"));
        Assert.Equal("10.0.4", DotNetRuntimeDetector.ParseDotNetListRuntimes(sample, "Microsoft.NETCore.App"));
        Assert.Null(DotNetRuntimeDetector.ParseDotNetListRuntimes(sample, "Microsoft.AspNetCore.App"));
    }
}
