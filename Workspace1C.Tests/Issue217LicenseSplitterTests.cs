using System;
using System.IO;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #217 (217.2): высота панели «Установленные программные лицензии» вкладки «Лицензии»
/// окна «Серверы 1С» изменяется перетаскиванием (<c>GridSplitter</c>), а не фиксирована.
/// WPF: между таблицами «Занятые»/«Установленные» добавлен <c>GridSplitter</c>, жёсткое
/// распределение 50/50 заменено весами <c>2*</c>/<c>1*</c> (нижняя компактнее).
/// Avalonia: <c>BuildLicensesPane</c> строит <c>GridSplitter</c>, у нижней таблицы убрана
/// фиксированная <c>fixedHeight</c>. Сохранены требования issue #83 (заголовки, кликабельные
/// «Серийный номер»/«Модуль», тултип строки).
/// </summary>
public sealed class Issue217LicenseSplitterTests
{
    // ===================== WPF XAML =====================

    [Fact]
    public void Wpf_LicensesTab_HasGridSplitterBetweenTables()
    {
        var region = LicensesTab(WpfXaml());

        Assert.Contains("<GridSplitter", region, StringComparison.Ordinal);
        Assert.Contains("ResizeDirection=\"Rows\"", region, StringComparison.Ordinal);
        Assert.Contains("ResizeBehavior=\"PreviousAndNext\"", region, StringComparison.Ordinal);
        Assert.Contains("Height=\"6\"", region, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_LicensesTab_RowsUseCompactWeights_NotHardFiftyFifty()
    {
        var region = LicensesTab(WpfXaml());

        // Нижняя («Установленные») — компактнее: верхняя 2*, нижняя 1*.
        Assert.Contains("Height=\"2*\" MinHeight=\"120\"", region, StringComparison.Ordinal);
        Assert.Contains("Height=\"1*\" MinHeight=\"120\"", region, StringComparison.Ordinal);
        // Прежнее жёсткое 50/50 (обе строки `*`) удалено.
        Assert.DoesNotContain("Height=\"*\" MinHeight=\"120\"", region, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_LicensesTab_InstalledTableInResizableBottomRow()
    {
        var region = LicensesTab(WpfXaml());

        Assert.Contains("x:Name=\"LicensedSessionsGrid\"", region, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"InstalledLicensesGrid\"", region, StringComparison.Ordinal);
        // Нижняя таблица и её заголовок — в ресайзируемой нижней строке (DockPanel Grid.Row="4").
        Assert.Contains("<DockPanel Grid.Row=\"4\">", region, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Licenses.InstalledHeader", region, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_LicensesTab_KeepsIssue83Requirements()
    {
        var region = LicensesTab(WpfXaml());

        // Заголовки обеих таблиц (issue #83).
        Assert.Contains("ServerMonitor.Licenses.InUseHeader", region, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Licenses.InstalledHeader", region, StringComparison.Ordinal);
        // Кликабельные «Серийный номер» и «Модуль» (issue #83, v1.0.1.27).
        Assert.Contains("ServerMonitor.Licenses.Columns.Serial", region, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Licenses.Columns.Module", region, StringComparison.Ordinal);
        Assert.Contains("OnLicenseSerial_Click", region, StringComparison.Ordinal);
        Assert.Contains("OnLicenseModule_Click", region, StringComparison.Ordinal);
        // Тултип строки — выжимка файла *.lic (issue #83, v1.0.1.26).
        Assert.Contains("Value=\"{Binding RawDetails}\"", region, StringComparison.Ordinal);
    }

    // ===================== Avalonia =====================

    [Fact]
    public void Avalonia_BuildLicensesPane_BuildsGridSplitter()
    {
        var pane = BuildLicensesPane(AvaloniaSource());

        Assert.Contains("new GridSplitter", pane, StringComparison.Ordinal);
        Assert.Contains("GridResizeDirection.Rows", pane, StringComparison.Ordinal);
        Assert.Contains("GridResizeBehavior.PreviousAndNext", pane, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_InstalledTable_HasNoFixedHeight()
    {
        var source = AvaloniaSource();

        // Жёсткая высота нижней таблицы удалена (issue #217.2).
        Assert.DoesNotContain("fixedHeight: 200", source, StringComparison.Ordinal);
        Assert.DoesNotContain("fixedHeight: 240", source, StringComparison.Ordinal);
        // Список лицензий теперь заполняет свою *-строку (DockPanel: заголовок сверху).
        Assert.Contains("var root = new DockPanel { LastChildFill = true };", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_BuildLicensesPane_KeepsIssue83Requirements()
    {
        var pane = BuildLicensesPane(AvaloniaSource());

        Assert.Contains("ServerMonitor.Licenses.InUseHeader", pane, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Licenses.InstalledHeader", pane, StringComparison.Ordinal);
        Assert.Contains("SerialNumber", pane, StringComparison.Ordinal);
        Assert.Contains("Module", pane, StringComparison.Ordinal);
        Assert.Contains("rowTooltipPath: \"RawDetails\"", pane, StringComparison.Ordinal);
    }

    // ===================== Помощники =====================

    private static string WpfXaml()
        => ReadProjectFile("Workspace1C", "Views", "ServerMonitorWindow.xaml");

    private static string AvaloniaSource()
        => ReadProjectFile("Workspace1C", "Views", "ServerMonitorWindow.Avalonia.cs");

    /// <summary>Регион вкладки «Лицензии» в WPF-разметке (от заголовка до закрытия TabItem).</summary>
    private static string LicensesTab(string xaml)
    {
        var start = xaml.IndexOf("Header=\"{Binding LicensesTabText}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, "Вкладка «Лицензии» не найдена в WPF-разметке.");
        var end = xaml.IndexOf("</TabItem>", start, StringComparison.Ordinal);
        Assert.True(end > start, "Конец вкладки «Лицензии» не найден.");
        return xaml.Substring(start, end - start);
    }

    /// <summary>Тело метода <c>BuildLicensesPane()</c> в Avalonia-коде.</summary>
    private static string BuildLicensesPane(string source)
    {
        var start = source.IndexOf("private Control BuildLicensesPane()", StringComparison.Ordinal);
        Assert.True(start >= 0, "Метод BuildLicensesPane не найден в Avalonia-коде.");
        // Метод завершается перед следующим членом класса — «BuildLicenseList».
        var end = source.IndexOf("/// <summary>Таблица лицензий", start, StringComparison.Ordinal);
        Assert.True(end > start, "Конец BuildLicensesPane не найден.");
        return source.Substring(start, end - start);
    }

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
}
