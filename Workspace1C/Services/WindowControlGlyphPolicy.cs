using System;

namespace Workspace1C.Services;

/// <summary>
/// Issue #188 (вторая итерация): какой глиф рисует собственная кнопка
/// «развернуть/восстановить» в безрамковом заголовке окна.
/// <see cref="Maximize"/> — одинарный квадрат (окно обычное, клик развернёт),
/// <see cref="Restore"/> — два квадрата (окно развёрнуто, клик восстановит).
/// </summary>
public enum WindowControlGlyph
{
    /// <summary>Одинарный квадрат — окно в <c>Normal</c>.</summary>
    Maximize = 0,

    /// <summary>Два квадрата — окно в <c>Maximized</c>.</summary>
    Restore = 1
}

/// <summary>
/// Issue #188: чистая платформенно-независимая политика глифа кнопки
/// «развернуть/восстановить» для собственного (безрамкового) заголовка окна.
/// <para>
/// Причина дефекта: глиф переключался только по событию <c>StateChanged</c>.
/// При старте с сохранённым <c>Maximized</c> состояние выставлялось программно
/// (после <c>SourceInitialized</c>/<c>Loaded</c>/<c>ApplicationIdle</c>), а если
/// событие не приходило или приходило до готовности разметки, в заголовке
/// оставался стартовый глиф «развернуть» при фактически развёрнутом окне. Автор
/// issue (ArtyoZ) указал: дело не в <c>WindowState</c>, а в рисуемых кнопках —
/// для <c>Maximized</c> должен рисоваться 🗗, для <c>Normal</c> — 🗖.
/// </para>
/// <para>
/// Класс не зависит от WPF/Avalonia (только строки и перечисление), поэтому
/// решение покрыто юнит-тестами без запуска окон и может использоваться обеими
/// оболочками.
/// </para>
/// </summary>
public static class WindowControlGlyphPolicy
{
    /// <summary>Каноническое имя обычного состояния (как в WPF/Avalonia и настройках).</summary>
    public const string NormalStateName = "Normal";

    /// <summary>Каноническое имя развёрнутого состояния.</summary>
    public const string MaximizedStateName = "Maximized";

    /// <summary>Каноническое имя свёрнутого состояния.</summary>
    public const string MinimizedStateName = "Minimized";

    /// <summary>
    /// Глиф по умолчанию до первого применения состояния: в XAML видим
    /// <c>MaximizeGlyphPath</c>, поэтому и политика стартует с «развернуть».
    /// </summary>
    public const WindowControlGlyph DefaultGlyph = WindowControlGlyph.Maximize;

    /// <summary>
    /// Возвращает глиф для указанного состояния окна.
    /// <list type="bullet">
    /// <item><c>Maximized</c> → <see cref="WindowControlGlyph.Restore"/> (два квадрата).</item>
    /// <item><c>Normal</c> → <see cref="WindowControlGlyph.Maximize"/> (одинарный квадрат).</item>
    /// <item><c>Minimized</c>, пустое и любое неизвестное значение → <paramref name="previous"/>:
    /// окно свёрнуто (заголовок не виден), поэтому глиф не должен мигать/меняться.</item>
    /// </list>
    /// </summary>
    /// <param name="windowState">Строковое состояние окна (<c>WindowState.ToString()</c>).</param>
    /// <param name="previous">Предыдущий отображаемый глиф (по умолчанию — «развернуть»).</param>
    public static WindowControlGlyph Resolve(
        string? windowState,
        WindowControlGlyph previous = DefaultGlyph)
    {
        var value = windowState?.Trim();
        if (string.Equals(value, MaximizedStateName, StringComparison.OrdinalIgnoreCase))
            return WindowControlGlyph.Restore;

        if (string.Equals(value, NormalStateName, StringComparison.OrdinalIgnoreCase))
            return WindowControlGlyph.Maximize;

        // Свёрнутое окно/мусор: сохраняем то, что уже нарисовано (не мигаем).
        return previous == WindowControlGlyph.Restore
            ? WindowControlGlyph.Restore
            : WindowControlGlyph.Maximize;
    }

    /// <summary>
    /// Видим ли глиф «развернуть» (одинарный квадрат) для указанного глифа.
    /// </summary>
    public static bool IsMaximizeVisible(WindowControlGlyph glyph)
        => glyph != WindowControlGlyph.Restore;

    /// <summary>
    /// Видим ли глиф «восстановить» (два квадрата) для указанного глифа.
    /// </summary>
    public static bool IsRestoreVisible(WindowControlGlyph glyph)
        => glyph == WindowControlGlyph.Restore;
}
