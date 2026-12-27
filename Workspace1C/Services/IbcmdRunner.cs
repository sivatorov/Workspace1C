using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Кроссплатформенная обёртка над утилитой <c>ibcmd</c> платформы 1С:Предприятие 8.3+
/// (Windows и Linux, без COM-коннектора). Позволяет читать состав пользователей,
/// сведения о конфигурации и расширениях, а также выполнять операции с файловыми ИБ
/// на Linux и Windows через <see cref="ProcessStartInfo.ArgumentList"/> без shell-инъекций.
/// </summary>
public static class IbcmdRunner
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(2);

    /// <summary>Находит исполняемый файл <c>ibcmd</c> / <c>ibcmd.exe</c> в каталоге <c>bin</c> платформы.</summary>
    public static string? ResolveExecutablePath(Infobase? infobase = null)
    {
        var binDir = OneCPlatformLocator.ResolveBinDirectory(infobase);
        if (string.IsNullOrWhiteSpace(binDir))
            return null;
        return OneCPlatformLocator.FindInBinDir(binDir, "ibcmd");
    }

    /// <summary>Проверяет, доступна ли утилита <c>ibcmd</c> для указанной базы.</summary>
    public static bool IsAvailable(Infobase? infobase = null)
        => !string.IsNullOrWhiteSpace(ResolveExecutablePath(infobase));

    /// <summary>Формирует аргументы подключения для файловой ИБ (<c>--db-path=...</c>).</summary>
    public static IReadOnlyList<string> BuildFileInfobaseArgs(
        string dbPath,
        string? userName = null,
        string? password = null)
    {
        var args = new List<string> { "--db-path=" + dbPath };
        if (!string.IsNullOrWhiteSpace(userName))
            args.Add("--user=" + userName);
        if (!string.IsNullOrEmpty(password))
            args.Add("--password=" + password);
        return args;
    }

    /// <summary>
    /// Запускает <c>ibcmd</c> с переданными аргументами асинхронно, с таймаутом и отменой.
    /// Пароли не пишутся в stdout/stderr.
    /// </summary>
    public static async Task<IbcmdRunResult> RunAsync(
        string ibcmdPath,
        IReadOnlyList<string> arguments,
        TimeSpan? timeout = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ibcmdPath) || !File.Exists(ibcmdPath))
            return new IbcmdRunResult(-1, string.Empty, "ibcmd executable not found.", false);

        var psi = new ProcessStartInfo
        {
            FileName = ibcmdPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in arguments ?? Array.Empty<string>())
            psi.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start())
                return new IbcmdRunResult(-1, string.Empty, "Failed to start ibcmd process.", false);
        }
        catch (Exception ex)
        {
            return new IbcmdRunResult(-1, string.Empty, ex.Message, false);
        }

        using var timeoutCts = new CancellationTokenSource(timeout ?? DefaultTimeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

        var stdOutTask = process.StandardOutput.ReadToEndAsync();
        var stdErrTask = process.StandardError.ReadToEndAsync();

        try
        {
            await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            if (ct.IsCancellationRequested)
                throw;
            return new IbcmdRunResult(-1, string.Empty, "ibcmd timed out.", TimedOut: true);
        }

        var stdout = await stdOutTask.ConfigureAwait(false);
        var stderr = await stdErrTask.ConfigureAwait(false);
        return new IbcmdRunResult(process.ExitCode, stdout, stderr, TimedOut: false);
    }

    /// <summary>Читает список пользователей файловой ИБ через <c>ibcmd infobase user list</c>.</summary>
    public static async Task<(bool Ok, List<IbcmdUserEntry> Users, string Error)> ListUsersAsync(
        Infobase infobase,
        string? userName = null,
        string? password = null,
        CancellationToken ct = default)
    {
        if (infobase?.Connection?.Type != ConnectionType.File || string.IsNullOrWhiteSpace(infobase.Connection.FilePath))
            return (false, new List<IbcmdUserEntry>(), "ibcmd user list requires a file infobase path.");

        var exe = ResolveExecutablePath(infobase);
        if (string.IsNullOrWhiteSpace(exe))
            return (false, new List<IbcmdUserEntry>(), "ibcmd executable not found in installed 1C platforms.");

        var args = new List<string> { "infobase", "user", "list" };
        args.AddRange(BuildFileInfobaseArgs(infobase.Connection.FilePath, userName, password));

        var res = await RunAsync(exe, args, DefaultTimeout, ct).ConfigureAwait(false);
        if (!res.Success)
            return (false, new List<IbcmdUserEntry>(), string.IsNullOrWhiteSpace(res.StdErr) ? $"ibcmd exit code {res.ExitCode}" : res.StdErr.Trim());

        return (true, ParseUserListOutput(res.StdOut), string.Empty);
    }

    /// <summary>Читает имя и версию конфигурации файловой ИБ через <c>ibcmd infobase config info</c>.</summary>
    public static async Task<(bool Ok, IbcmdConfigInfo? Info, string Error)> GetConfigInfoAsync(
        Infobase infobase,
        string? userName = null,
        string? password = null,
        CancellationToken ct = default)
    {
        if (infobase?.Connection?.Type != ConnectionType.File || string.IsNullOrWhiteSpace(infobase.Connection.FilePath))
            return (false, null, "ibcmd config info requires a file infobase path.");

        var exe = ResolveExecutablePath(infobase);
        if (string.IsNullOrWhiteSpace(exe))
            return (false, null, "ibcmd executable not found in installed 1C platforms.");

        var args = new List<string> { "infobase", "config", "info" };
        args.AddRange(BuildFileInfobaseArgs(infobase.Connection.FilePath, userName, password));

        var res = await RunAsync(exe, args, DefaultTimeout, ct).ConfigureAwait(false);
        if (!res.Success)
            return (false, null, string.IsNullOrWhiteSpace(res.StdErr) ? $"ibcmd exit code {res.ExitCode}" : res.StdErr.Trim());

        return (true, ParseConfigInfoOutput(res.StdOut), string.Empty);
    }

    /// <summary>
    /// Разбирает YAML-подобный вывод <c>ibcmd infobase user list</c> в список пользователей.
    /// Каждая запись начинается с <c>name:</c> или <c>- name:</c>.
    /// </summary>
    public static List<IbcmdUserEntry> ParseUserListOutput(string output)
    {
        var result = new List<IbcmdUserEntry>();
        if (string.IsNullOrWhiteSpace(output))
            return result;

        IbcmdUserEntry? current = null;
        bool inRoles = false;

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed == "---")
                continue;

            var isNewBlock = trimmed.StartsWith("- ", StringComparison.Ordinal);
            var clean = isNewBlock ? trimmed[2..].Trim() : trimmed;

            if (inRoles && isNewBlock && !clean.Contains(':'))
            {
                if (current is not null && !string.IsNullOrWhiteSpace(clean))
                    current.Roles.Add(Unquote(clean));
                continue;
            }

            var colon = clean.IndexOf(':');
            if (colon <= 0)
                continue;

            var key = clean[..colon].Trim().ToLowerInvariant();
            var value = Unquote(clean[(colon + 1)..].Trim());

            if (key == "name" && (isNewBlock || current is null || !string.IsNullOrEmpty(current.Name)))
            {
                current = new IbcmdUserEntry { Name = value };
                result.Add(current);
                inRoles = false;
                continue;
            }

            if (current is null)
            {
                current = new IbcmdUserEntry();
                result.Add(current);
            }

            inRoles = false;
            switch (key)
            {
                case "name":
                    current.Name = value;
                    break;
                case "descr" or "full-name" or "fullname":
                    current.FullName = value;
                    break;
                case "roles":
                    inRoles = true;
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        foreach (var r in value.Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries))
                            current.Roles.Add(Unquote(r.Trim()));
                        inRoles = false;
                    }
                    break;
                case "standard-authentication" or "allow-standard-authentication":
                    current.StandardAuthentication = ParseBool(value);
                    break;
                case "os-authentication" or "allow-os-authentication":
                    current.OsAuthentication = ParseBool(value);
                    break;
                case "show-in-list" or "show":
                    current.ShowInList = ParseBool(value);
                    break;
            }
        }

        return result.Where(u => !string.IsNullOrWhiteSpace(u.Name)).ToList();
    }

    /// <summary>Разбирает YAML-подобный вывод <c>ibcmd infobase config info</c>.</summary>
    public static IbcmdConfigInfo ParseConfigInfoOutput(string output)
    {
        var info = new IbcmdConfigInfo();
        if (string.IsNullOrWhiteSpace(output))
            return info;

        foreach (var rawLine in output.Split('\n'))
        {
            var trimmed = rawLine.Trim();
            var colon = trimmed.IndexOf(':');
            if (colon <= 0) continue;
            var key = trimmed[..colon].Trim().ToLowerInvariant();
            var value = Unquote(trimmed[(colon + 1)..].Trim());
            switch (key)
            {
                case "name":
                    info.Name = value;
                    break;
                case "version":
                    info.Version = value;
                    break;
                case "vendor":
                    info.Vendor = value;
                    break;
            }
        }
        return info;
    }

    private static string Unquote(string s)
    {
        if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '\'' && s[^1] == '\'')))
            return s[1..^1];
        return s;
    }

    private static bool ParseBool(string value)
        => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase)
           || value == "1";
}

public readonly record struct IbcmdRunResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    bool TimedOut)
{
    public bool Success => ExitCode == 0 && !TimedOut;
}

public sealed class IbcmdUserEntry
{
    public string Name { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = new();
    public bool StandardAuthentication { get; set; }
    public bool OsAuthentication { get; set; }
    public bool ShowInList { get; set; }
}

public sealed class IbcmdConfigInfo
{
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Vendor { get; set; } = string.Empty;
}
