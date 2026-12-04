namespace Workspace1C.Services;

/// <summary>
/// Issue #198 «Автозапуск приложения после загрузки ОС»: что делать с главным окном
/// при старте, если включена настройка «Сворачивать после запуска».
/// </summary>
public enum StartupMinimizeAction
{
    /// <summary>Ничего не делать — окно показывается как обычно (на переднем плане).</summary>
    None = 0,

    /// <summary>Увести окно в системный трей (трей доступен и окно можно вернуть).</summary>
    MinimizeToTray = 1,

    /// <summary>Просто свернуть окно в панель задач (трей недоступен/нельзя вернуть окно).</summary>
    Minimize = 2
}

/// <summary>
/// Issue #198: чистое решение «сворачивать ли главное окно при старте и как именно».
/// <para>
/// Настройка «Сворачивать после запуска» (<c>AppSettings.MinimizeOnStartup</c>) удобна
/// вместе с автозапуском ОС: приложение не выскакивает поверх рабочих окон, а тихо
/// живёт в трее. Политика вынесена из WPF/Avalonia-точек входа, чтобы решение
/// проверялось юнит-тестами без запуска окон и было одинаковым на обеих платформах.
/// </para>
/// <para>
/// Свёртывание не применяется, если приложение заблокировано
/// (<see cref="Workspace1C.Models.AppSettings.AppLockActive"/>, issue #294): сначала
/// пользователь должен увидеть запрос пароля. Если трей недоступен (или окно из него
/// не вернуть), окно сворачивается в панель задач — так пользователь не остаётся с
/// работающим, но невидимым процессом.
/// </para>
/// </summary>
public static class StartupMinimizePolicy
{
    /// <summary>
    /// Решает, что сделать с главным окном при старте.
    /// </summary>
    /// <param name="minimizeOnStartup">Включена ли настройка «Сворачивать после запуска».</param>
    /// <param name="trayAvailable">Доступен ли системный трей как путь возврата окна.</param>
    /// <param name="appLocked">Активна ли блокировка приложения (нужен ввод пароля).</param>
    public static StartupMinimizeAction Decide(
        bool minimizeOnStartup, bool trayAvailable, bool appLocked)
    {
        // Настройка выключена — обычный показ окна.
        if (!minimizeOnStartup)
            return StartupMinimizeAction.None;

        // Блокировка важнее: окно с запросом пароля должно быть видимым.
        if (appLocked)
            return StartupMinimizeAction.None;

        // Трей есть — уходим в него; иначе просто сворачиваем в панель задач.
        return trayAvailable
            ? StartupMinimizeAction.MinimizeToTray
            : StartupMinimizeAction.Minimize;
    }
}
