using Workspace1C.Models;

namespace Workspace1C.Themes;

/// <summary>
/// Полный набор метрик кнопок управления окном (ширина, высота, диаметр подложки,
/// видимый зазор, промежуток, правый отступ, размер глифа, высота и боковой отступ
/// полосы заголовка) в ОДНОМ месте — для обычного и компактного режимов.
/// <para>
/// Issues #194/#195 (1.0.1.147): раньше главное окно (WPF, разметка <c>MainWindow.xaml</c>)
/// и дочерние окна (<c>WindowChromeHelper</c> — WPF, <c>ModalWindowBase</c> — Avalonia)
/// брали метрики по отдельности, и в компактном режиме они расходились: у главного
/// окна кнопки оставались 40×34 (замена <c>Style</c> в
/// <c>MainWindow.UpdateTitleBarAppearance</c> снимала XAML-триггеры компактности),
/// а у дочерних становились 34×30. Теперь и главное, и дочерние окна, WPF и Avalonia,
/// берут размеры из одной политики — расхождение невозможно по построению.
/// </para>
/// <para>
/// Файл собирается в обе платформенные сборки (без <c>#if</c>), чтобы метрики нельзя
/// было развести по платформам незаметно. Значения выводятся из
/// <see cref="WindowChromeMetrics"/> — единого источника констант.
/// </para>
/// </summary>
public readonly record struct WindowButtonMetricSet(
    bool Compact,
    double Width,
    double Height,
    double CircleDiameter,
    double CircleRadius,
    double SideGap,
    double Spacing,
    double RightInset,
    double GlyphSize,
    double TitleBarHeight,
    double TitleBarSideInset);

/// <summary>
/// Единая политика метрик кнопок управления окном и скругления их подложки.
/// Используется и WPF, и Avalonia, и главным, и дочерними окнами.
/// </summary>
public static class WindowButtonMetricsPolicy
{
    /// <summary>
    /// Метрики кнопок окна для обычного (<paramref name="compact"/> = false) или
    /// компактного режима. Главное и дочерние окна получают ОДИН и тот же набор —
    /// отличие только в количестве кнопок (3/2/1), но не в их геометрии.
    /// </summary>
    public static WindowButtonMetricSet Resolve(bool compact)
    {
        if (compact)
        {
            var diameter = WindowChromeMetrics.CompactWindowButtonCircleDiameter;
            return new WindowButtonMetricSet(
                Compact: true,
                Width: WindowChromeMetrics.CompactWindowButtonWidth,
                Height: WindowChromeMetrics.CompactWindowButtonHeight,
                CircleDiameter: diameter,
                CircleRadius: diameter / 2,
                SideGap: WindowChromeMetrics.CompactWindowButtonSideGap,
                Spacing: WindowChromeMetrics.CompactWindowButtonSpacing,
                RightInset: WindowChromeMetrics.CompactWindowButtonRightInset,
                GlyphSize: WindowChromeMetrics.WindowButtonGlyphSize,
                TitleBarHeight: WindowChromeMetrics.CompactChildTitleBarHeight,
                TitleBarSideInset: WindowChromeMetrics.CompactTitleBarSideInset);
        }

        var normalDiameter = WindowChromeMetrics.WindowButtonCircleDiameter;
        return new WindowButtonMetricSet(
            Compact: false,
            Width: WindowChromeMetrics.WindowButtonWidth,
            Height: WindowChromeMetrics.WindowButtonHeight,
            CircleDiameter: normalDiameter,
            CircleRadius: normalDiameter / 2,
            SideGap: WindowChromeMetrics.WindowButtonSideGap,
            Spacing: WindowChromeMetrics.WindowButtonSpacing,
            RightInset: WindowChromeMetrics.WindowButtonRightInset,
            GlyphSize: WindowChromeMetrics.WindowButtonGlyphSize,
            TitleBarHeight: WindowChromeMetrics.ChildTitleBarHeight,
            TitleBarSideInset: WindowChromeMetrics.TitleBarLeftInset);
    }

    /// <summary>
    /// Радиус скругления подложки кнопок окна по стилю темы (issue #195):
    /// Fluent/Material/MacOS/Glass — круг (15), Minimal — мягкий квадрат (4),
    /// Classic/WindowsXp — 0 (прямоугольник). Единая точка для обеих платформ,
    /// чтобы «квадратная подсветка» не возвращалась.
    /// </summary>
    public static double ResolveCornerRadius(WindowButtonStyle style)
        => ThemeFeatureMap.ButtonMetrics(style).CornerRadius;

    /// <summary>
    /// Радиус подсветки, ограниченный половиной диаметра подложки: подложка всегда
    /// вписана в кнопку и не выходит за свои границы.
    /// </summary>
    public static double ResolveCornerRadius(WindowButtonStyle style, bool compact)
    {
        var metrics = Resolve(compact);
        return System.Math.Min(ResolveCornerRadius(style), metrics.CircleRadius);
    }

    /// <summary>Есть ли у стиля ненулевое скругление подсветки (Fluent/Minimal — да).</summary>
    public static bool HasRoundedHighlight(WindowButtonStyle style)
        => ResolveCornerRadius(style) > 0;
}
