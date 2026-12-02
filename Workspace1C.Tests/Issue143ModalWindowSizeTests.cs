using System;
using System.IO;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Релиз 1.0.1.143: адекватный размер модальных окон и доступность «Перейти по ссылке».
/// <list type="bullet">
/// <item>«Удаление информационной базы» имеет явную ширину и прокрутку (WPF и Avalonia);</item>
/// <item>общий потолок ширины content-sized окон в <see cref="WindowBoundsPolicy"/> и
/// guard в <c>ModalWindowBase</c>;</item>
/// <item>«Перейти по ссылке» не зависит от выбора базы (WPF и Avalonia).</item>
/// </list>
/// <para>Проверки — source-гварды по разметке/коду, как в соседних тестах UI-аудита.</para>
/// </summary>
public sealed class Issue143ModalWindowSizeTests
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

    private static string ReadProjectFile(string relativePath)
    {
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }

    private static string Slice(string source, string startMarker, string endMarker, string description)
    {
        var start = source.IndexOf(startMarker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Не найден маркер начала: {description}");
        var end = source.IndexOf(endMarker, start, StringComparison.Ordinal);
        Assert.True(end > start, $"Не найден маркер конца: {description}");
        return source[start..end];
    }

    // ===================== Политика размеров =====================

    [Fact]
    public void WindowBoundsPolicy_HasContentWidthCap()
    {
        // Потолок ширины content-sized окон — 680 DIP.
        Assert.Equal(680, WindowBoundsPolicy.DefaultContentWidth);
    }

    [Fact]
    public void ModalWindowBase_ClampsContentSizedWindows()
    {
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ModalWindowBase.cs"));

        // Guard: окна без явной ширины (Width == NaN) ограничиваются потолком контента.
        Assert.Contains("DefaultContentWidth", code, StringComparison.Ordinal);
        Assert.Contains("window is ModalWindowBase", code, StringComparison.Ordinal);
        Assert.Contains("double.IsNaN(window.Width)", code, StringComparison.Ordinal);
    }

    // ===================== Окно «Удаление ИБ» =====================

    [Fact]
    public void Wpf_DeleteInfobaseWindow_HasExplicitWidthAndScroll()
    {
        var xaml = ReadProjectFile(Path.Combine("Workspace1C", "Views", "DeleteInfobaseWindow.xaml"));

        Assert.Contains("Width=\"600\"", xaml, StringComparison.Ordinal);
        Assert.Contains("MaxWidth=\"700\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<ScrollViewer", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_DeleteInfobaseWindow_HasExplicitWidthAndScroll()
    {
        var xaml = ReadProjectFile(Path.Combine("Workspace1C", "Views", "DeleteInfobaseWindow.axaml"));

        Assert.Contains("Width=\"600\"", xaml, StringComparison.Ordinal);
        Assert.Contains("MaxWidth=\"700\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<ScrollViewer", xaml, StringComparison.Ordinal);
    }

    // ===================== «Перейти по ссылке» =====================

    [Fact]
    public void Wpf_OpenByLink_DoesNotDependOnSelection()
    {
        var xaml = ReadProjectFile(Path.Combine("Workspace1C", "Views", "MainWindow.xaml"));
        var byLink = Slice(xaml, "Command=\"{Binding OpenInfobaseByLinkCommand}\"", "</Button>",
            "кнопка перехода по ссылке WPF");

        Assert.DoesNotContain("IsInfobaseSelected", byLink, StringComparison.Ordinal);
        Assert.DoesNotContain("Main.SelectInfobaseHint", byLink, StringComparison.Ordinal);
        Assert.Contains("Main.OpenLinkTooltip", byLink, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_OpenByLink_DoesNotDependOnSelection()
    {
        var source = ReadProjectFile(Path.Combine("Workspace1C", "Views", "MainWindow.Avalonia.Tree.cs"));
        var block = Slice(source, "var byLinkButton = CompactActionButtonBound(", "var byLinkBlock",
            "кнопка перехода по ссылке Avalonia");

        Assert.DoesNotContain("BindActionAvailability", block, StringComparison.Ordinal);
        Assert.Contains("Main.OpenLinkTooltip", block, StringComparison.Ordinal);
    }
}
