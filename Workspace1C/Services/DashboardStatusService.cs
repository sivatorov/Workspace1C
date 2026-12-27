using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Workspace1C.Localization;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Компактная сводка состояния окружения для мини-дашборда главного окна:
/// всего баз, запущенных сеансов, сценариев без свежих резервных копий и
/// предупреждений о свободном месте на диске.
/// </summary>
public static class DashboardStatusService
{
    public const int DefaultBackupStaleDays = 7;
    public const long DefaultLowDiskThresholdBytes = 10L * 1024 * 1024 * 1024; // 10 ГБ

    public static DashboardStatusSnapshot Evaluate(
        IEnumerable<Infobase> infobases,
        IEnumerable<BackupScenario>? scenarios = null,
        Func<string, DiskFreeInfo?>? driveResolver = null,
        Func<string, DateTime?>? latestBackupUtcResolver = null,
        DateTime? nowUtc = null,
        int backupStaleDays = DefaultBackupStaleDays,
        long lowDiskThresholdBytes = DefaultLowDiskThresholdBytes)
    {
        var list = (infobases ?? Array.Empty<Infobase>()).Where(ib => ib is not null).ToList();
        var now = nowUtc ?? DateTime.UtcNow;
        int total = list.Count;
        int running = list.Count(ib => ib.IsRunning);

        int staleBackups = 0;
        if (scenarios is not null)
        {
            var cutoff = now.AddDays(-Math.Max(1, backupStaleDays));
            var resolveLatest = latestBackupUtcResolver ?? FindLatestBackupFileUtc;
            foreach (var s in scenarios)
            {
                if (s?.TargetDirectories is null || s.TargetDirectories.Count == 0)
                    continue;
                DateTime? newest = null;
                foreach (var dir in s.TargetDirectories)
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    var dt = resolveLatest(dir);
                    if (dt.HasValue && (newest is null || dt.Value > newest.Value))
                        newest = dt.Value;
                }
                if (newest is null || newest.Value.ToUniversalTime() < cutoff)
                    staleBackups++;
            }
        }

        var resolver = driveResolver ?? DiskFreeSpaceHelper.DefaultDriveResolver;
        long? lowestFree = null;
        string? lowestDrive = null;
        int lowDiskWarnings = 0;

        try
        {
            var probe = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(probe))
                probe = Path.GetTempPath();
            var info = resolver(probe);
            if (info is not null)
            {
                lowestFree = info.FreeBytes;
                lowestDrive = SizeSnapshotCollector.ResolveDriveName(probe);
                if (info.FreeBytes < lowDiskThresholdBytes)
                    lowDiskWarnings = 1;
            }
        }
        catch
        {
            // Ошибки опроса диска не ломают статусную полосу.
        }

        return new DashboardStatusSnapshot(total, running, staleBackups, lowDiskWarnings, lowestDrive, lowestFree);
    }

    public static string FormatCompactSummary(DashboardStatusSnapshot s)
    {
        var parts = new List<string>
        {
            FormatLocalized("Dashboard.BasesCount", "Bases: {0}", s.TotalBases),
            FormatLocalized("Dashboard.RunningCount", "Running: {0}", s.RunningBases)
        };

        if (s.StaleBackupScenarios > 0)
            parts.Add(FormatLocalized("Dashboard.StaleBackups", "Stale backups: {0}", s.StaleBackupScenarios));

        if (s.LowDiskWarnings > 0 && s.LowestFreeBytes.HasValue)
        {
            parts.Add(FormatLocalized("Dashboard.LowDisk", "Low disk ({0}): {1}",
                s.LowestDriveName ?? string.Empty,
                DiskFreeSpaceHelper.FormatBytes(s.LowestFreeBytes.Value)));
        }

        return string.Join("  ·  ", parts);
    }

    private static string FormatLocalized(string key, string fallbackFormat, params object[] args)
    {
        var fmt = LocalizationManager.T(key);
        if (string.IsNullOrWhiteSpace(fmt) || string.Equals(fmt, key, StringComparison.Ordinal))
            fmt = fallbackFormat;
        return string.Format(fmt, args);
    }

    private static DateTime? FindLatestBackupFileUtc(string directory)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return null;
            DateTime? latest = null;
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                var dt = File.GetLastWriteTimeUtc(file);
                if (latest is null || dt > latest.Value)
                    latest = dt;
            }
            return latest;
        }
        catch
        {
            return null;
        }
    }
}

public readonly record struct DashboardStatusSnapshot(
    int TotalBases,
    int RunningBases,
    int StaleBackupScenarios,
    int LowDiskWarnings,
    string? LowestDriveName,
    long? LowestFreeBytes)
{
    public bool HasWarnings => StaleBackupScenarios > 0 || LowDiskWarnings > 0;
}
