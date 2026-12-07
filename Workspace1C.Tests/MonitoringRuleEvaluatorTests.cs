using System;
using Workspace1C.Models;
using Workspace1C.Services.Monitoring;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты оценки порогов правил мониторинга (<see cref="MonitoringRuleEvaluator"/>):
/// операторы сравнения, важность по порогам, удержание условия и «худшая» важность.
/// </summary>
public sealed class MonitoringRuleEvaluatorTests
{
    [Fact]
    public void Compare_AllOperators_BehaveAsExpected()
    {
        Assert.True(MonitoringRuleEvaluator.Compare(5, MonitoringOperator.GreaterThan, 3));
        Assert.False(MonitoringRuleEvaluator.Compare(3, MonitoringOperator.GreaterThan, 3));
        Assert.True(MonitoringRuleEvaluator.Compare(3, MonitoringOperator.GreaterOrEqual, 3));
        Assert.True(MonitoringRuleEvaluator.Compare(2, MonitoringOperator.LessThan, 3));
        Assert.True(MonitoringRuleEvaluator.Compare(3, MonitoringOperator.LessOrEqual, 3));
        Assert.True(MonitoringRuleEvaluator.Compare(3, MonitoringOperator.Equal, 3));
        Assert.True(MonitoringRuleEvaluator.Compare(3, MonitoringOperator.NotEqual, 4));
    }

    [Fact]
    public void Compare_NullThreshold_NeverFires()
        => Assert.False(MonitoringRuleEvaluator.Compare(100, MonitoringOperator.GreaterThan, null));

    [Fact]
    public void SeverityFor_GrowthMetric_UsesWarnAndCritical()
    {
        var rule = new MonitoringRule("CPU", "os.cpu.load", MonitoringOperator.GreaterThan, 70, 90);

        Assert.Equal(MonitoringSeverity.Ok, MonitoringRuleEvaluator.SeverityFor(50, rule));
        Assert.Equal(MonitoringSeverity.Warning, MonitoringRuleEvaluator.SeverityFor(75, rule));
        Assert.Equal(MonitoringSeverity.Critical, MonitoringRuleEvaluator.SeverityFor(95, rule));
    }

    [Fact]
    public void SeverityFor_DropMetric_TreatsLowerAsWorse()
    {
        // Свободное место: чем меньше, тем хуже.
        var rule = new MonitoringRule("Диск", "os.disk.free_pct", MonitoringOperator.LessThan, 20, 10);

        Assert.Equal(MonitoringSeverity.Ok, MonitoringRuleEvaluator.SeverityFor(50, rule));
        Assert.Equal(MonitoringSeverity.Warning, MonitoringRuleEvaluator.SeverityFor(15, rule));
        Assert.Equal(MonitoringSeverity.Critical, MonitoringRuleEvaluator.SeverityFor(5, rule));
    }

    [Fact]
    public void SeverityFor_NullValue_IsOk()
    {
        var rule = new MonitoringRule("X", "m", MonitoringOperator.GreaterThan, 1, 2);
        Assert.Equal(MonitoringSeverity.Ok, MonitoringRuleEvaluator.SeverityFor(null, rule));
    }

    [Fact]
    public void HeldCandidate_PicksLeastSevereValue()
    {
        Assert.Equal(3d, MonitoringRuleEvaluator.HeldCandidate(MonitoringOperator.GreaterThan, 3, 9, 5));
        Assert.Equal(9d, MonitoringRuleEvaluator.HeldCandidate(MonitoringOperator.LessThan, 3, 9, 5));
        Assert.Equal(5d, MonitoringRuleEvaluator.HeldCandidate(MonitoringOperator.Equal, 3, 9, 5));
    }

    [Fact]
    public void WorstSeverity_ReturnsMax()
    {
        Assert.Equal(MonitoringSeverity.Warning, MonitoringRuleEvaluator.WorstSeverity(
            new[] { MonitoringSeverity.Ok, MonitoringSeverity.Warning }));
        Assert.Equal(MonitoringSeverity.Critical, MonitoringRuleEvaluator.WorstSeverity(
            new[] { MonitoringSeverity.Warning, MonitoringSeverity.Critical }));
        Assert.Equal(MonitoringSeverity.Ok, MonitoringRuleEvaluator.WorstSeverity(Array.Empty<MonitoringSeverity>()));
    }
}
