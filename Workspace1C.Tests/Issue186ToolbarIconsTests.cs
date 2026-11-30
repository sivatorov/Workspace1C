using System;
using System.IO;
using System.Linq;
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
}
