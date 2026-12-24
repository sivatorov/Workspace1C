using System;
using System.Collections.Generic;
using System.Threading;
using Workspace1C.Models;
using Workspace1C.Services.EventLog;

namespace Workspace1C.Services;

/// <summary>
/// Определяет последнюю активность пользователей базы по журналу регистрации
/// (для проверки «давно не входивших», пункт 1 бесплатной редакции).
/// Работает только для файловых баз (для клиент-серверных журнал лежит на сервере
/// и клиенту недоступен — возвращается <c>null</c>, проверка пропускается).
/// </summary>
public static class InfobaseLastSeenReader
{
    /// <summary>
    /// Читает журнал регистрации базы за окно <paramref name="staleDays"/> дней
    /// и возвращает словарь «имя пользователя → последняя активность».
    /// <c>null</c> — журнал недоступен/не прочитан (проверка «давно не входил»
    /// должна быть пропущена); пустой словарь — журнал прочитан, активности нет.
    /// </summary>
    public static IReadOnlyDictionary<string, DateTime?>? Read(
        Infobase infobase, int staleDays, CancellationToken ct)
    {
        if (infobase is null)
            return null;

        var location = LgdJournalLocator.Resolve(infobase);
        if (location is null || !location.IsValid)
            return null;

        var window = staleDays > 0 ? staleDays : InfobaseAccessAuditOptions.DefaultStaleDays;
        var now = DateTime.Now;
        var query = new EventLogQuery
        {
            From = now.AddDays(-window),
            To = now,
            MaxRows = int.MaxValue,
            IncludeInfo = true,
            IncludeWarning = true,
            IncludeError = true,
            IncludeNote = true
        };

        EventLogQueryResult result;
        try
        {
            result = EventLogQueryService.Query(location, query, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }

        // Ошибка чтения при пустой выборке — журнал недоступен: не считаем всех «давними».
        if (result.Error is not null && result.Entries.Count == 0)
            return null;

        var latest = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in result.Entries)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.User))
                continue;
            var user = entry.User.Trim();
            if (!latest.TryGetValue(user, out var previous) || entry.Timestamp > previous)
                latest[user] = entry.Timestamp;
        }

        var map = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in latest)
            map[pair.Key] = pair.Value;
        return map;
    }
}
