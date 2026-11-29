using Workspace1C.Models;

namespace Workspace1C.Themes;

/// <summary>
/// Единое правило выбора системной или собственной (тематизируемой) рамки окна
/// (issue #183). До 1.0.1.133 настройка <c>UseSystemTitleBar</c> применялась только
/// в Avalonia/Linux; WPF-версия всегда использовала собственный безрамковый
/// <c>WindowChrome</c>, поэтому галочка «Системный заголовок окна» на Windows ни на
/// что не влияла. Теперь правило одно для обеих платформ:
/// <list type="bullet">
/// <item>Windows: по умолчанию — стандартная системная рамка (<see cref="WindowsDefault"/>),
/// чтобы существующие пользователи не увидели изменения внешнего вида; собственная
/// шапка включается только явным решением пользователя (галочка снята);</item>
/// <item>Linux/Avalonia: прежнее поведение сохранено — по умолчанию собственная
/// безрамковая шапка (<see cref="LinuxDefault"/>), системная рамка по галочке.</item>
/// </list>
/// <para>
/// Флаг <see cref="AppSettings.SystemTitleBarConfigured"/> отличает «настройка ещё
/// не задавалась» (старые файлы и новые профили) от явного выбора пользователя.
/// Без него значение <c>false</c> на Windows означало бы «собственная шапка» и
/// меняло бы внешний вид у всех после обновления.
/// </para>
/// </summary>
public static class SystemTitleBarPolicy
{
    /// <summary>Значение по умолчанию на Windows: стандартная системная рамка.</summary>
    public const bool WindowsDefault = true;

    /// <summary>Значение по умолчанию на Linux/Avalonia: собственная безрамковая шапка.</summary>
    public const bool LinuxDefault = false;

    /// <summary>
    /// Действующее значение настройки. На Windows, пока пользователь не трогал
    /// галочку (<paramref name="explicitlyConfigured"/> = false), возвращается
    /// <see cref="WindowsDefault"/> (системная рамка). На остальных платформах —
    /// сохранённое значение без изменений.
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
