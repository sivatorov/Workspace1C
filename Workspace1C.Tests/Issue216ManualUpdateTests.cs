using System;
using System.IO;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #216 (216.1): ручное применение обновления НЕ сворачивает окно в трей. Решение о
/// свёртывании при перезапуске принимается по ТРИГГЕРУ обновления
/// (<see cref="UpdateInstallTrigger"/>), а не по контексту запуска процесса:
/// <c>minimizeOnRelaunch = trigger == Automatic && RequestsStartupMinimize</c>.
/// Проверяется чистая политика <see cref="StartupLaunchContext.RelaunchArgumentFor"/> и
/// проводка обеих оболочек (автопуть → Automatic, ручные точки → Manual).
/// </summary>
public sealed class Issue216ManualUpdateTests
{
    // ===================== Чистая политика =====================

    [Fact]
    public void RelaunchArgumentFor_Manual_NeverCarriesMinimizeFlag()
    {
        try
        {
            StartupLaunchContext.Initialize(new[] { StartupLaunchContext.MinimizeFlag });
            Assert.True(StartupLaunchContext.RequestsStartupMinimize);

            // Ручное применение окно не прячет — ключ не передаётся даже при автозапуске.
            Assert.Null(StartupLaunchContext.RelaunchArgumentFor(UpdateInstallTrigger.Manual));
        }
        finally
        {
            StartupLaunchContext.Reset();
        }
    }

    [Fact]
    public void RelaunchArgumentFor_Automatic_CarriesFlagOnlyWhenStartupMinimized()
    {
        try
        {
            StartupLaunchContext.Initialize(new[] { StartupLaunchContext.MinimizeFlag });
            Assert.Equal(StartupLaunchContext.MinimizeFlag,
                StartupLaunchContext.RelaunchArgumentFor(UpdateInstallTrigger.Automatic));

            StartupLaunchContext.Reset();
            StartupLaunchContext.Initialize(new[] { "--run", "МояБаза" });
            Assert.False(StartupLaunchContext.RequestsStartupMinimize);
            Assert.Null(StartupLaunchContext.RelaunchArgumentFor(UpdateInstallTrigger.Automatic));
        }
        finally
        {
            StartupLaunchContext.Reset();
        }
    }

    [Fact]
    public void RelaunchArgument_LegacyProperty_EqualsAutomatic()
    {
        try
        {
            StartupLaunchContext.Initialize(new[] { StartupLaunchContext.MinimizeFlag });
            Assert.Equal(
                StartupLaunchContext.RelaunchArgumentFor(UpdateInstallTrigger.Automatic),
                StartupLaunchContext.RelaunchArgument);

            StartupLaunchContext.Reset();
            StartupLaunchContext.Initialize(new[] { "--run", "МояБаза" });
            Assert.Null(StartupLaunchContext.RelaunchArgument);
        }
        finally
        {
            StartupLaunchContext.Reset();
        }
    }

    [Fact]
    public void MinimizeFlag_StillNotACliCommand()
    {
        // Ключ сворачивания — аддитивный, не CLI-команда (issue #216, регресс).
        Assert.Null(CliArgs.Parse(new[] { StartupLaunchContext.MinimizeFlag }));
        Assert.Null(CliArgs.Parse(new[] { "--minimized" }));
        Assert.Null(CliArgs.Parse(new[] { "--tray" }));
    }

    // ===================== Проводка обеих оболочек =====================

    [Fact]
    public void WpfUpdateService_UsesTriggerPolicy()
    {
        var source = ReadProjectFile("Workspace1C", "Services", "UpdateService.cs");

        // Решение о сворачивании — чистая политика с триггером.
        Assert.Contains("StartupLaunchContext.RelaunchArgumentFor(trigger)", source, StringComparison.Ordinal);
        // Автопуть — Automatic; ручные точки (ApplyReadyInstall, «Перезапустить сейчас») — Manual.
        Assert.Contains("ApplyRestartNow(targetExe, newExe, UpdateInstallTrigger.Automatic)", source, StringComparison.Ordinal);
        Assert.Contains("ApplyRestartNow(targetExe, newExe, UpdateInstallTrigger.Manual)", source, StringComparison.Ordinal);
        // Триггер проброшен в построитель скрипта.
        Assert.Contains("CreateUpdaterScript(targetExe, newExe, Environment.ProcessId, restart: true, trigger)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaUpdateService_UsesTriggerPolicy()
    {
        var source = ReadProjectFile("Workspace1C", "Services", "UpdateService.Avalonia.cs");

        Assert.Contains("StartupLaunchContext.RelaunchArgumentFor(trigger)", source, StringComparison.Ordinal);
        Assert.Contains("ApplyRestartNow(target, newBinary, UpdateInstallTrigger.Automatic)", source, StringComparison.Ordinal);
        Assert.Contains("ApplyRestartNow(target, newBinary, UpdateInstallTrigger.Manual)", source, StringComparison.Ordinal);
        Assert.Contains("ApplyRestartNow(target, readyBinary, UpdateInstallTrigger.Manual)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void UpdateAvailableWindow_ManualRestart_UsesManualTrigger()
    {
        var source = ReadProjectFile("Workspace1C", "Services", "UpdateAvailableWindow.xaml.cs");

        Assert.Contains("ApplyRestartNow(_targetExe, _newExe, UpdateInstallTrigger.Manual)", source, StringComparison.Ordinal);
        Assert.Contains("ApplyAfterClose(_targetExe, _newExe, UpdateInstallTrigger.Manual)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void StartupLaunchContext_DefinesTriggerEnum()
    {
        var source = ReadProjectFile("Workspace1C", "Services", "StartupLaunchContext.cs");

        Assert.Contains("enum UpdateInstallTrigger", source, StringComparison.Ordinal);
        Assert.Contains("Automatic", source, StringComparison.Ordinal);
        Assert.Contains("Manual", source, StringComparison.Ordinal);
        Assert.Contains("public static string? RelaunchArgumentFor(UpdateInstallTrigger trigger)", source, StringComparison.Ordinal);
    }

    // ===================== Помощники =====================

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Workspace1C", "Views")) &&
                Directory.Exists(Path.Combine(dir.FullName, "Workspace1C.Tests")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Корень репозитория не найден из тестового каталога.");
    }

    private static string ReadProjectFile(params string[] parts)
    {
        var relativePath = Path.Combine(parts);
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }
}
