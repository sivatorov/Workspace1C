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
/// Тесты ViewModel окна «Права пользователя» (пункт 4 бесплатной редакции): прогон
/// с подменённым сервисом (COM недоступен в тестах), сбор пользователей и ролей,
/// сравнение ролей двух пользователей, фильтр по пользователю/роли, сводка, экспорт
/// CSV (UTF-8 BOM, заголовок, строки пользователей и блок сравнения), честная
/// строка ошибки чтения базы, недоступность на не-COM платформе и отмена.
/// </summary>
public sealed class UserRightsViewModelTests : IDisposable
{
    private readonly string _tempDir;

    public UserRightsViewModelTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "w1c-user-rights-vm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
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

    private static UserRightsUser User(string name, params string[] roles) => new()
    {
        Name = name,
        FullName = name,
        Roles = roles.ToList()
    };

    private static UserRightsBaseResult BaseResult(
        Infobase infobase, bool success = true, string? error = null, params UserRightsUser[] users) => new()
    {
        InfobaseId = infobase.Id,
        InfobaseName = infobase.Name,
        Success = success,
        Error = error,
        UserCount = users.Length,
        Users = users.ToList()
    };

    private static UserRightsViewModel CreateVm(
        IEnumerable<Infobase> infobases,
        Func<IEnumerable<Infobase>, IProgress<UserRightsProgress>?, CancellationToken, Task<UserRightsReport>> runner,
        Infobase? selected = null,
        bool? isSupported = true)
        => new(infobases, selected, runner, isSupported);

    private static Func<IEnumerable<Infobase>, IProgress<UserRightsProgress>?, CancellationToken, Task<UserRightsReport>>
        Fixed(UserRightsReport report) =>
        (_, _, _) => Task.FromResult(report);

    // ---------- Выбор баз ----------

    [Fact]
    public void SelectedBase_IsCheckedInitially()
    {
        var a = FileBase("1", "БП");
        var b = FileBase("2", "ЗУП");
        var vm = CreateVm(new[] { a, b }, Fixed(new UserRightsReport()), selected: b);

        var target = Assert.Single(vm.CheckedTargets);
        Assert.Equal("ЗУП", target.Name);
    }

    [Fact]
    public void Constructor_PopulatesTargets_ForBaseListAndCheckAll()
    {
        var vm = CreateVm(new[] { FileBase("1", "БП"), FileBase("2", "ЗУП") },
            Fixed(new UserRightsReport()));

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
        var vm = CreateVm(new[] { FileBase("1", "БП") }, (_, _, _) =>
        {
            called = true;
            return Task.FromResult(new UserRightsReport());
        });

        await vm.RunAsync();

        Assert.False(called);
        Assert.Contains(LocalizationManager.T("UserRights.NoChecked"), vm.LogText);
        Assert.Empty(vm.Rows);
        Assert.False(vm.HasData);
    }

    // ---------- Прогон, сводка, честные оговорки ----------

    [Fact]
    public async Task Run_CollectsUsersAndRoles_AndBuildsSummary()
    {
        var bp = FileBase("1", "БП");
        var zup = FileBase("2", "ЗУП");
        var report = new UserRightsReport
        {
            Bases =
            {
                BaseResult(bp, true, null,
                    User("admin", "ПолныеПрава", "Пользователь"),
                    User("user1", "Пользователь")),
                BaseResult(zup, true, null,
                    User("admin", "Пользователь"))
            }
        };
        var vm = CreateVm(new[] { bp, zup }, Fixed(report));
        vm.SetAllChecked(true);

        await vm.RunAsync();

        Assert.Equal(3, vm.Rows.Count);
        Assert.True(vm.HasData);
        Assert.True(vm.CanExport);
        Assert.Equal(
            string.Format(LocalizationManager.T("UserRights.Summary"), 3, 2, 2),
            vm.SummaryText);
        Assert.Contains(LocalizationManager.T("UserRights.LogStart"), vm.LogText);
        Assert.Contains(string.Format(LocalizationManager.T("UserRights.LogDone"), 3), vm.LogText);
    }

    [Fact]
    public async Task Run_BaseReadError_LoggedAndExported()
    {
        var bp = FileBase("1", "БП");
        var report = new UserRightsReport
        {
            Bases = { BaseResult(bp, success: false, error: "нет доступа") }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);

        await vm.RunAsync();

        Assert.Empty(vm.Rows);
        Assert.True(vm.HasData);
        Assert.Contains(
            string.Format(LocalizationManager.T("UserRights.LogBaseError"), "БП", "нет доступа"),
            vm.LogText);

        var csv = ExportToText(vm);
        Assert.Contains(
            string.Format(LocalizationManager.T("UserRights.Detail.BaseReadError"), "нет доступа"),
            csv);
    }

    // ---------- Сравнение двух пользователей ----------

    [Fact]
    public async Task Comparison_DefaultSelectsFirstTwoUsers_AndComputesDiff()
    {
        var bp = FileBase("1", "БП");
        var report = new UserRightsReport
        {
            Bases =
            {
                BaseResult(bp, true, null,
                    User("admin", "ПолныеПрава", "Пользователь"),
                    User("user1", "Пользователь", "Чтение"))
            }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);

        await vm.RunAsync();

        Assert.Equal(0, vm.UserAIndex);
        Assert.Equal(1, vm.UserBIndex);
        Assert.True(vm.HasComparison);
        Assert.NotNull(vm.Comparison);
        Assert.Equal(new[] { "Пользователь" }, vm.Comparison!.Common);
        Assert.Equal(new[] { "ПолныеПрава" }, vm.Comparison.LeftOnly);
        Assert.Equal(new[] { "Чтение" }, vm.Comparison.RightOnly);
        Assert.False(vm.Comparison.Identical);
        Assert.Equal(
            string.Format(LocalizationManager.T("UserRights.DiffCount"), 1, 1),
            vm.ComparisonSummary);
        Assert.Contains(LocalizationManager.T("UserRights.CommonLabel"), vm.CommonText);
        Assert.Contains(LocalizationManager.T("UserRights.LeftOnlyLabel"), vm.LeftOnlyText);
        Assert.Contains(LocalizationManager.T("UserRights.RightOnlyLabel"), vm.RightOnlyText);
    }

    [Fact]
    public async Task Comparison_WhenSelectionChanges_Recomputes()
    {
        var bp = FileBase("1", "БП");
        var report = new UserRightsReport
        {
            Bases =
            {
                BaseResult(bp, true, null,
                    User("admin", "ПолныеПрава", "Пользователь"),
                    User("user1", "Пользователь", "Чтение"))
            }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);
        await vm.RunAsync();

        // Сравнение пользователя с самим собой — наборы совпадают.
        vm.UserBIndex = 0;

        Assert.True(vm.Comparison!.Identical);
        Assert.Equal(LocalizationManager.T("UserRights.Identical"), vm.ComparisonSummary);
    }

    [Fact]
    public async Task Run_SingleUser_ComparisonIsItself()
    {
        var bp = FileBase("1", "БП");
        var report = new UserRightsReport
        {
            Bases = { BaseResult(bp, true, null, User("admin", "ПолныеПрава")) }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);

        await vm.RunAsync();

        Assert.Single(vm.UserChoices);
        Assert.Equal(0, vm.UserAIndex);
        Assert.Equal(0, vm.UserBIndex);
        Assert.True(vm.HasComparison);
        Assert.True(vm.Comparison!.Identical);
    }

    [Fact]
    public async Task UserChoices_IncludeBase_WhenMultipleBases()
    {
        var bp = FileBase("1", "БП");
        var zup = FileBase("2", "ЗУП");
        var report = new UserRightsReport
        {
            Bases =
            {
                BaseResult(bp, true, null, User("admin", "Пользователь")),
                BaseResult(zup, true, null, User("admin", "Пользователь"))
            }
        };
        var vm = CreateVm(new[] { bp, zup }, Fixed(report));
        vm.SetAllChecked(true);

        await vm.RunAsync();

        Assert.Equal(2, vm.UserChoices.Count);
        Assert.Contains(vm.UserChoices, c => c.Contains("БП"));
        Assert.Contains(vm.UserChoices, c => c.Contains("ЗУП"));
    }

    // ---------- Фильтр ----------

    [Fact]
    public async Task Filter_ByUserOrRole()
    {
        var bp = FileBase("1", "БП");
        var report = new UserRightsReport
        {
            Bases =
            {
                BaseResult(bp, true, null,
                    User("admin", "ПолныеПрава", "Пользователь"),
                    User("user1", "Чтение"))
            }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);
        await vm.RunAsync();
        Assert.Equal(2, vm.Rows.Count);

        vm.SearchText = "user1";
        Assert.Single(vm.Rows);
        Assert.Equal("user1", vm.Rows[0].UserName);

        vm.SearchText = "Чтение";
        Assert.Single(vm.Rows);
        Assert.Equal("user1", vm.Rows[0].UserName);

        vm.SearchText = "нет-такого";
        Assert.Empty(vm.Rows);

        vm.SearchText = string.Empty;
        Assert.Equal(2, vm.Rows.Count);
    }

    // ---------- CSV ----------

    [Fact]
    public async Task ExportCsv_WritesUtf8BomHeaderUserRowsAndComparison()
    {
        var bp = FileBase("1", "БП");
        var report = new UserRightsReport
        {
            Bases =
            {
                BaseResult(bp, true, null,
                    User("admin", "ПолныеПрава", "Пользователь"),
                    User("user1", "Пользователь", "Чтение"))
            }
        };
        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);
        await vm.RunAsync();

        var path = Path.Combine(_tempDir, "user-rights.csv");
        vm.ExportCsv(path);

        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length >= 3);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);

        var lines = File.ReadAllLines(path, Encoding.UTF8);
        // Заголовок + 2 пользователя + блок сравнения (1 строка-шапка + 3 строки ролей).
        Assert.Equal(7, lines.Length);
        Assert.StartsWith(LocalizationManager.T("UserRights.ColBase") + ";", lines[0]);
        Assert.Contains("admin", lines[1]);
        Assert.Contains("user1", lines[2]);
        Assert.Contains(LocalizationManager.T("UserRights.CompareSection"), lines[3]);
        Assert.Contains(LocalizationManager.T("UserRights.ColCommon"), lines[4]);
    }

    // ---------- Платформа и отмена ----------

    [Fact]
    public async Task Run_WhenNotSupported_DoesNotCallRunner()
    {
        var called = false;
        var vm = CreateVm(new[] { FileBase("1", "БП") }, (_, _, _) =>
        {
            called = true;
            return Task.FromResult(new UserRightsReport());
        }, isSupported: false);
        vm.SetAllChecked(true);

        Assert.False(vm.IsSupported);
        Assert.False(vm.CanRun);
        Assert.Equal(LocalizationManager.T("ComScript.WindowsOnly"), vm.PlatformHint);

        await vm.RunAsync();

        Assert.False(called);
        Assert.Empty(vm.Rows);
    }

    [Fact]
    public async Task Run_Cancel_StopsGracefullyAndLogsCancelled()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = CreateVm(new[] { FileBase("1", "БП") },
            async (_, _, ct) =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, ct);
                return new UserRightsReport();
            });
        vm.SetAllChecked(true);

        var run = vm.RunAsync();
        await started.Task;
        Assert.True(vm.IsBusy);

        vm.Cancel();
        await run;

        Assert.False(vm.IsBusy);
        Assert.Contains(LocalizationManager.T("UserRights.LogCancelled"), vm.LogText);
        Assert.Empty(vm.Rows);
        Assert.False(vm.HasData);
    }

    [Fact]
    public async Task AccessGroups_AreFilteredComparedAndExportedToCsv()
    {
        var bp = FileBase("1", "БП");
        var u1 = new UserRightsUser
        {
            Name = "admin",
            FullName = "Администратор",
            Roles = new List<string> { "ПолныеПрава" },
            AccessGroups = new List<string> { "Администраторы", "Общая" }
        };
        var u2 = new UserRightsUser
        {
            Name = "buh",
            FullName = "Бухгалтер",
            Roles = new List<string> { "Пользователь" },
            AccessGroups = new List<string> { "Бухгалтеры", "Общая" }
        };
        var baseRes = BaseResult(bp, true, null, u1, u2);
        baseRes.AccessGroupsAvailable = true;
        var report = new UserRightsReport { Bases = { baseRes } };

        var vm = CreateVm(new[] { bp }, Fixed(report));
        vm.SetAllChecked(true);
        await vm.RunAsync();

        // Фильтрация по группе доступа
        vm.SearchText = "Бухгалтеры";
        var filtered = Assert.Single(vm.Rows);
        Assert.Equal("buh", filtered.UserName);
        vm.SearchText = string.Empty;

        // Сравнение групп доступа
        Assert.NotNull(vm.Comparison);
        Assert.Equal(new[] { "Общая" }, vm.Comparison!.CommonGroups);
        Assert.Equal(new[] { "Администраторы" }, vm.Comparison.LeftOnlyGroups);
        Assert.Equal(new[] { "Бухгалтеры" }, vm.Comparison.RightOnlyGroups);
        Assert.Contains("Общая", vm.CommonGroupsText);
        Assert.Contains("Администраторы", vm.LeftOnlyGroupsText);
        Assert.Contains("Бухгалтеры", vm.RightOnlyGroupsText);

        // Экспорт CSV включает колонку групп и блок сравнения групп
        var csv = ExportToText(vm);
        Assert.Contains(LocalizationManager.T("UserRights.ColAccessGroups"), csv);
        Assert.Contains(LocalizationManager.T("UserRights.ColCommonGroups"), csv);
        Assert.Contains("Бухгалтеры", csv);
    }

    // ---------- Вспомогательное ----------

    private string ExportToText(UserRightsViewModel vm)
    {
        var path = Path.Combine(_tempDir, "report-" + Guid.NewGuid().ToString("N") + ".csv");
        vm.ExportCsv(path);
        return File.ReadAllText(path, Encoding.UTF8);
    }
}
