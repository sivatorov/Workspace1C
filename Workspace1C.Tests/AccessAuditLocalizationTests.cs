using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Стражи локализации аудита паролей и входов (пункт 1 бесплатной редакции): каждый
/// ключ <c>AccessAudit.*</c>, используемый окном и ViewModel, обязан существовать и в
/// ru.json, и в en.json (иначе интерфейс показал бы «голый» ключ), а наборы ключей
/// <c>AccessAudit.*</c> в обоих словарях совпадают. Отдельно проверяются ключи честных
/// оговорок («проверка не выполнена», «журнал недоступен», «аудит отменён»).
/// </summary>
public sealed class AccessAuditLocalizationTests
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

    /// <summary>Ключи, без которых отчёт аудита теряет смысл (окно, ViewModel, оговорки).</summary>
    private static readonly string[] RequiredKeys =
    {
        "AccessAudit.MenuItem", "AccessAudit.Title", "AccessAudit.Bases", "AccessAudit.Hint",
        "AccessAudit.NoChecked", "AccessAudit.CheckedSummary", "AccessAudit.OptionsSection",
        "AccessAudit.FilterSeverity", "AccessAudit.FilterCategory", "AccessAudit.FilterBase",
        "AccessAudit.FilterUser", "AccessAudit.FilterAll", "AccessAudit.FindingsSection",
        "AccessAudit.ColBase", "AccessAudit.ColUser", "AccessAudit.ColFullName",
        "AccessAudit.ColCategory", "AccessAudit.ColSeverity", "AccessAudit.ColDetail",
        "AccessAudit.Run", "AccessAudit.ExportCsv", "AccessAudit.ExportTitle",
        "AccessAudit.CsvFilter", "AccessAudit.ExportDone", "AccessAudit.ExportFailed",
        "AccessAudit.Summary", "AccessAudit.StaleSkippedNote",
        "AccessAudit.LogStart", "AccessAudit.LogBase", "AccessAudit.LogBaseJournal",
        "AccessAudit.LogBaseError", "AccessAudit.LogStaleSkipped", "AccessAudit.LogDone",
        "AccessAudit.LogCancelled",
        "AccessAudit.Cat.Passwordless", "AccessAudit.Cat.Administrator",
        "AccessAudit.Cat.VisibleInList", "AccessAudit.Cat.DisabledLogin",
        "AccessAudit.Cat.StaleLogin", "AccessAudit.Cat.NotChecked",
        "AccessAudit.Sev.Info", "AccessAudit.Sev.Warning", "AccessAudit.Sev.High",
        "AccessAudit.Detail.Passwordless", "AccessAudit.Detail.Administrator",
        "AccessAudit.Detail.VisibleInList", "AccessAudit.Detail.DisabledLogin",
        "AccessAudit.Detail.StaleNever", "AccessAudit.Detail.StaleLast",
        "AccessAudit.Detail.StaleSkipped", "AccessAudit.Detail.BaseReadError"
    };

    [Theory]
    [InlineData("ru.json")]
    [InlineData("en.json")]
    public void Localization_HasAllAccessAuditKeys(string file)
    {
        var strings = LoadStrings(file);
        var missing = RequiredKeys
            .Where(k => !strings.TryGetValue(k, out var value) || string.IsNullOrWhiteSpace(value))
            .ToList();
        Assert.True(missing.Count == 0,
            $"Отсутствуют или пусты ключи AccessAudit.* в {file}: " + string.Join(", ", missing));
    }

    [Fact]
    public void Localization_AccessAuditKeySetsMatch()
    {
        var ru = LoadStrings("ru.json").Keys
            .Where(k => k.StartsWith("AccessAudit.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var en = LoadStrings("en.json").Keys
            .Where(k => k.StartsWith("AccessAudit.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

        Assert.True(ru.SetEquals(en),
            "Наборы ключей AccessAudit.* в ru.json и en.json расходятся. " +
            $"Только ru: {string.Join(", ", ru.Except(en))}; только en: {string.Join(", ", en.Except(ru))}.");
    }

    [Fact]
    public void Localization_SkippedNotes_AreDistinctAndNotEmpty()
    {
        foreach (var file in new[] { "ru.json", "en.json" })
        {
            var strings = LoadStrings(file);
            var skipped = strings["AccessAudit.Detail.StaleSkipped"];
            var error = strings["AccessAudit.Detail.BaseReadError"];
            Assert.False(string.IsNullOrWhiteSpace(skipped));
            Assert.False(string.IsNullOrWhiteSpace(error));
            Assert.NotEqual(skipped, error);
        }
    }
}
