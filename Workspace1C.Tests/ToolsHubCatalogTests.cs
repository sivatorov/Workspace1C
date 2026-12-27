using System.Linq;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

public class ToolsHubCatalogTests
{
    [Fact]
    public void GetScenarios_OnWindows_IncludesAllFourScenariosAndBothEditions()
    {
        var scenarios = ToolsHubCatalog.GetScenarios(isLinux: false);
        Assert.Equal(4, scenarios.Count);

        var items = scenarios.SelectMany(s => s.Items).ToList();
        Assert.Contains(items, i => !i.IsPro);
        Assert.Contains(items, i => i.IsPro);
        Assert.Contains(items, i => i.WindowsOnly);
    }

    [Fact]
    public void GetScenarios_OnLinux_HidesWindowsOnlyTools()
    {
        var scenarios = ToolsHubCatalog.GetScenarios(isLinux: true);
        var items = scenarios.SelectMany(s => s.Items).ToList();
        Assert.NotEmpty(items);
        Assert.DoesNotContain(items, i => i.WindowsOnly);
    }

    [Fact]
    public void GetScenarios_EditionFilter_SeparatesFreeAndPro()
    {
        var freeOnly = ToolsHubCatalog.GetScenarios(isLinux: false, editionFilter: ToolsHubCatalog.FilterFree)
            .SelectMany(s => s.Items).ToList();
        var proOnly = ToolsHubCatalog.GetScenarios(isLinux: false, editionFilter: ToolsHubCatalog.FilterPro)
            .SelectMany(s => s.Items).ToList();

        Assert.NotEmpty(freeOnly);
        Assert.NotEmpty(proOnly);
        Assert.All(freeOnly, i => Assert.False(i.IsPro));
        Assert.All(proOnly, i => Assert.True(i.IsPro));
    }

    [Fact]
    public void GetScenarios_Search_SupportsWrongKeyboardLayout()
    {
        // "gfhjkb" на английской раскладке = "пароли" на русской
        var items = ToolsHubCatalog.GetScenarios(isLinux: false, search: "gfhjkb")
            .SelectMany(s => s.Items).ToList();

        Assert.Contains(items, i => i.Id == "access-audit");
    }
}
