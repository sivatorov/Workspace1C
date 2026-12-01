using System;
using Workspace1C.Services;

namespace Workspace1C.ViewModels;

/// <summary>
/// Секция выделения последней строки списка баз (issue #187). Общая часть WPF- и
/// Avalonia-версии <see cref="MainViewModel"/>: закреплённая база присутствует в дереве
/// дважды, поэтому после перезапуска нужно восстановить именно ту копию, с которой
/// работал пользователь. Хранение и подавление записи вынесены в
/// <see cref="SelectionScopeTracker"/> и покрыты юнит-тестами без UI.
/// </summary>
public partial class MainViewModel
{
    private readonly SelectionScopeTracker _selectionScopeTracker = new();

    /// <summary>
    /// Сохранённая секция выделения (issue #187): <c>Pinned</c> — «Закреплённые»,
    /// <c>Home</c> — физическая группа, пусто — автоопределение (прежнее поведение).
    /// </summary>
    public string LastSelectionScope => _selectionScopeTracker.RawScope;

    /// <summary>Разобранная секция выделения последней строки (issue #187).</summary>
    public LastSelectionScope SavedSelectionScope => _selectionScopeTracker.Scope;

    /// <summary>
    /// Запоминает секцию пользовательского выбора строки (issue #187): клик по
    /// <c>PinnedInfobaseItem</c> — <see cref="LastSelectionScope.Pinned"/>, по обычной
    /// строке <c>Infobase</c> — <see cref="LastSelectionScope.Home"/>. Во время
    /// программного восстановления выделения запись подавляется
    /// (<see cref="SuppressSelectionScopeSave"/>). Возвращает true, если значение
    /// изменилось и настройки нужно сохранить.
    /// </summary>
    public bool RememberSelectionScope(LastSelectionScope scope)
    {
        if (!_selectionScopeTracker.Remember(scope))
            return false;

        OnSelectionScopeChanged();
        return true;
    }

    /// <summary>
    /// Открывает область подавления записи секции выделения (issue #187): программное
    /// восстановление строки не должно перезаписывать сохранённое пользователем место.
    /// </summary>
    public IDisposable SuppressSelectionScopeSave() => _selectionScopeTracker.Suppress();

    /// <summary>
    /// Раскрывает (в модели) цепочку групп до узла, в котором находится строка выделения
    /// (issue #189). Нужно после сброса фильтра: сгруппированное дерево возвращает
    /// сохранённую свёрнутость групп, и строка выбранной базы может оказаться внутри
    /// свёрнутой группы — её контейнер не материализуется, и прокрутка к строке
    /// невозможна. Для служебных узлов («Закреплённые», «Без группы») физического пути
    /// нет, поэтому используется <see cref="GroupNodeViewModel.NodeKey"/>.
    /// </summary>
    /// <param name="node">Узел-владелец строки (домашняя группа или «Закреплённые»).</param>
    public void ExpandRestorePathForNode(GroupNodeViewModel? node)
    {
        if (node is null)
            return;

        var path = string.IsNullOrWhiteSpace(node.FullPath) ? node.NodeKey : node.FullPath;
        ExpandGroupPathForRestore(path);
    }

    /// <summary>Загружает сохранённую секцию выделения из настроек (issue #187).</summary>
    internal void LoadSelectionScope(string? rawScope) => _selectionScopeTracker.Load(rawScope);

    /// <summary>
    /// Платформенный хук сохранения изменённой секции (issue #187): WPF планирует
    /// отложенное сохранение настроек, Avalonia обновляет кэш <c>_settings</c>.
    /// </summary>
    partial void OnSelectionScopeChanged();
}
