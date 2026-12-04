using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Юнит-тесты парсера/нормализатора списка времён расписания (issue #199):
/// «08:00, 13:00, 18:30». Чистая логика <see cref="ScheduleTimeList"/> — единая точка
/// разбора, валидации и форматирования для планировщика и UI.
/// </summary>
public sealed class Issue199ScheduleParserTests
{
    [Fact]
    public void Parse_MultipleTimes_ReturnsAll()
    {
        var times = ScheduleTimeList.Parse("08:00, 13:00, 18:30");

        Assert.Equal(new[] { "08:00", "13:00", "18:30" }, times.Select(t => t.ToString(@"hh\:mm")));
    }

    [Fact]
    public void Parse_SingleValue_BackwardCompatible()
    {
        var times = ScheduleTimeList.Parse("14:30");

        Assert.Single(times);
        Assert.Equal(new TimeSpan(14, 30, 0), times[0]);
    }

    [Fact]
    public void Parse_HourWithoutLeadingZero()
    {
        // «H:mm» допускается наравне с «HH:mm» (поле свободного ввода).
        var times = ScheduleTimeList.Parse("8:00, 9:15");

        Assert.Equal(new[] { "08:00", "09:15" }, times.Select(t => t.ToString(@"hh\:mm")));
    }

    [Fact]
    public void Parse_SpacesAndSemicolonsAroundValues()
    {
        var times = ScheduleTimeList.Parse("  08:00 ;13:00 , 18:30 ");

        Assert.Equal(3, times.Count);
        Assert.Equal(new TimeSpan(8, 0, 0), times[0]);
        Assert.Equal(new TimeSpan(18, 30, 0), times[2]);
    }

    [Fact]
    public void Parse_DropsInvalidTokens()
    {
        // Невалидные значения отбрасываются, валидные сохраняются (устойчивость планировщика).
        var times = ScheduleTimeList.Parse("08:00, abc, 25:00, 13:00, 9");

        Assert.Equal(new[] { "08:00", "13:00" }, times.Select(t => t.ToString(@"hh\:mm")));
    }

    [Fact]
    public void Parse_DropsDuplicates()
    {
        var times = ScheduleTimeList.Parse("08:00, 08:00, 13:00");

        Assert.Equal(new[] { "08:00", "13:00" }, times.Select(t => t.ToString(@"hh\:mm")));
    }

    [Fact]
    public void Parse_SortsAscending()
    {
        var times = ScheduleTimeList.Parse("18:30, 08:00, 13:00");

        Assert.Equal(new[] { "08:00", "13:00", "18:30" }, times.Select(t => t.ToString(@"hh\:mm")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-time")]
    public void Parse_EmptyOrInvalid_ReturnsEmpty(string? raw)
    {
        Assert.Empty(ScheduleTimeList.Parse(raw));
    }

    [Fact]
    public void TryParse_TrueWhenAnyValid()
    {
        Assert.True(ScheduleTimeList.TryParse("08:00, 13:00", out var times));
        Assert.Equal(2, times.Count);
    }

    [Fact]
    public void TryParse_FalseWhenNoValid()
    {
        Assert.False(ScheduleTimeList.TryParse("abc, 25:00", out var times));
        Assert.Empty(times);
    }

    [Theory]
    [InlineData("08:00", true)]
    [InlineData("8:00", true)]
    [InlineData("08:00, 13:00, 18:30", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("08:00, abc", false)]
    [InlineData("24:00", false)]
    [InlineData("25:00", false)]
    [InlineData("9", false)]
    public void IsValid_StrictCheck(string raw, bool expected)
    {
        Assert.Equal(expected, ScheduleTimeList.IsValid(raw));
    }

    [Fact]
    public void Normalize_CanonicalFormat()
    {
        Assert.Equal("08:00, 13:00, 18:30", ScheduleTimeList.Normalize("8:00,18:30, 13:00"));
    }

    [Fact]
    public void Normalize_EmptyForInvalid()
    {
        Assert.Equal(string.Empty, ScheduleTimeList.Normalize("abc"));
    }

    [Fact]
    public void TryParseToken_RangeChecks()
    {
        Assert.True(ScheduleTimeList.TryParseToken("00:00", out var midnight));
        Assert.Equal(TimeSpan.Zero, midnight);

        Assert.True(ScheduleTimeList.TryParseToken("23:59", out var end));
        Assert.Equal(new TimeSpan(23, 59, 0), end);

        Assert.False(ScheduleTimeList.TryParseToken("24:00", out _));
        Assert.False(ScheduleTimeList.TryParseToken("25:00", out _));
        Assert.False(ScheduleTimeList.TryParseToken("", out _));
    }
}
