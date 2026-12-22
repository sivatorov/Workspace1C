using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #218: у базы задана платформа (например, «8.3 [x64]»), которой нет на компьютере,
/// а установлена другая (например, 8.5) — автоматически запускается новейшая установленная
/// платформа (с приоритетом предпочтительной разрядности), без модального диалога подтверждения
/// (как штатный стартер 1С). Настройка версии в карточке базы не меняется. Если запуск всё же
/// не удался или платформ нет вообще — показывается понятная причина ошибки.
/// </summary>
[Collection("PlatformVersionCache")]
public sealed class Issue218PlatformFallbackTests
{
    private static readonly string[] Empty = Array.Empty<string>();

    [Fact]
    public void Describe_RequestedPrefixMissing_ReturnsInstalledAndSuggestsNewest()
    {
        var info = PlatformFallbackAdvisor.Describe(
            "8.3", OneCArchitecture.x64, new[] { "8.5.1.1150", "8.5.1.1302" }, Empty);

        Assert.NotNull(info);
        Assert.Equal("8.3", info!.Requested);
        Assert.Equal("8.5.1.1302", info.Suggested);
        Assert.Equal(new[] { "8.5.1.1302", "8.5.1.1150" }, info.Installed);
    }

    [Fact]
    public void Describe_VariantSuffixIsStripped()
    {
        var info = PlatformFallbackAdvisor.Describe(
            "8.3.25.1394 (64)", OneCArchitecture.x64, new[] { "8.5.1.1302" }, Empty);

        Assert.NotNull(info);
        Assert.Equal("8.3.25.1394", info!.Requested);
    }

    [Fact]
    public void Describe_RequestedPrefixInstalled_ReturnsNull()
    {
        Assert.Null(PlatformFallbackAdvisor.Describe(
            "8.3", OneCArchitecture.x64, new[] { "8.3.27.1859", "8.5.1.1302" }, Empty));
    }

    [Fact]
    public void Describe_ExactVersionInstalledInOtherArchitecture_ReturnsNull()
    {
        // Фолбэк по разрядности (issue #208) обрабатывает такой случай сам.
        Assert.Null(PlatformFallbackAdvisor.Describe(
            "8.3.27.1859", OneCArchitecture.x64, new[] { "8.5.1.1302" }, new[] { "8.3.27.1859" }));
    }

    [Fact]
    public void Describe_PrefixIsMatchedOnSegmentBoundary()
    {
        // «8.3» не должно совпадать с «8.30.x», а «8.3.2» — с «8.3.27.x».
        Assert.NotNull(PlatformFallbackAdvisor.Describe(
            "8.3", OneCArchitecture.x64, new[] { "8.30.1.1" }, Empty));
        Assert.NotNull(PlatformFallbackAdvisor.Describe(
            "8.3.2", OneCArchitecture.x64, new[] { "8.3.27.1859" }, Empty));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Describe_NoRequestedVersion_ReturnsNull(string? requested)
    {
        Assert.Null(PlatformFallbackAdvisor.Describe(
            requested, OneCArchitecture.x64, new[] { "8.5.1.1302" }, Empty));
    }

    [Fact]
    public void Describe_NothingInstalled_ReturnsNull()
    {
        Assert.Null(PlatformFallbackAdvisor.Describe("8.3", OneCArchitecture.x64, Empty, Empty));
    }

    [Fact]
    public void Describe_SuggestedPrefersRequestedArchitecture()
    {
        var info = PlatformFallbackAdvisor.Describe(
            "8.3", OneCArchitecture.x86, new[] { "8.5.1.1302" }, new[] { "8.5.1.1000" });

        Assert.Equal("8.5.1.1000", info!.Suggested);
    }

    [Fact]
    public void Describe_SuggestedFallsBackToOtherArchitecture()
    {
        var info = PlatformFallbackAdvisor.Describe(
            "8.3", OneCArchitecture.x86, new[] { "8.5.1.1302" }, Empty);

        Assert.Equal("8.5.1.1302", info!.Suggested);
    }

    [Fact]
    public void Describe_NumericVersionComparison()
    {
        var info = PlatformFallbackAdvisor.Describe(
            "8.3", OneCArchitecture.x64, new[] { "8.5.9.100", "8.5.10.50" }, Empty);

        Assert.Equal("8.5.10.50", info!.Suggested);
    }

    [Fact]
    public void BuildMessage_OfferAddsQuestion()
    {
        var info = new PlatformUnavailableInfo("8.3", new[] { "8.5.1.1302", "8.5.1.1150" }, "8.5.1.1302");

        var withOffer = PlatformFallbackAdvisor.BuildMessage("База1", info, true);
        var without = PlatformFallbackAdvisor.BuildMessage("База1", info, false);

        Assert.True(withOffer.Length > without.Length);
    }

    [Fact]
    public void PlatformVersionOverride_SetAndClear_DoNotThrow_AndIgnoreEmpty()
    {
        var ib = new Infobase { Name = "T", PlatformVersion = "8.3" };
        OneCLauncher.SetPlatformVersionOverride(ib, "  ");
        OneCLauncher.SetPlatformVersionOverride(ib, "8.5.1.1302");
        OneCLauncher.ClearPlatformVersionOverride(ib);
        Assert.Equal("8.3", ib.PlatformVersion); // настройка базы не меняется
    }

    [Fact]
    public void LocalizationKeys_PresentInRuAndEn()
    {
        var root = FindLanguagesDir();
        foreach (var file in new[] { "ru.json", "en.json" })
        {
            var text = File.ReadAllText(Path.Combine(root, file));
            foreach (var key in new[]
            {
                "Launcher.PlatformMissingFormat", "Launcher.PlatformOfferFormat",
                "Launcher.PlatformUseInstalledButton", "Launcher.PlatformCancelButton"
            })
                Assert.Contains("\"" + key + "\"", text);
        }
    }

    [Fact]
    public void BuildLaunchErrorMessage_NothingInstalled_ShowsPlatformNotFound()
    {
        var message = PlatformFallbackAdvisor.BuildLaunchErrorMessage(
            "База1", "8.3", OneCArchitecture.x64, Empty, Empty);

        Assert.Contains(Localization.LocalizationManager.T("Launcher.PlatformNotFoundTitle"), message);
        Assert.DoesNotContain(Localization.LocalizationManager.T("Main.OperationFailedDefault"), message);
    }

    [Fact]
    public void BuildLaunchErrorMessage_RequestedMissingWithOthersInstalled_ShowsMissingAndInstalled()
    {
        var expectedInfo = PlatformFallbackAdvisor.Describe(
            "8.3", OneCArchitecture.x64, new[] { "8.5.1.1302" }, Empty);
        var message = PlatformFallbackAdvisor.BuildLaunchErrorMessage(
            "База1", "8.3", OneCArchitecture.x64, new[] { "8.5.1.1302" }, Empty);

        Assert.NotNull(expectedInfo);
        Assert.Equal(PlatformFallbackAdvisor.BuildMessage("База1", expectedInfo!, withOffer: false), message);
        Assert.NotEqual(Localization.LocalizationManager.T("Main.OperationFailedDefault"), message);
    }

    [Fact]
    public void BuildLaunchErrorMessage_RequestedInstalled_ReturnsDefaultOperationFailed()
    {
        var message = PlatformFallbackAdvisor.BuildLaunchErrorMessage(
            "База1", "8.3", OneCArchitecture.x64, new[] { "8.3.27.1859" }, Empty);

        Assert.Equal(Localization.LocalizationManager.T("Main.OperationFailedDefault"), message);
    }

    [Theory]
    [InlineData(@"C:\Program Files\1cv8\8.5.1.1302\bin\1cv8c.exe", "8.5.1.1302")]
    [InlineData("/opt/1cv8/x86_64/8.5.1.1302/1cv8c", "8.5.1.1302")]
    [InlineData("/usr/bin/1cv8", null)]
    public void ExtractVersionFromExePath_ParsesWindowsAndLinuxPaths(string path, string? expected)
    {
        Assert.Equal(expected, OneCLauncher.ExtractVersionFromExePath(path));
    }

    [Fact]
    public void FindExecutableWithArchFallback_RequestedMissing_AutoSelectsNewestInstalledWithoutMutatingInfobase()
    {
#if LINUX
        return; // Windows-раскладка платформы (1cv8c.exe + PE) неприменима в Linux-сборке
#endif
        using var temp = new TempDirectory();
        var root64 = Path.Combine(temp.Path, "pf64");
        CreatePlatform(root64, "9.99.1.1150", machine: 0x8664, exeName: "1cv8c.exe");
        var newestBin = CreatePlatform(root64, "9.99.1.1302", machine: 0x8664, exeName: "1cv8c.exe");

        var infobase = new Infobase { Id = "ib218", Name = "База218", PlatformVersion = "7.99", Architecture = "64" };

        var previousPaths = PlatformVersionService.GetAdditionalSearchPaths();
        try
        {
            PlatformVersionService.SetAdditionalSearchPaths(new[] { root64 });
            PlatformVersionService.InvalidateSearchCache();

            var exe = OneCLauncher.FindExecutableWithArchFallback(
                infobase, OneCArchitecture.x64, OneCClientType.Thin, OneCLaunchMode.Enterprise);

            Assert.NotNull(exe);
            Assert.StartsWith(newestBin, exe!, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith("1cv8c.exe", exe!, StringComparison.OrdinalIgnoreCase);
            // Настройка версии в карточке базы не меняется.
            Assert.Equal("7.99", infobase.PlatformVersion);
        }
        finally
        {
            PlatformVersionService.SetAdditionalSearchPaths(previousPaths);
            PlatformVersionService.InvalidateSearchCache();
        }
    }

    [Fact]
    public void FindExecutableWithArchFallback_RequestedMissing_PrefersRequestedArchitecture()
    {
#if LINUX
        return;
#endif
        using var temp = new TempDirectory();
        var root32 = Path.Combine(temp.Path, "pf32");
        var root64 = Path.Combine(temp.Path, "pf64");
        var bin32 = CreatePlatform(root32, "9.99.1.1150", machine: 0x014c, exeName: "1cv8c.exe");
        CreatePlatform(root64, "9.99.1.1302", machine: 0x8664, exeName: "1cv8c.exe");

        var infobase = new Infobase { Id = "ib218_arch", Name = "База218", PlatformVersion = "7.99", Architecture = "32" };

        var previousPaths = PlatformVersionService.GetAdditionalSearchPaths();
        try
        {
            PlatformVersionService.SetAdditionalSearchPaths(new[] { root32, root64 });
            PlatformVersionService.InvalidateSearchCache();

            var exe = OneCLauncher.FindExecutableWithArchFallback(
                infobase, OneCArchitecture.x86, OneCClientType.Thin, OneCLaunchMode.Enterprise);

            Assert.NotNull(exe);
            Assert.StartsWith(bin32, exe!, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("7.99", infobase.PlatformVersion);
        }
        finally
        {
            PlatformVersionService.SetAdditionalSearchPaths(previousPaths);
            PlatformVersionService.InvalidateSearchCache();
        }
    }

    [Fact]
    public void BothShells_AutoFallbackWithoutConfirmationDialog()
    {
        var srcDir = FindSourceDir();
        var vm = Path.Combine(srcDir, "ViewModels");
        var services = Path.Combine(srcDir, "Services");
        var wpf = File.ReadAllText(Path.Combine(vm, "MainViewModel.Launch.cs"));
        var linux = File.ReadAllText(Path.Combine(vm, "LaunchViewModel.Avalonia.cs"));
        var winLauncher = File.ReadAllText(Path.Combine(services, "OneCLauncher.cs"));
        var linuxLauncher = File.ReadAllText(Path.Combine(services, "OneCLauncher.Linux.Process.cs"));

        // Автоподмена выполняется в обоих лаунчерах (Windows и Linux) внутри FindExecutableWithArchFallback.
        Assert.Contains("PlatformFallbackAdvisor.Describe", winLauncher);
        Assert.Contains("FindNewestInstalledExecutable", winLauncher);
        Assert.Contains("PlatformFallbackAdvisor.Describe", linuxLauncher);
        Assert.Contains("FindNewestInstalledExecutable", linuxLauncher);

        // Модального диалога подтверждения перед запуском установленной платформы нет.
        Assert.DoesNotContain("ConfirmWithButtons", wpf);
        Assert.DoesNotContain("ConfirmWithButtons", linux);

        // Обе оболочки показывают понятное сообщение об ошибке, если запуск всё же не удался.
        Assert.Contains("PlatformFallbackAdvisor.BuildLaunchErrorMessage", wpf);
        Assert.Contains("PlatformFallbackAdvisor.BuildLaunchErrorMessage", linux);
    }

    private static string CreatePlatform(string root, string version, ushort machine, string exeName)
    {
        var binDir = Path.Combine(root, "1cv8", version, "bin");
        Directory.CreateDirectory(binDir);
        WriteFakePe(Path.Combine(binDir, exeName), machine);
        return binDir;
    }

    private static void WriteFakePe(string path, ushort machine)
    {
        var bytes = new byte[0x100];
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        bytes[0x3C] = 0x80;
        bytes[0x80] = (byte)'P';
        bytes[0x81] = (byte)'E';
        bytes[0x84] = (byte)(machine & 0xFF);
        bytes[0x85] = (byte)(machine >> 8);
        File.WriteAllBytes(path, bytes);
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "w1c218_" + Guid.NewGuid().ToString("N"));
        public TempDirectory() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            try { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); } catch { }
        }
    }

    private static string FindSourceDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "Workspace1C", "Services", "PlatformFallbackAdvisor.cs");
            if (File.Exists(candidate))
                return Path.Combine(dir.FullName, "Workspace1C");
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Каталог исходников Workspace1C не найден.");
    }

    private static string FindLanguagesDir()
        => Path.Combine(FindSourceDir(), "Localization", "Languages");
}
