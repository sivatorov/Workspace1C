namespace Workspace1C;

/// <summary>
/// Issue #185: чистая политика режима композиции окна в зависимости от выбранного
/// оформления («Системный заголовок окна», issue #183).
/// <para>
/// В системном режиме <c>WindowChrome</c> снят: расширенной стеклянной рамки нет,
/// acrylic/mica включать не нужно (фон окна уже непрозрачный), а пересчёт
/// <c>GlassFrameThickness</c> и принудительная перерисовка всего окна на каждом
/// переходе «развернуть/восстановить» только заставляют DWM пересоздавать
/// композицию — на списке баз остаются «видеоартефакты» (регрессия #170, повтор
/// в #185). В безрамковом режиме сохраняется прежняя логика #185: acrylic включён,
/// а обновления рамки коалесцируются.
/// </para>
/// <para>
/// Класс не зависит от UI-платформы (только логические флаги), поэтому покрыт
/// юнит-тестами и используется WPF-окном, общим помощником дочерних окон и
/// Avalonia-оболочкой.
/// </para>
/// </summary>
public static class SystemTitleBarCompositionPolicy
{
    /// <summary>
    /// Нужно ли включать системный acrylic/mica backdrop. При системной рамке —
    /// нет: <c>WindowChrome</c> снят, расширенной стеклянной рамки нет, фон
    /// остаётся непрозрачным. При собственной шапке — да (поведение #126/#170).
    /// </summary>
    public static bool UseAcrylicBackdrop(bool systemFrame) => !systemFrame;

    /// <summary>
    /// Нужна ли коалесценция обновлений <c>WindowChrome.GlassFrameThickness</c>.
    /// При системной рамке рамки нет — коалесцировать нечего; при собственной
    /// шапке — да (защита #185 от серии переключений <c>-1 ↔ 0</c>).
    /// </summary>
    public static bool UseGlassFrameCoalescing(bool systemFrame) => !systemFrame;

    /// <summary>
    /// Нужна ли одна принудительная инвалидация композиции после перехода
    /// состояния окна. Только в системном режиме и только по факту перехода:
    /// ровно одна инвалидация вместо серии <c>RedrawWindow</c>/<c>DwmFlush</c>
    /// на каждом событии.
    /// </summary>
    public static bool ShouldForceCompositionRefresh(bool systemFrame, bool stateChanged)
        => systemFrame && stateChanged;

    /// <summary>
    /// Обязателен ли непрозрачный фон окна и списка баз. При системной рамке —
    /// да: полупрозрачная подложка рассчитана на расширенную рамку WindowChrome и
    /// без неё просвечивает рабочим столом и даёт артефакты.
    /// </summary>
    public static bool RequiresOpaqueWindowBackground(bool systemFrame) => systemFrame;
}
