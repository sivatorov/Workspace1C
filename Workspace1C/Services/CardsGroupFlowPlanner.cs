using System;
using System.Collections.Generic;

namespace Workspace1C.Services;

/// <summary>
/// Чистый кроссплатформенный планировщик компактной горизонтальной укладки групп
/// одного уровня в режиме «Карточки» (Windows WPF и Linux Avalonia).
/// Если у группы нет развёрнутых подгрупп и все её карточки помещаются в доступную
/// ширину в один ряд, группа получает компактную ширину по своим карточкам и
/// позволяет следующей группе того же уровня встать справа в ту же строку.
/// </summary>
public static class CardsGroupFlowPlanner
{
    /// <summary>Горизонтальный зазор между соседними компактными группами в одной строке.</summary>
    public const double GroupHorizontalGap = 18.0;

    /// <summary>
    /// Возвращает желаемую ширину блока группы:
    /// - компактную ширину (ровно по её карточкам), если включён режим <paramref name="enableFlowPacking"/>,
    ///   у группы нет видимых дочерних подгрупп, есть хотя бы 1 карточка и все её карточки
    ///   помещаются в одну строку в пределах <paramref name="availableWidth"/>;
    /// - <c>null</c>, если группа должна занять всю ширину строки (крупная группа или группа с подгруппами).
    /// </summary>
    public static double? ComputeCompactGroupWidth(
        bool enableFlowPacking,
        bool isExpanded,
        int directBaseCount,
        int visibleChildGroupCount,
        double cardWidth,
        double cardGap,
        double availableWidth)
    {
        if (!enableFlowPacking)
            return null;

        if (!isExpanded)
        {
            // Issue #245: свёрнутая группа (включая группу с подгруппами — её подгруппы скрыты)
            // сжимается по ширине заголовка и встаёт рядом с соседними группами, если помещается.
            return availableWidth >= cardWidth ? cardWidth : null;
        }

        if (visibleChildGroupCount > 0)
            return null;

        if (directBaseCount <= 0)
            return null;

        var neededWidth = directBaseCount * cardWidth + Math.Max(0, directBaseCount - 1) * cardGap;
        // Группа компактна, только если целиком влезает в 1 строку и оставляет смысл укладки рядом
        // (т.е. либо занимает не всю ширину, либо точно помещается в доступную ширину).
        if (neededWidth <= availableWidth && neededWidth + GroupHorizontalGap + cardWidth <= availableWidth + 1.0)
            return neededWidth;

        // Если группа чуть шире половины, но всё равно компактнее всей строки и влезает целиком —
        // всё равно разрешаем компактную ширину (вдруг рядом встанет группа из 1 карточки).
        if (neededWidth < availableWidth - 20.0)
            return neededWidth;

        return null;
    }

    /// <summary>
    /// Рассчитывает распределение списка ширин групп по строкам (для юнит-тестов и отладки).
    /// Элемент <c>null</c> означает полноширинную группу, занимающую отдельную строку.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<int>> PackRows(
        IReadOnlyList<double?> groupWidths,
        double availableWidth,
        double groupGap = GroupHorizontalGap)
    {
        var rows = new List<IReadOnlyList<int>>();
        var currentRow = new List<int>();
        double currentWidth = 0;

        for (int i = 0; i < groupWidths.Count; i++)
        {
            var w = groupWidths[i];
            if (w is null)
            {
                if (currentRow.Count > 0)
                {
                    rows.Add(currentRow);
                    currentRow = new List<int>();
                    currentWidth = 0;
                }
                rows.Add(new[] { i });
                continue;
            }

            var added = currentRow.Count == 0 ? w.Value : currentWidth + groupGap + w.Value;
            if (currentRow.Count > 0 && added > availableWidth + 0.5)
            {
                rows.Add(currentRow);
                currentRow = new List<int> { i };
                currentWidth = w.Value;
            }
            else
            {
                currentRow.Add(i);
                currentWidth = added;
            }
        }

        if (currentRow.Count > 0)
            rows.Add(currentRow);

        return rows;
    }
}
