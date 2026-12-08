using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Services.Governance;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Коллекция тестов, подменяющих глобальные статические хуки
/// <see cref="DangerousOperationGate.Interceptor"/> и
/// <see cref="GovernanceRoleInfoProvider.RoleTitleResolver"/>: подмена требует
/// последовательного выполнения (не параллельно с другими коллекциями), иначе
/// перехватчик одного теста повлияет на операции другого.
/// </summary>
[CollectionDefinition(Issue204GovernanceGateCollection.Name, DisableParallelization = true)]
public sealed class Issue204GovernanceGateCollection
{
    public const string Name = "Issue204GovernanceGate";
}

/// <summary>
/// Issue #204 «Удаление базы из кластера»: при блокировке операции правом учётной
/// записи пользователь видит понятную причину и указание, где выдать право, а НЕ
/// диалог с запросом логина/пароля администратора ИБ; в редакторе учётной записи
/// показывается назначенная роль.
/// </summary>
[Collection(Issue204GovernanceGateCollection.Name)]
public sealed class Issue204GovernanceGateTests
{
    private const string DenyMessage =
        "Недостаточно прав: требуется право «Опасные операции». Настройте его в окне " +
        "«Утилиты → Роли и права… · ПРО»: назначьте учётной записи роль с этим правом.";

    // -------------------------------------------------- (а) блокировка удаления базы

    [Fact]
    public async Task RacClient_DropInfobase_BlockedByGate_SurfacesReason()
    {
        // issue #204: при блокировке «DropServerInfobase» причина не теряется —
        // LastActionError заполняется gate.Message, выставляется признак
        // LastActionBlockedByPolicy (раньше метод молча возвращал false).
        var client = new RacClient(new NoopLogger());
        var previous = DangerousOperationGate.Interceptor;
        try
        {
            DangerousOperationGate.Interceptor = _ => OperationGateDecision.Deny(DenyMessage);

            var ok = await client.DropInfobaseAsync(
                new RacConnectionParams { Address = "localhost", Port = IRacClient.DefaultPort },
                Guid.NewGuid(), Guid.NewGuid());

            Assert.False(ok);
            Assert.True(client.LastActionBlockedByPolicy);
            Assert.False(string.IsNullOrWhiteSpace(client.LastActionError));
            Assert.Contains("Роли и права", client.LastActionError);
        }
        finally
        {
            DangerousOperationGate.Interceptor = previous;
        }
    }

    [Fact]
    public async Task DropSelectedInfobase_BlockedByPolicy_ShowsReason_WithoutCredentialsPrompt()
    {
        // issue #204: при блокировке правом (rac «infobase drop» вернул признак
        // LastActionBlockedByPolicy) пользователь видит понятную причину и указание,
        // где выдать право; диалог повтора с полями логина/пароля ИБ НЕ показывается.
        var client = new FakeRacClient { BlockDrop = true, BlockDropMessage = DenyMessage };
        var dialogs = new RecordingDialogs();
        var retryDialogShown = false;
        var vm = new ServerMonitorViewModel(
            client, dialogs,
            dropRetryDialog: (_, _, _) =>
            {
                retryDialogShown = true;
                return DropRetryResult.Cancel;
            });

        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();
        await vm.DropSelectedInfobaseAsync(dropDatabase: false);
        vm.Dispose();

        Assert.False(retryDialogShown,
            "диалог повтора с логином/паролем администратора ИБ показываться не должен");
        Assert.NotEmpty(dialogs.Warnings);
        Assert.Contains("Роли и права", dialogs.Warnings[0].message);
        Assert.False(string.IsNullOrWhiteSpace(vm.StatusText));
        // rac-метод вызывается (там сработал gate), но повтор с кредами не предлагается.
        Assert.Single(client.DropInfobaseCalls);
    }

    [Fact]
    public async Task DropSelectedInfobase_NotBlocked_StillCallsClient()
    {
        // Защита от регрессии: без блокировки правами удаление выполняется как прежде.
        var client = new FakeRacClient();
        var dialogs = new RecordingDialogs();
        var vm = new ServerMonitorViewModel(client, dialogs);

        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();
        await vm.DropSelectedInfobaseAsync(dropDatabase: false);
        vm.Dispose();

        Assert.Single(client.DropInfobaseCalls);
        Assert.Empty(dialogs.Warnings);
    }

    // -------------------------------------------------- (б) резолвер роли (публичный фолбэк)

    [Fact]
    public void GovernanceRoleInfoProvider_WithoutModule_ReturnsNull()
    {
        var previous = GovernanceRoleInfoProvider.RoleTitleResolver;
        try
        {
            GovernanceRoleInfoProvider.RoleTitleResolver = null;

            Assert.False(GovernanceRoleInfoProvider.IsActive);
            Assert.Null(GovernanceRoleInfoProvider.ResolveRoleTitle("semion"));
        }
        finally
        {
            GovernanceRoleInfoProvider.RoleTitleResolver = previous;
        }
    }

    [Fact]
    public void GovernanceRoleInfoProvider_WithResolver_ReturnsTitle_AndSwallowsErrors()
    {
        var previous = GovernanceRoleInfoProvider.RoleTitleResolver;
        try
        {
            GovernanceRoleInfoProvider.RoleTitleResolver =
                name => string.Equals(name, "semion", StringComparison.OrdinalIgnoreCase)
                    ? "Администратор"
                    : null;

            Assert.True(GovernanceRoleInfoProvider.IsActive);
            Assert.Equal("Администратор", GovernanceRoleInfoProvider.ResolveRoleTitle("semion"));
            Assert.Null(GovernanceRoleInfoProvider.ResolveRoleTitle("nobody"));
            Assert.Null(GovernanceRoleInfoProvider.ResolveRoleTitle(null));

            // Ошибка резолвера не ломает UI — «роль не определена».
            GovernanceRoleInfoProvider.RoleTitleResolver = _ => throw new InvalidOperationException("boom");
            Assert.Null(GovernanceRoleInfoProvider.ResolveRoleTitle("semion"));
        }
        finally
        {
            GovernanceRoleInfoProvider.RoleTitleResolver = previous;
        }
    }

#if !LINUX
    [Fact]
    public void ProfilesViewModel_AssignedRoleTitle_ReflectsResolverAndFallback()
    {
        // issue #204: редактор учётной записи (WPF-вьюмодель) показывает назначенную роль
        // при активном резолвере ПРО и «роль не назначена» без модуля.
        var root = Path.Combine(Path.GetTempPath(), "ws1c-i204-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var previous = GovernanceRoleInfoProvider.RoleTitleResolver;
        try
        {
            var service = new ProfileService(new NoopLogger(), root);
            service.EnsureInitialized();
            var vm = new ProfilesViewModel(service, new RecordingDialogs());

            GovernanceRoleInfoProvider.RoleTitleResolver = null;
            Assert.Equal(LocalizationManager.T("Profiles.RoleNotAssigned"), vm.AssignedRoleTitle);

            GovernanceRoleInfoProvider.RoleTitleResolver = _ => "Администратор";
            // Локализация в тестовой среде не загружена (T возвращает ключ) — проверяем,
            // что выбран путь «роль назначена» (формат с подстановкой имени роли).
            Assert.Equal(
                string.Format(LocalizationManager.T("Profiles.AssignedRoleFormat"), "Администратор"),
                vm.AssignedRoleTitle);
        }
        finally
        {
            GovernanceRoleInfoProvider.RoleTitleResolver = previous;
            try { Directory.Delete(root, recursive: true); } catch { /* временный каталог */ }
        }
    }
#endif

    // ===================== Fakes =====================

    private sealed class NoopLogger : IAppLogger
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    /// <summary>
    /// Минимальный фейк <see cref="IRacClient"/>: один кластер и одна база; фиксирует
    /// вызовы «infobase drop». <see cref="BlockDrop"/> имитирует блокировку операции
    /// правом учётной записи (issue #204): LastActionError + LastActionBlockedByPolicy.
    /// </summary>
    private sealed class FakeRacClient : IRacClient
    {
        public static readonly Guid ClusterId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public static readonly Guid InfobaseId = Guid.Parse("cccccccc-1111-2222-3333-444455556666");

        public List<(Guid clusterId, Guid infobaseId, bool dropDatabase)> DropInfobaseCalls { get; } = new();

        /// <summary>Имитировать блокировку «infobase drop» правом учётной записи.</summary>
        public bool BlockDrop { get; set; }

        /// <summary>Сообщение блокировки (в реальном клиенте — gate.Message).</summary>
        public string? BlockDropMessage { get; set; }

        public string LastActionError { get; private set; } = string.Empty;

        public bool LastActionBlockedByPolicy { get; private set; }

        public Task<IReadOnlyList<RacCluster>> GetClustersAsync(
            RacConnectionParams parameters, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RacCluster>>(new[]
            {
                new RacCluster { Id = ClusterId, Name = "Главный кластер", Port = 1541 }
            });

        public Task<RacClusterInfo?> GetClusterInfoAsync(
            RacConnectionParams parameters, Guid clusterId, CancellationToken cancellationToken = default)
            => Task.FromResult<RacClusterInfo?>(new RacClusterInfo { Name = "Главный кластер", HostName = "srv1", Port = 1541 });

        public Task<IReadOnlyList<RacProcessInfo>> GetProcessesAsync(
            RacConnectionParams parameters, Guid clusterId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RacProcessInfo>>(Array.Empty<RacProcessInfo>());

        public Task<IReadOnlyList<RacSessionInfo>> GetSessionsAsync(
            RacConnectionParams parameters, Guid clusterId, Guid? infobaseId = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RacSessionInfo>>(Array.Empty<RacSessionInfo>());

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
                new RacInfobaseSummary
                {
                    InfobaseId = InfobaseId,
                    Name = "Бухгалтерия",
                    Dbms = "MSSQLServer",
                    DbServer = "sql-01",
                    DbName = "buho"
                }
            });

        public Task<IReadOnlyList<RacJobInfo>> GetJobsAsync(
            RacConnectionParams parameters, Guid clusterId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RacJobInfo>>(Array.Empty<RacJobInfo>());

        public Task<bool> UpdateClusterAsync(
            RacConnectionParams parameters, Guid clusterId, RacClusterUpdate changes,
            CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<bool> SetJobStateAsync(
            RacConnectionParams parameters, Guid clusterId, Guid jobId, RacJobAction action,
            CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<bool> TerminateSessionAsync(
            RacConnectionParams parameters, Guid clusterId, Guid sessionId, Guid? processId = null,
            string? infobaseUser = null, string? infobasePassword = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<bool> DisconnectConnectionAsync(
            RacConnectionParams parameters, Guid clusterId, Guid connectionId, Guid? processId = null,
            string? infobaseUser = null, string? infobasePassword = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<bool> CreateInfobaseAsync(
            RacConnectionParams parameters, Guid clusterId, RacInfobaseCreateRequest request,
            CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<bool> UpdateInfobaseAsync(
            RacConnectionParams parameters, Guid clusterId, Guid infobaseId,
            RacInfobaseUpdateRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<bool> DropInfobaseAsync(
            RacConnectionParams parameters, Guid clusterId, Guid infobaseId,
            bool dropDatabase = false, string? infobaseUser = null,
            string? infobasePassword = null, CancellationToken cancellationToken = default)
        {
            DropInfobaseCalls.Add((clusterId, infobaseId, dropDatabase));
            if (BlockDrop)
            {
                LastActionError = BlockDropMessage ?? string.Empty;
                LastActionBlockedByPolicy = true;
                return Task.FromResult(false);
            }
            LastActionError = string.Empty;
            LastActionBlockedByPolicy = false;
            return Task.FromResult(true);
        }
    }

    private sealed class RecordingDialogs : IDialogService
    {
        public List<(string message, string title)> Warnings { get; } = new();

        public void ShowInfo(string message, string title = "") { }
        public void ShowWarning(string message, string title = "") => Warnings.Add((message, title));
        public void ShowError(string message, string title = "") { }
        public bool Confirm(string message, string title = "") => true;
        public string? OpenFileDialog(string title = "", string filter = "", string? initialDirectory = null) => null;
        public string? SaveFileDialog(string title = "", string defaultFileName = "", string filter = "", string? initialDirectory = null) => null;
        public string? OpenFolderDialog(string title = "", string? initialDirectory = null) => null;
    }
}
