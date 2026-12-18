using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #218: у базы задана платформа «8.3 [x64]», а установлена только 8.5 — запуск падал с
/// общим «Операция завершилась с ошибкой». Теперь определяется причина (запрошенной версии нет),
/// показываются установленные версии и предлагается запуск установленной по явному выбору.
/// </summary>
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
    public void BothShells_UseAdvisorOnLaunchFailure()
    {
        var vm = Path.Combine(FindSourceDir(), "ViewModels");
        var wpf = File.ReadAllText(Path.Combine(vm, "MainViewModel.Launch.cs"));
        var linux = File.ReadAllText(Path.Combine(vm, "LaunchViewModel.Avalonia.cs"));

        Assert.Contains("PlatformFallbackAdvisor.Describe", wpf);
        Assert.Contains("SetPlatformVersionOverride", wpf);
        Assert.Contains("PlatformFallbackAdvisor.Describe", linux);
        Assert.Contains("SetPlatformVersionOverride", linux);
        // Автоматической подмены версии нет: повторный запуск — только после ConfirmWithButtons.
        Assert.Contains("ConfirmWithButtons", wpf);
        Assert.Contains("ConfirmWithButtons", linux);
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
