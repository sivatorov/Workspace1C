using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #201 «Поиск по настройкам»: страж структуры UI. Полноценные UI-тесты
/// недоступны (WPF/Avalonia требуют реального окна), поэтому проверяются
/// разметка WPF, код навигации WPF/Avalonia и локализация RU/EN, а также
/// согласованность каталога поиска с именами контролов и вкладок.
/// </summary>
public sealed class Issue201SettingsSearchUiTests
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

    private static string ReadSource(params string[] parts)
    {
        var relativePath = Path.Combine(parts);
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }

    private static string WpfXaml() => ReadSource("Workspace1C", "Views", "SettingsWindow.xaml");
    private static string WpfSearchCode() => ReadSource("Workspace1C", "Views", "SettingsWindow.Search.cs");
    private static string AvaloniaCode() => ReadSource("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");
    private static string AvaloniaSearchCode() => ReadSource("Workspace1C", "Views", "SettingsWindow.Avalonia.Search.cs");

    // ===================== WPF: поле поиска и список совпадений =====================

    [Fact]
    public void Wpf_HasSearchBox_ResultsListAndPopup()
    {
        var xaml = WpfXaml();
        Assert.Contains("x:Name=\"SettingsSearchBox\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"SettingsSearchResultsList\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"SettingsSearchPopup\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"SettingsSearchNoResults\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_SearchBoxWiresTextChangedAndSelection()
    {
        var xaml = WpfXaml();
        Assert.Contains("TextChanged=\"OnSettingsSearchTextChanged\"", xaml, StringComparison.Ordinal);
        Assert.Contains("SelectionChanged=\"OnSettingsSearchResultSelected\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_SearchCode_UsesSharedFilterAndNavigates()
    {
        var code = WpfSearchCode();
        Assert.Contains("SettingsSearchFilter.Search", code, StringComparison.Ordinal);
        Assert.Contains("SettingsSearchIndex.Targets", code, StringComparison.Ordinal);
        Assert.Contains("NavigateToSearchTarget", code, StringComparison.Ordinal);
        Assert.Contains("SettingsTabs.SelectedItem", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_TopTabsAreNamed()
    {
        var xaml = WpfXaml();
        foreach (var name in new[]
                 {
                     "TabGeneralItem", "TabDisplayItem", "TabThemesItem", "TabAppearanceItem",
                     "TabHotkeysItem", "TabUtilitiesMenuItem", "TabPlatformsItem", "TabIbasesItem",
                     "TabBasesItem", "TabLoggingItem", "TabAboutItem"
                 })
        {
            Assert.Contains($"x:Name=\"{name}\"", xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Wpf_SubTabControlsAreNamed()
    {
        var xaml = WpfXaml();
        Assert.Contains("x:Name=\"GeneralSubTabs\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"DisplaySubTabs\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"BasesSubTabs\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_EveryTargetTopTab_HasNamedTabItem()
    {
        var xaml = WpfXaml();
        var topTabNames = SettingsSearchIndex.Targets.Values
            .Select(t => t.TopTabName)
            .Distinct(StringComparer.Ordinal);

        foreach (var name in topTabNames)
            Assert.Contains($"x:Name=\"{name}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_EverySubTabControlName_HasNamedControl()
    {
        var xaml = WpfXaml();
        var subNames = SettingsSearchIndex.Targets.Values
            .Where(t => t.SubTabControlName != null)
            .Select(t => t.SubTabControlName!)
            .Distinct(StringComparer.Ordinal);

        foreach (var name in subNames)
            Assert.Contains($"x:Name=\"{name}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_EveryCatalogControl_HasXNameInMarkup()
    {
        var xaml = WpfXaml();
        foreach (var entry in SettingsSearchIndex.Entries)
            Assert.Contains($"x:Name=\"{entry.Id}\"", xaml, StringComparison.Ordinal);
    }

    // ===================== Avalonia: тот же поиск и навигация =====================

    [Fact]
    public void Avalonia_HasSearchBarBuilder()
    {
        var code = AvaloniaSearchCode();
        Assert.Contains("BuildSettingsSearchBar", code, StringComparison.Ordinal);
        Assert.Contains("Settings.Search.Placeholder", code, StringComparison.Ordinal);
        Assert.Contains("SettingsSearchFilter.Search", code, StringComparison.Ordinal);
        Assert.Contains("SettingsSearchIndex.Targets", code, StringComparison.Ordinal);
        Assert.Contains("NavigateToSearchTarget", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_BuildRoot_InsertsSearchBarAndRows()
    {
        var code = AvaloniaCode();
        Assert.Contains("BuildSettingsSearchBar()", code, StringComparison.Ordinal);
        // Строка поиска — верхняя (row 0), вкладки — в средней строке.
        Assert.Contains("Grid.SetRow(settingsSearchBar, 0)", code, StringComparison.Ordinal);
        Assert.Contains("Grid.SetRow(tabs, 1)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_CapturesTabReferences()
    {
        var code = AvaloniaCode();
        foreach (var field in new[]
                 {
                     "_tabGeneral = tabGeneral", "_tabDisplay = tabDisplay", "_tabThemes = tabThemes",
                     "_tabAppearance = tabAppearance", "_tabHotkeys = tabHotkeys",
                     "_tabUtilitiesMenu = tabUtilitiesMenu", "_tabPlatforms = tabPlatforms",
                     "_tabIbases = tabIbases", "_tabBases = tabBases", "_tabLogging = tabLogging",
                     "_tabAbout = tabAbout", "_generalSubTabs = generalTabs", "_basesSubTabs = basesTabs",
                     "_behaviorSubTabs = behaviorTabs"
                 })
        {
            Assert.Contains(field, code, StringComparison.Ordinal);
        }
    }

    // ===================== WPF: навигация на 3 уровня (issue #201) =====================

    [Fact]
    public void Wpf_Markup_HasBehaviorSubTabs()
    {
        var xaml = WpfXaml();
        Assert.Contains("x:Name=\"BehaviorSubTabs\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_EveryNestedSubTabControlName_HasNamedControl()
    {
        var xaml = WpfXaml();
        var nestedNames = SettingsSearchIndex.Targets.Values
            .Where(t => t.NestedSubTabControlName != null)
            .Select(t => t.NestedSubTabControlName!)
            .Distinct(StringComparer.Ordinal);

        Assert.NotEmpty(nestedNames);
        foreach (var name in nestedNames)
            Assert.Contains($"x:Name=\"{name}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_Navigation_UsesNestedSubTab()
    {
        var code = WpfSearchCode();
        Assert.Contains("NestedSubTabControlName", code, StringComparison.Ordinal);
        Assert.Contains("NestedSubTabIndex", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_ItemTemplate_BindsFullPath()
    {
        var xaml = WpfXaml();
        Assert.Contains("Text=\"{Binding Path}\"", xaml, StringComparison.Ordinal);
    }

    // ===================== Avalonia: навигация на 3 уровня (issue #201) =====================

    [Fact]
    public void Avalonia_ResolvesNestedSubTab()
    {
        var code = AvaloniaSearchCode();
        Assert.Contains("ResolveNestedSubTab", code, StringComparison.Ordinal);
        Assert.Contains("_behaviorSubTabs", code, StringComparison.Ordinal);
        Assert.Contains("NestedSubTabIndex", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_ItemTemplate_BindsFullPath()
    {
        var code = AvaloniaSearchCode();
        Assert.Contains("item.Path", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_ResolveTopTab_CoversEveryTarget()
    {
        var code = AvaloniaSearchCode();
        foreach (var name in SettingsSearchIndex.Targets.Values
                     .Select(t => t.TopTabName)
                     .Distinct(StringComparer.Ordinal))
        {
            Assert.Contains($"\"{name}\"", code, StringComparison.Ordinal);
        }
    }

    // ===================== Локализация RU/EN =====================

    [Theory]
    [InlineData("ru")]
    [InlineData("en")]
    public void Localization_HasSearchKeys(string language)
    {
        var json = ReadSource("Workspace1C", "Localization", "Languages", $"{language}.json");
        Assert.Contains("\"Settings.Search.Placeholder\":", json, StringComparison.Ordinal);
        Assert.Contains("\"Settings.Search.NoResults\":", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Localization_PlaceholderValues_AreHumanReadable()
    {
        var ru = ReadSource("Workspace1C", "Localization", "Languages", "ru.json");
        var en = ReadSource("Workspace1C", "Localization", "Languages", "en.json");
        Assert.Contains("\"Settings.Search.Placeholder\": \"Поиск по настройкам", ru, StringComparison.Ordinal);
        Assert.Contains("\"Settings.Search.Placeholder\": \"Search settings", en, StringComparison.Ordinal);
        Assert.Contains("\"Settings.Search.NoResults\": \"Ничего не найдено\"", ru, StringComparison.Ordinal);
        Assert.Contains("\"Settings.Search.NoResults\": \"Nothing found\"", en, StringComparison.Ordinal);
    }
}
