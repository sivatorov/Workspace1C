namespace Workspace1C.Services;

/// <summary>
/// Issue #198 (п.2): порядок применения настройки «Сворачивать после запуска».
/// <para>
/// Политика <see cref="StartupMinimizePolicy.Decide"/> отвечает на вопрос «что делать»
/// (ничего / в трей / в панель задач). Планировщик добавляет к этому ответу порядок
/// действий, из-за которого и возникал дефект «остаётся прозрачное окно»:
/// </para>
/// <list type="bullet">
/// <item><see cref="WaitForFirstFrame"/> — уводить окно в трей/панель задач нужно
/// <b>после</b> отрисовки первого кадра. Обработчик <c>Loaded</c> наступает раньше
/// первого кадра, и если спрятать окно сразу, прозрачный стеклянный корень (issue #195)
/// остаётся видимым без содержимого — «данные свернулись, а окно нет»;</item>
/// <item><see cref="ResetTransparencyOverlay"/> — перед уходом в трей/панель задач
/// нужно снять прозрачный оверлей (довести раскладку/кадр до конца и перерисовать
/// стеклянный корень), чтобы окно не осталось пустым и прозрачным.</item>
/// </list>
/// <para>
/// Планировщик — чистая логика без WPF/Avalonia, поэтому проверяется юнит-тестами
/// без запуска окон и одинаков для обеих платформ.
/// </para>
/// </summary>
public readonly record struct StartupMinimizePlan(
    /// <summary>Что сделать с главным окном при старте.</summary>
    StartupMinimizeAction Action,
    /// <summary>Применять действие только после отрисовки первого кадра.</summary>
    bool WaitForFirstFrame,
    /// <summary>Перед уходом в трей/панель задач снять прозрачный оверлей.</summary>
    bool ResetTransparencyOverlay)
{
    /// <summary>Нужно ли что-то делать с окном при старте (действие не <see cref="StartupMinimizeAction.None"/>).</summary>
    public bool ShouldApply => Action != StartupMinimizeAction.None;
}

/// <summary>
/// Issue #198 (п.2): строит <see cref="StartupMinimizePlan"/> — «что делать» и в каком
/// порядке. Единая точка для WPF и Avalonia.
/// </summary>
public static class StartupMinimizePlanner
{
    /// <summary>
    /// Планирует действия со главным окном при старте.
    /// </summary>
    /// <param name="minimizeOnStartup">Включена ли настройка «Сворачивать после запуска».</param>
    /// <param name="trayAvailable">Доступен ли системный трей как путь возврата окна.</param>
    /// <param name="appLocked">Активна ли блокировка приложения (нужен ввод пароля).</param>
    /// <returns>
    /// План действий. Если сворачивать не нужно (настройка выключена либо активна
    /// блокировка приложения) — <see cref="StartupMinimizeAction.None"/> без ожидания
    /// первого кадра и без снятия оверлея (поведение при выключенной опции не меняется).
    /// Иначе — выбранное действие, ожидание первого кадра и снятие прозрачного оверлея.
    /// </returns>
    public static StartupMinimizePlan Plan(
        bool minimizeOnStartup, bool trayAvailable, bool appLocked)
    {
        var action = StartupMinimizePolicy.Decide(minimizeOnStartup, trayAvailable, appLocked);
        if (action == StartupMinimizeAction.None)
            return new StartupMinimizePlan(StartupMinimizeAction.None, false, false);

        return new StartupMinimizePlan(
            Action: action,
            // Issue #198 п.2: Loaded наступает раньше первого кадра — ждём отрисовку.
            WaitForFirstFrame: true,
            // Перед уходом в трей/панель задач снимаем прозрачный оверлей.
            ResetTransparencyOverlay: true);
    }
}
