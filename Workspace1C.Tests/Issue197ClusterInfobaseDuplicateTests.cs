using System;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #197 «Ошибки при создании базы» (часть про кластер; комментарий 7OH от
/// 2026-12-04 20:27): при добавлении базы в кластер («сервер ИБ») не было проверки
/// существования базы с той же привязкой к базе ИБ. 7OH добавил <c>ERP_1S</c> и
/// <c>ERP_2S</c>, указав одну и ту же базу ИБ <c>ERP_SQL</c>, в один кластер.
/// <para>
/// Принятая трактовка (утверждена владельцем): дубликат — совпадение нормализованных
/// <see cref="RacInfobaseSummary.DbServer"/> + <see cref="RacInfobaseSummary.DbName"/>
/// (регистронезависимо, с <c>trim</c>); пустые значения дубликатом не считаются. Проверка
/// выполняется в интерактивном сценарии «Добавить базу» до вызова rac «infobase create».
/// </para>
/// </summary>
public sealed class Issue197ClusterInfobaseDuplicateTests
{
    private static RacInfobaseSummary Existing(
        string name, string dbServer, string dbName) => new()
    {
        InfobaseId = Guid.NewGuid(),
        Name = name,
        DbServer = dbServer,
        DbName = dbName
    };

    private static RacInfobaseCreateRequest Request(string name, string dbServer, string dbName) => new()
    {
        Name = name,
        DbServer = dbServer,
        DbName = dbName
    };

    // ===================== Логика детектора =====================

    [Fact]
    public void TryFindDuplicate_MatchesBinding_CaseInsensitive()
    {
        var existing = new[] { Existing("ERP_1S", "SQLSRV", "ERP_SQL") };
        var request = Request("ERP_2S", "sqlsrv", "erp_sql");

        var found = ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out var duplicate);

        Assert.True(found);
        Assert.NotNull(duplicate);
        Assert.Equal("ERP_1S", duplicate!.Name);
    }

    [Fact]
    public void TryFindDuplicate_TrimsWhitespace()
    {
        var existing = new[] { Existing("ERP_1S", " SQLSRV ", " ERP_SQL ") };
        var request = Request("ERP_2S", "sqlsrv", "erp_sql");

        Assert.True(ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out _));
    }

    [Fact]
    public void TryFindDuplicate_NoMatch_WhenDbServerDiffers()
    {
        var existing = new[] { Existing("ERP_1S", "SQLSRV", "ERP_SQL") };
        var request = Request("ERP_2S", "OTHERSRV", "ERP_SQL");

        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out var duplicate));
        Assert.Null(duplicate);
    }

    [Fact]
    public void TryFindDuplicate_NoMatch_WhenDbNameDiffers()
    {
        var existing = new[] { Existing("ERP_1S", "SQLSRV", "ERP_SQL") };
        var request = Request("ERP_2S", "SQLSRV", "ERP_OTHER");

        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out var duplicate));
        Assert.Null(duplicate);
    }

    [Fact]
    public void TryFindDuplicate_IgnoresNameOnly_WhenBindingDiffers()
    {
        // Имя базы в кластере — НЕ признак дубликата: разные базы могут иметь разную привязку.
        var existing = new[] { Existing("ERP_1S", "SQLSRV", "ERP_SQL") };
        var request = Request("ERP_1S", "SQLSRV", "ERP_OTHER");

        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out _));
    }

    [Theory]
    [InlineData("", "ERP_SQL")]     // пустой сервер
    [InlineData("SQLSRV", "")]      // пустое имя БД
    [InlineData("   ", "ERP_SQL")]  // сервер из пробелов
    [InlineData("SQLSRV", "   ")]   // имя БД из пробелов
    public void TryFindDuplicate_EmptyValues_NotDuplicate(string dbServer, string dbName)
    {
        var existing = new[] { Existing("ERP_1S", dbServer, dbName) };
        var request = Request("ERP_2S", dbServer, dbName);

        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out var duplicate));
        Assert.Null(duplicate);
    }

    [Fact]
    public void TryFindDuplicate_EmptyRequestBinding_NotDuplicate()
    {
        var existing = new[] { Existing("ERP_1S", "SQLSRV", "ERP_SQL") };
        var request = Request("ERP_2S", string.Empty, string.Empty);

        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out _));
    }

    [Fact]
    public void TryFindDuplicate_PortIsConsidered()
    {
        // Одинаковый сервер+порт — дубликат (в разном написании разделителя).
        Assert.True(ClusterInfobaseDuplicateDetector.TryFindDuplicate(
            new[] { Existing("ERP_1S", "SRV,1433", "ERP_SQL") },
            Request("ERP_2S", "srv:1433", "erp_sql"), out _));

        // Разный порт — разные привязки.
        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(
            new[] { Existing("ERP_1S", "SRV:1433", "ERP_SQL") },
            Request("ERP_2S", "SRV:5432", "ERP_SQL"), out _));

        // Порт против его отсутствия — не дубликат.
        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(
            new[] { Existing("ERP_1S", "SRV", "ERP_SQL") },
            Request("ERP_2S", "SRV:1433", "ERP_SQL"), out _));
    }

    [Fact]
    public void TryFindDuplicate_ReturnsFirstMatch()
    {
        var existing = new[]
        {
            Existing("ERP_1S", "SQLSRV", "ERP_SQL"),
            Existing("ERP_2S", "SQLSRV", "ERP_SQL")
        };
        var request = Request("ERP_3S", "SQLSRV", "ERP_SQL");

        Assert.True(ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out var duplicate));
        Assert.Equal("ERP_1S", duplicate!.Name);
    }

    [Fact]
    public void Describe_ReturnsNormalizedBindingParts()
    {
        var duplicate = Existing(" ERP_1S ", " SQLSRV ", " ERP_SQL ");
        var binding = ClusterInfobaseDuplicateDetector.Describe(duplicate);

        Assert.Equal("ERP_SQL", binding.DbName);
        Assert.Equal("SQLSRV", binding.DbServer);
        Assert.Equal("ERP_1S", binding.ClusterName);
    }

    [Fact]
    public void Describe_ThrowsOnNull()
    {
        // Явное приведение типа — у Describe теперь две перегрузки (summary/info).
        Assert.Throws<ArgumentNullException>(
            () => ClusterInfobaseDuplicateDetector.Describe((RacInfobaseSummary)null!));
        Assert.Throws<ArgumentNullException>(
            () => ClusterInfobaseDuplicateDetector.Describe((RacInfobaseInfo)null!));
    }

    // ============ Детектор по полным свойствам (RacInfobaseInfo, issue #197) ============
    //
    // Комментарий 7OH от 2026-12-05 11:26/11:29Z: rac 8.5.4 в «infobase summary list»
    // отдаёт ПУСТЫЕ поля СУБД — проверка по summary не срабатывала. Реальные привязки
    // берутся из полных свойств (rac «infobase info»), сравнение — та же нормализация.

    private static RacInfobaseInfo ExistingInfo(string name, string dbServer, string dbName) => new()
    {
        InfobaseId = Guid.NewGuid(),
        Name = name,
        DbServer = dbServer,
        DbName = dbName
    };

    [Fact]
    public void TryFindDuplicate_FullInfo_MatchesBinding()
    {
        var existing = new[] { ExistingInfo("ERP_1S", "SQLSRV", "ERP_SQL") };
        var request = Request("ERP_2S", "sqlsrv", "erp_sql");

        var found = ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out var duplicate);

        Assert.True(found);
        Assert.NotNull(duplicate);
        Assert.Equal("ERP_1S", duplicate!.Name);
        Assert.Equal("ERP_SQL", duplicate.DbName);
    }

    [Fact]
    public void TryFindDuplicate_FullInfo_TrimsWhitespace()
    {
        var existing = new[] { ExistingInfo("ERP_1S", " SQLSRV ", " ERP_SQL ") };
        var request = Request("ERP_2S", "sqlsrv", "erp_sql");

        Assert.True(ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out _));
    }

    [Fact]
    public void TryFindDuplicate_FullInfo_PortIsConsidered()
    {
        Assert.True(ClusterInfobaseDuplicateDetector.TryFindDuplicate(
            new[] { ExistingInfo("ERP_1S", "SRV,1433", "ERP_SQL") },
            Request("ERP_2S", "srv:1433", "erp_sql"), out _));

        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(
            new[] { ExistingInfo("ERP_1S", "SRV:1433", "ERP_SQL") },
            Request("ERP_2S", "SRV:5432", "ERP_SQL"), out _));
    }

    [Fact]
    public void TryFindDuplicate_FullInfo_NoMatch_WhenBindingDiffers()
    {
        var existing = new[] { ExistingInfo("ERP_1S", "SQLSRV", "ERP_SQL") };

        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(
            existing, Request("ERP_2S", "OTHERSRV", "ERP_SQL"), out var byServer));
        Assert.Null(byServer);

        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(
            existing, Request("ERP_2S", "SQLSRV", "ERP_OTHER"), out var byName));
        Assert.Null(byName);
    }

    [Theory]
    [InlineData("", "ERP_SQL")]     // пустой сервер
    [InlineData("SQLSRV", "")]      // пустое имя БД
    [InlineData("   ", "ERP_SQL")]  // сервер из пробелов
    [InlineData("SQLSRV", "   ")]   // имя БД из пробелов
    public void TryFindDuplicate_FullInfo_EmptyValues_NotDuplicate(string dbServer, string dbName)
    {
        var existing = new[] { ExistingInfo("ERP_1S", dbServer, dbName) };
        var request = Request("ERP_2S", dbServer, dbName);

        Assert.False(ClusterInfobaseDuplicateDetector.TryFindDuplicate(existing, request, out var duplicate));
        Assert.Null(duplicate);
    }

    [Fact]
    public void Describe_FullInfo_ReturnsNormalizedBindingParts()
    {
        var duplicate = ExistingInfo(" ERP_1S ", " SQLSRV ", " ERP_SQL ");
        var binding = ClusterInfobaseDuplicateDetector.Describe(duplicate);

        Assert.Equal("ERP_SQL", binding.DbName);
        Assert.Equal("SQLSRV", binding.DbServer);
        Assert.Equal("ERP_1S", binding.ClusterName);
    }

    // ===================== Source-гварды =====================

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Workspace1C.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string ReadProjectFile(params string[] parts)
    {
        var path = Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray());
        Assert.True(File.Exists(path), $"Файл проекта не найден: {path}");
        return File.ReadAllText(path);
    }

    [Fact]
    public void CreateInfobaseAsync_ChecksDuplicateBeforeRac()
    {
        var code = ReadProjectFile("Workspace1C", "ViewModels", "ServerMonitorViewModel.cs");

        var checkIndex = code.IndexOf("ClusterInfobaseDuplicateDetector.TryFindDuplicate", StringComparison.Ordinal);
        var racIndex = code.IndexOf("_rac.CreateInfobaseAsync", StringComparison.Ordinal);

        Assert.True(checkIndex >= 0, "В CreateInfobaseAsync нет проверки ClusterInfobaseDuplicateDetector.TryFindDuplicate");
        Assert.True(racIndex >= 0, "В CreateInfobaseAsync нет вызова _rac.CreateInfobaseAsync");
        Assert.True(checkIndex < racIndex,
            "Проверка дубликата должна выполняться ДО вызова rac «infobase create»");

        // Предупреждение показывается с новым локализованным ключом.
        Assert.Contains("ServerMonitor.Infobase.DuplicateBindingFormat", code, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Infobase.DuplicateBindingTitle", code, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateInfobaseAsync_LoadsFullBindingsBeforeRac()
    {
        var code = ReadProjectFile("Workspace1C", "ViewModels", "ServerMonitorViewModel.cs");

        // issue #197: перед «infobase create» реальные привязки существующих баз догружаются
        // полными свойствами через rac «infobase info» — иначе rac 8.5.4 отдаёт пустые поля
        // СУБД в summary, и проверка дубликата не срабатывает. Проверка — прямым обращением
        // к кластеру, без зависимости от службы RAS.
        var loadIndex = code.IndexOf("GetInfobaseInfoAsync", StringComparison.Ordinal);
        var checkIndex = code.IndexOf("ClusterInfobaseDuplicateDetector.TryFindDuplicate", StringComparison.Ordinal);
        var racIndex = code.IndexOf("_rac.CreateInfobaseAsync", StringComparison.Ordinal);

        Assert.True(loadIndex >= 0, "Нет догрузки полных свойств (GetInfobaseInfoAsync) в CreateInfobaseAsync");
        Assert.True(checkIndex >= 0, "Нет проверки ClusterInfobaseDuplicateDetector.TryFindDuplicate");
        Assert.True(racIndex >= 0, "Нет вызова _rac.CreateInfobaseAsync");
        Assert.True(loadIndex < racIndex,
            "Догрузка полных свойств должна выполняться ДО вызова rac «infobase create»");
        Assert.True(checkIndex < racIndex,
            "Проверка дубликата должна выполняться ДО вызова rac «infobase create»");
    }

    [Fact]
    public void CreateInfobaseAsync_LogsCheckStage()
    {
        var code = ReadProjectFile("Workspace1C", "ViewModels", "ServerMonitorViewModel.cs");

        // issue #197: по журналу видно, что поиск/проверка выполнялись (7OH не нашёл
        // ни одной такой строки): сервер, БД, сколько баз проверено, результат.
        Assert.Contains("create-infobase: проверка привязки", code, StringComparison.Ordinal);
        Assert.Contains("проверено баз=", code, StringComparison.Ordinal);
        Assert.Contains("дубликат=", code, StringComparison.Ordinal);
        // Строка этапа пишется через существующий Log (категория Rac/Cluster).
        Assert.Contains("Log.Info(LogCategory.Rac, logLine)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateInfobaseAsync_LogsPerBaseLines()
    {
        var code = ReadProjectFile("Workspace1C", "ViewModels", "ServerMonitorViewModel.cs");

        // issue #197: по журналу видно, что именно проверено — построчная строка на каждую
        // базу кластера (имя базы и её привязка, без паролей СУБД/ИБ).
        Assert.Contains("create-infobase: база «", code, StringComparison.Ordinal);
        Assert.Contains("привязка сервер=", code, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateInfobaseAsync_UsesCredentialAwareResolution()
    {
        var code = ReadProjectFile("Workspace1C", "ViewModels", "ServerMonitorViewModel.cs");

        // issue #197: привязки читаются с учётными данными администратора ИБ (резолвер),
        // а не «голым» GetInfobaseInfoAsync(..., null, null): на защищённой базе rac без
        // кредов привязку не отдаёт, и прежняя проверка пропускала дубликат.
        Assert.Contains(
            "ClusterInfobaseCredentialsResolver.InfobaseAdminCredentialsForClusterBase",
            code, StringComparison.Ordinal);
        Assert.Contains("InfobaseAdminCredentialsForClusterBase(", code, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "BuildParams(), clusterId, row.InfobaseId, null, null)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateInfobaseAsync_WarnsOnUnreadableBindings()
    {
        var code = ReadProjectFile("Workspace1C", "ViewModels", "ServerMonitorViewModel.cs");

        // issue #197: если привязку базы прочитать не удалось — предупреждение в статусе
        // («не удалось прочитать привязку N баз»), но при явном дубликате создание блокируется.
        Assert.Contains(
            "ServerMonitor.Infobase.CreateProgress.UnreadableFormat", code, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateInfobaseAsync_SetsProgress()
    {
        var code = ReadProjectFile("Workspace1C", "ViewModels", "ServerMonitorViewModel.cs");

        // issue #197: прогресс в окне создания — IsCreating/CreateProgressText.
        Assert.Contains("public bool IsCreating", code, StringComparison.Ordinal);
        Assert.Contains("public string CreateProgressText", code, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Infobase.CreateProgress.Search", code, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Infobase.CreateProgress.CheckBinding", code, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Infobase.CreateProgress.Creating", code, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateProgress_IsBoundInWpfAndAvalonia()
    {
        var wpf = ReadProjectFile("Workspace1C", "Views", "ServerMonitorWindow.xaml");
        var avalonia = ReadProjectFile("Workspace1C", "Views", "ServerMonitorWindow.Avalonia.cs");

        // issue #197: прогресс виден в обоих окнах создания базы (WPF и Avalonia).
        Assert.Contains("CreateProgressText", wpf, StringComparison.Ordinal);
        Assert.Contains("IsCreating", wpf, StringComparison.Ordinal);
        Assert.Contains("CreateProgressText", avalonia, StringComparison.Ordinal);
        Assert.Contains("IsCreating", avalonia, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ru.json")]
    [InlineData("en.json")]
    public void Localization_HasCreateProgressKeys(string fileName)
    {
        var json = ReadProjectFile("Workspace1C", "Localization", "Languages", fileName);

        // issue #197: ключи этапов прогресса создания базы есть в RU и EN.
        Assert.Contains("ServerMonitor.Infobase.CreateProgress.Search", json, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Infobase.CreateProgress.CheckBinding", json, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Infobase.CreateProgress.Creating", json, StringComparison.Ordinal);
        // Предупреждение о непрочитанных привязках (возможен пропуск дубликата).
        Assert.Contains("ServerMonitor.Infobase.CreateProgress.UnreadableFormat", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ru.json")]
    [InlineData("en.json")]
    public void Localization_HasDuplicateBindingKeys(string fileName)
    {
        var json = ReadProjectFile("Workspace1C", "Localization", "Languages", fileName);

        Assert.Contains("ServerMonitor.Infobase.DuplicateBindingTitle", json, StringComparison.Ordinal);
        Assert.Contains("ServerMonitor.Infobase.DuplicateBindingFormat", json, StringComparison.Ordinal);
        // Формат сообщения использует три подстановки: имя БД, сервер, имя базы в кластере.
        Assert.Contains("{0}", json, StringComparison.Ordinal);
        Assert.Contains("{1}", json, StringComparison.Ordinal);
        Assert.Contains("{2}", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Detector_IsPlatformIndependentService()
    {
        var code = ReadProjectFile("Workspace1C", "Services", "ClusterInfobaseDuplicateDetector.cs");

        // Чистый сервис без платформенных зависимостей и без rac.
        Assert.DoesNotContain("System.Windows", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Avalonia", code, StringComparison.Ordinal);
        Assert.Contains("public static bool TryFindDuplicate(", code, StringComparison.Ordinal);
    }
}
