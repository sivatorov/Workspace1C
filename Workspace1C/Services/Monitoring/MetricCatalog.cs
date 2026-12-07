using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Models;

namespace Workspace1C.Services.Monitoring;

/// <summary>
/// Справочник метрик дашборда мониторинга: соответствие кода метрики группе,
/// человекочитаемое название и направление ухудшения (рост значения хуже/лучше).
/// Чистый статический сервис без UI-зависимостей.
/// </summary>
public static class MetricCatalog
{
    // Код метрики → группа.
    private static readonly Dictionary<string, MonitoringMetricGroup> Groups =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // Доступность
            ["ib.open"] = MonitoringMetricGroup.Availability,
            ["cluster.process.count"] = MonitoringMetricGroup.Availability,
            ["licenses.free_pct"] = MonitoringMetricGroup.Availability,
            ["http.login.latency_sec"] = MonitoringMetricGroup.Availability,
            // Производительность
            ["os.cpu.load"] = MonitoringMetricGroup.Performance,
            ["os.mem.used_pct"] = MonitoringMetricGroup.Performance,
            ["os.disk.latency_sec"] = MonitoringMetricGroup.Performance,
            ["db.query.p95_sec"] = MonitoringMetricGroup.Performance,
            ["cluster.job.queue"] = MonitoringMetricGroup.Performance,
            // Блокировки
            ["db.lock.wait_sec"] = MonitoringMetricGroup.Locks,
            ["cluster.lock.managed"] = MonitoringMetricGroup.Locks,
            ["db.deadlock.count"] = MonitoringMetricGroup.Locks,
            // Задания
            ["jobs.total"] = MonitoringMetricGroup.Jobs,
            ["jobs.errors"] = MonitoringMetricGroup.Jobs,
            ["jobs.stuck"] = MonitoringMetricGroup.Jobs,
            // Сеансы
            ["sessions.total"] = MonitoringMetricGroup.Sessions,
            ["sessions.long"] = MonitoringMetricGroup.Sessions,
            ["cluster.session.count"] = MonitoringMetricGroup.Sessions,
            // СУБД
            ["db.size.gb"] = MonitoringMetricGroup.Database,
            ["db.growth.pct"] = MonitoringMetricGroup.Database,
            ["db.backup.age_h"] = MonitoringMetricGroup.Database,
            ["os.disk.free_pct"] = MonitoringMetricGroup.Database,
            // Ошибки
            ["errors.jr.count"] = MonitoringMetricGroup.Errors,
            ["errors.tj.count"] = MonitoringMetricGroup.Errors,
            // Интеграции
            ["exchange.error.count"] = MonitoringMetricGroup.Integrations,
            ["exchange.delay_min"] = MonitoringMetricGroup.Integrations,
            ["http.service.p95_sec"] = MonitoringMetricGroup.Integrations
        };

    // Код метрики → человекочитаемое название.
    private static readonly Dictionary<string, string> Titles =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["ib.open"] = "База открыта",
            ["cluster.process.count"] = "Процессов кластера",
            ["licenses.free_pct"] = "Свободных лицензий, %",
            ["http.login.latency_sec"] = "Латентность входа, сек",
            ["os.cpu.load"] = "Загрузка CPU, %",
            ["os.mem.used_pct"] = "Использование RAM, %",
            ["os.disk.latency_sec"] = "Латентность диска, сек",
            ["db.query.p95_sec"] = "Запросы СУБД p95, сек",
            ["cluster.job.queue"] = "Очередь заданий",
            ["db.lock.wait_sec"] = "Ожидание блокировки, сек",
            ["cluster.lock.managed"] = "Управляемые блокировки",
            ["db.deadlock.count"] = "Тупиков за интервал",
            ["jobs.total"] = "Заданий всего",
            ["jobs.errors"] = "Заданий с ошибкой",
            ["jobs.stuck"] = "Зависших заданий",
            ["sessions.total"] = "Сеансов всего",
            ["sessions.long"] = "Длительных сеансов",
            ["cluster.session.count"] = "Сеансов в кластере",
            ["db.size.gb"] = "Размер БД, ГБ",
            ["db.growth.pct"] = "Рост БД, %/сут",
            ["db.backup.age_h"] = "Возраст бэкапа, ч",
            ["os.disk.free_pct"] = "Свободно на диске, %",
            ["errors.jr.count"] = "Ошибок в ЖР",
            ["errors.tj.count"] = "Ошибок в ТЖ",
            ["exchange.error.count"] = "Ошибок обмена",
            ["exchange.delay_min"] = "Задержка обмена, мин",
            ["http.service.p95_sec"] = "HTTP-сервис p95, сек"
        };

    // Метрики, где рост значения означает улучшение (порог проверяется оператором «<»).
    private static readonly HashSet<string> LowerIsBetter =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "ib.open",
            "cluster.process.count",
            "licenses.free_pct",
            "os.disk.free_pct",
            "jobs.total"
        };

    // Группа → список метрик (предвычислено для быстрого обхода дашборда).
    private static readonly Dictionary<MonitoringMetricGroup, IReadOnlyList<string>> ByGroup =
        BuildByGroup();

    /// <summary>Порядок отображения групп на главном экране (без служебной Other).</summary>
    public static IReadOnlyList<MonitoringMetricGroup> VisibleGroups { get; } = new[]
    {
        MonitoringMetricGroup.Availability,
        MonitoringMetricGroup.Performance,
        MonitoringMetricGroup.Locks,
        MonitoringMetricGroup.Jobs,
        MonitoringMetricGroup.Sessions,
        MonitoringMetricGroup.Database,
        MonitoringMetricGroup.Errors,
        MonitoringMetricGroup.Integrations
    };

    /// <summary>Возвращает группу метрики (Other, если метрика неизвестна).</summary>
    public static MonitoringMetricGroup GroupOf(string metricCode)
        => metricCode is not null && Groups.TryGetValue(metricCode, out var group)
            ? group
            : MonitoringMetricGroup.Other;

    /// <summary>Возвращает человекочитаемое название метрики (или сам код).</summary>
    public static string TitleOf(string metricCode)
        => metricCode is not null && Titles.TryGetValue(metricCode, out var title)
            ? title
            : metricCode ?? string.Empty;

    /// <summary>True — рост значения ухудшает состояние (напр. CPU); false — улучшает.</summary>
    public static bool HigherIsWorse(string metricCode)
        => metricCode is null || !LowerIsBetter.Contains(metricCode);

    /// <summary>Метрики, входящие в группу (в порядке объявления).</summary>
    public static IReadOnlyList<string> MetricsInGroup(MonitoringMetricGroup group)
        => ByGroup.TryGetValue(group, out var list) ? list : Array.Empty<string>();

    /// <summary>Локализуемое название группы (ключ — как в перечислении).</summary>
    public static string GroupTitle(MonitoringMetricGroup group) => group switch
    {
        MonitoringMetricGroup.Availability => "Доступность",
        MonitoringMetricGroup.Performance => "Производительность",
        MonitoringMetricGroup.Locks => "Блокировки",
        MonitoringMetricGroup.Jobs => "Задания",
        MonitoringMetricGroup.Sessions => "Сеансы",
        MonitoringMetricGroup.Database => "СУБД",
        MonitoringMetricGroup.Errors => "Ошибки",
        MonitoringMetricGroup.Integrations => "Интеграции",
        _ => "Прочее"
    };

    // Строит обратный индекс «группа → метрики», сохраняя порядок объявления.
    private static Dictionary<MonitoringMetricGroup, IReadOnlyList<string>> BuildByGroup()
    {
        var acc = new Dictionary<MonitoringMetricGroup, List<string>>();
        foreach (var pair in Groups)
        {
            if (!acc.TryGetValue(pair.Value, out var list))
            {
                list = new List<string>();
                acc[pair.Value] = list;
            }

            list.Add(pair.Key);
        }

        return acc.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value);
    }
}
