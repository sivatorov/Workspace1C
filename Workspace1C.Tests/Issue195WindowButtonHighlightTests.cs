using System;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Themes;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195 (1.0.1.147): «подсветка кнопок стала квадратной (раньше было немного
/// скруглено)». Радиус подложки кнопок окна приходит из ресурса
/// <c>WindowButtonCornerRadius</c>, который выставляет ThemeManager по стилю темы;
/// статического дефолта не было, и при отсутствии/обнулении ресурса подсветка
/// становилась квадратной.
/// <para>
/// Тесты фиксируют радиус по стилям (Fluent — круг 15, Minimal — мягкий квадрат 4,
/// Classic — 0) и стерегут, что дефолтный ресурс есть в <c>App.xaml</c>, что
/// ThemeManager пишет ресурс из метрик, а шаблон кнопок читает его.
/// </para>
/// </summary>
public sealed class Issue195WindowButtonHighlightTests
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

    // ===================== Радиус по стилям темы =====================

    [Theory]
    [InlineData(WindowButtonStyle.Fluent, 15)]
    [InlineData(WindowButtonStyle.Material, 15)]
    [InlineData(WindowButtonStyle.MacOS, 15)]
    [InlineData(WindowButtonStyle.Glass, 15)]
    [InlineData(WindowButtonStyle.Minimal, 4)]
    [InlineData(WindowButtonStyle.Classic, 0)]
    [InlineData(WindowButtonStyle.WindowsXp, 0)]
    public void CornerRadius_MatchesStyle(WindowButtonStyle style, double expected)
    {
        Assert.Equal(expected, WindowButtonMetricsPolicy.ResolveCornerRadius(style));
    }

    [Fact]
    public void RoundedHighlight_IsNonZeroForFluentAndMinimal()
    {
        // Fluent — круг, Minimal — мягкий квадрат: подсветка НЕ квадратная.
        Assert.True(WindowButtonMetricsPolicy.HasRoundedHighlight(WindowButtonStyle.Fluent));
        Assert.True(WindowButtonMetricsPolicy.HasRoundedHighlight(WindowButtonStyle.Minimal));
        // Classic/WindowsXp остаются прямоугольными по замыслу темы.
        Assert.False(WindowButtonMetricsPolicy.HasRoundedHighlight(WindowButtonStyle.Classic));
        Assert.False(WindowButtonMetricsPolicy.HasRoundedHighlight(WindowButtonStyle.WindowsXp));
    }

    [Theory]
    [InlineData(WindowButtonStyle.Fluent)]
    [InlineData(WindowButtonStyle.Minimal)]
    [InlineData(WindowButtonStyle.Classic)]
    [InlineData(WindowButtonStyle.Material)]
    [InlineData(WindowButtonStyle.MacOS)]
    [InlineData(WindowButtonStyle.WindowsXp)]
    [InlineData(WindowButtonStyle.Glass)]
    public void ClampedRadius_NeverExceedsCircleRadius(WindowButtonStyle style)
    {
        // Подложка всегда вписана в круг кнопки — в обоих режимах.
        foreach (var compact in new[] { false, true })
        {
            var metrics = WindowButtonMetricsPolicy.Resolve(compact);
            var radius = WindowButtonMetricsPolicy.ResolveCornerRadius(style, compact);
            Assert.True(radius <= metrics.CircleRadius);
            Assert.True(radius >= 0);
        }
    }

    // ===================== Дефолт и связка ресурс↔метрики =====================

    [Fact]
    public void AppXaml_DefinesDefaultCornerRadius()
    {
        var xaml = ReadProjectFile("Workspace1C", "App.xaml");

        // Статический дефолт радиуса: до применения темы подсветка не квадратная.
        Assert.Contains("WindowButtonCornerRadius", xaml, StringComparison.Ordinal);
        Assert.Contains("CornerRadius x:Key=\"WindowButtonCornerRadius\"", xaml, StringComparison.Ordinal);
        // Шаблоны кнопок читают радиус из темы.
        Assert.Contains("CornerRadius=\"{DynamicResource WindowButtonCornerRadius}\"",
            xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void ThemeManager_WritesCornerRadiusFromMetrics()
    {
        var themeManager = ReadProjectFile("Workspace1C", "Themes", "ThemeManager.cs");

        Assert.Contains("WindowButtonCornerRadiusKey", themeManager, StringComparison.Ordinal);
        Assert.Contains("new CornerRadius(metrics.CornerRadius)", themeManager, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_ReadsCornerRadiusFromTheme()
    {
        var metrics = ReadProjectFile(
            "Workspace1C", "Themes", "WindowButtonThemeMetrics.Avalonia.cs");

        Assert.Contains("WindowButtonCornerRadiusKey", metrics, StringComparison.Ordinal);
        Assert.Contains("result.CornerRadius = cornerRadius", metrics, StringComparison.Ordinal);

        // Кнопки главного окна и диалогов ограничивают радиус половиной диаметра круга.
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Controls.cs");
        var modal = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");
        foreach (var code in new[] { main, modal })
        {
            Assert.Contains("UiMetrics.WindowButtonCircleRadius", code, StringComparison.Ordinal);
            Assert.Contains("CornerRadius = new CornerRadius(radius)", code, StringComparison.Ordinal);
        }
    }
}
