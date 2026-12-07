using System;
using System.Collections.Generic;

namespace Workspace1C.Models;

/// <summary>
/// Группа метрик дашборда мониторинга 1С («светофор»). Соответствует группам
/// из дизайн-документа: доступность, производительность, блокировки, задания,
/// сеансы, СУБД, ошибки, интеграции.
/// </summary>
public enum MonitoringMetricGroup
{
    Availability,
    Performance,
    Locks,
    Jobs,
    Sessions,
    Database,
    Errors,
    Integrations,
    Other
}

/// <summary>Важность метрики/группы/базы. Порядок значений задаёт «хуже/лучше».</summary>
public enum MonitoringSeverity
{
    Ok = 0,
    Warning = 1,
    Critical = 2
}

/// <summary>Оператор сравнения значения метрики с порогом правила.</summary>
public enum MonitoringOperator
{
    GreaterThan,
    GreaterOrEqual,
    LessThan,
    LessOrEqual,
    Equal,
    NotEqual
}

/// <summary>Ссылка на информационную базу для расчёта дашборда (id, имя, хост).</summary>
public sealed record MonitoringInfobaseRef(string Id, string Name, string? Host = null);

/// <summary>
/// Один замер метрики по разрезу. <see cref="InfobaseId"/> = null — метрика уровня
/// хоста (например, загрузка CPU сервера СУБД).
/// </summary>
public sealed record MonitoringSample(
    string MetricCode,
    double Value,
    DateTimeOffset Timestamp,
    string? InfobaseId = null,
    string? Host = null);

/// <summary>
/// Правило оповещения по метрике. <see cref="ForDuration"/> > 0 означает, что
/// условие должно удерживаться всё окно (антидребезг); <see cref="SilencePeriod"/> —
/// окно подавления повторов.
/// </summary>
public sealed record MonitoringRule(
    string Name,
    string MetricCode,
    MonitoringOperator Operator,
    double? WarnValue,
    double? CriticalValue,
    TimeSpan ForDuration = default,
    MonitoringSeverity Severity = MonitoringSeverity.Warning,
    string Channel = "telegram",
    TimeSpan SilencePeriod = default);

/// <summary>Состояние одной метрики в группе (значение и важность).</summary>
public sealed record MonitoringMetricState(
    string MetricCode,
    MonitoringMetricGroup Group,
    string Title,
    double? Value,
    MonitoringSeverity Severity);

/// <summary>Состояние информационной базы по группам метрик (строка главного экрана).</summary>
public sealed class MonitoringInfobaseStatus
{
    /// <summary>Идентификатор базы.</summary>
    public string InfobaseId { get; init; } = string.Empty;

    /// <summary>Имя базы.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Хост базы (для метрик уровня хоста), может быть null.</summary>
    public string? Host { get; init; }

    /// <summary>Худшая важность среди всех групп базы (цвет строки).</summary>
    public MonitoringSeverity Worst { get; set; } = MonitoringSeverity.Ok;

    /// <summary>Состояние по группам метрик.</summary>
    public Dictionary<MonitoringMetricGroup, MonitoringMetricState> Groups { get; } = new();
}

/// <summary>Снимок дашборда «светофор» для отображения.</summary>
public sealed class MonitoringDashboard
{
    /// <summary>Момент формирования снимка.</summary>
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.Now;

    /// <summary>Строки по базам (отсортированы: критичные сверху).</summary>
    public IReadOnlyList<MonitoringInfobaseStatus> Rows { get; init; } = Array.Empty<MonitoringInfobaseStatus>();

    /// <summary>Число баз в критичном состоянии.</summary>
    public int CriticalCount { get; init; }

    /// <summary>Число баз в состоянии предупреждения.</summary>
    public int WarningCount { get; init; }

    /// <summary>Число баз в норме.</summary>
    public int OkCount { get; init; }
}

/// <summary>Статус жизненного цикла алерта (инцидента).</summary>
public enum MonitoringAlertStatus
{
    Firing,
    Resolved
}

/// <summary>Инстанс алерта: активный инцидент или закрытый.</summary>
public sealed class MonitoringAlert
{
    /// <summary>Ключ дедупликации (правило + разрез).</summary>
    public string DedupKey { get; init; } = string.Empty;

    /// <summary>Имя правила, породившего алерт.</summary>
    public string RuleName { get; init; } = string.Empty;

    /// <summary>Код метрики.</summary>
    public string MetricCode { get; init; } = string.Empty;

    /// <summary>База (может быть null для метрик уровня хоста).</summary>
    public string? InfobaseId { get; init; }

    /// <summary>Хост (может быть null).</summary>
    public string? Host { get; init; }

    /// <summary>Текущая важность.</summary>
    public MonitoringSeverity Severity { get; set; }

    /// <summary>Статус алерта.</summary>
    public MonitoringAlertStatus Status { get; set; } = MonitoringAlertStatus.Firing;

    /// <summary>Время первого срабатывания.</summary>
    public DateTimeOffset FirstSeen { get; init; }

    /// <summary>Время последнего подтверждения условия.</summary>
    public DateTimeOffset LastSeen { get; set; }

    /// <summary>Значение метрики на момент последнего подтверждения.</summary>
    public double? Value { get; set; }
}

/// <summary>
/// Уведомление, сформированное движком алертов. Текст собирается на уровне
/// представления (локализация), движок отдаёт структуру.
/// </summary>
public sealed record MonitoringNotification(
    string DedupKey,
    string RuleName,
    string MetricCode,
    MonitoringSeverity Severity,
    bool Resolved,
    string? InfobaseId,
    string? Host,
    double? Value,
    DateTimeOffset Timestamp);
