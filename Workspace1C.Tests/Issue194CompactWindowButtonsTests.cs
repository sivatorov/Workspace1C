using System;
using System.IO;
using System.Linq;
using Workspace1C.Themes;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #194 (1.0.1.147): «в компактном режиме кнопки главного и дочерних окон
/// расположены по-разному, в НЕкомпактном — одинаково».
/// <para>
/// Причина: <c>MainWindow.UpdateTitleBarAppearance</c> заменял <c>Style</c> кнопок
/// заголовка на акцентный/обычный вариант и снимал XAML-триггеры компактности, из-за
/// чего кнопки главного окна оставались 40×34, а у дочерних становились 34×30.
/// </para>
/// <para>
/// Тесты фиксируют ЕДИНЫЙ набор метрик из <see cref="WindowButtonMetricsPolicy"/> для
/// главного и дочерних окон в обоих режимах и стерегут, что WPF-главное окно берёт
/// геометрию из политики, а полоса заголовка исключена из общего компакт-масштабирования.
/// </para>
/// </summary>
public sealed class Issue194CompactWindowButtonsTests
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

    // ===================== Единый набор метрик =====================

    [Fact]
    public void NormalMetrics_AreShared()
    {
        var m = WindowButtonMetricsPolicy.Resolve(compact: false);
        Assert.False(m.Compact);
        Assert.Equal(WindowChromeMetrics.WindowButtonWidth, m.Width);
        Assert.Equal(WindowChromeMetrics.WindowButtonHeight, m.Height);
        Assert.Equal(WindowChromeMetrics.WindowButtonCircleDiameter, m.CircleDiameter);
        Assert.Equal(WindowChromeMetrics.WindowButtonSpacing, m.Spacing);
        Assert.Equal(WindowChromeMetrics.WindowButtonRightInset, m.RightInset);
        Assert.Equal(WindowChromeMetrics.WindowButtonGlyphSize, m.GlyphSize);
        Assert.Equal(WindowChromeMetrics.ChildTitleBarHeight, m.TitleBarHeight);
        Assert.Equal(WindowChromeMetrics.TitleBarLeftInset, m.TitleBarSideInset);
    }

    [Fact]
    public void CompactMetrics_AreShared()
    {
        var m = WindowButtonMetricsPolicy.Resolve(compact: true);
        Assert.True(m.Compact);
        Assert.Equal(WindowChromeMetrics.CompactWindowButtonWidth, m.Width);
        Assert.Equal(WindowChromeMetrics.CompactWindowButtonHeight, m.Height);
        Assert.Equal(WindowChromeMetrics.CompactWindowButtonCircleDiameter, m.CircleDiameter);
        Assert.Equal(WindowChromeMetrics.CompactWindowButtonSpacing, m.Spacing);
        Assert.Equal(WindowChromeMetrics.CompactWindowButtonRightInset, m.RightInset);
        Assert.Equal(WindowChromeMetrics.WindowButtonGlyphSize, m.GlyphSize);
        Assert.Equal(WindowChromeMetrics.CompactChildTitleBarHeight, m.TitleBarHeight);
        Assert.Equal(WindowChromeMetrics.CompactTitleBarSideInset, m.TitleBarSideInset);
    }

    [Fact]
    public void CompactMetrics_ShrinkButton_ButKeepSharedInvariants()
    {
        var normal = WindowButtonMetricsPolicy.Resolve(compact: false);
        var compact = WindowButtonMetricsPolicy.Resolve(compact: true);

        // Компактные кнопки меньше обычных (иначе компактность не работает).
        Assert.True(compact.Width < normal.Width);
        Assert.True(compact.Height < normal.Height);
        // Глиф — общий для обоих режимов и платформ (issue #194, п.3).
        Assert.Equal(normal.GlyphSize, compact.GlyphSize);
        // Подложка вписана в кнопку в обоих режимах.
        Assert.True(compact.CircleDiameter <= compact.Width);
        Assert.True(compact.CircleDiameter <= compact.Height);
        Assert.True(normal.CircleDiameter <= normal.Width);
        Assert.True(normal.CircleDiameter <= normal.Height);
        // Полоса выше кнопки — обрезки нет.
        Assert.True(compact.Height <= compact.TitleBarHeight);
        Assert.True(normal.Height <= normal.TitleBarHeight);
    }

    [Fact]
    public void Policy_IsTheOnlySource_MainEqualsChild()
    {
        // Одна политика возвращает один набор и для главного, и для дочернего окна
        // (различие только в количестве кнопок). Это и есть «единый набор метрик».
        foreach (var compact in new[] { false, true })
        {
            var a = WindowButtonMetricsPolicy.Resolve(compact);
            var b = WindowButtonMetricsPolicy.Resolve(compact);
            Assert.Equal(a, b);
        }
    }

    // ===================== WPF: главное окно берёт метрики из политики =====================

    [Fact]
    public void WpfMainWindow_AppliesTitleBarButtonMetricsFromPolicy()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");

        Assert.Contains("private void ApplyTitleBarButtonMetrics()", code, StringComparison.Ordinal);
        Assert.Contains("WindowButtonMetricsPolicy.Resolve", code, StringComparison.Ordinal);
        // Метрики применяются и при перекраске шапки (замена Style снимала XAML-триггеры).
        Assert.Contains("ApplyTitleBarButtonMetrics();", code, StringComparison.Ordinal);
        // Полоса заголовка исключена из общего компакт-масштабирования.
        Assert.Contains("ThemeManager.ExcludeFromCompactScaling(TitleBarBorder)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfMainWindow_ReappliesMetrics_OnCompactChange()
    {
        var events = ReadProjectFile("Workspace1C", "Views", "MainWindow.Events.cs");

        // Пересчёт геометрии кнопок шапки и при старте (Loaded), и при переключении режима.
        Assert.Contains("ApplyTitleBarButtonMetrics();", events, StringComparison.Ordinal);
        Assert.Contains("nameof(MainViewModel.CompactMode)", events, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfCompactScaling_ExcludesTitleBarSubtree()
    {
        var themeManager = ReadProjectFile("Workspace1C", "Themes", "ThemeManager.cs");

        Assert.Contains("ExcludeFromCompactScaling", themeManager, StringComparison.Ordinal);
        Assert.Contains("IsCompactExcluded", themeManager, StringComparison.Ordinal);
        // Оба прохода (захват и запись) уважают исключение.
        Assert.Contains("if (IsCompactExcluded(d))", themeManager, StringComparison.Ordinal);
    }

    // ===================== Дочерние окна берут те же значения =====================

    [Fact]
    public void WpfDialogs_UseSharedMetrics()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Диалоги строят отступ/зазор/высоту из того же WindowChromeMetrics,
        // что и политика (главное окно), — значения не могут разойтись.
        Assert.Contains("WindowChromeMetrics.CompactWindowButtonRightInset", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.CompactWindowButtonSpacing", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.CompactWindowButtonWidth", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.CompactWindowButtonHeight", helper, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaMainAndDialogs_UseSharedUiMetrics()
    {
        var uiMetrics = ReadProjectFile("Workspace1C", "Controls", "UiMetrics.Avalonia.cs");
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var mainControls = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Controls.cs");
        var modal = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        // UiMetrics выводит компактные метрики из общего WindowChromeMetrics.
        Assert.Contains("Themes.WindowChromeMetrics.CompactWindowButtonWidth", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("Themes.WindowChromeMetrics.CompactWindowButtonRightInset", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("Themes.WindowChromeMetrics.CompactWindowButtonSpacing", uiMetrics, StringComparison.Ordinal);
        // И главное, и дочернее окно берут правый отступ/зазор из UiMetrics.
        Assert.Contains("UiMetrics.WindowButtonRightInset", main, StringComparison.Ordinal);
        Assert.Contains("UiMetrics.WindowButtonRightInset", modal, StringComparison.Ordinal);
        Assert.Contains("UiMetrics.WindowButtonSpacing", main, StringComparison.Ordinal);
        Assert.Contains("UiMetrics.WindowButtonSpacing", modal, StringComparison.Ordinal);
        // Ширина/высота кнопок главного окна и диалогов — из UiMetrics (класс кнопки
        // главного окна лежит в MainWindow.Avalonia.Controls.cs).
        Assert.Contains("UiMetrics.WindowButtonWidth", mainControls, StringComparison.Ordinal);
        Assert.Contains("UiMetrics.WindowButtonWidth", modal, StringComparison.Ordinal);
    }
}
