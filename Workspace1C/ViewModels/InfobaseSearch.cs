using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Workspace1C.Models;

namespace Workspace1C.ViewModels;

internal static class InfobaseSearch
{
    internal record Field(string Name, string Label, Func<Infobase, string?> Read);

    internal static readonly Field[] Fields =
    {
        new("Id", "Идентификатор", b => b.Id),
        new("Name", "Имя", b => b.Name),
        new("ConfigurationName", "Конфигурация", b => b.ConfigurationName),
        new("ConfigurationVersion", "Номер релиза", b => b.ConfigurationVersion),
        new("Description", "Описание", b => b.Description),
        new("Group", "Группа", b => b.Group),
        new("PlatformVersion", "Версия платформы", b => b.PlatformVersion),
        new("ServerDatabaseDisplay", "Сервер и база", b => b.ServerDatabaseDisplay),
        new("ConnectionPathDisplay", "Путь", b => b.ConnectionPathDisplay),
        new("ConnectionTypeDisplay", "Тип базы", b => b.ConnectionTypeDisplay),
        new("Architecture", "Разрядность", b => b.ArchitectureDisplay),
        new("ClientType", "Клиент", b => b.ClientTypeDisplay),
        new("LaunchMode", "Режим запуска", b => b.LaunchMode),
        new("UpdateConfigCode", "Код конфигурации", b => b.UpdateConfigCode),
        new("Tags", "Теги", b => string.Join(" ", b.Tags))
    };

    private static bool MatchesText(Infobase item, string query, Func<Infobase, string> note)
    {
        var variants = Workspace1C.Services.KeyboardLayoutConverter.ExpandQueryVariants(query);
        foreach (var variant in variants)
        {
            foreach (var field in Fields)
                if (field.Read(item)?.Contains(variant, StringComparison.OrdinalIgnoreCase) == true)
                    return true;
            if (item.ConnectionStringDisplay?.Contains(variant, StringComparison.OrdinalIgnoreCase) == true
                || note(item)?.Contains(variant, StringComparison.OrdinalIgnoreCase) == true)
                return true;
        }
        return false;
    }

    private static readonly Regex Token = new(@"(?:[^\s""]+|""[^""]*""?)+", RegexOptions.Compiled);
    private static readonly List<Field> Recent = new();

    private static Field? Find(string name) =>
        Array.Find(Fields, field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    internal static bool Matches(Infobase item, string query, Func<Infobase, string> note)
    {
        foreach (Match match in Token.Matches(query))
        {
            var term = match.Value;
            int separator = term.IndexOf('=');
            var field = separator > 0 ? Find(term[..separator]) : null;
            if (field == null)
            {
                if (!MatchesText(item, term.Trim('"'), note))
                    return false;
            }
            else
            {
                var value = term[(separator + 1)..].Trim('"');
                if (value.Length > 0)
                {
                    var fieldVal = field.Read(item);
                    var matched = false;
                    foreach (var variant in Workspace1C.Services.KeyboardLayoutConverter.ExpandQueryVariants(value))
                    {
                        if (fieldVal?.Contains(variant, StringComparison.OrdinalIgnoreCase) == true)
                        {
                            matched = true;
                            break;
                        }
                    }
                    if (!matched)
                        return false;
                }
            }
        }
        return true;
    }

    internal record Suggestion(string Label, string Text, int Caret, Field? Selected)
    {
        internal void Remember()
        {
            if (Selected == null) return;
            Recent.Remove(Selected);
            Recent.Insert(0, Selected);
        }
    }

    internal static IEnumerable<Suggestion> Suggest(string text, int caret, IEnumerable<Infobase> bases)
    {
        var current = Token.Matches(text).Cast<Match>()
            .FirstOrDefault(m => m.Index <= caret && caret <= m.Index + m.Length);
        int start = current?.Index ?? caret;
        int end = start + (current?.Length ?? 0);
        string prefix = text[start..caret];
        int separator = prefix.IndexOf('=');
        if (separator > 0 && Find(prefix[..separator]) is { } field)
        {
            var head = text[..(start + separator + 1)];
            var values = bases.Where(b => !b.IsPrivate).Select(field.Read)
                .Where(v => !string.IsNullOrWhiteSpace(v) && !v.Contains('"'))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, StringComparer.CurrentCultureIgnoreCase);
            foreach (var value in values)
            {
                var result = head + (value!.Any(char.IsWhiteSpace) ? "\"" + value + "\"" : value);
                yield return new(value!, result + text[end..], result.Length, null);
            }
            yield break;
        }

        foreach (var option in Recent.Concat(Fields.OrderBy(f => f.Label)).Distinct())
        {
            string result = text[..start] + option.Name + "=";
            yield return new($"{option.Name} ({option.Label})", result + text[end..], result.Length, option);
        }
    }
}
