using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Проверка существования базы ДО создания (issue #197): файловая — по файлу 1Cv8.1CD,
/// клиент-серверная — по списку баз на том же сервере (Ref + сервер с учётом порта).
/// При обнаружении <see cref="CreateInfobaseService.TryCreate"/> возвращает
/// <see cref="CreateInfobaseResultKind.AlreadyExists"/> без запуска CREATEINFOBASE.
/// </summary>
public sealed class Issue197CreateInfobaseAlreadyExistsTests : IDisposable
{
    private readonly string _tempDir;

    public Issue197CreateInfobaseAlreadyExistsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "cm_issue197_ae_" + Guid.NewGuid().ToString("N"));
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

    private string CreateFileBaseDir(string name = "filebase")
    {
        var dir = Path.Combine(_tempDir, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "1Cv8.1CD"), "base");
        return dir;
    }

    // ---------------------- FileBaseExists ----------------------

    [Fact]
    public void FileBaseExists_TrueWhenMarkerFilePresent()
        => Assert.True(CreateInfobaseService.FileBaseExists(CreateFileBaseDir()));

    [Fact]
    public void FileBaseExists_FalseWhenFolderEmpty()
    {
        var dir = Path.Combine(_tempDir, "empty");
        Directory.CreateDirectory(dir);
        Assert.False(CreateInfobaseService.FileBaseExists(dir));
    }

    [Fact]
    public void FileBaseExists_FalseForMissingBlankOrNull()
    {
        Assert.False(CreateInfobaseService.FileBaseExists(Path.Combine(_tempDir, "nope")));
        Assert.False(CreateInfobaseService.FileBaseExists(""));
        Assert.False(CreateInfobaseService.FileBaseExists("   "));
        Assert.False(CreateInfobaseService.FileBaseExists(null));
    }

    // ---------------------- ServerBaseExists ----------------------

    private static Infobase ClientServer(string server, int port, string dbName) => new()
    {
        Name = dbName,
        Connection = new ConnectionSettings
        {
            Type = ConnectionType.ClientServer,
            Server = server,
            Port = port,
            DatabaseName = dbName
        }
    };

    [Fact]
    public void ServerBaseExists_TrueForSameServerAndRef()
    {
        var list = new[] { ClientServer("srv", 1541, "Acc") };
        Assert.True(CreateInfobaseService.ServerBaseExists(list, "srv", 1541, "Acc"));
    }

    [Fact]
    public void ServerBaseExists_IsCaseInsensitive()
    {
        var list = new[] { ClientServer("srv", 1541, "Acc") };
        Assert.True(CreateInfobaseService.ServerBaseExists(list, "SRV", 1541, "acc"));
    }

    [Fact]
    public void ServerBaseExists_FalseForDifferentRefOrServer()
    {
        var list = new[] { ClientServer("srv", 1541, "Acc") };
        Assert.False(CreateInfobaseService.ServerBaseExists(list, "srv", 1541, "Other"));
        Assert.False(CreateInfobaseService.ServerBaseExists(list, "other", 1541, "Acc"));
    }

    [Fact]
    public void ServerBaseExists_FalseForDifferentClusterPort()
    {
        // Один хост, разные порты — разные кластеры (issue #305): база не считается найденной.
        var list = new[] { ClientServer("srv", 1541, "Acc") };
        Assert.False(CreateInfobaseService.ServerBaseExists(list, "srv", 1545, "Acc"));
    }

    [Fact]
    public void ServerBaseExists_FalseForFileBase()
    {
        var list = new[]
        {
            new Infobase
            {
                Connection = new ConnectionSettings
                {
                    Type = ConnectionType.File,
                    FilePath = "C:\\base",
                    DatabaseName = "Acc"
                }
            }
        };
        Assert.False(CreateInfobaseService.ServerBaseExists(list, "srv", 1541, "Acc"));
    }

    [Fact]
    public void ServerBaseExists_FalseForEmptyListOrBlankRef()
    {
        Assert.False(CreateInfobaseService.ServerBaseExists(
            Array.Empty<Infobase>(), "srv", 1541, "Acc"));
        Assert.False(CreateInfobaseService.ServerBaseExists(
            new[] { ClientServer("srv", 1541, "Acc") }, "srv", 1541, ""));
    }

    // ---------------------- TryCreate (предпроверка) ----------------------

    [Fact]
    public void TryCreate_FileBaseAlreadyExists_ReturnsAlreadyExists()
    {
        var service = new CreateInfobaseService(new FakeRepository());
        var result = service.TryCreate(new CreateInfobaseRequest
        {
            Name = "Test",
            IsFile = true,
            FilePath = CreateFileBaseDir(),
            PlatformVersion = "8.3.27"
        }, confirmVersionMismatch: false);

        Assert.Equal(CreateInfobaseResultKind.AlreadyExists, result.Kind);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public void TryCreate_ServerBaseAlreadyExists_ReturnsAlreadyExists()
    {
        var repo = new FakeRepository();
        repo.Infobases.Add(ClientServer("srv", 1541, "Acc"));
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
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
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
