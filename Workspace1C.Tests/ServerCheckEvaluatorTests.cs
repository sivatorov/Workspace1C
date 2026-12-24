using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты чистого оценщика экспресс-проверки базы и сервера (пункт 2 бесплатной
/// редакции): статусы проверок платформы, служб, портов, свободного места, давности
/// копии и публикаций; итоговый (худший) статус; сопоставление версий платформы.
/// </summary>
public sealed class ServerCheckEvaluatorTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Local);

    private static ServerCheckItem Get(ServerCheckReport report, ServerCheckId id) =>
        report.Items.Single(i => i.Id == id);

    private static ServerCheckMeasurements Base() => new()
    {
        InfobaseName = "БП",
        NowLocal = Now,
        PlatformApplicable = true,
        InstalledPlatforms = new[] { "8.3.25.1394" },
        ServicesApplicable = true,
        ServicesRunning = 3,
        ServicesStopped = 0,
        PortsApplicable = false,
        FreeSpaceApplicable = false,
        HasBackup = true,
        LastBackupUtc = Now.AddDays(-1)
    };

    [Fact]
    public void Platform_ExpectedInstalled_Normal()
    {
        var report = ServerCheckEvaluator.Evaluate(
            Copy(Base(), expectedPlatform: "8.3.25.1394"), new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Normal, Get(report, ServerCheckId.Platform).Status);
    }

    [Fact]
    public void Platform_LineMatchesInstalled_Normal()
    {
        var report = ServerCheckEvaluator.Evaluate(
            Copy(Base(), expectedPlatform: "8.3"), new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Normal, Get(report, ServerCheckId.Platform).Status);
    }

    [Fact]
    public void Platform_ExpectedMissingOthersPresent_Attention()
    {
        var report = ServerCheckEvaluator.Evaluate(
            Copy(Base(), expectedPlatform: "8.2"), new ServerCheckOptions());
        var item = Get(report, ServerCheckId.Platform);
        Assert.Equal(ServerCheckStatus.Attention, item.Status);
        Assert.Contains("8.3.25.1394", item.Measured);
    }

    [Fact]
    public void Platform_NoneInstalled_Problem()
    {
        var report = ServerCheckEvaluator.Evaluate(
            Copy(Base(), expectedPlatform: "8.3", installed: Array.Empty<string>()), new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Problem, Get(report, ServerCheckId.Platform).Status);
    }

    [Fact]
    public void Platform_NoExpected_InstalledPresent_Normal()
    {
        var report = ServerCheckEvaluator.Evaluate(
            Copy(Base(), expectedPlatform: null), new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Normal, Get(report, ServerCheckId.Platform).Status);
    }

    [Fact]
    public void Services_AllRunning_Normal()
    {
        var report = ServerCheckEvaluator.Evaluate(Base(), new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Normal, Get(report, ServerCheckId.Services).Status);
    }

    [Fact]
    public void Services_SomeStopped_Attention()
    {
        var m = Copy(Base(), servicesRunning: 2, servicesStopped: 1);
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Attention, Get(report, ServerCheckId.Services).Status);
    }

    [Fact]
    public void Services_AllStopped_Problem()
    {
        var m = Copy(Base(), servicesRunning: 0, servicesStopped: 2);
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Problem, Get(report, ServerCheckId.Services).Status);
    }

    [Fact]
    public void Services_NoneFound_Attention()
    {
        var m = Copy(Base(), servicesRunning: 0, servicesStopped: 0);
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Attention, Get(report, ServerCheckId.Services).Status);
    }

    [Fact]
    public void Ports_AllReachable_Normal()
    {
        var m = Copy(Base(), portsApplicable: true, ports: new[] { (1540, true), (1541, true) });
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Normal, Get(report, ServerCheckId.Ports).Status);
    }

    [Fact]
    public void Ports_SomeReachable_Attention()
    {
        var m = Copy(Base(), portsApplicable: true, ports: new[] { (1540, true), (1541, false) });
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Attention, Get(report, ServerCheckId.Ports).Status);
    }

    [Fact]
    public void Ports_NoneReachable_Problem()
    {
        var m = Copy(Base(), portsApplicable: true, ports: new[] { (1540, false), (1541, false) });
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Problem, Get(report, ServerCheckId.Ports).Status);
    }

    [Fact]
    public void FreeSpace_BelowThreshold_Problem()
    {
        var m = Copy(Base(), freeSpaceApplicable: true, freeBytes: 5L * 1024 * 1024 * 1024);
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions { MinFreeSpaceGb = 10 });
        Assert.Equal(ServerCheckStatus.Problem, Get(report, ServerCheckId.FreeSpace).Status);
    }

    [Fact]
    public void FreeSpace_NearThreshold_Attention()
    {
        var m = Copy(Base(), freeSpaceApplicable: true, freeBytes: 12L * 1024 * 1024 * 1024);
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions { MinFreeSpaceGb = 10 });
        Assert.Equal(ServerCheckStatus.Attention, Get(report, ServerCheckId.FreeSpace).Status);
    }

    [Fact]
    public void FreeSpace_Plenty_Normal()
    {
        var m = Copy(Base(), freeSpaceApplicable: true, freeBytes: 100L * 1024 * 1024 * 1024);
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions { MinFreeSpaceGb = 10 });
        Assert.Equal(ServerCheckStatus.Normal, Get(report, ServerCheckId.FreeSpace).Status);
    }

    [Fact]
    public void Backup_NoBackup_Problem()
    {
        var m = Copy(Base(), hasBackup: false, lastBackupUtc: null);
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Problem, Get(report, ServerCheckId.Backup).Status);
    }

    [Fact]
    public void Backup_TooOld_Problem()
    {
        var m = Copy(Base(), hasBackup: true, lastBackupUtc: Now.AddDays(-30));
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions { MaxBackupAgeDays = 7 });
        Assert.Equal(ServerCheckStatus.Problem, Get(report, ServerCheckId.Backup).Status);
    }

    [Fact]
    public void Backup_AtLimit_Attention()
    {
        var m = Copy(Base(), hasBackup: true, lastBackupUtc: Now.AddDays(-7));
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions { MaxBackupAgeDays = 7 });
        Assert.Equal(ServerCheckStatus.Attention, Get(report, ServerCheckId.Backup).Status);
    }

    [Fact]
    public void Backup_Recent_Normal()
    {
        var m = Copy(Base(), hasBackup: true, lastBackupUtc: Now.AddDays(-1));
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions { MaxBackupAgeDays = 7 });
        Assert.Equal(ServerCheckStatus.Normal, Get(report, ServerCheckId.Backup).Status);
    }

    [Fact]
    public void Overall_IsWorstStatus()
    {
        var m = Copy(Base(), hasBackup: false, lastBackupUtc: null);
        var report = ServerCheckEvaluator.Evaluate(m, new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Problem, report.Overall);
    }

    [Fact]
    public void Overall_AllNormal_Normal()
    {
        var report = ServerCheckEvaluator.Evaluate(Base(), new ServerCheckOptions());
        Assert.Equal(ServerCheckStatus.Normal, report.Overall);
        Assert.Equal(6, report.Items.Count);
    }

    [Theory]
    [InlineData("8.3", "8.3.25.1394", true)]
    [InlineData("8.3.25.1394", "8.3.25.1394", true)]
    [InlineData("8.3.25", "8.3.25.1394", true)]
    [InlineData("8.2", "8.3.25.1394", false)]
    [InlineData("8.3.26", "8.3.25.1394", false)]
    [InlineData("", "8.3.25.1394", false)]
    public void MatchesPlatform_ComparesBySegments(string expected, string installed, bool expectedMatch) =>
        Assert.Equal(expectedMatch, ServerCheckEvaluator.MatchesPlatform(expected, installed));

    private static ServerCheckMeasurements Copy(
        ServerCheckMeasurements source,
        string? expectedPlatform = null,
        IReadOnlyList<string>? installed = null,
        int? servicesRunning = null,
        int? servicesStopped = null,
        bool? portsApplicable = null,
        IReadOnlyList<(int Port, bool Reachable)>? ports = null,
        bool? freeSpaceApplicable = null,
        long? freeBytes = null,
        bool? hasBackup = null,
        DateTime? lastBackupUtc = null) => new()
    {
        InfobaseName = source.InfobaseName,
        NowLocal = source.NowLocal,
        PlatformApplicable = source.PlatformApplicable,
        ExpectedPlatform = expectedPlatform,
        InstalledPlatforms = installed ?? source.InstalledPlatforms,
        ServicesApplicable = source.ServicesApplicable,
        ServicesRunning = servicesRunning ?? source.ServicesRunning,
        ServicesStopped = servicesStopped ?? source.ServicesStopped,
        PortsApplicable = portsApplicable ?? source.PortsApplicable,
        Ports = ports ?? source.Ports,
        FreeSpaceApplicable = freeSpaceApplicable ?? source.FreeSpaceApplicable,
        FreeBytes = freeBytes ?? source.FreeBytes,
        HasBackup = hasBackup ?? source.HasBackup,
        LastBackupUtc = lastBackupUtc ?? source.LastBackupUtc,
        WebUrl = source.WebUrl
    };
}
