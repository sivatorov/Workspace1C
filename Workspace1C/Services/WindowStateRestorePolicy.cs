using System;

namespace Workspace1C.Services;

/// <summary>
/// Issue #171: состояние главного окна (<c>Maximized</c>/<c>Normal</c>), которое нужно
/// восстановить при старте. <see cref="None"/> — сохранённое состояние не применяется
/// (пусто/неизвестно/свёрнутое окно: свёрнутое состояние не восстанавливается).
/// </summary>
public enum WindowRestoreState
{
    /// <summary>Состояние не восстанавливается.</summary>
    None = 0,

    /// <summary>Обычное (плавающее) окно.</summary>
    Normal = 1,

    /// <summary>Развёрнутое на весь экран окно.</summary>
    Maximized = 2
}

/// <summary>
/// Границы окна: размеры и позиция в тех единицах, которые использует платформа
/// (WPF — DIP, Avalonia — клиентский размер и физические пиксели позиции).
/// Политика не интерпретирует единицы — она только решает, какие из них брать.
/// </summary>
public readonly record struct WindowLayoutBounds(double Width, double Height, double Left, double Top);

/// <summary>
/// План восстановления макета при старте: какое состояние применить, нужно ли вообще
/// применять сохранённые границы и являются ли они restore-bounds (размер «до разворота»).
/// </summary>
public readonly record struct WindowRestorePlan(
    WindowRestoreState State,
    bool ApplyBounds,
    bool UseRestoreBounds);

/// <summary>
/// План сохранения макета при закрытии: сохранять ли вообще, какое состояние записать
/// и какие границы. <see cref="BoundsValid"/> = false означает, что валидных границ нет
/// (тогда платформа записывает нули, оставляя «размер не сохранён», но состояние
/// всё равно фиксируется — иначе развёрнутое окно «теряло» состояние, issue #171).
/// </summary>
public readonly record struct WindowLayoutSavePlan(
    bool Save,
    WindowRestoreState State,
    WindowLayoutBounds Bounds,
    bool BoundsValid)
{
    /// <summary>Ничего не сохранять (макет остаётся прежним).</summary>
    public static WindowLayoutSavePlan Skip => new(false, WindowRestoreState.None, default, false);
}

/// <summary>
/// Issue #171 («Не восстанавливается WindowState окна, только его размеры»): единая
/// политика сохранения/восстановления состояния и границ главного окна для WPF и
/// Avalonia.
/// <para>
/// Причина дефекта: границы (размер/позиция) применялись безусловно и ДО состояния,
/// а состояние затем «перебивалось» платформой (WPF пересчитывал размещение окна с
/// <c>WindowStartupLocation=Manual</c>, Avalonia — ограничителем рабочей области,
/// который выставлял <c>Width</c>/<c>Height</c> уже развёрнутому окну). В результате
/// окно открывалось размером как развёрнутое, но в состоянии <c>Normal</c>.
/// Дополнительно сохранение отбрасывалось целиком, если границы оказывались
/// невалидными (например <c>RestoreBounds</c> окна, развёрнутого с самого старта),
/// поэтому на диск оставалось прежнее состояние <c>Normal</c>.
/// </para>
/// <para>
/// Класс не зависит от WPF/Avalonia (только строки и числа), поэтому обе оболочки
/// принимают одинаковое решение, а поведение покрыто юнит-тестами без запуска окон.
/// </para>
/// </summary>
public static class WindowStateRestorePolicy
{
    /// <summary>Каноническое имя обычного состояния (как в настройках и WPF/Avalonia).</summary>
    public const string NormalStateName = "Normal";

    /// <summary>Каноническое имя развёрнутого состояния.</summary>
    public const string MaximizedStateName = "Maximized";

    /// <summary>Каноническое имя свёрнутого состояния (в настройки не пишется).</summary>
    public const string MinimizedStateName = "Minimized";

    /// <summary>
    /// Разбирает сохранённое состояние окна. <c>Minimized</c>, пустая строка и любые
    /// неизвестные значения дают <see cref="WindowRestoreState.None"/>: свёрнутое окно
    /// не восстанавливается, а мусор в настройках не должен менять поведение запуска.
    /// </summary>
    public static WindowRestoreState ParseSavedState(string? savedState)
    {
        var value = savedState?.Trim();
        if (string.IsNullOrEmpty(value))
            return WindowRestoreState.None;

        if (string.Equals(value, MaximizedStateName, StringComparison.OrdinalIgnoreCase))
            return WindowRestoreState.Maximized;

        if (string.Equals(value, NormalStateName, StringComparison.OrdinalIgnoreCase))
            return WindowRestoreState.Normal;

        // Minimized и любые неизвестные значения: состояние не применяем.
        return WindowRestoreState.None;
    }

    /// <summary>Каноническое имя состояния для записи в настройки.</summary>
    public static string ToStateName(WindowRestoreState state) => state switch
    {
        WindowRestoreState.Maximized => MaximizedStateName,
        WindowRestoreState.Normal => NormalStateName,
        _ => string.Empty
    };

    /// <summary>
    /// Валидны ли границы окна: положительные конечные размеры и конечные координаты.
    /// NaN/бесконечность (например <c>RestoreBounds</c> до первого показа окна) и нули
    /// считаются невалидными — их нельзя ни применять, ни сериализовать в JSON.
    /// </summary>
    public static bool IsValidBounds(WindowLayoutBounds bounds)
    {
        return IsFinitePositive(bounds.Width)
            && IsFinitePositive(bounds.Height)
            && IsFinite(bounds.Left)
            && IsFinite(bounds.Top);
    }

    /// <summary>
    /// Решение «что применять при старте» (issue #171). Для <c>Maximized</c> сохранённые
    /// границы — это restore-bounds (размер, к которому окно вернётся при восстановлении),
    /// поэтому они применяются, но состояние выставляется ПОСЛЕ них и подтверждается
    /// после показа окна; для <c>Normal</c> — обычные размеры/позиция.
    /// </summary>
    public static WindowRestorePlan PlanRestore(string? savedState)
    {
        var state = ParseSavedState(savedState);
        return state switch
        {
            WindowRestoreState.Maximized => new WindowRestorePlan(state, ApplyBounds: true, UseRestoreBounds: true),
            WindowRestoreState.Normal => new WindowRestorePlan(state, ApplyBounds: true, UseRestoreBounds: false),
            _ => new WindowRestorePlan(WindowRestoreState.None, ApplyBounds: false, UseRestoreBounds: false)
        };
    }

    /// <summary>
    /// Допуск по умолчанию для сравнения границ с рабочей областью (DIP/пиксели).
    /// Ноль означает «сравнивать точно»; вызывающая оболочка передаёт допуск с учётом
    /// масштаба DPI и невидимой рамки развёрнутого окна.
    /// </summary>
    public const double DefaultBoundsTolerance = 0;

    /// <summary>
    /// Доля рабочей области, которую занимает «обычное» окно, когда сохранённые границы
    /// оказались maximized-размерами (старые <c>settings.json</c>, issue #188). Такие
    /// настройки нельзя открывать как есть — окно выглядело бы развёрнутым при
    /// <c>WindowState=Normal</c>.
    /// </summary>
    public const double LegacyNormalSizeFactor = 0.9;

    /// <summary>
    /// Issue #188: совпадают ли границы с рабочей областью (или покрывают её) — то есть
    /// выглядят как размеры развёрнутого окна. Проверка нужна, чтобы не сохранить
    /// maximized-размеры как «обычные» и не принять их за restore-bounds.
    /// </summary>
    /// <param name="bounds">Проверяемые границы окна.</param>
    /// <param name="workArea">Рабочая область экрана (размеры и позиция).</param>
    /// <param name="tolerance">Допуск сравнения (0 — точное совпадение).</param>
    public static bool IsMaximizedSizedBounds(
        WindowLayoutBounds bounds,
        WindowLayoutBounds workArea,
        double tolerance = DefaultBoundsTolerance)
    {
        if (!IsValidBounds(bounds) || !IsValidBounds(workArea))
            return false;

        var tol = NormalizeTolerance(tolerance);
        return bounds.Width + tol >= workArea.Width
            && bounds.Height + tol >= workArea.Height
            && bounds.Left <= workArea.Left + tol
            && bounds.Top <= workArea.Top + tol
            && bounds.Left + bounds.Width >= workArea.Left + workArea.Width - tol
            && bounds.Top + bounds.Height >= workArea.Top + workArea.Height - tol;
    }

    /// <summary>
    /// Issue #188: нужно ли повторно развернуть окно при показе из трея. Сохранённое
    /// состояние <c>Maximized</c>, а текущее уже не <c>Maximized</c> (обычно <c>Normal</c>
    /// после сворачивания/скрытия) — значит, развёрнутость потерялась и её надо вернуть.
    /// </summary>
    public static bool ShouldReapplyMaximized(string? savedState, string? currentState)
    {
        if (ParseSavedState(savedState) != WindowRestoreState.Maximized)
            return false;

        return ParseSavedState(currentState) != WindowRestoreState.Maximized;
    }

    /// <summary>
    /// Issue #188 (вторая итерация): нужно ли повторно применить <c>Maximized</c> после
    /// старта, когда платформа уже завершила размещение окна (<c>ApplicationIdle</c>).
    /// <para>
    /// В безрамковом режиме стартовое восстановление могло «потеряться»: сохранено
    /// <c>Maximized</c>, окно фактически занимает рабочую область, но
    /// <c>WindowState == Normal</c> — тогда в собственном заголовке рисуется 🗖 вместо 🗗.
    /// <paramref name="boundsMatchWorkArea"/> подтверждает именно этот симптом (границы
    /// совпали с рабочей областью), но решающим остаётся потеря сохранённого состояния:
    /// если применены restore-bounds (окно меньше рабочей области), развёрнутость всё
    /// равно надо вернуть. Свёрнутое окно не трогаем — заголовка не видно, а разворот
    /// из трея обрабатывается отдельно (<see cref="ShouldReapplyMaximized"/>).
    /// </para>
    /// </summary>
    /// <param name="savedState">Сохранённое состояние окна (то, что восстанавливали).</param>
    /// <param name="currentState">Текущее фактическое состояние окна.</param>
    /// <param name="boundsMatchWorkArea">Совпадают ли фактические границы с рабочей областью.</param>
    public static bool ShouldReapplyMaximizedAfterStartup(
        string? savedState,
        string? currentState,
        bool boundsMatchWorkArea)
    {
        if (ParseSavedState(savedState) != WindowRestoreState.Maximized)
            return false;

        var value = currentState?.Trim();
        if (string.Equals(value, MinimizedStateName, StringComparison.OrdinalIgnoreCase))
            return false;

        var current = ParseSavedState(value);
        if (current == WindowRestoreState.Maximized)
            return false;

        // Normal — состояние точно потеряно. Неизвестное значение не трогаем, если
        // границы не подтверждают сценарий «окно выглядит развёрнутым, но Normal».
        return current == WindowRestoreState.Normal || boundsMatchWorkArea;
    }

    /// <summary>
    /// Issue #188: нормализует границы перед сохранением. Размеры меньше
    /// <paramref name="minWidth"/>/<paramref name="minHeight"/> не сохраняются,
    /// maximized-размеры не сохраняются как обычные (при наличии
    /// <paramref name="preferredBounds"/> берутся они, иначе — уменьшенный до
    /// <see cref="LegacyNormalSizeFactor"/> размер рабочей области по центру).
    /// Возвращаемый план всегда содержит состояние; <see cref="WindowLayoutSavePlan.BoundsValid"/>
    /// = false означает, что валидных нормальных границ получить не удалось.
    /// </summary>
    public static WindowLayoutSavePlan NormalizeBoundsForSave(
        WindowRestoreState state,
        WindowLayoutBounds? bounds,
        WindowLayoutBounds? workArea = null,
        double minWidth = 0,
        double minHeight = 0,
        double tolerance = DefaultBoundsTolerance,
        WindowLayoutBounds? preferredBounds = null)
    {
        var target = state == WindowRestoreState.Maximized
            ? WindowRestoreState.Maximized
            : WindowRestoreState.Normal;

        if (target == WindowRestoreState.Maximized)
        {
            // Issue #188: RestoreBounds мог «загрязниться» maximized-размерами после
            // программного разворота до первого показа. Сначала берём кандидата,
            // который НЕ выглядит как maximized-размеры, и только потом — любого.
            if (IsUsableRestoreBounds(preferredBounds, minWidth, minHeight)
                && !IsMaximizedSizedForSave(preferredBounds, workArea, tolerance))
            {
                return new WindowLayoutSavePlan(true, target, preferredBounds!.Value, BoundsValid: true);
            }

            if (IsUsableRestoreBounds(bounds, minWidth, minHeight)
                && !IsMaximizedSizedForSave(bounds, workArea, tolerance))
            {
                return new WindowLayoutSavePlan(true, target, bounds!.Value, BoundsValid: true);
            }

            if (IsUsableRestoreBounds(preferredBounds, minWidth, minHeight))
                return new WindowLayoutSavePlan(true, target, preferredBounds!.Value, BoundsValid: true);
            if (IsUsableRestoreBounds(bounds, minWidth, minHeight))
                return new WindowLayoutSavePlan(true, target, bounds!.Value, BoundsValid: true);

            // Есть рабочая область — сохраняем уменьшенный «обычный» размер как
            // restore-bounds, чтобы восстановление развёрнутого окна не дало
            // нормальное окно во весь экран.
            if (BuildLegacyNormalBounds(workArea, minWidth, minHeight) is { } restoreFallback)
                return new WindowLayoutSavePlan(true, target, restoreFallback, BoundsValid: true);

            return new WindowLayoutSavePlan(true, target, default, BoundsValid: false);
        }

        if (IsUsableNormalBounds(preferredBounds, workArea, minWidth, minHeight, tolerance))
            return new WindowLayoutSavePlan(true, target, preferredBounds!.Value, BoundsValid: true);
        if (IsUsableNormalBounds(bounds, workArea, minWidth, minHeight, tolerance))
            return new WindowLayoutSavePlan(true, target, bounds!.Value, BoundsValid: true);

        var fallback = BuildLegacyNormalBounds(workArea, minWidth, minHeight);
        if (fallback is { } legacy)
            return new WindowLayoutSavePlan(true, target, legacy, BoundsValid: true);

        return new WindowLayoutSavePlan(true, target, default, BoundsValid: false);
    }

    /// <summary>
    /// Решение «что сохранять при закрытии» (issue #171).
    /// <list type="bullet">
    /// <item>Свёрнутое окно ничего не говорит о геометрии — макет не перезаписывается.</item>
    /// <item>Обычное окно сохраняется фактическими границами (если они валидны).</item>
    /// <item>Развёрнутое окно сохраняется состоянием <c>Maximized</c>, а границами —
    /// restore-bounds; если restore-bounds невалидны (окно развёрнуто с самого старта),
    /// берутся ранее сохранённые, затем фактические. Состояние сохраняется ВСЕГДА —
    /// именно его потеря приводила к открытию окна «размером как развёрнутое, но Normal».</item>
    /// </list>
    /// <para>
    /// Issue #188: если окно в <c>Normal</c>, но его фактические границы совпадают с
    /// рабочей областью (выглядят развёрнутыми), обычные размеры берутся из
    /// <paramref name="lastRestoreBounds"/> — снимка restore-bounds на момент перехода в
    /// <c>Maximized</c>, — а не из текущих. Так после «развернуть → свернуть в трей →
    /// показать → закрыть» на диск не попадают maximized-размеры с состоянием Normal.
    /// </para>
    /// </summary>
    /// <param name="currentState">Текущее состояние окна (Normal/Maximized/Minimized).</param>
    /// <param name="actualBounds">Фактические границы окна (null — недоступны).</param>
    /// <param name="restoreBounds">Restore-bounds развёрнутого окна (null — недоступны).</param>
    /// <param name="savedBounds">Ранее сохранённые границы (страховка от потери размера).</param>
    public static WindowLayoutSavePlan PlanSave(
        string? currentState,
        WindowLayoutBounds? actualBounds,
        WindowLayoutBounds? restoreBounds,
        WindowLayoutBounds? savedBounds)
        => PlanSave(currentState, actualBounds, restoreBounds, savedBounds, lastRestoreBounds: null);

    /// <summary>
    /// Issue #188: расширенный вариант <see cref="PlanSave(string, WindowLayoutBounds?, WindowLayoutBounds?, WindowLayoutBounds?)"/>
    /// с запомненными restore-bounds, рабочей областью и минимальными размерами окна.
    /// </summary>
    /// <param name="currentState">Текущее состояние окна (Normal/Maximized/Minimized).</param>
    /// <param name="actualBounds">Фактические границы окна.</param>
    /// <param name="restoreBounds">Restore-bounds, которые сообщает платформа.</param>
    /// <param name="savedBounds">Ранее сохранённые границы.</param>
    /// <param name="lastRestoreBounds">Снимок restore-bounds на момент перехода в Maximized.</param>
    /// <param name="workArea">Рабочая область экрана (null — проверка maximized-размеров недоступна).</param>
    /// <param name="tolerance">Допуск сравнения с рабочей областью.</param>
    /// <param name="minWidth">Минимальная сохраняемая ширина (0 — без ограничения).</param>
    /// <param name="minHeight">Минимальная сохраняемая высота (0 — без ограничения).</param>
    public static WindowLayoutSavePlan PlanSave(
        string? currentState,
        WindowLayoutBounds? actualBounds,
        WindowLayoutBounds? restoreBounds,
        WindowLayoutBounds? savedBounds,
        WindowLayoutBounds? lastRestoreBounds,
        WindowLayoutBounds? workArea = null,
        double tolerance = DefaultBoundsTolerance,
        double minWidth = 0,
        double minHeight = 0)
    {
        var value = currentState?.Trim();
        if (string.Equals(value, MinimizedStateName, StringComparison.OrdinalIgnoreCase))
            return WindowLayoutSavePlan.Skip;

        var state = ParseSavedState(currentState);
        if (state == WindowRestoreState.None)
            state = WindowRestoreState.Normal; // неизвестное/пустое состояние — обычное окно

        if (state == WindowRestoreState.Maximized)
        {
            // Для развёрнутого окна границы — restore-bounds. Снимок _lastRestoreBounds
            // (issue #188) надёжнее RestoreBounds: программный разворот до первого показа
            // мог сделать RestoreBounds равным maximized-размерам. Поэтому сначала
            // отбрасываем кандидатов, которые выглядят как maximized-размеры, и только
            // потом (если ничего лучше нет) соглашаемся на любой валидный вариант.
            var candidates = new[] { lastRestoreBounds, restoreBounds, savedBounds, actualBounds };
            foreach (var candidate in candidates)
            {
                if (IsUsableRestoreBounds(candidate, minWidth, minHeight)
                    && !IsMaximizedSizedForSave(candidate, workArea, tolerance))
                {
                    return new WindowLayoutSavePlan(true, state, candidate!.Value, BoundsValid: true);
                }
            }

            foreach (var candidate in candidates)
            {
                if (IsUsableRestoreBounds(candidate, minWidth, minHeight))
                    return new WindowLayoutSavePlan(true, state, candidate!.Value, BoundsValid: true);
            }

            return new WindowLayoutSavePlan(true, state, default, BoundsValid: false);
        }

        // Issue #188: Normal + maximized-размеры — не сохраняем их как обычные.
        var actualIsMaximizedSized = actualBounds is { } actual
            && workArea is { } area
            && IsMaximizedSizedBounds(actual, area, tolerance);

        var normalCandidates = actualIsMaximizedSized
            ? new[] { lastRestoreBounds, savedBounds, restoreBounds }
            : new[] { actualBounds, savedBounds };

        foreach (var candidate in normalCandidates)
        {
            if (IsUsableNormalBounds(candidate, workArea, minWidth, minHeight, tolerance))
                return new WindowLayoutSavePlan(true, state, candidate!.Value, BoundsValid: true);
        }

        // Старые настройки Normal + maximized-размеры: зажимаем размер в рабочую область,
        // чтобы окно не выглядело развёрнутым при WindowState=Normal (issue #188).
        var fallback = BuildLegacyNormalBounds(workArea, minWidth, minHeight);
        if (fallback is { } legacy)
            return new WindowLayoutSavePlan(true, state, legacy, BoundsValid: true);

        // Валидных границ нет — состояние всё равно фиксируем (размер «не сохранён»).
        return new WindowLayoutSavePlan(true, state, default, BoundsValid: false);
    }

    private static bool IsUsableRestoreBounds(WindowLayoutBounds? bounds, double minWidth, double minHeight)
    {
        if (bounds is not { } value || !IsValidBounds(value))
            return false;
        if (minWidth > 0 && value.Width < minWidth)
            return false;
        if (minHeight > 0 && value.Height < minHeight)
            return false;
        return true;
    }

    /// <summary>
    /// Issue #188: кандидат в restore-bounds выглядит как maximized-размеры (совпадает
    /// с рабочей областью). Такой кандидат нельзя писать в настройки как «размер до
    /// разворота»: при следующем восстановлении окно вернулось бы к maximized-размеру.
    /// Если рабочая область неизвестна, проверка недоступна и кандидат считается годным.
    /// </summary>
    private static bool IsMaximizedSizedForSave(
        WindowLayoutBounds? bounds,
        WindowLayoutBounds? workArea,
        double tolerance)
    {
        return bounds is { } value
            && workArea is { } area
            && IsValidBounds(area)
            && IsMaximizedSizedBounds(value, area, tolerance);
    }

    private static bool IsUsableNormalBounds(
        WindowLayoutBounds? bounds,
        WindowLayoutBounds? workArea,
        double minWidth,
        double minHeight,
        double tolerance)
    {
        if (!IsUsableRestoreBounds(bounds, minWidth, minHeight))
            return false;

        if (workArea is { } area && IsValidBounds(area)
            && IsMaximizedSizedBounds(bounds!.Value, area, tolerance))
        {
            return false;
        }

        return true;
    }

    private static WindowLayoutBounds? BuildLegacyNormalBounds(
        WindowLayoutBounds? workArea,
        double minWidth,
        double minHeight)
    {
        if (workArea is not { } area || !IsValidBounds(area))
            return null;

        var width = Math.Min(Math.Max(minWidth, area.Width * LegacyNormalSizeFactor), area.Width);
        var height = Math.Min(Math.Max(minHeight, area.Height * LegacyNormalSizeFactor), area.Height);

        if (!IsFinitePositive(width) || !IsFinitePositive(height))
            return null;
        if (minWidth > 0 && width < minWidth)
            return null;
        if (minHeight > 0 && height < minHeight)
            return null;

        return new WindowLayoutBounds(
            width,
            height,
            area.Left + (area.Width - width) / 2,
            area.Top + (area.Height - height) / 2);
    }

    private static double NormalizeTolerance(double tolerance)
        => IsFinite(tolerance) && tolerance > 0 ? tolerance : 0;

    private static bool IsFinitePositive(double value) => IsFinite(value) && value > 0;

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
