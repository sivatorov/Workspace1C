using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #198: настройки «Поведение и язык» перенесены из раздела «Базы → Обслуживание»
/// в «Настройки → Поведение и язык» (п.1), а сама под-вкладка «Поведение и язык» разбита
/// на две вложенные под-вкладки ниже настройки «Язык» (п.4) — чтобы убрать вертикальный скролл.
/// <list type="bullet">
/// <item>«Язык» стоит НАД вкладками;</item>
/// <item>вкладка 1 «Поведение приложения» (ключ <c>Settings.General.Behavior</c>): обновления,
/// интервал, тема по ОС, уведомления, догон задач, действие после запуска, раскладка окна,
/// компактный режим, каталог копий экрана;</item>
/// <item>вкладка 2 «Запуск и трей» (ключ <c>Settings.General.Subtab.Startup</c>): несколько
/// экземпляров, значок в области уведомлений, сворачивание в трей, Esc в трей, автозапуск
/// при старте ОС, сворачивание после запуска;</item>
/// <item>перенесены БЕЗ рамки группы; галочки — в стиле целевой группы
/// (<c>SettingsToggle</c>/<c>SettingsSwitch</c>), длинные подсказки — в кружок «?»
/// (<c>HelpLink</c>);</item>
/// <item>в старом разделе «Обслуживание» настроек больше нет (без дублирования).</item>
/// </list>
/// </summary>
public sealed class Issue198SettingsRelocationTests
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

    private static string WpfXaml() => ReadProjectFile("Workspace1C", "Views", "SettingsWindow.xaml");
    private static string AvaloniaCode() => ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

    /// <summary>Подстрока под-вкладки «Поведение и язык» в разметке WPF (от её комментария
    /// до комментария следующей под-вкладки «Функциональность»).</summary>
    private static string BehaviorSection(string xaml)
    {
        var start = xaml.IndexOf("Под-вкладка «Поведение и язык»", StringComparison.Ordinal);
        var end = xaml.IndexOf("Под-вкладка «Функциональность»", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "Не найдена под-вкладка «Поведение и язык» в SettingsWindow.xaml.");
        return xaml.Substring(start, end - start);
    }

    /// <summary>Вкладка 1 «Поведение приложения» (между её комментарием и комментарием вкладки 2).</summary>
    private static string BehaviorAppTab(string behavior)
    {
        var start = behavior.IndexOf("Вкладка 1 «Поведение приложения»", StringComparison.Ordinal);
        var end = behavior.IndexOf("Вкладка 2 «Запуск и трей»", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "Не найдена вкладка 1 «Поведение приложения» в SettingsWindow.xaml.");
        return behavior.Substring(start, end - start);
    }

    /// <summary>Вкладка 2 «Запуск и трей» (от её комментария до конца под-вкладки).</summary>
    private static string StartupTab(string behavior)
    {
        var start = behavior.IndexOf("Вкладка 2 «Запуск и трей»", StringComparison.Ordinal);
        Assert.True(start >= 0, "Не найдена вкладка 2 «Запуск и трей» в SettingsWindow.xaml.");
        return behavior.Substring(start);
    }

    // ============================ WPF: структура вкладок ============================

    [Fact]
    public void Wpf_BehaviorTab_LanguageIsAboveTwoSubTabs()
    {
        var behavior = BehaviorSection(WpfXaml());

        // «Язык» — над вкладками: его рамка встречается раньше вложенного TabControl.
        var language = behavior.IndexOf("Settings.Language", StringComparison.Ordinal);
        var tabs = behavior.IndexOf("x:Name=\"BehaviorSubTabs\"", StringComparison.Ordinal);
        Assert.True(language >= 0, "В под-вкладке «Поведение и язык» не найдена настройка «Язык».");
        Assert.True(tabs >= 0, "В под-вкладке «Поведение и язык» не найден вложенный TabControl.");
        Assert.True(language < tabs, "Настройка «Язык» должна стоять ВЫШЕ двух под-вкладок.");
    }

    [Fact]
    public void Wpf_BehaviorTab_HasTwoSubTabsWithExpectedHeaders()
    {
        var behavior = BehaviorSection(WpfXaml());

        // Вкладка 1 — существующий ключ Settings.General.Behavior.
        Assert.Contains("x:Name=\"BehaviorSubTabs\"", behavior, StringComparison.Ordinal);
        Assert.Contains("Text=\"{loc:Loc Settings.General.Behavior}\"", behavior, StringComparison.Ordinal);
        // Вкладка 2 — новый ключ Settings.General.Subtab.Startup.
        Assert.Contains("Text=\"{loc:Loc Settings.General.Subtab.Startup}\"", behavior, StringComparison.Ordinal);
    }

    // ============================ WPF: состав вкладок ============================

    [Fact]
    public void Wpf_StartupTab_HasSixStartupAndTraySettings()
    {
        var startup = StartupTab(BehaviorSection(WpfXaml()));

        // Шесть настроек «запуск/трей» — во второй вкладке.
        Assert.Contains("x:Name=\"AllowMultipleInstancesCheck\"", startup, StringComparison.Ordinal);
        Assert.Contains("Settings.General.AllowMultipleInstances", startup, StringComparison.Ordinal);

        Assert.Contains("x:Name=\"ShowTrayIconCheck\"", startup, StringComparison.Ordinal);
        Assert.Contains("Settings.General.ShowTrayIcon", startup, StringComparison.Ordinal);

        Assert.Contains("x:Name=\"CloseToTrayCheck\"", startup, StringComparison.Ordinal);
        Assert.Contains("Settings.General.CloseToTray", startup, StringComparison.Ordinal);

        Assert.Contains("x:Name=\"EscapeToTrayCheck\"", startup, StringComparison.Ordinal);
        Assert.Contains("Settings.General.EscapeToTray", startup, StringComparison.Ordinal);

        Assert.Contains("x:Name=\"AutoStartCheck\"", startup, StringComparison.Ordinal);
        Assert.Contains("Settings.AutoStartEnable", startup, StringComparison.Ordinal);
        Assert.Contains("OnAutoStart_Toggled", startup, StringComparison.Ordinal);

        Assert.Contains("x:Name=\"MinimizeOnStartupCheck\"", startup, StringComparison.Ordinal);
        Assert.Contains("Settings.MinimizeOnStartupEnable", startup, StringComparison.Ordinal);
        Assert.Contains("OnMinimizeOnStartup_Toggled", startup, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_BehaviorAppTab_HasNonStartupSettings()
    {
        var app = BehaviorAppTab(BehaviorSection(WpfXaml()));

        // Обновления/интервал/тема/уведомления/догон/после запуска/раскладка/компакт/копии экрана —
        // в первой вкладке.
        Assert.Contains("x:Name=\"UpdateModeComboBox\"", app, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"UpdateIntervalValueBox\"", app, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"UpdateIntervalUnitCombo\"", app, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ThemeFollowsOsCheck\"", app, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ShowSystemNotificationsCheck\"", app, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"CatchUpMissedTasksCheck\"", app, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AfterLaunchActionCombo\"", app, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"RememberWindowLayoutCheck\"", app, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"CompactModeCheck\"", app, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ScreenshotDirectoryBox\"", app, StringComparison.Ordinal);
        Assert.Contains("Settings.Screenshot.DirectoryLabel", app, StringComparison.Ordinal);
        Assert.Contains("OnScreenshotBrowse_Click", app, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_StartupTab_DoesNotContainNonStartupSettings()
    {
        var startup = StartupTab(BehaviorSection(WpfXaml()));

        // Настройки первой вкладки не задваиваются во второй.
        Assert.DoesNotContain("x:Name=\"UpdateModeComboBox\"", startup, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"ThemeFollowsOsCheck\"", startup, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"CompactModeCheck\"", startup, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"ScreenshotDirectoryBox\"", startup, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_StartupTab_UsesToggleStyleAndHelpCircle()
    {
        var startup = StartupTab(BehaviorSection(WpfXaml()));

        // Галочки — в стиле целевой группы (SettingsToggle), как AllowMultipleInstancesCheck.
        Assert.Contains("Style=\"{DynamicResource SettingsToggle}\" x:Name=\"AllowMultipleInstancesCheck\"", startup, StringComparison.Ordinal);
        Assert.Contains("Style=\"{DynamicResource SettingsToggle}\" x:Name=\"AutoStartCheck\"", startup, StringComparison.Ordinal);
        Assert.Contains("Style=\"{DynamicResource SettingsToggle}\" x:Name=\"MinimizeOnStartupCheck\"", startup, StringComparison.Ordinal);

        // Длинные подсказки вынесены в кружок «?» (controls:HelpLink).
        Assert.Contains("controls:HelpLink", startup, StringComparison.Ordinal);
        Assert.Contains("HelpText=\"{loc:Loc Settings.AutoStartHint}\"", startup, StringComparison.Ordinal);
        Assert.Contains("HelpText=\"{loc:Loc Settings.MinimizeOnStartupHint}\"", startup, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_BehaviorTab_HasNoExtraScrollViewer()
    {
        var behavior = BehaviorSection(WpfXaml());

        // Вся под-вкладка «Поведение и язык» держит ОДИН общий ScrollViewer (Auto); вложенные
        // вкладки его не добавляют, а содержимое помещается без вертикального скролла.
        var scrollViewers = behavior.Split("<ScrollViewer").Length - 1;
        Assert.Equal(1, scrollViewers);
    }

    [Fact]
    public void Wpf_OldMaintenanceGroup_IsRemoved()
    {
        var xaml = WpfXaml();

        // Рамка группы «Автозапуск при старте» и старый раздел «Обслуживание» больше не содержат
        // перенесённые настройки — дублирования нет.
        Assert.DoesNotContain("<GroupBox Header=\"{loc:Loc Settings.AutoStart}\"", xaml, StringComparison.Ordinal);

        // Все перенесённые контролы присутствуют в разметке ровно по одному разу.
        Assert.Equal(1, xaml.Split("x:Name=\"AutoStartCheck\"").Length - 1);
        Assert.Equal(1, xaml.Split("x:Name=\"MinimizeOnStartupCheck\"").Length - 1);
        Assert.Equal(1, xaml.Split("x:Name=\"ScreenshotDirectoryBox\"").Length - 1);
        Assert.Equal(1, xaml.Split("x:Name=\"AllowMultipleInstancesCheck\"").Length - 1);
        Assert.Equal(1, xaml.Split("x:Name=\"ShowTrayIconCheck\"").Length - 1);
    }

    // ============================ Avalonia: структура и состав вкладок ============================

    [Fact]
    public void Avalonia_BehaviorHost_HasLanguageAndTwoSubTabs()
    {
        var code = AvaloniaCode();

        // «Язык» добавляется во внешний контейнер под-вкладки, а не в содержимое вкладок.
        Assert.Contains("settingsBehaviorHost.Children.Add(Controls.GroupBoxPanel.Build(", code, StringComparison.Ordinal);
        Assert.Contains("\"Settings.Language\", langContent", code, StringComparison.Ordinal);

        // Вложенный TabControl с двумя вкладками добавляется во внешний контейнер.
        Assert.Contains("var behaviorTabs = new TabControl", code, StringComparison.Ordinal);
        Assert.Contains("settingsBehaviorHost.Children.Add(behaviorTabs);", code, StringComparison.Ordinal);
        Assert.Contains("SubTab(\"Settings.General.Behavior\", \"Settings.General.Subtab.BehaviorTooltip\", \"IconSettings\", settingsBehavior)", code, StringComparison.Ordinal);
        Assert.Contains("SubTab(\"Settings.General.Subtab.Startup\", \"Settings.General.Subtab.StartupTooltip\", \"IconRocketLaunch\", settingsStartup)", code, StringComparison.Ordinal);

        // Верхняя под-вкладка «Поведение и язык» теперь отдаёт внешний контейнер.
        Assert.Contains("SubTab(\"Settings.General.Subtab.Behavior\", \"Settings.General.Subtab.BehaviorTooltip\", \"IconSettings\", settingsBehaviorHost)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_StartupPanel_HasSixStartupAndTraySettings()
    {
        var code = AvaloniaCode();

        // Шесть настроек «запуск/трей» — во второй вкладке (settingsStartup).
        Assert.Contains("settingsStartup.Children.Add(multipleInstancesCheck);", code, StringComparison.Ordinal);
        Assert.Contains("settingsStartup.Children.Add(trayIconCheck);", code, StringComparison.Ordinal);
        Assert.Contains("settingsStartup.Children.Add(closeToTrayCheck);", code, StringComparison.Ordinal);
        Assert.Contains("settingsStartup.Children.Add(escapeToTrayCheck);", code, StringComparison.Ordinal);
        Assert.Contains("settingsStartup.Children.Add(autoStartCheck);", code, StringComparison.Ordinal);
        Assert.Contains("settingsStartup.Children.Add(minimizeOnStartupCheck);", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_BehaviorPanel_HasNonStartupSettings()
    {
        var code = AvaloniaCode();

        // Настройки первой вкладки остаются в settingsBehavior.
        var behaviorAdds = new[]
        {
            "settingsBehavior.Children.Add(updateModeRow);",
            "settingsBehavior.Children.Add(updateIntervalRow);",
            "settingsBehavior.Children.Add(notificationsCheck);",
            "settingsBehavior.Children.Add(catchUpCheck);",
            "settingsBehavior.Children.Add(themeFollowsOsCheck);",
            "settingsBehavior.Children.Add(afterLaunchRow);",
            "settingsBehavior.Children.Add(rememberLayoutCheck);",
            "settingsBehavior.Children.Add(compactToggle);",
            "settingsBehavior.Children.Add(screenshotDirLabel);",
            "settingsBehavior.Children.Add(screenshotDirRow);"
        };
        Assert.All(behaviorAdds, add => Assert.Contains(add, code, StringComparison.Ordinal));
    }

    [Fact]
    public void Avalonia_StartupPanel_UsesToggleStyleAndHelpCircle()
    {
        var code = AvaloniaCode();

        // Галочки — через SettingsSwitch (стиль SettingsToggle), подсказки — в HelpLink.
        Assert.Contains("var autoStartCheck = SettingsSwitch(", code, StringComparison.Ordinal);
        Assert.Contains("helpTextKey: \"Settings.AutoStartHint\"", code, StringComparison.Ordinal);
        Assert.Contains("var minimizeOnStartupCheck = SettingsSwitch(", code, StringComparison.Ordinal);
        Assert.Contains("helpTextKey: \"Settings.MinimizeOnStartupHint\"", code, StringComparison.Ordinal);
        Assert.Contains("Settings.Screenshot.DirectoryLabel", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_OldMaintenanceGroup_IsRemoved()
    {
        var code = AvaloniaCode();

        // Старая группа «Обслуживание» больше не собирает настройки автозапуска/копий экрана.
        Assert.DoesNotContain("autoStartContent", code, StringComparison.Ordinal);
        Assert.DoesNotContain("LocalizationManager.T(\"Settings.AutoStart\")", code, StringComparison.Ordinal);
    }

    // ============================ Локализация RU/EN ============================

    [Fact]
    public void Localization_HasStartupSubtabTitle_AndTooltip()
    {
        var ru = ReadProjectFile("Workspace1C", "Localization", "Languages", "ru.json");
        var en = ReadProjectFile("Workspace1C", "Localization", "Languages", "en.json");

        foreach (var json in new[] { ru, en })
        {
            Assert.Contains("\"Settings.General.Subtab.Startup\":", json, StringComparison.Ordinal);
            Assert.Contains("\"Settings.General.Subtab.StartupTooltip\":", json, StringComparison.Ordinal);
            Assert.Contains("\"Settings.General.Behavior\":", json, StringComparison.Ordinal);
        }

        Assert.Contains("\"Settings.General.Subtab.Startup\": \"Запуск и трей\"", ru, StringComparison.Ordinal);
        Assert.Contains("\"Settings.General.Subtab.Startup\": \"Startup & tray\"", en, StringComparison.Ordinal);
    }
}
