#if WINDOWS
using System.Windows;

namespace Workspace1C.Controls;

/// <summary>
/// Issue #196 (п.2): присоединённое свойство <see cref="CanCollapseProperty"/> для
/// <c>Expander</c>. Если группа одна (создание пустой файловой базы), сворачивать
/// её не нужно — свойство ставится в <c>false</c>, и шаблон
/// <c>GroupExpanderStyle</c> скрывает «+»/«−» и отключает кнопку-заголовок: группа
/// всегда развёрнута, содержимое нельзя скрыть.
/// </summary>
public static class ExpanderExtensions
{
    /// <summary>
    /// <c>true</c> (по умолчанию) — группа сворачиваемая; <c>false</c> — группа
    /// всегда развёрнута и не сворачивается (скрыт символ сворачивания).
    /// </summary>
    public static readonly DependencyProperty CanCollapseProperty =
        DependencyProperty.RegisterAttached(
            "CanCollapse",
            typeof(bool),
            typeof(ExpanderExtensions),
            new FrameworkPropertyMetadata(true));

    /// <summary>Получить значение <see cref="CanCollapseProperty"/>.</summary>
    public static bool GetCanCollapse(DependencyObject obj) => (bool)obj.GetValue(CanCollapseProperty);

    /// <summary>Задать значение <see cref="CanCollapseProperty"/>.</summary>
    public static void SetCanCollapse(DependencyObject obj, bool value) =>
        obj.SetValue(CanCollapseProperty, value);
}
#endif
