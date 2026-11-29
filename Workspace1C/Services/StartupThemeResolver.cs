using Workspace1C.Models;
using Workspace1C.Themes;

namespace Workspace1C.Services;

/// <summary>
/// Выбор базового варианта темы при запуске приложения (issue #184). Чистая логика
/// без UI-зависимостей, тестируемая: при включённом следовании за режимом ОС
/// (<see cref="AppSettings.ThemeFollowsOs"/>) стартовый вариант берётся из текущего
/// режима приложений ОС, иначе используется сохранённый выбор пользователя
/// (<see cref="AppSettings.Theme"/>). Если режим ОС определить не удалось
/// (платформа без детектора или реестр недоступен), поведение прежнее — сохранённый
/// выбор, поэтому ручная тема не ломается.
/// </summary>
public static class StartupThemeResolver
{
    /// <summary>
    /// Возвращает действующий тёмный вариант темы для старта: при следовании за ОС
    /// и известном режиме ОС — режим ОС, иначе сохранённый вариант. null — ни один
    /// источник не дал ответа (вариант остаётся тем, что задала полноценная тема).
    /// </summary>
    /// <param name="followOsTheme">Включено ли следование за режимом ОС.</param>
    /// <param name="osDarkMode">Текущий режим приложений ОС: true — тёмный, false — светлый, null — неизвестен.</param>
    /// <param name="savedDarkVariant">Сохранённый пользователем вариант: true — тёмный, false — светлый, null — не задан.</param>
    public static bool? ResolveDarkVariant(bool followOsTheme, bool? osDarkMode, bool? savedDarkVariant)
    {
        // Следование за ОС имеет приоритет только при известном режиме: неизвестный
        // режим (Linux-заглушка OsThemeWatcher, недоступный реестр) не должен
        // перебивать сохранённый выбор пользователя.
        if (followOsTheme && osDarkMode is bool osDark)
            return osDark;
        return savedDarkVariant;
    }

    /// <summary>
    /// Определяет стартовый вариант темы по настройкам профиля, запрашивая текущий
    /// режим ОС у существующего детектора <see cref="OsThemeWatcher.GetAppsDarkMode"/>
    /// (Windows — реестр, Linux — null). Используется при инициализации приложения.
    /// </summary>
    /// <param name="settings">Настройки профиля; null — вариант не определён.</param>
    public static bool? ResolveStartupDarkVariant(AppSettings? settings)
        => ResolveStartupDarkVariant(settings, OsThemeWatcher.GetAppsDarkMode());

    /// <summary>
    /// То же, но с явно заданным режимом ОС (для тестов и повторного применения без
    /// чтения реестра). null означает «режим ОС неизвестен» — тогда действует
    /// сохранённый выбор пользователя.
    /// </summary>
    /// <param name="settings">Настройки профиля; null — вариант не определён.</param>
    /// <param name="osDarkMode">Режим приложений ОС: true — тёмный, false — светлый, null — неизвестен.</param>
    public static bool? ResolveStartupDarkVariant(AppSettings? settings, bool? osDarkMode)
    {
        if (settings is null)
            return null;

        var savedDarkVariant = ThemeFeatureMap.ResolveDarkVariant(settings.Theme);
        return ResolveDarkVariant(settings.ThemeFollowsOs, osDarkMode, savedDarkVariant);
    }
}
