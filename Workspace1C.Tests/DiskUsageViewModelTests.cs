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
/// Тесты ViewModel «Что заняло диск» (пункт 3 бесплатной редакции): список баз
/// заполняется, замер с подменённым сборщиком, сравнение с прошлым снимком,
/// оговорка «прошлого снимка нет», отмена и экспорт CSV.
/// </summary>
public sealed class DiskUsageViewModelTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string? _previousDirectoryOverride;

    public DiskUsageViewModelTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "w1c-disk-usage-vm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _previousDirectoryOverride = FeatureDataStore.DirectoryOverride;
        FeatureDataStore.DirectoryOverride = _tempDir;
    }

    public void Dispose()
    {
        FeatureDataStore.DirectoryOverride = _previousDirectoryOverride;
        try { Directory.Delete(_tempDir, recursive: true); }
        catch { /* временный каталог мог остаться занят */ }
    }

    // ---------- Хелперы ----------

    private static Infobase FileBase(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Connection = new ConnectionSettings
        {
            Type = ConnectionType.File,
            FilePath = Path.Combine("C:", "bases", name, "1Cv8.1CD")
        }
    };

    private static DiskUsageSnapshot Snapshot(
        Infobase ib, long cacheBytes, long databaseBytes, DateTime? takenAtUtc = null) => new()
    {
        InfobaseId = ib.Id,
        InfobaseName = ib.Name,
        TakenAtUtc = takenAtUtc ?? DateTime.UtcNow,
        Items = new List<DiskUsageItem>
        {
            new()
            {
                Section = DiskUsageSection.Cache,
                Key = DiskUsageCollector.CacheIbKey,
                Label = "DiskUsage.Item.CacheIb",
                Bytes = cacheBytes
            },
            new()
            {
                Section = DiskUsageSection.Database,
                Key = DiskUsageCollector.DatabaseKey,
                Label = "DiskUsage.Item.Database",
                Bytes = databaseBytes
            }
        }
    };

    private static DiskUsageViewModel CreateVm(
        IEnumerable<Infobase> infobases,
        Func<Infobase, IProgress<DiskUsageProgress>?, CancellationToken, Task<DiskUsageSnapshot>>? runner = null,
        Infobase? selected = null)
        => new(infobases, selected, runner);

    // ---------- Список баз ----------

    [Fact]
    public void Constructor_PopulatesTargets_AndSelectsBase()
    {
        var a = FileBase("1", "БП");
        var b = FileBase("2", "ЗУП");
        var vm = CreateVm(new[] { a, b }, selected: b);

        Assert.Equal(2, vm.Targets.Count);
        Assert.Equal("ЗУП", vm.SelectedTarget!.Name);
        Assert.True(vm.CanRun);
    }

    [Fact]
    public void Constructor_WithoutSelection_PicksFirstBase()
    {
        var vm = CreateVm(new[] { FileBase("1", "БП"), FileBase("2", "ЗУП") });
        Assert.Equal("БП", vm.SelectedTarget!.Name);
    }

    // ---------- Замер ----------

    [Fact]
    public async Task Run_NoBases_DoesNotCallRunner()
    {
        var called = false;
        var vm = CreateVm(Array.Empty<Infobase>(), (_, _, _) =>
        {
            called = true;
            return Task.FromResult(Snapshot(FileBase("x", "X"), 1, 1));
        });

        await vm.RunAsync();

        Assert.False(called);
        Assert.False(vm.HasResult);
    }

    [Fact]
    public async Task Run_FillsRows_AndBuildsSummary_WhenNoPreviousSnapshot()
    {
        var ib = FileBase("1", "БП");
        var vm = CreateVm(new[] { ib }, (_, _, _) => Task.FromResult(Snapshot(ib, 1000, 2000)));

        await vm.RunAsync();

        Assert.True(vm.HasResult);
        Assert.Equal(2, vm.Rows.Count);
        Assert.Contains("1000", vm.Rows[0].SizeText);
        // Прошлого снимка нет — сравнение не выполнялось (в тестах T(key) возвращает ключ).
        Assert.Equal("DiskUsage.NoPrevious", vm.PreviousText);
    }

    [Fact]
    public async Task Run_SecondRun_ComparesWithPreviousSnapshot()
    {
        var ib = FileBase("1", "БП");
        var first = Snapshot(ib, 1000, 2000, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var second = Snapshot(ib, 5000, 2000, new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc));
        var snapshots = new Queue<DiskUsageSnapshot>(new[] { first, second });

        var vm = CreateVm(new[] { ib }, (_, _, _) => Task.FromResult(snapshots.Dequeue()));

        await vm.RunAsync();
        await vm.RunAsync();

        var cacheRow = vm.Rows.Single(r => r.Row.Key == DiskUsageCollector.CacheIbKey);
        Assert.Equal(DiskUsageChange.Grown, cacheRow.Row.Change);
        Assert.Equal(4000L, cacheRow.Row.DeltaBytes);
        Assert.Equal("DiskUsage.Change.Grown", cacheRow.ChangeText);
        Assert.StartsWith("DiskUsage.PreviousSnapshot", vm.PreviousText);
    }

    [Fact]
    public async Task Run_Cancel_StopsGracefullyAndLogsCancelled()
    {
        var ib = FileBase("1", "БП");
        var vm = CreateVm(new[] { ib }, async (_, _, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Snapshot(ib, 1, 1);
        });

        var run = vm.RunAsync();
        // Даём chance запуститься до отмены.
        await Task.Delay(50);
        vm.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(vm.IsBusy);
        Assert.False(vm.HasResult);
        Assert.Contains("DiskUsage.LogCancelled", vm.LogText);
    }

    [Fact]
    public async Task Run_SavesSnapshotToStore()
    {
        var ib = FileBase("1", "БП");
        var vm = CreateVm(new[] { ib }, (_, _, _) => Task.FromResult(Snapshot(ib, 1000, 2000)));

        await vm.RunAsync();

        var store = new DiskUsageStore();
        var saved = Assert.Single(store.GetAll());
        Assert.Equal("1", saved.InfobaseId);
        Assert.Equal(2, saved.Items.Count);
    }

    // ---------- Экспорт ----------

    [Fact]
    public async Task ExportCsv_WritesHeaderAndRowPerMeasurement()
    {
        var ib = FileBase("1", "БП");
        var vm = CreateVm(new[] { ib }, (_, _, _) => Task.FromResult(Snapshot(ib, 1000, 2000)));
        await vm.RunAsync();

        var path = Path.Combine(_tempDir, "disk-usage.csv");
        vm.ExportCsv(path);

        var text = File.ReadAllText(path);
        Assert.StartsWith("\uFEFF", text); // UTF-8 с BOM
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        // Заголовок + две строки замеров.
        Assert.Equal(3, lines.Length);
        Assert.Contains(CsvExporter.Separator, lines[0]);
        Assert.Contains("DiskUsage.ColSection", lines[0]);
    }
}
