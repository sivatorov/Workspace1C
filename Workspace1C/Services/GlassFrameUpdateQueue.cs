using System;

namespace Workspace1C;

/// <summary>
/// Issue #185: коалесценция обновлений геометрии стеклянной рамки окна
/// (<c>WindowChrome.GlassFrameThickness</c>). При развороте/восстановлении окна
/// <c>SizeChanged</c>/<c>LocationChanged</c> срабатывают многократно; каждое
/// переключение толщины рамки <c>-1 ↔ 0</c> заставляет DWM пересоздавать
/// acrylic/mica, из-за чего на списке баз остаются «видеоартефакты» (регрессия
/// #170). Очередь гарантирует:
/// <list type="bullet">
/// <item>за один проход диспетчера применяется не более одного обновления
/// (повторные запросы схлопываются);</item>
/// <item>во время перехода состояния окна толщина стеклянной рамки НЕ меняется —
/// применяется только финальное значение после завершения перехода.</item>
/// </list>
/// Класс не зависит от UI-платформы (только логические флаги), поэтому покрыт
/// юнит-тестами и используется и главным окном, и диалогами.
/// </summary>
public sealed class GlassFrameUpdateQueue
{
    private bool _pending;
    private bool _transitionActive;

    /// <summary>Идёт переход состояния окна (разворот/восстановление).</summary>
    public bool IsTransitionActive => _transitionActive;

    /// <summary>Обновление уже запрошено и ждёт прохода диспетчера.</summary>
    public bool IsPending => _pending;

    /// <summary>
    /// Пытается начать обновление. <c>false</c> — обновление уже запрошено,
    /// повторный запрос схлопывается (не создаёт вторую смену рамки).
    /// </summary>
    public bool TryBeginUpdate()
    {
        if (_pending)
            return false;
        _pending = true;
        return true;
    }

    /// <summary>Завершает обновление (вызывается после применения геометрии рамки).</summary>
    public void CompleteUpdate() => _pending = false;

    /// <summary>Начинает переход состояния окна (разворот/восстановление).</summary>
    public void BeginTransition() => _transitionActive = true;

    /// <summary>
    /// Завершает переход состояния. <c>true</c> — переход действительно был,
    /// значит нужно применить финальную геометрию рамки и обновить композицию.
    /// </summary>
    public bool EndTransition()
    {
        var wasActive = _transitionActive;
        _transitionActive = false;
        return wasActive;
    }

    /// <summary>
    /// Можно ли менять толщину стеклянной рамки в текущем проходе. Во время
    /// перехода — нельзя: иначе DWM получает серию переключений <c>-1 ↔ 0</c>.
    /// </summary>
    public bool CanApplyGlassThickness => !_transitionActive;
}
