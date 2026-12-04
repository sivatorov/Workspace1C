using System;
using System.IO;
using System.Text.Json;
using Workspace1C.Models;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #198 «Автозапуск приложения после загрузки ОС»: обе опции старта должны быть
/// явными и рабочими на обеих платформах.
/// <list type="bullet">
/// <item>автозапуск при старте ОС (уже был) — проверяется наличие в UI обеих оболочек;</item>
/// <item>«Сворачивать после запуска» (<see cref="AppSettings.MinimizeOnStartup"/>) — новая
/// настройка с сохранением/загрузкой, чекбокс и локализация RU/EN;</item>
/// <item>старт «в трей/свёрнутым» применяется главным окном через общую политику.</item>
/// </list>
/// </summary>
public sealed class Issue198StartupOptionsTests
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

    private static string RuJson() => ReadProjectFile("Workspace1C", "Localization", "Languages", "ru.json");
    private static string EnJson() => ReadProjectFile("Workspace1C", "Localization", "Languages", "en.json");

    // ===================== Настройка: значение по умолчанию и сериализация =====================

    [Fact]
    public void Settings_MinimizeOnStartup_DefaultsToFalse()
    {
        // Новое поле по умолчанию выключено: старые файлы настроек без поля
        // читаются как «не сворачивать».
        Assert.False(new AppSettings().MinimizeOnStartup);
    }

    [Fact]
    public void Settings_MinimizeOnStartup_RoundTripsThroughJson()
    {
        var settings = new AppSettings { AutoStartEnabled = true, MinimizeOnStartup = true };

        var json = JsonSerializer.Serialize(settings);
        Assert.Contains("\"MinimizeOnStartup\":true", json, StringComparison.Ordinal);

        var back = JsonSerializer.Deserialize<AppSettings>(
            json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(back);
        Assert.True(back!.MinimizeOnStartup);
        Assert.True(back.AutoStartEnabled);
    }

    [Fact]
    public void Settings_MinimizeOnStartup_ReadsLegacyFileWithoutField()
    {
        // Файл настроек, записанный до 1.0.1.150, не содержит поля — десериализуется
        // без ошибки и даёт false (миграция «по умолчанию»).
        var legacy = "{\"AutoStartEnabled\":true}";
        var back = JsonSerializer.Deserialize<AppSettings>(
            legacy, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(back);
        Assert.False(back!.MinimizeOnStartup);
        Assert.True(back.AutoStartEnabled);
    }

    // ===================== Локализация обеих опций =====================

    [Fact]
    public void Localization_HasBothStartupOptionKeys_InBothLanguages()
    {
        var keys = new[]
        {
            "Settings.AutoStart",
            "Settings.AutoStartEnable",
            "Settings.AutoStartHint",
            "Settings.MinimizeOnStartupEnable",
            "Settings.MinimizeOnStartupHint"
        };

        var ru = RuJson();
        var en = EnJson();
        foreach (var key in keys)
        {
            Assert.Contains($"\"{key}\":", ru, StringComparison.Ordinal);
            Assert.Contains($"\"{key}\":", en, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Localization_MinimizeOnStartupLabels_AreHumanReadable()
    {
        // Значения не должны совпадать с ключом (иначе UI покажет «голый» ключ).
        var ru = RuJson();
        var en = EnJson();
        Assert.Contains("\"Settings.MinimizeOnStartupEnable\": \"Сворачивать после запуска\"", ru, StringComparison.Ordinal);
        Assert.Contains("\"Settings.MinimizeOnStartupEnable\": \"Minimize after launch\"", en, StringComparison.Ordinal);
    }

    // ===================== UI WPF =====================

    [Fact]
    public void Wpf_Settings_HaveBothStartupCheckBoxes()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.xaml");

        // Автозапуск (уже был) — остаётся в группе «Автозапуск».
        Assert.Contains("x:Name=\"AutoStartCheck\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Settings.AutoStartEnable", xaml, StringComparison.Ordinal);
        Assert.Contains("OnAutoStart_Toggled", xaml, StringComparison.Ordinal);

        // «Сворачивать после запуска» (issue #198).
        Assert.Contains("x:Name=\"MinimizeOnStartupCheck\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Settings.MinimizeOnStartupEnable", xaml, StringComparison.Ordinal);
        Assert.Contains("Settings.MinimizeOnStartupHint", xaml, StringComparison.Ordinal);
        Assert.Contains("OnMinimizeOnStartup_Toggled", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_SettingsCode_AppliesAndSyncsBothOptions()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.xaml.cs");

        Assert.Contains("OnMinimizeOnStartup_Toggled", code, StringComparison.Ordinal);
        Assert.Contains("ApplyMinimizeOnStartup", code, StringComparison.Ordinal);
        // При открытии настроек фактическое состояние автозапуска сверяется с системой.
        Assert.Contains("SyncAutoStartState", code, StringComparison.Ordinal);
    }

    // ===================== UI Avalonia =====================

    [Fact]
    public void Avalonia_Settings_HaveBothStartupCheckBoxes()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        Assert.Contains("Settings.AutoStartEnable", code, StringComparison.Ordinal);
        Assert.Contains("autoStartCheck", code, StringComparison.Ordinal);
        Assert.Contains("Settings.MinimizeOnStartupEnable", code, StringComparison.Ordinal);
        Assert.Contains("minimizeOnStartupCheck", code, StringComparison.Ordinal);
        Assert.Contains("ApplyMinimizeOnStartup", code, StringComparison.Ordinal);
        Assert.Contains("SyncAutoStartState", code, StringComparison.Ordinal);
    }

    // ===================== ViewModel (обе платформы) =====================

    [Fact]
    public void ViewModels_ExposeBothStartupOptions()
    {
        var wpf = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.AutoStart.cs");
        var linux = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.Avalonia.AutoStart.cs");

        foreach (var code in new[] { wpf, linux })
        {
            Assert.Contains("MinimizeOnStartup", code, StringComparison.Ordinal);
            Assert.Contains("ApplyMinimizeOnStartup", code, StringComparison.Ordinal);
            Assert.Contains("SyncAutoStartState", code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ViewModel_LoadsAndSaves_MinimizeOnStartup()
    {
        // Загрузка при старте (MainViewModel.cs) и сохранение (MainViewModel.Launch.cs).
        var load = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.cs");
        var save = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.Launch.cs");

        Assert.Contains("_minimizeOnStartup = settings.MinimizeOnStartup", load, StringComparison.Ordinal);
        Assert.Contains("s.MinimizeOnStartup = _minimizeOnStartup", save, StringComparison.Ordinal);
    }

    // ===================== Применение при старте (обе оболочки) =====================

    [Fact]
    public void Wpf_MainWindow_AppliesStartupMinimize()
    {
        var tray = ReadProjectFile("Workspace1C", "Views", "MainWindow.Tray.cs");
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");

        Assert.Contains("ApplyStartupMinimize", tray, StringComparison.Ordinal);
        Assert.Contains("StartupMinimizePolicy.Decide", tray, StringComparison.Ordinal);
        // Вызов привязан к Loaded — после инициализации трея и блокировки.
        Assert.Contains("ApplyStartupMinimize()", window, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_MainWindow_AppliesStartupMinimize()
    {
        var tray = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Tray.cs");
        var events = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Events.cs");

        Assert.Contains("ApplyStartupMinimize", tray, StringComparison.Ordinal);
        Assert.Contains("StartupMinimizePolicy.Decide", tray, StringComparison.Ordinal);
        // Вызов — после SetupTray и восстановления блокировки.
        Assert.Contains("ApplyStartupMinimize()", events, StringComparison.Ordinal);
    }

    // ===================== Чистый построитель опций (issue #198) =====================

    [Fact]
    public void StartupOptionsMenu_BuildsBothOptionsWithState()
    {
        // Обе опции идут в фиксированном порядке; галочки берутся из переданного состояния.
        var items = Workspace1C.Services.StartupOptionsMenu.Build(
            autoStartChecked: true, minimizeOnStartupChecked: false, t: key => key);

        Assert.Equal(2, items.Count);
        Assert.Equal(Workspace1C.Services.StartupOptionsMenu.AutoStartId, items[0].Id);
        Assert.Equal("Settings.AutoStartEnable", items[0].Text);
        Assert.True(items[0].IsChecked);
        Assert.Equal(Workspace1C.Services.StartupOptionsMenu.MinimizeOnStartupId, items[1].Id);
        Assert.Equal("Settings.MinimizeOnStartupEnable", items[1].Text);
        Assert.False(items[1].IsChecked);
    }

    [Fact]
    public void StartupOptionsMenu_BuildReflectsUncheckedState()
    {
        var items = Workspace1C.Services.StartupOptionsMenu.Build(
            autoStartChecked: false, minimizeOnStartupChecked: true, t: key => key);

        Assert.False(items[0].IsChecked);
        Assert.True(items[1].IsChecked);
    }

    // ===================== Опции доступны из меню самой программы =====================

    [Fact]
    public void Wpf_UtilitiesMenu_ShowsBothStartupOptions()
    {
        // Issue #198: опции выведены в меню «Утилиты» главного окна (WPF), а не только
        // в окно «Настройки». Переключение применяется сразу (ApplyAutoStart/
        // ApplyMinimizeOnStartup), галочка автозапуска синхронизируется с системой.
        var menu = ReadProjectFile("Workspace1C", "Views", "MainWindow.UtilitiesMenu.cs");

        Assert.Contains("AppendStartupOptionsItems", menu, StringComparison.Ordinal);
        Assert.Contains("StartupOptionsMenu.Build", menu, StringComparison.Ordinal);
        Assert.Contains("SyncAutoStartState", menu, StringComparison.Ordinal);
        Assert.Contains("ApplyAutoStart", menu, StringComparison.Ordinal);
        Assert.Contains("ApplyMinimizeOnStartup", menu, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_UtilitiesMenu_ShowsBothStartupOptions()
    {
        // Issue #198: то же меню «Утилиты» в Avalonia-версии.
        var menu = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Tree.cs");

        Assert.Contains("AppendStartupOptionsItems", menu, StringComparison.Ordinal);
        Assert.Contains("StartupOptionsMenu.Build", menu, StringComparison.Ordinal);
        Assert.Contains("SyncAutoStartState", menu, StringComparison.Ordinal);
        Assert.Contains("ApplyAutoStart", menu, StringComparison.Ordinal);
        Assert.Contains("ApplyMinimizeOnStartup", menu, StringComparison.Ordinal);
        // Галочки обновляются при каждом открытии меню (меню строится один раз).
        Assert.Contains("RefreshStartupOptionsItems", menu, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_TrayMenu_ShowsBothStartupOptions()
    {
        var tray = ReadProjectFile("Workspace1C", "Views", "MainWindow.Tray.cs");

        Assert.Contains("TrayItemKind.AutoStart", tray, StringComparison.Ordinal);
        Assert.Contains("TrayItemKind.MinimizeOnStartup", tray, StringComparison.Ordinal);
        Assert.Contains("CreateStartupToggleItem", tray, StringComparison.Ordinal);
        Assert.Contains("ApplyAutoStart", tray, StringComparison.Ordinal);
        Assert.Contains("ApplyMinimizeOnStartup", tray, StringComparison.Ordinal);
        Assert.Contains("SyncAutoStartState", tray, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_TrayMenu_ShowsBothStartupOptions()
    {
        var tray = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Tray.cs");

        Assert.Contains("TrayItemKind.AutoStart", tray, StringComparison.Ordinal);
        Assert.Contains("TrayItemKind.MinimizeOnStartup", tray, StringComparison.Ordinal);
        Assert.Contains("ApplyAutoStart", tray, StringComparison.Ordinal);
        Assert.Contains("ApplyMinimizeOnStartup", tray, StringComparison.Ordinal);
        Assert.Contains("SyncAutoStartState", tray, StringComparison.Ordinal);
    }

    [Fact]
    public void TrayMenuBuilder_IncludesBothStartupOptions()
    {
        // Чистый построитель трея отдаёт обе стартовые опции — обе платформы
        // получают их из одного источника.
        var items = new Workspace1C.Services.TrayMenuBuilder(k => k).Build(layout: null);

        Assert.Contains(items, i => i.Kind == Workspace1C.Services.TrayItemKind.AutoStart);
        Assert.Contains(items, i => i.Kind == Workspace1C.Services.TrayItemKind.MinimizeOnStartup);
    }
}
