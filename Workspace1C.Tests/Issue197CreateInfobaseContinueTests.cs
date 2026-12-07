using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Коллекция, сериализующая тесты, которые меняют статическую подмену
/// <see cref="DbmsDatabaseExistenceProbe.RunToolOverride"/> (issue #197): иначе
/// параллельный прогон с <see cref="Issue197SqlDatabaseExistenceTests"/> дал бы гонку.
/// Обычная (не изолированная) коллекция: сериализует только эти два класса между собой
/// и не меняет глобальное расписание остальных тестов.
/// </summary>
[CollectionDefinition("DbmsProbeState")]
public sealed class DbmsProbeStateCollection { }

/// <summary>
/// Issue #197: при обнаружении существующей базы в СУБД (прямая SQL-проба) создание
/// НЕ блокируется жёстко — сервис возвращает <see cref="CreateInfobaseResultKind.AlreadyExists"/>
/// с <see cref="CreateInfobaseResult.CanContinue"/>=true («требуется подтверждение»).
/// При повторном вызове с <c>confirmDatabaseExists: true</c> создание продолжается
/// (сценарий добавления базы в другой кластер). Жёсткие блоки (файловая база, дубликат
/// в списке баз на сервере 1С) и fail-open (Unknown/NotExists) сохраняются.
/// </summary>
[Collection("DbmsProbeState")]
public sealed class Issue197CreateInfobaseContinueTests : IDisposable
{
    private readonly string _tempDir;

    public Issue197CreateInfobaseContinueTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "cm_issue197_cont_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            /* временный каталог мог быть занят */
        }
    }

    /// <summary>Клиент-серверный запрос с данными формы СУБД (MSSQL Server).</summary>
    private static CreateInfobaseRequest ServerRequest() => new()
    {
        Name = "Test",
        IsFile = false,
        Server = "srv",
        ServerPort = "1541",
        DatabaseName = "NewRef",
        // Заведомо отсутствующая платформа: если создание идёт дальше пробы,
        // OneCLauncher не найдёт exe и вернёт CreateFailed.
        PlatformVersion = "0.0.0",
        Dbms = "MSSQLServer",
        DbServer = "localhost",
        DbPort = "1433",
        DbName = "erp",
        DbUser = "sa",
        DbPassword = "p@ss",
        CreateSqlDatabase = true
    };

    // ---------------------- SQL-проба: подтверждение и продолжение ----------------------

    [Fact]
    public void TryCreate_ProbeExists_WithoutFlag_RequiresConfirmation()
    {
        WithProbe(exitCode: 0, stdout: "1", () =>
        {
            var service = new CreateInfobaseService(new FakeRepository());
            var result = service.TryCreate(ServerRequest(), confirmVersionMismatch: false);

            Assert.Equal(CreateInfobaseResultKind.AlreadyExists, result.Kind);
            // «Требуется подтверждение»: окно покажет диалог «Продолжить»/«Отмена».
            Assert.True(result.CanContinue);
            // Сообщение построено по SQL-специфичному ключу (как и до подтверждения).
            Assert.Equal(
                LocalizationManager.T("CreateInfobase.AlreadyExistsSqlDatabaseFormat"),
                result.ErrorMessage);
        });
    }

    [Fact]
    public void TryCreate_ProbeExists_WithFlag_ContinuesCreation()
    {
        WithProbe(exitCode: 0, stdout: "1", () =>
        {
            var service = new CreateInfobaseService(new FakeRepository());
            var result = service.TryCreate(
                ServerRequest(), confirmVersionMismatch: false, confirmDatabaseExists: true);

            // Пользователь подтвердил продолжение: создание пошло дальше пробы
            // (платформа «0.0.0» не найдена → CreateFailed).
            Assert.Equal(CreateInfobaseResultKind.CreateFailed, result.Kind);
            Assert.False(result.CanContinue);
        });
    }

    [Fact]
    public void TryCreate_ProbeNotExists_ContinuesWithoutConfirmation()
    {
        // Базы нет — создание продолжается без диалога (fail-open/обычный путь).
        WithProbe(exitCode: 0, stdout: "", () =>
        {
            var service = new CreateInfobaseService(new FakeRepository());
            var result = service.TryCreate(ServerRequest(), confirmVersionMismatch: false);

            Assert.Equal(CreateInfobaseResultKind.CreateFailed, result.Kind);
            Assert.False(result.CanContinue);
        });
    }

    [Fact]
    public void TryCreate_ProbeUnknown_ContinuesWithoutConfirmation()
    {
        // Утилита не найдена — fail-open: создание продолжается без диалога.
        var previous = DbmsDatabaseExistenceProbe.RunToolOverride;
        DbmsDatabaseExistenceProbe.RunToolOverride = (_, _, _, _, _) =>
            Task.FromResult(new ProcessRunResult { StartError = "sqlcmd: not found" });
        try
        {
            var service = new CreateInfobaseService(new FakeRepository());
            var result = service.TryCreate(ServerRequest(), confirmVersionMismatch: false);

            Assert.Equal(CreateInfobaseResultKind.CreateFailed, result.Kind);
            Assert.False(result.CanContinue);
        }
        finally
        {
            DbmsDatabaseExistenceProbe.RunToolOverride = previous;
        }
    }

    // ---------------------- Жёсткие блоки сохраняются ----------------------

    [Fact]
    public void TryCreate_FileBaseExists_RemainsHardBlocked()
    {
        // Файловая база (маркер 1Cv8.1CD) — по-прежнему жёсткий блок, без «Продолжить».
        var dir = Path.Combine(_tempDir, "filebase");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "1Cv8.1CD"), "base");

        var service = new CreateInfobaseService(new FakeRepository());
        var result = service.TryCreate(new CreateInfobaseRequest
        {
            Name = "Test",
            IsFile = true,
            FilePath = dir,
            PlatformVersion = "8.3.27"
        }, confirmVersionMismatch: false);

        Assert.Equal(CreateInfobaseResultKind.AlreadyExists, result.Kind);
        Assert.False(result.CanContinue);
    }

    [Fact]
    public void TryCreate_ServerBaseExists_RemainsHardBlocked()
    {
        // Дубликат в списке баз на сервере 1С — по-прежнему жёсткий блок, без «Продолжить».
        var repo = new FakeRepository();
        repo.Infobases.Add(new Infobase
        {
            Name = "Acc",
            Connection = new ConnectionSettings
            {
                Type = ConnectionType.ClientServer,
                Server = "srv",
                Port = 1541,
                DatabaseName = "Acc"
            }
        });
        var service = new CreateInfobaseService(repo);

        var result = service.TryCreate(new CreateInfobaseRequest
        {
            Name = "Test",
            IsFile = false,
            Server = "srv",
            ServerPort = "1541",
            DatabaseName = "Acc",
            PlatformVersion = "8.3.27"
        }, confirmVersionMismatch: false);

        Assert.Equal(CreateInfobaseResultKind.AlreadyExists, result.Kind);
        Assert.False(result.CanContinue);
    }

    /// <summary>Подменяет запуск утилиты пробы на заданный результат и восстанавливает его.</summary>
    private static void WithProbe(int exitCode, string stdout, Action action)
    {
        var previous = DbmsDatabaseExistenceProbe.RunToolOverride;
        DbmsDatabaseExistenceProbe.RunToolOverride = (_, _, _, _, _) =>
            Task.FromResult(new ProcessRunResult { ExitCode = exitCode, StdOut = stdout });
        try
        {
            action();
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
