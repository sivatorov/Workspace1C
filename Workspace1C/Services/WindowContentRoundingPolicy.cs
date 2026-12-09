using System;

namespace Workspace1C;

/// <summary>
/// Issue #195 (уточнение «Края окна 2»): единая политика скругления собственного
/// содержимого окон — <b>главного и дочерних (модальных) одинаково</b> — и
/// прозрачности фона окна под этим скруглением.
/// <para>
/// Раньше главное окно WPF не считалось окном с собственным скруглённым содержимым
/// (у него нет контейнера содержимого <c>contentHost</c>, который создаётся для
/// диалогов), поэтому на системах, где DWM не скругляет окно (Windows 10/RDP,
/// отключённое скругление), главное окно оставалось <b>квадратным</b>, а дочерние —
/// скруглёнными. Кроме того, фон самого окна делался непрозрачным, когда скругление
/// рисовал DWM: если DWM заявлял скругление, но фактически окно не клиповал, в углах
/// за круглой рамкой просвечивала непрозрачная прямоугольная подложка.
/// </para>
/// <para>
/// Политика не зависит от UI-платформы (только логические флаги), поэтому покрыта
/// юнит-тестами и используется как единый источник истины и WPF-окном
/// (<c>WindowChromeHelper</c>), и Avalonia-слоем (<c>MainWindow.Avalonia.cs</c>,
/// <c>ModalWindowBase.cs</c>). Радиус совпадает с общей константой
/// <see cref="WindowSizeMath.DefaultContentCornerRadius"/>, которую уже используют
/// обе платформы, поэтому главное и дочерние окна скруглены одинаково.
/// </para>
/// </summary>
public static class WindowContentRoundingPolicy
{
    /// <summary>
    /// Радиус скругления собственного содержимого окна (DIP). Возвращает общую
    /// константу <see cref="WindowSizeMath.DefaultContentCornerRadius"/>, когда окно
    /// рисует собственную безрамковую шапку с прозрачной подложкой; во всех остальных
    /// случаях — 0 (прямые углы):
    /// <list type="bullet">
    /// <item><paramref name="systemFrame"/> — окно использует системную рамку Windows
    /// (собственного скругления нет);</item>
    /// <item><paramref name="opaqueMode"/> — окно работает в непрозрачном режиме
    /// (X11 без композитора/виртуализация, issue #153): скруглённая подложка оставляла
    /// бы в углах непрозрачную заливку окна — «белые треугольники»;</item>
    /// <item><paramref name="maximized"/> — развёрнутое окно прилегает к краям экрана,
    /// углы прямые (как и у DWM);</item>
    /// <item><paramref name="ownChrome"/> — у окна вообще есть собственный каркас.</item>
    /// </list>
    /// </summary>
    public static double ResolveRadius(
        bool ownChrome, bool systemFrame, bool opaqueMode, bool maximized)
    {
        if (!ownChrome || systemFrame || opaqueMode || maximized)
            return 0;
        return WindowSizeMath.DefaultContentCornerRadius;
    }

    /// <summary>
    /// Клипуется ли содержимое окна по СКРУГЛЁННОМУ контуру
    /// (<c>RectangleGeometry</c>), а не по прямоугольнику. В развёрнутом окне и при
    /// прямых углах (<paramref name="radius"/> <= 0) клип не нужен — содержимое и
    /// так прямоугольное.
    /// </summary>
    public static bool ShouldClipContent(double radius, bool maximized)
        => !maximized && radius > 0;

    /// <summary>
    /// Обязан ли фон самого окна быть прозрачным, чтобы за круглой рамкой в четырёх
    /// углах ничего не рисовалось. true, пока окно рисует собственное скруглённое
    /// содержимое (<paramref name="radius"/> > 0) И среда композитит прозрачные
    /// пиксели: непрозрачная подложка темы переносится на контейнер содержимого,
    /// обрезанный по скруглению, а фон окна становится прозрачным.
    /// <para>
    /// Issue #195 «Края окна 2» (регресс 1.0.1.169 → исправление 1.0.1.170):
    /// прозрачный фон окна допустим ТОЛЬКО там, где пиксели действительно
    /// композитятся (локальная Windows 11 с системным скруглением DWM, Avalonia с
    /// композитором). В средах без композиции (RDP, системная рамка, непрозрачный
    /// режим X11/виртуализация) прозрачные пиксели не отрисовываются и дают «заливку»
    /// за скруглением (чёрную у главного окна, белую у дочернего). Там фон окна
    /// обязан быть НЕПРОЗРАЧНЫМ и равным подложке темы, поэтому рассинхрон региона
    /// HWND/клипа становится невидимым. Отмена учёта <paramref name="remoteSession"/>
    /// в 1.0.1.169 вернула H1/H3 — параметры среды восстановлены.
    /// </para>
    /// </summary>
    /// <param name="radius">Радиус собственного скругления содержимого (DIP).</param>
    /// <param name="remoteSession">Сеанс удалённого рабочего стола (RDP/ICA).</param>
    /// <param name="systemFrame">Окно использует системную рамку (собственного скругления нет).</param>
    /// <param name="opaqueMode">Непрозрачный режим окна (X11 без композитора/виртуализация).</param>
    /// <param name="compositorGuaranteesTransparency">
    /// Гарантирует ли платформа, что прозрачные пиксели окна реально композитятся
    /// (issue #195/#206, цикл 1.0.2.3). Для WPF-окна (<c>AllowsTransparency == false</c>)
    /// это ВСЕГДА <c>false</c>: окно не многослойное, непрокрашенный угол показывается
    /// как «заливка». Для Avalonia с композитором (Wayland) — <c>true</c>.
    /// </param>
    public static bool ShouldWindowBackgroundBeTransparent(
        double radius, bool remoteSession, bool systemFrame, bool opaqueMode,
        bool compositorGuaranteesTransparency)
        => radius > 0 && !remoteSession && !systemFrame && !opaqueMode
           && compositorGuaranteesTransparency;

    /// <summary>
    /// Перегрузка для WPF-путей: платформа (<c>AllowsTransparency == false</c>) прозрачность
    /// НЕ гарантирует, поэтому фон окна всегда непрозрачен (<c>compositorGuaranteesTransparency:
    /// false</c>). Сохранена для совместимости существующих вызовов (issue #195/#206, 1.0.2.3).
    /// </summary>
    public static bool ShouldWindowBackgroundBeTransparent(
        double radius, bool remoteSession, bool systemFrame, bool opaqueMode)
        => ShouldWindowBackgroundBeTransparent(
            radius, remoteSession, systemFrame, opaqueMode,
            compositorGuaranteesTransparency: false);

    /// <summary>
    /// Перегрузка для вызовов, которым достаточно флага удалённого сеанса
    /// (<paramref name="remoteSession"/>): делегирует в полную политику с
    /// <c>systemFrame: false, opaqueMode: false</c> и WPF-семантикой (прозрачность не
    /// гарантирована). Сохранена для совместимости существующих вызовов.
    /// </summary>
    public static bool ShouldWindowBackgroundBeTransparent(double radius, bool remoteSession = false)
        => ShouldWindowBackgroundBeTransparent(
            radius, remoteSession, systemFrame: false, opaqueMode: false,
            compositorGuaranteesTransparency: false);

    /// <summary>
    /// Обязан ли <b>самый внешний непрозрачный слой</b> окна (фон окна либо его
    /// корневой контейнер содержимого — <c>contentHost</c> у диалогов WPF,
    /// <c>RootContentHost</c> у главного окна, «стеклянный» корень Avalonia) быть
    /// обрезан по <b>скруглённому</b> контуру, а не по прямоугольнику (issue #195).
    /// <para>
    /// Это ключевой предикат настоящей причины «белой непрозрачной заливки в четырёх
    /// углах»: <c>ClipToBounds</c> и обычный прямоугольный клип обрезают слой по
    /// прямоугольнику HWND, поэтому непрозрачная подложка темы заливает весь
    /// прямоугольник, а скруглённая рамка лишь «рисуется поверх» — за ней в углах
    /// остаётся подложка (в светлой теме — «белая»). Клип обязан лежать на самом
    /// внешнем непрозрачном слое, а не только на внутреннем контейнере содержимого.
    /// </para>
    /// <para>
    /// Предикат платформенно-независим (только логические флаги) и является единым
    /// источником истины для обеих платформ — WPF (<c>WindowChromeHelper</c>) и
    /// Avalonia (<c>MainWindow.Avalonia.cs</c>, <c>ModalWindowBase.cs</c>). В
    /// развёрнутом окне и при прямых углах (<paramref name="radius"/> <= 0) слой
    /// прямоугольный — клип не нужен.
    /// </para>
    /// </summary>
    /// <param name="radius">Радиус собственного скругления содержимого (DIP).</param>
    /// <param name="maximized">Окно развёрнуто (углы прямые, как и у DWM).</param>
    public static bool ShouldClipOutermostOpaqueLayer(double radius, bool maximized)
        => ShouldClipContent(radius, maximized);

    /// <summary>
    /// Углы скругления слоя окна (issue #195 «Края окна 2», уточнение 1.0.1.166): какие
    /// из четырёх углов обязаны быть скруглены у рамки, клипа и подложки слоя.
    /// <para>
    /// Позволяет одним значением выразить правило «шапка — только верхние углы,
    /// содержимое — только нижние, самый внешний непрозрачный слой — все четыре
    /// (контур рамки)» и покрыть его юнит-тестами. Именно это устраняет «двойное
    /// скругление внизу заголовка» (H2) и «белую заливку за границей подчинённых окон»
    /// (H3): каждый слой скругляет ровно свои углы, а не все четыре.
    /// </para>
    /// </summary>
    [Flags]
    public enum RoundedCorners
    {
        None = 0,
        TopLeft = 1,
        TopRight = 2,
        BottomRight = 4,
        BottomLeft = 8,
        /// <summary>Верхние углы (шапка окна).</summary>
        Top = TopLeft | TopRight,
        /// <summary>Нижние углы (содержимое/тело окна).</summary>
        Bottom = BottomRight | BottomLeft,
        /// <summary>Все четыре угла (контур рамки/самого внешнего слоя).</summary>
        All = Top | Bottom
    }

    /// <summary>Роль слоя окна в скруглении (issue #195).</summary>
    public enum WindowRoundingLayer
    {
        /// <summary>
        /// Самый внешний непрозрачный слой (подложка темы + скруглённый клип):
        /// совпадает с контуром видимой рамки — все четыре угла.
        /// </summary>
        Outermost,
        /// <summary>Полоса заголовка — только верхние углы (низ заголовка прямой, H2).</summary>
        Header,
        /// <summary>Содержимое (тело окна) — только нижние (внешние) углы.</summary>
        Content
    }

    /// <summary>
    /// Углы, которые обязан скруглять слой окна (issue #195): шапка — только верхние,
    /// содержимое — только нижние, самый внешний непрозрачный слой — все четыре (контур
    /// рамки). Единый источник истины для WPF (<c>WindowChromeHelper</c>) и Avalonia;
    /// платформенно-независим и покрыт юнит-тестами.
    /// </summary>
    public static RoundedCorners ResolveLayerCorners(WindowRoundingLayer layer) => layer switch
    {
        WindowRoundingLayer.Header => RoundedCorners.Top,
        WindowRoundingLayer.Content => RoundedCorners.Bottom,
        _ => RoundedCorners.All
    };

    /// <summary>
    /// Углы, которые обязан скруглять КЛИП слоя (issue #195): пока окно рисует
    /// собственное скругление (<paramref name="radius"/> > 0) и не развёрнуто —
    /// все четыре угла контура рамки; иначе клип прямоугольный
    /// (<see cref="RoundedCorners.None"/>). Единая точка решения для WPF и Avalonia.
    /// </summary>
    /// <param name="radius">Радиус собственного скругления содержимого (DIP).</param>
    /// <param name="maximized">Окно развёрнуто (углы прямые).</param>
    public static RoundedCorners ResolveClipCorners(double radius, bool maximized)
        => ShouldClipContent(radius, maximized) ? RoundedCorners.All : RoundedCorners.None;

    /// <summary>
    /// Углы скругления КЛИПА слоя окна (issue #195 «Края окна 2», уточнение 1.0.1.170):
    /// единая точка решения для трёх слоёв — самого внешнего непрозрачного
    /// (<see cref="WindowRoundingLayer.Outermost"/> → <see cref="ResolveClipCorners"/>:
    /// все четыре угла контура рамки, пока рисуется скругление), шапки
    /// (<see cref="WindowRoundingLayer.Header"/> → только верхние углы) и содержимого
    /// (<see cref="WindowRoundingLayer.Content"/> → только нижние). Гарантирует, что у
    /// главного окна и диалогов шапка клипуется одинаково — только по верхним углам (H2),
    /// а охватывающий слой — по контуру рамки.
    /// </summary>
    /// <param name="layer">Роль слоя окна.</param>
    /// <param name="radius">Радиус собственного скругления содержимого (DIP).</param>
    /// <param name="maximized">Окно развёрнуто (углы прямые).</param>
    public static RoundedCorners ResolveLayerClipCorners(
        WindowRoundingLayer layer, double radius, bool maximized) => layer switch
    {
        WindowRoundingLayer.Header => ResolveLayerCorners(WindowRoundingLayer.Header),
        WindowRoundingLayer.Content => ResolveLayerCorners(WindowRoundingLayer.Content),
        _ => ResolveClipCorners(radius, maximized)
    };
}
