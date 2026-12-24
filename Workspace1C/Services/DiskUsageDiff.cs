using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Сравнение снимков «Что заняло диск» (пункт 3 бесплатной редакции): построчное
/// сопоставление прошлого и текущего снимков по ключу (секция, ключ строки),
/// дельта в байтах и процентах. Чистая функция — тесты без файловой системы.
/// Прошлый снимок отсутствует — все строки помечаются <see cref="DiskUsageChange.Unknown"/>.
/// </summary>
public static class DiskUsageDiff
{
    /// <summary>Порог «существенного» отличия, байт: меньше считается тем же размером.</summary>
    public const long SameThresholdBytes = 1024; // 1 КБ

    /// <summary>
    /// Сравнивает прошлый и текущий снимки. Строки упорядочиваются по секции
    /// (в порядке enum), затем по ключу. Прошлый снимок null — «сравнить не с чем».
    /// </summary>
    public static List<DiskUsageDiffRow> Build(
        DiskUsageSnapshot? previous, DiskUsageSnapshot? current)
    {
        if (current is null)
            return new List<DiskUsageDiffRow>();

        var previousByKey = new Dictionary<(DiskUsageSection, string), DiskUsageItem>();
        if (previous is not null)
        {
            foreach (var item in previous.Items)
            {
                if (item is null)
                    continue;
                previousByKey[(item.Section, item.Key)] = item;
            }
        }

        var rows = new List<DiskUsageDiffRow>();
        var seen = new HashSet<(DiskUsageSection, string)>();

        foreach (var item in current.Items.OrderBy(i => i.Section).ThenBy(i => i.Key, StringComparer.Ordinal))
        {
            if (item is null)
                continue;
            var key = (item.Section, item.Key);
            seen.Add(key);
            previousByKey.TryGetValue(key, out var before);
            rows.Add(BuildRow(item, before, previous is null));
        }

        // Строки, которые были в прошлом снимке, но исчезли (каталог удалён или не найден).
        if (previous is not null)
        {
            foreach (var (key, before) in previousByKey
                         .Where(p => !seen.Contains(p.Key))
                         .OrderBy(p => p.Key.Item1).ThenBy(p => p.Key.Item2, StringComparer.Ordinal))
            {
                rows.Add(new DiskUsageDiffRow
                {
                    Section = key.Item1,
                    Key = key.Item2,
                    Label = before.Label,
                    Path = before.Path,
                    PreviousBytes = before.Bytes,
                    CurrentBytes = null,
                    Change = DiskUsageChange.Removed,
                    DeltaBytes = before.Bytes.HasValue ? -before.Bytes.Value : null,
                    DeltaPercent = before.Bytes is > 0 ? -100.0 : null,
                    Note = before.Note,
                    AccessDenied = before.AccessDenied
                });
            }
        }

        return rows;
    }

    private static DiskUsageDiffRow BuildRow(
        DiskUsageItem currentItem, DiskUsageItem? before, bool noPreviousSnapshot)
    {
        var row = new DiskUsageDiffRow
        {
            Section = currentItem.Section,
            Key = currentItem.Key,
            Label = currentItem.Label,
            Path = currentItem.Path,
            PreviousBytes = before?.Bytes,
            CurrentBytes = currentItem.Bytes,
            AccessDenied = currentItem.AccessDenied,
            Note = currentItem.Note
        };

        // Прошлого снимка нет вовсе — сравнивать не с чем.
        if (noPreviousSnapshot)
        {
            row.Change = DiskUsageChange.Unknown;
            return row;
        }

        // Прошлый снимок есть, но этой строки в нём не было — новая строка.
        if (before is null)
        {
            row.Change = DiskUsageChange.Added;
            row.DeltaBytes = currentItem.Bytes;
            return row;
        }

        if (!currentItem.Bytes.HasValue || !before.Bytes.HasValue)
        {
            // Одна из сторон не измерена — сравнение невозможно (честно, без «0»).
            row.Change = DiskUsageChange.Unknown;
            return row;
        }

        var delta = currentItem.Bytes.Value - before.Bytes.Value;
        row.DeltaBytes = delta;
        if (before.Bytes.Value > 0)
            row.DeltaPercent = delta * 100.0 / before.Bytes.Value;

        if (Math.Abs(delta) <= SameThresholdBytes)
            row.Change = DiskUsageChange.Same;
        else
            row.Change = delta > 0 ? DiskUsageChange.Grown : DiskUsageChange.Shrunk;

        return row;
    }

    /// <summary>
    /// Итог по снимку: сумма измеренных строк и число строк «нет данных».
    /// </summary>
    public static (long? TotalBytes, int UnknownCount) Summarize(DiskUsageSnapshot? snapshot)
    {
        if (snapshot is null)
            return (null, 0);

        long? total = null;
        var unknown = 0;
        foreach (var item in snapshot.Items)
        {
            if (item is null)
                continue;
            if (item.Bytes.HasValue)
                total = (total ?? 0) + item.Bytes.Value;
            else
                unknown++;
        }
        return (total, unknown);
    }
}
