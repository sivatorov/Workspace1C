using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #185 «Видеоартефакты при отображении списка баз (2)»: артефакты появлялись
/// после нескольких нажатий «Свернуть в окно / Развернуть». Причина — серия
/// <c>SizeChanged</c>/<c>LocationChanged</c> во время анимации перехода многократно
/// переключала <c>WindowChrome.GlassFrameThickness</c> <c>-1 ↔ 0</c>, и DWM
/// пересоздавал acrylic (регрессия #170). Проверяется коалесценция обновлений,
/// запрет смены толщины во время перехода и принудительная перерисовка после него.
/// </summary>
public sealed class Issue185ListRepaintTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Workspace1C.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string ReadProjectFile(params string[] parts)
    {
        var path = Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray());
        Assert.True(File.Exists(path), $"Файл проекта не найден: {path}");
        return File.ReadAllText(path);
    }

    [Fact]
    public void Queue_CoalescesRepeatedRequests()
    {
        var queue = new GlassFrameUpdateQueue();

        Assert.True(queue.TryBeginUpdate());
        Assert.True(queue.IsPending);
        // Повторный запрос в том же проходе диспетчера схлопывается.
        Assert.False(queue.TryBeginUpdate());

        queue.CompleteUpdate();
        Assert.False(queue.IsPending);
        Assert.True(queue.TryBeginUpdate());
    }

    [Fact]
    public void Queue_BlocksGlassThicknessDuringTransition()
    {
        var queue = new GlassFrameUpdateQueue();
        Assert.True(queue.CanApplyGlassThickness);

        queue.BeginTransition();
        Assert.True(queue.IsTransitionActive);
        Assert.False(queue.CanApplyGlassThickness);

        // Завершение перехода сообщает, что нужен финальный проход.
        Assert.True(queue.EndTransition());
        Assert.False(queue.IsTransitionActive);
        Assert.True(queue.CanApplyGlassThickness);

        // Повторное завершение без начала перехода — false (финальный проход не нужен).
        Assert.False(queue.EndTransition());
    }

    [Fact]
    public void WpfMainWindow_UsesCoalescedUpdatesAndRefreshesComposition()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");

        Assert.Contains("GlassFrameUpdateQueue", source, StringComparison.Ordinal);
        Assert.Contains("RequestGlassFrameUpdate()", source, StringComparison.Ordinal);
        Assert.Contains("_glassFrameUpdates.BeginTransition()", source, StringComparison.Ordinal);
        Assert.Contains("_glassFrameUpdates.EndTransition()", source, StringComparison.Ordinal);
        Assert.Contains("RefreshWindowComposition()", source, StringComparison.Ordinal);
        Assert.Contains("ApplyGlassFrameForMaximize(_glassFrameUpdates.CanApplyGlassThickness)",
            source, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_FlushesDwmAndRedrawsWindow()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("DwmFlush", source, StringComparison.Ordinal);
        Assert.Contains("RedrawWindow", source, StringComparison.Ordinal);
        Assert.Contains("RefreshWindowComposition", source, StringComparison.Ordinal);
        Assert.Contains("RdwInvalidate", source, StringComparison.Ordinal);
        Assert.Contains("RequestGlassFrameUpdate(window)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaWindow_InvalidatesGlassAndUsesOpaqueBackgroundWhenMaximized()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");

        Assert.Contains("RefreshGlassBackgroundForState", source, StringComparison.Ordinal);
        Assert.Contains("IsOpaqueGlass", source, StringComparison.Ordinal);
        Assert.Contains("glass.InvalidateVisual()", source, StringComparison.Ordinal);
        Assert.Contains("InvalidateVisual()", source, StringComparison.Ordinal);
        Assert.Contains("WindowState == WindowState.Maximized", source, StringComparison.Ordinal);
    }
}
