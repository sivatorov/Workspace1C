using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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

    // ===================== Issue #201: XAML → каталог (обратный страж) =====================

    /// <summary>
    /// Явный allow-list интерактивных контролов XAML, которые НЕ являются
    /// самостоятельными настройками поиска: поле поиска, предпросмотры
    /// (производные), поля учётных данных (задаются модально, каталог
    /// представляет раздел одной записью <c>CommonEnterprisePromptRadio</c>)
    /// и фиксированная (неактивная) колонка «Название».
    /// Каждое имя здесь обязано существовать в XAML, но НЕ обязано быть в каталоге.
    /// </summary>
    private static readonly HashSet<string> NonSettingInteractiveAllowList = new(StringComparer.Ordinal)
    {
        // Сам поиск по настройкам.
        "SettingsSearchBox",
        // Предпросмотры (производные значения, не сохраняются как настройка).
        "ComConnectorPreviewVersionBox",
        "ComConnectorPreviewResultBox",
        "ElementComboBox",
        "PreviewTextField",
        // Поля учётных данных «Общей авторизации»: задаются модально;
        // раздел представлен одной записью каталога CommonEnterprisePromptRadio.
        "CommonEnterpriseCredentialsRadio",
        "CommonEnterpriseOsRadio",
        "CommonEnterpriseUserBox",
        "CommonEnterprisePasswordBox",
        "CommonConfiguratorPromptRadio",
        "CommonConfiguratorCredentialsRadio",
        "CommonConfiguratorOsRadio",
        "CommonConfiguratorUserBox",
        "CommonConfiguratorPasswordBox",
        // Фиксированная (неактивная) колонка «Название» — не пользовательская настройка.
        "ShowNameColumnCheck",
    };

    /// <summary>Элементы разметки, считающиеся интерактивными настройками.</summary>
    private static readonly string[] InteractiveElementNames =
    {
        "CheckBox", "ComboBox", "HotkeyBox", "PasswordBox", "RadioButton", "Slider", "TextBox", "ToggleButton",
    };

    private static IEnumerable<string> ExtractInteractiveSettingNames(string xaml)
    {
        // Комментарии вырезаем, чтобы закомментированные контролы не попадали в выборку.
        var withoutComments = Regex.Replace(xaml, "<!--.*?-->", string.Empty, RegexOptions.Singleline);
        var pattern =
            "<(?:\\w+:)?(" + string.Join("|", InteractiveElementNames) + ")\\b[^>]*?x:Name=\"(?<name>[A-Za-z0-9_]+)\"";
        // [^>] включает перевод строки, поэтому тег с x:Name на следующей строке тоже находится.
        foreach (Match match in Regex.Matches(withoutComments, pattern))
            yield return match.Groups["name"].Value;
    }

    /// <summary>
    /// Обратный страж (issue #201): каждая интерактивная настройка разметки
    /// должна либо присутствовать в каталоге поиска, либо быть явно перечислена
    /// в allow-list. Гарантирует, что ни одна реальная настройка не выпадет из поиска.
    /// </summary>
    [Fact]
    public void EveryXamlSetting_IsInCatalogOrAllowList()
    {
        var xaml = WpfXaml();
        var catalogIds = new HashSet<string>(
            SettingsSearchIndex.Entries.Select(e => e.Id), StringComparer.Ordinal);

        var missing = ExtractInteractiveSettingNames(xaml)
            .Distinct(StringComparer.Ordinal)
            .Where(name => !catalogIds.Contains(name) && !NonSettingInteractiveAllowList.Contains(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.True(missing.Count == 0,
            "Интерактивные настройки XAML отсутствуют и в каталоге поиска, и в allow-list: " +
            string.Join(", ", missing));
    }

    /// <summary>Allow-list не должен содержать «мёртвых» имён — каждое обязано быть в XAML.</summary>
    [Fact]
    public void AllowList_Entries_ExistInXaml()
    {
        var xaml = WpfXaml();
        foreach (var name in NonSettingInteractiveAllowList)
            Assert.Contains($"x:Name=\"{name}\"", xaml, StringComparison.Ordinal);
    }

    /// <summary>Поле поиска по настройкам есть и в Avalonia-оболочке (общий каталог).</summary>
    [Fact]
    public void Avalonia_SearchBar_PlaceholderAndSharedCatalog()
    {
        var code = AvaloniaSearchCode();
        Assert.Contains("SettingsSearchIndex.Entries", code, StringComparison.Ordinal);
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
