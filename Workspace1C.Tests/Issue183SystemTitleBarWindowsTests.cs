using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Workspace1C.Models;
using Workspace1C.Themes;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #183 «Системный заголовок окна»: в Linux есть галочка «Системный заголовок
/// окна», на Windows она не применялась (WPF всегда рисовал собственную безрамковую
/// шапку). Исправление: настройка действует и на Windows — включена — стандартная
/// системная рамка, выключена — собственная тематизируемая полоса заголовка с
/// кнопками «свернуть/развернуть/закрыть».
/// <para>
/// Тесты проверяют: чтение/запись настройки (включая признак явного выбора), выбор
/// оформления окна при true/false, платформенный дефолт (с 1.0.1.146 и на Windows,
/// и на Linux — собственная шапка, issues #194/#195), инварианты метрик и
/// source-гварды WPF-реализации.
/// UI-дерево не поднимается — в стиле <c>Issue179WindowTitleBarTests</c>.
/// </para>
/// </summary>
public sealed class Issue183SystemTitleBarWindowsTests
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

    // ===================== Настройка: чтение/запись =====================

    [Fact]
    public void Settings_ExplicitChoiceIsPersisted()
    {
        var settings = new AppSettings();
        Assert.False(settings.SystemTitleBarConfigured);
        Assert.False(settings.UseSystemTitleBar);

        // Пользователь снял галочку — собственная шапка должна запомниться как
        // осознанный выбор, а не «значение по умолчанию».
        SystemTitleBarPolicy.Configure(settings, useSystemTitleBar: false);
        Assert.False(settings.UseSystemTitleBar);
        Assert.True(settings.SystemTitleBarConfigured);

        // Обратное переключение тоже сохраняется.
        SystemTitleBarPolicy.Configure(settings, useSystemTitleBar: true);
        Assert.True(settings.UseSystemTitleBar);
        Assert.True(settings.SystemTitleBarConfigured);
    }

    [Fact]
    public void Settings_SurviveJsonRoundTrip()
    {
        var settings = new AppSettings();
        SystemTitleBarPolicy.Configure(settings, useSystemTitleBar: false);

        var json = JsonSerializer.Serialize(settings);
        var restored = JsonSerializer.Deserialize<AppSettings>(json);

        Assert.NotNull(restored);
        Assert.False(restored!.UseSystemTitleBar);
        Assert.True(restored.SystemTitleBarConfigured);
    }

    // ===================== Дефолт по платформам =====================

    [Fact]
    public void Windows_UnconfiguredDefaultsToCustomTitleBar()
    {
        // С 1.0.1.146 (issues #194 п.3, #195 п.1): старые файлы и новые профили без
        // флага «задано» получают собственную темизируемую шапку и на Windows — так
        // кнопки и скругление совпадают с Linux. Системная рамка — явный выбор.
        Assert.False(SystemTitleBarPolicy.ResolveEffective(
            storedUseSystemTitleBar: false, explicitlyConfigured: false, isWindows: true));
        Assert.False(SystemTitleBarPolicy.WindowsDefault);
    }

    [Fact]
    public void Windows_ExplicitValueWins()
    {
        Assert.False(SystemTitleBarPolicy.ResolveEffective(
            storedUseSystemTitleBar: false, explicitlyConfigured: true, isWindows: true));
        Assert.True(SystemTitleBarPolicy.ResolveEffective(
            storedUseSystemTitleBar: true, explicitlyConfigured: true, isWindows: true));
    }

    [Fact]
    public void Linux_DefaultAndExplicitValuesAreUnchanged()
    {
        // Linux/Avalonia-путь не должен измениться: по умолчанию собственная шапка,
        // сохранённое значение применяется как есть.
        Assert.False(SystemTitleBarPolicy.LinuxDefault);
        Assert.False(SystemTitleBarPolicy.ResolveEffective(
            storedUseSystemTitleBar: false, explicitlyConfigured: false, isWindows: false));
        Assert.True(SystemTitleBarPolicy.ResolveEffective(
            storedUseSystemTitleBar: true, explicitlyConfigured: false, isWindows: false));
    }

    [Fact]
    public void NullSettingsFallBackToPlatformDefault()
    {
        // С 1.0.1.146 дефолт обеих платформ — собственная шапка (false).
        Assert.False(SystemTitleBarPolicy.ResolveEffective(settings: null, isWindows: true));
        Assert.False(SystemTitleBarPolicy.ResolveEffective(settings: null, isWindows: false));
    }

    [Fact]
    public void SettingsObjectResolvesEffectiveValue()
    {
        var settings = new AppSettings();
        Assert.False(SystemTitleBarPolicy.ResolveEffective(settings, isWindows: true));

        SystemTitleBarPolicy.Configure(settings, useSystemTitleBar: true);
        Assert.True(SystemTitleBarPolicy.ResolveEffective(settings, isWindows: true));
    }

    // ===================== Выбор стиля окна =====================

    [Fact]
    public void Plan_SystemTitleBar_HidesCustomChrome()
    {
        var plan = SystemTitleBarPolicy.CreatePlan(useSystemTitleBar: true);

        Assert.True(plan.UseSystemTitleBar);
        Assert.False(plan.ShowCustomTitleBar);
        Assert.False(plan.AttachWindowChrome);
        Assert.Equal(0, plan.CaptionHeight);
    }

    [Fact]
    public void Plan_CustomTitleBar_UsesMetricsCaption()
    {
        var plan = SystemTitleBarPolicy.CreatePlan(useSystemTitleBar: false);

        Assert.False(plan.UseSystemTitleBar);
        Assert.True(plan.ShowCustomTitleBar);
        Assert.True(plan.AttachWindowChrome);
        Assert.Equal(WindowChromeMetrics.ChildTitleBarHeight, plan.CaptionHeight);
    }

    // ===================== Инварианты метрик =====================

    [Fact]
    public void Metrics_RemainConsistentForCustomTitleBar()
    {
        Assert.True(WindowChromeMetrics.ChildTitleBarHeight > 0);
        // Issue #179/1.0.1.133: кнопка ниже полосы, поэтому не обрезается.
        Assert.True(WindowChromeMetrics.WindowButtonHeight <= WindowChromeMetrics.ChildTitleBarHeight);
        Assert.True(WindowChromeMetrics.WindowButtonHeight <= WindowChromeMetrics.MainTitleBarHeight);
        Assert.True(WindowChromeMetrics.WindowButtonCircleDiameter <= WindowChromeMetrics.WindowButtonHeight);
        Assert.True(WindowChromeMetrics.WindowButtonCircleDiameter <= WindowChromeMetrics.WindowButtonWidth);
        Assert.True(WindowChromeMetrics.WindowButtonRightInset > 0);
        Assert.True(WindowChromeMetrics.CompactChildTitleBarHeight < WindowChromeMetrics.ChildTitleBarHeight);
    }

    // ===================== Source-гварды WPF =====================

    [Fact]
    public void WpfMainWindow_AppliesSettingBeforeShow()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");

        // Режим выбирается в конструкторе (до SourceInitialized/Show) по настройке.
        Assert.Contains("ApplySystemTitleBarMode()", code, StringComparison.Ordinal);
        Assert.Contains("SystemTitleBarPolicy.CreatePlan(_viewModel.UseSystemTitleBar)", code, StringComparison.Ordinal);
        // Системная рамка: WindowChrome снимается, собственная шапка скрывается.
        Assert.Contains("System.Windows.Shell.WindowChrome.SetWindowChrome(this, null)", code, StringComparison.Ordinal);
        Assert.Contains("TitleBarBorder.Visibility = Visibility.Collapsed", code, StringComparison.Ordinal);
        // При системной рамке оверлей-рамка не подключается.
        Assert.Contains("if (!_usesSystemTitleBar)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfMainWindow_HasNamedTitleBarSeparator()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");
        Assert.Contains("x:Name=\"TitleBarSeparator\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfChildWindows_UseSharedHelperMode()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Общий режим для дочерних окон: при системной рамке chrome не навешивается.
        Assert.Contains("public static bool UseSystemTitleBar", code, StringComparison.Ordinal);
        Assert.Contains("ConfigureSystemTitleBar", code, StringComparison.Ordinal);
        Assert.Contains("if (UseSystemTitleBar)", code, StringComparison.Ordinal);
        Assert.Contains("HookMinTrackAndMaximize(window);", code, StringComparison.Ordinal);
    }

    // ===================== Issue #179: цвета системного заголовка =====================

    [Fact]
    public void SystemFrame_DarkThemeUsesDarkCaption_LightThemeUsesLightCaption()
    {
        var scheme = new Models.ColorScheme();

        var darkCaption = WindowCaptionTheme.ResolveCaptionColor(
            darkTheme: true, systemFrameEnabled: true, scheme);
        var lightCaption = WindowCaptionTheme.ResolveCaptionColor(
            darkTheme: false, systemFrameEnabled: true, scheme);

        Assert.True(darkCaption.IsDark);
        Assert.False(lightCaption.IsDark);
        Assert.True(WindowCaptionTheme.ShouldUseDarkCaption(true, systemFrameEnabled: true));
        Assert.False(WindowCaptionTheme.ShouldUseDarkCaption(false, systemFrameEnabled: true));
    }

    [Fact]
    public void CustomTitleBar_DoesNotOverrideSystemCaption()
    {
        var scheme = new Models.ColorScheme();

        // Собственная безрамковая шапка: системного заголовка нет — атрибуты не трогаем.
        Assert.False(WindowCaptionTheme.ShouldUseDarkCaption(true, systemFrameEnabled: false));
        Assert.False(WindowCaptionTheme.ShouldApplyCaptionAttributes(systemFrameEnabled: false));
        Assert.Equal(WindowCaptionColor.NoOverride,
            WindowCaptionTheme.ResolveCaptionColor(true, systemFrameEnabled: false, scheme));
    }

    [Fact]
    public void RepeatedCaptionApplication_IsStable()
    {
        var scheme = new Models.ColorScheme();

        // Повторное применение (StateChanged/Activated/смена темы) не меняет решение
        // и не должно ломать окно: политика чистая и детерминированная.
        var first = WindowCaptionTheme.ResolveCaptionColor(true, true, scheme);
        var second = WindowCaptionTheme.ResolveCaptionColor(true, true, scheme);
        Assert.Equal(first, second);
        Assert.Equal(first.ToColorRef(), second.ToColorRef());
        Assert.Equal(WindowCaptionTheme.ResolveAttributeValue(true, true),
            WindowCaptionTheme.ResolveAttributeValue(true, true));
    }

    [Fact]
    public void WpfHelper_ReappliesCaptionAfterWindowStateAndActivation()
    {
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // После смены состояния и активации главное окно переустанавливает атрибуты.
        Assert.Contains("WindowChromeHelper.ApplySystemCaptionTheme(this)",
            main, StringComparison.Ordinal);
        // Дочерние окна — через общий OnWindowLoaded и обход Application.Current.Windows.
        Assert.Contains("ApplySystemCaptionTheme(window)", helper, StringComparison.Ordinal);
        Assert.Contains("Application.Current.Windows", helper, StringComparison.Ordinal);
        // Переустановка по сообщениям DWM живёт в помощнике.
        Assert.Contains("WmThemeChanged", helper, StringComparison.Ordinal);
        Assert.Contains("WmDwmCompositionChanged", helper, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfStartup_ConfiguresChildWindowsBeforeMainWindow()
    {
        var code = ReadProjectFile("Workspace1C", "App.xaml.cs");
        Assert.Contains("WindowChromeHelper.ConfigureSystemTitleBar(", code, StringComparison.Ordinal);
        Assert.Contains("SystemTitleBarPolicy.ResolveEffective(startupSettings, isWindows: true)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfViewModel_PersistsAndResolvesSetting()
    {
        var vmCode = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.SystemTitleBar.cs");
        Assert.Contains("SystemTitleBarPolicy.ResolveEffective", vmCode, StringComparison.Ordinal);
        Assert.Contains("_systemTitleBarConfigured = true", vmCode, StringComparison.Ordinal);

        var saveCode = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.Launch.cs");
        Assert.Contains("s.UseSystemTitleBar = _useSystemTitleBar", saveCode, StringComparison.Ordinal);
        Assert.Contains("s.SystemTitleBarConfigured = _systemTitleBarConfigured", saveCode, StringComparison.Ordinal);

        var loadCode = ReadProjectFile("Workspace1C", "ViewModels", "MainViewModel.cs");
        Assert.Contains("_useSystemTitleBar = settings.UseSystemTitleBar", loadCode, StringComparison.Ordinal);
        Assert.Contains("_systemTitleBarConfigured = settings.SystemTitleBarConfigured", loadCode, StringComparison.Ordinal);
    }

    // ===================== Настройки и локализация =====================

    [Fact]
    public void SettingsWindow_ShowsCheckboxOnWindows()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.xaml");
        Assert.Contains("x:Name=\"SystemTitleBarCheck\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Settings.SystemTitleBar", xaml, StringComparison.Ordinal);

        var display = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Display.cs");
        Assert.Contains("SystemTitleBarCheck.IsChecked = _viewModel.UseSystemTitleBar", display, StringComparison.Ordinal);

        var save = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.xaml.cs");
        Assert.Contains("_viewModel.UseSystemTitleBar = SystemTitleBarCheck?.IsChecked == true", save, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ru.json", "Системный заголовок окна")]
    [InlineData("en.json", "System window title bar")]
    public void Localization_HasSystemTitleBarKeys(string file, string expectedLabel)
    {
        var json = ReadProjectFile("Workspace1C", "Localization", "Languages", file);
        Assert.Contains("\"Settings.SystemTitleBar\"", json, StringComparison.Ordinal);
        Assert.Contains(expectedLabel, json, StringComparison.Ordinal);
        Assert.Contains("\"Settings.SystemTitleBarHint\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsComment_NoLongerClaimsWindowsIgnoresSetting()
    {
        // В модели больше не должно быть утверждения, что на Windows признак
        // не применяется — именно это и было дефектом issue #183.
        var code = ReadProjectFile("Workspace1C", "Models", "AppSettings.cs");
        Assert.DoesNotContain("WPF-версия всегда использует системный заголовок", code, StringComparison.Ordinal);
        Assert.Contains("SystemTitleBarConfigured", code, StringComparison.Ordinal);
    }
}
