using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Юнит-тесты расчёта следующего запуска задания с несколькими временами через запятую
/// (issue #199): <see cref="ScheduleCalculator"/> должен срабатывать в КАЖДОЕ из времён
/// и учитывать взаимодействие с повтором и днями недели.
/// </summary>
public sealed class Issue199ScheduleMultiTimeTests
{
    private static ScheduledTask NewTask(string time = "02:00", params DayOfWeek[] days) => new()
    {
        Enabled = true,
        Time = time,
        DaysOfWeek = days.ToList()
    };

    [Fact]
    public void MultiTime_BeforeFirst_ReturnsFirstToday()
    {
        var task = NewTask("08:00, 13:00, 18:30");
        var from = new DateTime(2026, 9, 24, 7, 0, 0); // чт, до первого времени

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(new DateTime(2026, 9, 24, 8, 0, 0), next);
    }

    [Fact]
    public void MultiTime_Between_ReturnsNextToday()
    {
        var task = NewTask("08:00, 13:00, 18:30");
        var from = new DateTime(2026, 9, 24, 10, 0, 0); // между 08:00 и 13:00

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(new DateTime(2026, 9, 24, 13, 0, 0), next);
    }

    [Fact]
    public void MultiTime_AfterLast_ReturnsFirstTomorrow()
    {
        var task = NewTask("08:00, 13:00, 18:30");
        var from = new DateTime(2026, 9, 24, 19, 0, 0); // после последнего времени

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(new DateTime(2026, 9, 25, 8, 0, 0), next);
    }

    [Fact]
    public void MultiTime_ExactlyAt_ReturnsThatTime()
    {
        var task = NewTask("08:00, 13:00, 18:30");
        var from = new DateTime(2026, 9, 24, 13, 0, 0);

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(from, next);
    }

    [Fact]
    public void MultiTime_SkipsWrongDays()
    {
        // 2026-09-24 — четверг; задание только на понедельник с несколькими временами.
        var task = NewTask("08:00, 18:00", DayOfWeek.Monday);
        var from = new DateTime(2026, 9, 24, 12, 0, 0);

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(new DateTime(2026, 9, 28, 8, 0, 0), next);
    }

    [Fact]
    public void SingleTime_BackwardCompatible()
    {
        var task = NewTask("14:30");
        var from = new DateTime(2026, 9, 24, 16, 0, 0);

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(new DateTime(2026, 9, 25, 14, 30, 0), next);
    }

    [Fact]
    public void InvalidTime_FallsBackToMidnight()
    {
        var task = NewTask("not-a-time");
        var from = new DateTime(2026, 9, 24, 10, 0, 0);

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(new DateTime(2026, 9, 25, 0, 0, 0), next);
    }

    // ======================= Повтор с интервалом + список времён =======================

    [Fact]
    public void Repeat_MultiTime_BeforeFirstBase_ReturnsFirstBase()
    {
        // Базы 02:00 и 14:00, повтор каждый час. До первой базы — ближайшая база 02:00.
        var task = NewTask("02:00, 14:00");
        task.RepeatEnabled = true;
        task.RepeatIntervalValue = 1;
        task.RepeatIntervalUnit = ScheduledTaskRepeatUnit.Hours;
        var from = new DateTime(2026, 9, 24, 1, 30, 0);

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(new DateTime(2026, 9, 24, 2, 0, 0), next);
    }

    [Fact]
    public void Repeat_MultiTime_PicksNearestSeriesStep()
    {
        // Базы 02:00 и 14:00, повтор каждый час. Между 03:00 и 04:00 — ближайший шаг 04:00
        // (серия от базы 02:00); до базы 14:00 ещё далеко.
        var task = NewTask("02:00, 14:00");
        task.RepeatEnabled = true;
        task.RepeatIntervalValue = 1;
        task.RepeatIntervalUnit = ScheduledTaskRepeatUnit.Hours;
        var from = new DateTime(2026, 9, 24, 3, 15, 0);

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(new DateTime(2026, 9, 24, 4, 0, 0), next);
    }

    [Fact]
    public void Repeat_MultiTime_SecondBaseCloserThanFirstSeries()
    {
        // Базы 02:00 и 14:00, повтор каждые 12 часов. В 13:30 ближайшее — база 14:00,
        // а не следующий шаг серии от 02:00 (14:00 тоже, но проверяем выбор по минимуму).
        var task = NewTask("02:00, 14:00");
        task.RepeatEnabled = true;
        task.RepeatIntervalValue = 12;
        task.RepeatIntervalUnit = ScheduledTaskRepeatUnit.Hours;
        var from = new DateTime(2026, 9, 24, 13, 30, 0);

        var next = ScheduleCalculator.ComputeNextRun(task, from);

        Assert.Equal(new DateTime(2026, 9, 24, 14, 0, 0), next);
    }
}
