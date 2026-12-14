using System.Linq;
using Workspace1C.Models;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

public class InfobaseSearchTests
{
    private static readonly Infobase Sample = new()
    {
        Id = "bd0da5ab-ab32-4b8f-b117-03874fbddc16",
        Name = "Склад",
        ConfigurationName = "Управление торговлей",
        ConfigurationVersion = "11.5.27.123"
    };

    [Theory]
    [InlineData("BD0DA5AB", true)]
    [InlineData("5.27", true)]
    [InlineData("ConfigurationName=торг ConfigurationVersion=5.27 склад", true)]
    [InlineData("ConfigurationName=торг ConfigurationVersion=5.28", false)]
    [InlineData("Name=торг", false)]
    [InlineData("заметка", true)]
    public void Filter(string query, bool expected) =>
        Assert.Equal(expected, InfobaseSearch.Matches(Sample, query, _ => "Заметка"));

    [Fact]
    public void CompletionPreservesTermsAndQuotesUniqueValues()
    {
        const string input = "склад ConfigurationName=";
        var option = Assert.Single(InfobaseSearch.Suggest(input, input.Length, new[] { Sample, Sample }));
        Assert.Equal(input + "\"Управление торговлей\"", option.Text);
        Assert.True(InfobaseSearch.Matches(Sample, option.Text, _ => ""));
    }
}
