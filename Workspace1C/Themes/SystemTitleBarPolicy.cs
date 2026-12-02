using Workspace1C.Models;

namespace Workspace1C.Themes;

/// <summary>
/// Единое правило выбора системной или собственной (тематизируемой) рамки окна
/// (issue #183). До 1.0.1.133 настройка <c>UseSystemTitleBar</c> применялась только
/// в Avalonia/Linux; WPF-версия всегда использовала собственный безрамковый
/// <c>WindowChrome</c>, поэтому галочка «Системный заголовок окна» на Windows ни на
/// что не влияла. Теперь правило одно для обеих платформ:
/// <list type="bullet">
/// <item>Windows: по умолчанию — собственная темизируемая шапка (с 1.0.1.146,
/// issue #194 п.3, #195 п.1), чтобы кнопки и скругление совпадали с Linux;
/// системная рамка включается явным выбором пользователя (галочка);</item>
/// <item>Linux/Avalonia: по умолчанию собственная безрамковая шапка
/// (<see cref="LinuxDefault"/>), системная рамка по галочке.</item>
/// </list>
/// <para>
/// Флаг <see cref="AppSettings.SystemTitleBarConfigured"/> отличает «настройка ещё
/// не задавалась» (старые файлы и новые профили) от явного выбора пользователя.
/// Без него значение <c>false</c> на Windows означало бы «собственная шапка» и
/// меняло бы внешний вид у всех после обновления.
/// </para>
/// <para>
/// 1.0.1.146 (issues #194 п.3, #195 п.1): значение по умолчанию на Windows изменено
/// на собственную темизируемую шапку — так главное и дочерние окна, а также Windows
/// и Linux используют ОДИН движок кнопок заголовка (40×34 DIP, зазор 0, отступ 13)
/// и одинаковое скругление углов. Раньше на Windows по умолчанию рисовалась
/// системная полоса ОС с кнопками ~46 DIP, и промежутки расходились с собственной
/// шапкой (совпадали лишь правый край и «крестик»). Системная рамка остаётся
/// доступной явным выбором пользователя (галочка «Системный заголовок окна»).
/// </para>
/// </summary>
public static class SystemTitleBarPolicy
{
    /// <summary>
    /// Значение по умолчанию на Windows: собственная темизируемая шапка (issue #194
    /// п.3, #195 п.1). Системная рамка включается явной настройкой пользователя.
    /// </summary>
    public const bool WindowsDefault = false;

    /// <summary>Значение по умолчанию на Linux/Avalonia: собственная безрамковая шапка.</summary>
    public const bool LinuxDefault = false;

    /// <summary>
    /// Действующее значение настройки. На Windows, пока пользователь не трогал
    /// галочку (<paramref name="explicitlyConfigured"/> = false), возвращается
    /// <see cref="WindowsDefault"/> (собственная шапка, 1.0.1.146). На остальных
    /// платформах — сохранённое значение без изменений.
    /// </summary>
    public static bool ResolveEffective(bool storedUseSystemTitleBar, bool explicitlyConfigured, bool isWindows)
    {
        if (isWindows && !explicitlyConfigured)
            return WindowsDefault;
        return storedUseSystemTitleBar;
    }

    /// <summary>
    /// Действующее значение по настройкам профиля. <paramref name="settings"/> = null
    /// (настройки ещё не загружены) трактуется как платформенное значение по умолчанию:
    /// системная рамка на Windows, собственная шапка на Linux/Avalonia.
    /// </summary>
    public static bool ResolveEffective(AppSettings? settings, bool isWindows)
    {
        if (settings is null)
            return isWindows ? WindowsDefault : LinuxDefault;
        return ResolveEffective(settings.UseSystemTitleBar, settings.SystemTitleBarConfigured, isWindows);
    }

    /// <summary>
    /// Фиксирует явный выбор пользователя: значение настройки и признак «задано»,
    /// чтобы при следующем запуске оно не перекрывалось платформенным дефолтом.
    /// </summary>
    public static void Configure(AppSettings settings, bool useSystemTitleBar)
    {
        settings.UseSystemTitleBar = useSystemTitleBar;
        settings.SystemTitleBarConfigured = true;
    }

    /// <summary>
    /// План оформления окна по действующему значению настройки. Чистая функция —
    /// используется WPF-главным окном, chrome-хелпером дочерних окон и тестами:
    /// при системной рамке собственная шапка скрыта и <c>WindowChrome</c> не
    /// навешивается; при собственной — <c>WindowChrome</c> и полоса заголовка
    /// высотой из общих метрик (<see cref="WindowChromeMetrics.ChildTitleBarHeight"/>,
    /// с 1.0.1.134 равной высоте полосы главного окна — issue #179).
    /// <para>
    /// <see cref="WindowChromePlan.CaptionHeight"/> — высота собственной полосы
    /// заголовка (метрика). В WPF-главном окне <c>WindowChrome.CaptionHeight</c>
    /// остаётся 0: перетаскивание и двойной клик обрабатываются вручную
    /// (<c>OnTopBar_MouseLeftButtonDown</c>), иначе кнопки шапки перестали бы
    /// получать клики.
    /// </para>
    /// </summary>
    public static WindowChromePlan CreatePlan(bool useSystemTitleBar)
    {
        return useSystemTitleBar
            ? new WindowChromePlan(
                UseSystemTitleBar: true,
                ShowCustomTitleBar: false,
                AttachWindowChrome: false,
                CaptionHeight: 0)
            : new WindowChromePlan(
                UseSystemTitleBar: false,
                ShowCustomTitleBar: true,
                AttachWindowChrome: true,
                CaptionHeight: WindowChromeMetrics.ChildTitleBarHeight);
    }
}

/// <summary>
/// Решение об оформлении окна (issue #183): системная рамка или собственная шапка.
/// </summary>
/// <param name="UseSystemTitleBar">Используется стандартная системная рамка Windows.</param>
/// <param name="ShowCustomTitleBar">Показывать собственную полосу заголовка.</param>
/// <param name="AttachWindowChrome">Навешивать WPF <c>WindowChrome</c> (безрамковый режим).</param>
/// <param name="CaptionHeight">Высота собственной полосы заголовка в DIP из общих метрик (0 для системной рамки).</param>
public readonly record struct WindowChromePlan(
    bool UseSystemTitleBar,
    bool ShowCustomTitleBar,
    bool AttachWindowChrome,
    double CaptionHeight);
