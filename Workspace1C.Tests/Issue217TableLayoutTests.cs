using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Разметочные тесты issue #217 (комментарии 7OH/RafaIS после 1.0.2.25):
/// все таблицы вкладок окна «Серверы 1С» (Сеансы, Соединения, Блокировки, Рабочие процессы,
/// Лицензии) в обеих оболочках (WPF и Avalonia) растягиваются на 100% области вкладки
/// (<c>HorizontalContentAlignment="Stretch"</c> / <c>HorizontalAlignment="Stretch"</c>)
/// без пустых полей по бокам, не меняют внешний размер контрола таблицы при перетаскивании
/// колонок и гарантированно поддерживают горизонтальный скроллбар при переполнении.
/// </summary>
public sealed class Issue217TableLayoutTests
{
    private static readonly string[] WpfTableGrids =
    {
        "SessionsGrid",
        "ConnectionsGrid",
        "LocksGrid",
        "ProcessesGrid",
        "LicensedSessionsGrid",
        "InstalledLicensesGrid"
    };

    [Fact]
    public void Wpf_TabControl_And_TabItem_StretchContent_NoCentering()
    {
        var xaml = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml"));

        // TabControl обязан растягивать содержимое вкладок (в WPF по умолчанию
        // HorizontalContentAlignment=Center, из-за чего таблицы с пиксельными колонками
        // сжимались по центру с белыми полями слева и справа и обрезались без скролла).
        var tabControlMatch = Regex.Match(xaml, "<TabControl\\b[^>]*>", RegexOptions.Singleline);
        Assert.True(tabControlMatch.Success, "TabControl не найден в ServerMonitorWindow.xaml.");
        var tabControlTag = tabControlMatch.Value;
        Assert.Contains("HorizontalContentAlignment=\"Stretch\"", tabControlTag, StringComparison.Ordinal);
        Assert.Contains("VerticalContentAlignment=\"Stretch\"", tabControlTag, StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment=\"Stretch\"", tabControlTag, StringComparison.Ordinal);
        Assert.Contains("VerticalAlignment=\"Stretch\"", tabControlTag, StringComparison.Ordinal);

        // Стиль TabItem не должен задавать HorizontalContentAlignment="Center".
        var tabItemStyleMatch = Regex.Match(
            xaml, "<Style\\s+TargetType=\"TabItem\">.*?</Style>", RegexOptions.Singleline);
        Assert.True(tabItemStyleMatch.Success, "Style TargetType=\"TabItem\" не найден.");
        Assert.DoesNotContain(
            "<Setter Property=\"HorizontalContentAlignment\" Value=\"Center\"/>",
            tabItemStyleMatch.Value, StringComparison.Ordinal);
        Assert.Contains(
            "<Setter Property=\"HorizontalContentAlignment\" Value=\"Stretch\"/>",
            tabItemStyleMatch.Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SessionsGrid")]
    [InlineData("ConnectionsGrid")]
    [InlineData("LocksGrid")]
    [InlineData("ProcessesGrid")]
    [InlineData("LicensedSessionsGrid")]
    [InlineData("InstalledLicensesGrid")]
    public void Wpf_AllDataGrids_StretchAndAllowHorizontalScroll(string gridName)
    {
        var xaml = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml"));
        var pattern = $"<DataGrid\\s+x:Name=\"{Regex.Escape(gridName)}\"[^>]*>";
        var match = Regex.Match(xaml, pattern, RegexOptions.Singleline);
        Assert.True(match.Success, $"DataGrid {gridName} не найден в ServerMonitorWindow.xaml.");
        var tag = match.Value;

        Assert.Contains("HorizontalAlignment=\"Stretch\"", tag, StringComparison.Ordinal);
        Assert.Contains("VerticalAlignment=\"Stretch\"", tag, StringComparison.Ordinal);
        Assert.Contains("ScrollViewer.HorizontalScrollBarVisibility=\"Auto\"", tag, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_ColumnDrag_AccountsForHorizontalScrollOffset()
    {
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml.cs"));

        Assert.Contains("GetHorizontalScrollOffset(grid)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_TabControl_And_Tables_StretchAndAllowHorizontalScroll()
    {
        var controlsAxaml = ReadProjectFile(Path.Combine("Workspace1C", "Themes", "Controls.axaml"));
        var themeMatch = Regex.Match(
            controlsAxaml,
            "<ControlTheme\\s+x:Key=\"ServerMonitorTabControl\"[^>]*>.*?</ControlTheme>",
            RegexOptions.Singleline);
        Assert.True(themeMatch.Success, "ServerMonitorTabControl не найден в Controls.axaml.");
        Assert.Contains("Property=\"HorizontalContentAlignment\" Value=\"Stretch\"", themeMatch.Value, StringComparison.Ordinal);
        Assert.Contains("Property=\"VerticalContentAlignment\" Value=\"Stretch\"", themeMatch.Value, StringComparison.Ordinal);
        Assert.Contains("Name=\"PART_SelectedContentHost\"", themeMatch.Value, StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment=\"Stretch\"", themeMatch.Value, StringComparison.Ordinal);

        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.Avalonia.cs"));
        Assert.Contains("HorizontalContentAlignment = HorizontalAlignment.Stretch", code, StringComparison.Ordinal);
        Assert.Contains("VerticalContentAlignment = VerticalAlignment.Stretch", code, StringComparison.Ordinal);
        Assert.Contains("HorizontalScrollBarVisibility = ScrollBarVisibility.Auto", code, StringComparison.Ordinal);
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

    private static string ReadProjectFile(string relativePath)
    {
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }
}
