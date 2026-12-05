using System;
using System.IO;
using System.Linq;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #198 «Автозапуск приложения после загрузки ОС», часть C3: из меню ТРЕЯ убраны
/// лишние пункты «Автозапуск при старте ОС» и «Сворачивать после запуска».
/// <list type="bullet">
/// <item>чистый построитель <see cref="TrayMenuBuilder"/> больше НЕ порождает
/// <see cref="TrayItemKind.AutoStart"/>/<see cref="TrayItemKind.MinimizeOnStartup"/> —
/// меню трея снова: «Открыть программу» → блоки компоновки → «Настройки» → «Выход»;</item>
/// <item>платформенные адаптеры трея (WPF и Avalonia) не обрабатывают эти виды и не вызывают
/// <c>SyncAutoStartState</c> при построении меню (галочка нужна была только для пункта трея);</item>
/// <item>в меню «Утилиты» их тоже нет (было убрано ранее в 1.0.1.153);</item>
/// <item>обе стартовые опции остались только в окне «Настройки» — настройки и их применение
/// сохранены.</item>
/// </list>
/// </summary>
public sealed class Issue198TrayMenuCleanupTests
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

    private static string ReadProjectFile(params string[] parts)
    {
        var relativePath = Path.Combine(parts);
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }

    // ===================== Чистый построитель: структура меню трея =====================

    [Fact]
    public void TrayMenuBuilder_DefaultLayout_HasNoStartupOptions()
    {
        var items = new TrayMenuBuilder(k => k).Build(layout: null);

        Assert.DoesNotContain(items, i => i.Kind == TrayItemKind.AutoStart);
        Assert.DoesNotContain(items, i => i.Kind == TrayItemKind.MinimizeOnStartup);
    }

    [Fact]
    public void TrayMenuBuilder_DefaultLayout_OrderIsOpenBlocksSettingsExit()
    {
        var items = new TrayMenuBuilder(k => k).Build(layout: null);
        var kinds = items.Select(i => i.Kind).ToList();

        // «Открыть программу» → блоки компоновки (Избранные, Недавние, Службы) →
        // разделитель → «Настройки» → разделитель → «Выход» (issue #198, часть C3).
        Assert.Equal(
        [
            TrayItemKind.Open,
            TrayItemKind.Header,
            TrayItemKind.Header,
            TrayItemKind.Submenu,
            TrayItemKind.Separator,
            TrayItemKind.Settings,
            TrayItemKind.Separator,
            TrayItemKind.Exit,
        ], kinds);
    }

    // ===================== Платформенные адаптеры: нет обработки стартовых опций =====================

    [Fact]
    public void Wpf_TrayAdapter_DoesNotHandleStartupOptions()
    {
        var tray = ReadProjectFile("Workspace1C", "Views", "MainWindow.Tray.cs");

        Assert.DoesNotContain("TrayItemKind.AutoStart", tray, StringComparison.Ordinal);
        Assert.DoesNotContain("TrayItemKind.MinimizeOnStartup", tray, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateStartupToggleItem", tray, StringComparison.Ordinal);
        // Синхронизация фактического автозапуска нужна была только для галочки в меню трея.
        Assert.DoesNotContain("SyncAutoStartState", tray, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_TrayAdapter_DoesNotHandleStartupOptions()
    {
        var tray = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Tray.cs");

        Assert.DoesNotContain("TrayItemKind.AutoStart", tray, StringComparison.Ordinal);
        Assert.DoesNotContain("TrayItemKind.MinimizeOnStartup", tray, StringComparison.Ordinal);
        Assert.DoesNotContain("SyncAutoStartState", tray, StringComparison.Ordinal);
    }

    // ===================== Меню «Утилиты»: стартовых опций тоже нет =====================

    [Fact]
    public void UtilitiesMenus_HaveNoStartupOptions()
    {
        var wpf = ReadProjectFile("Workspace1C", "Views", "MainWindow.UtilitiesMenu.cs");
        var avalonia = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Tree.cs");

        foreach (var menu in new[] { wpf, avalonia })
        {
            Assert.DoesNotContain("AppendStartupOptionsItems", menu, StringComparison.Ordinal);
            Assert.DoesNotContain("StartupOptionsMenu.Build", menu, StringComparison.Ordinal);
        }
    }

    // ===================== Окно «Настройки»: стартовые опции сохранены =====================

    [Fact]
    public void SettingsWindow_StillHostsBothStartupOptions()
    {
        var wpf = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.xaml");
        var avalonia = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // WPF: обе галочки и их применение остались в «Настройках» (issue #198, часть C3).
        Assert.Contains("x:Name=\"AutoStartCheck\"", wpf, StringComparison.Ordinal);
        Assert.Contains("OnAutoStart_Toggled", wpf, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"MinimizeOnStartupCheck\"", wpf, StringComparison.Ordinal);
        Assert.Contains("OnMinimizeOnStartup_Toggled", wpf, StringComparison.Ordinal);

        // Avalonia: обе галочки и их применение остались в «Настройках».
        Assert.Contains("autoStartCheck", avalonia, StringComparison.Ordinal);
        Assert.Contains("minimizeOnStartupCheck", avalonia, StringComparison.Ordinal);
        Assert.Contains("ApplyMinimizeOnStartup", avalonia, StringComparison.Ordinal);
    }
}
