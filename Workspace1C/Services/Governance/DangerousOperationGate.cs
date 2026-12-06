using System;

namespace Workspace1C.Services.Governance;

/// <summary>
/// Вид опасной операции — стабильный идентификатор для единой точки проверки
/// (<see cref="DangerousOperationGate"/>). Модуль ПРО «Роли и согласование» (G1/G2)
/// сопоставляет вид операции праву роли и решает, требуется ли согласование
/// второго участника (принцип «четырёх глаз»).
/// </summary>
public enum DangerousOperationKind
{
    /// <summary>Удаление базы (ИБ) из списка или с сервера.</summary>
    DeleteInfobase,

    /// <summary>Загрузка конфигурации (.cf) в базу.</summary>
    LoadConfiguration,

    /// <summary>Массовая загрузка конфигурации (.cf) по списку баз.</summary>
    MassLoadConfiguration,

    /// <summary>Завершение сеансов (rac session terminate).</summary>
    TerminateSessions,

    /// <summary>Обновление конфигурации базы (UpdateDBCfg).</summary>
    UpdateConfiguration,

    /// <summary>Миграция баз между кластерами 1С.</summary>
    MigrateCluster,

    /// <summary>Установка расширения конфигурации (.cfe).</summary>
    InstallExtension,

    /// <summary>Восстановление базы из резервной копии (.dt).</summary>
    RestoreBackup,

    /// <summary>Развёртывание тестовой копии базы.</summary>
    TestDeploy,

    /// <summary>Удаление информационной базы на сервере (rac infobase drop).</summary>
    DropServerInfobase,

    /// <summary>Прочая массовая операция по списку баз.</summary>
    BatchOperation,

    /// <summary>Иная опасная операция, не попавшая в перечень.</summary>
    Other
}

/// <summary>
/// Описание опасной операции для единой точки проверки: вид, объект действия
/// (обычно имя базы) и краткое пояснение (без секретов).
/// </summary>
/// <param name="Kind">Вид опасной операции.</param>
/// <param name="Target">Объект действия (имя базы, сервера, файла).</param>
/// <param name="Description">Краткое описание (путь файла, детали), без секретов.</param>
public sealed record DangerousOperation(DangerousOperationKind Kind, string Target, string Description);

/// <summary>Итог проверки опасной операции в единой точке <see cref="DangerousOperationGate"/>.</summary>
public enum OperationGateDecisionKind
{
    /// <summary>Операция разрешена — можно выполнять.</summary>
    Allowed,

    /// <summary>Операция запрещена: у пользователя нет права (понятное сообщение).</summary>
    Denied,

    /// <summary>Создан запрос на согласование: до подтверждения операция не выполняется.</summary>
    ApprovalRequired
}

/// <summary>
/// Решение единой точки проверки опасных операций.
/// </summary>
/// <param name="Kind">Вид решения.</param>
/// <param name="Message">Понятное пользователю сообщение (для отказа и согласования).</param>
/// <param name="RequestId">Идентификатор запроса на согласование (для <see cref="OperationGateDecisionKind.ApprovalRequired"/>).</param>
public sealed record OperationGateDecision(OperationGateDecisionKind Kind, string Message, string? RequestId)
{
    /// <summary>Операция разрешена.</summary>
    public bool IsAllowed => Kind == OperationGateDecisionKind.Allowed;

    /// <summary>Операция заблокирована (запрет или требуется согласование).</summary>
    public bool IsBlocked => Kind != OperationGateDecisionKind.Allowed;

    /// <summary>Решение «разрешить» (без сообщения).</summary>
    public static readonly OperationGateDecision Allow =
        new(OperationGateDecisionKind.Allowed, string.Empty, null);

    /// <summary>Решение «запретить» с понятным сообщением.</summary>
    public static OperationGateDecision Deny(string message) =>
        new(OperationGateDecisionKind.Denied, message ?? string.Empty, null);

    /// <summary>Решение «требуется согласование»: операция не выполняется до одобрения.</summary>
    public static OperationGateDecision RequireApproval(string message, string? requestId = null) =>
        new(OperationGateDecisionKind.ApprovalRequired, message ?? string.Empty, requestId);
}

/// <summary>
/// Единая точка проверки опасных операций (аналог <c>ProGate.Ensure</c>, но для
/// разграничения прав и согласования 4-eyes, G1/G2). Публичное ядро вызывает
/// <see cref="Check"/> перед выполнением опасной операции; модуль ПРО регистрирует
/// <see cref="Interceptor"/>, который применяет матрицу прав и очередь согласования.
/// <para>
/// Без модуля (<see cref="Interceptor"/> = null) проверка всегда разрешает операцию —
/// поведение прежнее, регрессий нет. Ошибка перехватчика никогда не блокирует работу:
/// в этом случае операция разрешается (журнал аудита сам сообщит об ошибке).
/// </para>
/// </summary>
public static class DangerousOperationGate
{
    /// <summary>
    /// Перехватчик проверки, регистрируемый модулем ПРО «Роли и согласование» (G1/G2).
    /// null — модуль не активен, все операции разрешены.
    /// </summary>
    public static Func<DangerousOperation, OperationGateDecision>? Interceptor { get; set; }

    /// <summary>Активна ли проверка (зарегистрирован перехватчик).</summary>
    public static bool IsActive => Interceptor is not null;

    /// <summary>
    /// Проверяет опасную операцию: без активного модуля — всегда разрешено; иначе
    /// решение принимает перехватчик. Исключение перехватчика трактуется как
    /// «разрешить», чтобы проверка прав не ломала основное действие.
    /// </summary>
    public static OperationGateDecision Check(DangerousOperation operation)
    {
        var interceptor = Interceptor;
        if (interceptor is null)
            return OperationGateDecision.Allow;
        try
        {
            return interceptor(operation) ?? OperationGateDecision.Allow;
        }
        catch
        {
            return OperationGateDecision.Allow;
        }
    }

    /// <summary>Удобная перегрузка: проверка по виду, объекту и описанию операции.</summary>
    public static OperationGateDecision Check(DangerousOperationKind kind, string target, string description = "") =>
        Check(new DangerousOperation(kind, target ?? string.Empty, description ?? string.Empty));
}
