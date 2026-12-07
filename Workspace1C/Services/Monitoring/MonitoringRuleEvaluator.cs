using System;
using System.Collections.Generic;
using Workspace1C.Models;

namespace Workspace1C.Services.Monitoring;

/// <summary>
/// Оценка порогов правил мониторинга. Чистые функции без состояния и
/// UI-зависимостей: используются и дашбордом (раскраска), и движком алертов,
/// чтобы важность вычислялась единообразно.
/// </summary>
public static class MonitoringRuleEvaluator
{
    /// <summary>Сравнивает значение с порогом по оператору. null-порог не срабатывает.</summary>
    public static bool Compare(double value, MonitoringOperator op, double? threshold)
    {
        if (threshold is null)
            return false;

        var t = threshold.Value;
        return op switch
        {
            MonitoringOperator.GreaterThan => value > t,
            MonitoringOperator.GreaterOrEqual => value >= t,
            MonitoringOperator.LessThan => value < t,
            MonitoringOperator.LessOrEqual => value <= t,
            MonitoringOperator.Equal => Math.Abs(value - t) < double.Epsilon,
            MonitoringOperator.NotEqual => Math.Abs(value - t) >= double.Epsilon,
            _ => false
        };
    }

    /// <summary>
    /// Возвращает важность для значения метрики: сначала проверяется критический
    /// порог, затем предупредительный.
    /// </summary>
    public static MonitoringSeverity SeverityFor(double? value, MonitoringRule rule)
    {
        if (value is null)
            return MonitoringSeverity.Ok;

        if (Compare(value.Value, rule.Operator, rule.CriticalValue))
            return MonitoringSeverity.Critical;
        if (Compare(value.Value, rule.Operator, rule.WarnValue))
            return MonitoringSeverity.Warning;
        return MonitoringSeverity.Ok;
    }

    /// <summary>Худшая важность из набора.</summary>
    public static MonitoringSeverity WorstSeverity(IEnumerable<MonitoringSeverity> severities)
    {
        var worst = MonitoringSeverity.Ok;
        foreach (var s in severities)
        {
            if (s > worst)
                worst = s;
        }

        return worst;
    }

    /// <summary>
    /// Наименее «плохое» значение окна для проверки удержания условия:
    /// для роста (>, >=) — минимум; для падения (<, <=) — максимум;
    /// для точных сравнений — последнее значение.
    /// </summary>
    public static double HeldCandidate(MonitoringOperator op, double min, double max, double last)
        => op switch
        {
            MonitoringOperator.GreaterThan or MonitoringOperator.GreaterOrEqual => min,
            MonitoringOperator.LessThan or MonitoringOperator.LessOrEqual => max,
            _ => last
        };
}
