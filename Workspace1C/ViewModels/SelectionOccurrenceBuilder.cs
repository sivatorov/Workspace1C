using System;
using System.Collections.Generic;
using Workspace1C.Models;
using Workspace1C.Services;

namespace Workspace1C.ViewModels;

/// <summary>
/// Строит список вхождений цели восстановления последней активной строки в текущем
/// дереве/списке (issue #187). Выделен из WPF- и Avalonia-ViewModel, чтобы обе оболочки
/// передавали в <see cref="SelectionRestoreExpansionPlanner"/> одинаковые данные:
/// копию в «Закреплённых», строку в физической группе (её домашний узел) либо плоский режим.
/// <para>
/// Не ссылается на WPF/Avalonia: работает только с общими членами
/// <see cref="GroupNodeViewModel"/> (<c>Marker</c>, <c>Infobases</c>, <c>Children</c>,
/// <c>FullPath</c>, <c>IsVisible</c>).
/// </para>
/// </summary>
public static class SelectionOccurrenceBuilder
{
    /// <summary>
    /// Собирает вхождения цели по текущему дереву.
    /// </summary>
    /// <param name="roots">Корни текущего дерева (<see cref="MainViewModel.GroupNodes"/>).</param>
    /// <param name="target">Цель восстановления (база или группа).</param>
    /// <param name="mode">Текущий режим отображения списка.</param>
    /// <param name="targetInfobase">
    /// Найденная база для <see cref="LastSelectionTargetKind.Infobase"/>; null — база
    /// отсутствует в списке (вхождений нет).
    /// </param>
    /// <param name="scope">
    /// Секция, в которой пользователь выделил строку (issue #187). Определяет порядок
    /// вхождений: <see cref="LastSelectionScope.Home"/> — сначала строка физической
    /// группы, затем копия в «Закреплённых»; <see cref="LastSelectionScope.Pinned"/> и
    /// <see cref="LastSelectionScope.Auto"/> — сначала «Закреплённые» (прежнее поведение).
    /// </param>
    /// <returns>
    /// Для плоского режима — единственное <see cref="SelectionOccurrenceKind.Flat"/>;
    /// для базы — <see cref="SelectionOccurrenceKind.Pinned"/>, если она видна в
    /// «Закреплённых», и <see cref="SelectionOccurrenceKind.Group"/> с путём её домашнего
    /// узла (физическая группа, «Без группы» — пустой путь). Для группы — её собственный
    /// путь, если узел есть в дереве. Порядок зависит от <paramref name="scope"/>.
    /// </returns>
    public static IReadOnlyList<SelectionOccurrence> Build(
        IEnumerable<GroupNodeViewModel>? roots,
        LastSelectionTarget target,
        SelectionListMode mode,
        Infobase? targetInfobase = null,
        LastSelectionScope scope = LastSelectionScope.Auto)
    {
        var occurrences = new List<SelectionOccurrence>(2);

        // Плоский режим не показывает дерево групп: планировщик сразу вернёт «нечего раскрывать»,
        // поэтому достаточно одного вхождения-маркера.
        if (SelectionRestoreExpansionPlanner.IsFlatMode(mode))
        {
            occurrences.Add(SelectionOccurrence.Flat(mode));
            return occurrences;
        }

        var tree = roots ?? Array.Empty<GroupNodeViewModel>();

        if (target.Kind == LastSelectionTargetKind.Infobase)
        {
            if (targetInfobase is null)
                return occurrences;

            // Вхождения базы: копия в «Закреплённых» и строка домашнего узла во «Все базы»
            // (физическая группа, «Без группы» — пустой путь). Порядок отражает сохранённую
            // секцию выделения (issue #187): для Home строка группы идёт первой, чтобы
            // планировщик раскрыл именно её и не разворачивал «Закреплённые».
            var pinned = HasPinnedOccurrence(tree, targetInfobase);
            var home = GroupNodeViewModel.FindInfobaseHomeNode(tree, targetInfobase);

            if (scope == LastSelectionScope.Home)
            {
                if (home is not null)
                    occurrences.Add(SelectionOccurrence.Group(home.FullPath));
                if (pinned)
                    occurrences.Add(SelectionOccurrence.Pinned);
            }
            else
            {
                // Auto и Pinned: приоритет «Закреплённых» (прежнее поведение).
                if (pinned)
                    occurrences.Add(SelectionOccurrence.Pinned);
                if (home is not null)
                    occurrences.Add(SelectionOccurrence.Group(home.FullPath));
            }

            return occurrences;
        }

        if (target.Kind == LastSelectionTargetKind.Group
            && FindGroupNodeByPath(tree, target.Value) is not null)
        {
            occurrences.Add(SelectionOccurrence.Group(target.Value));
        }

        return occurrences;
    }

    /// <summary>
    /// Возвращает путь/ключ узла «Закреплённые» для раскрытия, если он виден и свёрнут
    /// (issue #187). Раскрывать нужно только свёрнутый узел: у свёрнутого контейнера
    /// дочерние строки не материализуются, и восстановление последней активной строки
    /// не находит цель. Для развёрнутого/скрытого/отсутствующего узла возвращается null —
    /// физическая группа базы при этом не затрагивается.
    /// </summary>
    public static string? ResolvePinnedSectionPath(IEnumerable<GroupNodeViewModel>? roots)
    {
        if (roots is null)
            return null;

        foreach (var root in roots)
        {
            if (root.IsVisible && GroupNodeViewModel.IsPinnedNode(root) && !root.IsExpanded)
                return root.NodeKey;
        }
        return null;
    }

    /// <summary>
    /// true, если база видна как копия в узле «Закреплённые» (видимый корень с
    /// <see cref="GroupNodeViewModel.PinnedMarker"/>, содержащий ту же базу).
    /// </summary>
    private static bool HasPinnedOccurrence(
        IEnumerable<GroupNodeViewModel> roots,
        Infobase infobase)
    {
        foreach (var root in roots)
        {
            if (!root.IsVisible || !GroupNodeViewModel.IsPinnedNode(root))
                continue;
            foreach (var item in root.Infobases)
            {
                if (ReferenceEquals(item, infobase))
                    return true;
            }
        }
        return false;
    }

    /// <summary>Ищет видимый узел группы по полному пути.</summary>
    private static GroupNodeViewModel? FindGroupNodeByPath(
        IEnumerable<GroupNodeViewModel> roots,
        string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            return null;

        foreach (var root in roots)
        {
            if (!root.IsVisible)
                continue;
            var found = FindInNode(root, fullPath);
            if (found is not null)
                return found;
        }
        return null;

        static GroupNodeViewModel? FindInNode(GroupNodeViewModel node, string path)
        {
            if (node.Group is not null
                && string.Equals(node.FullPath, path, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }
            foreach (var child in node.Children)
            {
                var found = FindInNode(child, path);
                if (found is not null)
                    return found;
            }
            return null;
        }
    }
}
