using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #198 (п.1): три настройки — «Автозапуск при старте ОС», «Сворачивать после запуска»
/// и каталог копий экрана — перенесены из раздела «Базы → Обслуживание» в
/// «Настройки → Поведение и язык».
/// <list type="bullet">
/// <item>настройки присутствуют в целевой под-вкладке «Поведение и язык» (WPF и Avalonia);</item>
/// <item>перенесены БЕЗ рамки группы (нет <c>GroupBox Header="Settings.AutoStart"</c>);</item>
/// <item>галочки — в стиле целевой группы (<c>SettingsToggle</c>/<c>SettingsSwitch</c>),
/// длинные подсказки — в кружок «?» (<c>HelpLink</c>);</item>
/// <item>не обёрнуты в собственный вертикальный скролл (влезают во вкладку без скролла);</item>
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

    // ============================ WPF: присутствие в целевой вкладке ============================

    [Fact]
    public void Wpf_BehaviorTab_HasAllThreeRelocatedSettings()
    {
        var behavior = BehaviorSection(WpfXaml());

        Assert.Contains("x:Name=\"AutoStartCheck\"", behavior, StringComparison.Ordinal);
        Assert.Contains("Settings.AutoStartEnable", behavior, StringComparison.Ordinal);
        Assert.Contains("OnAutoStart_Toggled", behavior, StringComparison.Ordinal);

        Assert.Contains("x:Name=\"MinimizeOnStartupCheck\"", behavior, StringComparison.Ordinal);
        Assert.Contains("Settings.MinimizeOnStartupEnable", behavior, StringComparison.Ordinal);
        Assert.Contains("OnMinimizeOnStartup_Toggled", behavior, StringComparison.Ordinal);

        Assert.Contains("x:Name=\"ScreenshotDirectoryBox\"", behavior, StringComparison.Ordinal);
        Assert.Contains("Settings.Screenshot.DirectoryLabel", behavior, StringComparison.Ordinal);
        Assert.Contains("OnScreenshotBrowse_Click", behavior, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_BehaviorTab_UsesToggleStyleAndHelpCircle()
    {
        var behavior = BehaviorSection(WpfXaml());

        // Галочки — в стиле целевой группы (SettingsToggle), как AllowMultipleInstancesCheck.
        Assert.Contains("Style=\"{DynamicResource SettingsToggle}\" x:Name=\"AutoStartCheck\"", behavior, StringComparison.Ordinal);
        Assert.Contains("Style=\"{DynamicResource SettingsToggle}\" x:Name=\"MinimizeOnStartupCheck\"", behavior, StringComparison.Ordinal);

        // Длинные подсказки вынесены в кружок «?» (controls:HelpLink).
        Assert.Contains("controls:HelpLink", behavior, StringComparison.Ordinal);
        Assert.Contains("HelpText=\"{loc:Loc Settings.AutoStartHint}\"", behavior, StringComparison.Ordinal);
        Assert.Contains("HelpText=\"{loc:Loc Settings.MinimizeOnStartupHint}\"", behavior, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_BehaviorTab_HasNoOwnScrollViewerForRelocatedSettings()
    {
        var behavior = BehaviorSection(WpfXaml());

        // Настройки добавлены прямо в общий StackPanel под-вкладки (один ScrollViewer — сама
        // вкладка). Собственного скролла вокруг перенесённых настроек нет → влезают без скролла.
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

        // Все три контрола присутствуют в разметке ровно по одному разу.
        Assert.Equal(1, xaml.Split("x:Name=\"AutoStartCheck\"").Length - 1);
        Assert.Equal(1, xaml.Split("x:Name=\"MinimizeOnStartupCheck\"").Length - 1);
        Assert.Equal(1, xaml.Split("x:Name=\"ScreenshotDirectoryBox\"").Length - 1);
    }

    // ============================ Avalonia: присутствие в целевой вкладке ============================

    [Fact]
    public void Avalonia_BehaviorPanel_HasAllThreeRelocatedSettings()
    {
        var code = AvaloniaCode();

        // Все три контрола строятся в панели поведения (settingsBehavior), а не в обслуживании.
        Assert.Contains("settingsBehavior.Children.Add(autoStartCheck);", code, StringComparison.Ordinal);
        Assert.Contains("settingsBehavior.Children.Add(minimizeOnStartupCheck);", code, StringComparison.Ordinal);
        Assert.Contains("settingsBehavior.Children.Add(screenshotDirRow);", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_BehaviorPanel_UsesToggleStyleAndHelpCircle()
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

    [Fact]
    public void Avalonia_RelocatedSettings_AreNotWrappedInOwnScrollViewer()
    {
        var code = AvaloniaCode();

        // Перенесённые контролы добавляются прямо в settingsBehavior (общий StackPanel
        // под-вкладки), без собственного ScrollViewer вокруг них.
        var behaviorAdds = new[]
        {
            "settingsBehavior.Children.Add(autoStartCheck);",
            "settingsBehavior.Children.Add(minimizeOnStartupCheck);",
            "settingsBehavior.Children.Add(screenshotDirRow);"
        };
        Assert.All(behaviorAdds, add => Assert.Contains(add, code, StringComparison.Ordinal));
    }
}
