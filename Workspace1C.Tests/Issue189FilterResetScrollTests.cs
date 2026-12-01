using System;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #189 «Сброс фильтра. Активная строка.»: при очистке поиска/тегов выделенная
/// строка должна оставаться в видимой области и получать фокус списка, а не теряться
/// из-за восстановления позиции прокрутки, запомненной на коротком отфильтрованном списке.
/// <para>
/// В 1.0.1.138 политика срабатывала только если строка уже была найдена к моменту
/// восстановления прокрутки, поэтому снятие фильтра для не-закреплённой базы (или при
/// отсутствии выделения в момент ввода) восстанавливало offset короткого списка — список
/// уходил в начало. Здесь покрыты: чистая политика перехода, восстановление цели из
/// снимка и source-guard обеих оболочек.
/// </para>
/// </summary>
public sealed class Issue189FilterResetScrollTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Workspace1C.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string ReadProjectFile(params string[] parts)
    {
        var path = Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray());
        Assert.True(File.Exists(path), $"Файл проекта не найден: {path}");
        return File.ReadAllText(path);
    }

    // ===================== Политика перехода =====================

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    public void Policy_IsFilterReset_OnlyWhenFilterWasActiveAndIsCleared(
        bool wasFilterActive, bool isFilterActive, bool expected)
    {
        Assert.Equal(expected, FilterResetScrollPolicy.IsFilterReset(wasFilterActive, isFilterActive));
    }

    [Fact]
    public void Policy_RevealsSelection_WhenFilterWasResetAndSelectionPreserved()
    {
        // Главный сценарий #189: фильтр был активен, снят, выделение сохранилось.
        Assert.True(FilterResetScrollPolicy.ShouldRevealSelectionOnRebuild(
            wasFilterActive: true,
            isFilterActive: false,
            selectionVisible: true));
    }

    [Fact]
    public void Policy_DoesNotReveal_WhenFilterWasNotActive()
    {
        // Обычная пересборка без фильтра: поведение восстановления позиции не меняется.
        Assert.False(FilterResetScrollPolicy.ShouldRevealSelectionOnRebuild(
            wasFilterActive: false,
            isFilterActive: false,
            selectionVisible: true));
    }

    [Fact]
    public void Policy_DoesNotReveal_WhenFilterIsStillActive()
    {
        // Фильтр включили/продолжают набирать — это не сброс фильтра.
        Assert.False(FilterResetScrollPolicy.ShouldRevealSelectionOnRebuild(
            wasFilterActive: true,
            isFilterActive: true,
            selectionVisible: true));
    }

    [Fact]
    public void Policy_DoesNotReveal_WhenSelectionIsLost()
    {
        // Выделения нет — доводить до видимой области нечего.
        Assert.False(FilterResetScrollPolicy.ShouldRevealSelectionOnRebuild(
            wasFilterActive: true,
            isFilterActive: false,
            selectionVisible: false));
    }

    [Fact]
    public void Policy_FilterResetFlag_DrivesRevealRegardlessOfAttempts()
    {
        // Флаг перехода фиксируется в TreeRebuilt, поэтому reveal не зависит от того,
        // нашлась ли строка с первой попытки (прежний источник «залипания» флага).
        Assert.True(FilterResetScrollPolicy.ShouldRevealSelectionOnFilterReset(
            filterReset: true, selectionVisible: true));
        Assert.False(FilterResetScrollPolicy.ShouldRevealSelectionOnFilterReset(
            filterReset: false, selectionVisible: true));
        Assert.False(FilterResetScrollPolicy.ShouldRevealSelectionOnFilterReset(
            filterReset: true, selectionVisible: false));
    }

    // ===================== Восстановление цели из снимка =====================

    [Theory]
    [InlineData("first")]
    [InlineData("middle")]
    [InlineData("last")]
    public void Selection_CurrentSelectionWins_WhenItSurvivedRebuild(string row)
    {
        // Первая, средняя и последняя строка ведут себя одинаково: сохранённый выбор
        // не подменяется снимком, даже если строка не закреплена.
        var current = "base-" + row;
        var snapshot = "base-" + row;

        Assert.Equal(current, FilterResetScrollPolicy.ResolveSelectionAfterFilterReset(
            current, snapshot, filterReset: true));
    }

    [Fact]
    public void Selection_SnapshotRestoresUnpinnedBase_WhenModelLostSelection()
    {
        // 7OH: «если выделенной базы при активном поиске нет в закреплениях — текущая
        // строка не сохраняется». Дерево прислало пустой SelectedItem после пересборки —
        // возвращаем снимок (строка не-закреплённой базы).
        const string snapshot = "unpinned-base";

        var resolved = FilterResetScrollPolicy.ResolveSelectionAfterFilterReset(
            current: (string?)null, snapshot, filterReset: true);

        Assert.Equal(snapshot, resolved);
    }

    [Fact]
    public void Selection_SnapshotIsIgnored_WhenNotAFilterReset()
    {
        // Обычная пересборка не должна «воскрешать» прежний выбор из снимка.
        Assert.Null(FilterResetScrollPolicy.ResolveSelectionAfterFilterReset(
            current: (string?)null, snapshot: "old", filterReset: false));
    }

    [Fact]
    public void Selection_PreservedWhileFilterResetPending()
    {
        // Пока идёт возврат строки после сброса фильтра, пустой SelectedItem
        // (плоский список заменён сгруппированным) не должен очищать модель.
        Assert.True(SelectionRestoreSequence.ShouldPreserveModelSelection(
            restorePending: false,
            treeChanging: false,
            groupExpansionInProgress: false,
            filterResetPending: true));

        Assert.False(SelectionRestoreSequence.ShouldPreserveModelSelection(
            restorePending: false,
            treeChanging: false,
            groupExpansionInProgress: false,
            filterResetPending: false));
    }

    [Fact]
    public void Selection_PinnedBaseRestoresPinnedOccurrence_AndUnpinnedRestoresHome()
    {
        // Паритет с issue #187: секция выделения определяет, какую копию вернуть.
        var (pinnedTarget, roots) = CreatePinnedBaseInGroup();
        Assert.True(GroupNodeViewModel.IsPinnedNode(
            RevealPlanner.PlanRestoreLeaf(roots, pinnedTarget, LastSelectionScope.Pinned)!));
        Assert.False(GroupNodeViewModel.IsPinnedNode(
            RevealPlanner.PlanRestoreLeaf(roots, pinnedTarget, LastSelectionScope.Home)!));

        var (unpinnedTarget, unpinnedRoots) = CreateUnpinnedBaseInGroup();
        var unpinnedHome = RevealPlanner.PlanRestoreLeaf(
            unpinnedRoots, unpinnedTarget, LastSelectionScope.Home);
        Assert.NotNull(unpinnedHome);
        Assert.False(GroupNodeViewModel.IsPinnedNode(unpinnedHome!));
        Assert.Equal("A / B", unpinnedHome.FullPath);
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData("", false, false)]
    [InlineData("   ", false, false)]
    [InlineData("база", false, true)]
    [InlineData(null, true, true)]
    public void Policy_IsFilterActive_MatchesSearchAndTags(string? searchText, bool hasTagFilter, bool expected)
    {
        Assert.Equal(expected, FilterResetScrollPolicy.IsFilterActive(searchText, hasTagFilter));
    }

    // ===================== WPF source-guard =====================

    [Fact]
    public void Wpf_FixesFilterTransitionOnceAndRevealsSelectedRow()
    {
        var scroll = ReadProjectFile("Workspace1C", "Views", "MainWindow.Scroll.cs");
        var tree = ReadProjectFile("Workspace1C", "Views", "MainWindow.Tree.cs");
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");

        // Переход фиксируется в TreeRebuilt, а не в конце успешного восстановления прокрутки.
        Assert.Contains("_filterActiveBeforeRebuild", scroll, StringComparison.Ordinal);
        Assert.Contains("FilterResetScrollPolicy.IsFilterReset(", scroll, StringComparison.Ordinal);
        Assert.Contains("private bool UpdateFilterResetState()", scroll, StringComparison.Ordinal);
        Assert.Contains("var filterReset = UpdateFilterResetState();", window, StringComparison.Ordinal);

        // Снимок выделения и его возврат в модель до закрытия окна сохранения выбора.
        Assert.Contains("_selectionBeforeRebuild =", window, StringComparison.Ordinal);
        Assert.Contains("private void PrepareFilterResetSelection(bool filterReset)", scroll, StringComparison.Ordinal);
        Assert.Contains("PrepareFilterResetSelection(filterReset);", window, StringComparison.Ordinal);
        Assert.Contains("FilterResetScrollPolicy.ResolveSelectionAfterFilterReset(", scroll, StringComparison.Ordinal);
        Assert.Contains("ExpandRestorePathForNode(", scroll, StringComparison.Ordinal);

        // При сбросе фильтра — прокрутка к выделенной строке и фокус списка.
        Assert.Contains("_filterResetPending", scroll, StringComparison.Ordinal);
        Assert.Contains("FilterResetScrollPolicy.ShouldRevealSelectionOnFilterReset(", scroll, StringComparison.Ordinal);
        Assert.Contains("RevealSelectedAfterFilterReset();", scroll, StringComparison.Ordinal);
        Assert.Contains("ScrollSelectedIntoView(item)", scroll, StringComparison.Ordinal);
        Assert.Contains("item.Focus()", scroll, StringComparison.Ordinal);

        // Восстановление offset/якоря стоит ПОСЛЕ ветки политики: она завершается return,
        // поэтому при сбросе фильтра сохранённый offset (обычно 0) не применяется.
        var policyIndex = scroll.IndexOf(
            "FilterResetScrollPolicy.ShouldRevealSelectionOnFilterReset(", StringComparison.Ordinal);
        var revealIndex = scroll.IndexOf(
            "RevealSelectedAfterFilterReset();", policyIndex, StringComparison.Ordinal);
        var returnIndex = scroll.IndexOf("return;", revealIndex, StringComparison.Ordinal);
        var offsetIndex = scroll.IndexOf(
            "ScrollToVerticalOffset(_treeScrollOffset)", policyIndex, StringComparison.Ordinal);

        Assert.True(policyIndex >= 0 && revealIndex > policyIndex && returnIndex > revealIndex,
            "Ветка сброса фильтра должна завершаться return после прокрутки к выделенной строке.");
        Assert.True(offsetIndex > returnIndex,
            "Восстановление запомненного offset не должно выполняться при сбросе фильтра.");

        // Reveal ищет строку в нужном вхождении (Pinned/Home) и не теряет цель снимка.
        Assert.Contains("_filterResetTarget", tree, StringComparison.Ordinal);
        Assert.Contains("var containerHome = revealToHome ? leaf : filterResetHome;", tree, StringComparison.Ordinal);
        Assert.Contains("FindTargetContainer(target, containerHome)", tree, StringComparison.Ordinal);
        Assert.Contains("_filterResetPending", tree, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_SelectionClearedEvent_PreservesSelectionWhileFilterResetPending()
    {
        var tree = ReadProjectFile("Workspace1C", "Views", "MainWindow.Tree.cs");

        var guardIndex = tree.IndexOf("ShouldPreserveModelSelection(", StringComparison.Ordinal);
        Assert.True(guardIndex >= 0, "Не найден guard сохранения выбора модели.");
        var guardCall = tree.Substring(guardIndex, Math.Min(260, tree.Length - guardIndex));
        Assert.Contains("_filterResetPending", guardCall, StringComparison.Ordinal);
    }

    // ===================== Avalonia source-guard =====================

    [Fact]
    public void Avalonia_FixesFilterTransitionOnceAndRevealsSelectedRow()
    {
        var scroll = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Scroll.cs");
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");

        Assert.Contains("_filterActiveBeforeRebuild", scroll, StringComparison.Ordinal);
        Assert.Contains("FilterResetScrollPolicy.IsFilterReset(", scroll, StringComparison.Ordinal);
        Assert.Contains("private bool UpdateFilterResetState()", scroll, StringComparison.Ordinal);
        Assert.Contains("var filterReset = UpdateFilterResetState();", window, StringComparison.Ordinal);

        // Снимок выделения и его возврат в модель до отложенного восстановления.
        Assert.Contains("_selectionBeforeRebuild =", window, StringComparison.Ordinal);
        Assert.Contains("private void PrepareFilterResetSelection(bool filterReset)", scroll, StringComparison.Ordinal);
        Assert.Contains("PrepareFilterResetSelection(filterReset);", window, StringComparison.Ordinal);
        Assert.Contains("FilterResetScrollPolicy.ResolveSelectionAfterFilterReset(", scroll, StringComparison.Ordinal);
        Assert.Contains("ExpandRestorePathForNode(", scroll, StringComparison.Ordinal);

        // При сбросе фильтра строка ищется в нужном вхождении и доводится до видимой области.
        Assert.Contains("_filterResetPending", scroll, StringComparison.Ordinal);
        Assert.Contains("_filterResetTarget", scroll, StringComparison.Ordinal);
        Assert.Contains("RevealPlanner.PlanRestoreLeaf(", scroll, StringComparison.Ordinal);
        Assert.Contains("FindRestoreRow(target, home, scope)", scroll, StringComparison.Ordinal);
        Assert.Contains("EnsureDataVisible(target, scrollHome)", scroll, StringComparison.Ordinal);
        Assert.Contains("focusRow?.Focus();", scroll, StringComparison.Ordinal);

        // Применение сохранённого offset — только в else-ветке, то есть НЕ при сбросе фильтра.
        var resetIndex = scroll.IndexOf(
            "if (filterReset && target is not null)", StringComparison.Ordinal);
        var offsetIndex = scroll.IndexOf(
            "else if (_treeScrollOffset is { } offset", resetIndex, StringComparison.Ordinal);

        Assert.True(resetIndex >= 0, "Не найдена ветка сброса фильтра в Avalonia.");
        Assert.True(offsetIndex > resetIndex,
            "Сохранённый offset должен применяться только вне ветки сброса фильтра.");
    }

    // ===================== Вспомогательные методы =====================

    /// <summary>
    /// Дерево: «Закреплённые» с копией базы и физическая группа A / B с той же строкой.
    /// </summary>
    private static (Infobase Target, GroupNodeViewModel[] Roots) CreatePinnedBaseInGroup()
    {
        var target = CreateBase("Закреплённая", "A / B");

        var pinned = new GroupNodeViewModel(null, marker: GroupNodeViewModel.PinnedMarker);
        pinned.Infobases.Add(target);

        var a = new GroupNodeViewModel(new Group { Id = "a", Name = "A" });
        var b = new GroupNodeViewModel(new Group { Id = "b", Name = "B" }, parent: a);
        a.Children.Add(b);
        b.Infobases.Add(target);

        return (target, new[] { pinned, a });
    }

    /// <summary>Дерево без узла «Закреплённые»: база только в физической группе A / B.</summary>
    private static (Infobase Target, GroupNodeViewModel[] Roots) CreateUnpinnedBaseInGroup()
    {
        var target = CreateBase("Незакреплённая", "A / B");

        var a = new GroupNodeViewModel(new Group { Id = "a", Name = "A" });
        var b = new GroupNodeViewModel(new Group { Id = "b", Name = "B" }, parent: a);
        a.Children.Add(b);
        b.Infobases.Add(target);

        return (target, new[] { a });
    }

    private static Infobase CreateBase(string name, string group) => new()
    {
        Id = "id-" + name,
        Name = name,
        Group = group,
        Connection = new ConnectionSettings
        {
            Type = ConnectionType.File,
            FilePath = @"C:\bases\demo"
        }
    };
}
