using System;
using System.Collections.Generic;
using Workspace1C.Models;
using Workspace1C.Services.Monitoring;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты расчёта «светофора» (<see cref="DashboardStatusCalculator"/>): цвет базы
/// определяется худшей метрикой групп, учитываются пороги и активные алерты,
/// метрики уровня хоста применяются к базе на этом хосте.
/// </summary>
public sealed class DashboardStatusCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Compute_CriticalMetric_MarksBaseAndGroupCritical()
    {
        var infobases = new[] { new MonitoringInfobaseRef("UT", "УТ", "srv-app-01") };
        var samples = new[]
        {
            new MonitoringSample("ib.open", 1, Now, "UT"),
            new MonitoringSample("os.cpu.load", 95, Now, null, "srv-app-01") // метрика уровня хоста
        };
        var rules = new[]
        {
            new MonitoringRule("CPU", "os.cpu.load", MonitoringOperator.GreaterThan, 70, 90),
            new MonitoringRule("Доступность", "ib.open", MonitoringOperator.LessThan, null, 1)
        };

        var dashboard = DashboardStatusCalculator.Compute(infobases, samples, rules);

        var row = Assert.Single(dashboard.Rows);
        Assert.Equal(MonitoringSeverity.Critical, row.Worst);
        Assert.Equal(MonitoringSeverity.Critical, row.Groups[MonitoringMetricGroup.Performance].Severity);
        Assert.Equal(MonitoringSeverity.Ok, row.Groups[MonitoringMetricGroup.Availability].Severity);
        Assert.Equal(1, dashboard.CriticalCount);
    }

    [Fact]
    public void Compute_AllWithinThresholds_MarksOk()
    {
        var infobases = new[] { new MonitoringInfobaseRef("UT", "УТ", "srv-app-01") };
        var samples = new[]
        {
            new MonitoringSample("ib.open", 1, Now, "UT"),
            new MonitoringSample("os.cpu.load", 30, Now, null, "srv-app-01")
        };
        var rules = new[]
        {
            new MonitoringRule("CPU", "os.cpu.load", MonitoringOperator.GreaterThan, 70, 90),
            new MonitoringRule("Доступность", "ib.open", MonitoringOperator.LessThan, null, 1)
        };

        var dashboard = DashboardStatusCalculator.Compute(infobases, samples, rules);

        var row = Assert.Single(dashboard.Rows);
        Assert.Equal(MonitoringSeverity.Ok, row.Worst);
        Assert.Equal(1, dashboard.OkCount);
    }

    [Fact]
    public void Compute_ActiveAlert_RaisesGroupSeverity()
    {
        var infobases = new[] { new MonitoringInfobaseRef("UT", "УТ", "srv-app-01") };
        var samples = new[] { new MonitoringSample("ib.open", 1, Now, "UT") };
        var rules = new[] { new MonitoringRule("Доступность", "ib.open", MonitoringOperator.LessThan, null, 1) };
        var alerts = new[]
        {
            new MonitoringAlert
            {
                DedupKey = "Доступность:UT:",
                RuleName = "Доступность",
                MetricCode = "ib.open",
                InfobaseId = "UT",
                Severity = MonitoringSeverity.Critical,
                Status = MonitoringAlertStatus.Firing,
                FirstSeen = Now,
                LastSeen = Now
            }
        };

        var dashboard = DashboardStatusCalculator.Compute(infobases, samples, rules, alerts);

        var row = Assert.Single(dashboard.Rows);
        Assert.Equal(MonitoringSeverity.Critical, row.Worst);
        Assert.Equal(MonitoringSeverity.Critical, row.Groups[MonitoringMetricGroup.Availability].Severity);
    }

    [Fact]
    public void Compute_SortsCriticalFirst()
    {
        var infobases = new[]
        {
            new MonitoringInfobaseRef("A", "Альфа", "srv-1"),
            new MonitoringInfobaseRef("B", "Бета", "srv-1")
        };
        var samples = new[]
        {
            new MonitoringSample("ib.open", 1, Now, "A"),
            new MonitoringSample("ib.open", 0, Now, "B") // недоступна
        };
        var rules = new[] { new MonitoringRule("Доступность", "ib.open", MonitoringOperator.LessThan, null, 1) };

        var dashboard = DashboardStatusCalculator.Compute(infobases, samples, rules);

        Assert.Equal("B", dashboard.Rows[0].InfobaseId);
        Assert.Equal(1, dashboard.CriticalCount);
    }

    [Fact]
    public void Compute_EmptyInputs_ReturnsEmptyDashboard()
    {
        var dashboard = DashboardStatusCalculator.Compute(
            Array.Empty<MonitoringInfobaseRef>(),
            Array.Empty<MonitoringSample>(),
            Array.Empty<MonitoringRule>());

        Assert.Empty(dashboard.Rows);
        Assert.Equal(0, dashboard.CriticalCount + dashboard.WarningCount + dashboard.OkCount);
    }
}
