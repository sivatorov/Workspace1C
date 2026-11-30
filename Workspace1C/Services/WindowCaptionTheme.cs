using Workspace1C.Models;
using Workspace1C.Themes;

namespace Workspace1C;

/// <summary>
/// Issue #179: чистая политика цветов системного заголовка окна. DWM рисует
/// системную рамку независимо от темы приложения, поэтому в тёмной теме заголовок
/// оставался белым, а acrylic/mica перекрывал его цвет. Тёмный заголовок нужен только
/// когда:
/// <list type="bullet">
/// <item>окно использует системную рамку (при собственной безрамковой шапке
/// системного заголовка нет);</item>
/// <item>включён режим <c>DWMWA_USE_IMMERSIVE_DARK_MODE</c> и цвета заголовка,
/// текста и рамки берутся из активной темы.</item>
/// </list>
/// Политика не зависит от UI-платформы и покрыта юнит-тестами; применение
/// DWM-атрибутов — в <c>WindowChromeHelper</c> (Windows/WPF) и
/// <c>AvaloniaWindowCaptionTheme</c> (Avalonia на Windows).
/// </summary>
public static class WindowCaptionTheme
{
    /// <summary>Ключ палитры темы для фона заголовка.</summary>
    public const string CaptionColorKey = "ContentBackgroundColor";

    /// <summary>Ключ палитры темы для цвета текста заголовка.</summary>
    public const string TextColorKey = "TextPrimaryColor";

    /// <summary>Ключ палитры темы для цвета рамки окна.</summary>
    public const string BorderColorKey = "BorderColor";

    /// <summary>Запасной цвет заголовка тёмной темы (если в палитре нет значения).</summary>
    public static readonly WindowCaptionColor DarkCaptionFallback = WindowCaptionColor.FromRgb(0x1E, 0x1E, 0x1E);

    /// <summary>Запасной цвет заголовка светлой темы.</summary>
    public static readonly WindowCaptionColor LightCaptionFallback = WindowCaptionColor.FromRgb(0xF5, 0xF5, 0xF5);

    /// <summary>Запасной цвет текста тёмной темы.</summary>
    public static readonly WindowCaptionColor DarkTextFallback = WindowCaptionColor.FromRgb(0xF1, 0xF5, 0xF9);

    /// <summary>Запасной цвет текста светлой темы.</summary>
    public static readonly WindowCaptionColor LightTextFallback = WindowCaptionColor.FromRgb(0x00, 0x00, 0x00);

    /// <summary>Запасной цвет рамки тёмной темы.</summary>
    public static readonly WindowCaptionColor DarkBorderFallback = WindowCaptionColor.FromRgb(0x33, 0x41, 0x55);

    /// <summary>Запасной цвет рамки светлой темы.</summary>
    public static readonly WindowCaptionColor LightBorderFallback = WindowCaptionColor.FromRgb(0xE2, 0xE8, 0xF0);

    /// <summary>
    /// Нужно ли включать тёмный системный заголовок
    /// (<c>DWMWA_USE_IMMERSIVE_DARK_MODE</c>).
    /// </summary>
    /// <param name="darkTheme">Активна тёмная тема приложения.</param>
    /// <param name="systemFrameEnabled">Окно использует системную рамку Windows.</param>
    public static bool ShouldUseDarkCaption(bool darkTheme, bool systemFrameEnabled)
        => darkTheme && systemFrameEnabled;

    /// <summary>
    /// Нужно ли вообще трогать caption-атрибуты DWM. При собственной безрамковой
    /// шапке системного заголовка нет — атрибуты не применяются (и не сбрасываются).
    /// </summary>
    public static bool ShouldApplyCaptionAttributes(bool systemFrameEnabled)
        => systemFrameEnabled;

    /// <summary>
    /// Значение атрибута для DWM: 1 — тёмный заголовок, 0 — светлый (сброс).
    /// </summary>
    public static int ResolveAttributeValue(bool darkTheme, bool systemFrameEnabled)
        => ShouldUseDarkCaption(darkTheme, systemFrameEnabled) ? 1 : 0;

    /// <summary>
    /// Цвет фона заголовка из темы (<c>DWMWA_CAPTION_COLOR</c>, 35). При выключенной
    /// системной рамке возвращается <see cref="WindowCaptionColor.NoOverride"/>.
    /// </summary>
    public static WindowCaptionColor ResolveCaptionColor(
        bool darkTheme, bool systemFrameEnabled, ColorScheme? scheme = null)
        => Resolve(darkTheme, systemFrameEnabled, scheme, CaptionColorKey,
            darkTheme ? DarkCaptionFallback : LightCaptionFallback);

    /// <summary>
    /// Контрастный цвет текста заголовка из темы (<c>DWMWA_TEXT_COLOR</c>, 36).
    /// При выключенной системной рамке — <see cref="WindowCaptionColor.NoOverride"/>.
    /// </summary>
    public static WindowCaptionColor ResolveTextColor(
        bool darkTheme, bool systemFrameEnabled, ColorScheme? scheme = null)
        => Resolve(darkTheme, systemFrameEnabled, scheme, TextColorKey,
            darkTheme ? DarkTextFallback : LightTextFallback);

    /// <summary>
    /// Цвет рамки окна из темы (<c>DWMWA_BORDER_COLOR</c>, 34). При выключенной
    /// системной рамке — <see cref="WindowCaptionColor.NoOverride"/>.
    /// </summary>
    public static WindowCaptionColor ResolveBorderColor(
        bool darkTheme, bool systemFrameEnabled, ColorScheme? scheme = null)
        => Resolve(darkTheme, systemFrameEnabled, scheme, BorderColorKey,
            darkTheme ? DarkBorderFallback : LightBorderFallback);

    private static WindowCaptionColor Resolve(
        bool darkTheme,
        bool systemFrameEnabled,
        ColorScheme? scheme,
        string paletteKey,
        WindowCaptionColor fallback)
    {
        if (!ShouldApplyCaptionAttributes(systemFrameEnabled))
            return WindowCaptionColor.NoOverride;

        string? spec = null;
        try
        {
            scheme ??= ThemeManager.CurrentScheme;
            spec = scheme?.PaletteValue(darkTheme, paletteKey);
        }
        catch
        {
            // Политика не должна падать из-за недоступной темы.
        }

        return WindowCaptionColor.TryParse(spec, out var color) ? color : fallback;
    }
}

/// <summary>
/// Цвет caption-атрибута DWM (issue #179). Хранится как RGB без альфы: DWM ждёт
/// <c>COLORREF</c> (<c>0x00BBGGRR</c>). <see cref="NoOverride"/> означает, что
/// атрибут применять не нужно (у окна нет системного заголовка).
/// </summary>
public readonly record struct WindowCaptionColor(byte R, byte G, byte B, bool HasValue)
{
    /// <summary>Значение DWM <c>DWMWA_COLOR_NONE</c>: атрибут не переопределяет цвет.</summary>
    public const uint ColorNone = 0xFFFFFFFE;

    /// <summary>Атрибут не применяется: у окна нет системного заголовка.</summary>
    public static WindowCaptionColor NoOverride => new(0, 0, 0, false);

    /// <summary>Создаёт цвет из компонентов RGB.</summary>
    public static WindowCaptionColor FromRgb(byte r, byte g, byte b) => new(r, g, b, true);

    /// <summary>
    /// Разбирает строку палитры темы: <c>#RRGGBB</c> или <c>#AARRGGBB</c> (альфа
    /// отбрасывается). Пустая/некорректная строка — <c>false</c>.
    /// </summary>
    public static bool TryParse(string? spec, out WindowCaptionColor color)
    {
        color = NoOverride;
        if (string.IsNullOrWhiteSpace(spec))
            return false;

        var text = spec.Trim();
        if (text.StartsWith('#'))
            text = text[1..];
        if (text.Length == 8)
            text = text[2..]; // #AARRGGBB → #RRGGBB
        if (text.Length != 6)
            return false;

        if (!byte.TryParse(text[..2], System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var r) ||
            !byte.TryParse(text.Substring(2, 2), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var g) ||
            !byte.TryParse(text.Substring(4, 2), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var b))
            return false;

        color = new WindowCaptionColor(r, g, b, true);
        return true;
    }

    /// <summary>Значение <c>COLORREF</c> для <c>DwmSetWindowAttribute</c>.</summary>
    public uint ToColorRef() => HasValue
        ? (uint)(R | (G << 8) | (B << 16))
        : ColorNone;

    /// <summary>Цвет тёмный (средняя яркость ниже 50%) — для проверок политики.</summary>
    public bool IsDark => HasValue && R + G + B < 3 * 128;

    /// <summary>Строковое представление <c>#RRGGBB</c> (или <c>none</c>).</summary>
    public string ToHex() => HasValue ? $"#{R:X2}{G:X2}{B:X2}" : "none";

    /// <inheritdoc />
    public override string ToString() => ToHex();
}
