using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

public class SmartSearchAndPresetsTests
{
    [Theory]
    [InlineData("<e[ufknthtz", "Бухгалтерея")] // exact QWERTY -> ЙЦУКЕН mapping
    [InlineData("rflhs", "кадры")]
    [InlineData("ghjlr", "продк")]
    [InlineData("`[]';,.", "ёхъэжбю")]
    public void SwapEnToRu_ConvertsQwertyToCyrillic(string input, string expected)
    {
        Assert.Equal(expected, KeyboardLayoutConverter.SwapEnToRu(input));
    }

    [Theory]
    [InlineData("ашду", "file")]
    [InlineData("зкщв", "prod")]
    public void SwapRuToEn_ConvertsCyrillicToQwerty(string input, string expected)
    {
        Assert.Equal(expected, KeyboardLayoutConverter.SwapRuToEn(input));
    }

    [Fact]
    public void InfobaseSearch_MatchesWrongKeyboardLayout_InNameAndFieldQuery()
    {
        var ib = new Infobase
        {
            Name = "Бухгалтерия предприятия",
            Group = "Кадры и Финансы",
            Tags = { "prod" }
        };

        // Пользователь набрал «бух» в английской раскладке -> ",e["
        Assert.True(InfobaseSearch.Matches(ib, ",e[", _ => string.Empty));
        // Пользователь набрал «кадры» в английской раскладке -> "rflhs"
        Assert.True(InfobaseSearch.Matches(ib, "rflhs", _ => string.Empty));
        // Пользователь набрал «prod» в русской раскладке -> "зкщв"
        Assert.True(InfobaseSearch.Matches(ib, "зкщв", _ => string.Empty));
        // Поиск по конкретному полю с ошибочной раскладкой
        Assert.True(InfobaseSearch.Matches(ib, "Name=,e[", _ => string.Empty));
        // Несовпадающий запрос не проходит
        Assert.False(InfobaseSearch.Matches(ib, "qwertyuiop", _ => string.Empty));
    }

    [Fact]
    public void LaunchParameterPresets_Merge_AvoidsDuplicates()
    {
        var step1 = LaunchParameterPresets.Merge("", "/Debug -http -attach");
        Assert.Equal("/Debug -http -attach", step1);

        // Повторное применение того же пресета не дублирует ключи
        var step2 = LaunchParameterPresets.Merge(step1, "/Debug -http -attach");
        Assert.Equal("/Debug -http -attach", step2);

        // Добавление второго пресета добавляет только отсутствующие ключи
        var step3 = LaunchParameterPresets.Merge(step2, "/TestClient");
        Assert.Equal("/Debug -http -attach /TestClient", step3);
    }
}
