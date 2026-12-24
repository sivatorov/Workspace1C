using System;
using System.Collections.Generic;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Чистая логика аудита паролей и входов (пункт 1 бесплатной редакции): по списку
/// пользователей базы, их ролям и данным о последней активности строит список
/// находок с категориями и уровнями важности. Не зависит от UI и платформы,
/// покрыта юнит-тестами (<c>InfobaseAccessAuditAnalyzerTests</c>).
/// </summary>
public static class InfobaseAccessAuditAnalyzer
{
    /// <summary>
    /// Строит находки по одной базе.
    /// </summary>
    /// <param name="infobase">База (для идентификации находок).</param>
    /// <param name="users">Пользователи базы (из COM-коннектора).</param>
    /// <param name="rolesByUser">Роли пользователей (ключ — имя пользователя).</param>
    /// <param name="lastSeenByUser">
    /// Последняя активность по журналу регистрации (ключ — имя пользователя).
    /// <c>null</c> — данные недоступны, проверка «давно не входил» пропускается;
    /// пустой словарь — журнал прочитан, но активности не найдено.
    /// </param>
    /// <param name="options">Настройки аудита.</param>
    /// <param name="nowLocal">Текущее локальное время (для расчёта давности).</param>
    public static List<AccessAuditFinding> Analyze(
        Infobase infobase,
        IReadOnlyList<InfobaseUserInfo> users,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? rolesByUser,
        IReadOnlyDictionary<string, DateTime?>? lastSeenByUser,
        InfobaseAccessAuditOptions options,
        DateTime nowLocal)
    {
        var findings = new List<AccessAuditFinding>();
        if (users is null || users.Count == 0)
            return findings;

        options ??= InfobaseAccessAuditOptions.CreateDefault();
        var adminRoles = options.AdminRoles ?? new List<string>();
        var staleDays = options.StaleDays > 0 ? options.StaleDays : InfobaseAccessAuditOptions.DefaultStaleDays;

        foreach (var user in users)
        {
            if (user is null || string.IsNullOrWhiteSpace(user.Name))
                continue;
            var name = user.Name.Trim();
            var roles = ResolveRoles(name, rolesByUser);
            var isAdmin = IsAdministrator(name, rolesByUser, adminRoles);

            DateTime? lastSeen = null;
            if (lastSeenByUser is not null && lastSeenByUser.TryGetValue(name, out var seen))
                lastSeen = seen;
            int? days = lastSeen.HasValue
                ? Math.Max(0, (int)Math.Floor((nowLocal - lastSeen.Value).TotalDays))
                : null;

            if (options.CheckDisabled && user.IsLoginDisabled)
            {
                findings.Add(Make(infobase, user, roles, AccessAuditCategory.DisabledLogin,
                    AccessAuditSeverity.Info, isAdmin, lastSeen, days));
            }

            if (options.CheckPasswordless && !user.IsLoginDisabled && user.StandardAuthentication && !user.PasswordIsSet)
            {
                findings.Add(Make(infobase, user, roles, AccessAuditCategory.Passwordless,
                    isAdmin ? AccessAuditSeverity.High : AccessAuditSeverity.Warning, isAdmin, lastSeen, days));
            }

            if (options.CheckAdministrators && isAdmin)
            {
                findings.Add(Make(infobase, user, roles, AccessAuditCategory.Administrator,
                    AccessAuditSeverity.High, isAdmin, lastSeen, days));
            }

            if (options.CheckVisibleInList && !user.IsLoginDisabled && user.ShowInList)
            {
                findings.Add(Make(infobase, user, roles, AccessAuditCategory.VisibleInList,
                    isAdmin ? AccessAuditSeverity.High : AccessAuditSeverity.Warning, isAdmin, lastSeen, days));
            }

            // Проверка «давно не входил» выполняется только когда данные журнала доступны
            // (lastSeenByUser != null): иначе все пользователи ложно считались бы «давними».
            if (options.CheckStaleLogin && !user.IsLoginDisabled && lastSeenByUser is not null)
            {
                var stale = lastSeen is null || days is null || days.Value >= staleDays;
                if (stale)
                {
                    findings.Add(Make(infobase, user, roles, AccessAuditCategory.StaleLogin,
                        isAdmin ? AccessAuditSeverity.High : AccessAuditSeverity.Warning, isAdmin, lastSeen, days));
                }
            }
        }

        return findings;
    }

    /// <summary>Пользователь имеет одну из административных ролей (без учёта регистра).</summary>
    public static bool IsAdministrator(
        string userName,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? rolesByUser,
        IReadOnlyList<string>? adminRoles)
    {
        if (rolesByUser is null || adminRoles is null || adminRoles.Count == 0 || string.IsNullOrWhiteSpace(userName))
            return false;
        if (!rolesByUser.TryGetValue(userName, out var roles) || roles is null)
            return false;
        foreach (var role in roles)
        {
            if (string.IsNullOrWhiteSpace(role))
                continue;
            var trimmed = role.Trim();
            foreach (var admin in adminRoles)
            {
                if (string.IsNullOrWhiteSpace(admin))
                    continue;
                if (string.Equals(trimmed, admin.Trim(), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private static List<string> ResolveRoles(
        string userName, IReadOnlyDictionary<string, IReadOnlyList<string>>? rolesByUser)
    {
        if (rolesByUser is not null && rolesByUser.TryGetValue(userName, out var roles) && roles is not null)
            return new List<string>(roles);
        return new List<string>();
    }

    private static AccessAuditFinding Make(
        Infobase? infobase,
        InfobaseUserInfo user,
        List<string> roles,
        AccessAuditCategory category,
        AccessAuditSeverity severity,
        bool isAdmin,
        DateTime? lastSeen,
        int? days) => new()
    {
        InfobaseId = infobase?.Id ?? string.Empty,
        InfobaseName = infobase?.Name ?? string.Empty,
        UserName = user.Name.Trim(),
        FullName = user.FullName ?? string.Empty,
        Category = category,
        Severity = severity,
        PasswordIsSet = user.PasswordIsSet,
        ShowInList = user.ShowInList,
        IsAdministrator = isAdmin,
        LoginDisabled = user.IsLoginDisabled,
        Roles = roles,
        LastSeenLocal = lastSeen,
        DaysSinceLastSeen = days
    };
}
