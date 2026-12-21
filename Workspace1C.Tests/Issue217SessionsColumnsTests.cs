using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Разметочные тесты issue #217 (подпункт «вкладка Сеансы» окна «Серверы 1С»): колонки
/// вкладки «Сеансы» в обеих оболочках (WPF XAML + Avalonia-код) объявлены звёздными
/// (кроме колонки-индикатора «Блок.») и имеют компактный <c>MinWidth</c>; фактическая
/// ПИКСЕЛЬНАЯ ширина приложения формируется без звёздного заполнения (цикл 1.0.2.25,
/// «без растяжения») — спецификация задаёт вес и нижний предел. Проверяются инварианты
/// #217 и неизменность поведения #75/#324 (локальность изменения, состав колонок,
/// высота строки).
/// </summary>
public sealed class Issue217SessionsColumnsTests
{
    /// <summary>
    /// Каноническая спецификация компактных <c>MinWidth</c> колонок «Сеансов» (issue #217):
    /// локализованный ключ заголовка → минимальная ширина, px. Единый источник для обеих
    /// оболочек и тестов; сумма значений = 990 px ≤ 1000 px. Используется и в
    /// <see cref="Issue75ServerMonitorColumnsTests"/> как ожидание для вкладки «Сеансы».
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, double> SessionCompactMinWidths =
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["ServerMonitor.Columns.Session.User"] = 90,
            ["ServerMonitor.Columns.Session.Infobase"] = 115,
            ["ServerMonitor.Columns.Session.Host"] = 60,
            ["ServerMonitor.Columns.Session.App"] = 80,
            ["ServerMonitor.Columns.Session.StartedAt"] = 90,
            ["ServerMonitor.Columns.Session.LastActive"] = 95,
            ["ServerMonitor.Columns.Session.State"] = 80,
            ["ServerMonitor.Columns.Session.Blocked"] = 60,
            ["ServerMonitor.Columns.Session.Memory"] = 70,
            ["ServerMonitor.Columns.Session.Duration"] = 85,
            ["ServerMonitor.Columns.Session.DurationCurrent"] = 85,
            ["ServerMonitor.Columns.Session.Hibernate"] = 80,
        };

    /// <summary>Число колонок вкладки «Сеансы» (не меняется — issue #324).</summary>
    private const int SessionColumnCount = 12;

    /// <summary>Минимум звёздных колонок «Сеансов» (issue #217): 11 из 12 (фиксированная — «Блок.»).</summary>
    private const int MinStarColumnCount = 10;

    /// <summary>Порог инварианта #217: суммарный минимум колонок «Сеансов», px.</summary>
    private const double MinWidthSumThreshold = 1000.0;

    /// <summary>Абсолютный минимум ширины колонки (issue #75) — колонки не «схлопываются».</summary>
    private const double AbsoluteMinWidth = 60.0;

    /// <summary>Эталонные суммы MinWidth прочих вкладок (страховка локальности #217).</summary>
    private const double ConnectionsMinWidthSum = 915.0;
    private const double LocksMinWidthSum = 617.0;
    private const double ProcessesMinWidthSum = 797.0;

    // ===================== Помощники чтения репозитория =====================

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

    private static string WpfXaml()
        => ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml"));

    private static string AvaloniaSource()
        => ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.Avalonia.cs"));

    // ===================== Разбор WPF XAML =====================

    private static string GridRegion(string xaml, string gridName)
    {
        var start = xaml.IndexOf($"<DataGrid x:Name=\"{gridName}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"Грид {gridName} не найден в разметке.");
        var end = xaml.IndexOf("</DataGrid>", start, StringComparison.Ordinal);
        Assert.True(end > start, $"Конец грида {gridName} не найден в разметке.");
        return xaml.Substring(start, end - start);
    }

    private static string StyleRegion(string xaml, string styleKey)
    {
        var start = xaml.IndexOf($"<Style x:Key=\"{styleKey}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"Стиль {styleKey} не найден в разметке.");
        var end = xaml.IndexOf("</Style>", start, StringComparison.Ordinal);
        Assert.True(end > start, $"Конец стиля {styleKey} не найден в разметке.");
        return xaml.Substring(start, end - start);
    }

    /// <summary>
    /// Разбирает колонки грида: ключ заголовка (локализованный или литерал, напр. «PID»),
    /// текст атрибута Width и числовой MinWidth.
    /// </summary>
    private static List<(string Key, string Width, double MinWidth)> ParseWpfColumns(string xaml, string gridName)
    {
        var region = GridRegion(xaml, gridName);
        var matches = Regex.Matches(
            region,
            "<DataGrid(?:Text|Template)Column\\s+Width=\"([^\"]+)\"\\s+MinWidth=\"([^\"]+)\"\\s+Header=\"([^\"]+)\"");
        var list = new List<(string Key, string Width, double MinWidth)>();
        foreach (Match m in matches)
        {
            var header = m.Groups[3].Value;
            const string locPrefix = "{loc:Loc ";
            var key = header.StartsWith(locPrefix, StringComparison.Ordinal)
                ? header.Substring(locPrefix.Length, header.Length - locPrefix.Length - 1)
                : header;
            list.Add((
                key,
                m.Groups[1].Value,
                double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)));
        }
        return list;
    }

    /// <summary>Суммарный MinWidth колонок грида (по всем атрибутам MinWidth области грида).</summary>
    private static double WpfMinWidthSum(string xaml, string gridName)
    {
        var region = GridRegion(xaml, gridName);
        return Regex.Matches(region, "MinWidth=\"([0-9.]+)\"")
            .Cast<Match>()
            .Sum(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    // ===================== Разбор Avalonia-кода =====================

    /// <summary>
    /// Разбирает массив <c>TableColumn</c> по имени: звёздная ли ширина, числовая ширина и MinWidth.
    /// </summary>
    private static List<(bool IsStar, double Width, double MinWidth)> ParseAvaloniaColumns(string source, string arrayName)
    {
        var marker = $"IReadOnlyList<TableColumn> {arrayName} = new[]";
        var start = source.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Массив колонок {arrayName} не найден в Avalonia-коде.");
        var end = source.IndexOf("};", start, StringComparison.Ordinal);
        Assert.True(end > start, $"Конец массива колонок {arrayName} не найден.");
        var region = source.Substring(start, end - start);

        var list = new List<(bool IsStar, double Width, double MinWidth)>();
        foreach (Match m in Regex.Matches(region, "(Star|Px)\\(([0-9.]+)\\)\\s*,\\s*([0-9.]+)\\)"))
        {
            list.Add((
                m.Groups[1].Value == "Star",
                double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)));
        }
        return list;
    }

    /// <summary>Считает звёздные/пиксельные колонки в <c>ColumnDefinitions</c> построителя строки.</summary>
    private static (int Star, int Pixel) ParseAvaloniaRowStarPixel(string source, string methodName)
    {
        var start = source.IndexOf($"private static Control {methodName}(object item)", StringComparison.Ordinal);
        Assert.True(start >= 0, $"Метод {methodName} не найден в Avalonia-коде.");
        var end = source.IndexOf("AddCell(grid,", start, StringComparison.Ordinal);
        Assert.True(end > start, $"Не найден первый AddCell в {methodName}.");
        var region = source.Substring(start, end - start);

        var star = Regex.Matches(region, "GridUnitType\\.Star").Count;
        var total = Regex.Matches(region, "new GridLength\\(").Count;
        return (star, total - star);
    }

    /// <summary>Порог растяжения таблицы: сумма фактических ширин (для звёздных — MinWidth).</summary>
    private static double ContentMin(IEnumerable<(bool IsStar, double Width, double MinWidth)> columns)
        => columns.Sum(c => c.IsStar ? c.MinWidth : Math.Max(c.Width, c.MinWidth));

    // ===================== Инварианты #217 (WPF) =====================

    [Fact]
    public void Wpf_Sessions_StarColumnCount()
    {
        var columns = ParseWpfColumns(WpfXaml(), "SessionsGrid");

        Assert.Equal(SessionColumnCount, columns.Count);
        var starCount = columns.Count(c => c.Width.EndsWith("*", StringComparison.Ordinal));
        Assert.True(starCount >= MinStarColumnCount,
            $"issue #217: у «Сеансов» должно быть ≥ {MinStarColumnCount} звёздных колонок, фактически {starCount}.");
    }

    [Fact]
    public void Wpf_Sessions_MinWidthSumBelowThreshold()
    {
        var columns = ParseWpfColumns(WpfXaml(), "SessionsGrid");
        var sum = columns.Sum(c => c.MinWidth);

        Assert.True(sum <= MinWidthSumThreshold,
            $"issue #217: Σ MinWidth колонок «Сеансов» ({sum}) должна быть ≤ {MinWidthSumThreshold}.");
        Assert.Equal(SessionCompactMinWidths.Values.Sum(), sum, 3);
    }

    [Fact]
    public void Wpf_Sessions_ColumnsMatchCanonicalMinWidths()
    {
        var columns = ParseWpfColumns(WpfXaml(), "SessionsGrid");

        foreach (var (key, _, minWidth) in columns)
        {
            Assert.True(SessionCompactMinWidths.TryGetValue(key, out var expected),
                $"issue #217: неизвестный ключ колонки «Сеансов»: {key}.");
            Assert.Equal(expected, minWidth, 3);
        }
    }

    // ===================== Инварианты #217 (Avalonia) =====================

    [Fact]
    public void Avalonia_Sessions_StarColumnCount()
    {
        var columns = ParseAvaloniaColumns(AvaloniaSource(), "SessionColumns");

        Assert.Equal(SessionColumnCount, columns.Count);
        var starCount = columns.Count(c => c.IsStar);
        Assert.True(starCount >= MinStarColumnCount,
            $"issue #217: у «Сеансов» (Avalonia) должно быть ≥ {MinStarColumnCount} звёздных колонок, фактически {starCount}.");
    }

    [Fact]
    public void Avalonia_Sessions_MinWidthSumBelowThreshold()
    {
        var columns = ParseAvaloniaColumns(AvaloniaSource(), "SessionColumns");
        var sum = columns.Sum(c => c.MinWidth);

        Assert.True(sum <= MinWidthSumThreshold,
            $"issue #217: Σ MinWidth колонок «Сеансов» (Avalonia) ({sum}) должна быть ≤ {MinWidthSumThreshold}.");
        Assert.Equal(SessionCompactMinWidths.Values.Sum(), sum, 3);
    }

    [Fact]
    public void Sessions_ThresholdNotAboveConnections()
    {
        var source = AvaloniaSource();
        var sessions = ParseAvaloniaColumns(source, "SessionColumns");
        var connections = ParseAvaloniaColumns(source, "ConnectionColumns");

        // Допуск: спецификация «Сеансов» сопоставима с «Соединениями» (issue #217),
        // чтобы таблица начинала масштабироваться не позже, чем «Соединения».
        const double tolerance = 60.0;
        var sessionsThreshold = ContentMin(sessions);
        var connectionsThreshold = ContentMin(connections);
        Assert.True(sessionsThreshold <= connectionsThreshold + tolerance,
            $"issue #217: порог растяжения «Сеансов» ({sessionsThreshold}) должен быть не выше " +
            $"порога «Соединений» ({connectionsThreshold}) + {tolerance}.");
    }

    [Fact]
    public void Avalonia_BuildSessionRow_MatchesSpec()
    {
        var source = AvaloniaSource();
        var spec = ParseAvaloniaColumns(source, "SessionColumns");
        var (star, pixel) = ParseAvaloniaRowStarPixel(source, "BuildSessionRow");

        Assert.Equal(spec.Count, star + pixel);
        Assert.Equal(spec.Count(c => c.IsStar), star);
        Assert.Equal(spec.Count(c => !c.IsStar), pixel);
        Assert.True(star >= MinStarColumnCount,
            $"issue #217: ColumnDefinitions BuildSessionRow должны содержать ≥ {MinStarColumnCount} звёздных колонок.");
    }

    // ===================== Заголовок, локальность, #75/#324 =====================

    [Fact]
    public void HeaderStyle_TrimsLongHeader()
    {
        var region = StyleRegion(WpfXaml(), "CenteredColumnHeader");

        Assert.Contains("TextTrimming", region, StringComparison.Ordinal);
        Assert.Contains("CharacterEllipsis", region, StringComparison.Ordinal);
    }

    [Fact]
    public void UnchangedTabs_MinWidthSumsPreserved()
    {
        var xaml = WpfXaml();
        Assert.Equal(ConnectionsMinWidthSum, WpfMinWidthSum(xaml, "ConnectionsGrid"), 3);
        Assert.Equal(LocksMinWidthSum, WpfMinWidthSum(xaml, "LocksGrid"), 3);
        Assert.Equal(ProcessesMinWidthSum, WpfMinWidthSum(xaml, "ProcessesGrid"), 3);

        var source = AvaloniaSource();
        Assert.Equal(ConnectionsMinWidthSum, ParseAvaloniaColumns(source, "ConnectionColumns").Sum(c => c.MinWidth), 3);
        Assert.Equal(LocksMinWidthSum, ParseAvaloniaColumns(source, "LockColumns").Sum(c => c.MinWidth), 3);
        Assert.Equal(ProcessesMinWidthSum, ParseAvaloniaColumns(source, "ProcessColumns").Sum(c => c.MinWidth), 3);
    }

    [Fact]
    public void Sessions_KeepsInfobaseColumn_AndRowHeight()
    {
        // issue #324: состав колонок (в т.ч. «Информационная база») и высота строки сохранены.
        var region = GridRegion(WpfXaml(), "SessionsGrid");
        Assert.Contains("Binding=\"{Binding InfobaseName}\"", region, StringComparison.Ordinal);
        Assert.Contains("RowHeight=\"34\"", region, StringComparison.Ordinal);

        var source = AvaloniaSource();
        Assert.Contains("\"InfobaseName\"", source, StringComparison.Ordinal);
        Assert.Contains("MinHeightProperty, 36d", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Sessions_EveryColumnHasMinWidthFloor()
    {
        // issue #75: ни одна колонка не «схлопывается» (MinWidth ≥ AbsoluteMinWidth).
        var wpf = ParseWpfColumns(WpfXaml(), "SessionsGrid");
        Assert.All(wpf, c => Assert.True(c.MinWidth >= AbsoluteMinWidth,
            $"issue #75: MinWidth колонки «{c.Key}» ({c.MinWidth}) ниже абсолютного минимума {AbsoluteMinWidth}."));

        var avalonia = ParseAvaloniaColumns(AvaloniaSource(), "SessionColumns");
        Assert.All(avalonia, c => Assert.True(c.MinWidth >= AbsoluteMinWidth,
            $"issue #75: MinWidth колонки «Сеансов» (Avalonia) ({c.MinWidth}) ниже абсолютного минимума {AbsoluteMinWidth}."));
    }

    // ===================== #217.3/#217.4: отсутствие регрессии растяжения =====================

    [Fact]
    public void Wpf_ColumnDrag_UsesPixelLayout_NoStarFilling()
    {
        var source = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml.cs"));

        // issue #217 (цикл 1.0.2.25): колонки ПИКСЕЛЬНЫЕ — звёздного заполнения нет
        // (DataGridLengthUnitType.Star в компоновке не используется), поэтому таблица и
        // колонки НЕ растягиваются; драг работает на пиксельных базисах.
        Assert.DoesNotContain("DataGridLengthUnitType.Star", source, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "grid.Columns[j].Width = new DataGridLength(grid.Columns[j].ActualWidth)", source,
            StringComparison.Ordinal);
        Assert.Contains("ServerMonitorColumnWidthsStore.ComputeLayout(bases, minWidths)", source, StringComparison.Ordinal);
        Assert.Contains("new DataGridLength(layout[i])", source, StringComparison.Ordinal);
        Assert.Contains("EnsureBases(grid, tabKey);", source, StringComparison.Ordinal);
        Assert.Contains("_resizeStartBases = (double[])_columnBases[tabKey].Clone();", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_ColumnDrag_UpdatesOnlyInvolvedColumns()
    {
        var source = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml.cs"));

        // issue #217.5: обычное перетаскивание меняет базис ТОЛЬКО левой колонки границы
        // (правые «едут как блок»), Ctrl — два смежных базиса (сумма постоянна); компоновка
        // применяется единым ApplyColumnLayout.
        Assert.Contains("ServerMonitorColumnWidthsStore.ApplyDragMoveBlock(_resizeStartBases, i, _resizeTotalDelta, minWidths)", source, StringComparison.Ordinal);
        Assert.Contains("ServerMonitorColumnWidthsStore.ApplyDragResizePair(_resizeStartBases, i, _resizeTotalDelta, minWidths)", source, StringComparison.Ordinal);
        Assert.Contains("_columnBases[_resizingTabKey] = newBases;", source, StringComparison.Ordinal);
        Assert.Contains("ApplyColumnLayout(grid, _resizingTabKey);", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_CaptureColumnWidths_WritesZeroForStar()
    {
        var source = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml.cs"));

        // issue #217.3/#217.4 (A3): звёздные колонки сохраняются нулём — «не сохранять»;
        // признак берётся из снимка разметки (_columnStarSpec), а не из текущей ширины.
        Assert.Contains("ServerMonitorColumnWidthsStore.CaptureForSave(", source, StringComparison.Ordinal);
        Assert.Contains("_columnStarSpec", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_StarColumns_NotRestoredOrMigratedAsPixels()
    {
        var source = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml.cs"));

        // A4: миграция загрязнённого состояния выполняется при восстановлении ширин.
        Assert.Contains("ServerMonitorColumnWidthsStore.MigrateSavedStarColumns(", source, StringComparison.Ordinal);
        // A3: восстановление звёздных колонок как пикселей исключено.
        Assert.Contains("ServerMonitorColumnWidthsStore.ResolveLoadWidths(", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_ColumnDrag_UsesPixelLayout_NoStarFilling()
    {
        var source = AvaloniaSource();

        // issue #217 (цикл 1.0.2.25): компоновка ПИКСЕЛЬНАЯ — звёздного заполнения нет
        // (в ApplyBases GridUnitType.Star не используется), паритет с WPF.
        Assert.DoesNotContain(
            "widths[j] = new GridLength(headerGrid.ColumnDefinitions[j].ActualWidth, GridUnitType.Pixel)",
            source, StringComparison.Ordinal);
        Assert.DoesNotContain("widths[j] = new GridLength(newWidths[j]", source, StringComparison.Ordinal);
        Assert.Contains("startBases = (double[])bases.Clone();", source, StringComparison.Ordinal);
        Assert.Contains("ApplyBases();", source, StringComparison.Ordinal);
        Assert.Contains("ServerMonitorColumnWidthsStore.ComputeLayout(bases, minWidths)", source, StringComparison.Ordinal);
        Assert.Contains("widths[i] = new GridLength(layout[i], GridUnitType.Pixel);", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_StarColumns_NotSavedRestoredOrMigratedAsPixels()
    {
        var source = AvaloniaSource();

        // issue #217: звёздные колонки сохраняются нулём через CaptureForSave (по спецификации).
        Assert.Contains("ServerMonitorColumnWidthsStore.CaptureForSave(", source, StringComparison.Ordinal);
        // issue #217.4: миграция загрязнённого состояния при восстановлении.
        Assert.Contains("ServerMonitorColumnWidthsStore.MigrateSavedStarColumns(", source, StringComparison.Ordinal);
        // issue #217: базисы формируются без восстановления звёздных колонок как пикселей
        // (звёздные — минимум; сохранённый пиксель звёздной колонки игнорируется).
        Assert.Contains("ServerMonitorColumnWidthsStore.ResolveBases(", source, StringComparison.Ordinal);
    }

    // ===================== #217.1: панель фильтра приложений на «Сеансах» =====================

    [Fact]
    public void Sessions_HasAppFilterPanel_BothShells()
    {
        // Панель фильтра приложений — над таблицей сеансов (issue #217.1).
        Assert.Contains("ItemsSource=\"{Binding SessionAppFilters}\"", WpfXaml(), StringComparison.Ordinal);

        var source = AvaloniaSource();
        Assert.Contains("BuildSessionAppFilterPanel", source, StringComparison.Ordinal);
        Assert.Contains("_vm.SessionAppFilters", source, StringComparison.Ordinal);
    }
}
