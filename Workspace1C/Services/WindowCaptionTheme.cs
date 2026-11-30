namespace Workspace1C;

/// <summary>
/// Issue #179: чистая политика тёмного системного заголовка окна. DWM рисует
/// системную рамку независимо от темы приложения, поэтому в тёмной теме заголовок
/// оставался белым. Тёмный заголовок нужен только когда:
/// <list type="bullet">
/// <item>активна тёмная тема приложения;</item>
/// <item>окно использует системную рамку (при собственной безрамковой шапке
/// системного заголовка нет).</item>
/// </list>
/// Политика не зависит от UI-платформы и покрыта юнит-тестами; применение
/// DWM-атрибута — в <c>WindowChromeHelper</c> (Windows/WPF).
/// </summary>
public static class WindowCaptionTheme
{
    /// <summary>
    /// Нужно ли включать тёмный системный заголовок
    /// (<c>DWMWA_USE_IMMERSIVE_DARK_MODE</c>).
    /// </summary>
    /// <param name="darkTheme">Активна тёмная тема приложения.</param>
    /// <param name="systemFrameEnabled">Окно использует системную рамку Windows.</param>
    public static bool ShouldUseDarkCaption(bool darkTheme, bool systemFrameEnabled)
        => darkTheme && systemFrameEnabled;

    /// <summary>
    /// Значение атрибута для DWM: 1 — тёмный заголовок, 0 — светлый (сброс).
    /// </summary>
    public static int ResolveAttributeValue(bool darkTheme, bool systemFrameEnabled)
        => ShouldUseDarkCaption(darkTheme, systemFrameEnabled) ? 1 : 0;
}
