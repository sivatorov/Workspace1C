using System;
using System.IO;
using System.Linq;
using Workspace1C.Themes;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issues #194 (п.3 — отступы между кнопками заголовка) и #195 (края/скругление окон):
/// на главном и дочерних окнах, на Windows и Linux используется ОДИН движок кнопок
/// заголовка и одинаковое скругление углов. Тесты проверяют:
/// <list type="bullet">
/// <item>обе платформы по умолчанию используют собственную темизируемую шапку
/// (единый набор кнопок, а не системные кнопки ОС иной ширины);</item>
/// <item>метрики кнопок едины (ширина/высота/глиф/зазор/правый отступ);</item>
/// <item>«стекло» главного и дочерних окон Avalonia клипуется по скруглённому
/// контуру, поэтому за рамкой в четырёх углах ничего не рисуется (#195 п.2);</item>
/// <item>WPF-диалоги строят кнопки из тех же метрик, что и главное окно.</item>
/// </list>
/// </summary>
public sealed class Issue194_195WindowChromeTests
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
    public void BothPlatforms_DefaultToCustomTitleBar()
    {
        // #194 п.3 / #195 п.1: на обеих платформах по умолчанию собственная шапка —
        // тогда кнопки и скругление одинаковы, без «системные vs собственные».
        Assert.False(SystemTitleBarPolicy.WindowsDefault);
        Assert.False(SystemTitleBarPolicy.LinuxDefault);
        Assert.False(SystemTitleBarPolicy.ResolveEffective(
            storedUseSystemTitleBar: false, explicitlyConfigured: false, isWindows: true));
        Assert.False(SystemTitleBarPolicy.ResolveEffective(
            storedUseSystemTitleBar: false, explicitlyConfigured: false, isWindows: false));
    }

    [Fact]
    public void WindowButtonGeometry_IsUnified()
    {
        Assert.Equal(40, WindowChromeMetrics.WindowButtonWidth);
        Assert.Equal(34, WindowChromeMetrics.WindowButtonHeight);
        Assert.Equal(14, WindowChromeMetrics.WindowButtonGlyphSize);
        Assert.Equal(0, WindowChromeMetrics.WindowButtonSpacing);
        Assert.Equal((40 - 14) / 2, WindowChromeMetrics.WindowButtonRightInset);

        Assert.Equal(34, WindowChromeMetrics.CompactWindowButtonWidth);
        Assert.Equal(0, WindowChromeMetrics.CompactWindowButtonSpacing);
        Assert.Equal((34 - 14) / 2, WindowChromeMetrics.CompactWindowButtonRightInset);

        // Полоса заголовка одинакова у главного и дочерних окон.
        Assert.Equal(WindowChromeMetrics.MainTitleBarHeight, WindowChromeMetrics.ChildTitleBarHeight);
    }

    [Fact]
    public void AvaloniaGlass_ClipsToRoundedContour_MainAndModal()
    {
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var modal = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");
        foreach (var code in new[] { main, modal })
        {
            Assert.Contains("void UpdateGlassClip()", code, StringComparison.Ordinal);
            Assert.Contains("RectangleGeometry(new Rect(size), radius, radius)", code, StringComparison.Ordinal);
            Assert.Contains("glass.SizeChanged += (_, _) => UpdateGlassClip();", code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WpfDialogs_UseSameButtonMetricsAsMain()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("WindowChromeMetrics.WindowButtonGlyphSize", helper, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowButtonSpacing(panel, compact)", helper, StringComparison.Ordinal);
        Assert.Contains("ResolveWindowButtonRightInset(compact)", helper, StringComparison.Ordinal);
    }
}
