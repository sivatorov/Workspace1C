using System;
using System.Collections.Generic;
using System.Linq;

namespace Workspace1C.Models;

/// <summary>
/// Пользователь ИБ с ролями и группами доступа БСП (пункт 4 бесплатной редакции
/// «Права пользователя»). Данные читаются через COM-коннектор; модель чистая,
/// без зависимостей от UI.
/// </summary>
public sealed class UserRightsUser
{
    public string Name { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    /// <summary>Имена ролей пользователя (как в конфигураторе).</summary>
    public List<string> Roles { get; set; } = new();

    /// <summary>Наименования групп доступа БСП (если подсистема есть в конфигурации).</summary>
    public List<string> AccessGroups { get; set; } = new();
}

/// <summary>Результат чтения прав по одной информационной базе.</summary>
public sealed class UserRightsBaseResult
{
    public string InfobaseId { get; set; } = string.Empty;

    public string InfobaseName { get; set; } = string.Empty;

    /// <summary>Пользователи прочитаны (иначе — см. <see cref="Error"/>).</summary>
    public bool Success { get; set; }

    /// <summary>Текст ошибки чтения (null — успешно).</summary>
    public string? Error { get; set; }

    /// <summary>Прочитано пользователей.</summary>
    public int UserCount { get; set; }

    /// <summary>
    /// В конфигурации найдена и прочитана подсистема групп доступа БСП
    /// (<c>Справочник.ГруппыДоступа</c>). <c>false</c> — конфигурация не содержит БСП
    /// либо чтение групп доступа недоступно (роли при этом прочитаны).
    /// </summary>
    public bool AccessGroupsAvailable { get; set; }

    /// <summary>Пользователи с ролями и группами доступа.</summary>
    public List<UserRightsUser> Users { get; set; } = new();
}

/// <summary>Сводный отчёт «Права пользователя» по всем обработанным базам.</summary>
public sealed class UserRightsReport
{
    public List<UserRightsBaseResult> Bases { get; set; } = new();

    public int UserCount => Bases.Where(b => b.Success).Sum(b => b.Users.Count);
}

/// <summary>
/// Результат сравнения ролей и групп доступа двух пользователей: общие, только у
/// первого и только у второго. Чистая модель, используется ViewModel и CSV-экспортом.
/// </summary>
public sealed class UserRightsComparison
{
    public string LeftName { get; set; } = string.Empty;

    public string RightName { get; set; } = string.Empty;

    /// <summary>Роли, которые есть у обоих пользователей.</summary>
    public List<string> Common { get; set; } = new();

    /// <summary>Роли, которые есть только у первого пользователя.</summary>
    public List<string> LeftOnly { get; set; } = new();

    /// <summary>Роли, которые есть только у второго пользователя.</summary>
    public List<string> RightOnly { get; set; } = new();

    /// <summary>Группы доступа БСП, которые есть у обоих пользователей.</summary>
    public List<string> CommonGroups { get; set; } = new();

    /// <summary>Группы доступа БСП, которые есть только у первого пользователя.</summary>
    public List<string> LeftOnlyGroups { get; set; } = new();

    /// <summary>Группы доступа БСП, которые есть только у второго пользователя.</summary>
    public List<string> RightOnlyGroups { get; set; } = new();

    /// <summary>Наборы ролей и групп доступа полностью совпадают (различий нет).</summary>
    public bool Identical =>
        LeftOnly.Count == 0 && RightOnly.Count == 0 &&
        LeftOnlyGroups.Count == 0 && RightOnlyGroups.Count == 0;

    /// <summary>Есть ли хоть одна группа доступа у сравниваемых пользователей.</summary>
    public bool HasGroups =>
        CommonGroups.Count > 0 || LeftOnlyGroups.Count > 0 || RightOnlyGroups.Count > 0;
}

/// <summary>
/// Чистое сравнение наборов ролей и групп доступа двух пользователей (без COM и UI):
/// регистронезависимо, с сортировкой результата по алфавиту.
/// </summary>
public static class UserRightsComparer
{
    public static UserRightsComparison Compare(
        string leftName, IEnumerable<string>? leftRoles,
        string rightName, IEnumerable<string>? rightRoles)
        => Compare(leftName, leftRoles, null, rightName, rightRoles, null);

    public static UserRightsComparison Compare(
        string leftName, IEnumerable<string>? leftRoles, IEnumerable<string>? leftGroups,
        string rightName, IEnumerable<string>? rightRoles, IEnumerable<string>? rightGroups)
    {
        var leftR = new HashSet<string>(Clean(leftRoles), StringComparer.CurrentCultureIgnoreCase);
        var rightR = new HashSet<string>(Clean(rightRoles), StringComparer.CurrentCultureIgnoreCase);
        var leftG = new HashSet<string>(Clean(leftGroups), StringComparer.CurrentCultureIgnoreCase);
        var rightG = new HashSet<string>(Clean(rightGroups), StringComparer.CurrentCultureIgnoreCase);

        static List<string> Sorted(IEnumerable<string> items) =>
            items.OrderBy(r => r, StringComparer.CurrentCultureIgnoreCase).ToList();

        return new UserRightsComparison
        {
            LeftName = leftName ?? string.Empty,
            RightName = rightName ?? string.Empty,
            Common = Sorted(leftR.Intersect(rightR, StringComparer.CurrentCultureIgnoreCase)),
            LeftOnly = Sorted(leftR.Except(rightR, StringComparer.CurrentCultureIgnoreCase)),
            RightOnly = Sorted(rightR.Except(leftR, StringComparer.CurrentCultureIgnoreCase)),
            CommonGroups = Sorted(leftG.Intersect(rightG, StringComparer.CurrentCultureIgnoreCase)),
            LeftOnlyGroups = Sorted(leftG.Except(rightG, StringComparer.CurrentCultureIgnoreCase)),
            RightOnlyGroups = Sorted(rightG.Except(leftG, StringComparer.CurrentCultureIgnoreCase))
        };
    }

    private static IEnumerable<string> Clean(IEnumerable<string>? items) =>
        (items ?? Enumerable.Empty<string>())
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim());
}
