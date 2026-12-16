using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты follow-up подпунктов issue #217 (цикл 1.0.2.20):
/// <list type="bullet">
/// <item>217.B — персистентность размера окна «Серверы 1С» и настроек автообновления
/// (<see cref="AppSettings"/>, <see cref="WindowSizeStore"/>);</item>
/// <item>217.C — отдельная кисть рамки карточки диагностики с контрастом ≥ 3:1.</item>
/// </list>
/// Разметочные проверки читают исходники из репозитория (как Issue71SettingsWindowLayoutTests)
/// и поэтому работают на обеих платформах без запуска UI.
/// </summary>
public sealed class Issue217FollowupTests : IDisposable
{
    private readonly string _tempDir;

    public Issue217FollowupTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "cm_i217_followup_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Игнорируем: каталог мог быть занят или уже удалён.
        }
    }

    // ---------- 217.B: AppSettings ----------

    [Fact]
    public void AppSettings_NormalizeForLoad_DefaultsAutoRefreshIntervalToFive()
    {
        var settings = new AppSettings { ServerMonitorAutoRefreshIntervalSeconds = 0 };

        settings.NormalizeForLoad();

        Assert.Equal(5, settings.ServerMonitorAutoRefreshIntervalSeconds);
    }

    [Fact]
    public void AppSettings_NormalizeForLoad_NegativeIntervalBecomesFive()
    {
        var settings = new AppSettings { ServerMonitorAutoRefreshIntervalSeconds = -7 };

        settings.NormalizeForLoad();

        Assert.Equal(5, settings.ServerMonitorAutoRefreshIntervalSeconds);
    }

    [Fact]
    public void AppSettings_NewProfile_AutoRefreshEnabledByDefault()
    {
        // Поведение первого запуска без данных не меняется: переключатель включён
        // (дефолт ServerMonitorViewModel.IsAutoRefreshEnabled).
        Assert.True(new AppSettings().ServerMonitorAutoRefreshEnabled);
    }

    [Fact]
    public void AppSettings_ServerMonitorSettings_SurviveSaveAndLoad()
    {
        var repo = new InfobaseRepository(directory: _tempDir);
        repo.SaveSettings(new AppSettings
        {
            ServerMonitorWindowWidth = 1300,
            ServerMonitorWindowHeight = 720,
            ServerMonitorAutoRefreshEnabled = false,
            ServerMonitorAutoRefreshIntervalSeconds = 30
        });

        var loaded = repo.LoadSettings();

        Assert.Equal(1300, loaded.ServerMonitorWindowWidth);
        Assert.Equal(720, loaded.ServerMonitorWindowHeight);
        Assert.False(loaded.ServerMonitorAutoRefreshEnabled);
        Assert.Equal(30, loaded.ServerMonitorAutoRefreshIntervalSeconds);
    }

    [Fact]
    public void AppSettings_NewProfile_SurvivesSaveAndLoad_WithSafeDefaults()
    {
        var repo = new InfobaseRepository(directory: _tempDir);
        repo.SaveSettings(new AppSettings());

        var loaded = repo.LoadSettings();

        // 0 = «не задано» (окно откроется со стартовым размером), автообновление включено,
        // интервал нормализован к значению по умолчанию 5 с.
        Assert.Equal(0, loaded.ServerMonitorWindowWidth);
        Assert.Equal(0, loaded.ServerMonitorWindowHeight);
        Assert.True(loaded.ServerMonitorAutoRefreshEnabled);
        Assert.Equal(5, loaded.ServerMonitorAutoRefreshIntervalSeconds);
    }

    // ---------- 217.B: WindowSizeStore ----------

    [Fact]
    public void WindowSizeStore_ServerMonitor_ReportsZeroAsNotSet()
    {
        var settings = new AppSettings();

        Assert.Equal(0, WindowSizeStore.SavedWidth(settings, WindowSizeStore.StoredWindowKind.ServerMonitor));
        Assert.Equal(0, WindowSizeStore.SavedHeight(settings, WindowSizeStore.StoredWindowKind.ServerMonitor));
    }

    [Fact]
    public void WindowSizeStore_ServerMonitor_SavesAndReportsSize()
    {
        var settings = new AppSettings();

        WindowSizeStore.SaveSize(settings, WindowSizeStore.StoredWindowKind.ServerMonitor, 1300, 720);

        Assert.Equal(1300, settings.ServerMonitorWindowWidth);
        Assert.Equal(720, settings.ServerMonitorWindowHeight);
        Assert.Equal(1300, WindowSizeStore.SavedWidth(settings, WindowSizeStore.StoredWindowKind.ServerMonitor));
        Assert.Equal(720, WindowSizeStore.SavedHeight(settings, WindowSizeStore.StoredWindowKind.ServerMonitor));
    }

    [Fact]
    public void WindowSizeStore_ServerMonitor_InvalidSizeDoesNotOverwrite()
    {
        var settings = new AppSettings();
        WindowSizeStore.SaveSize(settings, WindowSizeStore.StoredWindowKind.ServerMonitor, 1300, 720);

        WindowSizeStore.SaveSize(settings, WindowSizeStore.StoredWindowKind.ServerMonitor, double.NaN, 0);

        Assert.Equal(1300, settings.ServerMonitorWindowWidth);
        Assert.Equal(720, settings.ServerMonitorWindowHeight);
    }

    [Fact]
    public void WindowSizeStore_ApplyMin_ClampsSmallServerMonitorSize()
    {
        // Сохранённый «слишком малый» размер зажимается к минимуму окна (MinWidth 1120,
        // MinHeight 560); 0/отрицательное — «не задано» (стартовый размер из разметки).
        Assert.Equal(1120, WindowSizeStore.ApplyMin(500, 1120));
        Assert.Equal(560, WindowSizeStore.ApplyMin(500, 560));
        Assert.Equal(0, WindowSizeStore.ApplyMin(0, 1120));
        Assert.Equal(0, WindowSizeStore.ApplyMin(-5, 560));
    }

    // ---------- 217.B: обе оболочки восстанавливают/сохраняют ----------

    [Fact]
    public void ServerMonitorWindow_Wpf_RestoresAndSavesSizeAndAutoRefresh()
    {
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml.cs"));

        Assert.Contains("WindowSizeStore.ApplyMin(settings.ServerMonitorWindowWidth, MinWidth)", code, StringComparison.Ordinal);
        Assert.Contains("WindowSizeStore.ApplyMin(settings.ServerMonitorWindowHeight, MinHeight)", code, StringComparison.Ordinal);
        Assert.Contains("ServerMonitorViewModel.SnapAutoRefreshIntervalSeconds(", code, StringComparison.Ordinal);
        Assert.Contains("_vm.IsAutoRefreshEnabled = settings.ServerMonitorAutoRefreshEnabled", code, StringComparison.Ordinal);
        Assert.Contains("WindowSizeStore.SaveSize(_windowSettings, WindowSizeStore.StoredWindowKind.ServerMonitor,", code, StringComparison.Ordinal);
        Assert.Contains("_windowSettings.ServerMonitorAutoRefreshEnabled = autoRefreshEnabled", code, StringComparison.Ordinal);
        Assert.Contains("_windowSettings.ServerMonitorAutoRefreshIntervalSeconds = autoRefreshInterval", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ServerMonitorWindow_Avalonia_RestoresAndSavesSizeAndAutoRefresh()
    {
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.Avalonia.cs"));

        Assert.Contains("WindowSizeStore.ApplyMin(settings.ServerMonitorWindowWidth, MinWidth)", code, StringComparison.Ordinal);
        Assert.Contains("WindowSizeStore.ApplyMin(settings.ServerMonitorWindowHeight, MinHeight)", code, StringComparison.Ordinal);
        Assert.Contains("ServerMonitorViewModel.SnapAutoRefreshIntervalSeconds(", code, StringComparison.Ordinal);
        Assert.Contains("_vm.IsAutoRefreshEnabled = settings.ServerMonitorAutoRefreshEnabled", code, StringComparison.Ordinal);
        Assert.Contains("WindowSizeStore.SaveSize(_windowSettings, WindowSizeStore.StoredWindowKind.ServerMonitor,", code, StringComparison.Ordinal);
        Assert.Contains("_windowSettings.ServerMonitorAutoRefreshEnabled = autoRefreshEnabled", code, StringComparison.Ordinal);
        Assert.Contains("_windowSettings.ServerMonitorAutoRefreshIntervalSeconds = autoRefreshInterval", code, StringComparison.Ordinal);
    }

    // ---------- 217.C: кисть рамки карточки диагностики ----------

    public static IEnumerable<object[]> Themes => new[]
    {
        new object[] { "LightTheme.xaml" },
        new object[] { "LightTheme.axaml" },
        new object[] { "DarkTheme.xaml" },
        new object[] { "DarkTheme.axaml" }
    };

    [Theory]
    [MemberData(nameof(Themes))]
    public void Theme_DefinesCardBorderBrushAndColor(string themeFile)
    {
        var xaml = ReadThemeFile(themeFile);

        Assert.Matches("<Color x:Key=\"CardBorderColor\">#[0-9A-Fa-f]{6}</Color>", xaml);
        Assert.Matches(
            "<SolidColorBrush x:Key=\"CardBorderBrush\"\\s+Color=\"\\{DynamicResource CardBorderColor\\}\"",
            xaml);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void CardBorderColor_MeetsNonTextContrast_OnCardBackground(string themeFile)
    {
        // WCAG 1.4.11 Non-text Contrast: рамка карточки должна контрастировать с фоном
        // карточки не менее 3:1 (в 1.0.2.19 BorderBrushColor давал ≈1.4:1 в тёмной теме).
        var xaml = ReadThemeFile(themeFile);
        var border = ReadThemeColor(xaml, "CardBorderColor");
        var card = ReadThemeColor(xaml, "CardBackgroundColor");

        var ratio = ColorScheme.ContrastRatio(border, card);

        Assert.True(ratio >= 3.0,
            $"{themeFile}: CardBorderColor {border} на CardBackgroundColor {card} " +
            $"даёт {ratio:F2}:1 — требуется ≥ 3:1 (WCAG 1.4.11).");
    }

    [Fact]
    public void NetworkDiagnosticsCard_UsesCardBorderBrush_WpfAndAvalonia()
    {
        var wpf = ReadProjectFile(Path.Combine("Workspace1C", "Views", "NetworkDiagnosticsWindow.xaml"));
        Assert.Contains("BorderBrush=\"{DynamicResource CardBorderBrush}\"", wpf, StringComparison.Ordinal);

        var avalonia = ReadProjectFile(Path.Combine("Workspace1C", "Views", "NetworkDiagnosticsWindow.Avalonia.cs"));
        Assert.Contains(
            "ThemeBrushes.Bind(hostCard, Border.BorderBrushProperty, \"CardBorderBrush\")",
            avalonia, StringComparison.Ordinal);
    }

    // ---------- helpers ----------

    private static string ReadThemeFile(string themeFile)
        => ReadProjectFile(Path.Combine("Workspace1C", "Themes", themeFile));

    private static string ReadThemeColor(string xaml, string key)
    {
        var match = Regex.Match(xaml, $"<Color x:Key=\"{Regex.Escape(key)}\">(#[0-9A-Fa-f]{{6,8}})</Color>");
        Assert.True(match.Success, $"В словаре темы не найден цвет {key}.");
        return match.Groups[1].Value;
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
