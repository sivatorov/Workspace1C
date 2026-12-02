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

    // ===================== Видимый глиф и правый зазор (1.0.1.145) =====================

    [Fact]
    public void Metrics_WindowButtonGlyphSizeIsShared()
    {
        // Единый видимый размер глифа кнопок окна на WPF и Avalonia (issue #194, п.3).
        Assert.Equal(14, WindowChromeMetrics.WindowButtonGlyphSize);
    }

    [Fact]
    public void Metrics_RightInsetMatchesVisibleGlyphGap()
    {
        // RightInset выведен из глифа: (Width − GlyphSize) / 2 = 13, а не прежние 12.
        Assert.Equal(
            (WindowChromeMetrics.WindowButtonWidth - WindowChromeMetrics.WindowButtonGlyphSize) / 2,
            WindowChromeMetrics.WindowButtonRightInset);
        Assert.Equal(13, WindowChromeMetrics.WindowButtonRightInset);

        // Видимый зазор от последнего глифа до правого края =
        // RightInset + (Width − GlyphSize) / 2 = Width − GlyphSize — ровно как между
        // соседними глифами (кнопки вплотную, глиф центрирован).
        var visibleRightGap = WindowChromeMetrics.WindowButtonRightInset
            + (WindowChromeMetrics.WindowButtonWidth - WindowChromeMetrics.WindowButtonGlyphSize) / 2;
        var visibleInterButtonGap = WindowChromeMetrics.WindowButtonSpacing
            + (WindowChromeMetrics.WindowButtonWidth - WindowChromeMetrics.WindowButtonGlyphSize);
        Assert.Equal(visibleInterButtonGap, visibleRightGap);
    }

    [Fact]
    public void Metrics_CompactRightInsetMatchesVisibleGlyphGap()
    {
        // Компактный режим — та же формула от компактной ширины: (34 − 14) / 2 = 10.
        Assert.Equal(
            (WindowChromeMetrics.CompactWindowButtonWidth - WindowChromeMetrics.WindowButtonGlyphSize) / 2,
            WindowChromeMetrics.CompactWindowButtonRightInset);
        Assert.Equal(10, WindowChromeMetrics.CompactWindowButtonRightInset);

        var visibleRightGap = WindowChromeMetrics.CompactWindowButtonRightInset
            + (WindowChromeMetrics.CompactWindowButtonWidth - WindowChromeMetrics.WindowButtonGlyphSize) / 2;
        var visibleInterButtonGap = WindowChromeMetrics.CompactWindowButtonSpacing
            + (WindowChromeMetrics.CompactWindowButtonWidth - WindowChromeMetrics.WindowButtonGlyphSize);
        Assert.Equal(visibleInterButtonGap, visibleRightGap);
    }

    // ===================== WPF =====================

    [Fact]
    public void Wpf_GlyphsUseSharedGlyphSize()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Главное окно: глифы «свернуть/развернуть/закрыть» — из общей метрики.
        Assert.Contains("{x:Static themes:WindowChromeMetrics.WindowButtonGlyphSize}",
            xaml, StringComparison.Ordinal);
        // Диалоги: кнопки «развернуть» и «закрыть» строятся кодом из той же метрики.
        Assert.Contains("WindowChromeMetrics.WindowButtonGlyphSize", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("Width = 14", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("Height = 14", helper, StringComparison.Ordinal);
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

    [Fact]
    public void Avalonia_GlyphsUseSharedGlyphSize()
    {
        // Source-guard: глифы кнопок окна берут единую метрику 14 DIP, а не
        // Scaled(IconControl) = 16/12.8, из-за которого Avalonia расходилась с WPF.
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Controls.cs");
        var modal = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        foreach (var code in new[] { main, modal })
        {
            Assert.Contains("UiMetrics.WindowButtonGlyphSize", code, StringComparison.Ordinal);
            Assert.DoesNotContain("Scaled(UiMetrics.IconControl)", code, StringComparison.Ordinal);
        }

        var uiMetrics = ReadProjectFile("Workspace1C", "Controls", "UiMetrics.Avalonia.cs");
        Assert.Contains("public static double WindowButtonGlyphSize", uiMetrics, StringComparison.Ordinal);
    }
}
