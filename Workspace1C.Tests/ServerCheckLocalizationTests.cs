using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Workspace1C.Models;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Стражи локализации экспресс-проверки базы и сервера (пункт 2 бесплатной редакции):
/// каждый ключ <c>ServerCheck.*</c>, используемый окном и ViewModel, обязан существовать
/// и в ru.json, и в en.json (иначе интерфейс показал бы «голый» ключ), а наборы ключей
/// <c>ServerCheck.*</c> в обоих словарях совпадают. Имена проверок и советов привязаны к
/// перечислению <see cref="ServerCheckId"/>, поэтому переименование пункта проверки без
/// соответствующего ключа сразу ломает тест.
/// </summary>
public sealed class ServerCheckLocalizationTests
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

    /// <summary>Ожидаемый набор ключей ServerCheck.* (окно, ViewModel + по одному на каждую проверку).</summary>
    private static List<string> ExpectedKeys()
    {
        var keys = new List<string>
        {
            "ServerCheck.MenuItem", "ServerCheck.Title", "ServerCheck.Bases", "ServerCheck.Hint",
            "ServerCheck.OptionsSection", "ServerCheck.MinFreeGb", "ServerCheck.MaxBackupDays",
            "ServerCheck.ServiceFilters", "ServerCheck.ResultsSection", "ServerCheck.ColItem",
            "ServerCheck.ColStatus", "ServerCheck.ColMeasured", "ServerCheck.ColAdvice",
            "ServerCheck.Run", "ServerCheck.ExportHtml", "ServerCheck.ExportTitle",
            "ServerCheck.HtmlFilter", "ServerCheck.ExportDone", "ServerCheck.ExportFailed",
            "ServerCheck.Overall", "ServerCheck.ReportTitle", "ServerCheck.ReportGenerated",
            "ServerCheck.LogStart", "ServerCheck.LogDone",
            "ServerCheck.Status.Normal", "ServerCheck.Status.Attention", "ServerCheck.Status.Problem"
        };
        foreach (ServerCheckId id in Enum.GetValues<ServerCheckId>())
        {
            keys.Add("ServerCheck.Item." + id);
            keys.Add("ServerCheck.Advice." + id);
        }

        return keys;
    }

    [Theory]
    [InlineData("ru.json")]
    [InlineData("en.json")]
    public void Localization_HasAllServerCheckKeys(string file)
    {
        var strings = LoadStrings(file);
        var missing = ExpectedKeys()
            .Where(k => !strings.TryGetValue(k, out var value) || string.IsNullOrWhiteSpace(value))
            .ToList();
        Assert.True(missing.Count == 0,
            $"Отсутствуют или пусты ключи ServerCheck.* в {file}: " + string.Join(", ", missing));
    }

    [Fact]
    public void Localization_ServerCheckKeySetsMatch()
    {
        var ru = LoadStrings("ru.json").Keys
            .Where(k => k.StartsWith("ServerCheck.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var en = LoadStrings("en.json").Keys
            .Where(k => k.StartsWith("ServerCheck.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

        Assert.True(ru.SetEquals(en),
            "Наборы ключей ServerCheck.* в ru.json и en.json расходятся. " +
            $"Только ru: {string.Join(", ", ru.Except(en))}; только en: {string.Join(", ", en.Except(ru))}.");
    }
}
