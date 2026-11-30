using System;
using System.IO;
using System.Linq;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #189 «Сброс фильтра. Активная строка.»: при очистке поиска/тегов выделенная
/// строка должна оставаться в видимой области и получать фокус списка, а не теряться
/// из-за восстановления позиции прокрутки, запомненной на коротком отфильтрованном списке.
/// <para>
/// Здесь покрыта платформенно-независимая политика <see cref="FilterResetScrollPolicy"/>
/// и source-guard, что WPF- и Avalonia-окно при переходе «фильтр активен → снят»
/// прокручивают к выделенной строке, а не применяют сохранённый offset/якорь.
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

    // ===================== Политика =====================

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
    public void Wpf_RevealsSelectedRowInsteadOfRestoringOffsetOnFilterReset()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "MainWindow.Scroll.cs");

        // Состояние фильтра до пересборки и решение политики.
        Assert.Contains("_filterActiveBeforeRebuild", source, StringComparison.Ordinal);
        Assert.Contains("FilterResetScrollPolicy.ShouldRevealSelectionOnRebuild(", source, StringComparison.Ordinal);

        // При срабатывании политики — прокрутка к выделенной строке и фокус списка.
        Assert.Contains("RevealSelectedAfterFilterReset();", source, StringComparison.Ordinal);
        Assert.Contains("ScrollSelectedIntoView(item)", source, StringComparison.Ordinal);
        Assert.Contains("item.Focus()", source, StringComparison.Ordinal);

        // Восстановление offset/якоря стоит ПОСЛЕ ветки политики: она завершается return,
        // поэтому при сбросе фильтра сохранённый offset (обычно 0) не применяется.
        var policyIndex = source.IndexOf(
            "FilterResetScrollPolicy.ShouldRevealSelectionOnRebuild(", StringComparison.Ordinal);
        var revealIndex = source.IndexOf(
            "RevealSelectedAfterFilterReset();", policyIndex, StringComparison.Ordinal);
        var returnIndex = source.IndexOf("return;", revealIndex, StringComparison.Ordinal);
        var offsetIndex = source.IndexOf(
            "ScrollToVerticalOffset(_treeScrollOffset)", policyIndex, StringComparison.Ordinal);

        Assert.True(policyIndex >= 0 && revealIndex > policyIndex && returnIndex > revealIndex,
            "Ветка сброса фильтра должна завершаться return после прокрутки к выделенной строке.");
        Assert.True(offsetIndex > returnIndex,
            "Восстановление запомненного offset не должно выполняться при сбросе фильтра.");
    }

    // ===================== Avalonia source-guard =====================

    [Fact]
    public void Avalonia_RevealsSelectedRowInsteadOfRestoringOffsetOnFilterReset()
    {
        var source = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Scroll.cs");

        Assert.Contains("_filterActiveBeforeRebuild", source, StringComparison.Ordinal);
        Assert.Contains("FilterResetScrollPolicy.ShouldRevealSelectionOnRebuild(", source, StringComparison.Ordinal);

        // При сбросе фильтра строка доводится до видимой области и получает фокус.
        Assert.Contains("if (filterReset && target is not null)", source, StringComparison.Ordinal);
        Assert.Contains("selectedRow.BringIntoView();", source, StringComparison.Ordinal);
        Assert.Contains("(filterReset || FocusManager?.GetFocusedElement() is not TextBox)", source,
            StringComparison.Ordinal);

        // Применение сохранённого offset — только в else-ветке, то есть НЕ при сбросе фильтра.
        var resetIndex = source.IndexOf(
            "if (filterReset && target is not null)", StringComparison.Ordinal);
        var offsetIndex = source.IndexOf(
            "else if (_treeScrollOffset is { } offset", resetIndex, StringComparison.Ordinal);

        Assert.True(resetIndex >= 0, "Не найдена ветка сброса фильтра в Avalonia.");
        Assert.True(offsetIndex > resetIndex,
            "Сохранённый offset должен применяться только вне ветки сброса фильтра.");
    }
}
