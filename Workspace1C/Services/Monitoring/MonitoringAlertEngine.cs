using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Models;

namespace Workspace1C.Services.Monitoring;

/// <summary>
/// Движок оповещений: оценка правил по разрезам, жизненный цикл алертов
/// (firing → resolved), антидребезг через <see cref="MonitoringRule.ForDuration"/>,
/// дедупликация по ключу «правило + разрез» и окно подавления повторов.
/// Чистый класс без внешних зависимостей — уведомления отдаются структурой,
/// каналы (Telegram/почта/Bitrix24) подключает вызывающая сторона.
/// </summary>
public sealed class MonitoringAlertEngine
{
    private readonly Dictionary<string, MonitoringAlert> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _silences = new(StringComparer.Ordinal);

    /// <summary>Текущие активные (не закрытые) алерты.</summary>
    public IReadOnlyCollection<MonitoringAlert> ActiveAlerts => _active.Values;

    /// <summary>
    /// Обрабатывает один проход: замеры в окне и правила. Возвращает уведомления
    /// к отправке (срабатывания, рост важности, закрытия).
    /// </summary>
    public IReadOnlyList<MonitoringNotification> Evaluate(
        IReadOnlyCollection<MonitoringSample> samples,
        IReadOnlyCollection<MonitoringRule> rules,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(rules);

        var notifications = new List<MonitoringNotification>();

        // Индекс замеров по разрезу (метрика + база + хост).
        var byScope = samples
            .GroupBy(s => (Code: s.MetricCode, Ib: s.InfobaseId, Host: s.Host))
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var rule in rules)
        {
            foreach (var scope in byScope.Keys.Where(
                         k => string.Equals(k.Code, rule.MetricCode, StringComparison.OrdinalIgnoreCase)))
            {
                var scopeSamples = byScope[scope];
                var last = scopeSamples.OrderBy(s => s.Timestamp).Last();

                // Антидребезг: при ForDuration > 0 берём наименее «плохое» значение окна.
                double candidate;
                if (rule.ForDuration > TimeSpan.Zero)
                {
                    candidate = MonitoringRuleEvaluator.HeldCandidate(
                        rule.Operator,
                        scopeSamples.Min(s => s.Value),
                        scopeSamples.Max(s => s.Value),
                        last.Value);
                }
                else
                {
                    candidate = last.Value;
                }

                var severity = MonitoringRuleEvaluator.SeverityFor(candidate, rule);
                var dedupKey = $"{rule.Name}:{scope.Ib}:{scope.Host}";

                var notification = Handle(rule, scope.Ib, scope.Host, dedupKey, severity, candidate, now);
                if (notification is not null)
                    notifications.Add(notification);
            }
        }

        return notifications;
    }

    // Ведёт жизненный цикл алерта по одному разрезу правила.
    private MonitoringNotification? Handle(
        MonitoringRule rule,
        string? infobaseId,
        string? host,
        string dedupKey,
        MonitoringSeverity severity,
        double value,
        DateTimeOffset now)
    {
        if (severity == MonitoringSeverity.Ok)
        {
            // Условие вернулось в норму — закрываем активный алерт.
            if (_active.Remove(dedupKey, out var closed))
            {
                closed.Status = MonitoringAlertStatus.Resolved;
                closed.LastSeen = now;
                return new MonitoringNotification(
                    dedupKey, rule.Name, rule.MetricCode, closed.Severity, true,
                    infobaseId, host, closed.Value, now);
            }

            return null;
        }

        if (_active.TryGetValue(dedupKey, out var existing))
        {
            var grew = severity > existing.Severity;
            existing.Severity = severity;
            existing.LastSeen = now;
            existing.Value = value;

            // Повторно уведомляем только при росте важности (warning → critical).
            if (grew && !IsSilenced(dedupKey, now))
            {
                OpenSilence(dedupKey, rule, now);
                return new MonitoringNotification(
                    dedupKey, rule.Name, rule.MetricCode, severity, false,
                    infobaseId, host, value, now);
            }

            return null;
        }

        // Новый инцидент: подавляем, если действует окно молчания.
        if (IsSilenced(dedupKey, now))
            return null;

        var alert = new MonitoringAlert
        {
            DedupKey = dedupKey,
            RuleName = rule.Name,
            MetricCode = rule.MetricCode,
            InfobaseId = infobaseId,
            Host = host,
            Severity = severity,
            Status = MonitoringAlertStatus.Firing,
            FirstSeen = now,
            LastSeen = now,
            Value = value
        };
        _active[dedupKey] = alert;
        OpenSilence(dedupKey, rule, now);

        return new MonitoringNotification(
            dedupKey, rule.Name, rule.MetricCode, severity, false,
            infobaseId, host, value, now);
    }

    private bool IsSilenced(string dedupKey, DateTimeOffset now)
        => _silences.TryGetValue(dedupKey, out var until) && until > now;

    private void OpenSilence(string dedupKey, MonitoringRule rule, DateTimeOffset now)
    {
        if (rule.SilencePeriod > TimeSpan.Zero)
            _silences[dedupKey] = now + rule.SilencePeriod;
    }
}
