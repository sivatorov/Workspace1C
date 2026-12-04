using System;
using System.Collections.Generic;
using Workspace1C.Localization;

namespace Workspace1C.Services;

/// <summary>
/// Issue #198 «Автозапуск приложения после загрузки ОС»: описание пункта меню стартовой
/// опции приложения («Автозапуск при старте ОС», «Сворачивать после запуска»).
/// Единая чистая модель без UI-типов: построители меню «Утилиты» и меню трея на обеих
/// платформах (WPF и Avalonia) берут отсюда текст пункта, идентификатор команды и признак
/// установленной галочки, а само действие выполняет <c>MainViewModel</c>
/// (<c>ApplyAutoStart</c> / <c>ApplyMinimizeOnStartup</c>).
/// </summary>
public sealed class StartupOptionMenuItem
{
    /// <summary>Идентификатор опции (<see cref="StartupOptionsMenu.AutoStartId"/> и т.п.).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Локализованный заголовок пункта.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Установлена ли галочка (состояние настройки; для автозапуска — фактическое).</summary>
    public bool IsChecked { get; init; }
}

/// <summary>
/// Issue #198: построитель списка стартовых опций для меню самой программы. Отдельная
/// чистая точка позволяет юнит-тестам проверить состав и состояние опций без запуска окон
/// и гарантирует одинаковый набор и порядок пунктов в WPF и Avalonia.
/// </summary>
public static class StartupOptionsMenu
{
    /// <summary>Идентификатор опции «Автозапуск при старте ОС».</summary>
    public const string AutoStartId = "AutoStart";

    /// <summary>Идентификатор опции «Сворачивать после запуска».</summary>
    public const string MinimizeOnStartupId = "MinimizeOnStartup";

    /// <summary>
    /// Строит два пункта стартовых опций в фиксированном порядке: сначала «Автозапуск при
    /// старте ОС», затем «Сворачивать после запуска».
    /// </summary>
    /// <param name="autoStartChecked">Галочка автозапуска (синхронизирована с системой).</param>
    /// <param name="minimizeOnStartupChecked">Галочка «Сворачивать после запуска».</param>
    /// <param name="t">Резолвер локализованного текста (по умолчанию — <see cref="LocalizationManager.T"/>).</param>
    public static List<StartupOptionMenuItem> Build(
        bool autoStartChecked, bool minimizeOnStartupChecked, Func<string, string>? t = null)
    {
        t ??= key => LocalizationManager.T(key);
        return new List<StartupOptionMenuItem>
        {
            new()
            {
                Id = AutoStartId,
                Text = t("Settings.AutoStartEnable"),
                IsChecked = autoStartChecked,
            },
            new()
            {
                Id = MinimizeOnStartupId,
                Text = t("Settings.MinimizeOnStartupEnable"),
                IsChecked = minimizeOnStartupChecked,
            },
        };
    }
}
