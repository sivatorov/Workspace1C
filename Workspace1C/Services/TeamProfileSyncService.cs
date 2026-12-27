using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Экспорт и импорт командного профиля оформления (группы, цвета, иконки баз и теги)
/// БЕЗ паролей, учётных данных, строк подключения и приватных баз.
/// Позволяет команде синхронизировать единую структуру и визуальное оформление баз.
/// </summary>
public static class TeamProfileSyncService
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Формирует командный профиль (без паролей и приватных баз).</summary>
    public static TeamProfileBundle BuildBundle(
        IEnumerable<Infobase> infobases,
        IEnumerable<Group> groups)
    {
        var bundle = new TeamProfileBundle
        {
            SchemaVersion = CurrentSchemaVersion,
            ExportedAtUtc = DateTime.UtcNow
        };

        foreach (var g in (groups ?? Array.Empty<Group>())
                     .Where(g => g is not null && !string.IsNullOrWhiteSpace(g.Name))
                     .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase))
        {
            bundle.Groups.Add(new TeamGroupEntry
            {
                Name = g.Name,
                Description = string.IsNullOrWhiteSpace(g.Description) ? null : g.Description,
                Color = string.IsNullOrWhiteSpace(g.Color) ? null : g.Color,
                IconColor = string.IsNullOrWhiteSpace(g.IconColor) ? null : g.IconColor,
                Icon = string.IsNullOrWhiteSpace(g.Icon) ? null : g.Icon
            });
        }

        foreach (var ib in (infobases ?? Array.Empty<Infobase>())
                     .Where(ib => ib is not null && !ib.IsPrivate && !string.IsNullOrWhiteSpace(ib.Name))
                     .OrderBy(ib => ib.Name, StringComparer.OrdinalIgnoreCase))
        {
            bundle.Bases.Add(new TeamInfobaseEntry
            {
                Id = string.IsNullOrWhiteSpace(ib.Id) ? null : ib.Id,
                Name = ib.Name,
                Folder = string.IsNullOrWhiteSpace(ib.Group) ? null : ib.Group,
                Icon = string.IsNullOrWhiteSpace(ib.Icon) ? null : ib.Icon,
                IconColor = string.IsNullOrWhiteSpace(ib.IconColor) ? null : ib.IconColor,
                Description = string.IsNullOrWhiteSpace(ib.Description) ? null : ib.Description,
                Tags = ib.Tags?.Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
                    .ToList() ?? new List<string>()
            });
        }

        return bundle;
    }

    public static string Serialize(TeamProfileBundle bundle)
        => JsonSerializer.Serialize(bundle ?? new TeamProfileBundle(), JsonOptions);

    public static TeamProfileBundle? Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        return JsonSerializer.Deserialize<TeamProfileBundle>(json, JsonOptions);
    }

    public static void ExportToFile(string path, IEnumerable<Infobase> infobases, IEnumerable<Group> groups)
    {
        var bundle = BuildBundle(infobases, groups);
        File.WriteAllText(path, Serialize(bundle), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static TeamProfileImportResult ImportFromFile(
        string path,
        IEnumerable<Infobase> infobases,
        IEnumerable<Group> groups)
    {
        var json = File.ReadAllText(path, Encoding.UTF8);
        var bundle = Deserialize(json)
            ?? throw new InvalidDataException("Team profile JSON is empty or invalid.");
        return ApplyBundle(bundle, infobases, groups);
    }

    /// <summary>
    /// Неразрушающе применяет командный профиль к текущему списку баз и групп:
    /// обновляет оформление групп (цвет, иконка) и метаданные совпавших не-приватных
    /// баз (иконка, цвет, папка, объединение тегов). Пароли и подключения не затрагиваются.
    /// </summary>
    public static TeamProfileImportResult ApplyBundle(
        TeamProfileBundle bundle,
        IEnumerable<Infobase> infobases,
        IEnumerable<Group> groups)
    {
        if (bundle is null)
            throw new ArgumentNullException(nameof(bundle));

        int updatedGroups = 0;
        int updatedBases = 0;
        int skippedBases = 0;

        if (groups is not null && bundle.Groups is not null)
        {
            var groupByName = groups
                .Where(g => g is not null && !string.IsNullOrWhiteSpace(g.Name))
                .GroupBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var entry in bundle.Groups)
            {
                if (string.IsNullOrWhiteSpace(entry.Name))
                    continue;
                if (!groupByName.TryGetValue(entry.Name, out var existing))
                    continue;

                bool changed = false;
                if (!string.IsNullOrWhiteSpace(entry.Color) && !string.Equals(existing.Color, entry.Color, StringComparison.OrdinalIgnoreCase))
                {
                    existing.Color = entry.Color;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(entry.IconColor) && !string.Equals(existing.IconColor, entry.IconColor, StringComparison.OrdinalIgnoreCase))
                {
                    existing.IconColor = entry.IconColor;
                    changed = true;
                }
                if (entry.Icon is not null && !string.Equals(existing.Icon, entry.Icon, StringComparison.Ordinal))
                {
                    existing.Icon = entry.Icon;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(entry.Description) && string.IsNullOrWhiteSpace(existing.Description))
                {
                    existing.Description = entry.Description;
                    changed = true;
                }

                if (changed)
                    updatedGroups++;
            }
        }

        if (infobases is not null && bundle.Bases is not null)
        {
            var byId = infobases
                .Where(ib => ib is not null && !ib.IsPrivate && !string.IsNullOrWhiteSpace(ib.Id))
                .GroupBy(ib => ib.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var byName = infobases
                .Where(ib => ib is not null && !ib.IsPrivate && !string.IsNullOrWhiteSpace(ib.Name))
                .GroupBy(ib => ib.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var entry in bundle.Bases)
            {
                Infobase? target = null;
                if (!string.IsNullOrWhiteSpace(entry.Id))
                    byId.TryGetValue(entry.Id, out target);
                if (target is null && !string.IsNullOrWhiteSpace(entry.Name))
                    byName.TryGetValue(entry.Name, out target);

                if (target is null)
                {
                    skippedBases++;
                    continue;
                }

                bool changed = false;
                if (!string.IsNullOrWhiteSpace(entry.Icon) && !string.Equals(target.Icon, entry.Icon, StringComparison.Ordinal))
                {
                    target.Icon = entry.Icon;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(entry.IconColor) && !string.Equals(target.IconColor, entry.IconColor, StringComparison.OrdinalIgnoreCase))
                {
                    target.IconColor = entry.IconColor;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(entry.Folder) && !string.Equals(target.Group, entry.Folder, StringComparison.Ordinal))
                {
                    target.Group = entry.Folder;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(entry.Description) && string.IsNullOrWhiteSpace(target.Description))
                {
                    target.Description = entry.Description;
                    changed = true;
                }
                if (entry.Tags is { Count: > 0 })
                {
                    var existingTags = new HashSet<string>(target.Tags, StringComparer.OrdinalIgnoreCase);
                    foreach (var tag in entry.Tags)
                    {
                        if (!string.IsNullOrWhiteSpace(tag) && existingTags.Add(tag.Trim()))
                        {
                            target.Tags.Add(tag.Trim());
                            changed = true;
                        }
                    }
                }

                if (changed)
                    updatedBases++;
            }
        }

        return new TeamProfileImportResult(updatedBases, updatedGroups, skippedBases);
    }
}

public sealed class TeamProfileBundle
{
    public int SchemaVersion { get; set; } = TeamProfileSyncService.CurrentSchemaVersion;
    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;
    public List<TeamGroupEntry> Groups { get; set; } = new();
    public List<TeamInfobaseEntry> Bases { get; set; } = new();
}

public sealed class TeamGroupEntry
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Color { get; set; }
    public string? IconColor { get; set; }
    public string? Icon { get; set; }
}

public sealed class TeamInfobaseEntry
{
    public string? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Folder { get; set; }
    public string? Icon { get; set; }
    public string? IconColor { get; set; }
    public string? Description { get; set; }
    public List<string> Tags { get; set; } = new();
}

public readonly record struct TeamProfileImportResult(
    int UpdatedBases,
    int UpdatedGroups,
    int UnmatchedBases);
