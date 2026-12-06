using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #201 «Поиск по настройкам»: чистая логика каталога и фильтра
/// (<see cref="SettingsSearchIndex"/>/<see cref="SettingsSearchFilter"/>).
/// Проверяются: RU/EN заголовки, синонимы-ключевые слова, пустой запрос,
/// отсутствие совпадений и ранжирование по релевантности.
/// </summary>
public sealed class Issue201SettingsSearchTests
{
    // ===================== Вспомогательные методы =====================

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

    private static Dictionary<string, string> LoadLanguageStrings(string code)
    {
        var path = Path.Combine(FindRepoRoot(), "Workspace1C", "Localization", "Languages", $"{code}.json");
        Assert.True(File.Exists(path), $"Файл языка не найден: {path}");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var strings = document.RootElement.GetProperty("strings");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in strings.EnumerateObject())
            result[property.Name] = property.Value.GetString() ?? string.Empty;
        return result;
    }

    /// <summary>Резолвер заголовков по реальным RU/EN словарям (не зависит от текущего языка UI).</summary>
    private static Func<string, IEnumerable<string>> RuEnResolver()
    {
        var ru = LoadLanguageStrings("ru");
        var en = LoadLanguageStrings("en");
        return key => new[]
        {
            ru.TryGetValue(key, out var r) ? r : key,
            en.TryGetValue(key, out var e) ? e : key,
        };
    }

    private static Func<string, IEnumerable<string>> MapResolver(params (string Key, string Ru, string En)[] items)
    {
        var map = items.ToDictionary(x => x.Key, x => new[] { x.Ru, x.En }, StringComparer.Ordinal);
        return key => map.TryGetValue(key, out var v) ? v : new[] { key };
    }

    /// <summary>Резолвер одного языка (RU или EN): ключ → локализованный заголовок.</summary>
    private static Func<string, string> LanguageResolver(string code)
    {
        var map = LoadLanguageStrings(code);
        return key => map.TryGetValue(key, out var value) ? value : key;
    }

    // ===================== Пустой запрос =====================

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public void Search_EmptyOrWhitespaceQuery_ReturnsEmpty(string? query)
    {
        var results = SettingsSearchFilter.Search(query, SettingsSearchIndex.Entries);
        Assert.Empty(results);
    }

    [Fact]
    public void Search_NullEntries_ReturnsEmpty()
    {
        var results = SettingsSearchFilter.Search("язык", null!);
        Assert.Empty(results);
    }

    // ===================== RU/EN заголовки =====================

    private static readonly SettingsSearchEntry[] SyntheticEntries =
    {
        new("LanguageComboBox", "T.Language", "T.Sec.Behavior", "General.Behavior", "язык", "language"),
        new("ShowTrayIconCheck", "T.ShowTrayIcon", "T.Sec.Behavior", "General.Behavior", "трей", "tray"),
        new("FontFamilyComboBox", "T.FontFamily", "T.Sec.Font", "Display.Font", "шрифт", "font"),
    };

    private static Func<string, IEnumerable<string>> SyntheticResolver => MapResolver(
        ("T.Language", "Язык интерфейса", "Interface language"),
        ("T.ShowTrayIcon", "Значок в области уведомлений", "Notification area icon"),
        ("T.FontFamily", "Семейство шрифта", "Font family"),
        ("T.Sec.Behavior", "Поведение и язык", "Behavior and language"),
        ("T.Sec.Font", "Шрифт", "Font"));

    [Fact]
    public void Search_RussianTitle_FindsEntry()
    {
        var results = SettingsSearchFilter.Search("Язык", SyntheticEntries, SyntheticResolver);
        Assert.Contains(results, e => e.Id == "LanguageComboBox");
    }

    [Fact]
    public void Search_EnglishTitle_FindsEntry_IndependentOfCurrentLanguage()
    {
        // Даже если UI на русском, английское слово находит настройку (и наоборот).
        var results = SettingsSearchFilter.Search("language", SyntheticEntries, SyntheticResolver);
        Assert.Contains(results, e => e.Id == "LanguageComboBox");

        var resultsRu = SettingsSearchFilter.Search("язык", SyntheticEntries, SyntheticResolver);
        Assert.Contains(resultsRu, e => e.Id == "LanguageComboBox");
    }

    [Fact]
    public void Search_KeywordSynonym_FindsEntry()
    {
        // «tray» — синоним-ключевое слово, а не часть заголовка.
        var results = SettingsSearchFilter.Search("tray", SyntheticEntries, SyntheticResolver);
        Assert.Contains(results, e => e.Id == "ShowTrayIconCheck");
    }

    [Fact]
    public void Search_IsCaseInsensitive()
    {
        var lower = SettingsSearchFilter.Search("font", SyntheticEntries, SyntheticResolver);
        var upper = SettingsSearchFilter.Search("FONT", SyntheticEntries, SyntheticResolver);
        Assert.Equal(lower.Select(e => e.Id), upper.Select(e => e.Id));
        Assert.Contains(lower, e => e.Id == "FontFamilyComboBox");
    }

    [Fact]
    public void Search_NoMatches_ReturnsEmpty()
    {
        var results = SettingsSearchFilter.Search("абсолютно-несуществующий-запрос-123", SyntheticEntries, SyntheticResolver);
        Assert.Empty(results);
    }

    // ===================== Ранжирование =====================

    [Fact]
    public void Search_ExactTitleRanksBeforeContains()
    {
        var entries = new[]
        {
            new SettingsSearchEntry("Exact", "T.Exact", "T.Sec", "General.Behavior"),
            new SettingsSearchEntry("Contains", "T.Contains", "T.Sec", "General.Behavior"),
        };
        var resolver = MapResolver(
            ("T.Exact", "Тема", "Theme"),
            ("T.Contains", "Тема приложения", "Application theme"),
            ("T.Sec", "Раздел", "Section"));

        var results = SettingsSearchFilter.Search("Тема", entries, resolver);

        Assert.Equal(2, results.Count);
        Assert.Equal("Exact", results[0].Id);
        Assert.Equal("Contains", results[1].Id);
    }

    [Fact]
    public void Search_MultiWord_RequiresAllTokens()
    {
        var entries = new[]
        {
            new SettingsSearchEntry("Both", "T.Both", "T.Sec", "General.Behavior", "горячая", "клавиша"),
            new SettingsSearchEntry("OnlyOne", "T.OnlyOne", "T.Sec", "General.Behavior", "горячая"),
        };
        var resolver = MapResolver(
            ("T.Both", "Горячая клавиша", "Hotkey"),
            ("T.OnlyOne", "Горячая строка", "Hot line"),
            ("T.Sec", "Раздел", "Section"));

        var results = SettingsSearchFilter.Search("горячая клавиша", entries, resolver);

        Assert.Contains(results, e => e.Id == "Both");
        Assert.DoesNotContain(results, e => e.Id == "OnlyOne");
    }

    // ===================== Реальный каталог =====================

    [Fact]
    public void RealCatalog_KeywordSearch_FindsKnownSetting()
    {
        // Пустой резолвер заголовков: матч только по ключевым словам каталога.
        var results = SettingsSearchFilter.Search(
            "трей", SettingsSearchIndex.Entries, _ => Array.Empty<string>());

        Assert.Contains(results, e => e.Id == "ShowTrayIconCheck");
        Assert.Contains(results, e => e.Id == "CloseToTrayCheck");
    }

    [Fact]
    public void RealCatalog_TitleSearchInRussianAndEnglish()
    {
        var resolver = RuEnResolver();

        var ru = SettingsSearchFilter.Search("автозапуск", SettingsSearchIndex.Entries, resolver);
        // По заголовку «Автозапуск при старте ОС» (ключ Settings.AutoStartEnable).
        Assert.Contains(ru, e => e.Id == "AutoStartCheck");

        var en = SettingsSearchFilter.Search("startup", SettingsSearchIndex.Entries, resolver);
        Assert.Contains(en, e => e.Id == "MinimizeOnStartupCheck");
    }

    // ===================== Issue #201: шаблон/формат даты =====================

    /// <summary>
    /// Поиск находит настройку «Шаблон даты и времени»
    /// (<c>ExportTimestampFormatComboBox</c>, вкладка «Базы» → «Список баз»)
    /// по подписи, синонимам и EN-словам — замечание 7OH.
    /// </summary>
    [Theory]
    [InlineData("шаблон даты")]
    [InlineData("формат даты")]
    [InlineData("дата и время")]
    [InlineData("date")]
    [InlineData("timestamp")]
    [InlineData("format")]
    public void Search_TimestampFormat_FindsExportTimestampSetting(string query)
    {
        var resolver = RuEnResolver();
        var results = SettingsSearchFilter.Search(query, SettingsSearchIndex.Entries, resolver);
        Assert.Contains(results, e => e.Id == "ExportTimestampFormatComboBox");
    }

    [Fact]
    public void Catalog_TimestampFormat_Entry_TargetsBasesList()
    {
        var entry = SettingsSearchIndex.Entries.Single(e => e.Id == "ExportTimestampFormatComboBox");
        Assert.Equal("Settings.Bases.TimestampFormat", entry.TitleKey);
        Assert.Equal("Bases.List", entry.TargetTabKey);

        var path = SettingsSearchIndex.BuildPath(
            SettingsSearchIndex.Targets[entry.TargetTabKey], LanguageResolver("ru"));
        Assert.Equal("Базы — Список баз", path);
    }

    // ===================== Целостность каталога =====================

    [Fact]
    public void Catalog_AllTitleAndSectionKeys_ExistInBothLanguages()
    {
        var ru = LoadLanguageStrings("ru");
        var en = LoadLanguageStrings("en");

        foreach (var entry in SettingsSearchIndex.Entries)
        {
            Assert.True(ru.ContainsKey(entry.TitleKey),
                $"Ключ заголовка отсутствует в ru.json: {entry.TitleKey}");
            Assert.True(en.ContainsKey(entry.TitleKey),
                $"Ключ заголовка отсутствует в en.json: {entry.TitleKey}");
            Assert.True(ru.ContainsKey(entry.SectionKey),
                $"Ключ раздела отсутствует в ru.json: {entry.SectionKey}");
            Assert.True(en.ContainsKey(entry.SectionKey),
                $"Ключ раздела отсутствует в en.json: {entry.SectionKey}");
        }
    }

    [Fact]
    public void Catalog_AllTargetTabKeys_HaveNavigationTarget()
    {
        foreach (var entry in SettingsSearchIndex.Entries)
        {
            Assert.True(SettingsSearchIndex.Targets.ContainsKey(entry.TargetTabKey),
                $"Для настройки {entry.Id} не задана цель навигации: {entry.TargetTabKey}");
        }
    }

    /// <summary>
    /// У каждой записи каталога есть цель навигации и непустой RU/EN-заголовок
    /// (расширенная проверка целостности каталога, issue #201).
    /// </summary>
    [Fact]
    public void EveryCatalogEntry_TargetsAndLocalizationExist()
    {
        var ru = LoadLanguageStrings("ru");
        var en = LoadLanguageStrings("en");

        foreach (var entry in SettingsSearchIndex.Entries)
        {
            Assert.True(SettingsSearchIndex.Targets.ContainsKey(entry.TargetTabKey),
                $"Для настройки {entry.Id} не задана цель навигации: {entry.TargetTabKey}");
            Assert.True(ru.TryGetValue(entry.TitleKey, out var ruTitle) && !string.IsNullOrWhiteSpace(ruTitle),
                $"Нет RU-заголовка для {entry.Id}: {entry.TitleKey}");
            Assert.True(en.TryGetValue(entry.TitleKey, out var enTitle) && !string.IsNullOrWhiteSpace(enTitle),
                $"Нет EN-заголовка для {entry.Id}: {entry.TitleKey}");
        }
    }

    [Fact]
    public void Catalog_TargetsHaveValidShape()
    {
        foreach (var pair in SettingsSearchIndex.Targets)
        {
            var target = pair.Value;
            Assert.False(string.IsNullOrWhiteSpace(target.TopTabName),
                $"Пустое имя верхней вкладки для {pair.Key}");
            if (target.SubTabControlName is null)
                Assert.Equal(-1, target.SubTabIndex);
            else
                Assert.True(target.SubTabIndex >= 0,
                    $"Для {pair.Key} задан контрол под-вкладок, но индекс отрицательный");
        }
    }

    [Fact]
    public void Catalog_IdsAndEntries_AreUnique()
    {
        var ids = SettingsSearchIndex.Entries.Select(e => e.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.NotEmpty(SettingsSearchIndex.Entries);
    }

    // ===================== Полный путь настройки (issue #201) =====================

    [Fact]
    public void Path_StartsWithTopTab_ThenSubTab()
    {
        var resolver = LanguageResolver("ru");

        foreach (var entry in SettingsSearchIndex.Entries)
        {
            Assert.True(SettingsSearchIndex.Targets.TryGetValue(entry.TargetTabKey, out var target),
                $"Нет цели навигации для {entry.Id}: {entry.TargetTabKey}");

            var path = SettingsSearchIndex.BuildPath(target!, resolver);
            var top = resolver(target!.TopTabTitleKey);
            Assert.True(path.StartsWith(top, StringComparison.Ordinal),
                $"Путь '{path}' не начинается с левой вкладки '{top}' ({entry.Id})");

            // Если есть под-вкладка — в пути она идёт после левой вкладки.
            if (target.SubTabTitleKey is not null)
            {
                var sub = resolver(target.SubTabTitleKey);
                var topIndex = path.IndexOf(top, StringComparison.Ordinal);
                var subIndex = path.IndexOf(sub, StringComparison.Ordinal);
                Assert.True(subIndex > topIndex,
                    $"Под-вкладка '{sub}' должна идти после '{top}' в пути '{path}' ({entry.Id})");
            }

            // Вложенная под-вкладка (если есть) — строго последней.
            if (target.NestedSubTabTitleKey is not null)
            {
                var nested = resolver(target.NestedSubTabTitleKey);
                Assert.True(path.EndsWith(nested, StringComparison.Ordinal),
                    $"Вложенная под-вкладка '{nested}' должна быть в конце пути '{path}' ({entry.Id})");
            }
        }
    }

    [Fact]
    public void Path_TemplateDirectories_Is_Bases_Dash_Templates()
    {
        var entry = SettingsSearchIndex.Entries.Single(e => e.Id == "TemplatePathsList");
        Assert.True(SettingsSearchIndex.Targets.TryGetValue(entry.TargetTabKey, out var target));

        var ru = SettingsSearchIndex.BuildPath(target!, LanguageResolver("ru"));
        var en = SettingsSearchIndex.BuildPath(target!, LanguageResolver("en"));

        Assert.Equal("Базы — Каталоги шаблонов", ru);
        Assert.Equal("Bases — Template directories", en);
    }

    [Theory]
    [InlineData("AutoStartCheck")]
    [InlineData("MinimizeOnStartupCheck")]
    public void Path_StartupSetting_Includes_NestedTab(string id)
    {
        var entry = SettingsSearchIndex.Entries.Single(e => e.Id == id);
        Assert.True(SettingsSearchIndex.Targets.TryGetValue(entry.TargetTabKey, out var target));

        var path = SettingsSearchIndex.BuildPath(target!, LanguageResolver("ru"));

        Assert.True(path.StartsWith("Настройки — ", StringComparison.Ordinal),
            $"Путь '{path}' должен начинаться с «Настройки» ({id})");
        Assert.True(path.Contains("Поведение и язык — Запуск и трей", StringComparison.Ordinal),
            $"Путь '{path}' должен содержать «Поведение и язык — Запуск и трей» ({id})");
    }

    [Fact]
    public void Path_SingleTopTab_HasNoSeparator()
    {
        var entry = SettingsSearchIndex.Entries.Single(e => e.Id == "IconSetOverrideComboBox");
        Assert.True(SettingsSearchIndex.Targets.TryGetValue(entry.TargetTabKey, out var target));

        var path = SettingsSearchIndex.BuildPath(target!, LanguageResolver("ru"));
        Assert.Equal("Темы", path);
        Assert.DoesNotContain(SettingsSearchIndex.PathSeparator, path, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryTarget_HasTopTabTitleKey()
    {
        var ru = LoadLanguageStrings("ru");
        var en = LoadLanguageStrings("en");

        foreach (var pair in SettingsSearchIndex.Targets)
        {
            Assert.False(string.IsNullOrWhiteSpace(pair.Value.TopTabTitleKey),
                $"Нет ключа заголовка левой вкладки: {pair.Key}");
            Assert.True(ru.ContainsKey(pair.Value.TopTabTitleKey),
                $"Ключ {pair.Value.TopTabTitleKey} отсутствует в ru.json");
            Assert.True(en.ContainsKey(pair.Value.TopTabTitleKey),
                $"Ключ {pair.Value.TopTabTitleKey} отсутствует в en.json");
        }
    }

    [Fact]
    public void EveryTarget_NestedLevelConsistent()
    {
        foreach (var pair in SettingsSearchIndex.Targets)
        {
            var t = pair.Value;

            if (t.NestedSubTabControlName is null)
            {
                Assert.Equal(-1, t.NestedSubTabIndex);
                Assert.Null(t.NestedSubTabTitleKey);
            }
            else
            {
                Assert.False(string.IsNullOrWhiteSpace(t.NestedSubTabControlName));
                Assert.True(t.NestedSubTabIndex >= 0,
                    $"Для {pair.Key} вложенная под-вкладка без индекса");
                Assert.False(string.IsNullOrWhiteSpace(t.NestedSubTabTitleKey),
                    $"Для {pair.Key} нет ключа заголовка вложенной под-вкладки");
                // Вложенный уровень имеет смысл только вместе с обычной под-вкладкой.
                Assert.False(string.IsNullOrWhiteSpace(t.SubTabControlName),
                    $"Для {pair.Key} вложенный уровень без под-вкладки");
                Assert.Equal("BehaviorSubTabs", t.NestedSubTabControlName);
            }
        }
    }

    [Fact]
    public void EveryTarget_AllPathKeys_ExistInBothLanguages()
    {
        var ru = LoadLanguageStrings("ru");
        var en = LoadLanguageStrings("en");

        foreach (var pair in SettingsSearchIndex.Targets)
        {
            var keys = new[]
            {
                pair.Value.TopTabTitleKey,
                pair.Value.SubTabTitleKey,
                pair.Value.NestedSubTabTitleKey
            };

            foreach (var key in keys)
            {
                if (string.IsNullOrWhiteSpace(key))
                    continue;
                Assert.True(ru.ContainsKey(key), $"Ключ {key} отсутствует в ru.json ({pair.Key})");
                Assert.True(en.ContainsKey(key), $"Ключ {key} отсутствует в en.json ({pair.Key})");
            }
        }
    }
}
