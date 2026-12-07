using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Models;

namespace Workspace1C.Services.Monitoring;

/// <summary>
/// Расчёт состояния «светофора»: база → группы метрик → причина. Чистый сервис:
/// на вход — справочник баз, замеры метрик и правила; на выход — снимок
/// <see cref="MonitoringDashboard"/>. Учитываются пороги правил и активные алерты.
/// </summary>
public static class DashboardStatusCalculator
{
    /// <summary>Собирает снимок дашборда по последним значениям метрик.</summary>
    public static MonitoringDashboard Compute(
        IReadOnlyCollection<MonitoringInfobaseRef> infobases,
        IReadOnlyCollection<MonitoringSample> samples,
        IReadOnlyCollection<MonitoringRule> rules,
        IReadOnlyCollection<MonitoringAlert>? activeAlerts = null)
    {
        ArgumentNullException.ThrowIfNull(infobases);
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(rules);

        var rulesByMetric = rules
            .GroupBy(r => r.MetricCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        // Последний замер по разрезам: уровень базы и уровень хоста.
        var ibLatest = new Dictionary<(string Code, string Ib), MonitoringSample>();
        var hostLatest = new Dictionary<(string Code, string Host), MonitoringSample>();
        foreach (var s in samples.OrderBy(s => s.Timestamp))
        {
            if (!string.IsNullOrEmpty(s.InfobaseId))
                ibLatest[(s.MetricCode, s.InfobaseId!)] = s;
            else if (!string.IsNullOrEmpty(s.Host))
                hostLatest[(s.MetricCode, s.Host!)] = s;
        }

        // Активные алерты → важность по (база, группа).
        var alertSeverity = new Dictionary<(string? Ib, MonitoringMetricGroup Group), MonitoringSeverity>();
        if (activeAlerts is not null)
        {
            foreach (var alert in activeAlerts.Where(a => a.Status == MonitoringAlertStatus.Firing))
            {
                var group = MetricCatalog.GroupOf(alert.MetricCode);
                var key = (alert.InfobaseId, group);
                var current = alertSeverity.TryGetValue(key, out var v) ? v : MonitoringSeverity.Ok;
                alertSeverity[key] = MonitoringRuleEvaluator.WorstSeverity(new[] { current, alert.Severity });
            }
        }

        var rows = new List<MonitoringInfobaseStatus>();
        int critical = 0, warning = 0, ok = 0;

        foreach (var ib in infobases)
        {
            var status = new MonitoringInfobaseStatus
            {
                InfobaseId = ib.Id,
                Name = ib.Name,
                Host = ib.Host
            };
            var groupSeverities = new List<MonitoringSeverity>();

            foreach (var group in MetricCatalog.VisibleGroups)
            {
                var worst = MonitoringSeverity.Ok;
                string worstMetric = string.Empty;
                double? worstValue = null;

                foreach (var metric in MetricCatalog.MetricsInGroup(group))
                {
                    if (!TryGetValue(metric, ib, ibLatest, hostLatest, out var value))
                        continue;

                    var severity = MonitoringSeverity.Ok;
                    if (rulesByMetric.TryGetValue(metric, out var metricRules))
                    {
                        foreach (var rule in metricRules)
                        {
                            severity = MonitoringRuleEvaluator.WorstSeverity(
                                new[] { severity, MonitoringRuleEvaluator.SeverityFor(value, rule) });
                        }
                    }

                    if (severity > worst)
                    {
                        worst = severity;
                        worstMetric = metric;
                        worstValue = value;
                    }
                }

                // Активный алерт по группе поднимает важность.
                if (alertSeverity.TryGetValue((ib.Id, group), out var alertSev))
                    worst = MonitoringRuleEvaluator.WorstSeverity(new[] { worst, alertSev });

                status.Groups[group] = new MonitoringMetricState(
                    worstMetric,
                    group,
                    string.IsNullOrEmpty(worstMetric) ? string.Empty : MetricCatalog.TitleOf(worstMetric),
                    worstValue,
                    worst);

                groupSeverities.Add(worst);
            }

            status.Worst = MonitoringRuleEvaluator.WorstSeverity(groupSeverities);
            switch (status.Worst)
            {
                case MonitoringSeverity.Critical:
                    critical++;
                    break;
                case MonitoringSeverity.Warning:
                    warning++;
                    break;
                default:
                    ok++;
                    break;
            }

            rows.Add(status);
        }

        // Критичные сверху, затем предупреждения, затем по имени.
        var ordered = rows
            .OrderByDescending(r => r.Worst)
            .ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new MonitoringDashboard
        {
            Rows = ordered,
            CriticalCount = critical,
            WarningCount = warning,
            OkCount = ok
        };
    }

    // Значение метрики для базы: сначала уровень ИБ, затем уровень её хоста.
    private static bool TryGetValue(
        string metric,
        MonitoringInfobaseRef infobase,
        Dictionary<(string, string), MonitoringSample> ibLatest,
        Dictionary<(string, string), MonitoringSample> hostLatest,
        out double value)
    {
        if (ibLatest.TryGetValue((metric, infobase.Id), out var ibSample))
        {
            value = ibSample.Value;
            return true;
        }

        if (!string.IsNullOrEmpty(infobase.Host)
            && hostLatest.TryGetValue((metric, infobase.Host!), out var hostSample))
        {
            value = hostSample.Value;
            return true;
        }

        value = 0;
        return false;
    }
}
