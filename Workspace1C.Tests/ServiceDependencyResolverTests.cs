using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты графового планировщика и исполнителя зависимостей служб (issue #221).
/// Покрывают: линейные/ромбовидные графы, порядок запуска/остановки, отсутствие
/// зависимостей, защиту от циклов, дедупликацию, проверку циклов, фильтрацию доступных
/// служб, пропуск уже запущенных/остановленных, отмену запуска при сбое зависимости,
/// запуск временно отключённой зависимости, прямое выполнение Pause/Continue/Restart.
/// </summary>
public sealed class ServiceDependencyResolverTests
{
    [Fact]
    public void BuildStartPlan_LinearChain_StartsBottomUp()
    {
        // A зависит от B, B зависит от C → запускать нужно C, B, A.
        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = new() { "B" },
            ["B"] = new() { "C" }
        };

        var plan = ServiceDependencyResolver.BuildStartPlan(new[] { "A" }, deps);

        Assert.Equal(new[] { "C", "B", "A" }, plan);
    }

    [Fact]
    public void BuildStartPlan_Diamond_DeduplicatesAndRespectsUserOrder()
    {
        // A -> [B, C], B -> [D], C -> [D] → [D, B, C, A].
        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = new() { "B", "C" },
            ["B"] = new() { "D" },
            ["C"] = new() { "D" }
        };

        var plan = ServiceDependencyResolver.BuildStartPlan(new[] { "A" }, deps);

        Assert.Equal(new[] { "D", "B", "C", "A" }, plan);
    }

    [Fact]
    public void BuildStartPlan_CycleInData_TerminatesWithoutInfiniteLoop()
    {
        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = new() { "B" },
            ["B"] = new() { "A" }
        };

        var plan = ServiceDependencyResolver.BuildStartPlan(new[] { "A" }, deps);

        Assert.Equal(2, plan.Count);
        Assert.Contains("A", plan);
        Assert.Contains("B", plan);
    }

    [Fact]
    public void BuildStopPlan_LinearChain_StopsTopDown()
    {
        // A зависит от B, B зависит от C. При остановке C нужно остановить A, B, C.
        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = new() { "B" },
            ["B"] = new() { "C" }
        };

        var plan = ServiceDependencyResolver.BuildStopPlan(new[] { "C" }, deps);

        Assert.Equal(new[] { "A", "B", "C" }, plan);
    }

    [Fact]
    public void BuildStopPlan_NoDependents_ReturnsOnlyTarget()
    {
        // A зависит от B. От A никто не зависит → при остановке A останавливается только A.
        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = new() { "B" }
        };

        var plan = ServiceDependencyResolver.BuildStopPlan(new[] { "A" }, deps);

        Assert.Equal(new[] { "A" }, plan);
    }

    [Fact]
    public void BuildStopPlan_Diamond_StopsAllDependentsBeforeTarget()
    {
        // A -> [B, C], B -> [D], C -> [D]. При остановке D: A раньше B и C, D — последняя.
        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = new() { "B", "C" },
            ["B"] = new() { "D" },
            ["C"] = new() { "D" }
        };

        var plan = ServiceDependencyResolver.BuildStopPlan(new[] { "D" }, deps);

        Assert.Equal(4, plan.Count);
        Assert.Equal("A", plan[0]);
        Assert.Equal("D", plan[3]);
    }

    [Fact]
    public void BuildStopPlan_CycleInData_TerminatesWithoutInfiniteLoop()
    {
        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = new() { "B" },
            ["B"] = new() { "A" }
        };

        var plan = ServiceDependencyResolver.BuildStopPlan(new[] { "A" }, deps);

        Assert.Equal(2, plan.Count);
        Assert.Contains("A", plan);
        Assert.Contains("B", plan);
    }

    [Fact]
    public void WouldCreateCycle_DetectsSelfDirectAndTransitiveCycles()
    {
        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = new() { "B" },
            ["B"] = new() { "C" }
        };

        Assert.True(ServiceDependencyResolver.WouldCreateCycle("A", "A", deps));
        Assert.True(ServiceDependencyResolver.WouldCreateCycle("B", "A", deps));
        Assert.True(ServiceDependencyResolver.WouldCreateCycle("C", "A", deps));
        Assert.False(ServiceDependencyResolver.WouldCreateCycle("A", "D", deps));
        Assert.False(ServiceDependencyResolver.WouldCreateCycle("D", "A", deps));
    }

    [Fact]
    public void GetAvailableDependencies_ExcludesSelfExistingAndCyclic()
    {
        var all = new[] { "A", "B", "C", "D", "E" };
        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = new() { "B" },
            ["C"] = new() { "A" }, // C зависит от A → A не может зависеть от C
            ["D"] = new() { "C" }  // D зависит от C → A не может зависеть от D
        };

        var available = ServiceDependencyResolver.GetAvailableDependencies("A", all, deps);

        Assert.Equal(new[] { "E" }, available);
    }

    [Fact]
    public void Execute_Start_StartsDependenciesFirstAndSkipsAlreadyRunning()
    {
        var controller = new FakeController();
        controller.Services["pg"] = Info("pg", ServiceStatus.Running);
        controller.Services["ras"] = Info("ras", ServiceStatus.Stopped);
        controller.Services["app"] = Info("app", ServiceStatus.Stopped);

        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["app"] = new() { "ras" },
            ["ras"] = new() { "pg" }
        };

        var result = ServiceDependencyResolver.Execute(
            controller, ServiceAction.Start, new[] { "app" }, deps, ServicePlatform.Windows);

        Assert.False(result.HasErrors);
        Assert.Equal(new[] { ("Start", "ras"), ("Start", "app") }, controller.Calls);
    }

    [Fact]
    public void Execute_Start_WhenDependencyFails_SkipsDependentAndReportsError()
    {
        var controller = new FakeController();
        controller.Services["db"] = Info("db", ServiceStatus.Stopped);
        controller.Services["app"] = Info("app", ServiceStatus.Stopped);
        controller.FailingServices.Add("db");

        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["app"] = new() { "db" }
        };

        var result = ServiceDependencyResolver.Execute(
            controller, ServiceAction.Start, new[] { "app" }, deps, ServicePlatform.Windows);

        Assert.True(result.HasErrors);
        Assert.Equal(new[] { "db" }, result.FailedServices);
        Assert.Equal(new[] { "app" }, result.SkippedByDependency);
        Assert.Single(controller.Calls);
        Assert.Equal(("Start", "db"), controller.Calls[0]);
    }

    [Fact]
    public void Execute_Start_WhenDependencyNotFound_SkipsDependentAndReportsError()
    {
        var controller = new FakeController();
        controller.Services["db"] = Info("db", ServiceStatus.NotFound);
        controller.Services["app"] = Info("app", ServiceStatus.Stopped);

        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["app"] = new() { "db" }
        };

        var result = ServiceDependencyResolver.Execute(
            controller, ServiceAction.Start, new[] { "app" }, deps, ServicePlatform.Windows);

        Assert.True(result.HasErrors);
        Assert.Equal(new[] { "db" }, result.FailedServices);
        Assert.Equal(new[] { "app" }, result.SkippedByDependency);
        Assert.Empty(controller.Calls);
    }

    [Fact]
    public void Execute_Stop_StopsDependentsFirstAndSkipsStoppedOrMissing()
    {
        var controller = new FakeController();
        controller.Services["db"] = Info("db", ServiceStatus.Running);
        controller.Services["app1"] = Info("app1", ServiceStatus.Running);
        controller.Services["app2"] = Info("app2", ServiceStatus.Stopped);
        controller.Services["ghost"] = Info("ghost", ServiceStatus.NotFound);

        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["app1"] = new() { "db" },
            ["app2"] = new() { "db" },
            ["ghost"] = new() { "db" }
        };

        var result = ServiceDependencyResolver.Execute(
            controller, ServiceAction.Stop, new[] { "db" }, deps, ServicePlatform.Windows);

        Assert.False(result.HasErrors);
        Assert.Equal(new[] { ("Stop", "app1"), ("Stop", "db") }, controller.Calls);
    }

    [Fact]
    public void Execute_RestartPauseContinue_AppliesDirectlyWithoutExpandingDependencies()
    {
        var controller = new FakeController();
        controller.Services["db"] = Info("db", ServiceStatus.Running, canPause: true);
        controller.Services["app"] = Info("app", ServiceStatus.Running, canPause: true);

        var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["app"] = new() { "db" }
        };

        ServiceDependencyResolver.Execute(controller, ServiceAction.Restart, new[] { "app" }, deps, ServicePlatform.Windows);
        ServiceDependencyResolver.Execute(controller, ServiceAction.Pause, new[] { "app" }, deps, ServicePlatform.Windows);
        ServiceDependencyResolver.Execute(controller, ServiceAction.Continue, new[] { "app" }, deps, ServicePlatform.Windows);

        Assert.Equal(
            new[] { ("Restart", "app"), ("Pause", "app"), ("Continue", "app") },
            controller.Calls);
    }

    private static ServiceInfo Info(string name, ServiceStatus status, bool canPause = false, bool canStop = true) => new()
    {
        ServiceName = name,
        DisplayName = name,
        Status = status,
        CanPauseAndContinue = canPause,
        CanStop = canStop
    };

    private sealed class FakeController : IServiceControllerService
    {
        public Dictionary<string, ServiceInfo> Services { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> FailingServices { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Action, string Name)> Calls { get; } = new();

        public bool IsAvailable => true;
        public bool CanOpenSystemDialog => false;
        public IReadOnlyList<ServiceInfo> GetAllServices() => Services.Values.ToList();
        public ServiceInfo GetStatus(string serviceName) =>
            Services.TryGetValue(serviceName, out var info)
                ? info.Clone()
                : new ServiceInfo { ServiceName = serviceName, Status = ServiceStatus.NotFound };
        public void OpenSystemServicesDialog() { }

        public bool Start(string name)
        {
            Calls.Add(("Start", name));
            if (FailingServices.Contains(name))
                return false;
            if (Services.TryGetValue(name, out var info))
                info.Status = ServiceStatus.Running;
            return true;
        }

        public bool Stop(string name)
        {
            Calls.Add(("Stop", name));
            if (FailingServices.Contains(name))
                return false;
            if (Services.TryGetValue(name, out var info))
                info.Status = ServiceStatus.Stopped;
            return true;
        }

        public bool Pause(string name)
        {
            Calls.Add(("Pause", name));
            if (FailingServices.Contains(name))
                return false;
            if (Services.TryGetValue(name, out var info))
                info.Status = ServiceStatus.Paused;
            return true;
        }

        public bool Continue(string name)
        {
            Calls.Add(("Continue", name));
            if (FailingServices.Contains(name))
                return false;
            if (Services.TryGetValue(name, out var info))
                info.Status = ServiceStatus.Running;
            return true;
        }

        public bool Restart(string name)
        {
            Calls.Add(("Restart", name));
            if (FailingServices.Contains(name))
                return false;
            if (Services.TryGetValue(name, out var info))
                info.Status = ServiceStatus.Running;
            return true;
        }
    }
}
