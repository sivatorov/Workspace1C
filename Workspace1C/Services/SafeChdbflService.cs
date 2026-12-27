using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Безопасный кроссплатформенный сервис проверки и восстановления файловых баз (<c>chdbfl</c>):
/// 1) Режим «Только проверка» (read-only, без флага <c>-r</c>);
/// 2) Перед запуском исправления (<c>-r</c>) ОБЯЗАТЕЛЬНО создаёт резервную копию <c>1Cv8.1CD</c>;
/// 3) Разбирает вывод <c>chdbfl</c> на структурированные ошибки целостности.
/// </summary>
public static class SafeChdbflService
{
    public const string FileBaseFileName = "1Cv8.1CD";

    /// <summary>Возвращает полный путь к <c>1Cv8.1CD</c> файловой базы или null.</summary>
    public static string? ResolveDatabaseFilePath(Infobase? infobase)
    {
        if (infobase?.Connection?.Type != ConnectionType.File)
            return null;
        var dir = infobase.Connection.FilePath;
        if (string.IsNullOrWhiteSpace(dir))
            return null;
        var candidate = File.Exists(dir) ? dir : Path.Combine(dir, FileBaseFileName);
        return File.Exists(candidate) ? candidate : null;
    }

    /// <summary>Формирует аргументы запуска <c>chdbfl</c> (<c>-c</c> только проверка, <c>-c -r</c> проверка + исправление).</summary>
    public static IReadOnlyList<string> BuildArguments(string dbFilePath, bool repair)
    {
        var args = new List<string> { "-c" };
        if (repair)
            args.Add("-r");
        args.Add("-f");
        args.Add(dbFilePath);
        return args;
    }

    /// <summary>Создаёт обязательную резервную копию <c>1Cv8.1CD</c> перед исправлением.</summary>
    public static async Task<string> CreateSafetyBackupAsync(string dbFilePath, string? backupDirectory = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dbFilePath) || !File.Exists(dbFilePath))
            throw new FileNotFoundException("1Cv8.1CD not found.", dbFilePath);

        var targetDir = !string.IsNullOrWhiteSpace(backupDirectory)
            ? backupDirectory
            : Path.GetDirectoryName(dbFilePath)!;
        Directory.CreateDirectory(targetDir);

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var backupPath = Path.Combine(targetDir, $"1Cv8.chdbfl-backup-{stamp}.1CD");

        await using var source = new FileStream(dbFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, useAsync: true);
        await using var dest = new FileStream(backupPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024, useAsync: true);
        await source.CopyToAsync(dest, ct).ConfigureAwait(false);
        return backupPath;
    }

    /// <summary>Запускает <c>chdbfl</c> асинхронно. В режиме <paramref name="repair"/>=true сначала создаёт копию <c>1Cv8.1CD</c>.</summary>
    public static async Task<ChdbflRunReport> RunAsync(
        Infobase infobase,
        bool repair,
        string? backupDirectory = null,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        var dbFile = ResolveDatabaseFilePath(infobase);
        if (string.IsNullOrWhiteSpace(dbFile))
            return new ChdbflRunReport(false, -1, null, string.Empty, "Файл 1Cv8.1CD не найден (поддерживаются только файловые базы).", Array.Empty<string>());

        var binDir = OneCPlatformLocator.ResolveBinDirectory(infobase);
        var exe = string.IsNullOrWhiteSpace(binDir) ? null : OneCPlatformLocator.FindInBinDir(binDir, "chdbfl");
        if (string.IsNullOrWhiteSpace(exe))
            return new ChdbflRunReport(false, -1, null, string.Empty, "Утилита chdbfl не найдена в каталоге установленной платформы 1С.", Array.Empty<string>());

        string? backupPath = null;
        if (repair)
        {
            progress?.Report("Создание обязательной резервной копии 1Cv8.1CD перед исправлением…");
            backupPath = await CreateSafetyBackupAsync(dbFile, backupDirectory, ct).ConfigureAwait(false);
            progress?.Report($"Резервная копия создана: {backupPath}");
        }

        progress?.Report(repair ? "Запуск chdbfl в режиме проверки и исправления…" : "Запуск chdbfl в режиме «только проверка»…");
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in BuildArguments(dbFile, repair))
            psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        process.Start();
        var stdOutTask = process.StandardOutput.ReadToEndAsync();
        var stdErrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync(ct).ConfigureAwait(false);

        var stdout = await stdOutTask.ConfigureAwait(false);
        var stderr = await stdErrTask.ConfigureAwait(false);
        var issues = ParseIssues(stdout + "\n" + stderr);
        return new ChdbflRunReport(process.ExitCode == 0 && issues.Count == 0, process.ExitCode, backupPath, stdout, stderr, issues);
    }

    /// <summary>Выделяет строки с ошибками целостности из вывода <c>chdbfl</c>.</summary>
    public static IReadOnlyList<string> ParseIssues(string output)
    {
        var issues = new List<string>();
        if (string.IsNullOrWhiteSpace(output))
            return issues;

        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;
            if (line.Contains("ошибк", StringComparison.OrdinalIgnoreCase)
                || line.Contains("поврежд", StringComparison.OrdinalIgnoreCase)
                || line.Contains("error", StringComparison.OrdinalIgnoreCase)
                || line.Contains("corrupt", StringComparison.OrdinalIgnoreCase)
                || line.Contains("разрушен", StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(line);
            }
        }
        return issues;
    }
}

public sealed record ChdbflRunReport(
    bool Healthy,
    int ExitCode,
    string? SafetyBackupPath,
    string StdOut,
    string StdErr,
    IReadOnlyList<string> DetectedIssues);
