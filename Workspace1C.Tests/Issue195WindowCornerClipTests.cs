using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195 (1.0.1.147): одинаковое скругление главного и дочерних окон Avalonia и
/// отсутствие рисунка за рамкой в четырёх углах. «Стеклянный» корень окна клипуется
/// по СКРУГЛЁННОМУ контуру (<c>RectangleGeometry</c>) общим радиусом
/// <see cref="WindowSizeMath.DefaultContentCornerRadius"/>, а не по прямоугольнику
/// (<c>ClipToBounds</c>): в развёрнутом окне углы прямые, в обычном — скруглённые,
/// клип обновляется при изменении размера и состояния окна.
/// </summary>
public sealed class Issue195WindowCornerClipTests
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
    public void ContentCornerRadius_IsSharedConstant()
    {
        // Единая константа радиуса содержимого окон для WPF и Avalonia.
        Assert.Equal(10, WindowSizeMath.DefaultContentCornerRadius);
    }

    [Theory]
    [InlineData("MainWindow.Avalonia.cs")]
    [InlineData("ModalWindowBase.cs")]
    public void AvaloniaGlass_ClipsToRoundedContour(string file)
    {
        var code = ReadProjectFile("Workspace1C", "Views", file);

        // Радиус содержимого — общая константа.
        Assert.Contains("WindowSizeMath.DefaultContentCornerRadius", code, StringComparison.Ordinal);
        // Явный скруглённый клип вместо прямоугольного ClipToBounds.
        Assert.Contains("RectangleGeometry(new Rect(size), radius, radius)", code, StringComparison.Ordinal);
        Assert.Contains("void UpdateGlassClip()", code, StringComparison.Ordinal);
        // Клип обновляется при изменении размера...
        Assert.Contains("glass.SizeChanged += (_, _) => UpdateGlassClip();", code, StringComparison.Ordinal);
        // ...и при смене состояния окна (в развёрнутом — прямые углы).
        Assert.Contains("var radius = WindowState == WindowState.Maximized ? 0 : GlassCornerRadius;",
            code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfContent_ClipsToRoundedContour()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // WPF-контент диалогов клипуется по скруглённому контуру тем же радиусом.
        Assert.Contains("WindowSizeMath.DefaultContentCornerRadius", helper, StringComparison.Ordinal);
        Assert.Contains("RectangleGeometry", helper, StringComparison.Ordinal);
    }
}
