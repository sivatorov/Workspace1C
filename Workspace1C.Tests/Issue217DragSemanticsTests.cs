using System;
using System.Linq;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Регрессионные тесты семантики перетаскивания границ колонок окна «Серверы 1С»
/// (issue #217, цикл 1.0.2.25, «без растяжения»). Фиксируют три дефекта последнего
/// комментария 7OH:
/// <list type="number">
/// <item>блочный сдвиг (без модификатора) меняет ширину только ТЕКУЩЕЙ (левой) колонки
/// границы — все правые колонки сохраняют ширину и сдвигаются как блок;</item>
/// <item>ресайз пары (Ctrl) меняет ровно две смежных колонки — сумма пары постоянна,
/// прочие колонки не меняются;</item>
/// <item>ширина контента таблицы стабильна: ресайз пары не меняет Σ width, блочный
/// сдвиг меняет Σ width на Δ (при переполнении — горизонтальная прокрутка).</item>
/// </list>
/// Чистая математика <see cref="ServerMonitorColumnWidthsStore.ApplyDragMoveBlock"/> /
/// <see cref="ServerMonitorColumnWidthsStore.ApplyDragResizePair"/> — общая для WPF и
/// Avalonia; проверяется также отсутствие off-by-one в
/// <see cref="ServerMonitorColumnWidthsStore.ResolveDragBoundary"/> для второй и
/// последней колонки.
/// </summary>
public sealed class Issue217DragSemanticsTests
{
    private static readonly double[] Min = { 60, 60, 60, 60 };

    // (a) Блоковый сдвиг: меняется только левая колонка границы, правые базисы неизменны.

    [Fact]
    public void BlockDrag_ChangesOnlyCurrentLeftColumn_RightColumnsUnchanged()
    {
        var bases = new[] { 100.0, 140.0, 180.0, 220.0 };

        var moved = ServerMonitorColumnWidthsStore.ApplyDragMoveBlock(bases, index: 1, delta: 45, Min);

        Assert.Equal(100.0, moved[0], 3); // слева от границы — неизменно
        Assert.Equal(185.0, moved[1], 3); // текущая (левая) колонка границы +Δ
        Assert.Equal(180.0, moved[2], 3); // правые базисы — неизменны («едут как блок»)
        Assert.Equal(220.0, moved[3], 3);
        // Только колонка границы изменилась.
        for (var j = 0; j < bases.Length; j++)
        {
            if (j == 1)
                continue;
            Assert.Equal(bases[j], moved[j], 3);
        }
    }

    [Fact]
    public void BlockDrag_OnLastColumn_ChangesOnlyLastColumn()
    {
        var bases = new[] { 100.0, 140.0, 180.0, 220.0 };

        var moved = ServerMonitorColumnWidthsStore.ApplyDragMoveBlock(bases, index: 3, delta: 60, Min);

        Assert.Equal(100.0, moved[0], 3);
        Assert.Equal(140.0, moved[1], 3);
        Assert.Equal(180.0, moved[2], 3);
        Assert.Equal(280.0, moved[3], 3); // правый край последней колонки — только она
    }

    // (b) Ctrl-ресайз: ровно две смежные колонки, сумма пары постоянна, прочие неизменны.

    [Fact]
    public void CtrlResize_ChangesExactlyTwoAdjacentColumns_PairSumConstant_OthersUnchanged()
    {
        var bases = new[] { 100.0, 140.0, 180.0, 220.0 };

        var resized = ServerMonitorColumnWidthsStore.ApplyDragResizePair(bases, index: 1, delta: 30, Min);

        Assert.Equal(bases[0], resized[0], 3); // не участвует в паре
        Assert.Equal(bases[3], resized[3], 3); // не участвует в паре
        Assert.Equal(170.0, resized[1], 3);    // левая пары +Δ
        Assert.Equal(150.0, resized[2], 3);    // правая пары −Δ
        Assert.Equal(bases[1] + bases[2], resized[1] + resized[2], 3); // сумма пары постоянна
    }

    [Fact]
    public void CtrlResize_StopsAtMins_PairSumStillConstant()
    {
        var bases = new[] { 100.0, 140.0, 180.0, 220.0 };

        // Правая колонка пары упёрлась в минимум 60: левая больше не растёт.
        var resized = ServerMonitorColumnWidthsStore.ApplyDragResizePair(bases, index: 1, delta: 1000, Min);

        Assert.Equal(260.0, resized[1], 3); // 140 + (180 − 60)
        Assert.Equal(60.0, resized[2], 3);
        Assert.Equal(bases[1] + bases[2], resized[1] + resized[2], 3);
    }

    // (c) Стабильность ширины контента таблицы: ресайз пары не меняет Σ width,
    //     блочный сдвиг меняет Σ width на Δ.

    [Fact]
    public void CtrlResize_KeepsTotalWidth_BlockDrag_ChangesTotalByDelta()
    {
        var bases = new[] { 100.0, 140.0, 180.0, 220.0 };
        var total = bases.Sum();

        // Ресайз пары (Ctrl): Σ width НЕ меняется (ширина таблицы стабильна).
        var resized = ServerMonitorColumnWidthsStore.ApplyDragResizePair(bases, index: 1, delta: 25, Min);
        Assert.Equal(total, resized.Sum(), 3);

        // Блочный сдвиг: Σ width меняется ровно на Δ (при переполнении — прокрутка).
        var moved = ServerMonitorColumnWidthsStore.ApplyDragMoveBlock(bases, index: 1, delta: 25, Min);
        Assert.Equal(total + 25.0, moved.Sum(), 3);
        Assert.Equal(25.0, moved.Sum() - bases.Sum(), 3);
    }

    [Fact]
    public void BlockDrag_NegativeDelta_ShrinksTotalWidthByDelta()
    {
        var bases = new[] { 100.0, 140.0, 180.0, 220.0 };
        var total = bases.Sum();

        var moved = ServerMonitorColumnWidthsStore.ApplyDragMoveBlock(bases, index: 1, delta: -30, Min);

        Assert.Equal(total - 30.0, moved.Sum(), 3);
    }

    // ===================== ResolveDragBoundary: вторая и последняя колонка (без off-by-one) =====================

    [Fact]
    public void ResolveDragBoundary_SecondAndLastColumn_NoOffByOne()
    {
        // Граница между колонками i и i+1 — правый край колонки i (индекс ЛЕВОЙ колонки).
        var widths = new[] { 100.0, 140.0, 180.0, 220.0 }; // правые края: 100, 240, 420, 640

        // Вторая колонка: граница 0 (правый край колонки 0 = 100) в пределах допуска.
        Assert.Equal(0, ServerMonitorColumnWidthsStore.ResolveDragBoundary(widths, 100.0, 12));
        Assert.Equal(0, ServerMonitorColumnWidthsStore.ResolveDragBoundary(widths, 106.0, 12));
        Assert.Equal(0, ServerMonitorColumnWidthsStore.ResolveDragBoundary(widths, 94.0, 12));

        // Последняя колонка: правый край = граница n-1 (правый край колонки 3 = 640).
        Assert.Equal(3, ServerMonitorColumnWidthsStore.ResolveDragBoundary(widths, 640.0, 12));
        Assert.Equal(3, ServerMonitorColumnWidthsStore.ResolveDragBoundary(widths, 646.0, 12));
        Assert.Equal(3, ServerMonitorColumnWidthsStore.ResolveDragBoundary(widths, 634.0, 12));

        // Клик в центре заголовка (не у границы) — драг не стартует.
        Assert.Equal(-1, ServerMonitorColumnWidthsStore.ResolveDragBoundary(widths, 350.0, 12));
    }
}
