using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Workspace1C.Services;

/// <summary>
/// Результат проверки наличия .NET 10 Runtime в системе перед переходом
/// с полной (self-contained) сборки на облегчённую (Lite / framework-dependent).
/// </summary>
public sealed record DotNetRuntimeCheckResult(
    bool IsInstalled,
    string RequiredRuntimeName,
    string? DetectedVersion,
    string DownloadUrl);

/// <summary>
/// Кроссплатформенная проверка установленного .NET 10 Runtime:
/// на Windows проверяет <c>Microsoft.WindowsDesktop.App 10.x</c>,
/// на Linux — <c>Microsoft.NETCore.App 10.x</c>.
/// </summary>
public static class DotNetRuntimeDetector
{
    public const string WindowsDownloadUrl = "https://dotnet.microsoft.com/download/dotnet/10.0";
    public const string LinuxDownloadUrl = "https://learn.microsoft.com/dotnet/core/install/linux";

    private static readonly object CacheLock = new();
    private static DotNetRuntimeCheckResult? _cached;

    public static DotNetRuntimeCheckResult Check(bool forceRefresh = false)
    {
        lock (CacheLock)
        {
            if (!forceRefresh && _cached is not null)
                return _cached;
            _cached = CheckCore(OperatingSystem.IsWindows());
            return _cached;
        }
    }

    internal static DotNetRuntimeCheckResult CheckCore(bool isWindows)
    {
        var required = isWindows ? "Microsoft.WindowsDesktop.App" : "Microsoft.NETCore.App";
        var url = isWindows ? WindowsDownloadUrl : LinuxDownloadUrl;

        // 1. Быстрая проверка стандартных каталогов shared-рантаймов без запуска процессов.
        var version = FindInSharedFolders(required, isWindows);
        if (version is not null)
            return new DotNetRuntimeCheckResult(true, required, version, url);

        // 2. Fallback: опрос `dotnet --list-runtimes` (если dotnet установлен в нестандартный путь).
        version = FindViaDotNetCli(required);
        if (version is not null)
            return new DotNetRuntimeCheckResult(true, required, version, url);

        return new DotNetRuntimeCheckResult(false, required, null, url);
    }

    private static string? FindInSharedFolders(string runtimeName, bool isWindows)
    {
        var roots = isWindows
            ? new[]
            {
                Environment.GetEnvironmentVariable("DOTNET_ROOT"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"),
                @"C:\Program Files\dotnet"
            }
            : new[]
            {
                Environment.GetEnvironmentVariable("DOTNET_ROOT"),
                "/usr/share/dotnet",
                "/usr/lib/dotnet",
                "/usr/local/share/dotnet",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet")
            };

        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var sharedDir = Path.Combine(root!, "shared", runtimeName);
                if (!Directory.Exists(sharedDir))
                    continue;
                var match = Directory.EnumerateDirectories(sharedDir, "10.*")
                    .Select(Path.GetFileName)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .OrderByDescending(n => n, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (match is not null)
                    return match;
            }
            catch
            {
                // Нет прав на каталог — пробуем следующий.
            }
        }

        return null;
    }

    private static string? FindViaDotNetCli(string runtimeName)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = "--list-runtimes",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null)
                return null;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(3000);
            return ParseDotNetListRuntimes(output, runtimeName);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Чистый парсер вывода <c>dotnet --list-runtimes</c> (покрыт юнит-тестами).</summary>
    public static string? ParseDotNetListRuntimes(string? output, string runtimeName)
    {
        if (string.IsNullOrWhiteSpace(output) || string.IsNullOrWhiteSpace(runtimeName))
            return null;

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            if (!line.StartsWith(runtimeName + " ", StringComparison.OrdinalIgnoreCase))
                continue;
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[1].StartsWith("10.", StringComparison.Ordinal))
                return parts[1];
        }

        return null;
    }
}
