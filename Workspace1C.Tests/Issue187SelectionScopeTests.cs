using System;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #187 «Работа со списком»: закреплённая база присутствует в дереве дважды
/// (копия в узле «Закреплённые» и строка в физической группе), поэтому после перезапуска
/// нужно восстанавливать именно ту копию, где пользователь работал. Здесь покрыта
/// платформенно-независимая часть: хранение секции (<see cref="AppSettings.LastSelectionScope"/>),
/// её разбор, порядок вхождений и политика раскрытия/выбора вхождения.
/// </summary>
public sealed class Issue187SelectionScopeTests : IDisposable
{
    private readonly string _tempDir;

    public Issue187SelectionScopeTests()
    {
        _tempDir = Path.Combine(
            Path.GetTempPath(), "cm_issue187_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Каталог мог остаться занятым — тест уже завершён.
        }
    }

    // ===================== AppSettings: обратная совместимость =====================

    [Fact]
    public void AppSettings_DefaultLastSelectionScope_IsEmptyAuto()
    {
        var settings = new AppSettings();

        Assert.Equal(string.Empty, settings.LastSelectionScope);
        Assert.Equal(LastSelectionScope.Auto, LastSelectionScopeParser.Parse(settings.LastSelectionScope));
    }

    [Fact]
    public void Repository_RoundTripsLastSelectionScope()
    {
        var repository = new InfobaseRepository(directory: _tempDir);
        repository.SaveSettings(new AppSettings
        {
            LastSelectedInfobaseId = "base-42",
            LastSelectionScope = LastSelectionScopeParser.Home
        });

        var loaded = repository.LoadSettings();

        Assert.Equal("Home", loaded.LastSelectionScope);
        Assert.Equal(LastSelectionScope.Home, LastSelectionScopeParser.Parse(loaded.LastSelectionScope));
    }

    [Fact]
    public void Repository_MissingScopeField_LoadsAsAuto()
    {
        // Старый settings.json без поля LastSelectionScope — автоопределение,
        // поведение прежних версий не ломается.
        var repository = new InfobaseRepository(directory: _tempDir);
        repository.SaveSettings(new AppSettings { LastSelectedInfobaseId = "base-1" });

        var loaded = repository.LoadSettings();

        Assert.Equal(string.Empty, loaded.LastSelectionScope);
        Assert.Equal(LastSelectionScope.Auto, LastSelectionScopeParser.Parse(loaded.LastSelectionScope));
    }

    // ===================== Разбор строкового значения =====================

    [Theory]
    [InlineData("Pinned", LastSelectionScope.Pinned)]
    [InlineData("pinned", LastSelectionScope.Pinned)]
    [InlineData("  PINNED  ", LastSelectionScope.Pinned)]
    [InlineData("Home", LastSelectionScope.Home)]
    [InlineData("home", LastSelectionScope.Home)]
    [InlineData("  Home  ", LastSelectionScope.Home)]
    [InlineData("", LastSelectionScope.Auto)]
    [InlineData("   ", LastSelectionScope.Auto)]
    [InlineData(null, LastSelectionScope.Auto)]
    [InlineData("unknown", LastSelectionScope.Auto)]
    public void Parser_ParsesKnownValuesAndFallsBackToAuto(
        string? raw, LastSelectionScope expected)
    {
        Assert.Equal(expected, LastSelectionScopeParser.Parse(raw));
    }

    [Theory]
    [InlineData(LastSelectionScope.Pinned, "Pinned")]
    [InlineData(LastSelectionScope.Home, "Home")]
    [InlineData(LastSelectionScope.Auto, "")]
    public void Parser_FormatsScope(LastSelectionScope scope, string expected)
    {
        Assert.Equal(expected, LastSelectionScopeParser.Format(scope));
    }

    [Fact]
    public void Parser_Normalize_UnknownBecomesEmpty()
    {
        Assert.Equal(string.Empty, LastSelectionScopeParser.Normalize("garbage"));
        Assert.Equal("Pinned", LastSelectionScopeParser.Normalize(" pinned "));
    }

    // ===================== Планировщик цели учитывает секцию =====================

    [Theory]
    [InlineData("Pinned", LastSelectionScope.Pinned)]
    [InlineData("Home", LastSelectionScope.Home)]
    [InlineData("", LastSelectionScope.Auto)]
    [InlineData(null, LastSelectionScope.Auto)]
    public void Plan_PassesSavedScopeIntoRestoreTarget(string? saved, LastSelectionScope expected)
    {
        var plan = LastSelectionRestorePlanner.Plan(
            "base-1", string.Empty, _ => true, saved);

        Assert.Equal(LastSelectionTargetKind.Infobase, plan.Kind);
        Assert.Equal(expected, plan.Scope);
    }

    // ===================== Порядок вхождений =====================

    [Fact]
    public void OccurrenceBuilder_HomeScope_ReturnsGroupFirstThenPinned()
    {
        var (target, roots) = CreatePinnedBaseInGroup();
        var restoreTarget = new LastSelectionTarget(
            LastSelectionTargetKind.Infobase, target.Id, LastSelectionScope.Home);

        var occurrences = SelectionOccurrenceBuilder.Build(
            roots, restoreTarget, SelectionListMode.Grouped, target,
            LastSelectionScope.Home);

        Assert.Equal(2, occurrences.Count);
        Assert.Equal(SelectionOccurrenceKind.Group, occurrences[0].Kind);
        Assert.Equal("A / B", occurrences[0].Path);
        Assert.Equal(SelectionOccurrenceKind.Pinned, occurrences[1].Kind);
    }

    [Fact]
    public void OccurrenceBuilder_PinnedScope_ReturnsPinnedFirstThenGroup()
    {
        var (target, roots) = CreatePinnedBaseInGroup();
        var restoreTarget = new LastSelectionTarget(
            LastSelectionTargetKind.Infobase, target.Id, LastSelectionScope.Pinned);

        var occurrences = SelectionOccurrenceBuilder.Build(
            roots, restoreTarget, SelectionListMode.Grouped, target,
            LastSelectionScope.Pinned);

        Assert.Equal(2, occurrences.Count);
        Assert.Equal(SelectionOccurrenceKind.Pinned, occurrences[0].Kind);
        Assert.Equal(SelectionOccurrenceKind.Group, occurrences[1].Kind);
        Assert.Equal("A / B", occurrences[1].Path);
    }

    [Fact]
    public void OccurrenceBuilder_AutoScope_KeepsPinnedFirstForBackwardCompatibility()
    {
        var (target, roots) = CreatePinnedBaseInGroup();
        var restoreTarget = new LastSelectionTarget(LastSelectionTargetKind.Infobase, target.Id);

        var occurrences = SelectionOccurrenceBuilder.Build(
            roots, restoreTarget, SelectionListMode.Grouped, target);

        Assert.Equal(SelectionOccurrenceKind.Pinned, occurrences[0].Kind);
        Assert.Equal(SelectionOccurrenceKind.Group, occurrences[1].Kind);
    }

    // ===================== Политика раскрытия: выбор вхождения =====================

    [Fact]
    public void Planner_HomeScope_ExpandsPhysicalGroupAndDoesNotExpandPinned()
    {
        var occurrences = new[]
        {
            SelectionOccurrence.Group("A / B"),
            SelectionOccurrence.Pinned
        };
        var target = new LastSelectionTarget(
            LastSelectionTargetKind.Infobase, "base-1", LastSelectionScope.Home);

        var plan = SelectionRestoreExpansionPlanner.Plan(
            target, occurrences, SelectionListMode.Grouped,
            pinnedSectionPath: "Закреплённые", scope: LastSelectionScope.Home);

        Assert.Equal(SelectionExpansionReason.GroupPath, plan.Reason);
        Assert.Equal(new[] { "A", "A / B" }, plan.PathsToExpand);
        Assert.DoesNotContain("Закреплённые", plan.PathsToExpand);
    }

    [Fact]
    public void Planner_PinnedScope_PrefersPinnedAndDoesNotExpandPhysicalGroup()
    {
        var occurrences = new[]
        {
            SelectionOccurrence.Group("A / B"),
            SelectionOccurrence.Pinned
        };
        var target = new LastSelectionTarget(
            LastSelectionTargetKind.Infobase, "base-1", LastSelectionScope.Pinned);

        var plan = SelectionRestoreExpansionPlanner.Plan(
            target, occurrences, SelectionListMode.Grouped,
            pinnedSectionPath: "Закреплённые", scope: LastSelectionScope.Pinned);

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Equal(new[] { "Закреплённые" }, plan.PathsToExpand);
        Assert.DoesNotContain("A", plan.PathsToExpand);
    }

    [Fact]
    public void Planner_HomeScopeWithoutGroupOccurrence_FallsBackToPinned()
    {
        // Пользователь работал в физической группе, но после фильтра/удаления её строки
        // в дереве осталась только копия в «Закреплённых» — восстанавливаем её.
        var target = new LastSelectionTarget(
            LastSelectionTargetKind.Infobase, "base-1", LastSelectionScope.Home);

        var plan = SelectionRestoreExpansionPlanner.Plan(
            target, new[] { SelectionOccurrence.Pinned },
            SelectionListMode.Grouped, scope: LastSelectionScope.Home);

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
    }

    [Fact]
    public void Planner_AutoScope_KeepsPinnedPriority()
    {
        var occurrences = new[]
        {
            SelectionOccurrence.Group("A / B"),
            SelectionOccurrence.Pinned
        };
        var target = new LastSelectionTarget(LastSelectionTargetKind.Infobase, "base-1");

        var plan = SelectionRestoreExpansionPlanner.Plan(
            target, occurrences, SelectionListMode.Grouped);

        Assert.Equal(SelectionExpansionReason.PinnedVisible, plan.Reason);
        Assert.Empty(plan.PathsToExpand);
    }

    // ===================== RevealPlanner: домашний узел нужного вхождения =====================

    [Fact]
    public void RevealPlanner_HomeScope_ReturnsPhysicalGroup()
    {
        var (target, roots) = CreatePinnedBaseInGroup();

        var home = RevealPlanner.PlanRestoreLeaf(
            roots, target, LastSelectionScope.Home);

        Assert.NotNull(home);
        Assert.Equal("A / B", home!.FullPath);
        Assert.False(GroupNodeViewModel.IsPinnedNode(home));
    }

    [Fact]
    public void RevealPlanner_PinnedScope_ReturnsPinnedNode()
    {
        var (target, roots) = CreatePinnedBaseInGroup();

        var home = RevealPlanner.PlanRestoreLeaf(
            roots, target, LastSelectionScope.Pinned);

        Assert.NotNull(home);
        Assert.True(GroupNodeViewModel.IsPinnedNode(home));
    }

    [Fact]
    public void RevealPlanner_HomeScope_WithoutPhysicalRow_FallsBackToPinned()
    {
        var target = CreateBase("Только в закреплениях", "A / B");
        var pinned = new GroupNodeViewModel(null, marker: GroupNodeViewModel.PinnedMarker);
        pinned.Infobases.Add(target);
        var roots = new[] { pinned };

        var home = RevealPlanner.PlanRestoreLeaf(
            roots, target, LastSelectionScope.Home);

        Assert.NotNull(home);
        Assert.True(GroupNodeViewModel.IsPinnedNode(home));
    }

    // ===================== SelectionScopeTracker: сохранение и подавление =====================

    [Fact]
    public void Tracker_Remember_ChangesValueAndReportsSave()
    {
        var tracker = new SelectionScopeTracker();

        Assert.True(tracker.Remember(LastSelectionScope.Pinned));
        Assert.Equal("Pinned", tracker.RawScope);
        Assert.Equal(LastSelectionScope.Pinned, tracker.Scope);

        // Повтор того же значения не требует сохранения.
        Assert.False(tracker.Remember(LastSelectionScope.Pinned));

        Assert.True(tracker.Remember(LastSelectionScope.Home));
        Assert.Equal("Home", tracker.RawScope);
    }

    [Fact]
    public void Tracker_Suppress_PreventsProgrammaticRestoreFromOverwritingScope()
    {
        var tracker = new SelectionScopeTracker();
        tracker.Remember(LastSelectionScope.Home);

        using (tracker.Suppress())
        {
            // Программное восстановление «кликает» по закреплённой копии.
            Assert.False(tracker.Remember(LastSelectionScope.Pinned));
            Assert.Equal("Home", tracker.RawScope);
        }

        // После восстановления пользовательский выбор снова сохраняется.
        Assert.True(tracker.Remember(LastSelectionScope.Pinned));
        Assert.Equal("Pinned", tracker.RawScope);
    }

    [Fact]
    public void Tracker_Load_NormalizesUnknownValue()
    {
        var tracker = new SelectionScopeTracker();
        tracker.Load("  hOmE ");
        Assert.Equal("Home", tracker.RawScope);

        tracker.Load("unknown");
        Assert.Equal(string.Empty, tracker.RawScope);
        Assert.Equal(LastSelectionScope.Auto, tracker.Scope);
    }

    // ===================== Паритет оболочек и сохранение настройки =====================

    [Fact]
    public void WpfAndAvalonia_SaveScopeAndChooseOccurrence()
    {
        var wpfVm = ReadRepoFile("Workspace1C", "ViewModels", "MainViewModel.cs");
        var avaloniaVm = ReadRepoFile(
            "Workspace1C", "ViewModels", "MainViewModel.Avalonia.cs");
        var sharedVm = ReadRepoFile(
            "Workspace1C", "ViewModels", "MainViewModel.SelectionScope.cs");
        var wpfTree = ReadRepoFile("Workspace1C", "Views", "MainWindow.Tree.cs");
        var avaloniaScroll = ReadRepoFile(
            "Workspace1C", "Views", "MainWindow.Avalonia.Scroll.cs");
        var avaloniaEvents = ReadRepoFile(
            "Workspace1C", "Views", "MainWindow.Avalonia.Events.cs");

        // Общая часть: сохранение секции и подавление записи на время восстановления.
        Assert.Contains("RememberSelectionScope", sharedVm, StringComparison.Ordinal);
        Assert.Contains("SuppressSelectionScopeSave", sharedVm, StringComparison.Ordinal);

        // Обе платформы сохраняют значение в настройках.
        Assert.Contains("LastSelectionScope", wpfVm, StringComparison.Ordinal);
        Assert.Contains("LastSelectionScope", avaloniaVm, StringComparison.Ordinal);

        // Обе оболочки при восстановлении выбирают вхождение по сохранённой секции.
        Assert.Contains("PlanRestoreLeaf", wpfTree, StringComparison.Ordinal);
        Assert.Contains("PlanRestoreLeaf", avaloniaScroll, StringComparison.Ordinal);
        Assert.Contains("RememberSelectionScope", wpfTree, StringComparison.Ordinal);
        Assert.Contains("RememberSelectionScope", avaloniaEvents, StringComparison.Ordinal);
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

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Workspace1C.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string ReadRepoFile(params string[] parts)
    {
        var path = Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray());
        Assert.True(File.Exists(path), $"Файл проекта не найден: {path}");
        return File.ReadAllText(path);
    }
}
