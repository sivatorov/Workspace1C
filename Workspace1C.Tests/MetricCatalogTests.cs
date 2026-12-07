using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services.Monitoring;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты справочника метрик (<see cref="MetricCatalog"/>): группы, названия,
/// направление ухудшения и состав групп.
/// </summary>
public sealed class MetricCatalogTests
{
    [Theory]
    [InlineData("db.lock.wait_sec", MonitoringMetricGroup.Locks)]
    [InlineData("os.cpu.load", MonitoringMetricGroup.Performance)]
    [InlineData("jobs.errors", MonitoringMetricGroup.Jobs)]
    [InlineData("ib.open", MonitoringMetricGroup.Availability)]
    [InlineData("db.backup.age_h", MonitoringMetricGroup.Database)]
    [InlineData("exchange.delay_min", MonitoringMetricGroup.Integrations)]
    public void GroupOf_KnownMetric_ReturnsExpectedGroup(string code, MonitoringMetricGroup expected)
        => Assert.Equal(expected, MetricCatalog.GroupOf(code));

    [Fact]
    public void GroupOf_UnknownMetric_ReturnsOther()
        => Assert.Equal(MonitoringMetricGroup.Other, MetricCatalog.GroupOf("some.unknown"));

    [Fact]
    public void TitleOf_KnownMetric_ReturnsRussianTitle()
        => Assert.Equal("База открыта", MetricCatalog.TitleOf("ib.open"));

    [Fact]
    public void TitleOf_UnknownMetric_ReturnsCode()
        => Assert.Equal("x.y", MetricCatalog.TitleOf("x.y"));

    [Fact]
    public void HigherIsWorse_ReflectsDirection()
    {
        Assert.True(MetricCatalog.HigherIsWorse("os.cpu.load"));
        Assert.False(MetricCatalog.HigherIsWorse("os.disk.free_pct"));
        Assert.False(MetricCatalog.HigherIsWorse("ib.open"));
    }

    [Fact]
    public void VisibleGroups_ExcludeOther_AndAreOrdered()
    {
        Assert.DoesNotContain(MonitoringMetricGroup.Other, MetricCatalog.VisibleGroups);
        Assert.Equal(MonitoringMetricGroup.Availability, MetricCatalog.VisibleGroups.First());
    }

    [Fact]
    public void MetricsInGroup_ReturnsOnlyThatGroup()
    {
        var locks = MetricCatalog.MetricsInGroup(MonitoringMetricGroup.Locks);
        Assert.Contains("db.lock.wait_sec", locks);
        Assert.All(locks, m => Assert.Equal(MonitoringMetricGroup.Locks, MetricCatalog.GroupOf(m)));
    }
}
