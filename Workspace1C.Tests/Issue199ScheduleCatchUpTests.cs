using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Юнит-тесты «догоняющего выполнения» для задания с несколькими временами через запятую
/// (issue #199): <see cref="ScheduleCatchUpCalculator"/> должен увидеть пропуск по любому
/// из времён, но не выполнить одно время дважды.
/// </summary>
public sealed class Issue199ScheduleCatchUpTests
{
    private static ScheduledTask NewTask(string time = "02:00", params DayOfWeek[] days) => new()
    {
        Enabled = true,
        Time = time,
        DaysOfWeek = days.ToList(),
        Kind = ScheduledTaskKind.Backup
    };

    /// <summary>Превращает локальный момент в UTC-метку (инвариантно к часовому поясу машины).</summary>
    private static DateTime UtcOf(DateTime local) => local.ToUniversalTime();

    [Fact]
    public void MultiTime_LaterTimePassedAfterLastRun_Missed()
    {
        // Выполнялось в 08:30; к 14:00 наступило время 13:00 (ещё не выполнялось) — пропуск.
        var task = NewTask("08:00, 13:00, 18:30");
        task.LastRunUtc = UtcOf(new DateTime(2026, 9, 24, 8, 30, 0));
        var now = new DateTime(2026, 9, 24, 14, 0, 0);

        Assert.True(ScheduleCatchUpCalculator.IsMissed(task, now));
    }

    [Fact]
    public void MultiTime_MiddleTimeMissed_Missed()
    {
        // Утром (07:00) не выполнялось вовсе: время 08:00 уже прошло — пропуск.
        var task = NewTask("08:00, 13:00, 18:30");
        var now = new DateTime(2026, 9, 24, 9, 0, 0);

        Assert.True(ScheduleCatchUpCalculator.IsMissed(task, now));
    }

    [Fact]
    public void MultiTime_AllTimesBeforeLastRun_NotMissed()
    {
        // Выполнялось в 14:00 — все сегодняшние времена (08:00, 13:00) уже пройдены,
        // следующее (18:30) ещё не наступило: пропуска нет.
        var task = NewTask("08:00, 13:00, 18:30");
        task.LastRunUtc = UtcOf(new DateTime(2026, 9, 24, 14, 0, 0));
        var now = new DateTime(2026, 9, 24, 15, 0, 0);

        Assert.False(ScheduleCatchUpCalculator.IsMissed(task, now));
    }

    [Fact]
    public void MultiTime_WrongDayOfWeek_NotMissed()
    {
        // Только суббота; выполнялось в прошлую субботу после всех времён.
        var task = NewTask("08:00, 13:00, 18:30", DayOfWeek.Saturday);
        task.LastRunUtc = UtcOf(new DateTime(2026, 9, 19, 19, 0, 0));
        var now = new DateTime(2026, 9, 24, 10, 0, 0); // чт

        Assert.False(ScheduleCatchUpCalculator.IsMissed(task, now));
    }

    [Fact]
    public void MultiTime_AfterExecution_NotMissedTwice()
    {
        // После догоняющего выполнения MarkRun ставит метку «сейчас»: повторно не догоняем.
        var task = NewTask("08:00, 13:00, 18:30");
        var now = new DateTime(2026, 9, 24, 14, 0, 0);
        task.LastRunUtc = UtcOf(now);
        task.LastRunAt = now;

        Assert.False(ScheduleCatchUpCalculator.IsMissed(task, now));
    }

    [Fact]
    public void SingleTime_BackwardCompatible()
    {
        var task = NewTask("02:00");
        var now = new DateTime(2026, 9, 24, 10, 0, 0);

        Assert.True(ScheduleCatchUpCalculator.IsMissed(task, now));
    }

    [Fact]
    public void MultiTime_NullTask_NotMissed()
    {
        Assert.False(ScheduleCatchUpCalculator.IsMissed(null!, new DateTime(2026, 9, 24, 10, 0, 0)));
    }
}
