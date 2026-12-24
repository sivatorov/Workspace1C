using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Чистая логика экспресс-проверки базы и сервера (пункт 2 бесплатной редакции):
/// по собранным измерениям и порогам строит список проверок со статусами
/// «норма / внимание / проблема». Не зависит от UI и платформы; покрыта юнит-тестами.
/// </summary>
public static class ServerCheckEvaluator
{
    private const long Gb = 1024L * 1024 * 1024;

    public static ServerCheckReport Evaluate(ServerCheckMeasurements measurements, ServerCheckOptions? options)
    {
        if (measurements is null)
            throw new ArgumentNullException(nameof(measurements));
        options ??= ServerCheckOptions.CreateDefault();

        var items = new List<ServerCheckItem>
        {
            EvaluatePlatform(measurements),
            EvaluateServices(measurements),
            EvaluatePorts(measurements),
            EvaluateFreeSpace(measurements, options),
            EvaluateBackup(measurements, options),
            EvaluatePublications(measurements)
        };

        return new ServerCheckReport
        {
            InfobaseName = measurements.InfobaseName,
            GeneratedLocal = measurements.NowLocal,
            Items = items
        };
    }

    private static ServerCheckItem EvaluatePlatform(ServerCheckMeasurements m)
    {
        var installed = (m.InstalledPlatforms ?? Array.Empty<string>())
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToList();
        var expected = (m.ExpectedPlatform ?? string.Empty).Trim();

        if (!m.PlatformApplicable)
            return Item(ServerCheckId.Platform, ServerCheckStatus.Normal, "—");

        if (expected.Length == 0)
            return Item(ServerCheckId.Platform,
                installed.Count > 0 ? ServerCheckStatus.Normal : ServerCheckStatus.Attention,
                string.Join(", ", installed));

        if (installed.Any(v => MatchesPlatform(expected, v)))
            return Item(ServerCheckId.Platform, ServerCheckStatus.Normal, expected);

        if (installed.Count > 0)
            return Item(ServerCheckId.Platform, ServerCheckStatus.Attention,
                $"{expected} → {string.Join(", ", installed)}");

        return Item(ServerCheckId.Platform, ServerCheckStatus.Problem, expected);
    }

    private static ServerCheckItem EvaluateServices(ServerCheckMeasurements m)
    {
        if (!m.ServicesApplicable)
            return Item(ServerCheckId.Services, ServerCheckStatus.Normal, "—");

        var total = m.ServicesRunning + m.ServicesStopped;
        if (total == 0)
            return Item(ServerCheckId.Services, ServerCheckStatus.Attention, "0/0");

        var status = m.ServicesStopped == 0
            ? ServerCheckStatus.Normal
            : m.ServicesRunning > 0 ? ServerCheckStatus.Attention : ServerCheckStatus.Problem;
        return Item(ServerCheckId.Services, status, $"{m.ServicesRunning}/{total}");
    }

    private static ServerCheckItem EvaluatePorts(ServerCheckMeasurements m)
    {
        if (!m.PortsApplicable)
            return Item(ServerCheckId.Ports, ServerCheckStatus.Normal, "—");

        var ports = m.Ports ?? Array.Empty<(int Port, bool Reachable)>();
        if (ports.Count == 0)
            return Item(ServerCheckId.Ports, ServerCheckStatus.Attention, "—");

        if (ports.All(p => p.Reachable))
            return Item(ServerCheckId.Ports, ServerCheckStatus.Normal,
                string.Join(", ", ports.Select(p => p.Port)));

        var reachable = ports.Count(p => p.Reachable);
        return Item(ServerCheckId.Ports,
            reachable > 0 ? ServerCheckStatus.Attention : ServerCheckStatus.Problem,
            string.Join(", ", ports.Select(p => $"{p.Port}{(p.Reachable ? "" : "!")}")));
    }

    private static ServerCheckItem EvaluateFreeSpace(ServerCheckMeasurements m, ServerCheckOptions options)
    {
        if (!m.FreeSpaceApplicable || !m.FreeBytes.HasValue)
            return Item(ServerCheckId.FreeSpace, ServerCheckStatus.Normal, "—");

        var gb = m.FreeBytes.Value / (double)Gb;
        var threshold = options.MinFreeSpaceGb > 0 ? options.MinFreeSpaceGb : 1;
        var status = gb < threshold
            ? ServerCheckStatus.Problem
            : gb < threshold * 1.5 ? ServerCheckStatus.Attention : ServerCheckStatus.Normal;
        return Item(ServerCheckId.FreeSpace, status, gb.ToString("0.0"));
    }

    private static ServerCheckItem EvaluateBackup(ServerCheckMeasurements m, ServerCheckOptions options)
    {
        if (!m.HasBackup || !m.LastBackupUtc.HasValue)
            return Item(ServerCheckId.Backup, ServerCheckStatus.Problem, string.Empty);

        var ageDays = (int)Math.Floor((m.NowLocal - m.LastBackupUtc.Value.ToLocalTime()).TotalDays);
        if (ageDays < 0)
            ageDays = 0;
        var max = options.MaxBackupAgeDays > 0 ? options.MaxBackupAgeDays : 1;
        var status = ageDays > max
            ? ServerCheckStatus.Problem
            : ageDays == max ? ServerCheckStatus.Attention : ServerCheckStatus.Normal;
        return Item(ServerCheckId.Backup, status, ageDays.ToString());
    }

    private static ServerCheckItem EvaluatePublications(ServerCheckMeasurements m) =>
        Item(ServerCheckId.Publications, ServerCheckStatus.Normal,
            string.IsNullOrWhiteSpace(m.WebUrl) ? "—" : m.WebUrl!.Trim());

    /// <summary>
    /// Совпадение ожидаемой версии/линии платформы с установленной: точное равенство
    /// или посигментный префикс («8.3» ↔ «8.3.25.1394»).
    /// </summary>
    public static bool MatchesPlatform(string expected, string installed)
    {
        if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrWhiteSpace(installed))
            return false;
        var e = Split(expected);
        var i = Split(installed);
        if (e.Count == 0 || i.Count == 0)
            return false;
        var count = Math.Min(e.Count, i.Count);
        for (var k = 0; k < count; k++)
        {
            if (!string.Equals(e[k], i[k], StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private static List<string> Split(string version) =>
        version.Trim()
            .Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

    private static ServerCheckItem Item(ServerCheckId id, ServerCheckStatus status, string measured) =>
        new() { Id = id, Status = status, Measured = measured ?? string.Empty };
}
