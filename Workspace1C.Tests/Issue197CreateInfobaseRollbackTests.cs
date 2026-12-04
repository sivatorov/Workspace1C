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
/// Откат и подробное логирование при создании ИБ (issue #197):
/// <list type="bullet">
/// <item>файловая база, созданная в этой попытке, удаляется целиком при сбое
/// (<see cref="OneCLauncher.CleanupCreatedDir"/>);</item>
/// <item>для серверной ИБ с шаблоном при сбое выставляется признак «возможно создана частично»
/// (<see cref="CreateInfobaseResult.InfobasePossiblyCreated"/>);</item>
/// <item>подробный журнал маскирует пароль СУБД и пишется только при включённой настройке.</item>
/// </list>
/// </summary>
public sealed class Issue197CreateInfobaseRollbackTests : IDisposable
{
    private readonly string _tempDir;

    public Issue197CreateInfobaseRollbackTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "cm_issue197_rb_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        CreateInfobaseTrace.EnabledOverride = null;
        CreateInfobaseTrace.DirectoryOverride = null;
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

    // ---------------------- Откат файловой базы ----------------------

    [Fact]
    public void CleanupCreatedDir_RemovesPartiallyCreatedFileBase()
    {
        var dir = Path.Combine(_tempDir, "base");
        Directory.CreateDirectory(dir);
        // Платформа могла оставить маркер базы и журнал, но не завершить создание.
        File.WriteAllText(Path.Combine(dir, "1Cv8.1CD"), "partial");
        File.WriteAllText(Path.Combine(dir, "1Cv8Log"), "log");

        OneCLauncher.CleanupCreatedDir(dir);

        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void CleanupCreatedDir_NoThrowForNullBlankOrMissing()
    {
        OneCLauncher.CleanupCreatedDir(null);
        OneCLauncher.CleanupCreatedDir("");
        OneCLauncher.CleanupCreatedDir("   ");
        OneCLauncher.CleanupCreatedDir(Path.Combine(_tempDir, "missing"));
        Assert.True(true);
    }

    // ---------------------- Признак частично созданной серверной ИБ ----------------------

    [Fact]
    public void TryCreate_ServerTemplateFailure_FlagsPossiblyCreated()
    {
        var service = new CreateInfobaseService(new FakeRepository());
        var template = Path.Combine(_tempDir, "t.cf");
        File.WriteAllText(template, "cf");

        var result = service.TryCreate(new CreateInfobaseRequest
        {
            Name = "Test",
            IsFile = false,
            Server = "srv",
            ServerPort = "1541",
            DatabaseName = "NewDb",
            // Заведомо отсутствующая платформа: CREATEINFOBASE не запустится (нет exe),
            // но классификация сбоя для серверной базы с шаблоном должна выставить признак.
            PlatformVersion = "0.0.0",
            FromTemplate = true,
            TemplatePath = template
        }, confirmVersionMismatch: false);

        Assert.Equal(CreateInfobaseResultKind.CreateFailed, result.Kind);
        Assert.True(result.InfobasePossiblyCreated);
    }

    [Fact]
    public void TryCreate_ServerEmptyFailure_DoesNotFlagPossiblyCreated()
    {
        // Пустая серверная база (без шаблона): частичного создания не ожидаем.
        var service = new CreateInfobaseService(new FakeRepository());

        var result = service.TryCreate(new CreateInfobaseRequest
        {
            Name = "Test",
            IsFile = false,
            Server = "srv",
            ServerPort = "1541",
            DatabaseName = "NewDb",
            PlatformVersion = "0.0.0",
            FromTemplate = false
        }, confirmVersionMismatch: false);

        Assert.Equal(CreateInfobaseResultKind.CreateFailed, result.Kind);
        Assert.False(result.InfobasePossiblyCreated);
    }

    // ---------------------- Подробное логирование ----------------------

    [Fact]
    public void MaskForLog_HidesDbPassword()
    {
        var text = "CREATEINFOBASE Srvr=\"srv\";Ref=\"db\";DBPwd=\"SuperSecret\"";
        var masked = CreateInfobaseTrace.MaskForLog(text);

        Assert.DoesNotContain("SuperSecret", masked);
        Assert.Contains("********", masked);
    }

    [Fact]
    public void Trace_DisabledByDefault_WritesNothing()
    {
        var dir = Path.Combine(_tempDir, "trace-off");
        CreateInfobaseTrace.EnabledOverride = null;
        CreateInfobaseTrace.DirectoryOverride = dir;

        CreateInfobaseTrace.Log("cmd", "DBPwd=\"SuperSecret\"");

        Assert.False(File.Exists(Path.Combine(dir, CreateInfobaseTrace.FileName)));
    }

    [Fact]
    public void Trace_Enabled_WritesMaskedLine()
    {
        var dir = Path.Combine(_tempDir, "trace-on");
        CreateInfobaseTrace.DirectoryOverride = dir;
        CreateInfobaseTrace.ApplySettings(true);
        try
        {
            CreateInfobaseTrace.Log("cmd", "DBPwd=\"SuperSecret\"");

            var file = Path.Combine(dir, CreateInfobaseTrace.FileName);
            Assert.True(File.Exists(file));
            var content = File.ReadAllText(file);
            Assert.Contains("cmd", content);
            Assert.DoesNotContain("SuperSecret", content);
        }
        finally
        {
            CreateInfobaseTrace.ApplySettings(false);
            CreateInfobaseTrace.DirectoryOverride = null;
        }
    }

    /// <summary>Репозиторий в памяти: список баз пуст.</summary>
    private sealed class FakeRepository : IInfobaseRepository
    {
        public AppSettings Settings { get; set; } = new();

        public List<Infobase> Load() => new();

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
