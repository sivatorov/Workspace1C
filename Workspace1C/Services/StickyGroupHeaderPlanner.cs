using System;
using System.Collections;
using System.Collections.Generic;
using Workspace1C.Models;
using Workspace1C.ViewModels;

namespace Workspace1C.Services;

/// <summary>
/// Чистый кроссплатформенный планировщик закреплённых заголовков групп при прокрутке
/// списка баз (issue #243, Windows WPF и Linux Avalonia).
/// По корневой коллекции дерева и верхнему видимому элементу вычисляет цепочку
/// родительских групп от корня вниз по иерархии.
/// </summary>
public static class StickyGroupHeaderPlanner
{
    /// <summary>
    /// Возвращает цепочку групп от корня до родительской группы элемента <paramref name="topVisibleItem"/>.
    /// <list type="bullet">
    /// <item>Если <paramref name="enabled"/> == false или <paramref name="scrollOffset"/> ≤ 2 — пустой список.</item>
    /// <item>Если <paramref name="topVisibleItem"/> — сама группа (<see cref="GroupNodeViewModel"/>),
    /// в цепочку попадают только её родительские группы (сама группа видна на экране).</item>
    /// <item>Если <paramref name="topVisibleItem"/> — база (<see cref="Infobase"/> или обёртка),
    /// в цепочку попадают все родительские группы от корня до её непосредственной группы.</item>
    /// </list>
    /// </summary>
    public static IReadOnlyList<GroupNodeViewModel> ResolveChain(
        IEnumerable? rootItems,
        object? topVisibleItem,
        bool enabled,
        double scrollOffset)
    {
        if (!enabled || scrollOffset <= 2.0 || rootItems is null || topVisibleItem is null)
            return Array.Empty<GroupNodeViewModel>();

        var path = new List<GroupNodeViewModel>();
        if (TryFindPath(rootItems, topVisibleItem, path))
            return path;

        return Array.Empty<GroupNodeViewModel>();
    }

    private static bool TryFindPath(IEnumerable items, object target, List<GroupNodeViewModel> path)
    {
        foreach (var item in items)
        {
            if (item is null)
                continue;

            if (ReferenceEquals(item, target))
            {
                // Нашли сам элемент: для группы в path уже лежат её предки (без неё самой);
                // для базы в path лежат все её родительские группы.
                return true;
            }

            if (item is GroupNodeViewModel group)
            {
                path.Add(group);
                if (TryFindPath(group.Items, target, path))
                    return true;
                path.RemoveAt(path.Count - 1);
            }
        }

        return false;
    }

    /// <summary>
    /// Подсчитывает число видимых (развёрнутых) строк дерева перед целевой группой
    /// <paramref name="target"/> (issue #243). Используется для гарантированной
    /// прокрутки к группе при клике на закреплённый заголовок даже при виртуализации.
    /// Возвращает -1, если группа не найдена.
    /// </summary>
    public static int CountVisibleRowsBefore(IEnumerable? rootItems, GroupNodeViewModel target)
    {
        if (rootItems is null || target is null)
            return -1;

        var count = 0;
        return TryCountBefore(rootItems, target, ref count) ? count : -1;
    }

    private static bool TryCountBefore(IEnumerable items, GroupNodeViewModel target, ref int count)
    {
        foreach (var item in items)
        {
            if (item is null)
                continue;

            if (ReferenceEquals(item, target))
                return true;

            count++;

            if (item is GroupNodeViewModel group && group.IsExpanded)
            {
                if (TryCountBefore(group.Items, target, ref count))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Проверяет, совпадает ли новая цепочка закреплённых групп с предыдущей (по ссылкам),
    /// чтобы не перестраивать визуальные элементы при каждом пикселе прокрутки.
    /// </summary>
    public static bool AreSameChain(
        IReadOnlyList<GroupNodeViewModel> previous,
        IReadOnlyList<GroupNodeViewModel> current)
    {
        if (previous.Count != current.Count)
            return false;
        for (var i = 0; i < previous.Count; i++)
        {
            if (!ReferenceEquals(previous[i], current[i]))
                return false;
        }
        return true;
    }
}
