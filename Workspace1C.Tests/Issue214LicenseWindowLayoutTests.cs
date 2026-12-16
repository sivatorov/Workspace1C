using System;
using System.IO;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #214 «Окно „Лицензия“»: ряд кнопок вынесен в фиксированный футер вне ScrollViewer
/// (кнопка «Закрыть» всегда видна и стоит в одном ряду с «Активировать»/«Удалить ключ»),
/// а блок функций ПРО сворачивается. Проверяется разметка обеих оболочек.
/// </summary>
public sealed class Issue214LicenseWindowLayoutTests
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

    private static string ReadProjectFile(params string[] parts)
    {
        var relativePath = Path.Combine(parts);
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }

    [Fact]
    public void Wpf_FooterOutsideScrollViewer_WithThreeButtons()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "LicenseWindow.cs");

        // Фиксированный футер (две строки: прокрутка + футер) и кнопки в одном ряду.
        Assert.Contains("var outer = WpfUi.Rows(-1, 0);", code, StringComparison.Ordinal);
        Assert.Contains("WpfUi.ButtonRow(activate, deactivate, close)", code, StringComparison.Ordinal);
        Assert.Contains("WpfUi.Place(outer, footer, 1);", code, StringComparison.Ordinal);
        // Содержимое прокручивается отдельно.
        Assert.Contains("Content = outer;", code, StringComparison.Ordinal);

        // Прежние действия и инварианты сохранены.
        Assert.Contains("Pro.Activate", code, StringComparison.Ordinal);
        Assert.Contains("Pro.Deactivate", code, StringComparison.Ordinal);
        Assert.Contains("Common.Close", code, StringComparison.Ordinal);
        Assert.Contains("close.IsCancel = true;", code, StringComparison.Ordinal);
        Assert.Contains("UpdateTitle", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_ProFeaturesAreCollapsible()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "LicenseWindow.cs");
        Assert.Contains("featuresToggle", code, StringComparison.Ordinal);
        // По умолчанию блок свёрнут.
        Assert.Contains("features.Visibility = Visibility.Collapsed;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_FooterOutsideScrollViewer_WithThreeButtons()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "LicenseWindow.Avalonia.cs");

        Assert.Contains("var outer = AvaloniaUi.Rows(-1, 0);", code, StringComparison.Ordinal);
        Assert.Contains("AvaloniaUi.ButtonRow(activate, deactivate, close)", code, StringComparison.Ordinal);
        Assert.Contains("AvaloniaUi.Place(outer, footer, 1);", code, StringComparison.Ordinal);
        Assert.Contains("Content = outer;", code, StringComparison.Ordinal);

        Assert.Contains("Pro.Activate", code, StringComparison.Ordinal);
        Assert.Contains("Pro.Deactivate", code, StringComparison.Ordinal);
        Assert.Contains("Common.Close", code, StringComparison.Ordinal);
        Assert.Contains("close.IsCancel = true;", code, StringComparison.Ordinal);
        Assert.Contains("UpdateTitle", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_ProFeaturesAreCollapsible()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "LicenseWindow.Avalonia.cs");
        Assert.Contains("featuresToggle", code, StringComparison.Ordinal);
        Assert.Contains("features.IsVisible = false;", code, StringComparison.Ordinal);
    }
}
