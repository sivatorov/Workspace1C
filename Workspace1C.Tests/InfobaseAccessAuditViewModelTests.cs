using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты ViewModel окна «Аудит паролей и входов» (пункт 1 бесплатной редакции):
/// прогон с подменённым сервисом (COM недоступен в тестах), фильтры по уровню,
/// категории, базе и пользователю, сводка, честные оговорки о пропущенной проверке
/// «давно не входившие» и об ошибках чтения баз, экспорт CSV (UTF-8 BOM, заголовок,
/// строки «Проверка не выполнена»), отмена и недоступность на не-COM платформе.
/// </summary>
public sealed class InfobaseAccessAuditViewModelTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string? _previousDirectoryOverride;

    public InfobaseAccessAuditViewModelTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "w1c-access-audit-vm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _previousDirectoryOverride = FeatureDataStore.DirectoryOverride;
        FeatureDataStore.DirectoryOverride = _tempDir;
    }

    public void Dispose()
    {
        FeatureDataStore.DirectoryOverride = _previousDirectoryOverride;
        try { Directory.Delete(_tempDir, recursive: true); }
        catch { /* временный каталог мог остаться занят — не валим тест */ }
    }

    // ---------- Хелперы ----------

    private static Infobase FileBase(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Connection = new ConnectionSettings
        {
            Type = ConnectionType.File,
            FilePath = Path.Combine("C:", "bases", name)
        }
    };

    private static AccessAuditBaseResult BaseResult(
        Infobase infobase, bool success = true, string? error = null,
        bool staleDataAvailable = true, params AccessAuditFinding[] findings) => new()
    {
        InfobaseId = infobase.Id,
        InfobaseName = infobase.Name,
        Success = success,
        Error = error,
        UserCount = findings.Length,
        StaleLoginDataAvailable = staleDataAvailable,
        Findings = findings.ToList()
    };

    private static AccessAuditFinding Finding(
        Infobase infobase, string user, AccessAuditCategory category,
        AccessAuditSeverity severity = AccessAuditSeverity.Warning, string fullName = "") => new()
    {
        InfobaseId = infobase.Id,
        InfobaseName = infobase.Name,
        UserName = user,
        FullName = fullName,
        Category = category,
        Severity = severity,
        PasswordIsSet = category != AccessAuditCategory.Passwordless,
        ShowInList = category == AccessAuditCategory.VisibleInList,
        IsAdministrator = category == AccessAuditCategory.Administrator
    };

    private static InfobaseAccessAuditViewModel CreateVm(
        IEnumerable<Infobase> infobases,
        Func<IEnumerable<Infobase>, InfobaseAccessAuditOptions, IProgress<AccessAuditProgress>?, CancellationToken, Task<AccessAuditReport>> runner,
        Infobase? selected = null,
        bool? isSupported = true)
        => new(infobases, selected, runner, isSupported);

    private static Func<IEnumerable<Infobase>, InfobaseAccessAuditOptions, IProgress<AccessAuditProgress>?, CancellationToken, Task<AccessAuditReport>>
        Fixed(AccessAuditReport report, Action<InfobaseAccessAuditOptions>? onOptions = null) =>
        (_, options, _, _) =>
        {
            onOptions?.Invoke(options);
            return Task.FromResult(report);
        };

    // ---------- Выбор баз ----------

    [Fact]
    public void SelectedBase_IsCheckedInitially()
    {
        var a = FileBase("1", "БП");
        var b = FileBase("2", "ЗУП");
        var vm = CreateVm(new[] { a, b }, Fixed(new AccessAuditReport()), selected: b);

        var target = Assert.Single(vm.CheckedTargets);
        Assert.Equal("ЗУП", target.Name);
        Assert.Equal(1, vm.Targets.Count(r => r.IsChecked));
    }

    [Fact]
    public void Constructor_PopulatesTargets_ForBaseListAndCheckAll()
    {
        var vm = CreateVm(new[] { FileBase("1", "БП"), FileBase("2", "ЗУП") },
            Fixed(new AccessAuditReport()));

        // Список баз в окне берётся из Targets: без строк чеклист пуст и «Проверить»
        // всегда отвечает «отметьте хотя бы одну базу».
        Assert.Equal(2, vm.Targets.Count);
        vm.SetAllChecked(true);
        Assert.Equal(2, vm.CheckedTargets.Count);
        vm.SetAllChecked(false);
        Assert.Empty(vm.CheckedTargets);
    }

    [Fact]
    public async Task Run_NoCheckedBases_LogsMessageAndDoesNotCallRunner()
    {
        var called = false;
        var vm = CreateVm(new[] { FileBase("1", "БП") }, (b, o, p, ct) =>
        {
            called = true;
            return Task.FromResult(new AccessAuditReport());
        });

        await vm.RunAsync();

        Assert.False(called);
        Assert.Contains(LocalizationManager.T("AccessAudit.NoChecked"), vm.LogText);
        Assert.Empty(vm.Findings);
        Assert.False(vm.HasReportData);
    }

    // ---------- Прогон, сводка, честные оговорки ----------

    [Fact]
    public async Task Run_CollectsFindings_AndBuildsSummary()
    {
        var bp = FileBase("1", "БП");
        var zup = FileBase("2", "ЗУП");
        var report = new AccessAuditReport
        {
            Bases =
            {
                BaseResult(bp, true, null, true,
                    Finding(bp, "admin", AccessAuditCategory.Administrator, AccessAuditSeverity.High),
                    Finding(bp, "user1", AccessAuditCategory.Passwordless, AccessAuditSeverity.Warning)),
                BaseResult(zup, true, null, true,
                    Finding(zup, "old", AccessAuditCategory.StaleLogin, AccessAuditSeverity.Info))
            }
        };
        var vm = CreateVm(new[] { bp, zup }, Fixed(report));
        vm.SetAllChecked(true);

        await vm.RunAsync();

        Assert.Equal(3, vm.Findings.Count);
        Assert.True(vm.HasReportData);
        Assert.False(vm.HasStaleSkipped);
        Assert.Equal(string.Empty, vm.StaleSkippedText);
        Assert.Equal(
            string.Format(LocalizationManager.T("AccessAudit.Summary"), 3, 1, 1, 1, 2, 2),
            vm.SummaryText);
        Assert.Contains(LocalizationManager.T("AccessAudit.LogStart"), vm.LogText);
        Assert.Contains(string.Format(LocalizationManager.T("AccessAudit.LogDone"), 3), vm.LogText);
    }

    [Fact]
    public async Task Run_StaleLoginSkipped_ReportedInSummaryLogAndCsv()
    {
        var bp = FileBase("1", "БП");
        var report = new AccessAuditReport
        {
            Bases = { BaseResult(bp, true, null, staleDataAvailable: false) }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);
        vm.CheckStaleLogin = true;

        await vm.RunAsync();

        Assert.Empty(vm.Findings);
        Assert.True(vm.HasStaleSkipped);
        Assert.True(vm.HasReportData);
        Assert.Equal(
            string.Format(LocalizationManager.T("AccessAudit.StaleSkippedNote"), 1),
            vm.StaleSkippedText);
        Assert.Contains(
            string.Format(LocalizationManager.T("AccessAudit.LogStaleSkipped"), "БП"),
            vm.LogText);

        var csv = ExportToText(vm);
        Assert.Contains(LocalizationManager.T("AccessAudit.Cat.NotChecked"), csv);
        Assert.Contains(LocalizationManager.T("AccessAudit.Detail.StaleSkipped"), csv);
    }

    [Fact]
    public async Task Run_StaleLoginDataAvailable_NoSkippedNote()
    {
        var bp = FileBase("1", "БП");
        var report = new AccessAuditReport
        {
            Bases = { BaseResult(bp, true, null, staleDataAvailable: true) }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);
        vm.CheckStaleLogin = true;

        await vm.RunAsync();

        Assert.False(vm.HasStaleSkipped);
        Assert.Equal(string.Empty, vm.StaleSkippedText);
        Assert.DoesNotContain(LocalizationManager.T("AccessAudit.Cat.NotChecked"), ExportToText(vm));
    }

    [Fact]
    public async Task Run_StaleLoginDisabled_NoSkippedNote()
    {
        var bp = FileBase("1", "БП");
        var report = new AccessAuditReport
        {
            Bases = { BaseResult(bp, true, null, staleDataAvailable: false) }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);
        vm.CheckStaleLogin = false;

        await vm.RunAsync();

        Assert.False(vm.HasStaleSkipped);
        Assert.Equal(string.Empty, vm.StaleSkippedText);
        Assert.DoesNotContain(
            LocalizationManager.T("AccessAudit.Cat.NotChecked"), ExportToText(vm));
    }

    [Fact]
    public async Task Run_BaseReadError_LoggedAndExported()
    {
        var bp = FileBase("1", "БП");
        var report = new AccessAuditReport
        {
            Bases = { BaseResult(bp, success: false, error: "нет доступа", staleDataAvailable: false) }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);

        await vm.RunAsync();

        Assert.Empty(vm.Findings);
        Assert.True(vm.HasReportData);
        Assert.False(vm.HasStaleSkipped);
        Assert.Contains(
            string.Format(LocalizationManager.T("AccessAudit.LogBaseError"), "БП", "нет доступа"),
            vm.LogText);

        var csv = ExportToText(vm);
        Assert.Contains(LocalizationManager.T("AccessAudit.Cat.NotChecked"), csv);
        Assert.Contains(
            string.Format(LocalizationManager.T("AccessAudit.Detail.BaseReadError"), "нет доступа"),
            csv);
    }

    [Fact]
    public async Task Run_PassesOptionsToRunner_AndSavesThem()
    {
        InfobaseAccessAuditOptions? seen = null;
        var vm = CreateVm(new[] { FileBase("1", "БП") },
            Fixed(new AccessAuditReport(), o => seen = o));
        vm.SetAllChecked(true);
        vm.StaleDaysText = "30";
        vm.AdminRolesText = "Роль1, Роль2";

        await vm.RunAsync();

        Assert.NotNull(seen);
        Assert.Equal(30, seen!.StaleDays);
        Assert.Equal(new[] { "Роль1", "Роль2" }, seen.AdminRoles);
        var saved = InfobaseAccessAuditStore.Load();
        Assert.Equal(30, saved.StaleDays);
    }

    // ---------- Фильтры ----------

    [Fact]
    public async Task Filters_BySeverityCategoryBaseAndUser()
    {
        var bp = FileBase("1", "БП");
        var zup = FileBase("2", "ЗУП");
        var report = new AccessAuditReport
        {
            Bases =
            {
                BaseResult(bp, true, null, true,
                    Finding(bp, "admin", AccessAuditCategory.Administrator, AccessAuditSeverity.High, "Иванов Иван"),
                    Finding(bp, "user1", AccessAuditCategory.Passwordless, AccessAuditSeverity.Warning, "Петров Пётр")),
                BaseResult(zup, true, null, true,
                    Finding(zup, "admin", AccessAuditCategory.VisibleInList, AccessAuditSeverity.High, "Иванов Иван"))
            }
        };
        var vm = CreateVm(new[] { bp, zup }, Fixed(report));
        vm.SetAllChecked(true);
        await vm.RunAsync();
        Assert.Equal(3, vm.Findings.Count);

        // Уровень: индекс 1 — «Высокий».
        vm.SeverityFilterIndex = 1;
        Assert.Equal(2, vm.Findings.Count);
        Assert.All(vm.Findings, r => Assert.Equal(AccessAuditSeverity.High, r.Severity));

        // Категория: All + порядок enum (Passwordless=1, Administrator=2, ...).
        vm.CategoryFilterIndex = 2;
        Assert.Single(vm.Findings);
        Assert.All(vm.Findings, r => Assert.Equal(AccessAuditCategory.Administrator, r.Category));
        vm.CategoryFilterIndex = 0;

        // База: All + базы по алфавиту (БП, ЗУП).
        var zupIndex = vm.BaseFilterOptions.IndexOf("ЗУП");
        Assert.True(zupIndex > 0);
        vm.BaseFilterIndex = zupIndex;
        // Уровень «Высокий» остаётся: у ЗУП одна находка (администратор в списке выбора).
        Assert.Single(vm.Findings);
        Assert.All(vm.Findings, r => Assert.Equal("ЗУП", r.InfobaseName));
        vm.BaseFilterIndex = 0;

        // Пользователь: по имени и по полному имени (фильтры сброшены).
        vm.SeverityFilterIndex = 0;
        vm.SearchText = "user1";
        Assert.Single(vm.Findings);
        Assert.Equal("user1", vm.Findings[0].UserName);
        vm.SearchText = "Иванов";
        Assert.Equal(2, vm.Findings.Count);
        vm.SearchText = "нет-такого";
        Assert.Empty(vm.Findings);
        vm.SearchText = string.Empty;
        Assert.Equal(3, vm.Findings.Count);
    }

    // ---------- CSV ----------

    [Fact]
    public async Task ExportCsv_WritesUtf8BomHeaderAndFindingRows()
    {
        var bp = FileBase("1", "БП");
        var report = new AccessAuditReport
        {
            Bases =
            {
                BaseResult(bp, true, null, true,
                    Finding(bp, "admin", AccessAuditCategory.Administrator, AccessAuditSeverity.High, "Иванов Иван"),
                    Finding(bp, "user1", AccessAuditCategory.Passwordless, AccessAuditSeverity.Warning))
            }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);
        await vm.RunAsync();

        var path = Path.Combine(_tempDir, "audit.csv");
        vm.ExportCsv(path);

        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length >= 3);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);

        var lines = File.ReadAllLines(path, Encoding.UTF8);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith(LocalizationManager.T("AccessAudit.ColBase") + ";", lines[0]);
        Assert.Contains("admin", lines[1]);
        Assert.Contains("user1", lines[2]);
        Assert.DoesNotContain(LocalizationManager.T("AccessAudit.Cat.NotChecked"), lines[1] + lines[2]);
    }

    // ---------- Платформа и отмена ----------

    [Fact]
    public async Task Run_WhenNotSupported_DoesNotCallRunner()
    {
        var called = false;
        var vm = CreateVm(new[] { FileBase("1", "БП") }, (b, o, p, ct) =>
        {
            called = true;
            return Task.FromResult(new AccessAuditReport());
        }, isSupported: false);
        vm.SetAllChecked(true);

        Assert.False(vm.IsSupported);
        Assert.False(vm.CanRun);

        await vm.RunAsync();

        Assert.False(called);
        Assert.Empty(vm.Findings);
    }

    [Fact]
    public async Task Run_Cancel_StopsGracefullyAndLogsCancelled()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = CreateVm(new[] { FileBase("1", "БП") },
            async (b, o, p, ct) =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, ct);
                return new AccessAuditReport();
            });
        vm.SetAllChecked(true);

        var run = vm.RunAsync();
        await started.Task;
        Assert.True(vm.IsBusy);

        vm.Cancel();
        await run;

        Assert.False(vm.IsBusy);
        Assert.Contains(LocalizationManager.T("AccessAudit.LogCancelled"), vm.LogText);
        Assert.Empty(vm.Findings);
        Assert.False(vm.HasReportData);
    }

    // ---------- Вспомогательное ----------

    private string ExportToText(InfobaseAccessAuditViewModel vm)
    {
        var path = Path.Combine(_tempDir, "report-" + Guid.NewGuid().ToString("N") + ".csv");
        vm.ExportCsv(path);
        return File.ReadAllText(path, Encoding.UTF8);
    }
}
