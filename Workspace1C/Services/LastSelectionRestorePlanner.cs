using System;
using System.Collections.Generic;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>Тип строки, которую нужно восстановить при запуске (issue #182).</summary>
public enum LastSelectionTargetKind
{
    /// <summary>Восстанавливать нечего (нет сохранённых значений или цель не найдена).</summary>
    None,

    /// <summary>Последняя активная строка — информационная база (ищется по Id).</summary>
    Infobase,

    /// <summary>Последняя активная строка — группа (ищется по полному пути).</summary>
    Group
}

/// <summary>
/// Секция списка, в которой пользователь выделил последнюю базу (issue #187).
/// Закреплённая база присутствует в дереве дважды — копией в узле «Закреплённые»
/// и строкой в физической группе; без сохранённой секции после перезапуска
/// восстанавливалась копия из «Закреплённых», даже если пользователь работал
/// со строкой в группе (жалоба 7OH).
/// </summary>
public enum LastSelectionScope
{
    /// <summary>Секция не сохранена/неизвестна — прежнее поведение (приоритет «Закреплённых»).</summary>
    Auto,

    /// <summary>Пользователь выделил копию строки в узле «Закреплённые».</summary>
    Pinned,

    /// <summary>Пользователь выделил строку в физической группе («Все базы»/«Без группы»).</summary>
    Home
}

/// <summary>
/// Разбор и форматирование строкового значения <c>AppSettings.LastSelectionScope</c>
/// (issue #187). Неизвестные/пустые значения трактуются как
/// <see cref="LastSelectionScope.Auto"/> — обратная совместимость со старыми settings.json.
/// </summary>
public static class LastSelectionScopeParser
{
    /// <summary>Строковое значение секции «Закреплённые».</summary>
    public const string Pinned = "Pinned";

    /// <summary>Строковое значение секции «физическая группа».</summary>
    public const string Home = "Home";

    /// <summary>Разбирает сохранённое значение (регистр не важен, пробелы обрезаются).</summary>
    public static LastSelectionScope Parse(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (string.Equals(text, Pinned, StringComparison.OrdinalIgnoreCase))
            return LastSelectionScope.Pinned;
        if (string.Equals(text, Home, StringComparison.OrdinalIgnoreCase))
            return LastSelectionScope.Home;
        return LastSelectionScope.Auto;
    }

    /// <summary>Строковое значение для сохранения; <see cref="LastSelectionScope.Auto"/> — пусто.</summary>
    public static string Format(LastSelectionScope scope) => scope switch
    {
        LastSelectionScope.Pinned => Pinned,
        LastSelectionScope.Home => Home,
        _ => string.Empty
    };

    /// <summary>Нормализует сохранённое значение (неизвестное становится пустой строкой).</summary>
    public static string Normalize(string? value) => Format(Parse(value));
}

/// <summary>
/// Цель восстановления последней активной строки списка баз (issue #182):
/// вид строки, сохранённое значение (Id базы либо полный путь группы) и секция
/// выделения (issue #187).
/// </summary>
/// <param name="Kind">Вид восстанавливаемой строки.</param>
/// <param name="Value">Id базы или полный путь группы (пусто для <see cref="LastSelectionTargetKind.None"/>).</param>
/// <param name="Scope">
/// Секция, в которой строка была выделена пользователем (issue #187);
/// <see cref="LastSelectionScope.Auto"/> — секция не сохранена.
/// </param>
public readonly record struct LastSelectionTarget(
    LastSelectionTargetKind Kind,
    string Value,
    LastSelectionScope Scope = LastSelectionScope.Auto)
{
    /// <summary>Восстанавливать нечего.</summary>
    public static LastSelectionTarget None =>
        new(LastSelectionTargetKind.None, string.Empty, LastSelectionScope.Auto);

    /// <summary>true, если цель отсутствует.</summary>
    public bool IsNone => Kind == LastSelectionTargetKind.None;
}

/// <summary>
/// Чистая платформенно-независимая логика восстановления последней активной строки
/// списка баз (issue #182). Выделена из WPF-кода главного окна, чтобы одинаково
/// использоваться WPF и Avalonia-оболочкой и покрываться юнит-тестами без UI.
///
/// Правило выбора (приоритет как в прежнем WPF-коде): сохранённая база имеет
/// приоритет над сохранённой группой. Если Id базы задан, но такой базы в текущем
/// списке нет (удалена/импортирована заново), используется путь группы — иначе
/// после перезапуска не выделялось бы ничего (симптом issue #182).
/// </summary>
public static class LastSelectionRestorePlanner
{
    /// <summary>
    /// Определяет цель восстановления по сохранённым значениям настроек.
    /// </summary>
    /// <param name="lastSelectedInfobaseId">Id последней выбранной базы (может быть пустым).</param>
    /// <param name="lastSelectedGroupPath">Полный путь последней выбранной группы (может быть пустым).</param>
    /// <param name="infobaseExists">
    /// Проверка наличия базы с указанным Id в текущем списке. null — считать, что база есть
    /// (чистый выбор без обращения к данным).
    /// </param>
    /// <param name="lastSelectionScope">
    /// Сохранённая секция выделения (issue #187): <c>Pinned</c>/<c>Home</c>/пусто.
    /// Пусто — автоопределение (прежнее поведение).
    /// </param>
    /// <returns>Цель восстановления; <see cref="LastSelectionTargetKind.None"/>, если восстанавливать нечего.</returns>
    public static LastSelectionTarget Plan(
        string? lastSelectedInfobaseId,
        string? lastSelectedGroupPath,
        Func<string, bool>? infobaseExists = null,
        string? lastSelectionScope = null)
    {
        var infobaseId = (lastSelectedInfobaseId ?? string.Empty).Trim();
        var groupPath = (lastSelectedGroupPath ?? string.Empty).Trim();
        var scope = LastSelectionScopeParser.Parse(lastSelectionScope);

        // Приоритет базы: она восстанавливается, если Id задан и база ещё есть в списке.
        if (infobaseId.Length > 0 && (infobaseExists is null || infobaseExists(infobaseId)))
            return new LastSelectionTarget(LastSelectionTargetKind.Infobase, infobaseId, scope);

        // База не найдена (или Id пуст) — пробуем группу: путь мог сохраниться
        // от предыдущего выбора и остаётся валидным.
        if (groupPath.Length > 0)
            return new LastSelectionTarget(LastSelectionTargetKind.Group, groupPath, scope);

        return LastSelectionTarget.None;
    }

    /// <summary>
    /// Возвращает цепочку путей-предков для полного пути группы, включая сам путь:
    /// для «A / B / C» — [«A», «A / B», «A / B / C»]. Нужна, чтобы при восстановлении
    /// раскрыть свёрнутые группы-предки и материализовать строку цели (issue #182).
    /// </summary>
    /// <param name="fullPath">Полный путь группы (разделитель — <see cref="GroupHierarchyHelper.PathSeparator"/>).</param>
    public static IReadOnlyList<string> GetGroupAncestorPaths(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            return Array.Empty<string>();

        var segments = fullPath.Split(
            new[] { GroupHierarchyHelper.PathSeparator },
            StringSplitOptions.RemoveEmptyEntries);

        var result = new List<string>(segments.Length);
        var current = string.Empty;
        foreach (var raw in segments)
        {
            var segment = raw.Trim();
            if (segment.Length == 0)
                continue;
            current = current.Length == 0
                ? segment
                : current + GroupHierarchyHelper.PathSeparator + segment;
            result.Add(current);
        }
        return result;
    }
}
