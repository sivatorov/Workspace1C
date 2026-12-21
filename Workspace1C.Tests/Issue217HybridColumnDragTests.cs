using System;
using System.Linq;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Юнит-тесты гибридной модели «пиксельный базис + заполнение» окна «Серверы 1С»
/// (issue #217.5, регрессия после 1.0.2.23): <see cref="ServerMonitorColumnWidthsStore.ComputeLayout"/>,
/// <see cref="ServerMonitorColumnWidthsStore.ResolveBases"/>, <see cref="ServerMonitorColumnWidthsStore.TotalBases"/>,
/// <see cref="ServerMonitorColumnWidthsStore.IsOverflow"/>, а также семантика драга
/// (блочный сдвиг и Ctrl-пара) на ПИКСЕЛЬНЫХ БАЗИСАХ. Проверяют, что обычное перетаскивание
/// меняет только левый базис (правые «едут как блок»), Ctrl — два смежных базиса (сумма
/// постоянна), а растяжение таблицы (217.3/217.4) сохраняется через заполнение звёздных колонок.
/// </summary>
public sealed class Issue217HybridColumnDragTests
{
    private static readonly double[] Min = { 60, 60, 60, 60 };

    // ===================== ComputeLayout: заполнение / переполнение =====================

    [Fact]
    public void ComputeLayout_WhenFits_DistributesFreeToStarColumns()
    {
        var bases = new[] { 100.0, 100.0, 100.0, 100.0 };
        var star = new[] { false, true, true, true };

        var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases, star, 500, Min);

        // Пиксельная колонка — базис; звёздные делят свободный остаток 500−400=100 поровну.
        Assert.Equal(100, layout[0], 3);
        Assert.Equal(500, layout.Sum(), 2);
        Assert.Equal(layout[1], layout[2]); // одинаковые базисы → равные доли
        Assert.Equal(layout[2], layout[3]);
    }

    [Fact]
    public void ComputeLayout_WhenOverflow_ReturnsBases()
    {
        var bases = new[] { 300.0, 300.0, 300.0, 300.0 };
        var star = new[] { false, true, true, true };

        var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases, star, 500, Min);

        // Сумма 1200 > 500 → прокрутка, ширины = базисы (правые колонки «стоят блоком»).
        Assert.Equal(bases, layout);
    }

    [Fact]
    public void ComputeLayout_NoStarColumns_ReturnsBases()
    {
        var bases = new[] { 100.0, 100.0, 100.0 };
        var star = new[] { false, false, false };

        var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases, star, 1000, Min);

        Assert.Equal(bases, layout);
    }

    [Fact]
    public void ComputeLayout_UnmeasuredViewport_ReturnsBases()
    {
        var bases = new[] { 100.0, 100.0, 100.0 };
        var star = new[] { false, true, true };

        var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases, star, 0, Min);

        Assert.Equal(bases, layout);
    }

    [Fact]
    public void ComputeLayout_ClampsBasesToMinimum()
    {
        var bases = new[] { 10.0, 20.0 };
        var star = new[] { false, true };

        var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases, star, 300, Min);

        Assert.True(layout[0] >= 60); // колонки не «схлопываются» (issue #75)
        Assert.True(layout[1] >= 60);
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
    public void HybridModel_BlockDrag_GrowsTotalWidth_ForScroll()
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
