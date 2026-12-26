using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services.EventLog;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты группировки повторяющихся ошибок журнала регистрации в оповещениях
/// (пункт 5 бесплатной редакции): сворачивание одинаковых ошибок в одно сообщение
/// со счётчиком, нормализация GUID/дат/чисел, порог MinErrors, стабильный ключ
/// подавления повторов, сводка «и ещё N видов» и страж локализации RU/EN.
/// </summary>
public sealed class EventLogErrorGrouperTests
{
    public EventLogErrorGrouperTests()
    {
        LocalizationManager.Instance.Initialize("ru");
    }
    private static EventLogEntry Err(string eventName, string comment, string metadata = "", DateTime? ts = null) => new()
    {
        Timestamp = ts ?? new DateTime(2026, 12, 26, 12, 0, 0),
        Severity = EventLogSeverity.Error,
        EventName = eventName,
        MetadataName = metadata,
        Comment = comment
    };

    [Fact]
    public void Group_CollapsesIdenticalErrors_AndSortsByCountDescending()
    {
        var t1 = new DateTime(2026, 12, 26, 12, 1, 0);
        var t2 = new DateTime(2026, 12, 26, 12, 2, 0);
        var t3 = new DateTime(2026, 12, 26, 12, 3, 0);

        var entries = new[]
        {
            Err("_$Data$_.UpdateError", "Ошибка блокировки таблицы", "Документ.Реализация", t1),
            Err("_$Data$_.UpdateError", "Ошибка блокировки таблицы", "Документ.Реализация", t2),
            Err("_$Data$_.UpdateError", "Ошибка блокировки таблицы", "Документ.Реализация", t3),
            Err("_$Session$_.AuthenticationError", "Неверный пароль", "", t2)
        };

        var groups = EventLogErrorGrouper.Group(entries);

        Assert.Equal(2, groups.Count);
        Assert.Equal(3, groups[0].Count);
        Assert.Equal("Документ.Реализация", groups[0].MetadataName);
        Assert.Equal(t1, groups[0].FirstSeen);
        Assert.Equal(t3, groups[0].LastSeen);
        Assert.Equal(1, groups[1].Count);
    }

    [Fact]
    public void NormalizeMessage_FoldsGuidsTimestampsAndLongNumbers()
    {
        var a = EventLogErrorGrouper.NormalizeMessage(
            "Ошибка объекта 550e8400-e29b-41d4-a716-446655440000 от 26.12.2026 10:15:00 № 123456\nПодробности 1");
        var b = EventLogErrorGrouper.NormalizeMessage(
            "Ошибка объекта 11111111-2222-3333-4444-555555555555 от 26.12.2026 11:20:30 № 987654\nПодробности 2");

        Assert.Equal(a, b);
        Assert.Contains("<guid>", a);
        Assert.Contains("<time>", a);
        Assert.Contains("<num>", a);
    }

    [Fact]
    public void BuildGroupedAlerts_RespectsMinErrorsThreshold()
    {
        var since = new DateTime(2026, 12, 26, 12, 0, 0);
        var entries = new[]
        {
            Err("_$Data$_.UpdateError", "Ошибка записи"),
            Err("_$Data$_.UpdateError", "Ошибка записи")
        };

        Assert.Empty(EventLogErrorGrouper.BuildGroupedAlerts("ib1", "БП", entries, minErrors: 3, since));
        var alerts = EventLogErrorGrouper.BuildGroupedAlerts("ib1", "БП", entries, minErrors: 2, since);
        var single = Assert.Single(alerts);
        Assert.Contains("×2", single.Text);
        Assert.Contains("БП", single.Text);
    }

    [Fact]
    public void BuildGroupedAlerts_ProducesStableDedupKeyPerSignature()
    {
        var since1 = new DateTime(2026, 12, 26, 12, 0, 0);
        var since2 = new DateTime(2026, 12, 26, 12, 5, 0);
        var e1 = new[] { Err("_$Data$_.UpdateError", "Таймаут блокировки 11111111-2222-3333-4444-555555555555") };
        var e2 = new[] { Err("_$Data$_.UpdateError", "Таймаут блокировки aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee") };

        var a1 = EventLogErrorGrouper.BuildGroupedAlerts("ib1", "БП", e1, 1, since1);
        var a2 = EventLogErrorGrouper.BuildGroupedAlerts("ib1", "БП", e2, 1, since2);

        Assert.Equal(a1[0].Key, a2[0].Key);
        Assert.StartsWith("eventlog:ib1:", a1[0].Key);
    }

    [Fact]
    public void BuildGroupedAlerts_FoldsOverflowIntoMoreSummary()
    {
        var since = new DateTime(2026, 12, 26, 12, 0, 0);
        var entries = new[]
        {
            Err("E1", "Ошибка 1"),
            Err("E1", "Ошибка 1"),
            Err("E2", "Ошибка 2"),
            Err("E3", "Ошибка 3"),
            Err("E4", "Ошибка 4")
        };

        var alerts = EventLogErrorGrouper.BuildGroupedAlerts("ib1", "ЗУП", entries, 1, since, maxGroupsPerCheck: 2);

        // 2 верхние группы + 1 сводная строка для остальных 2 видов ошибок.
        Assert.Equal(3, alerts.Count);
        Assert.Contains("×2", alerts[0].Text);
        Assert.Equal("eventlog:ib1:more", alerts[2].Key);
        Assert.Contains("2", alerts[2].Text);
    }

    [Theory]
    [InlineData("ru.json")]
    [InlineData("en.json")]
    public void Localization_HasGroupedEventLogAlertKeys(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Workspace1C", "Localization")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        var path = Path.Combine(dir!.FullName, "Workspace1C", "Localization", "Languages", fileName);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var strings = doc.RootElement.GetProperty("strings");

        foreach (var key in new[]
        {
            "Alerts.EventLogErrorGrouped",
            "Alerts.EventLogErrorSingle",
            "Alerts.EventLogErrorsMore"
        })
        {
            Assert.True(strings.TryGetProperty(key, out var prop) && !string.IsNullOrWhiteSpace(prop.GetString()),
                $"Отсутствует ключ {key} в {fileName}");
        }
    }
}
