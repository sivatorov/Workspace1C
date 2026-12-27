using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

public class AdminToolsSuiteTests
{
    // ---- Free 2: Multi-scenario TechLog + MemoryLeaks + Disk Space Guard ----

    [Fact]
    public void TechLog_BuildXml_CombinesMultipleTemplatesWithoutDuplicates()
    {
        var xml = TechLogService.BuildXml(
            new[] { TechLogTemplate.Locks, TechLogTemplate.MemoryLeaks, TechLogTemplate.Locks },
            @"C:\1C_TechLog",
            historyHours: 48,
            thresholdMs: 500);

        Assert.Contains("history=\"48\"", xml);
        Assert.Contains("value=\"TDEADLOCK\"", xml);
        Assert.Contains("value=\"MEM\"", xml);
        Assert.Contains("value=\"LEAKS\"", xml);
        // Не дублируется при повторном указании Locks
        Assert.Equal(1, xml.Split("value=\"TDEADLOCK\"").Length - 1);
    }

    [Fact]
    public void TechLog_CheckDiskSpaceWarning_FlagsLowDisk()
    {
        var warn = TechLogService.CheckDiskSpaceWarning(
            @"C:\1C_TechLog",
            minFreeBytes: 5L * 1024 * 1024 * 1024,
            driveResolver: _ => new DiskFreeInfo(100L * 1024 * 1024 * 1024, 1L * 1024 * 1024 * 1024));
        Assert.NotNull(warn);

        var ok = TechLogService.CheckDiskSpaceWarning(
            @"C:\1C_TechLog",
            minFreeBytes: 5L * 1024 * 1024 * 1024,
            driveResolver: _ => new DiskFreeInfo(100L * 1024 * 1024 * 1024, 20L * 1024 * 1024 * 1024));
        Assert.Null(ok);
    }

    // ---- Free 3: Cluster File Analyzer (1CV8Clst.lst) ----

    [Fact]
    public void ClusterFileAnalyzer_ParsesInfobases_AndNeverExposesPasswords()
    {
        const string sample = """
            {1,
              {
                {11111111-2222-3333-4444-555555555555,"ERP_Prod","Основная","PostgreSQL","pg-srv-01","erp_db","postgres","MySuperSecretDbPass123",0},
                {aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee,"TestBase","Тест","MSSQLServer","sql-01","test_db","sa","",0}
              }
            }
            """;

        var report = ClusterFileAnalyzer.AnalyzeContent(sample, "1CV8Clst.lst");
        Assert.Equal(2, report.Infobases.Count);
        Assert.True(report.Infobases[0].HasStoredPassword);
        Assert.False(report.Infobases[1].HasStoredPassword);
        Assert.Single(report.Warnings);

        var csv = ClusterFileAnalyzer.ExportCsv(report);
        var md = ClusterFileAnalyzer.ExportMarkdown(report);
        Assert.DoesNotContain("MySuperSecretDbPass123", csv);
        Assert.DoesNotContain("MySuperSecretDbPass123", md);
        Assert.Contains("ERP_Prod", csv);
        Assert.Contains("ERP_Prod", md);
    }

    // ---- Free 4: 1C License Center Diagnostics ----

    [Fact]
    public void LicenseDiagnostics_ParsesNetHaspIni_AndGroupsStuckSessions()
    {
        const string ini = """
            [NH_COMMON]
            NH_TCPIP = Enabled
            [NH_TCPIP]
            NH_SERVER_ADDR = 192.168.1.10, hasp.corp.local
            NH_PORT_NUMBER = 475
            """;
        var cfg = LicenseDiagnosticsService.ParseNetHaspIni(ini);
        Assert.True(cfg.TcpIpEnabled);
        Assert.Equal(475, cfg.Port);
        Assert.Equal(new[] { "192.168.1.10", "hasp.corp.local" }, cfg.ServerAddresses);

        var now = new DateTime(2026, 12, 27, 18, 0, 0, DateTimeKind.Utc);
        var sessions = new[]
        {
            new RacSessionInfo { User = "Иванов", LicType = "client", Licenses = 1, LastActiveAt = now.AddHours(-6) },
            new RacSessionInfo { User = "Иванов", LicType = "client", Licenses = 1, LastActiveAt = now.AddMinutes(-5) },
            new RacSessionInfo { User = "Петров", LicType = "server", Licenses = 1, LastActiveAt = now.AddMinutes(-2) }
        };

        var rows = LicenseDiagnosticsService.GroupByUser(sessions, nowUtc: now, idleThreshold: TimeSpan.FromHours(4));
        Assert.Equal(2, rows.Count);
        var ivanov = rows.Single(r => r.UserName == "Иванов");
        Assert.Equal(2, ivanov.LicensesUsed);
        Assert.Equal(1, ivanov.StuckSessionsCount);
    }

    // ---- Free 5: Safe chdbfl Service ----

    [Fact]
    public async Task SafeChdbfl_BuildsArgs_CreatesBackup_AndParsesIssues()
    {
        Assert.Equal(new[] { "-c", "-f", @"C:\db\1Cv8.1CD" }, SafeChdbflService.BuildArguments(@"C:\db\1Cv8.1CD", repair: false));
        Assert.Equal(new[] { "-c", "-r", "-f", @"C:\db\1Cv8.1CD" }, SafeChdbflService.BuildArguments(@"C:\db\1Cv8.1CD", repair: true));

        var tmpDir = Path.Combine(Path.GetTempPath(), "ws1c_chdbfl_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            var dbFile = Path.Combine(tmpDir, "1Cv8.1CD");
            await File.WriteAllBytesAsync(dbFile, new byte[] { 1, 2, 3, 4 });
            var backup = await SafeChdbflService.CreateSafetyBackupAsync(dbFile, tmpDir);
            Assert.True(File.Exists(backup));
            Assert.Equal(4, new FileInfo(backup).Length);
        }
        finally
        {
            try { Directory.Delete(tmpDir, recursive: true); } catch { }
        }

        var issues = SafeChdbflService.ParseIssues("Проверка завершена\nПовреждена таблица _Reference12\nОшибка индекса");
        Assert.Equal(2, issues.Count);
    }

#if PRO_MODULES
    // ---- PRO 1: DBMS Locks Monitor ----

    [Fact]
    public void Pro_DbmsLocks_CorrelatesWithRacAndFindsRootBlocker()
    {
        const string pipe = """
            101|erp|postgres|idle in transaction|120||UPDATE _Document1 SET _Marked=true
            202|erp|postgres|active|45|101|SELECT * FROM _Document1 FOR UPDATE
            """;
        var parsed = Workspace1C.Pro.DbmsLocks.DbmsLocksAnalyzer.ParsePipeOutput(pipe);
        var rac = new[]
        {
            new RacSessionInfo { Id = Guid.NewGuid(), User = "Бухгалтер1", Host = "pc-01", DbProcInfo = "101" }
        };
        var report = Workspace1C.Pro.DbmsLocks.DbmsLocksAnalyzer.CorrelateAndAnalyze(parsed, rac);

        Assert.Equal(1, report.RootBlockersCount);
        Assert.Equal(1, report.BlockedSessionsCount);
        Assert.Equal(1, report.IdleInTransactionCount);
        Assert.Equal("Бухгалтер1", report.Sessions.Single(s => s.Pid == 101).OneCUserName);
    }

    // ---- PRO 2: Bloated DB Analyzer ----

    [Fact]
    public void Pro_BloatedDb_ClassifiesAndRecommends()
    {
        const string pipe = """
            _inforg99|900000000|300000000|600000000|1500000
            _reference12|10000000|8000000|2000000|5000
            """;
        var report = Workspace1C.Pro.BloatedDb.BloatedDbAnalyzer.AnalyzePipeOutput(pipe);
        Assert.Equal(2, report.Tables.Count);
        Assert.Equal("Регистр сведений", report.Tables[0].Category);
        Assert.NotEmpty(report.Recommendations);
        Assert.Contains("_inforg99", Workspace1C.Pro.BloatedDb.BloatedDbAnalyzer.ExportHtml(report));
    }

    // ---- PRO 3: Test Copy Sterilizer ----

    [Fact]
    public void Pro_TestCopySterilizer_BlocksProdAndAllowsMarkedCopy()
    {
        var prod = new Infobase { Name = "Бухгалтерия Основная", Tags = { "prod" } };
        var prodPlan = Workspace1C.Pro.TestCopySterilizer.TestCopySterilizerService.BuildPlan(prod, new());
        Assert.False(prodPlan.Allowed);
        Assert.False(Workspace1C.Pro.TestCopySterilizer.TestCopySterilizerService.ValidateConfirmation(prodPlan, prod.Name));

        var copy = new Infobase { Name = "Бухгалтерия (копия)", Tags = { "test" } };
        var copyPlan = Workspace1C.Pro.TestCopySterilizer.TestCopySterilizerService.BuildPlan(copy, new());
        Assert.True(copyPlan.Allowed);
        Assert.Equal(5, copyPlan.Steps.Count);
        Assert.True(Workspace1C.Pro.TestCopySterilizer.TestCopySterilizerService.ValidateConfirmation(copyPlan, copy.Name));
    }

    // ---- PRO 4: Extension Conflicts Analyzer ----

    [Fact]
    public void Pro_ExtensionConflicts_DetectsCriticalInsteadCollision()
    {
        var extA = Workspace1C.Pro.ExtensionConflicts.ExtensionConflictAnalyzer.ParseModuleInterceptions(
            "ExtA", "CommonModules/ОбщийМодуль/Ext/Module.bsl",
            "&Перед(\"ПровестиДокумент\")\nПроцедура ExtA_Провести() КонецПроцедуры");
        var extB = Workspace1C.Pro.ExtensionConflicts.ExtensionConflictAnalyzer.ParseModuleInterceptions(
            "ExtB", "CommonModules/ОбщийМодуль/Ext/Module.bsl",
            "&Вместо(\"ПровестиДокумент\")\nПроцедура ExtB_Провести() КонецПроцедуры");

        var report = Workspace1C.Pro.ExtensionConflicts.ExtensionConflictAnalyzer.BuildReport(extA.Concat(extB).ToList());
        var conflict = Assert.Single(report.Conflicts);
        Assert.Equal("CRITICAL", conflict.Severity);
        Assert.Equal("ПровестиДокумент", conflict.TargetMethod);
        Assert.Contains("CRITICAL", Workspace1C.Pro.ExtensionConflicts.ExtensionConflictAnalyzer.ExportHtml(report));
    }

    // ---- PRO 5: Team Hub Manifest Sync ----

    [Fact]
    public void Pro_TeamHub_FiltersByRoleAndPreservesPrivateBases()
    {
        var manifest = new Workspace1C.Pro.TeamHub.TeamHubManifest
        {
            Organization = "ACME",
            Bases =
            {
                new Workspace1C.Pro.TeamHub.TeamHubBaseEntry { Id = "erp", Name = "ERP", Group = "Прод", PlatformVersion = "8.3.25", AllowedRoles = { "admin" }, Tags = { "corp" } },
                new Workspace1C.Pro.TeamHub.TeamHubBaseEntry { Id = "hr", Name = "ЗУП", Group = "Кадры", AllowedRoles = { "hr" } }
            }
        };

        var local = new System.Collections.Generic.List<Infobase>
        {
            new Infobase { Id = "priv", Name = "Личная", IsPrivate = true }
        };

        var res = Workspace1C.Pro.TeamHub.TeamHubSyncService.ApplyManifest(manifest, local, userRoles: new[] { "admin" });
        Assert.Equal(1, res.Added);
        Assert.Equal(1, res.FilteredOutByRole);
        Assert.Equal(2, local.Count);
        Assert.Contains(local, b => b.Id == "priv" && b.IsPrivate);
        Assert.Contains(local, b => b.Id == "erp" && b.PlatformVersion == "8.3.25");
    }
#endif
}
