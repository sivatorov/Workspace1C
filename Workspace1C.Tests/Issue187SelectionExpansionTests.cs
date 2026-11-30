using System;
using System.Collections.Generic;
using System.IO;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #187: после исправления запоминания текущей строки (issue #182) база
/// восстанавливалась в «Закреплённых», но дополнительно раскрывалась её физическая
/// папка. Здесь покрыта платформенно-независимая политика
/// <see cref="SelectionRestoreExpansionPlanner"/>: по цели, списку её вхождений и
/// текущему режиму списка она определяет, какие пути действительно нужно раскрыть.
/// Тесты не используют UI и не зависят от WPF/Avalonia.
/// </summary>
public sealed class Issue187SelectionExpansionTests
{
    private const string TargetId = "base-187";

    private static LastSelectionTarget InfobaseTarget(string id = TargetId) =>
        new(LastSelectionTargetKind.Infobase, id);

    private static LastSelectionTarget GroupTarget(string path) =>
        new(LastSelectionTargetKind.Group, path);

    // ===================== Закреплённая база =====================

    [Fact]
    public void PinnedInfobaseInNestedGroup_DoesNotExpandPhysicalGroup()
    {
        // Закреплённая база лежит в A / B / C и видна в «Закреплённых».
        var occurrences = new[]
        {
            SelectionOccurrence.Pinned,
            SelectionOccurrence.Group("A / B / C")
        };

        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(), occurrences, SelectionListMode.Grouped);

        // Главный сценарий issue #187: физическая папка НЕ раскрывается.
        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
        Assert.DoesNotContain("A", plan.PathsToExpand);
        Assert.DoesNotContain("A / B", plan.PathsToExpand);
        Assert.DoesNotContain("A / B / C", plan.PathsToExpand);
    }

    [Fact]
    public void PinnedInfobase_WithCollapsedPinnedNode_ExpandsOnlyPinnedSection()
    {
        // Если узел «Закреплённые» не корневой и свёрнут, раскрывается только он —
        // и ничего из физической группы.
        var occurrences = new[]
        {
            SelectionOccurrence.Pinned,
            SelectionOccurrence.Group("A / B")
        };

        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(), occurrences, SelectionListMode.Grouped,
            pinnedSectionPath: "Закреплённые");

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Equal(new[] { "Закреплённые" }, plan.PathsToExpand);
        Assert.DoesNotContain("A / B", plan.PathsToExpand);
    }

    [Fact]
    public void PinnedInfobase_RootPinnedNode_ExpandsNothing()
    {
        // Корневой узел «Закреплённые» виден всегда — раскрывать нечего.
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Pinned },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    // ===================== Незакреплённая база =====================

    [Fact]
    public void UnpinnedInfobaseInDeepGroup_ExpandsAncestorChain()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Group("A / B / C") },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Equal(new[] { "A", "A / B", "A / B / C" }, plan.PathsToExpand);
    }

    [Fact]
    public void UnpinnedInfobaseWithoutGroup_IsFoundButExpandsNothing()
    {
        // База в корне «Без группы»: цель найдена, но раскрывать нечего.
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Group(string.Empty) },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void UnpinnedInfobase_NoGroupOccurrence_ReturnsNotFound()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            Array.Empty<SelectionOccurrence>(),
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.NotFound, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    // ===================== Цель — группа =====================

    [Fact]
    public void GroupTarget_ExpandsAncestorChain()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            GroupTarget("A / B / C"),
            new[] { SelectionOccurrence.Group("A / B / C") },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Equal(new[] { "A", "A / B", "A / B / C" }, plan.PathsToExpand);
    }

    [Fact]
    public void GroupTarget_NotVisible_ReturnsNotFound()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            GroupTarget("A / B / C"),
            Array.Empty<SelectionOccurrence>(),
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.NotFound, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    // ===================== Одновременное вхождение =====================

    [Fact]
    public void InfobaseInPinnedAndGroup_PrefersPinned_AndDoesNotExpandGroup()
    {
        var occurrences = new[]
        {
            SelectionOccurrence.Group("A / B"),
            SelectionOccurrence.Pinned
        };

        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(), occurrences, SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
        Assert.DoesNotContain("A", plan.PathsToExpand);
        Assert.DoesNotContain("A / B", plan.PathsToExpand);
    }

    // ===================== Плоские режимы =====================

    [Theory]
    [InlineData(SelectionListMode.AllBases)]
    [InlineData(SelectionListMode.Favorites)]
    [InlineData(SelectionListMode.Recent)]
    [InlineData(SelectionListMode.Running)]
    [InlineData(SelectionListMode.Search)]
    [InlineData(SelectionListMode.Tags)]
    public void FlatModes_ExpandNothing(SelectionListMode mode)
    {
        var occurrences = new[]
        {
            SelectionOccurrence.Pinned,
            SelectionOccurrence.Group("A / B / C"),
            SelectionOccurrence.Flat(mode)
        };

        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(), occurrences, mode);

        Assert.Equal(SelectionExpansionReason.FlatMode, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void IsFlatMode_ClassifiesModes()
    {
        Assert.False(SelectionRestoreExpansionPlanner.IsFlatMode(SelectionListMode.Grouped));
        Assert.False(SelectionRestoreExpansionPlanner.IsFlatMode(SelectionListMode.PinnedOnly));
        // Отключённая пользователем группировка — тоже плоский список (issue #187).
        Assert.True(SelectionRestoreExpansionPlanner.IsFlatMode(SelectionListMode.AllBases));
        Assert.True(SelectionRestoreExpansionPlanner.IsFlatMode(SelectionListMode.Favorites));
        Assert.True(SelectionRestoreExpansionPlanner.IsFlatMode(SelectionListMode.Recent));
        Assert.True(SelectionRestoreExpansionPlanner.IsFlatMode(SelectionListMode.Running));
        Assert.True(SelectionRestoreExpansionPlanner.IsFlatMode(SelectionListMode.Search));
        Assert.True(SelectionRestoreExpansionPlanner.IsFlatMode(SelectionListMode.Tags));
    }

    // ===================== Режим «только закреплённые» =====================

    [Fact]
    public void PinnedOnlyMode_PinnedInfobase_PinnedVisible()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Pinned },
            SelectionListMode.PinnedOnly);

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void PinnedOnlyMode_UnpinnedInfobase_ReturnsNotFound()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Group("A / B") },
            SelectionListMode.PinnedOnly);

        Assert.Equal(SelectionExpansionReason.NotFound, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void PinnedOnlyMode_GroupTarget_ReturnsNotFound()
    {
        // В режиме «только закреплённые» групп на экране нет, даже если вхождение передано.
        var plan = SelectionRestoreExpansionPlanner.Plan(
            GroupTarget("A / B"),
            new[] { SelectionOccurrence.Group("A / B") },
            SelectionListMode.PinnedOnly);

        Assert.Equal(SelectionExpansionReason.NotFound, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void PinnedOnlyMode_WithNestedPinnedSectionPath_ExpandsOnlyPinned()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Pinned, SelectionOccurrence.Group("A / B") },
            SelectionListMode.PinnedOnly,
            pinnedSectionPath: "Закреплённые");

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Equal(new[] { "Закреплённые" }, plan.PathsToExpand);
    }

    // ===================== Узел «Закреплённые»: путь и границы =====================

    [Fact]
    public void PinnedInfobase_WithNestedPinnedSectionPath_ExpandsOnlyThatPath()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Pinned, SelectionOccurrence.Group("A / B / C") },
            SelectionListMode.Grouped,
            pinnedSectionPath: "  Закреплённые / Мои  ");

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Equal(new[] { "Закреплённые / Мои" }, plan.PathsToExpand);
        Assert.DoesNotContain("A / B / C", plan.PathsToExpand);
    }

    [Fact]
    public void PinnedInfobase_WhitespacePinnedSectionPath_ExpandsNothing()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Pinned },
            SelectionListMode.Grouped,
            pinnedSectionPath: "   ");

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void PinnedInfobase_WithoutGroupOccurrence_ExpandsNothing()
    {
        // Закреплённая база вне групп (группа удалена/не построена): видима только копия
        // в «Закреплённых», раскрывать физическую папку нечего и не нужно.
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Pinned },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    // ===================== Незакреплённая база: границы пути =====================

    [Fact]
    public void UnpinnedInfobase_SingleLevelGroup_ExpandsThatGroup()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Group("A") },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Equal(new[] { "A" }, plan.PathsToExpand);
    }

    [Fact]
    public void UnpinnedInfobase_WhitespaceGroupPath_IsFoundButExpandsNothing()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Group("   ") },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void GroupedMode_FlatOccurrenceOnly_ReturnsNotFound()
    {
        // Плоское вхождение не делает цель видимой в дереве групп.
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(),
            new[] { SelectionOccurrence.Flat(SelectionListMode.Favorites) },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.NotFound, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    // ===================== Цель-группа: границы пути =====================

    [Fact]
    public void GroupTarget_WithEmptyPath_ReturnsNotFound()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            GroupTarget(string.Empty),
            new[] { SelectionOccurrence.Group(string.Empty) },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.NotFound, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void GroupTarget_SingleLevel_ExpandsThatGroup()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            GroupTarget("A"),
            new[] { SelectionOccurrence.Group("A") },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Equal(new[] { "A" }, plan.PathsToExpand);
    }

    [Fact]
    public void GroupTarget_EmptyOccurrencePath_FallsBackToTargetValue()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            GroupTarget("A / B"),
            new[] { SelectionOccurrence.Group(string.Empty) },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Equal(new[] { "A", "A / B" }, plan.PathsToExpand);
    }

    [Fact]
    public void GroupTarget_OccurrencePathWinsOverTargetValue()
    {
        // Вхождение отражает фактически видимый узел: используется его путь,
        // а не устаревшее сохранённое значение цели.
        var plan = SelectionRestoreExpansionPlanner.Plan(
            GroupTarget("stale"),
            new[] { SelectionOccurrence.Group("A / B") },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Equal(new[] { "A", "A / B" }, plan.PathsToExpand);
    }

    [Fact]
    public void GroupTarget_UntrimmedOccurrencePath_IsNormalized()
    {
        var occurrence = new SelectionOccurrence(
            SelectionOccurrenceKind.Group, " A / B ", SelectionListMode.Grouped);

        var plan = SelectionRestoreExpansionPlanner.Plan(
            GroupTarget("A / B"),
            new[] { occurrence },
            SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Equal(new[] { "A", "A / B" }, plan.PathsToExpand);
    }

    // ===================== Плоский режим: приоритет над целью =====================

    [Fact]
    public void FlatMode_TakesPrecedenceOverNoneTarget()
    {
        // Даже при пустой цели плоский режим — это «нечего раскрывать», а не «не найдено».
        var plan = SelectionRestoreExpansionPlanner.Plan(
            LastSelectionTarget.None, null, SelectionListMode.Favorites);

        Assert.Equal(SelectionExpansionReason.FlatMode, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void FlatMode_WithNullOccurrences_ReturnsFlatMode()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget(), null, SelectionListMode.AllBases);

        Assert.Equal(SelectionExpansionReason.FlatMode, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    // ===================== Цель не найдена =====================

    [Fact]
    public void NotFound_ReturnsEmptyWithNotFoundReason()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            InfobaseTarget("missing"), null, SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.NotFound, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    [Fact]
    public void NoneTarget_ReturnsNotFound()
    {
        var plan = SelectionRestoreExpansionPlanner.Plan(
            LastSelectionTarget.None, null, SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.NotFound, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    // ===================== Платформенная независимость =====================

    [Fact]
    public void Policy_DoesNotReferenceWpfOrAvalonia()
    {
        // Политика обязана оставаться чистой: никаких ссылок на WPF/Avalonia,
        // иначе её нельзя использовать обеими оболочками и тестировать без UI.
        var source = ReadProjectFile(
            "Workspace1C", "Services", "SelectionRestoreExpansionPlanner.cs");

        Assert.Contains("namespace Workspace1C.Services", source, StringComparison.Ordinal);
        // Проверяем именно ссылки на платформы (using/полные имена), а не упоминания
        // WPF/Avalonia в пояснительных комментариях.
        Assert.DoesNotContain("using System.Windows", source, StringComparison.Ordinal);
        Assert.DoesNotContain("System.Windows.", source, StringComparison.Ordinal);
        Assert.DoesNotContain("PresentationFramework", source, StringComparison.Ordinal);
        Assert.DoesNotContain("using Avalonia", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Avalonia.", source, StringComparison.Ordinal);
    }

    // ===================== Вспомогательные методы =====================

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
}
