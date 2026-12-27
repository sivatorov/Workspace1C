using System;
using System.Collections.Generic;
using System.Text;

namespace Workspace1C.Services;

/// <summary>
/// Конвертация текста при ошибочной раскладке клавиатуры (QWERTY ↔ ЙЦУКЕН).
/// Используется в умном поиске списка баз (<c>InfobaseSearch</c>), чтобы запрос
/// вроде <c>&lt;e[ufknthtz</c> находил «Бухгалтерия», а <c>rflhs</c> — «Кадры».
/// </summary>
public static class KeyboardLayoutConverter
{
    private const string EnChars = "`qwertyuiop[]asdfghjkl;'zxcvbnm,./~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>?";
    private const string RuChars = "ёйцукенгшщзхъфывапролджэячсмитьбю.ЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,";

    private static readonly Dictionary<char, char> EnToRuMap = BuildMap(EnChars, RuChars);
    private static readonly Dictionary<char, char> RuToEnMap = BuildMap(RuChars, EnChars);

    private static Dictionary<char, char> BuildMap(string from, string to)
    {
        var map = new Dictionary<char, char>(from.Length);
        var len = Math.Min(from.Length, to.Length);
        for (int i = 0; i < len; i++)
            map.TryAdd(from[i], to[i]);
        return map;
    }

    /// <summary>Преобразует символы английской раскладки QWERTY в русскую ЙЦУКЕН.</summary>
    public static string SwapEnToRu(string input) => Convert(input, EnToRuMap);

    /// <summary>Преобразует символы русской раскладки ЙЦУКЕН в английскую QWERTY.</summary>
    public static string SwapRuToEn(string input) => Convert(input, RuToEnMap);

    /// <summary>
    /// Возвращает варианты поискового токена: исходную строку и (если отличаются)
    /// варианты в противоположной раскладке RU↔EN.
    /// </summary>
    public static IReadOnlyList<string> ExpandQueryVariants(string query)
    {
        if (string.IsNullOrEmpty(query))
            return Array.Empty<string>();

        var result = new List<string>(3) { query };
        var toRu = SwapEnToRu(query);
        if (!string.Equals(toRu, query, StringComparison.OrdinalIgnoreCase))
            result.Add(toRu);

        var toEn = SwapRuToEn(query);
        if (!string.Equals(toEn, query, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(toEn, toRu, StringComparison.OrdinalIgnoreCase))
        {
            result.Add(toEn);
        }

        return result;
    }

    private static string Convert(string input, Dictionary<char, char> map)
    {
        if (string.IsNullOrEmpty(input))
            return input ?? string.Empty;

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
            sb.Append(map.TryGetValue(ch, out var mapped) ? mapped : ch);
        return sb.ToString();
    }
}
