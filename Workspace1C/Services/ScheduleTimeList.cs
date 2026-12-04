using System.Globalization;
using System.Linq;

namespace Workspace1C.Services;

/// <summary>
/// Чистый разбор, валидация и форматирование списка времён суток (issue #199):
/// «08:00, 13:00, 18:30». Единая точка для планировщика
/// (<see cref="ScheduleCalculator"/>, <see cref="ScheduleCatchUpCalculator"/>),
/// синхронизации ИБ по расписанию и окон задания/настроек, чтобы не дублировать
/// правила разбора в разных местах.
/// <para>
/// Поддерживаются значения вида <c>HH:mm</c> и <c>H:mm</c> (час с ведущим нулём и без),
/// разделители — запятая и точка с запятой, пробелы вокруг значений игнорируются.
/// Невалидные и повторяющиеся значения отбрасываются, результат нормализуется к виду
/// <c>HH:mm</c> и сортируется по возрастанию. Одиночное значение поддерживается как
/// частный случай списка из одного элемента (обратная совместимость).
/// </para>
/// </summary>
public static class ScheduleTimeList
{
    /// <summary>Допустимые форматы времени суток (час с ведущим нулём и без).</summary>
    private static readonly string[] Formats = { @"hh\:mm", @"h\:mm" };

    /// <summary>Разделители значений в строке расписания.</summary>
    private static readonly char[] Separators = { ',', ';' };

    /// <summary>
    /// Разбирает строку расписания в нормализованный список времён суток:
    /// невалидные значения отбрасываются, дубликаты удаляются, результат
    /// сортируется по возрастанию. Пустая/невалидная строка — пустой список.
    /// </summary>
    public static IReadOnlyList<TimeSpan> Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Array.Empty<TimeSpan>();

        var result = new List<TimeSpan>();
        foreach (var token in raw.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (TryParseToken(token, out var time) && !result.Contains(time))
                result.Add(time);
        }

        result.Sort();
        return result;
    }

    /// <summary>
    /// Разбирает одно значение времени (без разделителей). Допускаются <c>HH:mm</c> и
    /// <c>H:mm</c>; значения вне диапазона [00:00, 24:00) считаются невалидными.
    /// </summary>
    public static bool TryParseToken(string? token, out TimeSpan time)
    {
        time = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(token))
            return false;
        if (!TimeSpan.TryParseExact(token.Trim(), Formats, CultureInfo.InvariantCulture, out var parsed))
            return false;
        if (parsed < TimeSpan.Zero || parsed >= TimeSpan.FromDays(1))
            return false;

        time = parsed;
        return true;
    }

    /// <summary>
    /// Пытается разобрать строку расписания. <c>true</c>, если найден хотя бы один
    /// валидный момент времени (невалидные значения при этом отбрасываются).
    /// </summary>
    public static bool TryParse(string? raw, out IReadOnlyList<TimeSpan> times)
    {
        times = Parse(raw);
        return times.Count > 0;
    }

    /// <summary>
    /// Строгая проверка строки расписания для валидации в UI: строка непустая и КАЖДОЕ
    /// непустое значение является корректным временем суток. В отличие от
    /// <see cref="Parse"/>, невалидные значения не игнорируются — они делают результат
    /// <c>false</c>, чтобы окно показало понятное сообщение об ошибке.
    /// </summary>
    public static bool IsValid(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var any = false;
        foreach (var token in raw.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TryParseToken(token, out _))
                return false;
            any = true;
        }

        return any;
    }

    /// <summary>Форматирует список времён в строку <c>HH:mm, HH:mm</c>.</summary>
    public static string Format(IEnumerable<TimeSpan> times)
        => string.Join(", ", times.Select(t => t.ToString(@"hh\:mm", CultureInfo.InvariantCulture)));

    /// <summary>
    /// Нормализует произвольную строку расписания к каноническому виду
    /// <c>HH:mm, HH:mm</c>. Пустая/невалидная строка — пустая строка.
    /// </summary>
    public static string Normalize(string? raw)
        => Format(Parse(raw));
}
