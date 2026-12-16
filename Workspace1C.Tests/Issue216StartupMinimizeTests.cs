using System;
using System.IO;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #216 «Запуск и перезапуск»: свёртывание при старте управляется ключом командной
/// строки (автозапуск ОС или ярлык с ключом), а не настройкой, поэтому ручной запуск и
/// ручное обновление окно не прячут. Проверяется проводка обеих оболочек и чистые точки.
/// </summary>
public sealed class Issue216StartupMinimizeTests
{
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

    // ===================== Ключ не перехватывается CLI =====================

    [Fact]
    public void CliArgs_MinimizeFlag_IsNotACliCommand()
    {
        // Обычный GUI-запуск: неизвестный ключ не превращается в CLI-команду.
        Assert.Null(CliArgs.Parse(new[] { "--startup-minimized" }));
        Assert.Null(CliArgs.Parse(new[] { "--minimized" }));
        Assert.Null(CliArgs.Parse(new[] { "--tray" }));
    }

    [Fact]
    public void CliArgs_MinimizeFlagWithRun_StillRunsBase()
    {
        var parsed = CliArgs.Parse(new[] { "--startup-minimized", "--run", "МояБаза" });
        Assert.NotNull(parsed);
        Assert.Equal(CliCommandKind.Run, parsed!.Kind);
        Assert.Equal("МояБаза", parsed.Target);
    }

    // ===================== Точка старта обеих оболочек =====================

    [Fact]
    public void Program_InitializesStartupContext_BothShells()
    {
        var program = ReadProjectFile("Workspace1C", "Program.cs");
        Assert.Contains("StartupLaunchContext.Initialize(args)", program, StringComparison.Ordinal);
    }

    // ===================== Автозапуск с ключом =====================

    [Fact]
    public void AutoStartService_RegistersMinimizeFlag()
    {
        var iface = ReadProjectFile("Workspace1C", "Services", "IAutoStartService.cs");
        Assert.Contains("void Enable(bool startMinimized", iface, StringComparison.Ordinal);

        var windows = ReadProjectFile("Workspace1C", "Services", "AutoStartService.cs");
        Assert.Contains("AutoStartCommandLine.BuildWindows", windows, StringComparison.Ordinal);

        var linux = ReadProjectFile("Workspace1C", "Services", "AutoStartService.Avalonia.cs");
        Assert.Contains("AutoStartCommandLine.BuildDesktop", linux, StringComparison.Ordinal);
    }

    [Fact]
    public void ViewModels_PassFlag_AndReconcileOnChange()
    {
        foreach (var path in new[]
                 {
                     new[] { "Workspace1C", "ViewModels", "MainViewModel.AutoStart.cs" },
                     new[] { "Workspace1C", "ViewModels", "MainViewModel.Avalonia.AutoStart.cs" },
                 })
        {
            var code = ReadProjectFile(path);
            Assert.Contains("service.Enable(MinimizeOnStartup)", code, StringComparison.Ordinal);
            Assert.Contains("ReconcileAutoStartEntry", code, StringComparison.Ordinal);
        }
    }

    // ===================== Свёртывание по флагу =====================

    [Fact]
    public void TrayShells_DecideMinimizeByLaunchFlag()
    {
        var wpf = ReadProjectFile("Workspace1C", "Views", "MainWindow.Tray.cs");
        Assert.Contains("StartupLaunchContext.RequestsStartupMinimize", wpf, StringComparison.Ordinal);

        var avalonia = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Tray.cs");
        Assert.Contains("StartupLaunchContext.RequestsStartupMinimize", avalonia, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindowLoaded_ReconcilesAutoStartEntry()
    {
        var wpf = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("ReconcileAutoStartEntry", wpf, StringComparison.Ordinal);

        var avalonia = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Events.cs");
        Assert.Contains("ReconcileAutoStartEntry", avalonia, StringComparison.Ordinal);
    }

    // ===================== Перезапуск после обновления =====================

    [Fact]
    public void UpdateRelaunch_PassesFlagOnlyWhenRequested()
    {
        var withFlag = UpdateRestartScriptBuilder.Build(
            "/opt/app/Workspace1C", "/tmp/new", 1234, restart: true,
            "/tmp/updater.log", "/tmp/restart.log", relaunchArgs: StartupLaunchContext.MinimizeFlag);
        Assert.Contains(StartupLaunchContext.MinimizeFlag, withFlag, StringComparison.Ordinal);

        var withoutFlag = UpdateRestartScriptBuilder.Build(
            "/opt/app/Workspace1C", "/tmp/new", 1234, restart: true,
            "/tmp/updater.log", "/tmp/restart.log");
        Assert.DoesNotContain(StartupLaunchContext.MinimizeFlag, withoutFlag, StringComparison.Ordinal);
    }

    [Fact]
    public void UpdateServices_UseRelaunchArgument()
    {
        var windows = ReadProjectFile("Workspace1C", "Services", "UpdateService.cs");
        Assert.Contains("StartupLaunchContext.RelaunchArgument", windows, StringComparison.Ordinal);

        var linux = ReadProjectFile("Workspace1C", "Services", "UpdateService.Avalonia.cs");
        Assert.Contains("StartupLaunchContext.RelaunchArgument", linux, StringComparison.Ordinal);
    }
}
