using System;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты фолбэка по разрядности в интерактивном запуске базы (issue #208):
/// при отсутствии платформы выбранной разрядности запускается установленная
/// противоположная (как в штатном стартере 1С), а не выдаётся ошибка.
/// Покрыты: срабатывание фолбэка, его отсутствие при наличии выбранной разрядности,
/// тонкий клиент для веб-базы и source-guard точек подключения единого помощника
/// (Windows + Linux, паритет). Мок-каталоги платформы — с фейковым PE
/// (по образцу <see cref="OneCLauncherArchitectureTests"/>).
/// </summary>
[Collection("PlatformVersionCache")]
public sealed class Issue208ArchFallbackTests
{
    // Заведомо «неустановленная» версия, чтобы реальные платформы машины не влияли
    // на мок-каталоги (в поиске версия сопоставляется точно — 4 сегмента).
    private const string Version = "8.3.99.12345";

    // ===================== Юнит: фолбэк по разрядности =====================

    [Fact]
    public void FindExecutableWithArchFallback_PreferredX86Missing_FallsBackToX64()
    {
#if LINUX
        return; // Windows-раскладка платформы (1cv8.exe) неприменима в Linux-сборке
#endif
        // Выбрана 32-битная разрядность, но установлена только 64-битная —
        // должен сработать фолбэк на 64-бит (issue #208).
        using var temp = new TempDirectory();
        var root64 = Path.Combine(temp.Path, "pf64");
        var bin64 = CreatePlatform(root64, Version, machine: 0x8664, exeName: "1cv8.exe");

        var infobase = new Infobase { Id = "ib208", Name = "База208", PlatformVersion = Version, Architecture = "32" };

        var previousPaths = PlatformVersionService.GetAdditionalSearchPaths();
        var previousDefault = OneCLauncher.DefaultArchitectureMode;
        var previousSession = OneCLauncher.SessionArchitecture;
        try
        {
            PlatformVersionService.SetAdditionalSearchPaths(new[] { root64 });
            OneCLauncher.DefaultArchitectureMode = "X64";
            OneCLauncher.SessionArchitecture = SessionArchitectureMode.Auto;

            var exe = OneCLauncher.FindExecutableWithArchFallback(
                infobase, OneCArchitecture.x86, OneCClientType.Thick, OneCLaunchMode.Enterprise);

            Assert.NotNull(exe);
            Assert.StartsWith(bin64, exe!, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith("1cv8.exe", exe!, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            OneCLauncher.DefaultArchitectureMode = previousDefault;
            OneCLauncher.SessionArchitecture = previousSession;
            PlatformVersionService.SetAdditionalSearchPaths(previousPaths);
            PlatformVersionService.InvalidateSearchCache();
        }
    }

    [Fact]
    public void FindExecutableWithArchFallback_PreferredX86Present_NoFallback()
    {
#if LINUX
        return;
#endif
        // Платформа выбранной разрядности установлена — фолбэк НЕ срабатывает,
        // берётся именно 32-битный клиент (issue #73/#146 сохранены).
        using var temp = new TempDirectory();
        var root32 = Path.Combine(temp.Path, "pf32");
        var root64 = Path.Combine(temp.Path, "pf64");
        var bin32 = CreatePlatform(root32, Version, machine: 0x014c, exeName: "1cv8.exe");
        CreatePlatform(root64, Version, machine: 0x8664, exeName: "1cv8.exe");

        var infobase = new Infobase { Id = "ib208", Name = "База208", PlatformVersion = Version, Architecture = "32" };

        var previousPaths = PlatformVersionService.GetAdditionalSearchPaths();
        var previousDefault = OneCLauncher.DefaultArchitectureMode;
        var previousSession = OneCLauncher.SessionArchitecture;
        try
        {
            PlatformVersionService.SetAdditionalSearchPaths(new[] { root32, root64 });
            OneCLauncher.DefaultArchitectureMode = "X64";
            OneCLauncher.SessionArchitecture = SessionArchitectureMode.Auto;

            var exe = OneCLauncher.FindExecutableWithArchFallback(
                infobase, OneCArchitecture.x86, OneCClientType.Thick, OneCLaunchMode.Enterprise);

            Assert.NotNull(exe);
            Assert.StartsWith(bin32, exe!, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith("1cv8.exe", exe!, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            OneCLauncher.DefaultArchitectureMode = previousDefault;
            OneCLauncher.SessionArchitecture = previousSession;
            PlatformVersionService.SetAdditionalSearchPaths(previousPaths);
            PlatformVersionService.InvalidateSearchCache();
        }
    }

    [Fact]
    public void FindExecutableWithArchFallback_PreferredX64Missing_FallsBackToX86()
    {
#if LINUX
        return;
#endif
        // Зеркальный случай: выбрана 64-битная разрядность, установлена только 32-битная.
        using var temp = new TempDirectory();
        var root32 = Path.Combine(temp.Path, "pf32");
        var bin32 = CreatePlatform(root32, Version, machine: 0x014c, exeName: "1cv8.exe");

        var infobase = new Infobase { Id = "ib208", Name = "База208", PlatformVersion = Version, Architecture = "64" };

        var previousPaths = PlatformVersionService.GetAdditionalSearchPaths();
        var previousDefault = OneCLauncher.DefaultArchitectureMode;
        var previousSession = OneCLauncher.SessionArchitecture;
        try
        {
            PlatformVersionService.SetAdditionalSearchPaths(new[] { root32 });
            OneCLauncher.DefaultArchitectureMode = "X64";
            OneCLauncher.SessionArchitecture = SessionArchitectureMode.Auto;

            var exe = OneCLauncher.FindExecutableWithArchFallback(
                infobase, OneCArchitecture.x64, OneCClientType.Thick, OneCLaunchMode.Enterprise);

            Assert.NotNull(exe);
            Assert.StartsWith(bin32, exe!, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith("1cv8.exe", exe!, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            OneCLauncher.DefaultArchitectureMode = previousDefault;
            OneCLauncher.SessionArchitecture = previousSession;
            PlatformVersionService.SetAdditionalSearchPaths(previousPaths);
            PlatformVersionService.InvalidateSearchCache();
        }
    }

    [Fact]
    public void FindExecutableWithArchFallback_ThinClient_ResolvesThinBinary()
    {
#if LINUX
        return;
#endif
        // Веб-база запускается тонким клиентом (issue #150): при clientType == Thin
        // помощник обязан разрешить именно тонкий бинарник 1cv8c.exe.
        using var temp = new TempDirectory();
        var root64 = Path.Combine(temp.Path, "pf64");
        var bin64 = CreatePlatform(root64, Version, machine: 0x8664, exeName: "1cv8c.exe");

        var infobase = new Infobase { Id = "ib208", Name = "База208", PlatformVersion = Version, Architecture = "64" };

        var previousPaths = PlatformVersionService.GetAdditionalSearchPaths();
        var previousDefault = OneCLauncher.DefaultArchitectureMode;
        var previousSession = OneCLauncher.SessionArchitecture;
        try
        {
            PlatformVersionService.SetAdditionalSearchPaths(new[] { root64 });
            OneCLauncher.DefaultArchitectureMode = "X64";
            OneCLauncher.SessionArchitecture = SessionArchitectureMode.Auto;

            var exe = OneCLauncher.FindExecutableWithArchFallback(
                infobase, OneCArchitecture.x64, OneCClientType.Thin, OneCLaunchMode.Enterprise);

            Assert.NotNull(exe);
            Assert.StartsWith(bin64, exe!, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith("1cv8c.exe", exe!, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            OneCLauncher.DefaultArchitectureMode = previousDefault;
            OneCLauncher.SessionArchitecture = previousSession;
            PlatformVersionService.SetAdditionalSearchPaths(previousPaths);
            PlatformVersionService.InvalidateSearchCache();
        }
    }

    // ===================== Source-guard: точки подключения =====================

    [Fact]
    public void InteractiveLaunch_Windows_UsesArchFallbackHelper()
    {
        var src = ReadSource("Workspace1C", "Services", "OneCLauncher.cs");

        // Боевой путь запуска использует единый помощник с фолбэком...
        Assert.Contains("FindExecutableWithArchFallback(infobase, architecture, clientType, mode)", src, StringComparison.Ordinal);
        Assert.Contains("internal static string? FindExecutableWithArchFallback(", src, StringComparison.Ordinal);
        // ...а не одиночный поиск exe без фолбэка (прежний RC-208).
        Assert.DoesNotContain("FindExecutable(ResolveLaunchVersion(infobase, architecture)", src, StringComparison.Ordinal);
    }

    [Fact]
    public void InteractiveLaunch_Linux_UsesArchFallbackHelper()
    {
        var src = ReadSource("Workspace1C", "Services", "OneCLauncher.Linux.Process.cs");

        // Паритет Windows/Linux: зеркальный помощник и его вызов в Launch.
        Assert.Contains("FindExecutableWithArchFallback(infobase, architecture, clientType, mode)", src, StringComparison.Ordinal);
        Assert.Contains("internal static string? FindExecutableWithArchFallback(", src, StringComparison.Ordinal);
        Assert.DoesNotContain("FindExecutable(ResolveLaunchVersion(infobase, architecture)", src, StringComparison.Ordinal);
    }

    [Fact]
    public void ArchFallback_RejectsLauncherExe()
    {
        // 1CEStart.exe как «фолбэк по разрядности» запрещён (issues #150/#28) — обе платформы.
        var win = ReadSource("Workspace1C", "Services", "OneCLauncher.cs");
        var linux = ReadSource("Workspace1C", "Services", "OneCLauncher.Linux.Process.cs");

        Assert.Contains("EndsWith(\"1CEStart.exe\"", win, StringComparison.Ordinal);
        Assert.Contains("EndsWith(\"1CEStart.exe\"", linux, StringComparison.Ordinal);
    }

    [Fact]
    public void WebBase_ForcesThinClient_BeforeArchFallback()
    {
        var src = ReadSource("Workspace1C", "Services", "OneCLauncher.cs");

        // Веб-база принудительно запускается тонким клиентом (issue #150)...
        Assert.Contains("clientType = OneCClientType.Thin;", src, StringComparison.Ordinal);
        var webIndex = src.IndexOf("if (infobase.Connection.Type == ConnectionType.WebServer)", StringComparison.Ordinal);
        var helperIndex = src.IndexOf("FindExecutableWithArchFallback(infobase, architecture, clientType, mode)", StringComparison.Ordinal);
        // ...и это происходит ДО выбора exe с фолбэком (иначе веб-база могла бы уйти на толстый клиент).
        Assert.True(webIndex >= 0, "Не найдена ветка веб-базы в Launch");
        Assert.True(helperIndex > webIndex, "Веб-база должна принудительно включать тонкий клиент до выбора exe");
    }

    // ======================= Хелперы =======================

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null &&
               !Directory.Exists(Path.Combine(dir.FullName, "Workspace1C", "Views")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string ReadSource(params string[] parts)
    {
        var path = Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray());
        Assert.True(File.Exists(path), "Не найден файл: " + path);
        return File.ReadAllText(path);
    }

    /// <summary>Каталог bin платформы версии <paramref name="version"/> с указанным
    /// exe (минимальный PE с заданным Machine), чтобы сканер считал разрядность.</summary>
    private static string CreatePlatform(string root, string version, ushort machine, string exeName)
    {
        var binDir = Path.Combine(root, "1cv8", version, "bin");
        Directory.CreateDirectory(binDir);
        WriteFakePe(Path.Combine(binDir, exeName), machine);
        return binDir;
    }

    /// <summary>Минимальный PE-файл для <see cref="PlatformVersionService"/>: MZ-заголовок,
    /// e_lfanew=0x80, сигнатура «PE\0\0», Machine (0x014c — I386, 0x8664 — AMD64).</summary>
    private static void WriteFakePe(string path, ushort machine)
    {
        var bytes = new byte[0x100];
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';          // «MZ»
        bytes[0x3C] = 0x80;            // e_lfanew
        bytes[0x80] = (byte)'P';
        bytes[0x81] = (byte)'E';       // «PE\0\0»
        bytes[0x82] = 0x00;
        bytes[0x83] = 0x00;
        bytes[0x84] = (byte)(machine & 0xFF);
        bytes[0x85] = (byte)(machine >> 8);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>Временный каталог, удаляемый при освобождении.</summary>
    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "w1c208_" + Guid.NewGuid().ToString("N"));

        public TempDirectory() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                    Directory.Delete(Path, recursive: true);
            }
            catch
            {
                // Очистка временных файлов не должна ронять тест.
            }
        }
    }
}
