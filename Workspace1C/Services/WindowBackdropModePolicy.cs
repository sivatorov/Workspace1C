namespace Workspace1C;

/// <summary>
/// Issue #195 «Края окна 2» / #206 «Заливка поплыла» (цикл 1.0.2.3): режим окна —
/// <b>ровно один «авторитет» скругления и фона</b> на одно окно.
/// <list type="bullet">
/// <item><see cref="DwmRounded"/> — скругление и обрезку подложки целиком даёт DWM
/// (локальная Windows 11 с композицией): регион HWND НЕ применяется, backdrop разрешён;</item>
/// <item><see cref="OwnRounded"/> — скругление рисуем сами (регион HWND + WPF-клип), фон
/// непрозрачный, backdrop снят (RDP/ICA, Windows 10, выключенная композиция, DWM «не скруглять»);</item>
/// <item><see cref="Square"/> — прямые углы (развёрнутое окно, системная рамка, отказ от
/// собственной рамки или отсутствие собственного каркаса).</item>
/// </list>
/// <para>
/// Первопричина прежних дефектов (H1/H2/H3, #206): на одном окне одновременно действовали
/// три «авторитета» скругления (DWM, WPF-клип, регион HWND), включаемые неатомарно, а фон
/// окна делался прозрачным там, где композитор прозрачность не гарантирует (окно WPF не
/// многослойное). Эта политика сводит решение к <b>одному</b> значению из чистых логических
/// флагов, поэтому покрыта юнит-тестами и используется как единый источник истины.
/// </para>
/// </summary>
public enum WindowBackdropMode
{
    /// <summary>Скругление и обрезку подложки даёт DWM (локальная Windows 11).</summary>
    DwmRounded,

    /// <summary>Скругление рисуем сами (регион HWND + клип); backdrop снят, фон непрозрачен.</summary>
    OwnRounded,

    /// <summary>Прямые углы: maximized, системная рамка, opt-out или нет собственного каркаса.</summary>
    Square
}

/// <summary>
/// Чистая политика режима окна (issue #195/#206, цикл 1.0.2.8). Входы — только логические
/// флаги (без UI/Win32), поэтому решение детерминированно тестируется без реальной
/// Windows-сессии. Правила (по приоритету):
/// <list type="number">
/// <item><see cref="WindowBackdropMode.Square"/> — развёрнутое окно, системная рамка или
/// отказ от собственной рамки (<c>ShowWindowFrame=false</c>);</item>
/// <item><see cref="WindowBackdropMode.DwmRounded"/> — композиция включена, ОС скругляет
/// окна (Windows 11), сеанс ЛОКАЛЬНЫЙ (не RDP/ICA) и DWM не сообщил «не скруглять»:
/// DWM гарантированно физически клипует окно по системному скруглению;</item>
/// <item><see cref="WindowBackdropMode.OwnRounded"/> — удалённый/ICA-сеанс, Windows 10,
/// выключенная композиция или DWM «не скруглять», но у окна есть собственный каркас:
/// форму физически обрезает регион HWND;</item>
/// <item><see cref="WindowBackdropMode.Square"/> — иначе (нет собственного каркаса).</item>
/// </list>
/// <para>
/// Ключевое правило цикла 1.0.2.8 (issue #195-A): авторитет формы — <b>физический клип</b>.
/// DWM физически клипует окно по системному скруглению только локально; в удалённом
/// сеансе клиент RDP этого не делает, поэтому там форму задаёт регион (OwnRounded),
/// а не «фактическое» состояние DWM.
/// </para>
/// </summary>
public static class WindowBackdropModePolicy
{
    /// <summary>
    /// Входы политики режима окна — только логические флаги среды (issue #195/#206).
    /// </summary>
    /// <param name="CompositionEnabled">Композиция DWM включена (DwmIsCompositionEnabled).</param>
    /// <param name="RemoteSession">
    /// Сеанс удалённого рабочего стола (RDP/ICA). Issue #195-A (1.0.2.8): правило
    /// физического клипа — в удалённом сеансе DWM не гарантирует обрезку окна по
    /// системному скруглению, поэтому авторитет формы — регион HWND
    /// (<see cref="WindowBackdropMode.OwnRounded"/>), а не «фактическое» состояние DWM.
    /// </param>
    /// <param name="OsRoundsWindows">ОС скругляет углы обычных окон (Windows 11, build ≥ 22000).</param>
    /// <param name="Maximized">Окно развёрнуто (углы прямые).</param>
    /// <param name="SystemFrame">Окно использует системную рамку (своего скругления нет).</param>
    /// <param name="FrameOptOut">Окно отказалось от собственной видимой рамки/скругления.</param>
    /// <param name="DwmDoNotRound">DWM явно сообщил «не скруглять» (DWMWCS_DO_NOT_ROUND).</param>
    /// <param name="HasOwnChrome">У окна есть собственный каркас (рамка/контейнер содержимого).</param>
    /// <param name="WindowShown">
    /// Окно реально показано (есть HWND и <c>WS_VISIBLE</c>). Issue #195-A: состояние DWM
    /// достоверно только у показанного окна — до показа часто приходит
    /// <c>DWMWCS_DO_NOT_ROUND</c> (окно ещё не скомпоновано), и учитывать
    /// <paramref name="DwmDoNotRound"/> нельзя: берётся оценка по ОС. Это устраняет
    /// расхождение с <c>WindowSizeMath.ResolveFrameCornerRadius</c> и «прямые углы на
    /// первом кадре» (A). Значение по умолчанию <c>true</c> — прежнее поведение для
    /// существующих вызовов.
    /// </param>
    public readonly record struct Inputs(
        bool CompositionEnabled,
        bool RemoteSession,
        bool OsRoundsWindows,
        bool Maximized,
        bool SystemFrame,
        bool FrameOptOut,
        bool DwmDoNotRound,
        bool HasOwnChrome,
        bool WindowShown = true);

    /// <summary>
    /// Единое решение режима окна (issue #195/#206, цикл 1.0.2.8). Для каждой среды
    /// возвращает ровно один режим — «авторитет» формы окна:
    /// <list type="bullet">
    /// <item><see cref="WindowBackdropMode.DwmRounded"/> — локальная Windows 11 с
    /// композицией (не RDP/ICA), DWM не сообщил «не скруглять»: DWM физически
    /// клипует окно и даёт антиалиасинг/системное ребро, регион HWND выключен;</item>
    /// <item><see cref="WindowBackdropMode.OwnRounded"/> — удалённый/ICA-сеанс,
    /// Windows 10, выключенная композиция или DWM «не скруглять»: форму физически
    /// задаёт регион HWND (непрозрачный фон окна обрезан регионом — нет «заливки»);</item>
    /// <item><see cref="WindowBackdropMode.Square"/> — прямые углы (maximized,
    /// системная рамка, opt-out, нет своего каркаса).</item>
    /// </list>
    /// <para>
    /// Это «правило физического клипа» (issue #195-A): ровно один авторитет формы на
    /// окно; в удалённом/неизвестном сеансе — регион (физически обрезает HWND), локально
    /// на Windows 11 — DWM (антиалиасинг). Решение детерминировано и не перерешается на
    /// геометрических событиях (см. design-195-206-1.0.2.8 §3).
    /// </para>
    /// </summary>
    public static WindowBackdropMode Resolve(Inputs inputs)
    {
        // 1. Прямые углы: развёрнутое окно, системная рамка или отказ от рамки.
        if (inputs.Maximized || inputs.SystemFrame || inputs.FrameOptOut)
            return WindowBackdropMode.Square;

        // 2. Нет своего каркаса — не «угадываем» скругление.
        if (!inputs.HasOwnChrome)
            return WindowBackdropMode.Square;

        // 3. Авторитет формы — ФИЗИЧЕСКИЙ КЛИП (issue #195-A, цикл 1.0.2.8).
        //    DWM гарантированно физически клипует окно по системному скруглению
        //    ТОЛЬКО локально (не RDP/ICA) на Windows 11 с включённой композицией и
        //    без «не скруглять». В удалённом сеансе клиент RDP не клипует окно по
        //    системному скруглению — прямоугольный непрозрачный фон заливал бы углы
        //    («заливка», X1/X2/X3). Поэтому там авторитет — РЕГИОН HWND (OwnRounded),
        //    и решение детерминировано (фактическое состояние DWM в удалённом сеансе
        //    недостоверно). Состояние DWM достоверно только у ПОКАЗАННОГО окна — до
        //    показа DWMWCS_DO_NOT_ROUND (часто у невидимого окна) игнорируется.
        bool dwmDoNotRound = inputs.WindowShown && inputs.DwmDoNotRound;
        bool dwmClips = inputs.CompositionEnabled && inputs.OsRoundsWindows
            && !inputs.RemoteSession && !dwmDoNotRound;
        if (dwmClips)
            return WindowBackdropMode.DwmRounded;

        // 4. Иначе форму окна задаёт регион HWND (RDP/ICA, Win10, композиция off,
        //    DWM «не скруглять»).
        return WindowBackdropMode.OwnRounded;
    }

    /// <summary>
    /// Issue #195-D (цикл 1.0.2.8): нужно ли просить DWM применить системное скругление
    /// (<c>DWMWCP_ROUND</c>) — единая точка решения для <c>ApplyCornerPreference</c>.
    /// Истинно:
    /// <list type="bullet">
    /// <item>в <see cref="WindowBackdropMode.DwmRounded"/> (локальная Windows 11 — форму
    /// даёт DWM; системный радиус и антиалиасинг);</item>
    /// <item>в <see cref="WindowBackdropMode.OwnRounded"/> в УДАЛЁННОМ сеансе на
    /// Windows 11 с композицией — best-effort антиалиасинг кромки региона: там, где
    /// клиент RDP умеет сглаживать системное скругление, кромка сглаживается; регион
    /// всё равно физически обрезает окно (нет «заливки»).</item>
    /// </list>
    /// На Windows 10 / выключенной композиции / прямых углах — <c>DWMWCP_DONOTROUND</c>
    /// (DWM не дорисовывает второй арк поверх региона — лечит X4).
    /// </summary>
    public static bool RequiresDwmCornerRounding(Inputs inputs)
    {
        if (inputs.Maximized || inputs.SystemFrame || inputs.FrameOptOut || !inputs.HasOwnChrome)
            return false;
        if (!inputs.CompositionEnabled || !inputs.OsRoundsWindows)
            return false;
        // Локально: DWM-авторитет учитывает «не скруглять» показанного окна.
        if (!inputs.RemoteSession)
            return !(inputs.WindowShown && inputs.DwmDoNotRound);
        // Удалённый сеанс: best-effort AA (регион всё равно физически клипует окно).
        return true;
    }

    /// <summary>
    /// Нужно ли обрезать HWND по скруглённому прямоугольнику (регион <c>SetWindowRgn</c>):
    /// только в режиме <see cref="WindowBackdropMode.OwnRounded"/> (скругление своими
    /// средствами). В <see cref="WindowBackdropMode.DwmRounded"/> регион ломал бы системную
    /// тень, в <see cref="WindowBackdropMode.Square"/> углы прямые.
    /// </summary>
    public static bool RequiresWindowRegion(WindowBackdropMode mode)
        => mode == WindowBackdropMode.OwnRounded;

    /// <summary>
    /// Разрешён ли системный backdrop (acrylic/mica) для режима (цикл 1.0.2.6, issue
    /// #195-C). Теперь backdrop запрещён ВСЕГДА: фон окна WPF непрозрачен (= подложке
    /// темы), а прямоугольный слой DWM за системным скруглением давал «закраску» в углах
    /// и «растягивался» при ресайзе (H1/F/#206). Метод сохранён как единая точка решения
    /// режима окна (вызывается <c>ApplySystemBackdrop</c>), поэтому всегда возвращает
    /// <c>false</c> — DWM получает <c>DWMSBT_NONE</c> во всех режимах.
    /// </summary>
    public static bool AllowsSystemBackdrop(WindowBackdropMode mode)
        => false;

    /// <summary>
    /// Обязан ли фон окна быть непрозрачным (= подложке темы) для режима. Цикл 1.0.2.4:
    /// фон непрозрачен ВСЕГДА — окно WPF не многослойное, прозрачные пиксели не
    /// композитятся, а непрокрашенный угол показывается как «заливка» (H1/H3).
    /// </summary>
    public static bool RequiresOpaqueWindowBackground(WindowBackdropMode mode)
        => true;
}
