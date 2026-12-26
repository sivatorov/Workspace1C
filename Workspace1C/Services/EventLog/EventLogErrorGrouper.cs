using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Workspace1C.Localization;
using Workspace1C.Models;

namespace Workspace1C.Services.EventLog;

/// <summary>
/// Свёрнутая группа одинаковых ошибок журнала регистрации (пункт 5 бесплатной редакции
/// «Повторы ошибок в оповещениях»): вместо десятков однотипных сообщений мониторинг
/// отправляет одно сообщение со счётчиком и подавляет повторы по стабильной сигнатуре.
/// </summary>
public sealed class EventLogErrorGroup
{
    /// <summary>Стабильный хэш нормализованной сигнатуры (для дедупликации и RepeatMinutes).</summary>
    public string SignatureKey { get; init; } = string.Empty;

    /// <summary>Имя события (как в ЖР, например <c>_$Data$_.UpdateError</c>).</summary>
    public string EventName { get; init; } = string.Empty;

    /// <summary>Человекочитаемое название события.</summary>
    public string EventTitle { get; init; } = string.Empty;

    /// <summary>Объект метаданных (если заполнен в записи ЖР).</summary>
    public string MetadataName { get; init; } = string.Empty;

    /// <summary>Короткий фрагмент текста ошибки для оповещения (одна строка).</summary>
    public string SampleText { get; init; } = string.Empty;

    /// <summary>Сколько одинаковых ошибок свернулось в эту группу.</summary>
    public int Count { get; init; }

    public DateTime FirstSeen { get; init; }

    public DateTime LastSeen { get; init; }
}

/// <summary>
/// Чистая группировка одинаковых ошибок журнала регистрации для оповещений мониторинга.
/// Не зависит от UI и платформы (Windows/Linux).
/// </summary>
public static class EventLogErrorGrouper
{
    /// <summary>Максимум отдельных групп ошибок в одном проходе проверки на базу.</summary>
    public const int DefaultMaxGroupsPerCheck = 5;

    private const int MaxSampleLength = 140;

    private static readonly Regex GuidRegex = new(
        @"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b",
        RegexOptions.Compiled);

    private static readonly Regex TimestampRegex = new(
        @"\b(?:\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}:\d{2}(?:\.\d+)?|\d{2}\.\d{2}\.\d{4}(?: \d{2}:\d{2}(?::\d{2})?)?)\b",
        RegexOptions.Compiled);

    private static readonly Regex LongNumberRegex = new(
        @"\b\d{5,}\b",
        RegexOptions.Compiled);

    private static readonly Regex WhitespaceRegex = new(
        @"\s+",
        RegexOptions.Compiled);

    /// <summary>
    /// Нормализует текст ошибки для сравнения сигнатур: берёт первую непустую строку,
    /// заменяет GUID, даты/время и длинные числовые идентификаторы плейсхолдерами и
    /// схлопывает пробелы. Одинаковые повторяющиеся ошибки с разными ID/временем
    /// сворачиваются в одну группу.
    /// </summary>
    public static string NormalizeMessage(string? text)
    {
        var line = ExtractFirstLine(text);
        if (line.Length == 0)
            return string.Empty;

        line = GuidRegex.Replace(line, "<guid>");
        line = TimestampRegex.Replace(line, "<time>");
        line = LongNumberRegex.Replace(line, "<num>");
        line = WhitespaceRegex.Replace(line, " ").Trim();
        if (line.Length > MaxSampleLength)
            line = line[..MaxSampleLength];
        return line.ToLowerInvariant();
    }

    /// <summary>Группирует ошибки ЖР по нормализованной сигнатуре (сортировка: частые сверху).</summary>
    public static IReadOnlyList<EventLogErrorGroup> Group(IEnumerable<EventLogEntry>? entries)
    {
        if (entries is null)
            return Array.Empty<EventLogErrorGroup>();

        var buckets = new Dictionary<string, GroupBuilder>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry is null)
                continue;

            var eventName = (entry.EventName ?? string.Empty).Trim();
            var metadata = (entry.MetadataName ?? string.Empty).Trim();
            var rawText = PickMessageText(entry);
            var normalized = NormalizeMessage(rawText);
            var canonical = $"{eventName.ToLowerInvariant()}|{metadata.ToLowerInvariant()}|{normalized}";
            var sigKey = ComputeShortHash(canonical);

            if (!buckets.TryGetValue(sigKey, out var bucket))
            {
                bucket = new GroupBuilder(
                    sigKey,
                    eventName,
                    EventLogPresentation.EventTitle(eventName),
                    metadata,
                    MakeSample(rawText),
                    entry.Timestamp);
                buckets[sigKey] = bucket;
            }
            bucket.Add(entry.Timestamp);
        }

        return buckets.Values
            .Select(b => b.Build())
            .OrderByDescending(g => g.Count)
            .ThenByDescending(g => g.LastSeen)
            .ThenBy(g => g.SignatureKey, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Строит список оповещений (ключ подавления повторов + текст) по ошибкам ЖР базы
    /// за интервал с <paramref name="since"/>. Если суммарное число ошибок меньше
    /// <paramref name="minErrors"/>, возвращает пустой список.
    /// </summary>
    public static IReadOnlyList<(string Key, string Text)> BuildGroupedAlerts(
        string infobaseId,
        string infobaseName,
        IReadOnlyList<EventLogEntry>? errors,
        int minErrors,
        DateTime since,
        int maxGroupsPerCheck = DefaultMaxGroupsPerCheck)
    {
        if (errors is null || errors.Count < Math.Max(1, minErrors))
            return Array.Empty<(string, string)>();

        var groups = Group(errors);
        if (groups.Count == 0)
            return Array.Empty<(string, string)>();

        var maxGroups = Math.Max(1, maxGroupsPerCheck);
        var result = new List<(string Key, string Text)>();
        var sinceText = since.ToString("HH:mm", CultureInfo.InvariantCulture);

        foreach (var group in groups.Take(maxGroups))
        {
            var key = $"eventlog:{infobaseId}:{group.SignatureKey}";
            var text = FormatAlertMessage(infobaseName, group, sinceText);
            result.Add((key, text));
        }

        if (groups.Count > maxGroups)
        {
            var tailGroups = groups.Count - maxGroups;
            var tailCount = groups.Skip(maxGroups).Sum(g => g.Count);
            var moreText = string.Format(
                LocalizationManager.T("Alerts.EventLogErrorsMore"),
                infobaseName, tailGroups, tailCount, sinceText);
            result.Add(($"eventlog:{infobaseId}:more", moreText));
        }

        return result;
    }

    /// <summary>Форматирует одно свёрнутое оповещение об ошибке ЖР (со счётчиком при повторах).</summary>
    public static string FormatAlertMessage(string infobaseName, EventLogErrorGroup group, string sinceText)
    {
        var subject = BuildSubject(group);
        var header = group.Count > 1
            ? string.Format(LocalizationManager.T("Alerts.EventLogErrorGrouped"),
                infobaseName, subject, group.Count, sinceText)
            : string.Format(LocalizationManager.T("Alerts.EventLogErrorSingle"),
                infobaseName, subject, sinceText);

        return string.IsNullOrEmpty(group.SampleText)
            ? header
            : $"{header} — {group.SampleText}";
    }

    private static string BuildSubject(EventLogErrorGroup group)
    {
        var title = string.IsNullOrWhiteSpace(group.EventTitle) ? group.EventName : group.EventTitle;
        if (string.IsNullOrWhiteSpace(title))
            title = LocalizationManager.T("EventLog.Severity.Error");
        return string.IsNullOrWhiteSpace(group.MetadataName)
            ? title
            : $"{title} ({group.MetadataName})";
    }

    private static string PickMessageText(EventLogEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.Comment))
            return entry.Comment;
        if (!string.IsNullOrWhiteSpace(entry.DataPresentation))
            return entry.DataPresentation;
        return entry.Data ?? string.Empty;
    }

    private static string ExtractFirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        foreach (var raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = raw.Trim();
            if (trimmed.Length > 0)
                return trimmed;
        }
        return string.Empty;
    }

    private static string MakeSample(string? rawText)
    {
        var line = ExtractFirstLine(rawText);
        if (line.Length == 0)
            return string.Empty;
        line = WhitespaceRegex.Replace(line, " ").Trim();
        if (line.Length > MaxSampleLength)
            line = line[..(MaxSampleLength - 1)] + "…";
        return line;
    }

    private static string ComputeShortHash(string canonical)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(bytes, 0, 8).ToLowerInvariant();
    }

    private sealed class GroupBuilder
    {
        private readonly string _signatureKey;
        private readonly string _eventName;
        private readonly string _eventTitle;
        private readonly string _metadataName;
        private readonly string _sampleText;
        private int _count;
        private DateTime _firstSeen;
        private DateTime _lastSeen;

        public GroupBuilder(string signatureKey, string eventName, string eventTitle,
            string metadataName, string sampleText, DateTime timestamp)
        {
            _signatureKey = signatureKey;
            _eventName = eventName;
            _eventTitle = eventTitle;
            _metadataName = metadataName;
            _sampleText = sampleText;
            _firstSeen = timestamp;
            _lastSeen = timestamp;
        }

        public void Add(DateTime timestamp)
        {
            _count++;
            if (timestamp < _firstSeen)
                _firstSeen = timestamp;
            if (timestamp > _lastSeen)
                _lastSeen = timestamp;
        }

        public EventLogErrorGroup Build() => new()
        {
            SignatureKey = _signatureKey,
            EventName = _eventName,
            EventTitle = _eventTitle,
            MetadataName = _metadataName,
            SampleText = _sampleText,
            Count = _count,
            FirstSeen = _firstSeen,
            LastSeen = _lastSeen
        };
    }
}
