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
/// 1.0.1.136 (уточнение 7OH: «на главной между кнопками явно больше, чем надо»):
/// горизонтальный промежуток между кнопками вынесен в
/// <see cref="WindowButtonSpacing"/>/<see cref="CompactWindowButtonSpacing"/> (0 —
/// кнопки стоят вплотную), а ширина кнопки уменьшена с 46 до 40 DIP (компакт 40 → 34),
/// чтобы видимый зазор вокруг подложки (<see cref="WindowButtonSideGap"/> = 5 DIP)
/// совпадал у главного и дочерних окон и не выглядел «раздутым». Высоты 44/38 и
/// вертикальное центрирование не менялись.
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
    /// и не зависящая от темы (issue #179). С 1.0.1.136 уменьшена с 46 до 40 DIP:
    /// при подложке <see cref="WindowButtonCircleDiameter"/> = 30 DIP видимый зазор
    /// вокруг круга составляет <see cref="WindowButtonSideGap"/> = 5 DIP и совпадает
    /// у главного и дочерних окон (уточнение 7OH про отступы между кнопками).
    /// Ширина, высота и диаметр подложки берутся из одного источника.
    /// </summary>
    public const double WindowButtonWidth = 40;

    /// <summary>
    /// Диаметр круглой подложки кнопки управления окном (DIP). Едина для главного
    /// окна и диалогов. Инвариант: не больше <see cref="WindowButtonWidth"/> и
    /// <see cref="WindowButtonHeight"/> — подложка всегда вписана в кнопку.
    /// </summary>
    public const double WindowButtonCircleDiameter = 30;

    /// <summary>Радиус подложки кнопки окна (половина диаметра) — для скруглений и масштаба.</summary>
    public const double WindowButtonCircleRadius = WindowButtonCircleDiameter / 2;

    /// <summary>
    /// Единый ВИДИМЫЙ размер глифа кнопок управления окном (DIP), одинаковый для WPF
    /// и Avalonia и для главного/дочерних окон. Раньше Avalonia рисовала глиф 16 DIP
    /// (<c>IconControl</c>), а WPF — 14 DIP, из-за чего визуальные промежутки между
    /// кнопками расходились (issue #194, п.3). Глиф центрируется в кнопке
    /// (<see cref="WindowButtonWidth"/>/<see cref="CompactWindowButtonWidth"/>),
    /// поэтому видимый зазор между соседними глифами равен
    /// <c>Width − GlyphSize</c> — как и зазор от последнего глифа до правого края
    /// (см. <see cref="WindowButtonRightInset"/>).
    /// </summary>
    public const double WindowButtonGlyphSize = 14;

    /// <summary>
    /// Видимый горизонтальный зазор вокруг подложки кнопки (DIP):
    /// (<see cref="WindowButtonWidth"/> − <see cref="WindowButtonCircleDiameter"/>) / 2.
    /// Одинаков у главного и дочерних окон; не больше разумного предела (≤ 6 DIP),
    /// поэтому кнопки не выглядят «разнесёнными» (уточнение 7OH, issue #179).
    /// </summary>
    public const double WindowButtonSideGap =
        (WindowButtonWidth - WindowButtonCircleDiameter) / 2;

    /// <summary>
    /// Горизонтальный промежуток между соседними кнопками управления окном (DIP).
    /// Единый источник для WPF и Avalonia: 0 — кнопки стоят вплотную, а видимый
    /// зазор даёт только <see cref="WindowButtonSideGap"/> вокруг подложки. Раньше
    /// диалоги Avalonia задавали локальный <c>Spacing = 2</c>, а главное окно — 0,
    /// из-за чего промежутки расходились (issue #179, уточнение 7OH).
    /// </summary>
    public const double WindowButtonSpacing = 0;

    /// <summary>
    /// Правый отступ группы кнопок управления окном от правого края полосы (DIP).
    /// Одинаков для главного окна и диалогов. Выведен из видимого глифа:
    /// <c>(<see cref="WindowButtonWidth"/> − <see cref="WindowButtonGlyphSize"/>) / 2</c>.
    /// <para>
    /// Обоснование (issue #194, п.3): кнопки стоят вплотную
    /// (<see cref="WindowButtonSpacing"/> = 0), а глиф центрирован в кнопке, поэтому
    /// видимый зазор между глифами равен <c>Width − GlyphSize</c>. Зазор от последнего
    /// глифа до правого края = <c>RightInset + (Width − GlyphSize) / 2</c>; при
    /// <c>RightInset = (Width − GlyphSize) / 2</c> он тоже равен <c>Width − GlyphSize</c>,
    /// то есть ВСЕ видимые горизонтальные промежутки совпадают.
    /// </para>
    /// </summary>
    public const double WindowButtonRightInset =
        (WindowButtonWidth - WindowButtonGlyphSize) / 2;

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
    /// с полосой и высотой кнопки (issue #179/#296). С 1.0.1.136 — 34 DIP
    /// (было 40), чтобы компактные кнопки главного и дочерних окон тоже стояли
    /// плотнее и одинаково.
    /// </summary>
    public const double CompactWindowButtonWidth = 34;

    /// <summary>
    /// Диаметр подложки кнопки окна в компактном режиме (DIP). Инвариант:
    /// не больше <see cref="CompactWindowButtonWidth"/> и <see cref="CompactWindowButtonHeight"/> —
    /// круг остаётся вписанным в кнопку и центрируется в компактной полосе.
    /// </summary>
    public const double CompactWindowButtonCircleDiameter = 24;

    /// <summary>
    /// Видимый горизонтальный зазор вокруг подложки компактной кнопки (DIP):
    /// (<see cref="CompactWindowButtonWidth"/> − <see cref="CompactWindowButtonCircleDiameter"/>) / 2.
    /// </summary>
    public const double CompactWindowButtonSideGap =
        (CompactWindowButtonWidth - CompactWindowButtonCircleDiameter) / 2;

    /// <summary>
    /// Горизонтальный промежуток между соседними кнопками окна в компактном режиме (DIP).
    /// Как и в обычном режиме — 0 (кнопки вплотную), см. <see cref="WindowButtonSpacing"/>.
    /// </summary>
    public const double CompactWindowButtonSpacing = 0;

    /// <summary>Боковой внутренний отступ полосы заголовка в компактном режиме (DIP).</summary>
    public const double CompactTitleBarSideInset = 8;

    /// <summary>
    /// Правый отступ группы кнопок окна в компактном режиме (DIP). Выведен из видимого
    /// глифа так же, как в обычном режиме:
    /// <c>(<see cref="CompactWindowButtonWidth"/> − <see cref="WindowButtonGlyphSize"/>) / 2</c>.
    /// Глиф единого размера, поэтому видимый зазор между компактными глифами
    /// (<c>CompactWidth − GlyphSize</c>) совпадает с зазором до правого края
    /// (<c>RightInset + (CompactWidth − GlyphSize) / 2</c>) — отступы не «прыгают»
    /// при включении компактного режима (issue #194, п.3).
    /// </summary>
    public const double CompactWindowButtonRightInset =
        (CompactWindowButtonWidth - WindowButtonGlyphSize) / 2;
}
