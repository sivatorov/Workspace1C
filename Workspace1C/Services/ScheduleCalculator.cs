using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Чистая логика расписания заданий (issue #286): расчёт следующего момента запуска
/// с учётом времени «HH:mm» и дней недели. Вынесена в отдельный статический класс,
/// чтобы полностью покрыть юнит-тестами без зависимостей от UI и файловой системы.
/// <para>
/// Issue #199: <see cref="ScheduledTask.Time"/> может содержать НЕСКОЛЬКО времён через
/// запятую («08:00, 13:00, 18:30») — задание срабатывает в каждое из них; разбор списка
/// вынесен в <see cref="ScheduleTimeList"/>.
/// </para>
/// </summary>
public static class ScheduleCalculator
{
    /// <summary>
    /// Возвращает следующий момент запуска задания, не раньше <paramref name="from"/>.
    /// Учитывает времена (<see cref="ScheduledTask.Time"/>; список через запятую, issue #199)
    /// и дни недели (<see cref="ScheduledTask.DaysOfWeek"/>; пустой список — ежедневно).
    /// При включённом повторе (<see cref="ScheduledTask.RepeatEnabled"/>, issue #366/#367)
    /// каждое время задаёт НАЧАЛО своей серии, далее каждый
    /// <see cref="ScheduledTask.GetRepeatInterval"/>; возвращается ближайшее из серий.
    /// Возвращает null, если задание выключено (выполняться не должно).
    /// </summary>
    public static DateTime? ComputeNextRun(ScheduledTask task, DateTime from)
    {
        if (task is null || !task.Enabled)
            return null;

        var times = ResolveTimes(task);
        var interval = task.GetRepeatInterval();
        if (task.RepeatEnabled && interval > TimeSpan.Zero)
        {
            // У каждого базового времени — своя серия повторений; берём ближайший
            // момент среди всех серий (issue #199).
            DateTime? best = null;
            foreach (var time in times)
            {
                var candidate = ComputeNextRepeatRun(task, from, time, interval);
                if (candidate.HasValue && (best is null || candidate.Value < best.Value))
                    best = candidate;
            }

            return best;
        }

        // Ближайшее плановое время среди всех времён сегодня/в ближайшие дни.
        // 8 дней вперёд достаточно всегда: при ежедневном расписании момент попадётся
        // на первый же день, при днях недели — максимум на 7-й.
        for (var i = 0; i <= 7; i++)
        {
            var day = from.Date.AddDays(i);
            if (!task.MatchesDay(day.DayOfWeek))
                continue;

            foreach (var time in times)
            {
                var candidate = day.Add(time);
                if (candidate >= from)
                    return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// Следующий момент серии повторений для одного базового времени: старт серии —
    /// <paramref name="time"/> в подходящий день, далее каждый <paramref name="interval"/>.
    /// null — серия исчерпана в пределах 8 дней.
    /// </summary>
    private static DateTime? ComputeNextRepeatRun(ScheduledTask task, DateTime from,
        TimeSpan time, TimeSpan interval)
    {
        for (var i = 0; i <= 7; i++)
        {
            var day = from.Date.AddDays(i);
            if (!task.MatchesDay(day.DayOfWeek))
                continue;

            var start = day.Add(time);
            if (start >= from)
                return start;

            var elapsed = from - start;
            var steps = (long)(elapsed.TotalSeconds / interval.TotalSeconds) + 1;
            var candidate = start + interval * steps;
            if (candidate.Date == day)
                return candidate;

            // Серия этого дня исчерпана — следующий подходящий день.
        }

        return null;
    }

    /// <summary>
    /// Времена запуска задания; пустой/невалидный список трактуется как одно время
    /// 00:00 (прежнее поведение одиночного значения).
    /// </summary>
    private static IReadOnlyList<TimeSpan> ResolveTimes(ScheduledTask task)
    {
        var times = task.GetTimes();
        return times.Count > 0 ? times : new[] { TimeSpan.Zero };
    }
}
