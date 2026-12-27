using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Расширенная диагностика лицензий 1С (Центр лицензий):
/// 1) Инвентаризация локальных программных лицензий (<c>*.lic</c>);
/// 2) Разбор <c>nethasp.ini</c> и проверка доступности HASP License Manager (UDP 475);
/// 3) Группировка занятых лицензий кластера по пользователям и поиск «зависших» сеансов.
/// </summary>
public static class LicenseDiagnosticsService
{
    public const int DefaultHaspPort = 475;

    /// <summary>Сканирует стандартные каталоги программных лицензий 1С (<c>*.lic</c>).</summary>
    public static IReadOnlyList<LocalLicenseFileInfo> ScanLocalLicenseFiles(IEnumerable<string>? customDirectories = null)
    {
        var dirs = new List<string>();
        if (customDirectories is not null)
        {
            dirs.AddRange(customDirectories.Where(d => !string.IsNullOrWhiteSpace(d)));
        }
        else if (OperatingSystem.IsWindows())
        {
            var pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (!string.IsNullOrWhiteSpace(pd))
                dirs.Add(Path.Combine(pd, "1C", "licenses"));
        }
        else
        {
            dirs.Add("/var/1C/licenses");
            dirs.Add("/opt/1cv8/conf");
        }

        var result = new List<LocalLicenseFileInfo>();
        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(dir))
                continue;
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, "*.lic", SearchOption.TopDirectoryOnly))
                {
                    var fi = new FileInfo(file);
                    result.Add(new LocalLicenseFileInfo(fi.Name, fi.FullName, fi.Length, fi.LastWriteTimeUtc));
                }
            }
            catch
            {
                // Нет прав на чтение каталога — пропускаем.
            }
        }
        return result.OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Разбирает содержимое <c>nethasp.ini</c> и извлекает адреса серверов HASP (NH_SERVER_ADDR).</summary>
    public static NetHaspConfig ParseNetHaspIni(string content)
    {
        var cfg = new NetHaspConfig();
        if (string.IsNullOrWhiteSpace(content))
            return cfg;

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#') || line.StartsWith('['))
                continue;

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim().ToUpperInvariant();
            var val = line[(eq + 1)..].Trim();

            switch (key)
            {
                case "NH_TCPIP":
                    cfg.TcpIpEnabled = string.Equals(val, "Enabled", StringComparison.OrdinalIgnoreCase);
                    break;
                case "NH_SERVER_ADDR":
                    foreach (var host in val.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var clean = host.Trim();
                        if (clean.Length > 0)
                            cfg.ServerAddresses.Add(clean);
                    }
                    break;
                case "NH_PORT_NUMBER":
                    if (int.TryParse(val, out var port) && port > 0 && port <= 65535)
                        cfg.Port = port;
                    break;
            }
        }
        return cfg;
    }

    /// <summary>
    /// Проверяет доступность хоста HASP LM по UDP/TCP-порту (по умолчанию 475).
    /// Возвращает true, если узел резолвится и порт доступен без немедленного отказа.
    /// </summary>
    public static async Task<bool> ProbeHaspServerAsync(string host, int port = DefaultHaspPort, int timeoutMs = 1500, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(host))
            return false;
        try
        {
            using var client = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(Math.Clamp(timeoutMs, 200, 10000));
            await client.ConnectAsync(host.Trim(), port, cts.Token).ConfigureAwait(false);
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Группирует занятые лицензии кластера по пользователям и помечает «зависшие»
    /// (спящие/неактивные дольше <paramref name="idleThreshold"/>) сеансы.
    /// </summary>
    public static IReadOnlyList<UserLicenseUsageRow> GroupByUser(
        IReadOnlyList<RacSessionInfo> sessions,
        DateTime? nowUtc = null,
        TimeSpan? idleThreshold = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var threshold = idleThreshold ?? TimeSpan.FromHours(4);

        return (sessions ?? Array.Empty<RacSessionInfo>())
            .Where(s => s is not null && !string.IsNullOrWhiteSpace(s.LicType))
            .GroupBy(s => string.IsNullOrWhiteSpace(s.UserName) ? "(unknown)" : s.UserName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                int totalLic = g.Sum(s => Math.Max(1, s.Licenses));
                int sessionCount = g.Count();
                int stuckCount = g.Count(s => IsStuckSession(s, now, threshold));
                var types = string.Join(", ", g.Select(s => s.LicType!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase));
                return new UserLicenseUsageRow(g.Key, totalLic, sessionCount, stuckCount, types);
            })
            .OrderByDescending(r => r.LicensesUsed)
            .ThenBy(r => r.UserName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsStuckSession(RacSessionInfo session, DateTime nowUtc, TimeSpan threshold)
    {
        if (session.LastActiveAt == default)
            return false;
        return (nowUtc - session.LastActiveAt.ToUniversalTime()) > threshold;
    }
}

public sealed record LocalLicenseFileInfo(string FileName, string FullPath, long SizeBytes, DateTime ModifiedUtc);

public sealed class NetHaspConfig
{
    public bool TcpIpEnabled { get; set; }
    public int Port { get; set; } = LicenseDiagnosticsService.DefaultHaspPort;
    public List<string> ServerAddresses { get; } = new();
}

public sealed record UserLicenseUsageRow(
    string UserName,
    int LicensesUsed,
    int SessionCount,
    int StuckSessionsCount,
    string LicenseTypes);
