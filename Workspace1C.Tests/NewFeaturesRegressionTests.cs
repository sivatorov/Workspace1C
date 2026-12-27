using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

public class NewFeaturesRegressionTests
{
    // ---- 1. Quick Connection-Type Filters ----

    [Theory]
    [InlineData("All", ConnectionType.File, true)]
    [InlineData("All", ConnectionType.ClientServer, true)]
    [InlineData("All", ConnectionType.WebServer, true)]
    [InlineData("File", ConnectionType.File, true)]
    [InlineData("File", ConnectionType.ClientServer, false)]
    [InlineData("Server", ConnectionType.ClientServer, true)]
    [InlineData("Server", ConnectionType.WebServer, false)]
    [InlineData("Web", ConnectionType.WebServer, true)]
    [InlineData("Web", ConnectionType.File, false)]
    [InlineData("unknown", ConnectionType.ClientServer, true)]
    public void QuickFilter_MatchesConnectionType(string filter, ConnectionType connType, bool expected)
    {
        var ib = new Infobase
        {
            Name = "Test",
            Connection = new ConnectionSettings { Type = connType }
        };

        Assert.Equal(expected, MainViewModel.MatchesConnectionTypeFilter(ib, filter));
    }

    // ---- 2. Disk Usage All-Bases Mode & Cache Clean Shortcut ----

    [Fact]
    public void DiskUsage_CollectAll_DeduplicatesDirectories()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "ws1c_du_all_" + Guid.NewGuid().ToString("N"));
        var dbDir = Path.Combine(tempRoot, "db1");
        var backupsDir = Path.Combine(tempRoot, "backups");
        Directory.CreateDirectory(dbDir);
        Directory.CreateDirectory(backupsDir);
        File.WriteAllBytes(Path.Combine(dbDir, "1Cv8.1CD"), new byte[300]);
        File.WriteAllBytes(Path.Combine(backupsDir, "b.dt"), new byte[500]);

        try
        {
            // Две базы указывают на один и тот же каталог — размер не должен удваиваться.
            var bases = new[]
            {
                new Infobase { Id = "1", Name = "B1", Connection = new ConnectionSettings { Type = ConnectionType.File, FilePath = dbDir } },
                new Infobase { Id = "2", Name = "B2", Connection = new ConnectionSettings { Type = ConnectionType.File, FilePath = dbDir } }
            };
            var scenarios = new[]
            {
                new BackupScenario { Name = "S1", TargetDirectories = new List<string> { backupsDir } },
                new BackupScenario { Name = "S2", TargetDirectories = new List<string> { backupsDir } }
            };

            var snap = DiskUsageCollector.CollectAll(bases, null, CancellationToken.None, new DiskUsageCollectorOptions
            {
                CacheRootsTotalProvider = () => 1000,
                TempDirectoryProvider = () => tempRoot,
                DirectorySizeProvider = dir =>
                {
                    if (string.Equals(dir, dbDir, StringComparison.OrdinalIgnoreCase)) return 300;
                    if (string.Equals(dir, backupsDir, StringComparison.OrdinalIgnoreCase)) return 500;
                    return 0;
                },
                Scenarios = scenarios,
                Settings = new AppSettings { BackupTargetDirectories = new List<string> { backupsDir } }
            });

            Assert.Equal(DiskUsageCollector.AllBasesSnapshotId, snap.InfobaseId);
            Assert.Equal(1000, snap.Items.Single(i => i.Key == DiskUsageCollector.CacheRootsKey).Bytes);
            Assert.Equal(300, snap.Items.Single(i => i.Key == DiskUsageCollector.DatabaseKey).Bytes);
            Assert.Equal(500, snap.Items.Single(i => i.Key == DiskUsageCollector.CopiesKey).Bytes);
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public void DiskUsageViewModel_ScanAllBases_AndCacheCleanCallback()
    {
        var ib = new Infobase { Id = "b1", Name = "Base1", Connection = new ConnectionSettings { Type = ConnectionType.File, FilePath = @"C:\db" } };
        Infobase? requested = null;
        var vm = new DiskUsageViewModel(new[] { ib }, ib)
        {
            OpenCacheCleanRequested = b => requested = b
        };

        Assert.True(vm.CanOpenCacheClean);
        Assert.True(vm.IsSingleBaseSelectionEnabled);
        vm.RequestOpenCacheClean();
        Assert.Same(ib, requested);

        vm.ScanAllBases = true;
        Assert.False(vm.IsSingleBaseSelectionEnabled);
        Assert.True(vm.CanRun);
        vm.RequestOpenCacheClean();
        Assert.Null(requested);
    }

    // ---- 3. Team Profile Sync (Password-Free) ----

    [Fact]
    public void TeamProfileSync_ExcludesPrivateAndPasswords_AndMergesCleanly()
    {
        var publicBase = new Infobase
        {
            Id = "id-1",
            Name = "Бухгалтерия",
            Group = "Финансы",
            Icon = "accounting",
            IconColor = "#2563EB",
            Description = "Основная БП",
            Tags = { "prod", "bp" },
            Connection = new ConnectionSettings { Type = ConnectionType.ClientServer, Server = "srv", DatabaseName = "bp", Password = "SUPER_SECRET_PASSWORD" }
        };
        var privateBase = new Infobase
        {
            Id = "id-priv",
            Name = "Секретная",
            IsPrivate = true
        };
        var group = new Group { Name = "Финансы", Color = "#16A34A", Icon = "IconFolder", IconColor = "#FFFFFF" };

        var bundle = TeamProfileSyncService.BuildBundle(new[] { publicBase, privateBase }, new[] { group });
        var json = TeamProfileSyncService.Serialize(bundle);

        Assert.DoesNotContain("SUPER_SECRET_PASSWORD", json);
        Assert.DoesNotContain("Секретная", json);
        Assert.Single(bundle.Bases);
        Assert.Single(bundle.Groups);

        // Применяем профиль на «чистый» список баз у коллеги
        var targetBase = new Infobase
        {
            Id = "id-1",
            Name = "Бухгалтерия",
            Tags = { "local", "PROD" } // PROD уже есть в другом регистре — не должен дублироваться
        };
        var targetGroup = new Group { Name = "Финансы", Color = "#000000" };
        var parsed = TeamProfileSyncService.Deserialize(json)!;
        var res = TeamProfileSyncService.ApplyBundle(parsed, new[] { targetBase }, new[] { targetGroup });

        Assert.Equal(1, res.UpdatedBases);
        Assert.Equal(1, res.UpdatedGroups);
        Assert.Equal(0, res.UnmatchedBases);
        Assert.Equal("accounting", targetBase.Icon);
        Assert.Equal("#2563EB", targetBase.IconColor);
        Assert.Equal("Финансы", targetBase.Group);
        Assert.Equal(3, targetBase.Tags.Count); // local, PROD, bp
        Assert.Equal("#16A34A", targetGroup.Color);
    }

    // ---- 4. Dashboard Status Service ----

    [Fact]
    public void DashboardStatus_EvaluatesRunningStaleBackupsAndLowDisk()
    {
        var now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        var bases = new[]
        {
            new Infobase { Name = "A", IsEnterpriseRunning = true },
            new Infobase { Name = "B", IsConfiguratorRunning = false },
            new Infobase { Name = "C", IsConfiguratorRunning = true }
        };
        var scenarios = new[]
        {
            new BackupScenario { Name = "Fresh", TargetDirectories = new List<string> { @"C:\fresh" } },
            new BackupScenario { Name = "Old", TargetDirectories = new List<string> { @"C:\old" } },
            new BackupScenario { Name = "Empty", TargetDirectories = new List<string> { @"C:\empty" } }
        };

        var snap = DashboardStatusService.Evaluate(
            bases,
            scenarios,
            driveResolver: _ => new DiskFreeInfo(100L * 1024 * 1024 * 1024, 4L * 1024 * 1024 * 1024),
            latestBackupUtcResolver: dir => dir switch
            {
                @"C:\fresh" => now.AddDays(-1),
                @"C:\old" => now.AddDays(-14),
                _ => null
            },
            nowUtc: now);

        Assert.Equal(3, snap.TotalBases);
        Assert.Equal(2, snap.RunningBases);
        Assert.Equal(2, snap.StaleBackupScenarios);
        Assert.Equal(1, snap.LowDiskWarnings);
        Assert.True(snap.HasWarnings);

        Workspace1C.Localization.LocalizationManager.Instance.SetLanguage("ru");
        var text = DashboardStatusService.FormatCompactSummary(snap);
        Assert.Contains("3", text);
        Assert.Contains("2", text);
    }

    // ---- 5. Cross-Platform IbcmdRunner Parsers ----

    [Fact]
    public void IbcmdRunner_ParsesUserListAndConfigInfo()
    {
        const string usersYaml = """
            ---
            - name: "Администратор"
              descr: "Системный администратор"
              standard-authentication: true
              os-authentication: false
              show-in-list: true
              roles:
                - ПолныеПрава
                - ИнтерактивноеОткрытиеВнешнихОбработок
            - name: "Отключенный"
              descr: ""
              standard-authentication: false
              os-authentication: false
              roles: [БазовыеПрава]
            """;

        var users = IbcmdRunner.ParseUserListOutput(usersYaml);
        Assert.Equal(2, users.Count);
        Assert.Equal("Администратор", users[0].Name);
        Assert.Equal("Системный администратор", users[0].FullName);
        Assert.True(users[0].StandardAuthentication);
        Assert.Equal(2, users[0].Roles.Count);
        Assert.Contains("ПолныеПрава", users[0].Roles);

        Assert.Equal("Отключенный", users[1].Name);
        Assert.False(users[1].StandardAuthentication);
        Assert.Single(users[1].Roles);

        const string cfgYaml = """
            name: БухгалтерияПредприятия
            version: "3.0.156.21"
            vendor: "Фирма \"1С\""
            """;
        var cfg = IbcmdRunner.ParseConfigInfoOutput(cfgYaml);
        Assert.Equal("БухгалтерияПредприятия", cfg.Name);
        Assert.Equal("3.0.156.21", cfg.Version);
    }

    [Fact]
    public void IbcmdRunner_BuildsFileArgsSafely()
    {
        var args = IbcmdRunner.BuildFileInfobaseArgs("/srv/1c/demo", "Admin", "p@ss");
        Assert.Equal(3, args.Count);
        Assert.Equal("--db-path=/srv/1c/demo", args[0]);
        Assert.Equal("--user=Admin", args[1]);
        Assert.Equal("--password=p@ss", args[2]);
    }

    // ---- 6. Theme & macOS Placement Regression ----

    [Fact]
    public void ThemeCatalog_MacOsHasMacButtonStyle_AndWhiteTextOnAccent()
    {
        var mac = ThemeCatalog.BuiltIn.Single(t => string.Equals(t.Id, "macos", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(WindowButtonStyle.MacOS, mac.ButtonStyle);
        Assert.Equal("#F8FAFC", mac.Scheme.Palette(dark: false)["TextOnAccentColor"]);
    }
}
