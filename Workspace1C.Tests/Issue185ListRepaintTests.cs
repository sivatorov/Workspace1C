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

    // ===================== Issue #185 (T5, 1.0.1.138): системная рамка =====================

    [Fact]
    public void Policy_SystemFrame_DisablesAcrylicAndUsesOpaqueBackground()
    {
        // Системная рамка: WindowChrome снят — acrylic/mica не включаем, коалесценция
        // стеклянной рамки не нужна, фон окна и списка непрозрачный.
        Assert.False(SystemTitleBarCompositionPolicy.UseAcrylicBackdrop(systemFrame: true));
        Assert.False(SystemTitleBarCompositionPolicy.UseGlassFrameCoalescing(systemFrame: true));
        Assert.True(SystemTitleBarCompositionPolicy.RequiresOpaqueWindowBackground(systemFrame: true));

        // Ровно одна инвалидация после перехода состояния, а не на каждом событии.
        Assert.True(SystemTitleBarCompositionPolicy.ShouldForceCompositionRefresh(
            systemFrame: true, stateChanged: true));
        Assert.False(SystemTitleBarCompositionPolicy.ShouldForceCompositionRefresh(
            systemFrame: true, stateChanged: false));
    }

    [Fact]
    public void Policy_CustomFrame_KeepsAcrylicAndCoalescing()
    {
        // Собственная шапка: поведение #170/#185 не меняется — acrylic включён,
        // обновления толщины стеклянной рамки коалесцируются.
        Assert.True(SystemTitleBarCompositionPolicy.UseAcrylicBackdrop(systemFrame: false));
        Assert.True(SystemTitleBarCompositionPolicy.UseGlassFrameCoalescing(systemFrame: false));
        Assert.False(SystemTitleBarCompositionPolicy.RequiresOpaqueWindowBackground(systemFrame: false));
        Assert.False(SystemTitleBarCompositionPolicy.ShouldForceCompositionRefresh(
            systemFrame: false, stateChanged: true));
    }

    [Fact]
    public void WpfSourceInitialized_SkipsBackdropForSystemFrame()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var body = ExtractMethod(source, "private void OnWindowSourceInitialized");

        // Issue #195/#206 (1.0.2.3): режим окна применяется из ЕДИНОЙ точки
        // ApplyBackdropMode (вместо разрозненных ApplySystemBackdrop/ApplyCornerPreference).
        var call = body.IndexOf("WindowChromeHelper.ApplyBackdropMode(this)", StringComparison.Ordinal);
        Assert.True(call >= 0,
            "OnWindowSourceInitialized не вызывает WindowChromeHelper.ApplyBackdropMode.");

        // Гейт системной рамки (#185) — внутри помощника: при системной рамке acrylic
        // не включается (no-op), фон остаётся непрозрачным (ApplyGlassBackground).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("SystemTitleBarCompositionPolicy.UseAcrylicBackdrop(UseSystemTitleBar)",
            helper, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfStateChanged_SystemFrame_SkipsGlassFrameUpdate()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var body = ExtractMethod(source, "private void OnWindowStateChanged");

        var guard = body.IndexOf("if (_usesSystemTitleBar)", StringComparison.Ordinal);
        var request = body.IndexOf("RequestGlassFrameUpdate()", StringComparison.Ordinal);
        Assert.True(guard >= 0, "OnWindowStateChanged не гейтит системную рамку.");
        Assert.True(request > guard,
            "В системном режиме RequestGlassFrameUpdate не должен вызываться до гейта.");
        Assert.DoesNotContain("_glassFrameUpdates.BeginTransition()", body[..guard],
            StringComparison.Ordinal);
        Assert.Contains("ScheduleSystemFrameRepaint()", body, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfSystemFrame_RepaintsListExactlyOnceAfterTransition()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var body = ExtractMethod(source, "private void ScheduleSystemFrameRepaint");

        Assert.Contains("ShouldForceCompositionRefresh", body, StringComparison.Ordinal);
        // Ровно одна инвалидация списка и один DwmFlush; RedrawWindow не вызывается.
        Assert.Equal(1, CountOccurrences(body, "MainTree?.InvalidateVisual()"));
        Assert.Equal(1, CountOccurrences(body, "FlushCompositionFrame()"));
        Assert.DoesNotContain("RedrawWindow", body, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_SkipsGlassSubscriptionsForSystemFrame()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Одна инвалидация без RedrawWindow доступна главному окну системного режима.
        Assert.Contains("public static void FlushCompositionFrame()", source, StringComparison.Ordinal);
        // Подписки на SizeChanged/LocationChanged/DpiChanged и переход состояния
        // ради стеклянной рамки навешиваются только в безрамковом режиме.
        Assert.Contains("UseGlassFrameCoalescing(UseSystemTitleBar)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfListContainers_HaveOpaqueBackground()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        AssertOpaqueBackground(xaml, "x:Name=\"DbListScroll\"");
        AssertOpaqueBackground(xaml, "x:Name=\"ListContentGrid\"");
    }

    [Fact]
    public void Avalonia_SystemFrame_UsesOpaqueGlass()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");

        // При системной рамке прозрачный glass не включается: IsOpaqueGlass → true.
        Assert.Contains("_opaqueWindow || _useSystemTitleBar || WindowState == WindowState.Maximized",
            source, StringComparison.Ordinal);
    }

    private static void AssertOpaqueBackground(string xaml, string nameMarker)
    {
        var start = xaml.IndexOf(nameMarker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Не найден элемент {nameMarker}.");
        var end = xaml.IndexOf('>', start);
        Assert.True(end > start, $"Не удалось выделить открывающий тег {nameMarker}.");

        var tag = xaml[start..end];
        Assert.Contains("Background=\"{DynamicResource CardBackgroundBrush}\"",
            tag, StringComparison.Ordinal);
        Assert.DoesNotContain("Background=\"Transparent\"", tag, StringComparison.Ordinal);
    }

    private static string ExtractMethod(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Не найден метод: {signature}");

        var open = source.IndexOf('{', start);
        Assert.True(open > start, $"Не найдено тело метода: {signature}");

        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            if (source[i] == '{')
                depth++;
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                    return source[start..(i + 1)];
            }
        }

        throw new InvalidOperationException($"Не удалось выделить тело метода: {signature}");
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
