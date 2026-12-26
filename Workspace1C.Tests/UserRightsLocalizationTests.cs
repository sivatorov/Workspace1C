using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Стражи локализации «Права пользователя» (пункт 4 бесплатной редакции): каждый
/// ключ <c>UserRights.*</c>, используемый окном, ViewModel и меню, обязан быть и в
/// ru.json, и в en.json; наборы ключей <c>UserRights.*</c> в обоих словарях совпадают.
/// </summary>
public sealed class UserRightsLocalizationTests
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

    /// <summary>Ключи, без которых окно «Права пользователя» теряет смысл.</summary>
    private static readonly string[] RequiredKeys =
    {
        "UserRights.MenuItem", "UserRights.Title", "UserRights.Bases", "UserRights.Hint",
        "UserRights.FilterUser", "UserRights.ResultsSection",
        "UserRights.ColBase", "UserRights.ColUser", "UserRights.ColFullName", "UserRights.ColRoles",
        "UserRights.ColAccessGroups", "UserRights.NoBspGroups",
        "UserRights.Run", "UserRights.ExportCsv", "UserRights.ExportTitle", "UserRights.CsvFilter",
        "UserRights.ExportDone", "UserRights.ExportFailed",
        "UserRights.Summary", "UserRights.CheckedSummary", "UserRights.NoChecked",
        "UserRights.LogStart", "UserRights.LogBase", "UserRights.LogUser",
        "UserRights.LogBaseError", "UserRights.LogCancelled", "UserRights.LogDone",
        "UserRights.CompareSection", "UserRights.UserA", "UserRights.UserB",
        "UserRights.Identical", "UserRights.DiffCount",
        "UserRights.CommonLabel", "UserRights.LeftOnlyLabel", "UserRights.RightOnlyLabel",
        "UserRights.CommonGroupsLabel", "UserRights.LeftOnlyGroupsLabel", "UserRights.RightOnlyGroupsLabel",
        "UserRights.None", "UserRights.ColCommon", "UserRights.ColLeftOnly", "UserRights.ColRightOnly",
        "UserRights.ColCommonGroups", "UserRights.ColLeftOnlyGroups", "UserRights.ColRightOnlyGroups",
        "UserRights.Detail.BaseReadError"
    };

    [Theory]
    [InlineData("ru.json")]
    [InlineData("en.json")]
    public void Localization_HasAllUserRightsKeys(string file)
    {
        var strings = LoadStrings(file);
        var missing = RequiredKeys
            .Where(k => !strings.TryGetValue(k, out var value) || string.IsNullOrWhiteSpace(value))
            .ToList();
        Assert.True(missing.Count == 0,
            $"Отсутствуют или пусты ключи UserRights.* в {file}: " + string.Join(", ", missing));
    }

    [Fact]
    public void Localization_UserRightsKeySetsMatch()
    {
        var ru = LoadStrings("ru.json").Keys
            .Where(k => k.StartsWith("UserRights.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var en = LoadStrings("en.json").Keys
            .Where(k => k.StartsWith("UserRights.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

        Assert.True(ru.SetEquals(en),
            "Наборы ключей UserRights.* в ru.json и en.json расходятся. " +
            $"Только ru: {string.Join(", ", ru.Except(en))}; только en: {string.Join(", ", en.Except(ru))}.");
    }

    /// <summary>Подсказка не обещает изменение прав: функция только читающая.</summary>
    [Fact]
    public void Hint_DoesNotPromiseModification()
    {
        foreach (var file in new[] { "ru.json", "en.json" })
        {
            var strings = LoadStrings(file);
            var hint = strings["UserRights.Hint"];
            Assert.Contains(file == "ru.json" ? "не изменяются" : "neither read nor changed", hint);
        }
    }
}
