using System;
using System.IO;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #198 «Автозапуск приложения после загрузки ОС», опция «Сворачивать после запуска»:
/// чистая политика <see cref="StartupMinimizePolicy"/> решает, что делать с главным окном
/// при старте, а <see cref="StartupMinimizePlanner"/> — в каком порядке (issue #198 п.2).
/// Планировщик не зависит от WPF/Avalonia, поэтому покрыт юнит-тестами без запуска окон.
/// </summary>
public sealed class Issue198MinimizeOnStartupTests
{
    // ===================== Политика: что делать =====================

    [Fact]
    public void Decide_Disabled_DoesNothing()
    {
        // Настройка выключена — обычный показ окна, независимо от трея и блокировки.
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: false, trayAvailable: true, appLocked: false));
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: false, trayAvailable: false, appLocked: false));
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: false, trayAvailable: true, appLocked: true));
    }

    [Fact]
    public void Decide_Enabled_TrayAvailable_MinimizesToTray()
    {
        // Трей доступен — окно уходит в системный трей.
        Assert.Equal(StartupMinimizeAction.MinimizeToTray, StartupMinimizePolicy.Decide(
            minimizeOnStartup: true, trayAvailable: true, appLocked: false));
    }

    [Fact]
    public void Decide_Enabled_TrayUnavailable_MinimizesToTaskbar()
    {
        // Трей недоступен (или окно из него не вернуть) — сворачиваем в панель задач,
        // чтобы пользователь не остался с работающим, но невидимым процессом.
        Assert.Equal(StartupMinimizeAction.Minimize, StartupMinimizePolicy.Decide(
            minimizeOnStartup: true, trayAvailable: false, appLocked: false));
    }

    [Fact]
    public void Decide_AppLocked_DoesNothing_EvenWhenEnabled()
    {
        // Блокировка приложения (issue #294) важнее свёртывания: сначала пользователь
        // должен увидеть запрос пароля.
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: true, trayAvailable: true, appLocked: true));
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: true, trayAvailable: false, appLocked: true));
    }

    // ===================== Планировщик: в каком порядке (issue #198 п.2) =====================

    [Fact]
    public void Plan_Disabled_DoesNotApply_NoWait_NoOverlayReset()
    {
        // Выключенная опция не меняет поведение: ничего не делаем, первый кадр не ждём,
        // прозрачный оверлей не трогаем.
        var plan = StartupMinimizePlanner.Plan(
            minimizeOnStartup: false, trayAvailable: true, appLocked: false);

        Assert.Equal(StartupMinimizeAction.None, plan.Action);
        Assert.False(plan.ShouldApply);
        Assert.False(plan.WaitForFirstFrame);
        Assert.False(plan.ResetTransparencyOverlay);
    }

    [Fact]
    public void Plan_Enabled_TrayAvailable_WaitsForFirstFrame_AndResetsOverlay()
    {
        // Порядок: сначала показать окно/первый кадр (WaitForFirstFrame), затем свернуть;
        // перед уходом — снять прозрачный оверлей.
        var plan = StartupMinimizePlanner.Plan(
            minimizeOnStartup: true, trayAvailable: true, appLocked: false);

        Assert.Equal(StartupMinimizeAction.MinimizeToTray, plan.Action);
        Assert.True(plan.ShouldApply);
        Assert.True(plan.WaitForFirstFrame);
        Assert.True(plan.ResetTransparencyOverlay);
    }

    [Fact]
    public void Plan_Enabled_TrayUnavailable_MinimizesToTaskbar_AfterFirstFrame()
    {
        // Недоступность трея → сворачивание в панель задач, но всё так же после первого кадра
        // и со снятием прозрачного оверлея (окно не остаётся прозрачным прямоугольником).
        var plan = StartupMinimizePlanner.Plan(
            minimizeOnStartup: true, trayAvailable: false, appLocked: false);

        Assert.Equal(StartupMinimizeAction.Minimize, plan.Action);
        Assert.True(plan.ShouldApply);
        Assert.True(plan.WaitForFirstFrame);
        Assert.True(plan.ResetTransparencyOverlay);
    }

    [Fact]
    public void Plan_AppLocked_DoesNotApply_EvenWhenEnabled()
    {
        // Блокировка важнее: окно с запросом пароля не прячем — первый кадр не откладываем,
        // оверлей не снимаем (поведение прежнее — окно остаётся видимым).
        foreach (var trayAvailable in new[] { true, false })
        {
            var plan = StartupMinimizePlanner.Plan(
                minimizeOnStartup: true, trayAvailable: trayAvailable, appLocked: true);

            Assert.Equal(StartupMinimizeAction.None, plan.Action);
            Assert.False(plan.ShouldApply);
            Assert.False(plan.WaitForFirstFrame);
            Assert.False(plan.ResetTransparencyOverlay);
        }
    }

    // ===================== Проводка: WPF и Avalonia =====================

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

    [Fact]
    public void Wpf_MainWindow_AppliesStartupMinimizeAfterFirstFrame_AndResetsOverlay()
    {
        var tray = ReadProjectFile("Workspace1C", "Views", "MainWindow.Tray.cs");

        // Планировщик — единая точка «что делать и в каком порядке».
        Assert.Contains("StartupMinimizePlanner.Plan", tray, StringComparison.Ordinal);
        // Ожидание первого кадра: ContentRendered + отложенный проход диспетчера.
        Assert.Contains("ContentRendered", tray, StringComparison.Ordinal);
        Assert.Contains("DispatcherPriority", tray, StringComparison.Ordinal);
        // Снятие прозрачного оверлея перед уходом в трей/панель задач.
        Assert.Contains("ResetStartupTransparencyOverlay", tray, StringComparison.Ordinal);
        // Явное сворачивание в панель задач (трей недоступен).
        Assert.Contains("WindowState.Minimized", tray, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_MainWindow_AppliesStartupMinimizeAfterFirstFrame_AndResetsOverlay()
    {
        var tray = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Tray.cs");

        Assert.Contains("StartupMinimizePlanner.Plan", tray, StringComparison.Ordinal);
        // Ожидание первого кадра: отложенный проход диспетчера ниже Render.
        Assert.Contains("Dispatcher.UIThread.Post", tray, StringComparison.Ordinal);
        Assert.Contains("DispatcherPriority.Background", tray, StringComparison.Ordinal);
        // Снятие прозрачного оверлея перед уходом в трей/панель задач.
        Assert.Contains("ResetStartupTransparencyOverlay", tray, StringComparison.Ordinal);
        // Явное сворачивание в панель задач (трей недоступен).
        Assert.Contains("WindowState.Minimized", tray, StringComparison.Ordinal);
    }

    [Fact]
    public void Planner_IsSingleSourceOfOrdering_ForBothPlatforms()
    {
        // Обе оболочки используют чистый планировщик, а не решают порядок каждая по-своему.
        var planner = ReadProjectFile("Workspace1C", "Services", "StartupMinimizePlanner.cs");
        Assert.Contains("StartupMinimizePolicy.Decide", planner, StringComparison.Ordinal);
        Assert.Contains("WaitForFirstFrame", planner, StringComparison.Ordinal);
        Assert.Contains("ResetTransparencyOverlay", planner, StringComparison.Ordinal);
    }
}
