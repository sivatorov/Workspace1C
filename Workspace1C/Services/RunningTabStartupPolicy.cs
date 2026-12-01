using System.Collections.Generic;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Issue #190 «Запущенные при старте»: чистая политика заполнения вкладки
/// «Запущенные» сразу после первого опроса процессов 1С.
/// <para>
/// При загрузке настроек режим списка восстанавливался в поле <c>_listViewMode</c>,
/// а устаревший флаг <c>_showRunningOnly</c> оставался <c>false</c>. Признак активности
/// отбора вычислялся по флагу, поэтому первый опрос процессов не пересобирал список:
/// вкладка «Запущенные» оставалась пустой до переключения на любую другую вкладку
/// (только сеттер режима выставлял флаг).
/// </para>
/// <para>
/// Политика платформенно-независима: WPF сравнивает режим списка
/// (<see cref="ListViewMode.Running"/>), Avalonia — каноническую строку
/// <see cref="ListViewModes.Running"/>.
/// </para>
/// </summary>
public static class RunningTabStartupPolicy
{
    /// <summary>
    /// Активен ли отбор «Только запущенные» по фактическому режиму списка
    /// (issue #190). Именно режим, а не устаревший флаг совместимости, определяет
    /// необходимость пересборки списка после опроса процессов.
    /// </summary>
    public static bool IsRunningModeActive(ListViewMode mode)
        => mode == ListViewMode.Running;

    /// <summary>
    /// Нужно ли пересобирать список после изменения состава запущенных баз
    /// (issue #339, #190). Пересборка выполняется только в режиме «Запущенные»
    /// и только когда набор запущенных баз действительно изменился — иначе
    /// десятисекундный опрос каждый раз сбрасывал бы выделение и прокрутку.
    /// </summary>
    /// <param name="isRunningModeActive">Активен режим «Только запущенные».</param>
    /// <param name="before">Ключи баз, которые считались запущенными до опроса.</param>
    /// <param name="after">Ключи баз, которые считаются запущенными после опроса.</param>
    public static bool ShouldRebuildAfterRunningFlagsChanged(
        bool isRunningModeActive,
        IReadOnlySet<string> before,
        IReadOnlySet<string> after)
    {
        if (!isRunningModeActive)
            return false;

        return before.Count != after.Count || !before.SetEquals(after);
    }

    /// <summary>
    /// Значение флага совместимости <c>_showRunningOnly</c> по фактическому режиму
    /// списка (issue #190). Используется при загрузке настроек, чтобы флаг не
    /// расходился с восстановленной вкладкой и не сбрасывался при сохранении.
    /// </summary>
    public static bool ResolveShowRunningOnly(ListViewMode mode)
        => mode == ListViewMode.Running;

    /// <summary>
    /// Значение флага совместимости <c>_showFavoritesOnly</c> по фактическому режиму
    /// списка (issue #190) — та же синхронизация, что и для «Запущенных».
    /// </summary>
    public static bool ResolveShowFavoritesOnly(ListViewMode mode)
        => mode == ListViewMode.Favorites;
}
