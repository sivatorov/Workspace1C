using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Workspace1C.Services;

/// <summary>
/// Результат прямой проверки существования базы данных на сервере СУБД по SQL
/// (issue #197).
/// <list type="bullet">
/// <item><see cref="Exists"/> — база уверенно найдена (блокирует создание);</item>
/// <item><see cref="NotExists"/> — успешный ответ СУБД: базы нет (создание продолжается);</item>
/// <item><see cref="Unknown"/> — утилита не найдена, таймаут или ошибка авторизации
/// (fail-open: создание продолжается, факт пишется в журнал).</item>
/// </list>
/// </summary>
public enum DbmsDatabaseProbeResult
{
    Exists,
    NotExists,
    Unknown
}

/// <summary>
/// Прямая проверка существования базы данных на сервере СУБД по SQL (issue #197).
/// <para>
/// Проверка по списку приложения (<c>CreateInfobaseService.ServerBaseExists</c>) и по
/// кластеру/RAC (<c>ClusterInfobaseDuplicateDetector</c>) не заменяют эту: список может
/// не содержать базу, а RAC зависит от запущенной службы RAS. Здесь используются
/// введённые пользователем данные сервера СУБД (DBSrvr/DB/DBUID/DBPwd): MSSQL Server —
/// <c>sqlcmd</c>, PostgreSQL — <c>psql</c> (пароль передаётся переменной окружения
/// <c>PGPASSWORD</c>, а не аргументом командной строки).
/// </para>
/// <para>
/// Построение команд и классификация вывода — чистые функции (покрыты юнит-тестами).
/// Запуск утилиты подменяется <see cref="RunToolOverride"/> (как в
/// <see cref="DbmsBackupService"/>). Fail-open: <see cref="DbmsDatabaseProbeResult.Unknown"/>
/// создание НЕ блокирует.
/// </para>
/// </summary>
public static class DbmsDatabaseExistenceProbe
{
    /// <summary>Таймаут одной пробы (issue #197): не дольше 10 секунд.</summary>
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    private const string MsSqlDbms = "MSSQLServer";
    private const string PostgreSqlDbms = "PostgreSQL";

    /// <summary>True — тип СУБД MSSQL Server (без учёта регистра).</summary>
    internal static bool IsMsSql(string? dbms) =>
        string.Equals((dbms ?? string.Empty).Trim(), MsSqlDbms, StringComparison.OrdinalIgnoreCase);

    /// <summary>True — тип СУБД PostgreSQL (без учёта регистра).</summary>
    internal static bool IsPostgreSql(string? dbms) =>
        string.Equals((dbms ?? string.Empty).Trim(), PostgreSqlDbms, StringComparison.OrdinalIgnoreCase);

    /// <summary>True — тип СУБД поддерживает прямую SQL-проверку (MSSQL Server/PostgreSQL).</summary>
    internal static bool IsSupportedDbms(string? dbms) => IsMsSql(dbms) || IsPostgreSql(dbms);

    /// <summary>
    /// Строит SQL-запрос проверки существования базы для MSSQL Server. Имя базы
    /// экранируется (<c>'</c> → <c>''</c>), чтобы кавычка в имени не ломала запрос.
    /// </summary>
    public static string BuildMsSqlDatabaseExistsQuery(string dbName)
    {
        var db = (dbName ?? string.Empty).Replace("'", "''");
        return $"SET NOCOUNT ON; SELECT CASE WHEN DB_ID(N'{db}') IS NULL THEN 0 ELSE 1 END";
    }

    /// <summary>
    /// Аргументы <c>sqlcmd</c> для проверки базы (issue #197):
    /// <c>-S host[,port] -b -h -1</c>, затем <c>-E</c> (если пользователь пуст —
    /// проверка подлинности Windows) либо <c>-U user -P password</c>, затем
    /// <c>-Q <query></c>. Формат сервера с портом — как в
    /// <see cref="DbmsBackupService.BuildSqlCmdArguments"/> («host,NNNN»).
    /// </summary>
    public static List<string> BuildSqlCmdProbeArguments(string host, int port, string user,
        string password, string dbName)
    {
        var server = (host ?? string.Empty).Trim();
        if (port > 0)
            server += "," + port.ToString(CultureInfo.InvariantCulture);

        var args = new List<string> { "-S", server, "-b", "-h", "-1" };
        if (string.IsNullOrWhiteSpace(user))
            args.Add("-E");
        else
            args.AddRange(new[] { "-U", user.Trim(), "-P", password ?? string.Empty });

        args.AddRange(new[] { "-Q", BuildMsSqlDatabaseExistsQuery(dbName) });
        return args;
    }

    /// <summary>
    /// Аргументы <c>psql</c> для проверки базы (issue #197):
    /// <c>-h host [-p port] [-U user] -tAc "SELECT 1 FROM pg_database WHERE datname = '<db>'"</c>.
    /// Имя базы экранируется (<c>'</c> → <c>''</c>). Пароль в аргументах НЕ передаётся —
    /// он задаётся переменной окружения <c>PGPASSWORD</c> (как pg_dump в
    /// <see cref="DbmsBackupService"/>).
    /// </summary>
    public static List<string> BuildPgProbeArguments(string host, int port, string user, string dbName)
    {
        var args = new List<string> { "-h", (host ?? string.Empty).Trim() };
        if (port > 0)
        {
            args.Add("-p");
            args.Add(port.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(user))
        {
            args.Add("-U");
            args.Add(user.Trim());
        }

        args.Add("-tAc");
        args.Add($"SELECT 1 FROM pg_database WHERE datname = '{EscapePgName(dbName)}'");
        return args;
    }

    private static string EscapePgName(string? dbName) =>
        (dbName ?? string.Empty).Replace("'", "''");

    /// <summary>
    /// Классифицирует вывод утилиты проверки (issue #197). Особенности форматов:
    /// <list type="bullet">
    /// <item><c>psql -tA</c> возвращает <c>1</c> при наличии базы и пусто при отсутствии;</item>
    /// <item><c>sqlcmd -h -1</c> возвращает <c>1</c>/<c>0</c>.</item>
    /// </list>
    /// Успешный код возврата с содержательной строкой <c>1</c> → <see cref="DbmsDatabaseProbeResult.Exists"/>;
    /// успешный код и пусто/<c>0</c> → <see cref="DbmsDatabaseProbeResult.NotExists"/>;
    /// иначе (неуспешный код, ошибка авторизации, неожиданный вывод) →
    /// <see cref="DbmsDatabaseProbeResult.Unknown"/> (fail-open).
    /// </summary>
    public static DbmsDatabaseProbeResult ClassifyProbeOutput(int exitCode, string? stdout, string? stderr)
    {
        if (exitCode != 0)
            return DbmsDatabaseProbeResult.Unknown;

        var line = FirstMeaningfulLine(stdout);
        if (line == "1")
            return DbmsDatabaseProbeResult.Exists;
        if (line is null or "0")
            return DbmsDatabaseProbeResult.NotExists;

        return DbmsDatabaseProbeResult.Unknown;
    }

    /// <summary>Первая непустая строка вывода (или null).</summary>
    private static string? FirstMeaningfulLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        foreach (var raw in text!.Split('\n', '\r'))
        {
            var line = raw.Trim();
            if (line.Length > 0)
                return line;
        }

        return null;
    }

    /// <summary>Штатный запуск утилиты (без тестовой подмены).</summary>
    private static readonly Func<string, IReadOnlyList<string>, TimeSpan?, IDictionary<string, string>?,
        CancellationToken, Task<ProcessRunResult>> DefaultRunToolOverride =
        (fileName, args, timeout, environment, ct) =>
            ProcessRunner.RunAsync(fileName, args, timeout: timeout, environment: environment, ct: ct);

    private static Func<string, IReadOnlyList<string>, TimeSpan?, IDictionary<string, string>?,
        CancellationToken, Task<ProcessRunResult>> _runToolOverride = DefaultRunToolOverride;

    /// <summary>
    /// Точка подмены запуска утилит (тесты). По умолчанию — <see cref="ProcessRunner"/>.
    /// Формат делегата совпадает с <see cref="DbmsBackupService.RunToolOverride"/>.
    /// </summary>
    public static Func<string, IReadOnlyList<string>, TimeSpan?, IDictionary<string, string>?,
        CancellationToken, Task<ProcessRunResult>> RunToolOverride
    {
        get => _runToolOverride;
        set => _runToolOverride = value ?? DefaultRunToolOverride;
    }

    /// <summary>Запуск утилиты на выделенном потоке (как в DbmsBackupService).</summary>
    private static Task<ProcessRunResult> RunToolAsync(string fileName, IReadOnlyList<string> args,
        TimeSpan? timeout, IDictionary<string, string>? environment, CancellationToken ct) =>
        BlockingIo.RunAsync(() => RunToolOverride(fileName, args, timeout, environment, ct), ct);

    /// <summary>
    /// Асинхронная проверка существования базы на сервере СУБД (issue #197). Для
    /// неподдерживаемой СУБД или незаполненных данных — <see cref="DbmsDatabaseProbeResult.Unknown"/>.
    /// Таймаут — <see cref="ProbeTimeout"/> (≤ 10 с). Пароль не пишется в аргументы
    /// (PostgreSQL — <c>PGPASSWORD</c>); логирование результата — за вызывающим кодом.
    /// </summary>
    public static async Task<DbmsDatabaseProbeResult> ProbeAsync(string? dbms, string? host, int port,
        string? dbName, string? user, string? password, CancellationToken ct = default)
    {
        if (!IsSupportedDbms(dbms))
            return DbmsDatabaseProbeResult.Unknown;

        var hostValue = (host ?? string.Empty).Trim();
        var dbValue = (dbName ?? string.Empty).Trim();
        if (hostValue.Length == 0 || dbValue.Length == 0)
            return DbmsDatabaseProbeResult.Unknown;

        var isPg = IsPostgreSql(dbms);
        var toolName = isPg ? "psql" : "sqlcmd";
        var tool = OperatingSystem.IsWindows() ? toolName + ".exe" : toolName;

        List<string> args;
        IDictionary<string, string>? environment = null;
        if (isPg)
        {
            args = BuildPgProbeArguments(hostValue, port, user ?? string.Empty, dbValue);
            if (!string.IsNullOrEmpty(password))
                environment = new Dictionary<string, string> { ["PGPASSWORD"] = password };
        }
        else
        {
            args = BuildSqlCmdProbeArguments(hostValue, port, user ?? string.Empty,
                password ?? string.Empty, dbValue);
        }

        ProcessRunResult run;
        try
        {
            run = await RunToolAsync(tool, args, ProbeTimeout, environment, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Любой сбой запуска/чтения — fail-open: создание не блокируем.
            return DbmsDatabaseProbeResult.Unknown;
        }

        if (run.StartError is not null || run.TimedOut || run.Canceled)
            return DbmsDatabaseProbeResult.Unknown;

        return ClassifyProbeOutput(run.ExitCode, run.StdOut, run.StdErr);
    }

    /// <summary>
    /// Синхронная обёртка <see cref="ProbeAsync"/> (issue #197) для вызова из
    /// синхронного <c>CreateInfobaseService.TryCreate</c>. Запуск идёт на выделенном
    /// потоке (<see cref="BlockingIo"/>), поэтому UI-поток не «зависает» на процессах,
    /// но ожидание ограничено <see cref="ProbeTimeout"/> (≤ 10 с).
    /// </summary>
    public static DbmsDatabaseProbeResult Probe(string? dbms, string? host, int port,
        string? dbName, string? user, string? password) =>
        ProbeAsync(dbms, host, port, dbName, user, password).GetAwaiter().GetResult();
}
