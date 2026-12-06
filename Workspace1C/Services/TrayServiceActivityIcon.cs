using System;
using System.Threading.Tasks;

namespace Workspace1C.Services;

/// <summary>
/// Состояние активности обработки команды по работе со службами (issue #200).
/// </summary>
public enum TrayServiceActivity
{
    /// <summary>Операций нет — обычная иконка.</summary>
    Idle,

    /// <summary>Идёт хотя бы одна операция — иконка с индикатором.</summary>
    Busy
}

/// <summary>
/// Геометрия индикатора активности в иконке трея (issue #200): <b>правый нижний</b>
/// квадратик. Иконка <c>app.ico</c> — тёмный скруглённый квадрат с сеткой 2×2;
/// <b>левый верхний</b> квадратик постоянно закрашен акцентом (жёлто-янтарный).
/// При операции со службами так же закрашивается <b>правый нижний</b> квадратик,
/// зеркально левому верхнему. Чистая математика без платформенных зависимостей —
/// тестируется и на Windows, и на Linux.
/// </summary>
public static class TrayServiceActivityIconLayout
{
    /// <summary>Сторона ячейки квадратика как доля стороны иконки (сетка 2×2 в app.ico).</summary>
    public const float SquareSideFraction = 0.27f;

    /// <summary>Отступ ячейки квадратика от края как доля стороны иконки.</summary>
    public const float SquareMarginFraction = 0.20f;

    /// <summary>
    /// Радиус скругления углов индикатора как доля его стороны — в стиле скруглённых
    /// квадратиков <c>app.ico</c> (≈0.30).
    /// </summary>
    public const float SquareCornerRadiusFraction = 0.30f;

    /// <summary>
    /// Дополнительный внутренний отступ индикатора внутри ячейки (доля стороны иконки),
    /// чтобы скруглённый индикатор НЕ касался чёрной рамки (зазора между ячейками). ≈0.02–0.03.
    /// </summary>
    public const float SquareInsetFraction = 0.025f;

    /// <summary>
    /// Акцентный цвет индикатора — янтарный, совпадающий с заливкой левого верхнего
    /// квадратика <c>app.ico</c> (середина градиента заливки: <c>#FBBF24</c>, amber-400).
    /// </summary>
    public const string AccentColorHex = "#FBBF24";

    /// <summary>Радиус скругления углов индикатора в пикселях для стороны <paramref name="side"/>.</summary>
    public static float SquareCornerRadius(float side) => side * SquareCornerRadiusFraction;

    /// <summary>
    /// Полная ячейка правого нижнего квадратика для иконки
    /// <paramref name="iconSize"/>×<paramref name="iconSize"/>. Ячейка зеркальна левому верхнему
    /// квадратику <c>app.ico</c>; индикатор рисуется ВНУТРИ неё (см. <see cref="RightBottomSquare"/>).
    /// </summary>
    public static (float X, float Y, float Side) RightBottomCellRect(float iconSize)
    {
        var side = iconSize * SquareSideFraction;
        var margin = iconSize * SquareMarginFraction;
        return (iconSize - side - margin, iconSize - side - margin, side);
    }

    /// <summary>
    /// Скруглённый индикатор ВНУТРИ ячейки <see cref="RightBottomCellRect"/>: зеркален левому
    /// верхнему квадратику, но чуть меньше — с внутренним отступом <see cref="SquareInsetFraction"/>,
    /// чтобы между индикатором и чёрной рамкой ячейки оставался зазор.
    /// </summary>
    public static (float X, float Y, float Side) RightBottomSquare(float iconSize)
    {
        var (x, y, cellSide) = RightBottomCellRect(iconSize);
        var inset = iconSize * SquareInsetFraction;
        return (x + inset, y + inset, cellSide - 2f * inset);
    }

    /// <summary>Лежит ли точка (<paramref name="px"/>, <paramref name="py"/>) внутри правого нижнего индикатора.</summary>
    public static bool IsInsideRightBottomSquare(float iconSize, float px, float py)
    {
        var (x, y, side) = RightBottomSquare(iconSize);
        return px >= x && px <= x + side && py >= y && py <= y + side;
    }
}

/// <summary>
/// Индикатор обработки команды по работе со службами (issue #200). Ведёт счётчик
/// активных операций и сигналит <see cref="Changed"/> при переходах Idle↔Busy;
/// владельцы трея по этому событию перерисовывают иконку.
/// <para>
/// Счётчик устроен «на всю группу целиком»: для группы служб <see cref="Begin"/>
/// и <see cref="End"/> вызываются <b>один раз</b> на весь пакет (а не на каждый
/// элемент), поэтому индикатор горит всю операцию, а не мигает. Одновременные
/// операции из разных окон увеличивают счётчик — иконка возвращается в обычную
/// только после завершения последней.
/// </para>
/// <para>
/// Композит иконки платформенный: WPF — System.Drawing
/// (<c>TrayServiceActivityIcon.Windows.cs</c>), Avalonia — Skia
/// (<c>TrayServiceActivityIcon.Avalonia.cs</c>). Здесь — чистая логика без UI-зависимостей.
/// </para>
/// </summary>
public sealed partial class TrayServiceActivityIcon
{
    private readonly object _gate = new();
    private int _busyCount;

    /// <summary>Событие смены состояния Idle↔Busy — для перерисовки иконки трея.</summary>
    public event EventHandler? Changed;

    /// <summary>Активна ли хотя бы одна операция со службами.</summary>
    public bool IsBusy
    {
        get { lock (_gate) return _busyCount > 0; }
    }

    /// <summary>Текущее состояние активности.</summary>
    public TrayServiceActivity State => IsBusy ? TrayServiceActivity.Busy : TrayServiceActivity.Idle;

    /// <summary>Число активных операций (диагностика/тесты).</summary>
    public int BusyCount
    {
        get { lock (_gate) return _busyCount; }
    }

    /// <summary>Начало операции: счётчик растёт; событие — только на переходе Idle→Busy.</summary>
    public void Begin()
    {
        bool notify;
        lock (_gate)
        {
            notify = _busyCount == 0;
            _busyCount++;
        }
        if (notify)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Завершение операции: счётчик падает; событие — только на переходе Busy→Idle.</summary>
    public void End()
    {
        bool notify;
        lock (_gate)
        {
            if (_busyCount == 0)
                return;
            _busyCount--;
            notify = _busyCount == 0;
        }
        if (notify)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Аварийный сброс в Idle (например при освобождении трея).</summary>
    public void Reset()
    {
        bool notify;
        lock (_gate)
        {
            notify = _busyCount != 0;
            _busyCount = 0;
        }
        if (notify)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Выполняет синхронную операцию, гарантированно сбрасывая Busy в <c>finally</c>.</summary>
    public void Run(Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Begin();
        try
        {
            operation();
        }
        finally
        {
            End();
        }
    }

    /// <summary>Выполняет асинхронную операцию, гарантированно сбрасывая Busy в <c>finally</c>.</summary>
    public async Task RunAsync(Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Begin();
        try
        {
            await operation().ConfigureAwait(false);
        }
        finally
        {
            End();
        }
    }
}
