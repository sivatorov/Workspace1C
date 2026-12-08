using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #205 «Попап при удалении базы из кластера»: при удалении базы из кластера
/// показывается модальное блокирующее окно прогресса с текстовым описанием текущего
/// действия. ViewModel сообщает шаги через контракт <see cref="IInfobaseDropProgress"/>
/// (колбэк-фабрика из окна монитора, чтобы VM оставалась тестируемой), закрывает окно
/// по завершении операции (успех/ошибка/отмена) и не падает без колбэка (прежнее
/// поведение). Здесь проверяется контракт VM и наличие ключей локализации;
/// сами окна WPF/Avalonia используют те же ключи и реализуют контракт.
/// </summary>
public sealed class Issue205DropProgressTests
{
    private const string TitleKey = "ServerMonitor.Infobase.Drop.Progress.Title";
    private const string PrepareKey = "ServerMonitor.Infobase.Drop.Progress.Prepare";
    private const string ReleaseKey = "ServerMonitor.Infobase.Drop.Progress.ReleaseSessions";
    private const string BlockKey = "ServerMonitor.Infobase.Drop.Progress.BlockJobs";
    private const string DroppingKey = "ServerMonitor.Infobase.Drop.Progress.Dropping";
    private const string RefreshKey = "ServerMonitor.Infobase.Drop.Progress.Refresh";

    // ===================== VM: контракт прогресса =====================

    [Fact]
    public async Task DropSelectedInfobase_WithProgress_ReportsSteps_AndClosesScope()
    {
        // Успешное удаление с заданным колбэком прогресса: VM один раз создаёт
        // область прогресса, сообщает шаги (подготовка → снятие сеансов → удаление →
        // обновление) и закрывает окно по завершении.
        var client = new FakeRacClient();
        var dialogs = new RecordingDialogs();
        var progress = new RecordingProgress();
        var factoryCalls = 0;
        var vm = new ServerMonitorViewModel(client, dialogs,
            dropProgress: () =>
            {
                factoryCalls++;
                return progress;
            });
        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();

        await vm.DropSelectedInfobaseAsync(dropDatabase: false);
        vm.Dispose();

        Assert.Equal(1, factoryCalls);
        Assert.Equal(1, progress.CloseCount);
        Assert.Single(client.DropInfobaseCalls);
        // В тестовой среде LocalizationManager не инициализирован — T() возвращает
        // ключ, поэтому шаги сравниваются с ключами.
        Assert.Equal(PrepareKey, progress.Steps.First());
        Assert.Contains(ReleaseKey, progress.Steps);
        Assert.Contains(DroppingKey, progress.Steps);
        Assert.Equal(RefreshKey, progress.Steps.Last());
    }

    [Fact]
    public async Task DropSelectedInfobase_WithProgress_ReportsBlockAndReleaseSteps_OnRetry()
    {
        // Повтор с галочкой «Установить блокировку регламентных заданий» и «Завершить
        // сеансы»: окно прогресса показывает шаги блокировки регламентных заданий и
        // снятия сеансов (порядок и наличие ключей проверяются).
        var client = new FakeRacClient
        {
            DropInfobaseFailuresLeft = 1,
            DropInfobaseFailureError = "rac: информационная база используется активными сеансами"
        };
        var dialogs = new RecordingDialogs();
        var progress = new RecordingProgress();
        var vm = new ServerMonitorViewModel(client, dialogs,
            dropRetryDialog: (_, _, _) =>
                new DropRetryResult(true, "ИБ-админ", "секрет",
                    TerminateSessions: true, BlockScheduledJobs: true),
            dropProgress: () => progress);
        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();

        await vm.DropSelectedInfobaseAsync(dropDatabase: false);
        vm.Dispose();

        Assert.Contains(BlockKey, progress.Steps);
        Assert.Contains(ReleaseKey, progress.Steps);
        Assert.Contains(DroppingKey, progress.Steps);
        Assert.Equal(1, progress.CloseCount);
        // Второй (повторный) «infobase drop» выполнен — операция дошла до успеха.
        Assert.Equal(2, client.DropInfobaseCalls.Count);
    }

    [Fact]
    public async Task DropSelectedInfobase_WithoutProgress_BehavesAsBefore()
    {
        // Регрессионная защита: без колбэка прогресса (тесты/окно без поддержки)
        // удаление выполняется как прежде, без исключений и без окна.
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
        Assert.NotEmpty(vm.StatusText);
    }

    [Fact]
    public async Task DropSelectedInfobase_ProgressClosedOnFailureCancel()
    {
        // Ошибка удаления и «Отмена» в диалоге повтора: окно прогресса всё равно
        // закрывается (finally), блокировка с окна монитора снимается.
        var client = new FakeRacClient
        {
            DropInfobaseFailuresLeft = 5,
            DropInfobaseFailureError = "rac: ошибка удаления"
        };
        var dialogs = new RecordingDialogs();
        var progress = new RecordingProgress();
        var vm = new ServerMonitorViewModel(client, dialogs,
            dropRetryDialog: (_, _, _) => DropRetryResult.Cancel,
            dropProgress: () => progress);
        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();

        await vm.DropSelectedInfobaseAsync(dropDatabase: false);
        vm.Dispose();

        Assert.Equal(1, progress.CloseCount);
        Assert.Equal(RefreshKey, progress.Steps.Last());
    }

    [Fact]
    public async Task DropSelectedInfobase_ProgressFactoryThrows_OperationProceeds()
    {
        // Ошибка создания окна прогресса не должна ронять операцию удаления:
        // удаление выполняется без окна.
        var client = new FakeRacClient();
        var dialogs = new RecordingDialogs();
        var vm = new ServerMonitorViewModel(client, dialogs,
            dropProgress: () => throw new InvalidOperationException("не удалось создать окно"));
        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();

        await vm.DropSelectedInfobaseAsync(dropDatabase: false);
        vm.Dispose();

        Assert.Single(client.DropInfobaseCalls);
        Assert.Empty(dialogs.Warnings);
    }

    [Fact]
    public async Task DropSelectedInfobase_ProgressReportThrows_OperationProceeds_AndCloses()
    {
        // Ошибка отображения шага прогресса не должна ронять операцию: удаление
        // выполняется, окно всё равно закрывается.
        var client = new FakeRacClient();
        var dialogs = new RecordingDialogs();
        var progress = new RecordingProgress { ThrowOnReport = true };
        var vm = new ServerMonitorViewModel(client, dialogs,
            dropProgress: () => progress);
        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();

        await vm.DropSelectedInfobaseAsync(dropDatabase: false);
        vm.Dispose();

        Assert.Single(client.DropInfobaseCalls);
        Assert.Equal(1, progress.CloseCount);
    }

    [Fact]
    public async Task DropSelectedInfobase_NoSelection_DoesNotCreateProgress()
    {
        // Нет выбранной базы — операция выходит сразу, окно прогресса не создаётся.
        var client = new FakeRacClient();
        var dialogs = new RecordingDialogs();
        var factoryCalls = 0;
        var vm = new ServerMonitorViewModel(client, dialogs,
            dropProgress: () =>
            {
                factoryCalls++;
                return new RecordingProgress();
            });
        await vm.ConnectAsync();

        await vm.DropSelectedInfobaseAsync(dropDatabase: false);
        vm.Dispose();

        Assert.Equal(0, factoryCalls);
        Assert.Empty(client.DropInfobaseCalls);
    }

    // ===================== Оптимистичное удаление из списка (пожелания 2 и 3) =====================

    [Fact]
    public async Task DropSelectedInfobase_Success_RemovesRowFromList_BeforeProgressClose()
    {
        // issue #205, пожелание 2: при УСПЕШНОМ удалении строка базы исчезает из списка
        // «Базы» ДО закрытия окна прогресса (оптимистичное локальное удаление) — иначе
        // пользователь видел «диалог исчез, а база на месте».
        var client = new FakeRacClient();
        var dialogs = new RecordingDialogs();
        ServerMonitorViewModel? vm = null;
        var progress = new RecordingProgress { OnCloseProbe = () => vm!.Infobases.Count };
        vm = new ServerMonitorViewModel(client, dialogs, dropProgress: () => progress);
        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();
        Assert.Single(vm.Infobases);

        await vm.DropSelectedInfobaseAsync(dropDatabase: false);

        // К моменту закрытия окна прогресса список уже без удалённой базы.
        Assert.Equal(0, progress.ProbedCountAtClose);
        Assert.Empty(vm.Infobases);
        Assert.False(vm.HasInfobases);
        Assert.Null(vm.SelectedInfobase);
        // Статус «База удалена» сохранён.
        Assert.Contains("ServerMonitor.Infobase.Status.DroppedFormat", vm.StatusText);
        vm.Dispose();
    }

    [Fact]
    public async Task DropSelectedInfobase_Success_DoesNotReloadInfobaseSummaryList()
    {
        // issue #205, пожелание 3: удаление отражается ЛОКАЛЬНО — полного перечитывания
        // «infobase summary list» (GetInfobasesAsync) ради этого НЕ выполняется.
        var client = new FakeRacClient();
        var dialogs = new RecordingDialogs();
        var vm = new ServerMonitorViewModel(client, dialogs);
        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();

        var callsBefore = client.GetInfobasesCalls;
        await vm.DropSelectedInfobaseAsync(dropDatabase: false);

        Assert.Equal(callsBefore, client.GetInfobasesCalls);
        Assert.Empty(vm.Infobases);
        vm.Dispose();
    }

    [Fact]
    public async Task DropSelectedInfobase_Failure_StillRefreshes_AndKeepsRow()
    {
        // Контроль к пожеланию 3: при НЕУСПЕХЕ/отмене список НЕ меняется, а состояние
        // перечитывается как прежде (Refresh → GetInfobasesAsync).
        var client = new FakeRacClient
        {
            DropInfobaseFailuresLeft = 5,
            DropInfobaseFailureError = "rac: ошибка удаления"
        };
        var dialogs = new RecordingDialogs();
        var vm = new ServerMonitorViewModel(client, dialogs,
            dropRetryDialog: (_, _, _) => DropRetryResult.Cancel);
        await vm.ConnectAsync();
        await vm.LoadClusterDataAsync(FakeRacClient.ClusterId);
        vm.SelectedInfobase = vm.Infobases.Single();

        var callsBefore = client.GetInfobasesCalls;
        await vm.DropSelectedInfobaseAsync(dropDatabase: false);

        Assert.True(client.GetInfobasesCalls > callsBefore,
            "при неуспехе состояние перечитывается (Refresh), как прежде");
        Assert.Single(vm.Infobases);
        vm.Dispose();
    }

    // ===================== Постоянные рамки списков (пожелание 1) =====================

    [Fact]
    public void ServerMonitorWindow_Lists_HavePermanentBorders_WpfAvaloniaParity()
    {
        // issue #205, пожелание 1: рамки списков «Сервера»/«Базы» и таблиц вкладок —
        // ПОСТОЯННЫ (видны всегда), а не только во время диалога прогресса. Раньше
        // WPF-разметка ссылалась на несуществующий ресурс «BorderBrush», поэтому рамка
        // появлялась лишь в disabled-состоянии окна.
        var xaml = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.xaml"));
        // Несуществующий ресурс-ключ больше не используется — рамка берётся из BorderBrushColor.
        Assert.DoesNotContain("DynamicResource BorderBrush}", xaml, StringComparison.Ordinal);
        Assert.Contains(
            "BorderBrush=\"{DynamicResource BorderBrushColor}\" BorderThickness=\"1\"",
            xaml, StringComparison.Ordinal);
        // Таблицы вкладок (DataGrid) больше не безрамные (BorderThickness="0" → "1").
        Assert.DoesNotContain("BorderThickness=\"0\"", xaml, StringComparison.Ordinal);

        // Паритет Avalonia: постоянные рамки списков/таблиц применяются и в коде окна,
        // цвет — BorderBrushColor (как у WPF).
        var avalonia = ReadProjectFile(Path.Combine("Workspace1C", "Views", "ServerMonitorWindow.Avalonia.cs"));
        Assert.Contains("ApplyPermanentBorder", avalonia, StringComparison.Ordinal);
        Assert.Contains("ApplyPermanentTableBorder", avalonia, StringComparison.Ordinal);
        Assert.Contains("\"BorderBrushColor\"", avalonia, StringComparison.Ordinal);

        // Паритет темы Avalonia: область данных вкладок обведена рамкой BorderBrushColor.
        var theme = ReadProjectFile(Path.Combine("Workspace1C", "Themes", "Controls.axaml"));
        Assert.Contains("BorderBrushColor", theme, StringComparison.Ordinal);
    }

    // ===================== Локализация =====================

    [Theory]
    [InlineData("ru.json")]
    [InlineData("en.json")]
    public void Localization_HasDropProgressKeys_InBothLanguages(string fileName)
    {
        var strings = LoadStrings(fileName);
        foreach (var key in new[]
                 {
                     TitleKey, PrepareKey, ReleaseKey, BlockKey, DroppingKey, RefreshKey
                 })
        {
            Assert.True(strings.TryGetValue(key, out var value), $"{fileName}: нет ключа {key}");
            Assert.False(string.IsNullOrWhiteSpace(value), $"{fileName}: пустой ключ {key}");
            Assert.NotEqual(key, value);
        }
    }

    [Fact]
    public void Localization_DropProgressKeys_MatchInBothLanguages()
    {
        // Паритет наборов ключей ru/en (страховка от рассинхронизации словарей).
        var ru = LoadStrings("ru.json");
        var en = LoadStrings("en.json");
        var ruKeys = ru.Keys.Where(k => k.StartsWith("ServerMonitor.Infobase.Drop.Progress.", StringComparison.Ordinal));
        var enKeys = en.Keys.Where(k => k.StartsWith("ServerMonitor.Infobase.Drop.Progress.", StringComparison.Ordinal));
        Assert.Equal(ruKeys.OrderBy(k => k), enKeys.OrderBy(k => k));
    }

    [Fact]
    public void ProgressWindows_ImplementContract_AndUseTitleKey()
    {
        // Паритет WPF/Avalonia: оба окна реализуют IInfobaseDropProgress и берут
        // заголовок из ключа локализации.
        foreach (var file in new[]
                 {
                     Path.Combine("Workspace1C", "Views", "InfobaseDropProgressWindow.cs"),
                     Path.Combine("Workspace1C", "Views", "InfobaseDropProgressWindow.Avalonia.cs")
                 })
        {
            var source = ReadProjectFile(file);
            Assert.Contains("IInfobaseDropProgress", source, StringComparison.Ordinal);
            Assert.Contains(TitleKey, source, StringComparison.Ordinal);
        }
    }

    // ===================== Вспомогательное =====================

    private static Dictionary<string, string> LoadStrings(string fileName)
    {
        var json = ReadProjectFile(Path.Combine("Workspace1C", "Localization", "Languages", fileName));
        using var doc = JsonDocument.Parse(json);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in doc.RootElement.GetProperty("strings").EnumerateObject())
            map[property.Name] = property.Value.GetString() ?? string.Empty;
        return map;
    }

    private static string ReadProjectFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null &&
               !File.Exists(Path.Combine(dir.FullName, "Workspace1C", "Views", "ServerMonitorWindow.xaml.cs")))
            dir = dir.Parent;
        Assert.True(dir is not null, "Корень репозитория не найден из тестового каталога.");
        var fullPath = Path.Combine(dir!.FullName, relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }

    /// <summary>Заглушка области прогресса: записывает шаги и число закрытий.</summary>
    private sealed class RecordingProgress : IInfobaseDropProgress
    {
        public List<string> Steps { get; } = new();
        public int CloseCount { get; private set; }
        public bool ThrowOnReport { get; set; }

        /// <summary>Пробник состояния списка на момент закрытия окна (issue #205, пожелание 2).</summary>
        public Func<int>? OnCloseProbe { get; set; }

        /// <summary>Число строк баз, зафиксированное в момент закрытия (null — пробник не задан).</summary>
        public int? ProbedCountAtClose { get; private set; }

        public void Report(string step)
        {
            if (ThrowOnReport)
                throw new InvalidOperationException("ошибка отображения прогресса");
            Steps.Add(step);
        }

        public void Close()
        {
            ProbedCountAtClose = OnCloseProbe?.Invoke();
            CloseCount++;
        }
    }

    /// <summary>
    /// Минимальный фейк <see cref="IRacClient"/>: один кластер и одна база; фиксирует
    /// вызовы «infobase drop» и позволяет имитировать неудачу удаления (для проверки
    /// повтора с подготовительными шагами).
    /// </summary>
    private sealed class FakeRacClient : IRacClient
    {
        public static readonly Guid ClusterId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public static readonly Guid InfobaseId = Guid.Parse("cccccccc-1111-2222-3333-444455556666");

        public List<(Guid clusterId, Guid infobaseId, bool dropDatabase)> DropInfobaseCalls { get; } = new();

        /// <summary>Число «infobase drop», которые должны упасть (до успешной попытки).</summary>
        public int DropInfobaseFailuresLeft { get; set; }

        /// <summary>Текст ошибки неудачного «infobase drop».</summary>
        public string DropInfobaseFailureError { get; set; } = string.Empty;

        public string LastActionError { get; private set; } = string.Empty;

        public bool LastActionBlockedByPolicy => false;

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

        /// <summary>Число вызовов «infobase summary list» (issue #205, пожелание 3).</summary>
        public int GetInfobasesCalls { get; private set; }

        public Task<IReadOnlyList<RacInfobaseSummary>> GetInfobasesAsync(
            RacConnectionParams parameters, Guid clusterId, CancellationToken cancellationToken = default,
            TimeSpan? timeout = null)
        {
            GetInfobasesCalls++;
            return Task.FromResult<IReadOnlyList<RacInfobaseSummary>>(new[]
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
        }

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
            if (DropInfobaseFailuresLeft > 0)
            {
                DropInfobaseFailuresLeft--;
                LastActionError = DropInfobaseFailureError;
                return Task.FromResult(false);
            }
            LastActionError = string.Empty;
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
