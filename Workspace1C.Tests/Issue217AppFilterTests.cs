using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #217 (217.1): отбор сеансов вкладки «Сеансы» по приложениям (значению колонки
/// «Приложение»/<c>AppId</c>) — мультивыбор флажками, работающий совместно с фильтром по
/// базе; сброс («Показать все») возвращает все приложения. Проверяется логика VM и панель
/// фильтра в обеих оболочках (WPF XAML + Avalonia-код), а также строки локализации RU/EN.
/// </summary>
public sealed class Issue217AppFilterTests
{
    // ===================== Функциональные тесты ViewModel =====================

    [Fact]
    public async Task SessionAppFilters_BuiltFromSessions_AllSelectedByDefault()
    {
        var vm = await ConnectAsync();

        var apps = vm.SessionAppFilters.Select(o => o.AppId).ToList();
        Assert.Equal(new[] { "1CV8", "1CV8C", "BackgroundJob" }, apps);
        Assert.All(vm.SessionAppFilters, o => Assert.True(o.IsSelected));
        Assert.True(vm.HasSessionApps);
        Assert.False(vm.HasSessionAppFilter);
        Assert.Equal(4, vm.FilteredSessions.Count);
    }

    [Fact]
    public async Task UncheckingApp_FiltersSessions_KeepsOthers()
    {
        var vm = await ConnectAsync();

        vm.SessionAppFilters.Single(o => o.AppId == "BackgroundJob").IsSelected = false;

        Assert.True(vm.HasSessionAppFilter);
        Assert.All(vm.FilteredSessions, s => Assert.NotEqual("BackgroundJob", s.AppId));
        Assert.Equal(3, vm.FilteredSessions.Count);
    }

    [Fact]
    public async Task ClearSessionAppFilter_RestoresAll()
    {
        var vm = await ConnectAsync();

        vm.SessionAppFilters.Single(o => o.AppId == "1CV8C").IsSelected = false;
        Assert.Equal(3, vm.FilteredSessions.Count);

        vm.ClearSessionAppFilter();

        Assert.All(vm.SessionAppFilters, o => Assert.True(o.IsSelected));
        Assert.False(vm.HasSessionAppFilter);
        Assert.Equal(4, vm.FilteredSessions.Count);
    }

    [Fact]
    public async Task AppFilter_CombinedWithInfobaseFilter()
    {
        var vm = await ConnectAsync();

        // Фильтр по базе Б: сеансы только базы Б (BackgroundJob и 1CV8).
        var infobaseB = vm.Infobases.Single(i => i.Name == "База Б");
        vm.SelectedInfobase = infobaseB;
        Assert.Equal(2, vm.FilteredSessions.Count);

        // Снимаем флажок «1CV8» — остаётся только BackgroundJob базы Б.
        vm.SessionAppFilters.Single(o => o.AppId == "1CV8").IsSelected = false;
        Assert.Single(vm.FilteredSessions);
        Assert.Equal("BackgroundJob", vm.FilteredSessions[0].AppId);
        Assert.All(vm.FilteredSessions, s => Assert.Equal(FakeRacClient.InfobaseB, s.InfobaseId));

        // Сброс фильтра приложений — снова оба сеанса базы Б (фильтр по базе сохраняется).
        vm.ClearSessionAppFilter();
        Assert.Equal(2, vm.FilteredSessions.Count);
        Assert.All(vm.FilteredSessions, s => Assert.Equal(FakeRacClient.InfobaseB, s.InfobaseId));
    }

    [Fact]
    public async Task SessionAppFilters_RebuiltOnRefresh_PreservesSelection()
    {
        var vm = await ConnectAsync();
        vm.SessionAppFilters.Single(o => o.AppId == "1CV8").IsSelected = false;

        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);

        // Снимок пересобран: выбор сохранён, набор приложений тот же.
        Assert.False(vm.SessionAppFilters.Single(o => o.AppId == "1CV8").IsSelected);
        Assert.True(vm.SessionAppFilters.Single(o => o.AppId == "1CV8C").IsSelected);
        // Снят «1CV8» (два сеанса — в базах А и Б) — остаются 1CV8C и BackgroundJob.
        Assert.Equal(2, vm.FilteredSessions.Count);
    }

    [Fact]
    public void SessionAppFilterOption_TogglesAndNotifies()
    {
        var option = new SessionAppFilterOption("1CV8");
        Assert.True(option.IsSelected);

        var changed = 0;
        option.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SessionAppFilterOption.IsSelected))
                changed++;
        };

        option.IsSelected = false;
        Assert.False(option.IsSelected);
        Assert.Equal(1, changed);

        // Повторная установка того же значения не уведомляет.
        option.IsSelected = false;
        Assert.Equal(1, changed);
    }

    // ===================== Инварианты обеих оболочек =====================

    [Fact]
    public void Wpf_SessionsTab_HasAppFilterPanel()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "ServerMonitorWindow.xaml");

        Assert.Contains("ItemsSource=\"{Binding SessionAppFilters}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("IsChecked=\"{Binding IsSelected, Mode=TwoWay}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Command=\"{Binding ClearSessionAppFilterCommand}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Sessions.AppFilter", xaml, StringComparison.Ordinal);
        // Панель фильтра — над таблицей сеансов (Dock=Top).
        Assert.Contains("DockPanel.Dock=\"Top\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_SessionsTab_HasAppFilterPanel()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "ServerMonitorWindow.Avalonia.cs");

        Assert.Contains("BuildSessionAppFilterPanel", source, StringComparison.Ordinal);
        Assert.Contains("BuildTabWithAppFilter", source, StringComparison.Ordinal);
        Assert.Contains("_vm.SessionAppFilters", source, StringComparison.Ordinal);
        Assert.Contains("ClearSessionAppFilterCommand", source, StringComparison.Ordinal);
        Assert.Contains("nameof(SessionAppFilterOption.IsSelected)", source, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Sessions.AppFilter", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Localization_HasAppFilterKeys_RuEn()
    {
        foreach (var lang in new[] { "ru", "en" })
        {
            var json = ReadProjectFile("Workspace1C", "Localization", "Languages", lang + ".json");
            Assert.Contains("ServerMonitor.Sessions.AppFilter", json, StringComparison.Ordinal);
            Assert.Contains("ServerMonitor.Sessions.AppFilterReset", json, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ViewModel_HasAppFilterState_AndCombinedFilter()
    {
        var source = ReadProjectFile("Workspace1C", "ViewModels", "ServerMonitorViewModel.cs");

        Assert.Contains("ObservableCollection<SessionAppFilterOption> SessionAppFilters", source, StringComparison.Ordinal);
        Assert.Contains("private void ApplySessionFilters()", source, StringComparison.Ordinal);
        Assert.Contains("TryGetSelectedSessionApps", source, StringComparison.Ordinal);
        Assert.Contains("selectedApps.Contains(s.AppId)", source, StringComparison.Ordinal);
        Assert.Contains("s.InfobaseId == id", source, StringComparison.Ordinal);
    }

    // ===================== Помощники =====================

    private static async Task<ServerMonitorViewModel> ConnectAsync()
    {
        var vm = new ServerMonitorViewModel(new FakeRacClient(), new RecordingDialogs());
        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        return vm;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Workspace1C", "Views")) &&
                Directory.Exists(Path.Combine(dir.FullName, "Workspace1C.Tests")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Корень репозитория не найден из тестового каталога.");
    }

    private static string ReadProjectFile(params string[] parts)
    {
        var relativePath = Path.Combine(parts);
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }

    /// <summary>Диалоги-заглушка: ничего не показывают.</summary>
    private sealed class RecordingDialogs : IDialogService
    {
        public void ShowInfo(string message, string title = "") { }
        public void ShowError(string message, string title = "") { }
        public void ShowWarning(string message, string title = "") { }
        public bool Confirm(string message, string title = "") => true;
        public string? OpenFileDialog(string title = "", string filter = "", string? initialDirectory = null) => null;
        public string? SaveFileDialog(string title = "", string defaultFileName = "", string filter = "", string? initialDirectory = null) => null;
        public string? OpenFolderDialog(string title = "", string? initialDirectory = null) => null;
    }

    /// <summary>
    /// Fake-клиент rac: один кластер, две базы и четыре сеанса с разными <c>AppId</c>
    /// (1CV8 ×2 в базах А/Б, 1CV8C в базе А, BackgroundJob в базе Б). Прочие вкладки пусты.
    /// </summary>
    private sealed class FakeRacClient : IRacClient
    {
        public static readonly Guid ClusterId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public static readonly Guid InfobaseA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
        public static readonly Guid InfobaseB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

        private static readonly IReadOnlyList<RacSessionInfo> Sessions = new[]
        {
            new RacSessionInfo { Id = Guid.NewGuid(), InfobaseId = InfobaseA, User = "Иванов", Host = "pc1", AppId = "1CV8", State = "active" },
            new RacSessionInfo { Id = Guid.NewGuid(), InfobaseId = InfobaseA, User = "Петров", Host = "pc2", AppId = "1CV8C", State = "active" },
            new RacSessionInfo { Id = Guid.NewGuid(), InfobaseId = InfobaseB, User = "Сидоров", Host = "pc3", AppId = "BackgroundJob", State = "active" },
            new RacSessionInfo { Id = Guid.NewGuid(), InfobaseId = InfobaseB, User = "Кузнецов", Host = "pc4", AppId = "1CV8", State = "active" },
        };

        public string LastActionError => string.Empty;

        public Task<IReadOnlyList<RacCluster>> GetClustersAsync(
            RacConnectionParams parameters, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RacCluster>>(new[]
            {
                new RacCluster { Id = ClusterId, Name = "Кластер", Port = 1541 }
            });

        public Task<RacClusterInfo?> GetClusterInfoAsync(
            RacConnectionParams parameters, Guid clusterId, CancellationToken cancellationToken = default)
            => Task.FromResult<RacClusterInfo?>(new RacClusterInfo { Name = "Кластер" });

        public Task<IReadOnlyList<RacProcessInfo>> GetProcessesAsync(
            RacConnectionParams parameters, Guid clusterId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RacProcessInfo>>(Array.Empty<RacProcessInfo>());

        public Task<IReadOnlyList<RacSessionInfo>> GetSessionsAsync(
            RacConnectionParams parameters, Guid clusterId, Guid? infobaseId = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RacSessionInfo>>(
                infobaseId is Guid filter
                    ? Sessions.Where(s => s.InfobaseId == filter).ToList()
                    : Sessions);

        public Task<IReadOnlyList<RacConnectionInfo>> GetConnectionsAsync(
            RacConnectionParams parameters, Guid clusterId, Guid? infobaseId = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RacConnectionInfo>>(Array.Empty<RacConnectionInfo>());

        public Task<IReadOnlyList<RacLockInfo>> GetLocksAsync(
            RacConnectionParams parameters, Guid clusterId, Guid? infobaseId = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RacLockInfo>>(Array.Empty<RacLockInfo>());

        public Task<IReadOnlyList<RacInfobaseSummary>> GetInfobasesAsync(
            RacConnectionParams parameters, Guid clusterId, CancellationToken cancellationToken = default,
            TimeSpan? timeout = null)
            => Task.FromResult<IReadOnlyList<RacInfobaseSummary>>(new[]
            {
                new RacInfobaseSummary { InfobaseId = InfobaseA, Name = "База А" },
                new RacInfobaseSummary { InfobaseId = InfobaseB, Name = "База Б" },
            });

        public Task<IReadOnlyList<RacJobInfo>> GetJobsAsync(
            RacConnectionParams parameters, Guid clusterId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<bool> UpdateClusterAsync(
            RacConnectionParams parameters, Guid clusterId, RacClusterUpdate changes,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<bool> SetJobStateAsync(
            RacConnectionParams parameters, Guid clusterId, Guid jobId, RacJobAction action,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<bool> TerminateSessionAsync(
            RacConnectionParams parameters, Guid clusterId, Guid sessionId, Guid? processId = null,
            string? infobaseUser = null, string? infobasePassword = null,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<bool> DisconnectConnectionAsync(
            RacConnectionParams parameters, Guid clusterId, Guid connectionId, Guid? processId = null,
            string? infobaseUser = null, string? infobasePassword = null,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<bool> CreateInfobaseAsync(
            RacConnectionParams parameters, Guid clusterId, RacInfobaseCreateRequest request,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<bool> UpdateInfobaseAsync(
            RacConnectionParams parameters, Guid clusterId, Guid infobaseId,
            RacInfobaseUpdateRequest request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<bool> DropInfobaseAsync(
            RacConnectionParams parameters, Guid clusterId, Guid infobaseId,
            bool dropDatabase = false, string? infobaseUser = null,
            string? infobasePassword = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
    }
}
