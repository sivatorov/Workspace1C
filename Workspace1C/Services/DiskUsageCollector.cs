using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;
using Workspace1C.Services.EventLog;

namespace Workspace1C.Services;

/// <summary>
/// Точки замера «Что заняло диск» (пункт 3 бесплатной редакции). Все провайдеры
/// необязательны — по умолчанию берутся реальные источники; тесты подменяют их,
/// чтобы не трогать настоящий кэш пользователя.
/// </summary>
public sealed class DiskUsageCollectorOptions
{
    /// <summary>Размер кэша 1С выбранной базы (программный + пользовательский); null — не измерен.</summary>
    public Func<Infobase, long?>? CacheSizeProvider { get; set; }

    /// <summary>Суммарный размер всех корней кэша 1С (общие корни, «прочие»); null — не измерен.</summary>
    public Func<long?>? CacheRootsTotalProvider { get; set; }

    /// <summary>Каталог временных файлов; по умолчанию <see cref="Path.GetTempPath"/>.</summary>
    public Func<string?>? TempDirectoryProvider { get; set; }

    /// <summary>Размер каталога; по умолчанию <see cref="SizeSnapshotCollector.MeasureDirectorySize"/>.</summary>
    public Func<string?, long?>? DirectorySizeProvider { get; set; }

    /// <summary>Сценарии резервирования базы (каталог копий).</summary>
    public IReadOnlyList<BackupScenario>? Scenarios { get; set; }

    /// <summary>Настройки приложения (BackupTargetDirectories и др.).</summary>
    public AppSettings? Settings { get; set; }

    /// <summary>Свободное место на диске; по умолчанию реальные диски.</summary>
    public Func<string, DiskFreeInfo?>? DriveResolver { get; set; }
}

/// <summary>
/// Сбор снимка «Что заняло диск» (пункт 3 бесплатной редакции): размеры кэша 1С,
/// журнала регистрации, каталога копий, временных файлов и самой базы. Функция
/// ТОЛЬКО ЧТИТ: ничего не удаляет и не перемещает; недоступные каталоги дают
/// строку с признаком «нет доступа», а не исключение. Тяжёлые обходы каталогов
/// выполняются в фоне (вызывающий код оборачивает в Task.Run), отмена — через
/// <see cref="CancellationToken"/>.
/// </summary>
public static class DiskUsageCollector
{
    /// <summary>Ключ строки журнала регистрации.</summary>
    public const string JournalKey = "journal";

    /// <summary>Ключ строки каталога копий.</summary>
    public const string CopiesKey = "copies";

    /// <summary>Ключ строки временных файлов (каталог приложения).</summary>
    public const string TempAppKey = "temp:app";

    /// <summary>Ключ строки всего каталога Temp.</summary>
    public const string TempTotalKey = "temp:total";

    /// <summary>Ключ строки кэша выбранной базы.</summary>
    public const string CacheIbKey = "cache:ib";

    /// <summary>Ключ строки «прочие корни кэша» (общие, вне баз).</summary>
    public const string CacheRootsKey = "cache:roots";

    /// <summary>Ключ строки самой базы.</summary>
    public const string DatabaseKey = "database";

    /// <summary>Идентификатор сводного снимка «Вся система / все базы».</summary>
    public const string AllBasesSnapshotId = "__all_bases__";

    /// <summary>
    /// Собирает сводный снимок «Что заняло диск» по всей системе и всем файловым базам
    /// без двойного учёта каталогов. Только чтение — ничего не удаляет.
    /// </summary>
    public static Task<DiskUsageSnapshot> CollectAllAsync(
        IReadOnlyList<Infobase> infobases,
        IProgress<DiskUsageProgress>? progress,
        CancellationToken ct,
        DiskUsageCollectorOptions? options = null)
    {
        return Task.Run(() => CollectAll(infobases, progress, ct, options), ct);
    }

    /// <summary>Синхронная часть сводного сбора по всей системе и всем базам.</summary>
    public static DiskUsageSnapshot CollectAll(
        IReadOnlyList<Infobase> infobases,
        IProgress<DiskUsageProgress>? progress,
        CancellationToken ct,
        DiskUsageCollectorOptions? options = null)
    {
        options ??= new DiskUsageCollectorOptions();
        var list = infobases ?? Array.Empty<Infobase>();

        var cacheRootsTotal = options.CacheRootsTotalProvider ?? (() => OneCCacheCleaner.GetRootTotalSize(OneCCacheKind.All));
        var tempDirectory = options.TempDirectoryProvider ?? (() => Path.GetTempPath());
        var directorySize = options.DirectorySizeProvider ?? SizeSnapshotCollector.MeasureDirectorySize;
        var driveResolver = options.DriveResolver ?? DiskFreeSpaceHelper.DefaultDriveResolver;

        var snapshot = new DiskUsageSnapshot
        {
            InfobaseId = AllBasesSnapshotId,
            InfobaseName = "All",
            TakenAtUtc = DateTime.UtcNow
        };

        const int total = 6;
        int index = 0;

        // 1. Все корни кэша 1С
        index++;
        ct.ThrowIfCancellationRequested();
        var cacheBytes = SafeMeasure(() => cacheRootsTotal());
        var cachePath = ResolveFirstExistingPath(() => OneCCacheCleaner.GetCacheRoots(OneCCacheKind.All));
        snapshot.Items.Add(new DiskUsageItem
        {
            Section = DiskUsageSection.Cache,
            Key = CacheRootsKey,
            Label = "DiskUsage.Item.AllCacheRoots",
            Path = cachePath,
            Bytes = cacheBytes
        });
        progress?.Report(new DiskUsageProgress(index, total, CacheRootsKey));

        // 2. Все файловые базы (дедупликация каталогов)
        index++;
        ct.ThrowIfCancellationRequested();
        var dbDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ib in list)
        {
            if (ib?.Connection?.Type == ConnectionType.File
                && !string.IsNullOrWhiteSpace(ib.Connection.FilePath)
                && Directory.Exists(ib.Connection.FilePath))
            {
                dbDirs.Add(Path.GetFullPath(ib.Connection.FilePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            }
        }
        long dbTotal = 0;
        string firstDbPath = string.Empty;
        foreach (var dir in dbDirs)
        {
            ct.ThrowIfCancellationRequested();
            if (firstDbPath.Length == 0) firstDbPath = dir;
            dbTotal += SafeMeasure(() => directorySize(dir)) ?? 0;
        }
        snapshot.Items.Add(new DiskUsageItem
        {
            Section = DiskUsageSection.Database,
            Key = DatabaseKey,
            Label = "DiskUsage.Item.AllDatabases",
            Path = firstDbPath,
            Bytes = dbDirs.Count > 0 ? dbTotal : 0
        });
        progress?.Report(new DiskUsageProgress(index, total, DatabaseKey));

        // 3. Все журналы регистрации файловых баз (дедупликация)
        index++;
        ct.ThrowIfCancellationRequested();
        var logDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ib in list)
        {
            if (ib?.Connection?.Type != ConnectionType.File) continue;
            var baseDir = InfobaseMaintenanceService.GetFileBaseDirectory(ib);
            if (string.IsNullOrWhiteSpace(baseDir)) continue;
            var logDir = Path.Combine(baseDir, LgdJournalLocator.LogDirectoryName);
            if (Directory.Exists(logDir))
                logDirs.Add(Path.GetFullPath(logDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }
        long logTotal = 0;
        string firstLogPath = string.Empty;
        foreach (var dir in logDirs)
        {
            ct.ThrowIfCancellationRequested();
            if (firstLogPath.Length == 0) firstLogPath = dir;
            logTotal += SafeMeasure(() => directorySize(dir)) ?? 0;
        }
        snapshot.Items.Add(new DiskUsageItem
        {
            Section = DiskUsageSection.Journals,
            Key = JournalKey,
            Label = "DiskUsage.Item.AllJournals",
            Path = firstLogPath,
            Bytes = logDirs.Count > 0 ? logTotal : 0
        });
        progress?.Report(new DiskUsageProgress(index, total, JournalKey));

        // 4. Все каталоги резервных копий (из настроек и сценариев, дедупликация)
        index++;
        ct.ThrowIfCancellationRequested();
        var copyDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var settings = options.Settings;
        var scenarios = options.Scenarios ?? AppServices.TryGetService<IBackupScenarioStore>()?.LoadAll();
        if (settings?.BackupTargetDirectories is not null)
        {
            foreach (var d in settings.BackupTargetDirectories)
                if (!string.IsNullOrWhiteSpace(d) && Directory.Exists(d))
                    copyDirs.Add(Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }
        if (scenarios is not null)
        {
            foreach (var s in scenarios)
            {
                if (s?.TargetDirectories is null) continue;
                foreach (var d in s.TargetDirectories)
                    if (!string.IsNullOrWhiteSpace(d) && Directory.Exists(d))
                        copyDirs.Add(Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            }
        }
        long copyTotal = 0;
        string firstCopyPath = string.Empty;
        foreach (var dir in copyDirs)
        {
            ct.ThrowIfCancellationRequested();
            if (firstCopyPath.Length == 0) firstCopyPath = dir;
            copyTotal += SafeMeasure(() => directorySize(dir)) ?? 0;
        }
        snapshot.Items.Add(new DiskUsageItem
        {
            Section = DiskUsageSection.Copies,
            Key = CopiesKey,
            Label = "DiskUsage.Item.AllCopies",
            Path = firstCopyPath,
            Bytes = copyDirs.Count > 0 ? copyTotal : null,
            Note = copyDirs.Count == 0 ? "DiskUsage.Note.CopiesNotConfigured" : null
        });
        progress?.Report(new DiskUsageProgress(index, total, CopiesKey));

        // 5-6. Временные файлы
        var tempDir = tempDirectory();
        var tempItems = BuildTempItems(tempDir, directorySize);
        foreach (var item in tempItems)
        {
            index++;
            ct.ThrowIfCancellationRequested();
            snapshot.Items.Add(item);
            progress?.Report(new DiskUsageProgress(index, total, item.Key));
        }

        // Свободное место на системном диске / диске кэша
        var probePath = !string.IsNullOrWhiteSpace(cachePath) ? cachePath : (tempDir ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(probePath))
        {
            snapshot.DriveName = SizeSnapshotCollector.ResolveDriveName(probePath);
            snapshot.DriveFreeBytes = SizeSnapshotCollector.MeasureDriveFree(probePath, driveResolver);
        }

        return snapshot;
    }

    /// <summary>
    /// Собирает снимок «Что заняло диск» по базе. Прогресс сообщается по каждой
    /// измеренной строке (индекс, всего, подпись-ключ). Ошибки отдельной строки
    /// не роняют сбор.
    /// </summary>
    public static Task<DiskUsageSnapshot> CollectAsync(
        Infobase infobase,
        IProgress<DiskUsageProgress>? progress,
        CancellationToken ct,
        DiskUsageCollectorOptions? options = null)
    {
        return Task.Run(() => Collect(infobase, progress, ct, options), ct);
    }

    /// <summary>Синхронная часть сбора (выполняется на фоновом потоке).</summary>
    public static DiskUsageSnapshot Collect(
        Infobase infobase,
        IProgress<DiskUsageProgress>? progress,
        CancellationToken ct,
        DiskUsageCollectorOptions? options = null)
    {
        if (infobase is null)
            throw new ArgumentNullException(nameof(infobase));
        options ??= new DiskUsageCollectorOptions();

        var cacheSize = options.CacheSizeProvider ?? (ib => OneCCacheCleaner.GetSize(ib, OneCCacheKind.All));
        var cacheRootsTotal = options.CacheRootsTotalProvider ?? (() => OneCCacheCleaner.GetRootTotalSize(OneCCacheKind.All));
        var tempDirectory = options.TempDirectoryProvider ?? (() => Path.GetTempPath());
        var directorySize = options.DirectorySizeProvider ?? SizeSnapshotCollector.MeasureDirectorySize;
        var driveResolver = options.DriveResolver ?? DiskFreeSpaceHelper.DefaultDriveResolver;

        var snapshot = new DiskUsageSnapshot
        {
            InfobaseId = infobase.Id ?? string.Empty,
            InfobaseName = infobase.Name ?? string.Empty,
            TakenAtUtc = DateTime.UtcNow
        };

        var total = 7; // все строки собираются подряд; прогресс — по факту измерения
        var index = 0;

        // ---- Кэш 1С: база + прочие корни (без двойного учёта базы, issue #223) ----
        index++;
        ct.ThrowIfCancellationRequested();
        var ibCacheBytes = SafeMeasure(() => cacheSize(infobase));
        var ibCachePath = ResolveFirstExistingPath(() => OneCCacheCleaner.EnumerateCacheDirectories(infobase, OneCCacheKind.All));
        snapshot.Items.Add(new DiskUsageItem
        {
            Section = DiskUsageSection.Cache,
            Key = CacheIbKey,
            Label = "DiskUsage.Item.CacheIb",
            Path = ibCachePath,
            Bytes = ibCacheBytes,
            AccessDenied = false,
            Note = null
        });
        progress?.Report(new DiskUsageProgress(index, total, CacheIbKey));

        index++;
        ct.ThrowIfCancellationRequested();
        // Issue #223: для строки «Прочие корни кэша» считаем ТОЛЬКО клиентские корни кэша
        // (forOrphanScan: true исключает серверный srvinfo на десятки ГБ), чтобы размер в
        // таблице совпадал с открываемой папкой кэша пользователя. Если в тестах передан
        // CacheRootsTotalProvider — используем его.
        long? rootsTotal;
        string cacheRootPath;
        if (options.CacheRootsTotalProvider is not null)
        {
            rootsTotal = SafeMeasure(() => cacheRootsTotal());
            cacheRootPath = ResolveFirstExistingPath(() => OneCCacheCleaner.GetCacheRoots(OneCCacheKind.All, forOrphanScan: true));
        }
        else
        {
            var clientRoots = OneCCacheCleaner.GetCacheRoots(OneCCacheKind.All, forOrphanScan: true)
                .Where(r => !string.IsNullOrWhiteSpace(r) && Directory.Exists(r))
                .Select(r => Path.GetFullPath(r).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            long sum = 0;
            foreach (var r in clientRoots)
                sum += SafeMeasure(() => directorySize(r)) ?? 0;
            rootsTotal = clientRoots.Count > 0 ? sum : 0;
            cacheRootPath = clientRoots.FirstOrDefault() ?? string.Empty;
        }
        // Вычитаем кэш выбранной базы из общих корней, чтобы не суммировать его дважды.
        long? otherRootsBytes = rootsTotal.HasValue
            ? Math.Max(0L, rootsTotal.Value - (ibCacheBytes ?? 0L))
            : null;
        snapshot.Items.Add(new DiskUsageItem
        {
            Section = DiskUsageSection.Cache,
            Key = CacheRootsKey,
            Label = "DiskUsage.Item.CacheRoots",
            Path = cacheRootPath,
            Bytes = otherRootsBytes
        });
        progress?.Report(new DiskUsageProgress(index, total, CacheRootsKey));

        // ---- Журнал регистрации ----
        index++;
        ct.ThrowIfCancellationRequested();
        snapshot.Items.Add(BuildJournalItem(infobase, directorySize));
        progress?.Report(new DiskUsageProgress(index, total, JournalKey));

        // ---- Каталог копий ----
        index++;
        ct.ThrowIfCancellationRequested();
        snapshot.Items.Add(BuildCopiesItem(infobase, options, directorySize));
        progress?.Report(new DiskUsageProgress(index, total, CopiesKey));

        // ---- Временные файлы ----
        index++;
        ct.ThrowIfCancellationRequested();
        string? tempDir;
        try { tempDir = tempDirectory(); }
        catch { tempDir = null; }
        var tempItems = BuildTempItems(tempDir, directorySize);
        snapshot.Items.AddRange(tempItems);
        progress?.Report(new DiskUsageProgress(index, total, TempAppKey));
        progress?.Report(new DiskUsageProgress(++index, total, TempTotalKey));

        // ---- Сама база ----
        index++;
        ct.ThrowIfCancellationRequested();
        snapshot.Items.Add(new DiskUsageItem
        {
            Section = DiskUsageSection.Database,
            Key = DatabaseKey,
            Label = "DiskUsage.Item.Database",
            Path = infobase.Connection?.FilePath ?? string.Empty,
            Bytes = SafeMeasure(() => InfobaseMaintenanceService.CalculateFileBaseSize(infobase))
        });
        progress?.Report(new DiskUsageProgress(index, total, DatabaseKey));

        // ---- Диск: свободное место (диск базы или каталога копий) ----
        var diskPath = infobase.Connection?.FilePath
                       ?? SizeSnapshotCollector.ResolveCopiesDirectory(
                           infobase, options.Scenarios ?? Array.Empty<BackupScenario>(), options.Settings);
        if (!string.IsNullOrWhiteSpace(diskPath))
        {
            snapshot.DriveName = SizeSnapshotCollector.ResolveDriveName(diskPath);
            snapshot.DriveFreeBytes = SizeSnapshotCollector.MeasureDriveFree(diskPath, driveResolver);
        }

        return snapshot;
    }

    /// <summary>Строка журнала регистрации: только файловые базы; CS/веб — «нет доступа».</summary>
    private static DiskUsageItem BuildJournalItem(Infobase infobase, Func<string?, long?> directorySize)
    {
        if (infobase.Connection?.Type != ConnectionType.File)
        {
            return new DiskUsageItem
            {
                Section = DiskUsageSection.Journals,
                Key = JournalKey,
                Label = "DiskUsage.Item.Journal",
                AccessDenied = true,
                Note = "DiskUsage.Note.JournalOnServer"
            };
        }

        var baseDir = InfobaseMaintenanceService.GetFileBaseDirectory(infobase);
        var logDir = string.IsNullOrWhiteSpace(baseDir)
            ? null
            : Path.Combine(baseDir, LgdJournalLocator.LogDirectoryName);
        if (string.IsNullOrWhiteSpace(logDir) || !Directory.Exists(logDir))
        {
            return new DiskUsageItem
            {
                Section = DiskUsageSection.Journals,
                Key = JournalKey,
                Label = "DiskUsage.Item.Journal",
                Path = logDir ?? string.Empty,
                Bytes = null,
                Note = "DiskUsage.Note.JournalMissing"
            };
        }

        return new DiskUsageItem
        {
            Section = DiskUsageSection.Journals,
            Key = JournalKey,
            Label = "DiskUsage.Item.Journal",
            Path = logDir,
            Bytes = SafeMeasure(() => directorySize(logDir))
        };
    }

    /// <summary>Строка каталога копий базы (сценарии резервирования / настройки).</summary>
    private static DiskUsageItem BuildCopiesItem(
        Infobase infobase, DiskUsageCollectorOptions options, Func<string?, long?> directorySize)
    {
        var copiesDir = SizeSnapshotCollector.ResolveCopiesDirectory(
            infobase, options.Scenarios ?? Array.Empty<BackupScenario>(), options.Settings);
        if (string.IsNullOrWhiteSpace(copiesDir))
        {
            return new DiskUsageItem
            {
                Section = DiskUsageSection.Copies,
                Key = CopiesKey,
                Label = "DiskUsage.Item.Copies",
                Bytes = null,
                Note = "DiskUsage.Note.CopiesNotConfigured"
            };
        }

        return new DiskUsageItem
        {
            Section = DiskUsageSection.Copies,
            Key = CopiesKey,
            Label = "DiskUsage.Item.Copies",
            Path = copiesDir,
            Bytes = SafeMeasure(() => directorySize(copiesDir))
        };
    }

    /// <summary>
    /// Строки временных файлов: каталоги приложения Workspace1C в Temp
    /// (префиксы <c>Workspace1C</c>, <c>cm_</c>, <c>1c_</c>, <c>ws1c_</c>) —
    /// суммарно, и оценка всего каталога Temp одной строкой.
    /// </summary>
    private static List<DiskUsageItem> BuildTempItems(
        string? tempDir, Func<string?, long?> directorySize)
    {
        var items = new List<DiskUsageItem>();

        long? appBytes = null;
        string? appRoot = null;
        if (!string.IsNullOrWhiteSpace(tempDir) && Directory.Exists(tempDir))
        {
            try
            {
                long total = 0;
                foreach (var dir in Directory.EnumerateDirectories(tempDir))
                {
                    var name = Path.GetFileName(dir);
                    if (IsApplicationTempDirectory(name))
                    {
                        total += directorySize(dir) ?? 0;
                        appRoot ??= tempDir;
                    }
                }
                appBytes = total;
            }
            catch
            {
                appBytes = null;
            }
        }

        items.Add(new DiskUsageItem
        {
            Section = DiskUsageSection.Temp,
            Key = TempAppKey,
            Label = "DiskUsage.Item.TempApp",
            Path = appRoot ?? tempDir ?? string.Empty,
            Bytes = appBytes
        });

        items.Add(new DiskUsageItem
        {
            Section = DiskUsageSection.Temp,
            Key = TempTotalKey,
            Label = "DiskUsage.Item.TempTotal",
            Path = tempDir ?? string.Empty,
            Bytes = SafeMeasure(() => directorySize(tempDir))
        });

        return items;
    }

    /// <summary>
    /// Признак «нашего» каталога во временном каталоге: создаётся приложением
    /// Workspace1C (каталоги обновлений, выгрузок, диагностики и временные
    /// файлы команд). Имена фиксированы в коде приложения — см. UpdateService,
    /// ConfigurationDiffService, DiagnosticsBundleService и др.
    /// </summary>
    internal static bool IsApplicationTempDirectory(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        return name.StartsWith("Workspace1C", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("cm_", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("1c_", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("ws1c_", StringComparison.OrdinalIgnoreCase);
    }

    private static long? SafeMeasure(Func<long?> measure)
    {
        try { return measure(); }
        catch { return null; }
    }

    private static string ResolveFirstExistingPath(Func<IEnumerable<string>> source)
    {
        try
        {
            foreach (var p in source())
            {
                if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                    return p;
            }
        }
        catch { }
        return string.Empty;
    }
}

/// <summary>Прогресс сбора снимка «Что заняло диск».</summary>
/// <param name="Done">Сколько строк уже измерено.</param>
/// <param name="Total">Всего строк.</param>
/// <param name="CurrentKey">Ключ текущей строки.</param>
public readonly record struct DiskUsageProgress(int Done, int Total, string CurrentKey);
