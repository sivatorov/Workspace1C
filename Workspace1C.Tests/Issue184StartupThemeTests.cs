using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #184 «Тема приложения при запуске»: при включённом следовании за режимом ОС
/// стартовый вариант темы должен определяться по текущему режиму ОС, а не только
/// реагировать на событие смены темы в уже работающем приложении. При выключенном
/// следовании действует сохранённый выбор; неизвестный/недоступный режим ОС не должен
/// ломать запуск — используется сохранённая тема (fallback).
/// </summary>
public sealed class Issue184StartupThemeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FollowOs_UsesOsThemeRegardlessOfSaved(bool osDark)
    {
        // Следование включено: режим ОС важнее сохранённого варианта (он может быть
        // противоположным — тема в системе менялась при закрытом приложении).
        var saved = !osDark;

        var resolved = StartupThemeResolver.ResolveDarkVariant(
            followOsTheme: true, osDarkMode: osDark, savedDarkVariant: saved);

        Assert.Equal(osDark, resolved);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void ManualSelection_IgnoresOsTheme(bool osDark, bool savedDark)
    {
        // Следование выключено: ручной выбор пользователя не должен перебиваться ОС.
        var resolved = StartupThemeResolver.ResolveDarkVariant(
            followOsTheme: false, osDarkMode: osDark, savedDarkVariant: savedDark);

        Assert.Equal(savedDark, resolved);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FollowOs_UnknownOsTheme_FallsBackToSaved(bool savedDark)
    {
        // Режим ОС определить не удалось (Linux-заглушка/недоступный реестр) —
        // используется сохранённая тема, ручной выбор не теряется.
        var resolved = StartupThemeResolver.ResolveDarkVariant(
            followOsTheme: true, osDarkMode: null, savedDarkVariant: savedDark);

        Assert.Equal(savedDark, resolved);
    }

    [Fact]
    public void FollowOs_UnknownOsThemeAndNoSavedSelection_ReturnsNull()
    {
        // Ни ОС, ни сохранённый вариант не дают ответа: вариант остаётся тем,
        // что задала полноценная тема (FullTheme), — регрессии нет.
        var resolved = StartupThemeResolver.ResolveDarkVariant(
            followOsTheme: true, osDarkMode: null, savedDarkVariant: null);

        Assert.Null(resolved);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Settings_FollowOs_UsesExplicitOsMode(bool osDark)
    {
        var settings = new AppSettings
        {
            ThemeFollowsOs = true,
            Theme = osDark ? "Light" : "Dark" // сохранённый вариант противоположен ОС
        };

        var resolved = StartupThemeResolver.ResolveStartupDarkVariant(settings, osDarkMode: osDark);

        Assert.Equal(osDark, resolved);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Settings_FollowOs_UnknownOsMode_UsesSavedTheme(bool savedDark)
    {
        var settings = new AppSettings
        {
            ThemeFollowsOs = true,
            Theme = savedDark ? "Dark" : "Light"
        };

        var resolved = StartupThemeResolver.ResolveStartupDarkVariant(settings, osDarkMode: null);

        Assert.Equal(savedDark, resolved);
    }

    [Theory]
    [InlineData("Dark", true)]
    [InlineData("Light", false)]
    public void Settings_ManualSelection_UsesSavedTheme(string savedTheme, bool expectedDark)
    {
        // Следование выключено — берётся сохранённая тема даже при известном режиме ОС.
        var settings = new AppSettings
        {
            ThemeFollowsOs = false,
            Theme = savedTheme
        };

        var resolved = StartupThemeResolver.ResolveStartupDarkVariant(
            settings, osDarkMode: !expectedDark);

        Assert.Equal(expectedDark, resolved);
    }

    [Fact]
    public void Settings_ManualSelectionWithoutSavedTheme_ReturnsNull()
    {
        // Нет ни следования, ни сохранённого варианта — решает полноценная тема.
        var settings = new AppSettings { ThemeFollowsOs = false, Theme = string.Empty };

        var resolved = StartupThemeResolver.ResolveStartupDarkVariant(settings, osDarkMode: true);

        Assert.Null(resolved);
    }

    [Fact]
    public void Settings_Null_ReturnsNull()
    {
        Assert.Null(StartupThemeResolver.ResolveStartupDarkVariant(null, osDarkMode: true));
    }
}
