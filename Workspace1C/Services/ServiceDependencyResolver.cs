using System;
using System.Collections.Generic;
using System.Linq;

namespace Workspace1C.Services;

/// <summary>
/// Результат выполнения пакетной операции со службами с учётом графа зависимостей (issue #221).
/// </summary>
public sealed class ServiceExecutionResult
{
    /// <summary>Службы, над которыми операция была выполнена успешно.</summary>
    public List<string> ExecutedServices { get; } = new();

    /// <summary>Службы, операция над которыми завершилась ошибкой или они недоступны.</summary>
    public List<string> FailedServices { get; } = new();

    /// <summary>Службы, запуск которых был пропущен из-за ошибки или недоступности зависимости.</summary>
    public List<string> SkippedByDependency { get; } = new();

    /// <summary>Есть ли ошибки выполнения или пропуски из-за упавших зависимостей.</summary>
    public bool HasErrors => FailedServices.Count > 0 || SkippedByDependency.Count > 0;
}

/// <summary>
/// Графовый планировщик и исполнитель операций над службами с учётом зависимостей (issue #221).
/// <list type="bullet">
/// <item><see cref="BuildStartPlan"/> — DFS post-order по прямым рёбрам (снизу вверх: сначала
/// зависимости, затем зависящая служба; в порядке списка пользователя; с защитой от циклов).</item>
/// <item><see cref="BuildStopPlan"/> — DFS post-order по обратным рёбрам (сверху вниз: сначала
/// те, от которых никто не зависит, целевая служба — в конце; если от службы никто не зависит —
/// только она сама; с защитой от циклов).</item>
/// <item><see cref="WouldCreateCycle"/> и <see cref="GetAvailableDependencies"/> — проверка
/// ацикличности при редактировании зависимостей.</item>
/// <item><see cref="Execute"/> — исполнение Start/Stop по графу зависимостей; Pause/Continue/Restart
/// выполняются напрямую над запрошенными службами.</item>
/// </list>
/// Чистый .NET без платформенных зависимостей — используется и на Windows, и на Linux.
/// </summary>
public static class ServiceDependencyResolver
{
    /// <summary>
    /// Строит порядок запуска служб (снизу вверх): зависимости идут раньше зависящей службы.
    /// Сохраняет пользовательский порядок, дедуплицирует службы и защищён от циклов.
    /// </summary>
    public static IReadOnlyList<string> BuildStartPlan(
        IReadOnlyList<string>? requestedServices,
        IReadOnlyDictionary<string, List<string>>? dependencies)
    {
        var plan = new List<string>();
        if (requestedServices is null || requestedServices.Count == 0)
            return plan;

        var depMap = BuildCaseInsensitiveMap(dependencies);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Visit(string name)
        {
            if (visited.Contains(name) || !visiting.Add(name))
                return;

            if (depMap.TryGetValue(name, out var deps))
            {
                foreach (var dep in deps)
                {
                    if (!string.Equals(dep, name, StringComparison.OrdinalIgnoreCase))
                        Visit(dep);
                }
            }

            visiting.Remove(name);
            if (visited.Add(name))
                plan.Add(name);
        }

        foreach (var raw in requestedServices)
        {
            var name = (raw ?? string.Empty).Trim();
            if (name.Length > 0)
                Visit(name);
        }

        return plan;
    }

    /// <summary>
    /// Строит порядок остановки служб (сверху вниз): сначала останавливаются службы,
    /// зависящие от целевых (начиная с тех, от которых никто не зависит), целевые — в конце.
    /// Если от службы никто не зависит — в плане только она сама. Защищён от циклов.
    /// </summary>
    public static IReadOnlyList<string> BuildStopPlan(
        IReadOnlyList<string>? requestedServices,
        IReadOnlyDictionary<string, List<string>>? dependencies)
    {
        var plan = new List<string>();
        if (requestedServices is null || requestedServices.Count == 0)
            return plan;

        var reverseGraph = BuildReverseGraph(dependencies);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Visit(string name)
        {
            if (visited.Contains(name) || !visiting.Add(name))
                return;

            if (reverseGraph.TryGetValue(name, out var dependents))
            {
                foreach (var dependent in dependents)
                {
                    if (!string.Equals(dependent, name, StringComparison.OrdinalIgnoreCase))
                        Visit(dependent);
                }
            }

            visiting.Remove(name);
            if (visited.Add(name))
                plan.Add(name);
        }

        foreach (var raw in requestedServices)
        {
            var name = (raw ?? string.Empty).Trim();
            if (name.Length > 0)
                Visit(name);
        }

        return plan;
    }

    /// <summary>
    /// Проверяет, создаст ли добавление зависимости <paramref name="serviceName"/> →
    /// <paramref name="candidateDependency"/> цикл в графе зависимостей (включая самозависимость).
    /// </summary>
    public static bool WouldCreateCycle(
        string serviceName,
        string candidateDependency,
        IReadOnlyDictionary<string, List<string>>? dependencies)
    {
        var service = (serviceName ?? string.Empty).Trim();
        var candidate = (candidateDependency ?? string.Empty).Trim();
        if (service.Length == 0 || candidate.Length == 0)
            return false;
        if (string.Equals(service, candidate, StringComparison.OrdinalIgnoreCase))
            return true;

        var depMap = BuildCaseInsensitiveMap(dependencies);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<string>();
        stack.Push(candidate);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!visited.Add(current))
                continue;
            if (string.Equals(current, service, StringComparison.OrdinalIgnoreCase))
                return true;
            if (depMap.TryGetValue(current, out var nextList))
            {
                foreach (var next in nextList)
                {
                    if (!visited.Contains(next))
                        stack.Push(next);
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Возвращает службы из <paramref name="allServices"/>, допустимые для добавления
    /// в зависимости <paramref name="serviceName"/>: без самой службы, без уже указанных
    /// прямых зависимостей и без служб, добавление которых создало бы цикл.
    /// </summary>
    public static IReadOnlyList<string> GetAvailableDependencies(
        string serviceName,
        IReadOnlyList<string>? allServices,
        IReadOnlyDictionary<string, List<string>>? dependencies)
    {
        var result = new List<string>();
        if (allServices is null || allServices.Count == 0)
            return result;

        var service = (serviceName ?? string.Empty).Trim();
        var depMap = BuildCaseInsensitiveMap(dependencies);
        var existingDeps = depMap.TryGetValue(service, out var current)
            ? new HashSet<string>(current, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in allServices)
        {
            var candidate = (raw ?? string.Empty).Trim();
            if (candidate.Length == 0 || !seen.Add(candidate))
                continue;
            if (string.Equals(candidate, service, StringComparison.OrdinalIgnoreCase))
                continue;
            if (existingDeps.Contains(candidate))
                continue;
            if (WouldCreateCycle(service, candidate, depMap))
                continue;
            result.Add(candidate);
        }

        return result;
    }

    /// <summary>
    /// Выполняет операцию <paramref name="action"/> над запрошенными службами с учётом зависимостей:
    /// <list type="bullet">
    /// <item><see cref="ServiceAction.Start"/>: по <see cref="BuildStartPlan"/>; уже запущенные
    /// пропускаются; при сбое/недоступности прямой зависимости зависящая служба не запускается
    /// и попадает в <see cref="ServiceExecutionResult.SkippedByDependency"/>; временно отключённые
    /// зависимости всё равно запускаются.</item>
    /// <item><see cref="ServiceAction.Stop"/>: по <see cref="BuildStopPlan"/>; уже остановленные
    /// и недоступные пропускаются.</item>
    /// <item><see cref="ServiceAction.Pause"/> / <see cref="ServiceAction.Continue"/> /
    /// <see cref="ServiceAction.Restart"/>: напрямую над <paramref name="requestedServices"/>.</item>
    /// </list>
    /// </summary>
    public static ServiceExecutionResult Execute(
        IServiceControllerService controller,
        ServiceAction action,
        IReadOnlyList<string>? requestedServices,
        IReadOnlyDictionary<string, List<string>>? dependencies,
        ServicePlatform platform)
    {
        if (controller is null)
            throw new ArgumentNullException(nameof(controller));

        var result = new ServiceExecutionResult();
        if (requestedServices is null || requestedServices.Count == 0)
            return result;

        switch (action)
        {
            case ServiceAction.Start:
                ExecuteStart(controller, requestedServices, dependencies, platform, result);
                break;

            case ServiceAction.Stop:
                ExecuteStop(controller, requestedServices, dependencies, platform, result);
                break;

            default:
                ExecuteDirect(controller, action, requestedServices, platform, result);
                break;
        }

        return result;
    }

    private static void ExecuteStart(
        IServiceControllerService controller,
        IReadOnlyList<string> requestedServices,
        IReadOnlyDictionary<string, List<string>>? dependencies,
        ServicePlatform platform,
        ServiceExecutionResult result)
    {
        var depMap = BuildCaseInsensitiveMap(dependencies);
        var plan = BuildStartPlan(requestedServices, depMap);
        var failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var serviceName in plan)
        {
            // Проверяем, не упала ли какая-либо прямая зависимость этой службы.
            var hasFailedDep = depMap.TryGetValue(serviceName, out var deps) &&
                               deps.Any(d => failed.Contains(d));

            ServiceInfo? info = null;
            try
            {
                info = controller.GetStatus(serviceName);
            }
            catch
            {
                info = null;
            }

            // Уже запущенную службу повторно не запускаем.
            if (info?.Status == ServiceStatus.Running)
                continue;

            if (hasFailedDep)
            {
                failed.Add(serviceName);
                result.SkippedByDependency.Add(serviceName);
                continue;
            }

            if (info is null ||
                !ServiceActionAvailability.CanExecute(
                    ServiceAction.Start, info.Status, info.CanPauseAndContinue, info.CanStop, platform))
            {
                failed.Add(serviceName);
                result.FailedServices.Add(serviceName);
                continue;
            }

            bool ok;
            try
            {
                ok = controller.Start(serviceName);
            }
            catch
            {
                ok = false;
            }

            if (ok)
                result.ExecutedServices.Add(serviceName);
            else
            {
                failed.Add(serviceName);
                result.FailedServices.Add(serviceName);
            }
        }
    }

    private static void ExecuteStop(
        IServiceControllerService controller,
        IReadOnlyList<string> requestedServices,
        IReadOnlyDictionary<string, List<string>>? dependencies,
        ServicePlatform platform,
        ServiceExecutionResult result)
    {
        var depMap = BuildCaseInsensitiveMap(dependencies);
        var plan = BuildStopPlan(requestedServices, depMap);

        foreach (var serviceName in plan)
        {
            ServiceInfo? info = null;
            try
            {
                info = controller.GetStatus(serviceName);
            }
            catch
            {
                info = null;
            }

            // Уже остановленные или недоступные службы пропускаем.
            if (info is null ||
                info.Status == ServiceStatus.Stopped ||
                info.Status == ServiceStatus.NotFound ||
                info.Status == ServiceStatus.Unknown)
            {
                continue;
            }

            if (!ServiceActionAvailability.CanExecute(
                    ServiceAction.Stop, info.Status, info.CanPauseAndContinue, info.CanStop, platform))
            {
                continue;
            }

            bool ok;
            try
            {
                ok = controller.Stop(serviceName);
            }
            catch
            {
                ok = false;
            }

            if (ok)
                result.ExecutedServices.Add(serviceName);
            else
                result.FailedServices.Add(serviceName);
        }
    }

    private static void ExecuteDirect(
        IServiceControllerService controller,
        ServiceAction action,
        IReadOnlyList<string> requestedServices,
        ServicePlatform platform,
        ServiceExecutionResult result)
    {
        foreach (var raw in requestedServices)
        {
            var serviceName = (raw ?? string.Empty).Trim();
            if (serviceName.Length == 0)
                continue;

            ServiceInfo? info = null;
            try
            {
                info = controller.GetStatus(serviceName);
            }
            catch
            {
                info = null;
            }

            if (info is null ||
                !ServiceActionAvailability.CanExecute(
                    action, info.Status, info.CanPauseAndContinue, info.CanStop, platform))
            {
                continue;
            }

            bool ok;
            try
            {
                ok = action switch
                {
                    ServiceAction.Pause => controller.Pause(serviceName),
                    ServiceAction.Continue => controller.Continue(serviceName),
                    ServiceAction.Restart => controller.Restart(serviceName),
                    _ => false
                };
            }
            catch
            {
                ok = false;
            }

            if (ok)
                result.ExecutedServices.Add(serviceName);
            else
                result.FailedServices.Add(serviceName);
        }
    }

    private static Dictionary<string, List<string>> BuildCaseInsensitiveMap(
        IReadOnlyDictionary<string, List<string>>? source)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (source is null)
            return map;

        foreach (var pair in source)
        {
            var key = (pair.Key ?? string.Empty).Trim();
            if (key.Length == 0 || pair.Value is null)
                continue;

            if (!map.TryGetValue(key, out var list))
            {
                list = new List<string>();
                map[key] = list;
            }

            var seen = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
            foreach (var rawDep in pair.Value)
            {
                var dep = (rawDep ?? string.Empty).Trim();
                if (dep.Length == 0 || string.Equals(dep, key, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (seen.Add(dep))
                    list.Add(dep);
            }
        }

        return map;
    }

    private static Dictionary<string, List<string>> BuildReverseGraph(
        IReadOnlyDictionary<string, List<string>>? dependencies)
    {
        var reverse = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var depMap = BuildCaseInsensitiveMap(dependencies);

        foreach (var pair in depMap)
        {
            var service = pair.Key;
            foreach (var dep in pair.Value)
            {
                if (!reverse.TryGetValue(dep, out var dependents))
                {
                    dependents = new List<string>();
                    reverse[dep] = dependents;
                }
                if (!dependents.Contains(service, StringComparer.OrdinalIgnoreCase))
                    dependents.Add(service);
            }
        }

        return reverse;
    }
}
