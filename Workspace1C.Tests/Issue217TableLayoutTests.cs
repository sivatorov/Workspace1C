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

    [Fact]
    public void Wpf_LicensesGrids_ConnectedToUnifiedColumnMechanism()
    {
        // issue #217 (follow-up после 1.0.2.26): обе таблицы вкладки «Лицензии»
        // подключены к тому же единому механизму колонок, что и остальные вкладки.
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml.cs"));

        Assert.Contains("ApplySavedWidths(LicensedSessionsGrid, ServerMonitorColumnWidthsStore.LicensedSessionsKey);", code, StringComparison.Ordinal);
        Assert.Contains("ApplySavedWidths(InstalledLicensesGrid, ServerMonitorColumnWidthsStore.InstalledLicensesKey);", code, StringComparison.Ordinal);
        Assert.Contains("AttachColumnWidthTracking(LicensedSessionsGrid, ServerMonitorColumnWidthsStore.LicensedSessionsKey);", code, StringComparison.Ordinal);
        Assert.Contains("AttachColumnWidthTracking(InstalledLicensesGrid, ServerMonitorColumnWidthsStore.InstalledLicensesKey);", code, StringComparison.Ordinal);
        Assert.Contains("CaptureColumnWidths(LicensedSessionsGrid, ServerMonitorColumnWidthsStore.LicensedSessionsKey);", code, StringComparison.Ordinal);
        Assert.Contains("CaptureColumnWidths(InstalledLicensesGrid, ServerMonitorColumnWidthsStore.InstalledLicensesKey);", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_LicensesGrids_ConnectedToUnifiedColumnMechanism()
    {
        // issue #217 (follow-up после 1.0.2.26): в Avalonia обе таблицы вкладки «Лицензии»
        // используют BuildSortableTable и ключи LicensedSessionsKey/InstalledLicensesKey.
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.Avalonia.cs"));

        Assert.Contains("tabKey: ServerMonitorColumnWidthsStore.LicensedSessionsKey", code, StringComparison.Ordinal);
        Assert.Contains("tabKey: ServerMonitorColumnWidthsStore.InstalledLicensesKey", code, StringComparison.Ordinal);

        var listStart = code.IndexOf("private Control BuildLicenseList<T>(", StringComparison.Ordinal);
        Assert.True(listStart >= 0, "Метод BuildLicenseList не найден в ServerMonitorWindow.Avalonia.cs.");
        var listEnd = code.IndexOf("private static string FormatCell(", listStart, StringComparison.Ordinal);
        Assert.True(listEnd > listStart, "Конец BuildLicenseList не найден.");
        var listBody = code.Substring(listStart, listEnd - listStart);

        Assert.Contains("BuildSortableTable(", listBody, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_EmptyGridScrollExtent_SyncedWithTotalColumnsWidth()
    {
        // issue #217 (follow-up после 1.0.2.26): при Items.Count == 0 ItemsPresenter внутри
        // DG_ScrollViewer синхронизируется с суммой ширин видимых колонок.
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml.cs"));

        Assert.Contains("internal static void SyncEmptyGridScrollExtent(DataGrid grid)", code, StringComparison.Ordinal);
        Assert.Contains("FindVisualChild<ItemsPresenter>(scrollViewer)", code, StringComparison.Ordinal);
        Assert.Contains("itemsPresenter.MinWidth = targetWidth;", code, StringComparison.Ordinal);
        Assert.Contains("ServerMonitorColumnWidthsStore.ComputeTotalColumnsWidth(widths)", code, StringComparison.Ordinal);
        Assert.Contains("grid.SizeChanged += (_, _) => SyncEmptyGridScrollExtent(grid);", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_EmptyGridScrollExtent_UsesComputeTotalColumnsWidth()
    {
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.Avalonia.cs"));

        Assert.Contains("ServerMonitorColumnWidthsStore.ComputeTotalColumnsWidth(effective)", code, StringComparison.Ordinal);
        Assert.Contains("tableLayout.MinWidth = Math.Max(contentMinWidth, tableScroll.Viewport.Width);", code, StringComparison.Ordinal);
    }

#if !LINUX
    [Fact]
    public void Wpf_ComputeGridColumnsTotalWidth_TracksVisibleColumns_AndResizesOnEmptyGrid()
    {
        Exception? threadEx = null;
        double initialTotal = 0;
        double expandedTotal = 0;
        double shrunkTotal = 0;

        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                var grid = new System.Windows.Controls.DataGrid();
                grid.Columns.Add(new System.Windows.Controls.DataGridTextColumn
                {
                    Width = new System.Windows.Controls.DataGridLength(120),
                    MinWidth = 80
                });
                grid.Columns.Add(new System.Windows.Controls.DataGridTextColumn
                {
                    Width = new System.Windows.Controls.DataGridLength(200),
                    MinWidth = 100
                });
                grid.Columns.Add(new System.Windows.Controls.DataGridTextColumn
                {
                    Width = new System.Windows.Controls.DataGridLength(150),
                    MinWidth = 90,
                    Visibility = System.Windows.Visibility.Collapsed
                });

                // Пустая таблица (Items.Count == 0): сумма считается по видимым колонкам.
                Assert.Empty(grid.Items);
                initialTotal = ServerMonitorWindow.ComputeGridColumnsTotalWidth(grid);

                // Расширяем колонку за правый край (имитация drag).
                grid.Columns[1].Width = new System.Windows.Controls.DataGridLength(450);
                expandedTotal = ServerMonitorWindow.ComputeGridColumnsTotalWidth(grid);

                // Сужаем колонку обратно.
                grid.Columns[1].Width = new System.Windows.Controls.DataGridLength(110);
                shrunkTotal = ServerMonitorWindow.ComputeGridColumnsTotalWidth(grid);
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(threadEx);
        Assert.Equal(320.0, initialTotal, 3);
        Assert.Equal(570.0, expandedTotal, 3);
        Assert.Equal(230.0, shrunkTotal, 3);
    }
#endif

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
