using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #190 «Запущенные при старте»: если сохранён режим списка «Запущенные»,
/// вкладка должна заполняться первым же опросом процессов 1С, без переключения
/// на любую другую вкладку.
/// <para>
/// Причина: при загрузке настроек режим восстанавливался в <c>_listViewMode</c>,
/// а устаревший флаг <c>_showRunningOnly</c> оставался <c>false</c>; признак
/// активности отбора вычислялся по флагу, поэтому <c>ApplyRunningProcesses</c>
/// не пересобирал список до переключения вкладки (сеттер режима выставлял флаг).
/// Здесь покрыты: чистая политика, WPF-политика <c>IsRunningOnlyModeActive</c> по
/// фактическому режиму, пересборка при изменении состава запущенных и source-guard
/// обеих оболочек.
/// </para>
/// </summary>
public sealed class Issue190RunningTabStartupTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Workspace1C.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string ReadProjectFile(params string[] parts)
    {
        var path = Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray());
        Assert.True(File.Exists(path), $"Файл проекта не найден: {path}");
        return File.ReadAllText(path);
    }

    // ===================== Политика режима списка =====================

    [Theory]
    [InlineData(ListViewMode.All, false)]
    [InlineData(ListViewMode.Favorites, false)]
    [InlineData(ListViewMode.Recent, false)]
    [InlineData(ListViewMode.Running, true)]
    public void IsRunningModeActive_UsesActualListMode(ListViewMode mode, bool expected)
    {
        // issue #190: активность отбора определяется режимом списка, а не флагом.
        Assert.Equal(expected, RunningTabStartupPolicy.IsRunningModeActive(mode));
    }

    [Theory]
    [InlineData(ListViewMode.All, false, false)]
    [InlineData(ListViewMode.Favorites, true, false)]
    [InlineData(ListViewMode.Recent, false, false)]
    [InlineData(ListViewMode.Running, false, true)]
    public void StartupCompatibilityFlags_FollowSavedListMode(
        ListViewMode mode, bool expectedFavorites, bool expectedRunning)
    {
        // issue #190: при старте флаги совместимости синхронизируются с сохранённым
        // режимом — иначе «Запущенные» не заполняются до переключения вкладки.
        Assert.Equal(expectedFavorites, RunningTabStartupPolicy.ResolveShowFavoritesOnly(mode));
        Assert.Equal(expectedRunning, RunningTabStartupPolicy.ResolveShowRunningOnly(mode));
    }

    [Fact]
    public void SavedRunningMode_AfterLoad_EnablesRunningFlag()
    {
        // Воспроизведение сценария: в настройках сохранён режим Running. После
        // загрузки режим и флаг совместимости согласованы, поэтому первый опрос
        // процессов считается «активным» и пересобирает список.
        var settings = new AppSettings { ListMode = ListViewModes.Running };
        settings.NormalizeForLoad();

        var mode = ListViewModes.Parse(settings.ListMode);
        var runningOnly = RunningTabStartupPolicy.ResolveShowRunningOnly(mode);

        Assert.Equal(ListViewMode.Running, mode);
        Assert.True(runningOnly);
        Assert.True(RunningTabStartupPolicy.IsRunningModeActive(mode));
    }

    // ===================== Пересборка при изменении состава =====================

    [Fact]
    public void Rebuild_WhenRunningBaseAppears_AndModeIsActive()
    {
        // Первый опрос после старта: до опроса запущенных нет, после — база найдена.
        // Список «Запущенные» должен пересобраться, иначе он останется пустым.
        var before = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var after = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "file:C:\\bases\\demo" };

        Assert.True(RunningTabStartupPolicy.ShouldRebuildAfterRunningFlagsChanged(
            isRunningModeActive: true, before, after));
    }

    [Fact]
    public void Rebuild_WhenRunningBaseDisappears_AndModeIsActive()
    {
        var before = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "file:C:\\bases\\demo" };
        var after = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Assert.True(RunningTabStartupPolicy.ShouldRebuildAfterRunningFlagsChanged(
            isRunningModeActive: true, before, after));
    }

    [Fact]
    public void NoRebuild_WhenCompositionDidNotChange()
    {
        // Десятисекундный опрос с тем же составом не должен сбрасывать список.
        var before = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a", "b" };
        var after = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "b", "a" };

        Assert.False(RunningTabStartupPolicy.ShouldRebuildAfterRunningFlagsChanged(
            isRunningModeActive: true, before, after));
    }

    [Fact]
    public void NoRebuild_WhenRunningModeIsInactive()
    {
        // В других вкладках изменение состава запущенных не влияет на видимый список.
        var before = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var after = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a" };

        Assert.False(RunningTabStartupPolicy.ShouldRebuildAfterRunningFlagsChanged(
            isRunningModeActive: false, before, after));
    }

    // ===================== WPF-политика по сохранённому режиму =====================

#if !LINUX
    [Fact]
    public void Wpf_IsRunningOnlyModeActive_IgnoresStaleFlag_AndUsesSavedMode()
    {
        // Конструктор MainViewModel создаёт репозиторий, диалоги и подписки, поэтому
        // берём неинициализированный экземпляр и заполняем только поля политики —
        // так же, как это делает загрузка настроек при старте.
        var vm = (MainViewModel)System.Runtime.CompilerServices.RuntimeHelpers
            .GetUninitializedObject(typeof(MainViewModel));

        var modeField = typeof(MainViewModel).GetField(
            "_listViewMode", BindingFlags.Instance | BindingFlags.NonPublic);
        var runningFlagField = typeof(MainViewModel).GetField(
            "_showRunningOnly", BindingFlags.Instance | BindingFlags.NonPublic);
        var method = typeof(MainViewModel).GetMethod(
            "IsRunningOnlyModeActive", BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.NotNull(modeField);
        Assert.NotNull(runningFlagField);
        Assert.NotNull(method);

        // Сценарий бага: сохранён режим Running, а флаг остался false.
        modeField!.SetValue(vm, ListViewMode.Running);
        runningFlagField!.SetValue(vm, false);
        Assert.True((bool)method!.Invoke(vm, null)!);

        // Обратная проверка: устаревший флаг true в режиме «Все» больше не влияет.
        modeField.SetValue(vm, ListViewMode.All);
        runningFlagField.SetValue(vm, true);
        Assert.False((bool)method.Invoke(vm, null)!);
    }
#endif

    // ===================== WPF source-guard =====================

    [Fact]
    public void Wpf_IsRunningOnlyModeActive_IsDerivedFromListMode()
    {
        var display = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.Display.cs");

        Assert.Contains(
            "RunningTabStartupPolicy.IsRunningModeActive(_listViewMode)",
            display,
            StringComparison.Ordinal);
        Assert.DoesNotContain("IsRunningOnlyModeActive() => _showRunningOnly", display, StringComparison.Ordinal);

        var running = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.Running.cs");
        Assert.Contains(
            "RunningTabStartupPolicy.ShouldRebuildAfterRunningFlagsChanged(",
            running,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_StartupAndProfileLoad_SynchronizeCompatibilityFlags()
    {
        var main = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.cs");
        var switchUser = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.SwitchUser.cs");

        Assert.Contains(
            "_showRunningOnly = RunningTabStartupPolicy.ResolveShowRunningOnly(_listViewMode);",
            main,
            StringComparison.Ordinal);
        Assert.Contains(
            "_showFavoritesOnly = RunningTabStartupPolicy.ResolveShowFavoritesOnly(_listViewMode);",
            main,
            StringComparison.Ordinal);

        // Смена профиля: тот же порядок «сначала режим, затем флаги».
        var modeIndex = switchUser.IndexOf("_listViewMode = ListViewModes.Parse(settings.ListMode);", StringComparison.Ordinal);
        var flagIndex = switchUser.IndexOf(
            "_showRunningOnly = RunningTabStartupPolicy.ResolveShowRunningOnly(_listViewMode);",
            StringComparison.Ordinal);
        Assert.True(modeIndex >= 0 && flagIndex > modeIndex,
            "Флаги режима при смене профиля должны синхронизироваться после загрузки ListMode.");
    }

    [Fact]
    public void Wpf_FirstPollRace_IsDeferredUntilStartupInitializationCompletes()
    {
        var display = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.Display.cs");
        var tools = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.Tools.cs");

        // До завершения стартовой инициализации пересборка откладывается.
        Assert.Contains("_runningFlagsRebuildPending", display, StringComparison.Ordinal);
        Assert.Contains("if (IsLoading)", display, StringComparison.Ordinal);

        // После стартовой пересборки запрос сбрасывается (флаги уже учтены)...
        Assert.Contains("_runningFlagsRebuildPending = false;", tools, StringComparison.Ordinal);

        // ...а запрос, пришедший во время awaits, применяется в finally до события.
        var pendingIndex = tools.IndexOf(
            "if (_runningFlagsRebuildPending)", StringComparison.Ordinal);
        var eventIndex = tools.IndexOf(
            "StartupInitializationCompleted?.Invoke(this, EventArgs.Empty);", pendingIndex, StringComparison.Ordinal);
        Assert.True(pendingIndex >= 0 && eventIndex > pendingIndex,
            "Отложенная пересборка должна применяться до StartupInitializationCompleted.");
    }

    // ===================== Avalonia source-guard (паритет) =====================

    [Fact]
    public void Avalonia_IsRunningOnlyModeActive_UsesListMode_AndRefreshesOnChange()
    {
        var display = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.Avalonia.Display.cs");

        Assert.Contains(
            "RunningTabStartupPolicy.IsRunningModeActive(ListViewModes.Parse(_listMode))",
            display,
            StringComparison.Ordinal);
        Assert.Contains("RefreshListAfterRunningFlagsChanged() => ApplyFilter();", display, StringComparison.Ordinal);

        // Режим восстанавливается из настроек до первого опроса процессов.
        var main = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.Avalonia.cs");
        Assert.Contains("_listMode = ListViewModes.Normalize(_settings.ListMode);", main, StringComparison.Ordinal);
    }
}
