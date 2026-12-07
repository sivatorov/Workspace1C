using System;
using System.Collections.Generic;
using Workspace1C.Models;
using Workspace1C.Services.Monitoring;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты движка оповещений (<see cref="MonitoringAlertEngine"/>): срабатывание,
/// дедупликация, подавление повторов, закрытие инцидента и рост важности.
/// </summary>
public sealed class MonitoringAlertEngineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Evaluate_AboveThreshold_FiresOnce()
    {
        var engine = new MonitoringAlertEngine();
        var rule = new MonitoringRule("Блокировка", "db.lock.wait_sec",
            MonitoringOperator.GreaterThan, 10, 60, SilencePeriod: TimeSpan.FromMinutes(30));
        var samples = new[] { new MonitoringSample("db.lock.wait_sec", 90, Now, "UT") };

        var notifications = engine.Evaluate(samples, new[] { rule }, Now);

        var n = Assert.Single(notifications);
        Assert.False(n.Resolved);
        Assert.Equal(MonitoringSeverity.Critical, n.Severity);
        Assert.Single(engine.ActiveAlerts);
    }

    [Fact]
    public void Evaluate_RepeatedWhileSilenced_NoDuplicateNotification()
    {
        var engine = new MonitoringAlertEngine();
        var rule = new MonitoringRule("Блокировка", "db.lock.wait_sec",
            MonitoringOperator.GreaterThan, 10, 60, SilencePeriod: TimeSpan.FromMinutes(30));
        var samples = new[] { new MonitoringSample("db.lock.wait_sec", 90, Now, "UT") };

        engine.Evaluate(samples, new[] { rule }, Now);
        var second = engine.Evaluate(samples, new[] { rule }, Now.AddMinutes(1));

        Assert.Empty(second);
        Assert.Single(engine.ActiveAlerts);
    }

    [Fact]
    public void Evaluate_ReturnsToNormal_ResolvesAlert()
    {
        var engine = new MonitoringAlertEngine();
        var rule = new MonitoringRule("Блокировка", "db.lock.wait_sec",
            MonitoringOperator.GreaterThan, 10, 60, SilencePeriod: TimeSpan.FromMinutes(30));

        engine.Evaluate(new[] { new MonitoringSample("db.lock.wait_sec", 90, Now, "UT") },
            new[] { rule }, Now);

        var resolved = engine.Evaluate(
            new[] { new MonitoringSample("db.lock.wait_sec", 5, Now.AddMinutes(2), "UT") },
            new[] { rule }, Now.AddMinutes(2));

        var n = Assert.Single(resolved);
        Assert.True(n.Resolved);
        Assert.Empty(engine.ActiveAlerts);
    }

    [Fact]
    public void Evaluate_SeverityGrows_NotifiesAgain()
    {
        var engine = new MonitoringAlertEngine();
        // Без окна молчания, чтобы рост важности сразу давал уведомление.
        var rule = new MonitoringRule("CPU", "os.cpu.load", MonitoringOperator.GreaterThan, 70, 90);

        var first = engine.Evaluate(
            new[] { new MonitoringSample("os.cpu.load", 75, Now, null, "srv-1") },
            new[] { rule }, Now);
        Assert.Single(first);
        Assert.Equal(MonitoringSeverity.Warning, first[0].Severity);

        var second = engine.Evaluate(
            new[] { new MonitoringSample("os.cpu.load", 95, Now.AddMinutes(1), null, "srv-1") },
            new[] { rule }, Now.AddMinutes(1));

        var n = Assert.Single(second);
        Assert.Equal(MonitoringSeverity.Critical, n.Severity);
    }

    [Fact]
    public void Evaluate_ForDuration_RequiresConditionHeldWholeWindow()
    {
        var engine = new MonitoringAlertEngine();
        var rule = new MonitoringRule("CPU", "os.cpu.load", MonitoringOperator.GreaterThan, 70, 90,
            ForDuration: TimeSpan.FromMinutes(5));

        // В окне был «провал» до 60 — условие не удерживалось, алерта нет.
        var dip = engine.Evaluate(new[]
        {
            new MonitoringSample("os.cpu.load", 95, Now, null, "srv-1"),
            new MonitoringSample("os.cpu.load", 60, Now.AddMinutes(1), null, "srv-1"),
            new MonitoringSample("os.cpu.load", 80, Now.AddMinutes(2), null, "srv-1")
        }, new[] { rule }, Now.AddMinutes(2));
        Assert.Empty(dip);
        Assert.Empty(engine.ActiveAlerts);

        // Условие держится всё окно — срабатывает.
        var held = engine.Evaluate(new[]
        {
            new MonitoringSample("os.cpu.load", 95, Now.AddMinutes(10), null, "srv-1"),
            new MonitoringSample("os.cpu.load", 92, Now.AddMinutes(11), null, "srv-1")
        }, new[] { rule }, Now.AddMinutes(11));
        Assert.Single(held);
    }
}
