using Workspace1C.Models;

namespace Workspace1C;

/// <summary>
/// Issue #193: единая поверхность дочерних окон (диалогов). Раньше фон диалога
/// рисовался «стеклянной» подложкой — цвет <c>ContentBackgroundColor</c> с альфой
/// <c>0xE8</c> (<c>GlassBackgroundAlpha</c>). Поверх белого рабочего стола это давало
/// <c>#252C3D</c> вместо <c>#1E293B</c> у главного окна (точный расчёт: 0x0F/0x17/0x2A
/// при альфе 232 поверх белого → 0x25/0x2C/0x3D), а на тёмных обоях цвет отличался
/// снова. Поэтому поверхность дочерних окон должна быть непрозрачной и совпадать
/// с видимым фоном главного окна.
/// <para>
/// Целевые цвета:
/// <list type="bullet">
/// <item>тёмная тема — <c>CardBackgroundColor</c> (<c>#1E293B</c>): ровно тот цвет,
/// который виден у главного окна на скриншоте issue;</item>
/// <item>светлая тема — <c>ContentBackgroundColor</c> (<c>#F1F5F9</c>): текущий вид
/// диалогов не меняется (карточки <c>#FFFFFF</c> остаются контрастными).</item>
/// </list>
/// </para>
/// <para>
/// Политика не зависит от UI-платформы (без <c>#if</c>), поэтому WPF и Avalonia
/// берут один и тот же ключ палитры и не могут разойтись. Кисть
/// <see cref="BrushKey"/> создаётся в <c>ThemeManager.ApplyColors</c> обеих
/// платформ и пересоздаётся при смене темы/схемы — <c>DynamicResource</c>
/// подхватывает её сам.
/// </para>
/// </summary>
public static class ChildWindowSurfacePolicy
{
    /// <summary>
    /// Ключ ресурса-кисти поверхности дочерних окон. Создаётся ThemeManager
    /// (WPF и Avalonia) из <see cref="ResolvePaletteKey"/> и всегда непрозрачен.
    /// </summary>
    public const string BrushKey = "ChildWindowSurfaceBrush";

    /// <summary>
    /// Альфа поверхности дочерних окон: 255 (непрозрачно). Полупрозрачность
    /// запрещена — именно она давала зависимость цвета от рабочего стола (#193).
    /// </summary>
    public const byte Alpha = 0xFF;

    /// <summary>
    /// Ключ палитры темы с цветом поверхности дочерних окон: в тёмной теме —
    /// карточка (<c>#1E293B</c>, как у главного окна), в светлой — фон содержимого
    /// (<c>#F1F5F9</c>, как раньше).
    /// </summary>
    public static string ResolvePaletteKey(bool dark)
        => dark ? "CardBackgroundColor" : "ContentBackgroundColor";

    /// <summary>
    /// HEX поверхности дочерних окон для активной схемы. Если ключ в схеме
    /// отсутствует (повреждённая пользовательская схема), возвращается безопасный
    /// фолбэк, совпадающий со встроенными темами.
    /// </summary>
    public static string ResolveHex(ColorScheme? scheme, bool dark)
    {
        var key = ResolvePaletteKey(dark);
        var hex = scheme?.PaletteValue(dark, key);
        if (!string.IsNullOrWhiteSpace(hex))
            return hex!;
        return dark ? "#1E293B" : "#F1F5F9";
    }
}
