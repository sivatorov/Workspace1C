using System;
using System.IO;
using Workspace1C.Themes;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #194.3: «Отступы между кнопками заголовка отличаются у главного и
/// дочерних окон». В 1.0.1.136 зазор уже унифицирован: между кнопками — 0 DIP,
/// а видимый промежуток даёт подложка (<see cref="WindowChromeMetrics.WindowButtonSideGap"/>).
/// <para>
/// Эти тесты — регрессионный замок: они не дают снова ввести локальный
/// <c>Spacing = 2</c> у диалогов Avalonia или отдельные метрики у главного окна.
/// Единственное допустимое различие — количество кнопок (3/2/1).
/// </para>
/// </summary>
public sealed class Issue194WindowButtonSpacingTests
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

    // ===================== Метрики =====================

    [Fact]
    public void Metrics_SpacingIsZero_ForMainAndChildWindows()
    {
        Assert.Equal(0, WindowChromeMetrics.WindowButtonSpacing);
        Assert.Equal(0, WindowChromeMetrics.CompactWindowButtonSpacing);
    }

    [Fact]
    public void Metrics_SideGapIsDerivedFromButtonAndCircle()
    {
        // Видимый зазор вокруг подложки одинаков у главного окна и диалогов.
        Assert.Equal(
            (WindowChromeMetrics.WindowButtonWidth - WindowChromeMetrics.WindowButtonCircleDiameter) / 2,
            WindowChromeMetrics.WindowButtonSideGap);
        Assert.Equal(
            (WindowChromeMetrics.CompactWindowButtonWidth - WindowChromeMetrics.CompactWindowButtonCircleDiameter) / 2,
            WindowChromeMetrics.CompactWindowButtonSideGap);
    }

    // ===================== WPF =====================

    [Fact]
    public void Wpf_UsesSingleSpacingSource()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("ResolveWindowButtonSpacing", helper, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowButtonSpacing", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.WindowButtonSpacing", helper, StringComparison.Ordinal);
    }

    // ===================== Avalonia =====================

    [Fact]
    public void Avalonia_MainAndDialogsUseSameSpacing()
    {
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var modal = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        // Оба используют общий UiMetrics.WindowButtonSpacing (0), без локальных чисел.
        Assert.Contains("Spacing = UiMetrics.WindowButtonSpacing", main, StringComparison.Ordinal);
        Assert.Contains("Spacing = UiMetrics.WindowButtonSpacing", modal, StringComparison.Ordinal);
    }
}
