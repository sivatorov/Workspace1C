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
    /// Issue #195 (уточнение 1.0.1.158): запрещён ли системный acrylic/mica backdrop
    /// (<c>DWMWA_SYSTEMBACKDROP_TYPE = DWMSBT_NONE</c>) при скруглении окна своими
    /// средствами. Backdrop запрещён только тогда, когда окно скругляет СЕБЯ (регион
    /// HWND, потому что DWM окно не скругляет): прямоугольную подложку DWM Windows 11
    /// рисует на всю площадь HWND, и за круглой рамкой в четырёх углах остаётся «белая
    /// заливка». Когда DWM скругляет окно сам (Windows 11, локальная машина), backdrop
    /// НЕ выключается: системное скругление обрежет и подложку, и содержимое — это и
    /// даёт нормальные скруглённые углы. Регресс 1.0.1.156 выключал backdrop всегда,
    /// что вместе с жёстким регионом рисовало артефакты.
    /// </summary>
    /// <param name="ownRounding">Окно скругляет себя само (DWM окно не скругляет).</param>
    public static bool IsBackdropForbiddenForOwnRounding(bool ownRounding) => ownRounding;

    /// <summary>
    /// Issue #195: должно ли окно скругляться средствами DWM (<c>DWMWCP_ROUND</c>).
    /// Пока окно скругляет себя само (регион HWND, <c>DWMWCP_DONOTROUND</c>) — нет:
    /// иначе DWM рисовал бы своё скругление поверх нашей подложки. Когда DWM скругляет
    /// окно сам (<paramref name="ownRounding"/> = false, Windows 11) — да, доверяем
    /// системе (сглаженное скругление без «белого края»). Развёрнутое окно — прямые углы.
    /// </summary>
    /// <param name="ownRounding">Окно скругляет себя само (DWM окно не скругляет).</param>
    /// <param name="maximized">Окно развёрнуто (углы прямые).</param>
    public static bool ShouldRoundViaDwm(bool ownRounding, bool maximized)
        => !ownRounding && !maximized;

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
