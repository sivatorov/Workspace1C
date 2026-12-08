using System;

namespace Workspace1C.Services.Governance;

/// <summary>
/// Расширяемый хук публичного ядра: отображаемое имя роли, назначенной учётной записи
/// (issue #204). Роли живут в модуле ПРО «Роли и права» (G1), а редактор учётной записи
/// (окно «Учётные записи») — в публичном коде, поэтому модуль ПРО регистрирует здесь
/// резолвер «имя учётной записи → отображаемое имя роли».
/// <para>
/// По образцу <see cref="DangerousOperationGate"/>: без модуля
/// (<see cref="RoleTitleResolver"/> = null) резолвер возвращает null — редактор покажет
/// понятную подпись «роль не назначена». Ошибка резолвера не ломает UI (возвращается
/// null), поэтому проверка роли никогда не мешает работе редактора.
/// </para>
/// </summary>
public static class GovernanceRoleInfoProvider
{
    /// <summary>
    /// Резолвер отображаемого имени роли по имени учётной записи (пользователя ОС).
    /// Регистрируется модулем ПРО при старте; null — модуль не активен.
    /// </summary>
    public static Func<string, string?>? RoleTitleResolver { get; set; }

    /// <summary>Активен ли резолвер (зарегистрирован модулем ПРО).</summary>
    public static bool IsActive => RoleTitleResolver is not null;

    /// <summary>
    /// Отображаемое имя роли для учётной записи; null — роль не сопоставлена или модуль
    /// ПРО не активен. Ошибка резолвера трактуется как «роль не определена» (null),
    /// чтобы сбой проверки прав не ломал редактор учётной записи.
    /// </summary>
    /// <param name="accountName">Имя учётной записи (пользователя ОС); может быть пустым.</param>
    public static string? ResolveRoleTitle(string? accountName)
    {
        var resolver = RoleTitleResolver;
        if (resolver is null)
            return null;
        try
        {
            var title = resolver(accountName ?? string.Empty);
            return string.IsNullOrWhiteSpace(title) ? null : title;
        }
        catch
        {
            return null;
        }
    }
}
