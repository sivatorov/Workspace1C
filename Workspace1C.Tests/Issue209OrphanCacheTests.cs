using System;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты issue #209 (цикл 1.0.2.14) «Очистка кеша — остатки»:
/// <list type="bullet">
/// <item>RC-209: асимметрия идентификации — «остатки» распознавались строго уже, чем каталоги
/// живых баз (только «голый» GUID), из-за чего клиент-серверный остаток
/// <c>Srvr__…__Ref__…__</c> не находился и галка «Остатки от удалённых баз» показывала 0;</item>
/// <item>единый предикат <c>IsPlatformCacheDirName</c> (GUID либо <c>Srvr__…__Ref__…__</c>)
/// применяется в детекторе остатков (F1/F2) и в Linux-ветке (F5);</item>
/// <item>при нечитаемой карте IdConnStrMap поиск не отключается: клиент-серверные имена и
/// <c>*.deleting_*</c> распознаются по имени, «голые» GUID — только при доступной карте (F3);</item>
/// <item>рекурсия по вложенным каталогам версий (F4);</item>
/// <item>страж паритета: обе оболочки (WPF и Avalonia) считают «остатки» через
/// <see cref="OneCCacheCleaner.GetOrphanSize"/>.</item>
/// </list>
/// </summary>
[Collection(OneCCacheCleanerStaticState.Name)]
public sealed class Issue209OrphanCacheTests
{
    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ws1c-issue209-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void WriteFile(string path, int bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }

    private static void DeleteDir(string? path)
    {
        if (path is null || !Directory.Exists(path))
            return;
        try { Directory.Delete(path, recursive: true); }
        catch { /* Лучшее усилие: temp-каталоги чистит ОС. */ }
    }

    /// <summary>Карта IdConnStrMap доступна (пустая — ни одна база не сопоставлена).</summary>
    private static void SetAvailableMap()
        => OneCCacheCleaner.SetIdConnStrMapForTests(Array.Empty<(string, string)>());

    /// <summary>Карта IdConnStrMap нечитаема (как если бы файл 1cv8u.pfl отсутствовал).</summary>
    private static void SetUnavailableMap()
        => OneCCacheCleaner.SetIdConnStrMapForTests(null);

    private static long OrphanSize(OneCCacheKind kind, params Infobase[] bases)
        => OneCCacheCleaner.GetOrphanSize(kind, bases);

    private static Infobase NewClientServerBase(string server, string databaseName)
    {
        var ib = new Infobase { Id = "ib-id", Name = databaseName };
        ib.Connection.Type = ConnectionType.ClientServer;
        ib.Connection.Server = server;
        ib.Connection.DatabaseName = databaseName;
        return ib;
    }

    // ===================== Клиент-серверный остаток (RC-209) =====================

    [Fact]
    public void GetOrphanSize_FindsClientServerLeftover_WhenBaseRemoved()
    {
        var temp = CreateTempDir();
        try
        {
            var root = Path.Combine(temp, "1cv8");
            var orphan = Path.Combine(root, "Srvr__srv__Ref__Gone__");
            WriteFile(Path.Combine(orphan, "data.dat"), 512);

            OneCCacheCleaner.SetAdditionalRoots(new[] { root });
            SetAvailableMap();
            try
            {
                var withOrphan = OrphanSize(OneCCacheKind.User);
                Directory.Delete(orphan, true);
                var withoutOrphan = OrphanSize(OneCCacheKind.User);
                // Раньше клиент-серверный остаток не распознавался (0). Теперь находится.
                Assert.Equal(512, withOrphan - withoutOrphan);

                // Очистка удаляет остаток.
                WriteFile(Path.Combine(orphan, "data.dat"), 512);
                var removed = OneCCacheCleaner.ClearOrphans(OneCCacheKind.User, Array.Empty<Infobase>());
                Assert.True(removed >= 1, "Очистка должна удалить найденный остаток.");
                Assert.False(Directory.Exists(orphan));
            }
            finally
            {
                OneCCacheCleaner.ResetIdConnStrMapForTests();
                OneCCacheCleaner.SetAdditionalRoots(null);
            }
        }
        finally
        {
            DeleteDir(temp);
        }
    }

    [Fact]
    public void GetOrphanSize_KeepsLiveClientServerCache()
    {
        var temp = CreateTempDir();
        try
        {
            var root = Path.Combine(temp, "1cv8");
            var live = Path.Combine(root, "Srvr__srv__Ref__Gone__");
            WriteFile(Path.Combine(live, "data.dat"), 512);

            var ib = NewClientServerBase("srv", "Gone");

            OneCCacheCleaner.SetAdditionalRoots(new[] { root });
            SetAvailableMap();
            try
            {
                var withLive = OrphanSize(OneCCacheKind.User, ib);
                Directory.Delete(live, true);
                var withoutLive = OrphanSize(OneCCacheKind.User, ib);
                // Каталог живой клиент-серверной базы не считается остатком.
                Assert.Equal(0, withLive - withoutLive);

                // И очистка его не удаляет.
                WriteFile(Path.Combine(live, "data.dat"), 512);
                OneCCacheCleaner.ClearOrphans(OneCCacheKind.User, new[] { ib });
                Assert.True(Directory.Exists(live), "Каталог живой базы не должен удаляться.");
            }
            finally
            {
                OneCCacheCleaner.ResetIdConnStrMapForTests();
                OneCCacheCleaner.SetAdditionalRoots(null);
            }
        }
        finally
        {
            DeleteDir(temp);
        }
    }

    // ===================== GUID-остаток (регресс существующего поведения) =====================

    [Fact]
    public void GetOrphanSize_FindsGuidLeftover_WhenMapAvailable()
    {
        var temp = CreateTempDir();
        try
        {
            var root = Path.Combine(temp, "1cv8");
            var orphan = Path.Combine(root, "33333333-3333-3333-3333-333333333333");
            WriteFile(Path.Combine(orphan, "data.dat"), 256);

            OneCCacheCleaner.SetAdditionalRoots(new[] { root });
            SetAvailableMap();
            try
            {
                var withOrphan = OrphanSize(OneCCacheKind.User);
                Directory.Delete(orphan, true);
                var withoutOrphan = OrphanSize(OneCCacheKind.User);
                Assert.Equal(256, withOrphan - withoutOrphan);
            }
            finally
            {
                OneCCacheCleaner.ResetIdConnStrMapForTests();
                OneCCacheCleaner.SetAdditionalRoots(null);
            }
        }
        finally
        {
            DeleteDir(temp);
        }
    }

    // ===================== Режим без карты IdConnStrMap (F3) =====================

    [Fact]
    public void GetOrphanSize_MapUnavailable_StillFindsClientServerLeftover()
    {
        var temp = CreateTempDir();
        try
        {
            var root = Path.Combine(temp, "1cv8");
            var srvr = Path.Combine(root, "Srvr__srv__Ref__Gone__");
            var guid = Path.Combine(root, "44444444-4444-4444-4444-444444444444");
            WriteFile(Path.Combine(srvr, "data.dat"), 512);
            WriteFile(Path.Combine(guid, "data.dat"), 256);

            OneCCacheCleaner.SetAdditionalRoots(new[] { root });
            SetUnavailableMap();
            try
            {
                var before = OneCCacheCleaner.GetOrphanSummary(OneCCacheKind.User, Array.Empty<Infobase>());
                var s1 = OrphanSize(OneCCacheKind.User);

                Directory.Delete(guid, true);
                var after = OneCCacheCleaner.GetOrphanSummary(OneCCacheKind.User, Array.Empty<Infobase>());
                Assert.Equal(256, before.Unknown - after.Unknown);
                var s2 = OrphanSize(OneCCacheKind.User);
                // «Голый» GUID при нечитаемой карте не считается остатком (консервативно:
                // нельзя отличить кэш живой базы от остатка).
                Assert.Equal(0, s1 - s2);

                Directory.Delete(srvr, true);
                var s3 = OrphanSize(OneCCacheKind.User);
                // Клиент-серверный остаток находится и без карты.
                Assert.Equal(512, s2 - s3);
            }
            finally
            {
                OneCCacheCleaner.ResetIdConnStrMapForTests();
                OneCCacheCleaner.SetAdditionalRoots(null);
            }
        }
        finally
        {
            DeleteDir(temp);
        }
    }

    // ===================== Служебные каталоги не считаются остатками =====================

    [Fact]
    public void GetOrphanSize_DoesNotTreatServiceDirsAsOrphans()
    {
        var temp = CreateTempDir();
        try
        {
            var root = Path.Combine(temp, "1cv8");
            WriteFile(Path.Combine(root, "conf", "x.dat"), 128);
            WriteFile(Path.Combine(root, "logs", "y.dat"), 64);
            WriteFile(Path.Combine(root, "ExtCompT", "z.dat"), 32);

            OneCCacheCleaner.SetAdditionalRoots(new[] { root });
            SetAvailableMap();
            try
            {
                var withService = OrphanSize(OneCCacheKind.User);
                Directory.Delete(Path.Combine(root, "conf"), true);
                Directory.Delete(Path.Combine(root, "logs"), true);
                Directory.Delete(Path.Combine(root, "ExtCompT"), true);
                var withoutService = OrphanSize(OneCCacheKind.User);
                Assert.Equal(0, withService - withoutService);
            }
            finally
            {
                OneCCacheCleaner.ResetIdConnStrMapForTests();
                OneCCacheCleaner.SetAdditionalRoots(null);
            }
        }
        finally
        {
            DeleteDir(temp);
        }
    }

    // ===================== След оборванного удаления *.deleting_* (issue #178) =====================

    [Fact]
    public void GetOrphanSize_FindsDeletingLeftover()
    {
        var temp = CreateTempDir();
        try
        {
            var root = Path.Combine(temp, "1cv8");
            var deleting = Path.Combine(root, "Srvr__srv__Ref__x__.deleting_" + Guid.NewGuid().ToString("N"));
            WriteFile(Path.Combine(deleting, "data.dat"), 384);

            OneCCacheCleaner.SetAdditionalRoots(new[] { root });
            SetAvailableMap();
            try
            {
                var withDeleting = OrphanSize(OneCCacheKind.User);
                Directory.Delete(deleting, true);
                var withoutDeleting = OrphanSize(OneCCacheKind.User);
                Assert.Equal(384, withDeleting - withoutDeleting);

                // Очистка удаляет след оборванного удаления.
                WriteFile(Path.Combine(deleting, "data.dat"), 384);
                var removed = OneCCacheCleaner.ClearOrphans(OneCCacheKind.User, Array.Empty<Infobase>());
                Assert.True(removed >= 1, "Очистка должна удалить след оборванного удаления.");
                Assert.False(Directory.Exists(deleting));
            }
            finally
            {
                OneCCacheCleaner.ResetIdConnStrMapForTests();
                OneCCacheCleaner.SetAdditionalRoots(null);
            }
        }
        finally
        {
            DeleteDir(temp);
        }
    }

    // ===================== Остаток во вложенных каталогах версий (F4) =====================

    [Fact]
    public void GetOrphanSize_FindsLeftoverInNestedVersionDirs()
    {
        var temp = CreateTempDir();
        try
        {
            var root = Path.Combine(temp, "1cv8");
            var orphan = Path.Combine(root, "8.3.24.1000", "8.3.24.2000", "Srvr__srv__Ref__Gone__");
            WriteFile(Path.Combine(orphan, "data.dat"), 640);

            OneCCacheCleaner.SetAdditionalRoots(new[] { root });
            SetAvailableMap();
            try
            {
                var withOrphan = OrphanSize(OneCCacheKind.User);
                Directory.Delete(orphan, true);
                var withoutOrphan = OrphanSize(OneCCacheKind.User);
                Assert.Equal(640, withOrphan - withoutOrphan);
            }
            finally
            {
                OneCCacheCleaner.ResetIdConnStrMapForTests();
                OneCCacheCleaner.SetAdditionalRoots(null);
            }
        }
        finally
        {
            DeleteDir(temp);
        }
    }

    // ===================== Комбинированная очистка: только остаток =====================

    [Fact]
    public void ClearOrphans_RemovesOnlyOrphans_KeepsLiveAndService()
    {
        var temp = CreateTempDir();
        try
        {
            var root = Path.Combine(temp, "1cv8");
            var orphan = Path.Combine(root, "Srvr__srv__Ref__Gone__");
            var live = Path.Combine(root, "Srvr__srv__Ref__Live__");
            var service = Path.Combine(root, "conf");
            WriteFile(Path.Combine(orphan, "data.dat"), 512);
            WriteFile(Path.Combine(live, "data.dat"), 512);
            WriteFile(Path.Combine(service, "x.dat"), 128);

            var ib = NewClientServerBase("srv", "Live");

            OneCCacheCleaner.SetAdditionalRoots(new[] { root });
            SetAvailableMap();
            try
            {
                var withAll = OrphanSize(OneCCacheKind.User, ib);
                Directory.Delete(orphan, true);
                var withoutOrphan = OrphanSize(OneCCacheKind.User, ib);
                // Учитывается только остаток; живой каталог и служебный — нет.
                Assert.Equal(512, withAll - withoutOrphan);

                WriteFile(Path.Combine(orphan, "data.dat"), 512);
                OneCCacheCleaner.ClearOrphans(OneCCacheKind.User, new[] { ib });
                Assert.False(Directory.Exists(orphan), "Остаток должен быть удалён.");
                Assert.True(Directory.Exists(live), "Каталог живой базы должен остаться.");
                Assert.True(Directory.Exists(service), "Служебный каталог должен остаться.");
            }
            finally
            {
                OneCCacheCleaner.ResetIdConnStrMapForTests();
                OneCCacheCleaner.SetAdditionalRoots(null);
            }
        }
        finally
        {
            DeleteDir(temp);
        }
    }

    // ===================== Страж паритета оболочек (WPF/Avalonia) =====================

    [Fact]
    public void CacheCleanWindows_UseGetOrphanSummary()
    {
        // Обе оболочки обязаны считать объём «остатков» через общий сервис GetOrphanSummary —
        // тогда паритет Windows/WPF и Linux/Avalonia обеспечивается единой логикой (issue #209).
        foreach (var file in new[]
                 {
                     Path.Combine("Workspace1C", "Views", "CacheCleanWindow.xaml.cs"),
                     Path.Combine("Workspace1C", "Views", "CacheCleanWindow.Avalonia.cs")
                 })
        {
            var source = ReadProjectFile(file);
            Assert.True(
                source.Contains("OneCCacheCleaner.GetOrphanSummary", StringComparison.Ordinal),
                $"Объём «остатков» должен считаться через GetOrphanSummary в {file}.");
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Workspace1C", "Views")) &&
                Directory.Exists(Path.Combine(dir.FullName, "Workspace1C.Tests")))
                return dir.FullName;
            dir = dir.Parent!;
        }

        throw new InvalidOperationException("Корень репозитория не найден из тестового каталога.");
    }

    private static string ReadProjectFile(string relativePath)
    {
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }
}
