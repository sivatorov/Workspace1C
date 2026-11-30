using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #186 «Одинаковые кнопки с разным действием (2)»: на панели инструментов
/// раздел «Обслуживание» и кнопка «Настройки приложения» показывали одну и ту же
/// иконку (шестерёнку) в WPF и Avalonia. Проверяется, что стандартная группа
/// «Обслуживание» использует отдельную иконку, она существует в наборах иконок,
/// а кнопка настроек по-прежнему остаётся шестерёнкой.
/// </summary>
public sealed class Issue186ToolbarIconsTests
{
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
    public void MaintenanceIcon_DiffersFromSettingsIcon_OnBothPlatforms()
    {
        var wpfMaintenance = UtilitiesMenuCatalog.GroupWpfIconKind(UtilitiesMenuCatalog.GroupMaintenance);
        var wpfTools = UtilitiesMenuCatalog.GroupWpfIconKind(UtilitiesMenuCatalog.GroupTools);
        var avaloniaMaintenance = UtilitiesMenuCatalog.GroupAvaloniaIconKey(UtilitiesMenuCatalog.GroupMaintenance);
        var avaloniaTools = UtilitiesMenuCatalog.GroupAvaloniaIconKey(UtilitiesMenuCatalog.GroupTools);

        // Кнопка «Настройки приложения» — шестерёнка: Cog в WPF, IconSettings в Avalonia.
        Assert.NotEqual("Cog", wpfMaintenance, StringComparer.Ordinal);
        Assert.NotEqual("IconSettings", avaloniaMaintenance, StringComparer.Ordinal);

        // «Обслуживание» и «Инструменты» — разные разделы с разными иконками.
        Assert.NotEqual(wpfTools, wpfMaintenance, StringComparer.Ordinal);
        Assert.NotEqual(avaloniaTools, avaloniaMaintenance, StringComparer.Ordinal);
    }

    [Fact]
    public void MaintenanceIconKeys_AreNotEmpty_AndStable()
    {
        Assert.Equal("Wrench",
            UtilitiesMenuCatalog.GroupWpfIconKind(UtilitiesMenuCatalog.GroupMaintenance));
        Assert.Equal("IconWrench",
            UtilitiesMenuCatalog.GroupAvaloniaIconKey(UtilitiesMenuCatalog.GroupMaintenance));

        // Пара ключей должна попадать в общий маппинг PackIcon → геометрия, иначе
        // редактор компоновки и меню «Утилиты» покажут разные иконки.
        Assert.Equal("IconWrench",
            UtilitiesMenuCatalog.WpfIconGeometryKey("Wrench"));
    }

    [Fact]
    public void AvaloniaIconSets_ContainMaintenanceIcon()
    {
        // Все наборы иконок Avalonia обязаны содержать IconWrench: иначе при смене
        // набора раздел «Обслуживание» откатится на запасную «папку».
        foreach (var file in new[]
                 {
                     "Icons.axaml",
                     "IconsGlass.axaml",
                     "IconsMacOS.axaml",
                     "IconsMaterial.axaml",
                     "IconsOutline.axaml",
                     "IconsWindowsXp.axaml",
                 })
        {
            var xaml = ReadProjectFile("Workspace1C", "Themes", file);
            Assert.Contains("IconWrench", xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SettingsToolbar_StillUsesGearIcon()
    {
        var wpf = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");
        var avalonia = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");

        // WPF: кнопка OpenSettingsCommand рисует PackIcon Kind="Cog".
        var settingsButton = wpf.IndexOf("OpenSettingsCommand", StringComparison.Ordinal);
        Assert.True(settingsButton >= 0, "В MainWindow.xaml не найдена кнопка настроек.");
        var fragment = wpf.Substring(settingsButton, Math.Min(400, wpf.Length - settingsButton));
        Assert.Contains("Kind=\"Cog\"", fragment, StringComparison.Ordinal);

        // Avalonia: кнопка настроек собирается через TopBarIconButton("IconSettings").
        Assert.Contains("TopBarIconButton(\"IconSettings\"", avalonia, StringComparison.Ordinal);
    }

    [Fact]
    public void Catalog_DoesNotUseSettingsIconForMaintenance()
    {
        var source = ReadProjectFile("Workspace1C", "Services", "UtilitiesMenuCatalog.cs");

        Assert.DoesNotContain("GroupMaintenance => \"Cog\"", source, StringComparison.Ordinal);
        Assert.DoesNotContain("GroupMaintenance => \"IconSettings\"", source, StringComparison.Ordinal);
        Assert.Contains("GroupMaintenance => \"Wrench\"", source, StringComparison.Ordinal);
        Assert.Contains("GroupMaintenance => \"IconWrench\"", source, StringComparison.Ordinal);
    }

    /// <summary>Все стандартные groupId каталога «Утилиты» (включая легаси-группы).</summary>
    private static readonly string[] StandardGroupIds =
    {
        UtilitiesMenuCatalog.GroupUtilities,
        UtilitiesMenuCatalog.GroupServers,
        UtilitiesMenuCatalog.GroupMaintenance,
        UtilitiesMenuCatalog.GroupTools,
        UtilitiesMenuCatalog.GroupMore,
        UtilitiesMenuCatalog.GroupBackups,
        UtilitiesMenuCatalog.GroupSchedule,
        UtilitiesMenuCatalog.GroupDiagnostics,
        UtilitiesMenuCatalog.GroupProcesses,
        UtilitiesMenuCatalog.GroupCompare,
        UtilitiesMenuCatalog.GroupJournals,
        UtilitiesMenuCatalog.GroupBaseLists,
        UtilitiesMenuCatalog.GroupDevelopment,
        UtilitiesMenuCatalog.GroupProServices,
        UtilitiesMenuCatalog.GroupPro,
        UtilitiesMenuCatalog.GroupUpdates,
        UtilitiesMenuCatalog.GroupApp,
        UtilitiesMenuCatalog.GroupHelp,
        UtilitiesMenuCatalog.GroupLockOptions,
        UtilitiesMenuCatalog.GroupInformation,
        UtilitiesMenuCatalog.GroupOperations,
        UtilitiesMenuCatalog.GroupNewItems,
    };

    private static HashSet<string> DictionaryKeys(string file)
    {
        var xaml = ReadProjectFile("Workspace1C", "Themes", file);
        return Regex.Matches(xaml, "x:Key=\"([^\"]+)\"")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    [Fact]
    public void WpfIconSets_ContainMaintenanceIcon()
    {
        // Issue #186: базовый WPF-словарь не содержал IconWrench, поэтому у раздела
        // «Обслуживание» на панели было пустое место (CreateMenuIcon возвращал null).
        // Проверяем ВСЕ WPF-наборы, включая базовый Icons.xaml.
        foreach (var file in new[]
                 {
                     "Icons.xaml",
                     "IconsGlass.xaml",
                     "IconsMacOS.xaml",
                     "IconsMaterial.xaml",
                     "IconsOutline.xaml",
                     "IconsWindowsXp.xaml",
                 })
        {
            // Базовый Icons.xaml хранит ключ без суффикса, сгенерированные наборы —
            // IconWrench.<Набор> (например IconWrench.Glass).
            var keys = DictionaryKeys(file);
            Assert.True(
                keys.Any(k => string.Equals(k, "IconWrench", StringComparison.Ordinal)
                              || k.StartsWith("IconWrench.", StringComparison.Ordinal)),
                $"{file}: нет IconWrench / IconWrench.<Набор>");
        }
    }

    [Theory]
    [InlineData("Icons.xaml")]
    [InlineData("Icons.axaml")]
    public void BaseDictionaries_ContainPackWrench(string file)
    {
        // Пара PackIcon-ключа каталога (Wrench) обязана существовать в обоих базовых
        // словарях: иначе «пара резолвится в ресурс» выполнялась бы только по маппингу.
        Assert.Contains("Pack.Wrench", DictionaryKeys(file));
    }

    [Fact]
    public void StandardGroups_ResolveToExistingKeys_InBothBaseDictionaries()
    {
        var xamlKeys = DictionaryKeys("Icons.xaml");
        var axamlKeys = DictionaryKeys("Icons.axaml");

        foreach (var groupId in StandardGroupIds)
        {
            var avaloniaKey = UtilitiesMenuCatalog.GroupAvaloniaIconKey(groupId);
            var wpfKind = UtilitiesMenuCatalog.GroupWpfIconKind(groupId);
            Assert.False(string.IsNullOrWhiteSpace(avaloniaKey), $"groupId={groupId}: пустой ключ Avalonia");
            Assert.False(string.IsNullOrWhiteSpace(wpfKind), $"groupId={groupId}: пустой ключ WPF");

            var packKey = "Pack." + wpfKind;

            // Ключ геометрии, которым рисуется раздел в обоих словарях.
            Assert.True(xamlKeys.Contains(avaloniaKey), $"Icons.xaml: нет {avaloniaKey} (groupId={groupId})");
            Assert.True(axamlKeys.Contains(avaloniaKey), $"Icons.axaml: нет {avaloniaKey} (groupId={groupId})");

            // Парный PackIcon-ключ каталога — тоже в обоих словарях.
            Assert.True(xamlKeys.Contains(packKey), $"Icons.xaml: нет {packKey} (groupId={groupId})");
            Assert.True(axamlKeys.Contains(packKey), $"Icons.axaml: нет {packKey} (groupId={groupId})");

            // И маппинг каталога согласован: PackIcon Kind → тот же ключ геометрии.
            Assert.Equal(avaloniaKey, UtilitiesMenuCatalog.WpfIconGeometryKey(wpfKind));
        }
    }
}
