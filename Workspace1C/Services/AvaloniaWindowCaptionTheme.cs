#if LINUX
using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Workspace1C.Themes;

namespace Workspace1C;

/// <summary>
/// Issue #179: Avalonia-путь применения цветов системного заголовка.
/// <para>
/// На Windows используется тот же помощник, что и в WPF: HWND берётся через
/// <see cref="TopLevel.TryGetPlatformHandle"/>, после чего DWM получает
/// <c>DWMWA_USE_IMMERSIVE_DARK_MODE</c> и (Windows 11 22000+) цвета заголовка,
/// текста и рамки из темы.
/// </para>
/// <para>
/// На Linux DWM отсутствует: метод является no-op. Тёмный системный заголовок
/// зависит от окружения рабочего стола (оконного менеджера/композитора) и его
/// темы; приложение не может перекрасить caption через X11/Wayland. Это
/// документированное ограничение, а не дефект.
/// </para>
/// </summary>
public static class AvaloniaWindowCaptionTheme
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeLegacy = 19;
    private const int DwmBorderColor = 34;
    private const int DwmCaptionColor = 35;
    private const int DwmTextColor = 36;
    private const int Windows11Build = 22000;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    /// <summary>
    /// Применяет цвета системного заголовка к окну Avalonia. На Linux — no-op
    /// (тёмный caption зависит от DE); на Windows — те же DWM-атрибуты, что в WPF.
    /// </summary>
    public static void Apply(Window window)
    {
        try
        {
            // Linux: DWM нет, перекраска системного caption зависит от DE/оконного
            // менеджера. Ограничение документировано в сводке класса.
            if (!OperatingSystem.IsWindows())
                return;

            var handle = window.TryGetPlatformHandle();
            var hwnd = handle?.Handle ?? IntPtr.Zero;
            if (hwnd == IntPtr.Zero)
                return;

            bool dark = ThemeManager.CurrentTheme == ThemeManager.DarkThemeName;
            int value = WindowCaptionTheme.ResolveAttributeValue(
                dark, systemFrameEnabled: true);
            int size = sizeof(int);
            if (DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref value, size) != 0)
                DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeLegacy, ref value, size);

            if (Environment.OSVersion.Version.Build < Windows11Build)
                return;

            SetColor(hwnd, DwmCaptionColor,
                WindowCaptionTheme.ResolveCaptionColor(dark, systemFrameEnabled: true));
            SetColor(hwnd, DwmTextColor,
                WindowCaptionTheme.ResolveTextColor(dark, systemFrameEnabled: true));
            SetColor(hwnd, DwmBorderColor,
                WindowCaptionTheme.ResolveBorderColor(dark, systemFrameEnabled: true));
        }
        catch
        {
            // Оформление заголовка не должно ронять окно.
        }
    }

    private static void SetColor(IntPtr hwnd, int attribute, WindowCaptionColor color)
    {
        if (!color.HasValue)
            return;
        try
        {
            int value = unchecked((int)color.ToColorRef());
            DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        }
        catch
        {
            // Цвет заголовка — косметика.
        }
    }
}
#endif
