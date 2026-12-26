using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>Прогресс чтения прав пользователей (для статус-строки и журнала окна).</summary>
public sealed class UserRightsProgress
{
    public int BaseIndex { get; init; }

    public int BaseCount { get; init; }

    public string BaseName { get; init; } = string.Empty;

    /// <summary>Индекс текущего пользователя (0 — этап чтения списка пользователей).</summary>
    public int UserIndex { get; init; }

    public int UserCount { get; init; }

    public string UserName { get; init; } = string.Empty;
}

/// <summary>Одна связка «пользователь → группа доступа БСП» из результата чтения.</summary>
public sealed record AccessGroupMembership(string IbUserName, string CatalogUserName, string GroupName);

/// <summary>
/// Оркестрация чтения прав пользователей (пункт 4 бесплатной редакции): по каждой
/// базе читает список пользователей и роли каждого через <see cref="InfobaseUsersService"/>,
/// а также группы доступа БСП (<c>Справочник.ГруппыДоступа</c>, если подсистема есть
/// в конфигурации) через <see cref="ComScriptRunner"/> (COM-коннектор, только Windows).
/// Функция только читающая; пароли не читаются.
/// </summary>
public static class UserRightsService
{
    /// <summary>
    /// Читающий PowerShell-скрипт для извлечения групп доступа БСП: проверяет наличие
    /// <c>Справочник.ГруппыДоступа</c> и <c>Справочник.Пользователи</c> в метаданных
    /// (если конфигурации без БСП — честно возвращает <c>available=false</c>), затем
    /// читает прямых участников и (при наличии <c>РегистрСведений.СоставыГруппПользователей</c>)
    /// участников через группы пользователей, сопоставляя с <c>InfoBaseUsers</c> по UUID.
    /// </summary>
    public const string AccessGroupsOperationBody = @"
function Invoke-Op($c,$q){
try{
$md=G $c 'Metadata'
$cats=G $md 'Catalogs'
$gd=M $cats 'Find' 'ГруппыДоступа'
$us=M $cats 'Find' 'Пользователи'
if($null -eq $gd -or $gd -isnot [System.__ComObject] -or $null -eq $us -or $us -isnot [System.__ComObject]){return @{available=$false;items=@()}}
$tss=G $gd 'TabularSections'
$tsU=M $tss 'Find' 'Пользователи'
if($null -eq $tsU -or $tsU -isnot [System.__ComObject]){return @{available=$false;items=@()}}
$attrs=G $us 'Attributes'
$hasUuid=($null -ne (M $attrs 'Find' 'ИдентификаторПользователяИБ'))
$regs=G $md 'InformationRegisters'
$hasComp=($null -ne (M $regs 'Find' 'СоставыГруппПользователей'))
$uuidExpr=if($hasUuid){'ГД.Пользователь.ИдентификаторПользователяИБ'}else{'NULL'}
$sql='ВЫБРАТЬ РАЗЛИЧНЫЕ ГД.Ссылка.Наименование КАК Группа, ГД.Пользователь.Наименование КАК Польз, '+$uuidExpr+' КАК ИБ ИЗ Справочник.ГруппыДоступа.Пользователи КАК ГД ГДЕ НЕ ГД.Ссылка.ПометкаУдаления И ГД.Пользователь ССЫЛКА Справочник.Пользователи'
if($hasComp){
$uuidExpr2=if($hasUuid){'С.Пользователь.ИдентификаторПользователяИБ'}else{'NULL'}
$sql=$sql+' ОБЪЕДИНИТЬ ВЫБРАТЬ РАЗЛИЧНЫЕ ГД.Ссылка.Наименование, С.Пользователь.Наименование, '+$uuidExpr2+' ИЗ Справочник.ГруппыДоступа.Пользователи КАК ГД ВНУТРЕННЕЕ СОЕДИНЕНИЕ РегистрСведений.СоставыГруппПользователей КАК С ПО ГД.Пользователь = С.ГруппаПользователей ГДЕ НЕ ГД.Ссылка.ПометкаУдаления И С.Пользователь ССЫЛКА Справочник.Пользователи'
}
$qry=M $c 'NewObject' 'Query'
S $qry 'Text' $sql
$sel=M (M $qry 'Execute') 'Choose'
$ibu=G $c 'InfoBaseUsers'
$cache=@{}
$items=New-Object System.Collections.ArrayList
while([bool](M $sel 'Next')){
$grp=[string](G $sel 'Группа')
$refName=[string](G $sel 'Польз')
$ibName=''
if($hasUuid){
try{
$uid=G $sel 'ИБ'
if($null -ne $uid){
$uidKey=[string]$uid
if(-not [string]::IsNullOrWhiteSpace($uidKey) -and $uidKey -ne '00000000-0000-0000-0000-000000000000'){
if($cache.ContainsKey($uidKey)){$ibName=$cache[$uidKey]}else{
$found=M $ibu 'FindByUUID' $uid
if($null -ne $found -and $found -is [System.__ComObject]){$ibName=[string](G $found 'Name')}
$cache[$uidKey]=$ibName
}}}}catch{}}
if(-not [string]::IsNullOrWhiteSpace($grp)){[void]$items.Add(@{ibName=$ibName;refName=$refName;group=$grp})}
}
return @{available=$true;items=$items}
}catch{return @{available=$false;items=@()}}
}
";

    /// <summary>Разбор ответа COM-скрипта чтения групп доступа БСП (чистая функция).</summary>
    public static (bool Available, List<AccessGroupMembership> Items) ParseAccessGroups(JsonElement data)
    {
        var available = ComScriptRunner.GetBool(data, "available");
        var items = new List<AccessGroupMembership>();
        if (!available)
            return (false, items);

        foreach (var obj in ComScriptRunner.GetObjectList(data, "items"))
        {
            var group = (ComScriptRunner.GetString(obj, "group") ?? string.Empty).Trim();
            if (group.Length == 0)
                continue;
            var ibName = (ComScriptRunner.GetString(obj, "ibName") ?? string.Empty).Trim();
            var refName = (ComScriptRunner.GetString(obj, "refName") ?? string.Empty).Trim();
            if (ibName.Length == 0 && refName.Length == 0)
                continue;
            items.Add(new AccessGroupMembership(ibName, refName, group));
        }

        return (true, items);
    }

    /// <summary>
    /// Привязывает прочитанные группы доступа БСП к списку пользователей ИБ
    /// (сначала по точному <see cref="AccessGroupMembership.IbUserName"/>, иначе —
    /// по совпадению с <c>FullName</c> или <c>Name</c>). Чистая функция для тестов.
    /// </summary>
    public static void AttachAccessGroups(
        IReadOnlyList<UserRightsUser> users,
        IEnumerable<AccessGroupMembership>? memberships)
    {
        if (users is null || users.Count == 0 || memberships is null)
            return;

        var byName = new Dictionary<string, UserRightsUser>(StringComparer.CurrentCultureIgnoreCase);
        var byFullName = new Dictionary<string, UserRightsUser>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var u in users)
        {
            if (!string.IsNullOrWhiteSpace(u.Name))
                byName.TryAdd(u.Name.Trim(), u);
            if (!string.IsNullOrWhiteSpace(u.FullName))
                byFullName.TryAdd(u.FullName.Trim(), u);
        }

        var sets = new Dictionary<UserRightsUser, HashSet<string>>();
        foreach (var m in memberships)
        {
            if (string.IsNullOrWhiteSpace(m.GroupName))
                continue;
            UserRightsUser? target = null;
            if (!string.IsNullOrWhiteSpace(m.IbUserName))
                byName.TryGetValue(m.IbUserName.Trim(), out target);
            if (target is null && !string.IsNullOrWhiteSpace(m.CatalogUserName))
            {
                var key = m.CatalogUserName.Trim();
                if (!byFullName.TryGetValue(key, out target))
                    byName.TryGetValue(key, out target);
            }

            if (target is null)
                continue;

            if (!sets.TryGetValue(target, out var set))
            {
                set = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
                sets[target] = set;
            }
            set.Add(m.GroupName.Trim());
        }

        foreach (var (user, set) in sets)
            user.AccessGroups = set.OrderBy(g => g, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Читает группы доступа БСП по одной информационной базе (best-effort).</summary>
    public static async Task<(bool Available, List<AccessGroupMembership> Items)> ReadAccessGroupsAsync(
        Infobase infobase, CancellationToken ct = default)
    {
        if (infobase is null)
            return (false, new List<AccessGroupMembership>());
        var connection = ComConnectionInfo.Prepare(infobase);
        if (connection.Error is not null)
            return (false, new List<AccessGroupMembership>());

        var result = await ComScriptRunner.RunAsync(
            AccessGroupsOperationBody,
            connection.ProgIds,
            connection.ConnectString,
            new Dictionary<string, object?> { ["op"] = "groups" },
            new[] { connection.Password },
            InfobaseUsersService.OperationTimeout,
            ct).ConfigureAwait(false);

        if (!result.Success)
            return (false, new List<AccessGroupMembership>());

        return ParseAccessGroups(result.Data);
    }

    /// <summary>
    /// Читает пользователей, их роли и (при наличии БСП) группы доступа по указанным
    /// базам. Ошибка отдельной базы не прерывает остальные: она попадает в
    /// <see cref="UserRightsBaseResult.Error"/>.
    /// </summary>
    public static async Task<UserRightsReport> RunAsync(
        IEnumerable<Infobase>? infobases,
        IProgress<UserRightsProgress>? progress,
        CancellationToken ct)
    {
        var report = new UserRightsReport();
        var targets = (infobases ?? Array.Empty<Infobase>())
            .Where(ib => ib is not null && ib.Connection is not null)
            .ToList();

        var index = 0;
        foreach (var infobase in targets)
        {
            ct.ThrowIfCancellationRequested();
            index++;

            var baseResult = new UserRightsBaseResult
            {
                InfobaseId = infobase.Id ?? string.Empty,
                InfobaseName = infobase.Name ?? string.Empty
            };
            report.Bases.Add(baseResult);

            progress?.Report(new UserRightsProgress
            {
                BaseIndex = index,
                BaseCount = targets.Count,
                BaseName = baseResult.InfobaseName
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

                var userIndex = 0;
                foreach (var user in list.Users)
                {
                    ct.ThrowIfCancellationRequested();
                    if (user is null || string.IsNullOrWhiteSpace(user.Name))
                        continue;
                    userIndex++;

                    progress?.Report(new UserRightsProgress
                    {
                        BaseIndex = index,
                        BaseCount = targets.Count,
                        BaseName = baseResult.InfobaseName,
                        UserIndex = userIndex,
                        UserCount = list.Users.Count,
                        UserName = user.Name
                    });

                    var roles = await InfobaseUsersService.GetUserRolesAsync(infobase, user.Name, ct).ConfigureAwait(false);
                    baseResult.Users.Add(new UserRightsUser
                    {
                        Name = user.Name,
                        FullName = user.FullName ?? string.Empty,
                        Roles = roles.Success && roles.Found ? roles.Roles : new List<string>()
                    });
                }

                ct.ThrowIfCancellationRequested();
                var (groupsAvailable, memberships) = await ReadAccessGroupsAsync(infobase, ct).ConfigureAwait(false);
                baseResult.AccessGroupsAvailable = groupsAvailable;
                if (groupsAvailable && memberships.Count > 0)
                    AttachAccessGroups(baseResult.Users, memberships);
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
