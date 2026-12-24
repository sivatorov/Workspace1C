using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Стражи локализации «Что заняло диск» (пункт 3 бесплатной редакции): каждый ключ
/// <c>DiskUsage.*</c>, используемый окном, ViewModel и сборщиком, обязан быть и в
/// ru.json, и в en.json; наборы ключей <c>DiskUsage.*</c> в обоих словарях совпадают.
/// </summary>
public sealed class DiskUsageLocalizationTests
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

    private static Dictionary<string, string> LoadStrings(string fileName)
    {
        var path = Path.Combine(FindRepoRoot(), "Workspace1C", "Localization", "Languages", fileName);
        Assert.True(File.Exists(path), $"Файл локализации не найден: {fileName}");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in doc.RootElement.GetProperty("strings").EnumerateObject())
            result[property.Name] = property.Value.GetString() ?? string.Empty;
        return result;
    }

    /// <summary>Ключи, без которых окно «Что заняло диск» теряет смысл.</summary>
    private static readonly string[] RequiredKeys =
    {
        "DiskUsage.MenuItem", "DiskUsage.Title", "DiskUsage.Bases", "DiskUsage.Hint",
        "DiskUsage.ResultsSection", "DiskUsage.ColSection", "DiskUsage.ColItem",
        "DiskUsage.ColPath", "DiskUsage.ColSize", "DiskUsage.ColPrevious",
        "DiskUsage.ColDelta", "DiskUsage.ColChange",
        "DiskUsage.Run", "DiskUsage.ExportCsv", "DiskUsage.ExportTitle",
        "DiskUsage.CsvFilter", "DiskUsage.ExportDone", "DiskUsage.ExportFailed",
        "DiskUsage.Summary", "DiskUsage.NoPrevious", "DiskUsage.PreviousSnapshot",
        "DiskUsage.DriveFree", "DiskUsage.FolderMissing",
        "DiskUsage.LogStart", "DiskUsage.LogProgress", "DiskUsage.LogCancelled", "DiskUsage.LogDone",
        "DiskUsage.Section.Cache", "DiskUsage.Section.Journals", "DiskUsage.Section.Copies",
        "DiskUsage.Section.Temp", "DiskUsage.Section.Database",
        "DiskUsage.Change.Grown", "DiskUsage.Change.Shrunk", "DiskUsage.Change.Same",
        "DiskUsage.Change.Added", "DiskUsage.Change.Removed", "DiskUsage.Change.Unknown",
        "DiskUsage.Item.CacheIb", "DiskUsage.Item.CacheRoots", "DiskUsage.Item.Journal",
        "DiskUsage.Item.Copies", "DiskUsage.Item.TempApp", "DiskUsage.Item.TempTotal",
        "DiskUsage.Item.Database",
        "DiskUsage.Note.JournalOnServer", "DiskUsage.Note.JournalMissing",
        "DiskUsage.Note.CopiesNotConfigured"
    };

    [Theory]
    [InlineData("ru.json")]
    [InlineData("en.json")]
    public void Localization_HasAllDiskUsageKeys(string file)
    {
        var strings = LoadStrings(file);
        var missing = RequiredKeys
            .Where(k => !strings.TryGetValue(k, out var value) || string.IsNullOrWhiteSpace(value))
            .ToList();
        Assert.True(missing.Count == 0,
            $"Отсутствуют или пусты ключи DiskUsage.* в {file}: " + string.Join(", ", missing));
    }

    [Fact]
    public void Localization_DiskUsageKeySetsMatch()
    {
        var ru = LoadStrings("ru.json").Keys
            .Where(k => k.StartsWith("DiskUsage.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var en = LoadStrings("en.json").Keys
            .Where(k => k.StartsWith("DiskUsage.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

        Assert.True(ru.SetEquals(en),
            "Наборы ключей DiskUsage.* в ru.json и en.json расходятся. " +
            $"Только ru: {string.Join(", ", ru.Except(en))}; только en: {string.Join(", ", en.Except(ru))}.");
    }

    /// <summary>Каждая строка, которую отдаёт сборщик, имеет ключ подписи в словарях.</summary>
    [Fact]
    public void Localization_CoversAllCollectorItemLabels()
    {
        var itemKeys = new[]
        {
            "DiskUsage.Item.CacheIb", "DiskUsage.Item.CacheRoots", "DiskUsage.Item.Journal",
            "DiskUsage.Item.Copies", "DiskUsage.Item.TempApp", "DiskUsage.Item.TempTotal",
            "DiskUsage.Item.Database"
        };
        foreach (var file in new[] { "ru.json", "en.json" })
        {
            var strings = LoadStrings(file);
            foreach (var key in itemKeys)
                Assert.True(strings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value),
                    $"Нет ключа {key} в {file}");
        }
    }

    /// <summary>Ни одна строка отчёта не обещает удаление: функция только читающая.</summary>
    [Fact]
    public void Hint_DoesNotPromiseDeletion()
    {
        foreach (var file in new[] { "ru.json", "en.json" })
        {
            var strings = LoadStrings(file);
            var hint = strings["DiskUsage.Hint"];
            Assert.Contains(file == "ru.json" ? "не удаляет" : "deletes nothing", hint);
        }
    }
}
