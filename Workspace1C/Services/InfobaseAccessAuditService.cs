using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>Прогресс аудита паролей и входов (для статус-строки и журнала окна).</summary>
public sealed class AccessAuditProgress
{
    public int BaseIndex { get; init; }

    public int BaseCount { get; init; }

    public string BaseName { get; init; } = string.Empty;

    /// <summary>Шаг обработки базы: «users» — чтение пользователей/ролей, «journal» — чтение ЖР.</summary>
    public string Step { get; init; } = string.Empty;
}

/// <summary>
/// Оркестрация аудита паролей и входов (пункт 1 бесплатной редакции): по каждой
/// базе читает пользователей и их роли через <see cref="InfobaseUsersService"/>
/// (COM-коннектор, только Windows), при необходимости — активность из журнала
/// регистрации, и передаёт данные в чистый
/// <see cref="InfobaseAccessAuditAnalyzer"/>. Функция только читающая.
/// </summary>
public static class InfobaseAccessAuditService
{
    /// <summary>
    /// Выполняет аудит по указанным базам. Ошибка отдельной базы не прерывает
    /// остальные: она попадает в <see cref="AccessAuditBaseResult.Error"/>.
    /// </summary>
    public static async Task<AccessAuditReport> RunAsync(
        IEnumerable<Infobase>? infobases,
        InfobaseAccessAuditOptions? options,
        IProgress<AccessAuditProgress>? progress,
        CancellationToken ct)
    {
        options ??= InfobaseAccessAuditOptions.CreateDefault();
        var report = new AccessAuditReport();
        var targets = (infobases ?? Array.Empty<Infobase>())
            .Where(ib => ib is not null && ib.Connection is not null)
            .ToList();

        var index = 0;
        foreach (var infobase in targets)
        {
            ct.ThrowIfCancellationRequested();
            index++;

            var baseResult = new AccessAuditBaseResult
            {
                InfobaseId = infobase.Id ?? string.Empty,
                InfobaseName = infobase.Name ?? string.Empty
            };
            report.Bases.Add(baseResult);

            progress?.Report(new AccessAuditProgress
            {
                BaseIndex = index,
                BaseCount = targets.Count,
                BaseName = baseResult.InfobaseName,
                Step = "users"
            });

            try
            {
                var list = await InfobaseUsersService.ListAsync(infobase, ct).ConfigureAwait(false);
                if (!list.Success)
                {
                    baseResult.Error = list.Error;
                    continue;
                }

                baseResult.Success = true;
                baseResult.UserCount = list.Users.Count;

                var rolesByUser = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var user in list.Users)
                {
                    ct.ThrowIfCancellationRequested();
                    if (user is null || string.IsNullOrWhiteSpace(user.Name))
                        continue;
                    var roles = await InfobaseUsersService.GetUserRolesAsync(infobase, user.Name, ct).ConfigureAwait(false);
                    if (roles.Success && roles.Found)
                        rolesByUser[user.Name.Trim()] = roles.Roles;
                }

                IReadOnlyDictionary<string, DateTime?>? lastSeen = null;
                if (options.CheckStaleLogin)
                {
                    progress?.Report(new AccessAuditProgress
                    {
                        BaseIndex = index,
                        BaseCount = targets.Count,
                        BaseName = baseResult.InfobaseName,
                        Step = "journal"
                    });
                    lastSeen = await Task.Run(
                        () => InfobaseLastSeenReader.Read(infobase, options.StaleDays, ct), ct).ConfigureAwait(false);
                }

                // Журнал недоступен (клиент-серверная база, нет доступа, ошибка чтения) —
                // проверка «давно не входившие» не выполнялась: признак нужен отчёту.
                baseResult.StaleLoginDataAvailable = options.CheckStaleLogin && lastSeen is not null;

                baseResult.Findings.AddRange(InfobaseAccessAuditAnalyzer.Analyze(
                    infobase, list.Users, rolesByUser, lastSeen, options, DateTime.Now));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                baseResult.Error = ex.Message;
            }
        }

        return report;
    }
}
