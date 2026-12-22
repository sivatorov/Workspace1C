using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты ViewModel диалога редактирования зависимостей службы (issue #221).
/// </summary>
public sealed class ServiceDependenciesEditViewModelTests
{
    [Fact]
    public void Constructor_FiltersSelfExistingAndCyclicServices()
    {
        var all = new[] { "app", "db", "ras", "web", "cache" };
        var allDeps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["app"] = new() { "db" },
            ["web"] = new() { "app" } // цикл при добавлении app -> web
        };

        var vm = new ServiceDependenciesEditViewModel("app", "1C App Server", new[] { "db" }, all, allDeps);

        Assert.Equal("app", vm.ServiceName);
        Assert.Equal("1C App Server", vm.DisplayName);
        Assert.Equal(new[] { "db" }, vm.Dependencies);
        Assert.Equal(new[] { "ras", "cache" }, vm.AvailableServices);
        Assert.True(vm.CanSave);
    }

    [Fact]
    public void MoveLeftAndRight_TransfersItemsAndUpdatesSelection()
    {
        var vm = new ServiceDependenciesEditViewModel("app", "App", Array.Empty<string>(), new[] { "app", "db", "ras" });

        Assert.False(vm.MoveLeftCommand.CanExecute(null));
        Assert.False(vm.MoveRightCommand.CanExecute(null));

        vm.SelectedAvailable = "db";
        Assert.True(vm.MoveLeftCommand.CanExecute(null));
        vm.MoveLeftCommand.Execute(null);

        Assert.Equal(new[] { "db" }, vm.Dependencies);
        Assert.Equal(new[] { "ras" }, vm.AvailableServices);
        Assert.Equal("db", vm.SelectedDependency);
        Assert.Null(vm.SelectedAvailable);

        vm.MoveRightCommand.Execute(null);
        Assert.Empty(vm.Dependencies);
        Assert.Equal(new[] { "ras", "db" }, vm.AvailableServices);
        Assert.Equal("db", vm.SelectedAvailable);
        Assert.Null(vm.SelectedDependency);
    }

    [Fact]
    public void MoveUpAndDown_ReordersDependencies()
    {
        var vm = new ServiceDependenciesEditViewModel("app", "App", new[] { "db", "ras", "cache" }, new[] { "app", "db", "ras", "cache" });

        vm.SelectedDependency = "ras";
        Assert.True(vm.MoveUpCommand.CanExecute(null));
        Assert.True(vm.MoveDownCommand.CanExecute(null));

        vm.MoveUpCommand.Execute(null);
        Assert.Equal(new[] { "ras", "db", "cache" }, vm.Dependencies);
        Assert.False(vm.MoveUpCommand.CanExecute(null));

        vm.MoveDownCommand.Execute(null);
        vm.MoveDownCommand.Execute(null);
        Assert.Equal(new[] { "db", "cache", "ras" }, vm.Dependencies);
        Assert.False(vm.MoveDownCommand.CanExecute(null));
    }

    [Fact]
    public void Save_WithZeroDependencies_IsAllowedAndRaisesCloseRequested()
    {
        var vm = new ServiceDependenciesEditViewModel("app", "App", new[] { "db" }, new[] { "app", "db" });
        var closed = false;
        vm.CloseRequested += () => closed = true;

        vm.SelectedDependency = "db";
        vm.MoveRightCommand.Execute(null);

        Assert.True(vm.SaveCommand.CanExecute(null));
        vm.SaveCommand.Execute(null);

        Assert.True(closed);
        Assert.True(vm.IsSaved);
        Assert.NotNull(vm.Result);
        Assert.Empty(vm.Result);
    }

    [Fact]
    public void Cancel_LeavesResultNullAndRaisesCloseRequested()
    {
        var vm = new ServiceDependenciesEditViewModel("app", "App", new[] { "db" }, new[] { "app", "db" });
        var closed = false;
        vm.CloseRequested += () => closed = true;

        vm.CancelCommand.Execute(null);

        Assert.True(closed);
        Assert.False(vm.IsSaved);
        Assert.Null(vm.Result);
    }
}
