using System;
using System.Collections.Generic;

namespace Workspace1C.Services;

/// <summary>
/// Текущий режим отображения списка баз (issue #187). От режима зависит, какое
/// вхождение строки видит пользователь и, следовательно, что вообще нужно раскрывать.
/// </summary>
public enum SelectionListMode
{
    /// <summary>Дерево групп: «Закреплённые», физические папки, «Без группы».</summary>
    Grouped,

    /// <summary>Плоский список «Все базы» — группировка отключена пользователем.</summary>
    AllBases,

    /// <summary>Показаны только «Закреплённые» (дерево из одного узла).</summary>
    PinnedOnly,

    /// <summary>Плоский список «Избранное» — дерева групп нет.</summary>
    Favorites,

    /// <summary>Плоский список «Недавние» — дерева групп нет.</summary>
    Recent,

    /// <summary>Плоский список «Запущенные» — дерева групп нет.</summary>
    Running,

    /// <summary>Плоский список результатов поиска — дерева групп нет.</summary>
    Search,

    /// <summary>Плоский список по тегам — дерева групп нет.</summary>
    Tags
}

/// <summary>Вид вхождения цели восстановления в текущем дереве/списке (issue #187).</summary>
public enum SelectionOccurrenceKind
{
    /// <summary>Копия строки в специальном узле «Закреплённые».</summary>
    Pinned,

    /// <summary>Строка в физической группе; <see cref="SelectionOccurrence.Path"/> — полный путь группы.</summary>
    Group,

    /// <summary>Строка в плоском режиме (без групп).</summary>
    Flat
}

/// <summary>
/// Одно вхождение цели восстановления в текущем представлении списка (issue #187).
/// Цель (база) может встречаться дважды: как копия в «Закреплённых» и как строка в
/// своей физической группе. Планировщик раскрытия должен знать ОБА вхождения, чтобы
/// выбрать фактически видимое и не раскрывать лишнюю папку.
/// </summary>
/// <param name="Kind">Вид вхождения.</param>
/// <param name="Path">
/// Для <see cref="SelectionOccurrenceKind.Group"/> — полный путь физической группы;
/// для остальных видов — пустая строка.
/// </param>
/// <param name="FlatMode">
/// Для <see cref="SelectionOccurrenceKind.Flat"/> — конкретный плоский режим;
/// для остальных видов значение не используется.
/// </param>
public readonly record struct SelectionOccurrence(
    SelectionOccurrenceKind Kind,
    string Path,
    SelectionListMode FlatMode)
{
    /// <summary>Копия строки в узле «Закреплённые».</summary>
    public static SelectionOccurrence Pinned =>
        new(SelectionOccurrenceKind.Pinned, string.Empty, SelectionListMode.Grouped);

    /// <summary>Строка в физической группе с указанным полным путём.</summary>
    public static SelectionOccurrence Group(string? path) =>
        new(SelectionOccurrenceKind.Group, (path ?? string.Empty).Trim(), SelectionListMode.Grouped);

    /// <summary>Строка в плоском режиме (без групп).</summary>
    public static SelectionOccurrence Flat(SelectionListMode mode) =>
        new(SelectionOccurrenceKind.Flat, string.Empty, mode);
}

/// <summary>
/// Причина, по которой планировщик вернул тот или иной набор путей раскрытия (issue #187).
/// Используется для диагностической записи в <see cref="RevealTrace"/>, чтобы по журналу
/// было видно, почему после перезапуска раскрыта (или не раскрыта) папка.
/// </summary>
public enum SelectionExpansionReason
{
    /// <summary>Цель не найдена в текущем представлении — раскрывать нечего.</summary>
    NotFound,

    /// <summary>Цель видна в «Закреплённых» — раскрывается только путь до этого узла.</summary>
    PinnedVisible,

    /// <summary>Цель видна в физической группе — раскрывается цепочка её предков.</summary>
    GroupPath,

    /// <summary>Плоский режим списка — раскрывать нечего.</summary>
    FlatMode
}

/// <summary>
/// Результат планирования раскрытия при восстановлении последней активной строки (issue #187).
/// </summary>
/// <param name="PathsToExpand">
/// Пути групп, которые нужно раскрыть (в порядке от корня к листу). Пустой список —
/// раскрывать нечего (цель уже видна, плоский режим или цель не найдена).
/// </param>
/// <param name="Reason">Причина решения — для журнала <see cref="RevealTrace"/>.</param>
public readonly record struct SelectionExpansionPlan(
    IReadOnlyList<string> PathsToExpand,
    SelectionExpansionReason Reason)
{
    /// <summary>План «ничего не раскрывать» с указанной причиной.</summary>
    public static SelectionExpansionPlan None(SelectionExpansionReason reason) =>
        new(Array.Empty<string>(), reason);

    /// <summary>true, если раскрывать нечего.</summary>
    public bool IsEmpty => PathsToExpand.Count == 0;
}

/// <summary>
/// Чистая платформенно-независимая политика «что раскрывать» при восстановлении
/// последней активной строки списка баз (issue #187). Не ссылается на WPF/Avalonia:
/// одинаково используется обеими оболочками и покрывается юнит-тестами без UI.
/// <para>
/// Корень issue #187: после исправления запоминания строки (issue #182) текущая база
/// корректно восстанавливалась в «Закреплённых», но код дополнительно раскрывал
/// физическую папку <c>ib.Group</c>, где эта база лежит. В результате при перезапуске
/// разворачивалась лишняя ветка дерева. Правильное правило — раскрывать предков только
/// того вхождения, которое ФАКТИЧЕСКИ ВИДНО в текущем режиме:
/// </para>
/// <list type="bullet">
/// <item>цель видна в «Закреплённых» → раскрывается только путь до узла «Закреплённые»
/// (обычно пустой, если узел корневой); физическая группа НЕ раскрывается;</item>
/// <item>цель не закреплена → раскрывается цепочка предков её физической группы;</item>
/// <item>цель — группа → раскрывается цепочка предков этой группы;</item>
/// <item>плоские режимы (Favorites/Recent/Running/Search/Tags) → ничего не раскрывается;</item>
/// <item>режим «только закреплённые» → раскрывается только «Закреплённые» (физических
/// групп на экране нет), цель-группа в нём не видна;</item>
/// <item>цель встречается и в «Закреплённых», и в группе → выбирается вхождение
/// сохранённой секции выделения (issue #187): для <see cref="LastSelectionScope.Home"/>
/// раскрывается цепочка физической группы, для <see cref="LastSelectionScope.Pinned"/>
/// и <see cref="LastSelectionScope.Auto"/> — «Закреплённые»;</item>
/// <item>цель не найдена → пустой список, <see cref="SelectionExpansionReason.NotFound"/>.</item>
/// </list>
/// <para>
/// ВАЖНО (контракт): <c>occurrences</c> должен содержать ТОЛЬКО фактически видимые
/// вхождения цели — скрытый узел «Закреплённые» или скрытая группа не должны попадать
/// в список. Проверку видимости выполняет построитель вхождений
/// (<c>SelectionOccurrenceBuilder</c>, см. <c>GroupNodeViewModel.IsVisible</c>), поэтому
/// политика остаётся чистой и не знает о UI-дереве.
/// </para>
/// </summary>
public static class SelectionRestoreExpansionPlanner
{
    /// <summary>
    /// Строит план раскрытия групп для восстановления последней активной строки.
    /// </summary>
    /// <param name="target">Цель восстановления (вид строки и значение), см. <see cref="LastSelectionRestorePlanner"/>.</param>
    /// <param name="occurrences">
    /// Вхождения цели в текущем представлении списка: копия в «Закреплённых»,
    /// строка в физической группе, вхождение в плоском режиме. Должны передаваться
    /// только ВИДИМЫЕ вхождения (см. контракт в описании класса). Может быть
    /// null/пустым — это трактуется как «цель не найдена».
    /// </param>
    /// <param name="mode">Текущий режим отображения списка.</param>
    /// <param name="pinnedSectionPath">
    /// Путь/идентификатор узла «Закреплённые» для раскрытия. Пусто (по умолчанию) —
    /// узел корневой и раскрывать его не нужно. Значение не является физической группой
    /// и применяется только в ветке <see cref="SelectionExpansionReason.PinnedVisible"/>.
    /// </param>
    /// <param name="scope">
    /// Сохранённая секция выделения (issue #187). Для <see cref="LastSelectionScope.Home"/>
    /// приоритет отдаётся строке физической группы (даже если копия видна в
    /// «Закреплённых»); для <see cref="LastSelectionScope.Pinned"/> и
    /// <see cref="LastSelectionScope.Auto"/> — прежний приоритет «Закреплённых».
    /// </param>
    /// <returns>Пути для раскрытия и причина решения для <see cref="RevealTrace"/>.</returns>
    public static SelectionExpansionPlan Plan(
        LastSelectionTarget target,
        IReadOnlyList<SelectionOccurrence>? occurrences,
        SelectionListMode mode,
        string? pinnedSectionPath = null,
        LastSelectionScope scope = LastSelectionScope.Auto)
    {
        // Плоские режимы не показывают дерево групп: раскрывать нечего независимо от
        // того, где ещё встречается цель (issue #187). Проверяется первым: даже для
        // пустой цели плоский режим — это «нечего раскрывать», а не «не найдено».
        if (IsFlatMode(mode))
            return SelectionExpansionPlan.None(SelectionExpansionReason.FlatMode);

        if (target.IsNone)
            return SelectionExpansionPlan.None(SelectionExpansionReason.NotFound);

        var list = occurrences ?? Array.Empty<SelectionOccurrence>();

        // Режим «только закреплённые»: на экране нет физических групп, поэтому видима
        // лишь копия в «Закреплённых». Цель-группа здесь не отображается вообще.
        if (mode == SelectionListMode.PinnedOnly)
        {
            return target.Kind == LastSelectionTargetKind.Infobase
                   && HasOccurrence(list, SelectionOccurrenceKind.Pinned)
                ? PinnedPlan(pinnedSectionPath)
                : SelectionExpansionPlan.None(SelectionExpansionReason.NotFound);
        }

        // Цель — группа: раскрываем цепочку её предков (включая саму группу), как это
        // уже делалось для групп до issue #187. Путь берём из вхождения (он отражает
        // фактически видимый узел), а при его отсутствии — из значения цели.
        if (target.Kind == LastSelectionTargetKind.Group)
        {
            if (!TryGetGroupPath(list, out var groupOccurrencePath))
                return SelectionExpansionPlan.None(SelectionExpansionReason.NotFound);

            var effectiveGroupPath = groupOccurrencePath.Length == 0
                ? (target.Value ?? string.Empty).Trim()
                : groupOccurrencePath;
            var groupAncestors = LastSelectionRestorePlanner.GetGroupAncestorPaths(effectiveGroupPath);
            return groupAncestors.Count == 0
                ? SelectionExpansionPlan.None(SelectionExpansionReason.NotFound)
                : new SelectionExpansionPlan(groupAncestors, SelectionExpansionReason.GroupPath);
        }

        if (target.Kind != LastSelectionTargetKind.Infobase)
            return SelectionExpansionPlan.None(SelectionExpansionReason.NotFound);

        // issue #187: если пользователь работал со строкой в физической группе,
        // восстанавливаем именно её — раскрываем цепочку её предков и НЕ разворачиваем
        // «Закреплённые». Секция Auto/Pinned сохраняет прежний приоритет «Закреплённых»
        // (именно он раскрывал лишнюю папку после перезапуска, issue #187).
        if (scope == LastSelectionScope.Home
            && TryGetGroupPath(list, out var preferredHomePath))
        {
            var preferredAncestors = LastSelectionRestorePlanner.GetGroupAncestorPaths(preferredHomePath);
            return new SelectionExpansionPlan(preferredAncestors, SelectionExpansionReason.GroupPath);
        }

        // Приоритет «Закреплённых»: если копия видна там, физическую группу НЕ раскрываем.
        if (HasOccurrence(list, SelectionOccurrenceKind.Pinned))
            return PinnedPlan(pinnedSectionPath);

        // Не закреплена — раскрываем цепочку предков физической группы, где она лежит.
        if (TryGetGroupPath(list, out var groupPath))
        {
            var ancestors = LastSelectionRestorePlanner.GetGroupAncestorPaths(groupPath);
            // Путь группы пуст — база лежит в корне («Без группы»), раскрывать нечего,
            // но цель всё равно найдена и видима (Reason = GroupPath).
            return new SelectionExpansionPlan(ancestors, SelectionExpansionReason.GroupPath);
        }

        return SelectionExpansionPlan.None(SelectionExpansionReason.NotFound);
    }

    /// <summary>
    /// true, если режим списка является плоским (без дерева групп). В таких режимах
    /// раскрытие групп не имеет смысла (issue #187).
    /// </summary>
    public static bool IsFlatMode(SelectionListMode mode) =>
        mode is SelectionListMode.AllBases
            or SelectionListMode.Favorites
            or SelectionListMode.Recent
            or SelectionListMode.Running
            or SelectionListMode.Search
            or SelectionListMode.Tags;

    /// <summary>
    /// План для видимой в «Закреплённых» цели: раскрывается только путь до этого узла,
    /// физическая группа не затрагивается.
    /// </summary>
    private static SelectionExpansionPlan PinnedPlan(string? pinnedSectionPath)
    {
        var path = (pinnedSectionPath ?? string.Empty).Trim();
        if (path.Length == 0)
            return SelectionExpansionPlan.None(SelectionExpansionReason.PinnedVisible);

        return new SelectionExpansionPlan(
            new[] { path },
            SelectionExpansionReason.PinnedVisible);
    }

    private static bool HasOccurrence(
        IReadOnlyList<SelectionOccurrence> occurrences,
        SelectionOccurrenceKind kind)
    {
        for (var i = 0; i < occurrences.Count; i++)
        {
            if (occurrences[i].Kind == kind)
                return true;
        }
        return false;
    }

    private static bool TryGetGroupPath(
        IReadOnlyList<SelectionOccurrence> occurrences,
        out string groupPath)
    {
        for (var i = 0; i < occurrences.Count; i++)
        {
            var occurrence = occurrences[i];
            if (occurrence.Kind != SelectionOccurrenceKind.Group)
                continue;

            // Path у record struct по умолчанию может быть null (default/прямой конструктор):
            // нормализуем, чтобы политика не падала на некорректном вхождении.
            groupPath = (occurrence.Path ?? string.Empty).Trim();
            return true;
        }

        groupPath = string.Empty;
        return false;
    }
}
