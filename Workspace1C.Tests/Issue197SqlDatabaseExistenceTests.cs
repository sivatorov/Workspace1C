using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Прямая проверка существования базы на сервере СУБД по SQL (issue #197):
/// построение команд <c>sqlcmd</c>/<c>psql</c>, классификация вывода и интеграция
/// в <see cref="CreateInfobaseService.TryCreate"/> через подмену
/// <see cref="DbmsDatabaseExistenceProbe.RunToolOverride"/>. Проверка не зависит от
/// запущенной службы RAS (в отличие от RAC) и использует данные формы
/// (DBSrvr/DB/DBUID/DBPwd).
/// </summary>
/// <remarks>
/// Коллекция <c>DbmsProbeState</c> сериализует тесты, меняющие статическую подмену
/// <see cref="DbmsDatabaseExistenceProbe.RunToolOverride"/> (issue #197), — иначе
/// параллельный прогон с <see cref="Issue197CreateInfobaseContinueTests"/> дал бы гонку.
/// </remarks>
[Collection("DbmsProbeState")]
public sealed class Issue197SqlDatabaseExistenceTests
{
    // ---------------------- BuildMsSqlDatabaseExistsQuery ----------------------

    [Fact]
    public void BuildMsSqlDatabaseExistsQuery_ContainsDbIdCheck()
    {
        var query = DbmsDatabaseExistenceProbe.BuildMsSqlDatabaseExistsQuery("erp");
        Assert.Contains("SET NOCOUNT ON", query);
        Assert.Contains("DB_ID(N'erp')", query);
        Assert.Contains("THEN 0 ELSE 1", query);
    }

    [Fact]
    public void BuildMsSqlDatabaseExistsQuery_EscapesSingleQuote()
    {
        var query = DbmsDatabaseExistenceProbe.BuildMsSqlDatabaseExistsQuery("o'brien");
        Assert.Contains("DB_ID(N'o''brien')", query);
        Assert.DoesNotContain("DB_ID(N'o'brien')", query);
    }

    // ---------------------- BuildSqlCmdProbeArguments ----------------------

    [Fact]
    public void BuildSqlCmdProbeArguments_WithUserAndPort_UsesUserAndPassword()
    {
        var args = DbmsDatabaseExistenceProbe.BuildSqlCmdProbeArguments(
            "localhost", 1433, "sa", "secret", "erp");

        Assert.Equal("-S", args[0]);
        Assert.Equal("localhost,1433", args[1]);
        Assert.Contains("-b", args);
        Assert.Contains("-h", args);
        Assert.Contains("-1", args);
        Assert.DoesNotContain("-E", args);
        Assert.Equal("sa", args[args.IndexOf("-U") + 1]);
        Assert.Equal("secret", args[args.IndexOf("-P") + 1]);

        var queryIndex = args.IndexOf("-Q");
        Assert.True(queryIndex >= 0);
        Assert.Contains("DB_ID(N'erp')", args[queryIndex + 1]);
    }

    [Fact]
    public void BuildSqlCmdProbeArguments_EmptyUser_UsesWindowsAuth()
    {
        var args = DbmsDatabaseExistenceProbe.BuildSqlCmdProbeArguments("srv", 0, "", "", "erp");

        Assert.Contains("-E", args);
        Assert.DoesNotContain("-U", args);
        Assert.DoesNotContain("-P", args);
        // Порт 0 — только host, без «,порт».
        Assert.Equal("srv", args[1]);
    }

    // ---------------------- BuildPgProbeArguments ----------------------

    [Fact]
    public void BuildPgProbeArguments_NoPasswordInArgs()
    {
        var args = DbmsDatabaseExistenceProbe.BuildPgProbeArguments("localhost", 5432, "postgres", "erp");

        Assert.Equal("-h", args[0]);
        Assert.Equal("localhost", args[1]);
        Assert.Equal("5432", args[args.IndexOf("-p") + 1]);
        Assert.Equal("postgres", args[args.IndexOf("-U") + 1]);

        var queryIndex = args.IndexOf("-tAc");
        Assert.True(queryIndex >= 0);
        Assert.Contains("pg_database", args[queryIndex + 1]);
        Assert.Contains("datname = 'erp'", args[queryIndex + 1]);

        // Пароль в аргументах НЕ передаётся — только через переменную PGPASSWORD.
        Assert.DoesNotContain("-P", args);
        Assert.DoesNotContain("-W", args);
    }

    [Fact]
    public void BuildPgProbeArguments_EscapesDbName()
    {
        var args = DbmsDatabaseExistenceProbe.BuildPgProbeArguments("h", 0, "", "o'brien");
        var queryIndex = args.IndexOf("-tAc");
        Assert.Contains("datname = 'o''brien'", args[queryIndex + 1]);
        // Порт 0 — без -p.
        Assert.DoesNotContain("-p", args);
    }

    // ---------------------- ClassifyProbeOutput ----------------------

    [Theory]
    [InlineData(0, "1", "Exists")]        // sqlcmd: база есть
    [InlineData(0, "1\r\n", "Exists")]    // psql -tA: база есть
    [InlineData(0, "0", "NotExists")]     // sqlcmd: базы нет
    [InlineData(0, "", "NotExists")]      // psql -tA: базы нет
    [InlineData(0, "   ", "NotExists")]
    [InlineData(0, null, "NotExists")]
    [InlineData(1, "", "Unknown")]                 // ненулевой код возврата
    [InlineData(1, "Login failed for user", "Unknown")] // ошибка авторизации
    [InlineData(0, "unexpected output", "Unknown")]     // неожиданный вывод
    public void ClassifyProbeOutput_Matrix(int exitCode, string? stdout, string expected)
    {
        var result = DbmsDatabaseExistenceProbe.ClassifyProbeOutput(exitCode, stdout, "stderr");
        Assert.Equal(expected, result.ToString());
    }

    // ---------------------- IsSqlProbeApplicable ----------------------

    [Theory]
    [InlineData("MSSQLServer", true, "erp", "localhost", true)]
    [InlineData("PostgreSQL", true, "erp", "localhost", true)]
    [InlineData("mssqlserver", true, "erp", "localhost", true)] // регистр не важен
    [InlineData("MSSQLServer", false, "erp", "localhost", false)] // CreateSqlDatabase=false
    [InlineData("MSSQLServer", true, "", "localhost", false)]     // нет имени БД
    [InlineData("MSSQLServer", true, "erp", "", false)]           // нет сервера СУБД
    [InlineData("IBMDB2", true, "erp", "localhost", false)]       // неподдерживаемая СУБД
    [InlineData("Oracle", true, "erp", "localhost", false)]
    [InlineData(null, false, null, null, false)]                  // файловая база
    public void IsSqlProbeApplicable_Matrix(string? dbms, bool createSqlDatabase,
        string? dbName, string? dbServer, bool expected)
    {
        Assert.Equal(expected,
            CreateInfobaseService.IsSqlProbeApplicable(dbms, createSqlDatabase, dbName, dbServer));
    }

    // ---------------------- SplitDbServer ----------------------

    [Fact]
    public void SplitDbServer_MsSql_CommaPort()
    {
        var (host, port) = CreateInfobaseService.SplitDbServer("MSSQLServer", "localhost,1433", "");
        Assert.Equal("localhost", host);
        Assert.Equal(1433, port);
    }

    [Fact]
    public void SplitDbServer_PostgreSql_SpacePort()
    {
        var (host, port) = CreateInfobaseService.SplitDbServer("PostgreSQL", "localhost port=5433", "");
        Assert.Equal("localhost", host);
        Assert.Equal(5433, port);
    }

    [Fact]
    public void SplitDbServer_SeparatePortField()
    {
        var (host, port) = CreateInfobaseService.SplitDbServer("MSSQLServer", "localhost", "1433");
        Assert.Equal("localhost", host);
        Assert.Equal(1433, port);
    }

    [Fact]
    public void SplitDbServer_NoPort()
    {
        var (host, port) = CreateInfobaseService.SplitDbServer("MSSQLServer", "localhost", "");
        Assert.Equal("localhost", host);
        Assert.Equal(0, port);
    }

    // ---------------------- Интеграция TryCreate через подмену ----------------------

    private static CreateInfobaseRequest ServerRequest() => new()
    {
        Name = "Test",
        IsFile = false,
        Server = "srv",
        ServerPort = "1541",
        DatabaseName = "NewRef",
        // Заведомо отсутствующая платформа: если бы создание пошло дальше пробы,
        // OneCLauncher не нашёл бы exe и вернул CreateFailed.
        PlatformVersion = "0.0.0",
        Dbms = "MSSQLServer",
        DbServer = "localhost",
        DbPort = "1433",
        DbName = "erp",
        DbUser = "sa",
        DbPassword = "p@ss",
        CreateSqlDatabase = true
    };

    [Fact]
    public void TryCreate_ProbeExists_ReturnsAlreadyExists_AndDoesNotCreate()
    {
        var previous = DbmsDatabaseExistenceProbe.RunToolOverride;
        var calls = 0;
        DbmsDatabaseExistenceProbe.RunToolOverride = (_, _, _, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new ProcessRunResult { ExitCode = 0, StdOut = "1" });
        };

        try
        {
            var service = new CreateInfobaseService(new FakeRepository());
            var result = service.TryCreate(ServerRequest(), confirmVersionMismatch: false);

            // Проба выполнена ровно один раз и до создания ИБ.
            Assert.Equal(1, calls);
            Assert.Equal(CreateInfobaseResultKind.AlreadyExists, result.Kind);
            // Сообщение построено по SQL-специфичному ключу (а не по общему «уже существует»).
            // В тестовой среде LocalizationManager не инициализирован и T возвращает ключ —
            // сравниваем через сам механизм локализации, как принято в проекте.
            Assert.Equal(
                LocalizationManager.T("CreateInfobase.AlreadyExistsSqlDatabaseFormat"),
                result.ErrorMessage);
            Assert.NotEqual(
                LocalizationManager.T("CreateInfobase.AlreadyExistsServerFormat"),
                result.ErrorMessage);
        }
        finally
        {
            DbmsDatabaseExistenceProbe.RunToolOverride = previous;
        }
    }

    [Fact]
    public void TryCreate_ProbeNotExists_ContinuesCreation()
    {
        var previous = DbmsDatabaseExistenceProbe.RunToolOverride;
        var calls = 0;
        DbmsDatabaseExistenceProbe.RunToolOverride = (_, _, _, _, _) =>
        {
            Interlocked.Increment(ref calls);
            // Успешный код возврата и пустой вывод (psql -tA: базы нет).
            return Task.FromResult(new ProcessRunResult { ExitCode = 0, StdOut = "" });
        };

        try
        {
            var service = new CreateInfobaseService(new FakeRepository());
            var result = service.TryCreate(ServerRequest(), confirmVersionMismatch: false);

            Assert.Equal(1, calls);
            // Создание продолжилось: платформа «0.0.0» не найдена → CreateFailed.
            Assert.Equal(CreateInfobaseResultKind.CreateFailed, result.Kind);
        }
        finally
        {
            DbmsDatabaseExistenceProbe.RunToolOverride = previous;
        }
    }

    [Fact]
    public void TryCreate_ProbeUnknown_ContinuesCreation()
    {
        var previous = DbmsDatabaseExistenceProbe.RunToolOverride;
        var calls = 0;
        DbmsDatabaseExistenceProbe.RunToolOverride = (_, _, _, _, _) =>
        {
            Interlocked.Increment(ref calls);
            // Утилита не найдена — fail-open.
            return Task.FromResult(new ProcessRunResult { StartError = "sqlcmd: not found" });
        };

        try
        {
            var service = new CreateInfobaseService(new FakeRepository());
            var result = service.TryCreate(ServerRequest(), confirmVersionMismatch: false);

            Assert.Equal(1, calls);
            Assert.Equal(CreateInfobaseResultKind.CreateFailed, result.Kind);
        }
        finally
        {
            DbmsDatabaseExistenceProbe.RunToolOverride = previous;
        }
    }

    [Fact]
    public void TryCreate_ProbeNotApplicable_DoesNotProbe()
    {
        var previous = DbmsDatabaseExistenceProbe.RunToolOverride;
        var calls = 0;
        DbmsDatabaseExistenceProbe.RunToolOverride = (_, _, _, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new ProcessRunResult { ExitCode = 0, StdOut = "1" });
        };

        try
        {
            var request = ServerRequest();
            request.CreateSqlDatabase = false; // база на сервере СУБД не создаётся
            var service = new CreateInfobaseService(new FakeRepository());
            var result = service.TryCreate(request, confirmVersionMismatch: false);

            Assert.Equal(0, calls);
            Assert.Equal(CreateInfobaseResultKind.CreateFailed, result.Kind);
        }
        finally
        {
            DbmsDatabaseExistenceProbe.RunToolOverride = previous;
        }
    }

    /// <summary>Репозиторий в памяти: список баз и настройки живут в объекте.</summary>
    private sealed class FakeRepository : IInfobaseRepository
    {
        public List<Infobase> Infobases { get; } = new();
        public AppSettings Settings { get; set; } = new();

        public List<Infobase> Load() => Infobases;

        public void Save(List<Infobase> infobases)
        {
        }

        public Task SaveAsync(List<Infobase> infobases, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public List<Group> LoadGroups() => new();

        public void SaveGroups(List<Group> groups)
        {
        }

        public Task SaveGroupsAsync(List<Group> groups, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public AppSettings LoadSettings() => Settings;

        public void SaveSettings(AppSettings settings) => Settings = settings;

        public Task SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Settings = settings;
            return Task.CompletedTask;
        }
    }
}
