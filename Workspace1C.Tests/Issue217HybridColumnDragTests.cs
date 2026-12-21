using System;
using System.Linq;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Юнит-тесты ПИКСЕЛЬНОЙ компоновки окна «Серверы 1С» (issue #217, цикл 1.0.2.25,
/// «без растяжения»): <see cref="ServerMonitorColumnWidthsStore.ComputeLayout"/>,
/// <see cref="ServerMonitorColumnWidthsStore.ResolveBases"/>, <see cref="ServerMonitorColumnWidthsStore.TotalBases"/>,
/// <see cref="ServerMonitorColumnWidthsStore.IsOverflow"/>, а также семантика драга
/// (блочный сдвиг и Ctrl-пара) на ПИКСЕЛЬНЫХ БАЗИСАХ. Проверяют, что колонки НЕ
/// растягиваются на свободный остаток области (звёздного заполнения нет), обычное
/// перетаскивание меняет только левый базис (правые «едут как блок»), Ctrl — два
/// смежных базиса (сумма постоянна).
/// </summary>
public sealed class Issue217HybridColumnDragTests
{
    private static readonly double[] Min = { 60, 60, 60, 60 };

    // ===================== ComputeLayout: пиксельная компоновка (без растяжения) =====================

    [Fact]
    public void ComputeLayout_WhenFits_DoesNotStretch_ReturnsBases()
    {
        // Сумма базисов 400 < вьюпорта 500 — свободный остаток 100 НЕ распределяется:
        // колонки пиксельные, справа остаётся пустое поле (issue #217, «без растяжения»).
        var bases = new[] { 100.0, 100.0, 100.0, 100.0 };

        var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases, Min);

        Assert.Equal(bases, layout);
        Assert.Equal(400, layout.Sum(), 3); // НЕ растянуто до 500
    }

    [Fact]
    public void ComputeLayout_WhenOverflow_ReturnsBases()
    {
        var bases = new[] { 300.0, 300.0, 300.0, 300.0 };

        var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases, Min);

        // Сумма 1200 — ширины = базисы (в таблице появляется горизонтальная прокрутка).
        Assert.Equal(bases, layout);
    }

    [Fact]
    public void ComputeLayout_ClampsBasesToMinimum()
    {
        var bases = new[] { 10.0, 20.0 };

        var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases, Min);

        Assert.True(layout[0] >= 60); // колонки не «схлопываются» (issue #75)
        Assert.True(layout[1] >= 60);
    }

    [Fact]
    public void ComputeLayout_NoMinWidths_UsesAbsoluteMin()
    {
        var bases = new[] { 10.0, 200.0 };

        var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases);

        Assert.Equal(ServerMonitorColumnWidthsStore.AbsoluteMinWidth, layout[0], 3);
        Assert.Equal(200, layout[1], 3);
    }

    // ===================== ResolveBases / TotalBases / IsOverflow =====================

    [Fact]
    public void ResolveBases_StarColumnsUseMin_PixelUseSavedOrDefault()
    {
        var star = new[] { false, true, true };
        var saved = new[] { 200.0, 999.0, 0.0 }; // сохранённая ширина звёздной игнорируется
        var defaults = new[] { 150.0, 0.0, 0.0 };

        var bases = ServerMonitorColumnWidthsStore.ResolveBases(saved, star, defaults, Min);

        Assert.Equal(200, bases[0], 3); // пиксельная — сохранённая
        Assert.Equal(60, bases[1], 3);  // звёздная — минимум (сохранённый пиксель НЕ применяется)
        Assert.Equal(60, bases[2], 3);
    }

    [Fact]
    public void ResolveBases_PixelColumn_NoSaved_UsesDefault()
    {
        var star = new[] { false, true };
        var defaults = new[] { 150.0, 0.0 };

        var bases = ServerMonitorColumnWidthsStore.ResolveBases(null, star, defaults, Min);

        Assert.Equal(150, bases[0], 3); // пиксельная — дефолт разметки
        Assert.Equal(60, bases[1], 3);  // звёздная — минимум
    }

    [Fact]
    public void TotalBases_ClampsToMinimum()
    {
        var bases = new[] { 10.0, 200.0 };

        Assert.Equal(260, ServerMonitorColumnWidthsStore.TotalBases(bases, Min), 3);
    }

    [Fact]
    public void IsOverflow_TrueWhenBasesReachViewport()
    {
        var bases = new[] { 300.0, 300.0 };

        Assert.True(ServerMonitorColumnWidthsStore.IsOverflow(bases, 500, Min));
        Assert.True(ServerMonitorColumnWidthsStore.IsOverflow(bases, 600, Min)); // 600 == сумма → переполнение
        Assert.False(ServerMonitorColumnWidthsStore.IsOverflow(bases, 601, Min));
        Assert.False(ServerMonitorColumnWidthsStore.IsOverflow(bases, 0, Min));   // вьюпорт не измерен
    }

    // ===================== Семантика драга на базисах =====================

    [Fact]
    public void ApplyDragMoveBlock_ChangesOnlyLeftBase()
    {
        var bases = new[] { 100.0, 120.0, 140.0, 160.0 };

        var moved = ServerMonitorColumnWidthsStore.ApplyDragMoveBlock(bases, 1, 30, Min);

        Assert.Equal(100, moved[0], 3); // слева от границы — неизменно
        Assert.Equal(150, moved[1], 3); // базис ЛЕВОЙ колонки границы +Δ
        Assert.Equal(140, moved[2], 3); // правые базисы неизменны («едут как блок»)
        Assert.Equal(160, moved[3], 3);
    }

    [Fact]
    public void ApplyDragMoveBlock_DoesNotShrinkBelowMin()
    {
        var bases = new[] { 100.0, 80.0, 90.0 };

        var moved = ServerMonitorColumnWidthsStore.ApplyDragMoveBlock(bases, 1, -100, Min);

        Assert.Equal(60, moved[1], 3); // не ниже минимума (issue #75)
    }

    [Fact]
    public void ApplyDragResizePair_KeepsPairSumConstant()
    {
        var bases = new[] { 100.0, 150.0, 200.0 };

        var pair = ServerMonitorColumnWidthsStore.ApplyDragResizePair(bases, 1, 40, Min);

        Assert.Equal(100, pair[0], 3); // не участвует в паре
        Assert.Equal(190, pair[1], 3);
        Assert.Equal(160, pair[2], 3);
        Assert.Equal(350, pair[1] + pair[2], 3); // сумма пары постоянна (150+200)
    }

    [Fact]
    public void BlockDrag_GrowsTotalWidth_ForScroll()
    {
        // Симуляция обычного драга правой границы: базис левой колонки растёт, правые
        // базисы неизменны, суммарная ширина базисов растёт → таблица выходит за вьюпорт
        // (горизонтальная прокрутка), а не «перераспределяет» все звёздные колонки.
        var bases = new[] { 200.0, 200.0, 200.0, 200.0 }; // сумма 800

        var moved = ServerMonitorColumnWidthsStore.ApplyDragMoveBlock(bases, 0, 120, Min);

        Assert.Equal(320, moved[0], 3);
        Assert.Equal(200, moved[1], 3);
        Assert.True(
            ServerMonitorColumnWidthsStore.TotalBases(moved, Min) >
            ServerMonitorColumnWidthsStore.TotalBases(bases, Min));
        Assert.True(ServerMonitorColumnWidthsStore.IsOverflow(moved, 800, Min));
    }
}
