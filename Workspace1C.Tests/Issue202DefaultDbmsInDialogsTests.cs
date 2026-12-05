using System;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #202 «Тип СУБД по-умолчанию»: общая настройка
/// <see cref="AppSettings.DefaultDbmsKind"/> применяется не только в профиле резервных
/// копий, но и в диалогах создания баз (WPF и Avalonia), миграции между кластерами и
/// клонировании серверной базы. Приоритет — «сохранённый ввод/кластер → настройка по
/// умолчанию → дефолт диалога» (тот же порядок, что в <see cref="DbmsDefaults.Resolve"/>);
/// при «не задан» поведение диалогов не меняется. Проверяются чистый маппинг
/// <see cref="DbmsDefaults"/>, нормализация типа СУБД в диалогах и source-гварды WPF/Avalonia.
/// </summary>
public sealed class Issue202DefaultDbmsInDialogsTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Workspace1C", "Views")) &&
                Directory.Exists(Path.Combine(dir.FullName, "Workspace1C.Tests")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Корень репозитория не найден из тестового каталога.");
    }

    private static string ReadProjectFile(params string[] relativeParts) =>
        File.ReadAllText(Path.Combine(new[] { FindRepoRoot() }.Concat(relativeParts).ToArray()));

    // ======================= Чистый маппинг настройки → значение списка =======================

    [Fact]
    public void DropdownDefault_UsesCreateDialogRacValues()
    {
        // Списки диалогов создания/миграции/клонирования содержат rac-значения, их же
        // понимает CreateInfobaseService.BuildDbServerString при сборке DBSrvr с портом.
        Assert.Equal(RacDbms.PostgreSql, DbmsDefaults.DropdownDefault("PostgreSQL"));
        Assert.Equal(RacDbms.MssqlServer, DbmsDefaults.DropdownDefault("MsSql"));
        Assert.Equal(RacDbms.PostgreSql, DbmsDefaults.DropdownDefault("postgres"));
        Assert.Equal(RacDbms.MssqlServer, DbmsDefaults.DropdownDefault("Microsoft SQL Server"));
    }

    [Fact]
    public void DropdownDefault_NotSet_KeepsDialogDefault()
    {
        // «не задан» — прежний дефолт диалога (поведение не меняется).
        Assert.Equal(RacDbms.MssqlServer, DbmsDefaults.DropdownDefault(null, RacDbms.MssqlServer));
        Assert.Equal(RacDbms.MssqlServer, DbmsDefaults.DropdownDefault("", RacDbms.MssqlServer));
        Assert.Equal(RacDbms.MssqlServer, DbmsDefaults.DropdownDefault("notset", RacDbms.MssqlServer));
        Assert.Equal(string.Empty, DbmsDefaults.DropdownDefault("неизвестно"));
    }

    [Fact]
    public void ResolveDropdown_SavedBeatsSettingBeatsDialogDefault()
    {
        // Приоритет «сохранённый/кластер → настройка → дефолт диалога» (как DbmsDefaults.Resolve).
        Assert.Equal(RacDbms.PostgreSql,
            DbmsDefaults.ResolveDropdown(RacDbms.PostgreSql, "MsSql", RacDbms.MssqlServer));
        Assert.Equal(RacDbms.MssqlServer,
            DbmsDefaults.ResolveDropdown("", "MsSql", RacDbms.PostgreSql));
        Assert.Equal(RacDbms.PostgreSql,
            DbmsDefaults.ResolveDropdown(null, "PostgreSQL", RacDbms.MssqlServer));
        Assert.Equal(RacDbms.MssqlServer,
            DbmsDefaults.ResolveDropdown(null, null, RacDbms.MssqlServer));
    }

    // ======================= Нормализация типа СУБД в диалогах =======================

    [Fact]
    public void RacInfobaseCreate_NormalizeDbms_SourceBeatsSettingBeatsDefault()
    {
        // Известный тип из вывода rac важнее настройки по умолчанию.
        Assert.Equal(RacDbms.PostgreSql,
            RacInfobaseCreateWindow.NormalizeDbms("postgresql", RacDbms.MssqlServer));
        Assert.Equal(RacDbms.MssqlServer,
            RacInfobaseCreateWindow.NormalizeDbms("mssqlserver", RacDbms.PostgreSql));
        // Неизвестный/пустой тип источника — настройка по умолчанию.
        Assert.Equal(RacDbms.PostgreSql,
            RacInfobaseCreateWindow.NormalizeDbms("", RacDbms.PostgreSql));
        Assert.Equal(RacDbms.PostgreSql,
            RacInfobaseCreateWindow.NormalizeDbms(null, RacDbms.PostgreSql));
        // Без настройки — прежний дефолт диалога (MSSQLServer).
        Assert.Equal(RacDbms.MssqlServer, RacInfobaseCreateWindow.NormalizeDbms("oracle?"));
    }

    [Fact]
    public void ClusterMigration_NormalizeDbms_SourceBeatsSettingBeatsDefault()
    {
        Assert.Equal(RacDbms.PostgreSql,
            ClusterMigrationViewModel.NormalizeDbms("postgresql", RacDbms.MssqlServer));
        Assert.Equal(RacDbms.PostgreSql,
            ClusterMigrationViewModel.NormalizeDbms("", RacDbms.PostgreSql));
        Assert.Equal(RacDbms.PostgreSql,
            ClusterMigrationViewModel.NormalizeDbms(null, RacDbms.PostgreSql));
        Assert.Equal(RacDbms.MssqlServer,
            ClusterMigrationViewModel.NormalizeDbms("unknown", RacDbms.MssqlServer));
    }

    [Fact]
    public void ClusterMigrationViewModel_DefaultDbmsFallback_FromSetting()
    {
        // Настройка «Тип СУБД по умолчанию» превращается в дефолт приёмника (rac-значение),
        // при «не задан» — прежний MSSQLServer.
        var pg = new ClusterMigrationViewModel(
            new ThrowingRacClient(), Array.Empty<Infobase>(), Array.Empty<ManagementServer>(),
            defaultDbmsSetting: "PostgreSQL");
        Assert.Equal(RacDbms.PostgreSql, pg.DefaultDbmsFallback);
        Assert.Equal(RacDbms.PostgreSql, pg.Dbms); // поле предзаполняется уже при открытии окна

        var none = new ClusterMigrationViewModel(
            new ThrowingRacClient(), Array.Empty<Infobase>(), Array.Empty<ManagementServer>());
        Assert.Equal(RacDbms.MssqlServer, none.DefaultDbmsFallback);
        Assert.Equal(RacDbms.MssqlServer, none.Dbms);
    }

    // ======================= Source-гварды: диалоги предзаполняют СУБД =======================

    [Fact]
    public void CreateInfobaseWindow_WpfAndAvalonia_PrefillDbmsFromSetting()
    {
        var wpf = ReadProjectFile("Workspace1C", "Views", "CreateInfobaseWindow.xaml.cs");
        var avalonia = ReadProjectFile("Workspace1C", "Views", "CreateInfobaseWindow.Avalonia.cs");

        foreach (var source in new[] { wpf, avalonia })
        {
            Assert.Contains("DbmsDefaults.DropdownDefault", source, StringComparison.Ordinal);
            Assert.Contains("DefaultDbmsKind", source, StringComparison.Ordinal);
        }
        // WPF и Avalonia предзаполняют «СУБД» из настройки в RestoreLastCreateState.
        Assert.Contains("DbmsBox.Text = DbmsDefaults.DropdownDefault", wpf, StringComparison.Ordinal);
        Assert.Contains("_dbmsBox.Text = DbmsDefaults.DropdownDefault", avalonia, StringComparison.Ordinal);
    }

    [Fact]
    public void RacInfobaseCreateWindow_WpfAndAvalonia_PrefillDbmsFromSetting()
    {
        var wpf = ReadProjectFile("Workspace1C", "Views", "RacInfobaseCreateWindow.xaml.cs");
        var avalonia = ReadProjectFile("Workspace1C", "Views", "RacInfobaseCreateWindow.Avalonia.cs");

        foreach (var source in new[] { wpf, avalonia })
        {
            Assert.Contains("DefaultDbmsForNewBase", source, StringComparison.Ordinal);
            Assert.Contains("DefaultDbmsKind", source, StringComparison.Ordinal);
            Assert.Contains("NormalizeDbms(summary.Dbms, DefaultDbmsForNewBase())", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ClusterMigration_PassesSettingIntoViewModel()
    {
        var vm = ReadProjectFile("Workspace1C", "ViewModels", "ClusterMigrationViewModel.cs");
        var wpf = ReadProjectFile("Workspace1C", "Views", "ClusterMigrationWindow.xaml.cs");
        var avalonia = ReadProjectFile("Workspace1C", "Views", "ClusterMigrationWindow.Avalonia.cs");

        Assert.Contains("_defaultDbmsFallback", vm, StringComparison.Ordinal);
        Assert.Contains("NormalizeDbms(firstSource.Dbms, _defaultDbmsFallback)", vm, StringComparison.Ordinal);
        Assert.Contains("DefaultDbmsKind", wpf, StringComparison.Ordinal);
        Assert.Contains("DefaultDbmsKind", avalonia, StringComparison.Ordinal);
    }

    [Fact]
    public void CloneServer_PrefillsDbmsFromSetting()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "CloneServerInfobaseWindow.xaml.cs");
        Assert.Contains("DbmsDefaults.DropdownDefault", source, StringComparison.Ordinal);
        Assert.Contains("DefaultDbmsKind", source, StringComparison.Ordinal);
    }

    [Fact]
    public void OnTypeChanged_DoesNotTouchDbmsSelection()
    {
        // При переключении «Файловая/Клиент-серверная» значение СУБД не теряется:
        // обработчик смены типа не трогает поле «СУБД».
        var wpf = ReadProjectFile("Workspace1C", "Views", "CreateInfobaseWindow.xaml.cs");
        var avalonia = ReadProjectFile("Workspace1C", "Views", "CreateInfobaseWindow.Avalonia.cs");

        Assert.DoesNotContain("DbmsBox", ExtractMethod(wpf, "private void OnTypeChanged(object sender"), StringComparison.Ordinal);
        Assert.DoesNotContain("_dbmsBox", ExtractMethod(avalonia, "private void OnTypeChanged()"), StringComparison.Ordinal);
    }

    /// <summary>Возвращает текст метода от сигнатуры до следующего объявления private/public-метода.</summary>
    private static string ExtractMethod(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Метод не найден: {signature}");
        var nextPrivate = source.IndexOf("\n        private ", start + signature.Length, StringComparison.Ordinal);
        var nextPublic = source.IndexOf("\n        public ", start + signature.Length, StringComparison.Ordinal);
        var candidates = new[] { nextPrivate, nextPublic }.Where(i => i > 0).ToArray();
        var end = candidates.Length > 0 ? candidates.Min() : source.Length;
        return source.Substring(start, end - start);
    }

    /// <summary>rac-клиент-заглушка: тесты не выполняют операции, конструктор только строит VM.</summary>
    private sealed class ThrowingRacClient : IRacClient
    {
        public string LastActionError => string.Empty;
        public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<RacCluster>> GetClustersAsync(
            RacConnectionParams p, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<RacInfobaseSummary>> GetInfobasesAsync(
            RacConnectionParams p, Guid c, System.Threading.CancellationToken ct = default, TimeSpan? timeout = null)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<RacInfobaseInfo?> GetInfobaseInfoAsync(
            RacConnectionParams p, Guid c, Guid i, string? u, string? pw,
            System.Threading.CancellationToken ct = default, TimeSpan? timeout = null)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<RacSessionInfo>> GetSessionsAsync(
            RacConnectionParams p, Guid c, Guid? i = null, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<bool> TerminateSessionAsync(
            RacConnectionParams p, Guid c, Guid s, Guid? pr = null, string? u = null, string? pw = null,
            System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<bool> UpdateInfobaseAsync(
            RacConnectionParams p, Guid c, Guid i, RacInfobaseUpdateRequest r, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<RacProcessInfo>> GetProcessesAsync(
            RacConnectionParams p, Guid c, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<RacClusterInfo?> GetClusterInfoAsync(
            RacConnectionParams p, Guid c, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<RacConnectionInfo>> GetConnectionsAsync(
            RacConnectionParams p, Guid c, Guid? i = null, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<RacLockInfo>> GetLocksAsync(
            RacConnectionParams p, Guid c, Guid? i = null, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<RacJobInfo>> GetJobsAsync(
            RacConnectionParams p, Guid c, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<bool> UpdateClusterAsync(
            RacConnectionParams p, Guid c, RacClusterUpdate u, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<bool> SetJobStateAsync(
            RacConnectionParams p, Guid c, Guid j, RacJobAction a, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<bool> DisconnectConnectionAsync(
            RacConnectionParams p, Guid c, Guid con, Guid? pr = null, string? u = null, string? pw = null,
            System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<bool> CreateInfobaseAsync(
            RacConnectionParams p, Guid c, RacInfobaseCreateRequest r, System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
        public System.Threading.Tasks.Task<bool> DropInfobaseAsync(
            RacConnectionParams p, Guid c, Guid i, bool d = false, string? u = null, string? pw = null,
            System.Threading.CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
