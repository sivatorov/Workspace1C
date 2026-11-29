namespace Workspace1C.Themes;

/// <summary>
/// Единый источник метрик собственной полосы заголовка окна и системных кнопок
/// (issue #179). Значения используются и WPF (<c>App.xaml</c>, <c>MainWindow.xaml</c>,
/// <c>WindowChromeHelper</c>), и Avalonia (<c>UiMetrics</c>,
/// <c>MainWindow.Avalonia</c>, <c>ModalWindowBase</c>).
/// <para>
/// 1.0.1.132 сделала полосу главного окна и диалогов одинаковой и низкой (34 DIP),
/// из-за чего кнопки «свернуть/развернуть/закрыть» главного окна обрезались по
/// вертикали, а диалоги стали визуально «тоньше» прежнего комфортного уровня.
/// В 1.0.1.133 высоты были разделены (главное окно выше дочерних), но пользователи
/// заметили остаточную разницу высот и смещения кнопок. В 1.0.1.134 высоты снова
/// выровнены: главное и дочерние окна используют одну и ту же высокую полосу
/// (<see cref="MainTitleBarHeight"/> = <see cref="ChildTitleBarHeight"/> = 44 DIP,
/// компакт 38), а кнопка (<see cref="WindowButtonHeight"/> = 34 DIP) ниже полосы,
/// поэтому центрируется и не обрезается на DPI 100/125/150 % и в компактном режиме.
/// </para>
/// <para>
/// Инварианты: <see cref="WindowButtonHeight"/> ≤ <see cref="ChildTitleBarHeight"/>
/// = <see cref="MainTitleBarHeight"/>; диаметр подложки не больше ширины и высоты
/// кнопки; правый зазор группы кнопок одинаков у всех окон и в обоих режимах
/// задаётся одной метрикой.
/// </para>
/// <para>
/// Файл собирается в обе платформенные сборки (без <c>#if</c>), чтобы метрики
/// нельзя было развести по платформам незаметно.
/// </para>
/// </summary>
public static class WindowChromeMetrics
{
    // ===================== Кнопки управления окном =====================

    /// <summary>
    /// Высота кнопки управления окном (DIP). Фиксирована и НЕ равна высоте полосы:
    /// полоса выше кнопки, поэтому кнопка центрируется и не обрезается на дробных
    /// DPI (125/150 %), где <c>Height</c> полосы и кнопки совпадали бы «в пиксель».
    /// </summary>
    public const double WindowButtonHeight = 34;

    /// <summary>
    /// Ширина кнопки управления окном (DIP), единая для главного окна и диалогов
    /// и не зависящая от темы (issue #179, 1.0.1.130). Ширина, высота и диаметр
    /// подложки берутся из одного источника, чтобы кнопки не выходили неквадратными.
    /// </summary>
    public const double WindowButtonWidth = 46;

    /// <summary>
    /// Диаметр круглой подложки кнопки управления окном (DIP). Едина для главного
    /// окна и диалогов. Инвариант: не больше <see cref="WindowButtonWidth"/> и
    /// <see cref="WindowButtonHeight"/> — подложка всегда вписана в кнопку.
    /// </summary>
    public const double WindowButtonCircleDiameter = 30;

    /// <summary>Радиус подложки кнопки окна (половина диаметра) — для скруглений и масштаба.</summary>
    public const double WindowButtonCircleRadius = WindowButtonCircleDiameter / 2;

    /// <summary>
    /// Правый отступ группы кнопок управления окном от правого края полосы (DIP).
    /// Одинаков для главного окна и диалогов — кнопки не «прилипают» к краю.
    /// </summary>
    public const double WindowButtonRightInset = 12;

    // ===================== Полоса заголовка =====================

    /// <summary>
    /// Высота полосы заголовка ГЛАВНОГО окна (DIP). Больше высоты кнопки
    /// (<see cref="WindowButtonHeight"/>) на вертикальные поля, поэтому кнопки
    /// «свернуть/развернуть/закрыть» видны целиком и центрированы (issue #179).
    /// </summary>
    public const double MainTitleBarHeight = 44;

    /// <summary>
    /// Высота полосы заголовка ДОЧЕРНИХ окон (DIP). С 1.0.1.134 равна
    /// <see cref="MainTitleBarHeight"/>: шапки главного и дочерних окон одинаковы,
    /// поэтому нет разницы ни в высоте полосы, ни в вертикальном смещении системных
    /// кнопок (issue #179). Кнопка <see cref="WindowButtonHeight"/> вписана с запасом.
    /// </summary>
    public const double ChildTitleBarHeight = MainTitleBarHeight;

    /// <summary>
    /// Размер шрифта заголовка окна (DIP), общий для главного и дочерних окон
    /// (issue #179): стиль подписи шапки больше не расходится — везде полужирный
    /// шрифт одного размера. В компактном режиме уменьшается пропорционально.
    /// </summary>
    public const double TitleBarFontSize = 13;

    /// <summary>
    /// Левый внутренний отступ полосы заголовка (DIP): от края окна до заголовка.
    /// </summary>
    public const double TitleBarLeftInset = 12;

    // ===================== Компактный режим =====================

    /// <summary>
    /// Высота полосы заголовка главного окна в компактном режиме (issue #296).
    /// Сжимается вместе с кнопками, но остаётся выше кнопки — обрезки нет.
    /// </summary>
    public const double CompactMainTitleBarHeight = 38;

    /// <summary>
    /// Высота полосы заголовка дочерних окон в компактном режиме (issue #296).
    /// С 1.0.1.134 равна <see cref="CompactMainTitleBarHeight"/>, чтобы компактные
    /// шапки главного и дочерних окон тоже совпадали (issue #179).
    /// </summary>
    public const double CompactChildTitleBarHeight = CompactMainTitleBarHeight;

    /// <summary>Высота кнопок управления окном в компактном режиме (DIP).</summary>
    public const double CompactWindowButtonHeight = 30;

    /// <summary>
    /// Ширина кнопки управления окном в компактном режиме (DIP). Сжимается вместе
    /// с полосой и высотой кнопки (issue #179/#296).
    /// </summary>
    public const double CompactWindowButtonWidth = 40;

    /// <summary>
    /// Диаметр подложки кнопки окна в компактном режиме (DIP). Инвариант:
    /// не больше <see cref="CompactWindowButtonWidth"/> и <see cref="CompactWindowButtonHeight"/> —
    /// круг остаётся вписанным в кнопку и центрируется в компактной полосе.
    /// </summary>
    public const double CompactWindowButtonCircleDiameter = 24;

    /// <summary>Боковой внутренний отступ полосы заголовка в компактном режиме (DIP).</summary>
    public const double CompactTitleBarSideInset = 8;

    /// <summary>
    /// Правый отступ группы кнопок окна в компактном режиме (DIP). Тот же боковой
    /// отступ, что и у полосы, — правый зазор не «прыгает» при включении компактного режима.
    /// </summary>
    public const double CompactWindowButtonRightInset = CompactTitleBarSideInset;
}
