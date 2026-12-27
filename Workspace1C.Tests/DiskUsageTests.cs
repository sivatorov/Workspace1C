using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты «Что заняло диск» (пункт 3 бесплатной редакции): сбор снимка на
/// временных каталогах (кэш, журнал, копии, временные файлы, база — все провайдеры
/// подменены, реальный кэш пользователя не читается), сравнение «было → стало»,
/// ротация хранилища и CSV-экспорт. Проверяется, что функция ничего не удаляет.
/// </summary>
public sealed class DiskUsageTests : IDisposable
{
    private readonly string _root;
    private readonly string _dataDir;

    public DiskUsageTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "w1c-disk-usage-" + Guid.NewGuid().ToString("N"));
        _dataDir = Path.Combine(_root, "data");
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch { /* временный каталог мог остаться занят */ }
    }

    // ---------- Хелперы ----------

    private Infobase FileBase(string id, string name, string? filePath = null) => new()
    {
        Id = id,
        Name = name,
        Connection = new ConnectionSettings
        {
            Type = ConnectionType.File,
            FilePath = filePath ?? Path.Combine(_root, "bases", name, "1Cv8.1CD")
        }
    };

    private string MakeBaseDirectory(string name)
    {
        var dir = Path.Combine(_root, "bases", name);
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(Path.Combine(dir, "1Cv8Log"));
        File.WriteAllText(Path.Combine(dir, "1Cv8.1CD"), new string('x', 2048));
        // Журнал регистрации: файл 512 байт, чтобы замер журнала был ненулевым.
        File.WriteAllText(Path.Combine(dir, "1Cv8Log", "1Cv8.lgd"), new string('l', 512));
        return dir;
    }

    private static DiskUsageItem Item(
        DiskUsageSection section, string key, long? bytes, string label = "DiskUsage.Item.Journal") => new()
    {
        Section = section,
        Key = key,
        Label = label,
        Bytes = bytes
    };

    private static DiskUsageSnapshot Snapshot(
        string id, DateTime takenAtUtc, params DiskUsageItem[] items) => new()
    {
        InfobaseId = id,
        InfobaseName = id,
        TakenAtUtc = takenAtUtc,
        Items = items.ToList()
    };

    // ---------- Сбор снимка ----------

    [Fact]
    public void Collect_MeasuresAllSections_FromTempDirectories()
    {
        var baseDir = MakeBaseDirectory("БП");
        var copiesDir = Path.Combine(_root, "copies");
        Directory.CreateDirectory(copiesDir);
        File.WriteAllText(Path.Combine(copiesDir, "copy1.dt"), new string('y', 4096));

        var tempDir = Path.Combine(_root, "temp");
        var appTemp = Path.Combine(tempDir, "cm_testdeploy_123");
        Directory.CreateDirectory(appTemp);
        File.WriteAllText(Path.Combine(appTemp, "dump.dt"), new string('z', 1024));

        var ib = FileBase("1", "БП", Path.Combine(baseDir, "1Cv8.1CD"));
        var options = new DiskUsageCollectorOptions
        {
            CacheSizeProvider = _ => 500L,
            CacheRootsTotalProvider = () => 900L,
            TempDirectoryProvider = () => tempDir,
            Scenarios = new List<BackupScenario>
            {
                new() { TargetDirectories = new List<string> { copiesDir } }
            }
        };

        var snapshot = DiskUsageCollector.Collect(ib, null, CancellationToken.None, options);

        Assert.Equal("1", snapshot.InfobaseId);
        Assert.Equal(7, snapshot.Items.Count);

        var byKey = snapshot.Items.ToDictionary(i => i.Key);
        Assert.Equal(500L, byKey[DiskUsageCollector.CacheIbKey].Bytes);
        // Issue #223: «Прочие корни кэша» не дублируют кэш выбранной базы (900 - 500 = 400).
        Assert.Equal(400L, byKey[DiskUsageCollector.CacheRootsKey].Bytes);
        Assert.Equal(512L, byKey[DiskUsageCollector.JournalKey].Bytes);
        Assert.Equal(4096L, byKey[DiskUsageCollector.CopiesKey].Bytes);
        // Temp содержит только каталог приложения (1024 байт): обе строки равны ему.
        Assert.Equal(1024L, byKey[DiskUsageCollector.TempAppKey].Bytes);
        Assert.Equal(1024L, byKey[DiskUsageCollector.TempTotalKey].Bytes);
        Assert.Equal(2048L, byKey[DiskUsageCollector.DatabaseKey].Bytes);

        Assert.All(snapshot.Items, i => Assert.Null(i.Note));
    }

    [Fact]
    public void Collect_ClientServerBase_JournalMarkedAsUnavailable()
    {
        var ib = new Infobase
        {
            Id = "2",
            Name = "УПП",
            Connection = new ConnectionSettings
            {
                Type = ConnectionType.ClientServer,
                Server = "srv",
                DatabaseName = "up"
            }
        };
        var options = new DiskUsageCollectorOptions
        {
            CacheSizeProvider = _ => 100L,
            CacheRootsTotalProvider = () => 0L,
            TempDirectoryProvider = () => Path.Combine(_root, "temp-empty")
        };

        var snapshot = DiskUsageCollector.Collect(ib, null, CancellationToken.None, options);
        var journal = snapshot.Items.Single(i => i.Key == DiskUsageCollector.JournalKey);

        Assert.True(journal.AccessDenied);
        Assert.Equal("DiskUsage.Note.JournalOnServer", journal.Note);
        Assert.Null(journal.Bytes);
    }

    [Fact]
    public void Collect_MissingCopiesDirectory_ReportedWithNote()
    {
        var baseDir = MakeBaseDirectory("ЗУП");
        var ib = FileBase("3", "ЗУП", Path.Combine(baseDir, "1Cv8.1CD"));
        var options = new DiskUsageCollectorOptions
        {
            CacheSizeProvider = _ => 0L,
            CacheRootsTotalProvider = () => 0L,
            TempDirectoryProvider = () => Path.Combine(_root, "temp-empty"),
            Scenarios = Array.Empty<BackupScenario>()
        };

        var snapshot = DiskUsageCollector.Collect(ib, null, CancellationToken.None, options);
        var copies = snapshot.Items.Single(i => i.Key == DiskUsageCollector.CopiesKey);

        Assert.Null(copies.Bytes);
        Assert.Equal("DiskUsage.Note.CopiesNotConfigured", copies.Note);
    }

    [Fact]
    public void Collect_ReportsProgress_Synchronously_CoversAllRows()
    {
        var baseDir = MakeBaseDirectory("Кадры");
        var ib = FileBase("5", "Кадры", Path.Combine(baseDir, "1Cv8.1CD"));
        var seen = new List<string>();
        var progress = new SynchronousProgress(p => seen.Add(p.CurrentKey));
        var options = new DiskUsageCollectorOptions
        {
            CacheSizeProvider = _ => 1L,
            CacheRootsTotalProvider = () => 1L,
            TempDirectoryProvider = () => Path.Combine(_root, "temp-empty")
        };

        DiskUsageCollector.Collect(ib, progress, CancellationToken.None, options);

        // Все 7 строк сообщены, порядок совпадает с порядком сбора.
        Assert.Equal(7, seen.Count);
        Assert.Equal(7, seen.Distinct().Count());
        Assert.Equal(DiskUsageCollector.CacheIbKey, seen[0]);
        Assert.Equal(DiskUsageCollector.DatabaseKey, seen[^1]);
    }

    [Fact]
    public void Collect_Cancellation_StopsBeforeMeasurement()
    {
        var baseDir = MakeBaseDirectory("Отмена");
        var ib = FileBase("6", "Отмена", Path.Combine(baseDir, "1Cv8.1CD"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            DiskUsageCollector.Collect(ib, null, cts.Token, new DiskUsageCollectorOptions
            {
                CacheSizeProvider = _ => 1L,
                CacheRootsTotalProvider = () => 1L,
                TempDirectoryProvider = () => _root
            }));
    }

    [Fact]
    public void Collect_DoesNotDeleteAnything()
    {
        var baseDir = MakeBaseDirectory("Целостность");
        var copiesDir = Path.Combine(_root, "copies2");
        Directory.CreateDirectory(copiesDir);
        var tempDir = Path.Combine(_root, "temp2");
        Directory.CreateDirectory(Path.Combine(tempDir, "cm_x"));

        var ib = FileBase("7", "Целостность", Path.Combine(baseDir, "1Cv8.1CD"));
        var before = Directory.GetFiles(_root, "*", SearchOption.AllDirectories).OrderBy(p => p).ToList();

        DiskUsageCollector.Collect(ib, null, CancellationToken.None, new DiskUsageCollectorOptions
        {
            CacheSizeProvider = _ => 1L,
            CacheRootsTotalProvider = () => 1L,
            TempDirectoryProvider = () => tempDir,
            Scenarios = new List<BackupScenario> { new() { TargetDirectories = new List<string> { copiesDir } } }
        });

        var after = Directory.GetFiles(_root, "*", SearchOption.AllDirectories).OrderBy(p => p).ToList();
        // Ничего не удалено и не создано: замер только читает.
        Assert.Equal(before, after);
    }

    [Fact]
    public void IsApplicationTempDirectory_RecognizesApplicationPrefixes()
    {
        Assert.True(DiskUsageCollector.IsApplicationTempDirectory("Workspace1C\\update"));
        Assert.True(DiskUsageCollector.IsApplicationTempDirectory("cm_testdeploy_1"));
        Assert.True(DiskUsageCollector.IsApplicationTempDirectory("1c_batch_1"));
        Assert.True(DiskUsageCollector.IsApplicationTempDirectory("ws1c_rac_1"));
        Assert.False(DiskUsageCollector.IsApplicationTempDirectory("chrome_tmp"));
        Assert.False(DiskUsageCollector.IsApplicationTempDirectory(""));
    }

    // ---------- Сравнение снимков ----------

    [Fact]
    public void Diff_NoPreviousSnapshot_AllRowsUnknown()
    {
        var current = Snapshot("1", DateTime.UtcNow,
            Item(DiskUsageSection.Cache, "cache:ib", 100),
            Item(DiskUsageSection.Database, "database", 200));

        var rows = DiskUsageDiff.Build(null, current);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(DiskUsageChange.Unknown, r.Change));
        Assert.All(rows, r => Assert.Null(r.DeltaBytes));
    }

    [Fact]
    public void Diff_GrownAndShrunk_ComputeDeltaAndPercent()
    {
        var previous = Snapshot("1", DateTime.UtcNow.AddDays(-1),
            Item(DiskUsageSection.Cache, "cache:ib", 1000),
            Item(DiskUsageSection.Journals, "journal", 5000),
            Item(DiskUsageSection.Copies, "copies", 2000));
        var current = Snapshot("1", DateTime.UtcNow,
            Item(DiskUsageSection.Cache, "cache:ib", 5000),
            Item(DiskUsageSection.Journals, "journal", 3000),
            Item(DiskUsageSection.Copies, "copies", 2000));

        var rows = DiskUsageDiff.Build(previous, current);
        var byKey = rows.ToDictionary(r => r.Key);

        Assert.Equal(DiskUsageChange.Grown, byKey["cache:ib"].Change);
        Assert.Equal(4000L, byKey["cache:ib"].DeltaBytes);
        Assert.Equal(400.0, byKey["cache:ib"].DeltaPercent!.Value, 3);

        Assert.Equal(DiskUsageChange.Shrunk, byKey["journal"].Change);
        Assert.Equal(-2000L, byKey["journal"].DeltaBytes);

        Assert.Equal(DiskUsageChange.Same, byKey["copies"].Change);
        Assert.Equal(0L, byKey["copies"].DeltaBytes);
    }

    [Fact]
    public void Diff_SmallDifference_IsTreatedAsSame()
    {
        var previous = Snapshot("1", DateTime.UtcNow.AddDays(-1),
            Item(DiskUsageSection.Cache, "cache:ib", 10_000));
        var current = Snapshot("1", DateTime.UtcNow,
            Item(DiskUsageSection.Cache, "cache:ib", 10_000 + DiskUsageDiff.SameThresholdBytes));

        var row = Assert.Single(DiskUsageDiff.Build(previous, current));
        Assert.Equal(DiskUsageChange.Same, row.Change);
    }

    [Fact]
    public void Diff_NewRow_MarkedAsAdded_WithDeltaFromZero()
    {
        var previous = Snapshot("1", DateTime.UtcNow.AddDays(-1),
            Item(DiskUsageSection.Cache, "cache:ib", 100));
        var current = Snapshot("1", DateTime.UtcNow,
            Item(DiskUsageSection.Cache, "cache:ib", 100),
            Item(DiskUsageSection.Temp, "temp:app", 300));

        var rows = DiskUsageDiff.Build(previous, current);
        var added = rows.Single(r => r.Key == "temp:app");

        Assert.Equal(DiskUsageChange.Added, added.Change);
        Assert.Equal(300L, added.DeltaBytes);
    }

    [Fact]
    public void Diff_VanishedRow_MarkedAsRemoved()
    {
        var previous = Snapshot("1", DateTime.UtcNow.AddDays(-1),
            Item(DiskUsageSection.Copies, "copies", 700));
        var current = Snapshot("1", DateTime.UtcNow);

        var row = Assert.Single(DiskUsageDiff.Build(previous, current));
        Assert.Equal(DiskUsageChange.Removed, row.Change);
        Assert.Equal(-700L, row.DeltaBytes);
        Assert.Equal(-100.0, row.DeltaPercent!.Value, 3);
    }

    [Fact]
    public void Diff_OneSideUnmeasured_IsUnknown_NotZero()
    {
        var previous = Snapshot("1", DateTime.UtcNow.AddDays(-1),
            Item(DiskUsageSection.Journals, "journal", 500));
        var current = Snapshot("1", DateTime.UtcNow,
            Item(DiskUsageSection.Journals, "journal", null));

        var row = Assert.Single(DiskUsageDiff.Build(previous, current));
        Assert.Equal(DiskUsageChange.Unknown, row.Change);
        Assert.Null(row.DeltaBytes);
        Assert.Equal(500L, row.PreviousBytes);
        Assert.Null(row.CurrentBytes);
    }

    [Fact]
    public void Diff_RowsAreOrderedBySectionThenKey()
    {
        var current = Snapshot("1", DateTime.UtcNow,
            Item(DiskUsageSection.Database, "database", 1),
            Item(DiskUsageSection.Cache, "cache:roots", 1),
            Item(DiskUsageSection.Cache, "cache:ib", 1));

        var rows = DiskUsageDiff.Build(null, current);
        Assert.Equal(new[] { "cache:ib", "cache:roots", "database" }, rows.Select(r => r.Key));
    }

    [Fact]
    public void Summarize_CountsMeasuredAndUnknown()
    {
        var snapshot = Snapshot("1", DateTime.UtcNow,
            Item(DiskUsageSection.Cache, "cache:ib", 100),
            Item(DiskUsageSection.Journals, "journal", null),
            Item(DiskUsageSection.Database, "database", 250));

        var (total, unknown) = DiskUsageDiff.Summarize(snapshot);
        Assert.Equal(350L, total);
        Assert.Equal(1, unknown);
    }

    // ---------- Хранилище ----------

    [Fact]
    public void Store_AddAndGetPrevious_ReturnsNearestEarlierSnapshot()
    {
        var store = new DiskUsageStore(_dataDir);
        var older = Snapshot("1", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            Item(DiskUsageSection.Cache, "cache:ib", 100));
        var current = Snapshot("1", new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc),
            Item(DiskUsageSection.Cache, "cache:ib", 150));
        var newer = Snapshot("1", new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc),
            Item(DiskUsageSection.Cache, "cache:ib", 200));

        store.Add(older);
        store.Add(newer);
        store.Add(current);

        Assert.Same(older, store.GetPrevious(current.InfobaseId, current));
        Assert.Same(newer, store.GetLatest("1"));
    }

    [Fact]
    public void Store_RotatesKeepingLatestPerBase()
    {
        var snapshots = new List<DiskUsageSnapshot>();
        for (var day = 1; day <= 5; day++)
            snapshots.Add(Snapshot("1", new DateTime(2026, 12, day, 0, 0, 0, DateTimeKind.Utc),
                Item(DiskUsageSection.Cache, "cache:ib", day * 10)));
        for (var day = 1; day <= 3; day++)
            snapshots.Add(Snapshot("2", new DateTime(2026, 12, day, 0, 0, 0, DateTimeKind.Utc),
                Item(DiskUsageSection.Cache, "cache:ib", day)));

        var rotated = DiskUsageStore.Rotate(snapshots, 3);

        Assert.Equal(6, rotated.Count); // 3 для базы «1» + 3 для базы «2»
        Assert.Equal(new[] { 3, 4, 5 }, rotated.Where(s => s.InfobaseId == "1").Select(s => s.TakenAtUtc.Day));
        Assert.Equal(new[] { 1, 2, 3 }, rotated.Where(s => s.InfobaseId == "2").Select(s => s.TakenAtUtc.Day));
    }

    [Fact]
    public void Store_BrokenFile_DoesNotThrow_AndGivesEmptyHistory()
    {
        File.WriteAllText(Path.Combine(_dataDir, DiskUsageStore.FileName), "{ это не JSON");
        var store = new DiskUsageStore(_dataDir);

        Assert.Empty(store.GetAll());
        Assert.Null(store.GetLatest("1"));
    }

    [Fact]
    public void Store_Add_EmptyInfobaseId_IsIgnored()
    {
        var store = new DiskUsageStore(_dataDir);
        Assert.False(store.Add(Snapshot("", DateTime.UtcNow)));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void Store_PersistsAcrossInstances()
    {
        var store = new DiskUsageStore(_dataDir);
        store.Add(Snapshot("1", new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc),
            Item(DiskUsageSection.Cache, "cache:ib", 123)));

        var reloaded = new DiskUsageStore(_dataDir);
        var snapshot = Assert.Single(reloaded.GetAll());
        Assert.Equal(123L, snapshot.Items[0].Bytes);
    }

    /// <summary>Синхронный <see cref="IProgress{T}"/>: тесты проверяют порядок сообщений.</summary>
    private sealed class SynchronousProgress : IProgress<DiskUsageProgress>
    {
        private readonly Action<DiskUsageProgress> _action;

        public SynchronousProgress(Action<DiskUsageProgress> action) => _action = action;

        public void Report(DiskUsageProgress value) => _action(value);
    }
}
