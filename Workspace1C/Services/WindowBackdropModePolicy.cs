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
/// Чистая политика режима окна (issue #195/#206, цикл 1.0.2.3). Входы — только логические
/// флаги (без UI/Win32), поэтому решение детерминированно тестируется без реальной
/// Windows-сессии. Правила (по приоритету):
/// <list type="number">
/// <item><see cref="WindowBackdropMode.Square"/> — развёрнутое окно, системная рамка или
/// отказ от собственной рамки (<c>ShowWindowFrame=false</c>);</item>
/// <item><see cref="WindowBackdropMode.DwmRounded"/> — композиция включена, ОС скругляет
/// окна (Windows 11), не RDP и DWM не сообщил «не скруглять»;</item>
/// <item><see cref="WindowBackdropMode.OwnRounded"/> — RDP/ICA, Windows 10, выключенная
/// композиция или DWM «не скруглять», но у окна есть собственный каркас;</item>
/// <item><see cref="WindowBackdropMode.Square"/> — иначе (нет собственного каркаса).</item>
/// </list>
/// </summary>
public static class WindowBackdropModePolicy
{
    /// <summary>
    /// Входы политики режима окна — только логические флаги среды (issue #195/#206).
    /// </summary>
    /// <param name="CompositionEnabled">Композиция DWM включена (DwmIsCompositionEnabled).</param>
    /// <param name="RemoteSession">Сеанс удалённого рабочего стола (RDP/ICA).</param>
    /// <param name="OsRoundsWindows">ОС скругляет углы обычных окон (Windows 11, build ≥ 22000).</param>
    /// <param name="Maximized">Окно развёрнуто (углы прямые).</param>
    /// <param name="SystemFrame">Окно использует системную рамку (своего скругления нет).</param>
    /// <param name="FrameOptOut">Окно отказалось от собственной видимой рамки/скругления.</param>
    /// <param name="DwmDoNotRound">DWM явно сообщил «не скруглять» (DWMWCS_DO_NOT_ROUND).</param>
    /// <param name="HasOwnChrome">У окна есть собственный каркас (рамка/контейнер содержимого).</param>
    public readonly record struct Inputs(
        bool CompositionEnabled,
        bool RemoteSession,
        bool OsRoundsWindows,
        bool Maximized,
        bool SystemFrame,
        bool FrameOptOut,
        bool DwmDoNotRound,
        bool HasOwnChrome);

    /// <summary>
    /// Единое решение режима окна (issue #195/#206). Для каждой среды возвращает ровно
    /// один режим — «авторитет» скругления и фона.
    /// </summary>
    public static WindowBackdropMode Resolve(Inputs inputs)
    {
        // 1. Прямые углы: развёрнутое окно, системная рамка или отказ от рамки.
        if (inputs.Maximized || inputs.SystemFrame || inputs.FrameOptOut)
            return WindowBackdropMode.Square;

        // 2. DWM сам скругляет окно и обрезает подложку (локальная Windows 11 с
        //    композицией): регион HWND не нужен, backdrop разрешён.
        if (inputs.CompositionEnabled && inputs.OsRoundsWindows
            && !inputs.RemoteSession && !inputs.DwmDoNotRound)
            return WindowBackdropMode.DwmRounded;

        // 3. Скругление рисуем сами (RDP/ICA, Windows 10, выключенная композиция,
        //    DWM «не скруглять»). Если своего каркаса нет — углы прямые.
        return inputs.HasOwnChrome ? WindowBackdropMode.OwnRounded : WindowBackdropMode.Square;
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
    /// Разрешён ли системный backdrop (acrylic/mica) для режима. Разрешён только в
    /// <see cref="WindowBackdropMode.DwmRounded"/>: DWM сам скругляет окно и обрезает
    /// подложку. В <see cref="WindowBackdropMode.OwnRounded"/> прямоугольная подложка DWM
    /// залила бы углы за нашей рамкой, в <see cref="WindowBackdropMode.Square"/> — фон
    /// непрозрачный прямоугольник.
    /// </summary>
    public static bool AllowsSystemBackdrop(WindowBackdropMode mode)
        => mode == WindowBackdropMode.DwmRounded;

    /// <summary>
    /// Обязан ли фон окна быть непрозрачным (= подложке темы) для режима. Прозрачность
    /// допустима только там, где её гарантирует композитор (<see cref="WindowBackdropMode.DwmRounded"/>);
    /// в <see cref="WindowBackdropMode.OwnRounded"/> и <see cref="WindowBackdropMode.Square"/>
    /// фон обязан быть непрозрачным (иначе непрокрашенный угол = «заливка», H1/H3).
    /// </summary>
    public static bool RequiresOpaqueWindowBackground(WindowBackdropMode mode)
        => mode != WindowBackdropMode.DwmRounded;
}
