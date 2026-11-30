using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #182 «Активная при закрытии строка»: после перезапуска должна восстанавливаться
/// последняя активная строка (база или группа) и прокрутка к ней.
/// <para>
/// Здесь покрыта платформенно-независимая часть исправления:
/// <see cref="LastSelectionRestorePlanner"/> (приоритет базы над группой, пустые
/// значения, отсутствующая база, путь группы), разбор цепочки предков для раскрытия
/// свёрнутых групп и сохранение/восстановление значений через
/// <see cref="AppSettings"/> / <see cref="InfobaseRepository"/>.
/// </para>
/// </summary>
public sealed class Issue182SelectionRestoreTests : IDisposable
{
    private readonly string _tempDir;

    public Issue182SelectionRestoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "cm_issue182_" + Guid.NewGuid().ToString("N"));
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

    // ===================== Планировщик цели =====================

    [Fact]
    public void Plan_InfobaseHasPriorityOverGroup()
    {
        var plan = LastSelectionRestorePlanner.Plan(
            lastSelectedInfobaseId: "base-1",
            lastSelectedGroupPath: "A / B",
            infobaseExists: _ => true);

        Assert.Equal(LastSelectionTargetKind.Infobase, plan.Kind);
        Assert.Equal("base-1", plan.Value);
        Assert.False(plan.IsNone);
    }

    [Fact]
    public void Plan_EmptyValues_ReturnsNone()
    {
        var plan = LastSelectionRestorePlanner.Plan(string.Empty, string.Empty, _ => true);

        Assert.Equal(LastSelectionTargetKind.None, plan.Kind);
        Assert.True(plan.IsNone);
        Assert.Equal(string.Empty, plan.Value);
    }

    [Fact]
    public void Plan_NullValues_ReturnsNone()
    {
        var plan = LastSelectionRestorePlanner.Plan(null, null);

        Assert.Equal(LastSelectionTargetKind.None, plan.Kind);
        Assert.True(plan.IsNone);
    }

    [Fact]
    public void Plan_MissingInfobase_FallsBackToGroupPath()
    {
        // Базу удалили/пересоздали — Id больше не существует, но группа осталась.
        var plan = LastSelectionRestorePlanner.Plan(
            lastSelectedInfobaseId: "deleted-base",
            lastSelectedGroupPath: "A / B",
            infobaseExists: id => string.Equals(id, "another-base", StringComparison.Ordinal));

        Assert.Equal(LastSelectionTargetKind.Group, plan.Kind);
        Assert.Equal("A / B", plan.Value);
    }

    [Fact]
    public void Plan_MissingInfobaseWithoutGroup_ReturnsNone()
    {
        var plan = LastSelectionRestorePlanner.Plan(
            lastSelectedInfobaseId: "deleted-base",
            lastSelectedGroupPath: string.Empty,
            infobaseExists: _ => false);

        Assert.Equal(LastSelectionTargetKind.None, plan.Kind);
        Assert.True(plan.IsNone);
    }

    [Fact]
    public void Plan_GroupPathOnly_ReturnsGroup()
    {
        var plan = LastSelectionRestorePlanner.Plan(
            lastSelectedInfobaseId: string.Empty,
            lastSelectedGroupPath: "Отдел / Бухгалтерия",
            infobaseExists: _ => true);

        Assert.Equal(LastSelectionTargetKind.Group, plan.Kind);
        Assert.Equal("Отдел / Бухгалтерия", plan.Value);
    }

    [Fact]
    public void Plan_TrimsWhitespaceAroundSavedValues()
    {
        var plan = LastSelectionRestorePlanner.Plan("  base-7  ", "  A / B  ", _ => true);

        Assert.Equal(LastSelectionTargetKind.Infobase, plan.Kind);
        Assert.Equal("base-7", plan.Value);

        var groupPlan = LastSelectionRestorePlanner.Plan("   ", "  A / B  ", _ => true);
        Assert.Equal(LastSelectionTargetKind.Group, groupPlan.Kind);
        Assert.Equal("A / B", groupPlan.Value);
    }

    // ===================== Раскрытие предков =====================

    [Fact]
    public void GetGroupAncestorPaths_ReturnsCumulativeChain()
    {
        var paths = LastSelectionRestorePlanner.GetGroupAncestorPaths("A / B / C");

        Assert.Equal(new[] { "A", "A / B", "A / B / C" }, paths);
    }

    [Fact]
    public void GetGroupAncestorPaths_HandlesSingleLevelAndEmpty()
    {
        Assert.Equal(new[] { "A" }, LastSelectionRestorePlanner.GetGroupAncestorPaths("A"));
        Assert.Empty(LastSelectionRestorePlanner.GetGroupAncestorPaths("   "));
        Assert.Empty(LastSelectionRestorePlanner.GetGroupAncestorPaths(null));
    }

    [Fact]
    public void GetGroupAncestorPaths_IgnoresEmptySegments()
    {
        var paths = LastSelectionRestorePlanner.GetGroupAncestorPaths("A /  / B");

        Assert.Equal(new[] { "A", "A / B" }, paths);
    }

    // ===================== AppSettings: сохранение/восстановление =====================

    [Fact]
    public void AppSettings_StoresLastSelectionFields()
    {
        var settings = new AppSettings
        {
            LastSelectedInfobaseId = "base-42",
            LastSelectedGroupPath = string.Empty
        };

        var plan = LastSelectionRestorePlanner.Plan(
            settings.LastSelectedInfobaseId,
            settings.LastSelectedGroupPath,
            _ => true);

        Assert.Equal(LastSelectionTargetKind.Infobase, plan.Kind);
        Assert.Equal("base-42", plan.Value);
    }

    [Fact]
    public void Repository_RoundTripsLastSelectedInfobaseId()
    {
        var repository = new InfobaseRepository(directory: _tempDir);
        repository.SaveSettings(new AppSettings
        {
            LastSelectedInfobaseId = "base-42",
            LastSelectedGroupPath = string.Empty
        });

        var loaded = repository.LoadSettings();

        Assert.Equal("base-42", loaded.LastSelectedInfobaseId);
        Assert.Equal(string.Empty, loaded.LastSelectedGroupPath);

        var plan = LastSelectionRestorePlanner.Plan(
            loaded.LastSelectedInfobaseId,
            loaded.LastSelectedGroupPath,
            id => string.Equals(id, "base-42", StringComparison.Ordinal));
        Assert.Equal(LastSelectionTargetKind.Infobase, plan.Kind);
        Assert.Equal("base-42", plan.Value);
    }

    [Fact]
    public void Repository_RoundTripsLastSelectedGroupPath()
    {
        var repository = new InfobaseRepository(directory: _tempDir);
        repository.SaveSettings(new AppSettings
        {
            LastSelectedInfobaseId = string.Empty,
            LastSelectedGroupPath = "Отдел / Бухгалтерия"
        });

        var loaded = repository.LoadSettings();

        Assert.Equal("Отдел / Бухгалтерия", loaded.LastSelectedGroupPath);

        var plan = LastSelectionRestorePlanner.Plan(
            loaded.LastSelectedInfobaseId,
            loaded.LastSelectedGroupPath,
            _ => true);
        Assert.Equal(LastSelectionTargetKind.Group, plan.Kind);
        Assert.Equal("Отдел / Бухгалтерия", plan.Value);
    }

    // ===================== Flush отложенного сохранения =====================

    [Fact]
    public void Debouncer_CancelPending_CancelsScheduledToken()
    {
        var debouncer = new SettingsSaveDebouncer();
        var cts = debouncer.Schedule();

        Assert.True(debouncer.CancelPending());
        Assert.True(cts.IsCancellationRequested);

        // Повторный сброс без ожидающего сохранения безопасен.
        Assert.False(debouncer.CancelPending());
    }

    [Fact]
    public void Debouncer_CancelPending_KeepsOnlyLatestScheduledToken()
    {
        var debouncer = new SettingsSaveDebouncer();
        var first = debouncer.Schedule();
        var second = debouncer.Schedule();

        Assert.True(first.IsCancellationRequested);

        Assert.True(debouncer.CancelPending());
        Assert.True(second.IsCancellationRequested);
    }

    // ===================== Последовательность восстановления (issue #182) =====================
    //
    // Комментарии 7OH/RizvanShikhammatov к 1.0.1.132: «если текущая строка ниже зоны
    // видимости — активации и прокрутки не происходит», «номер позиции зависит от
    // размера окна», «после пары раскрытий текущая строка теряет выделение».
    // Проверяем правильный порядок: прокрутка к домашней группе → прокрутка к строке →
    // IsSelected → подтверждение; и сохранение выбора при перестроении дерева.

    /// <summary>
    /// Фейковый UI-хост: контейнер строки «материализуется» только после N проходов
    /// прокрутки (аналог виртуализации), а выделение ставится лишь на реализованный
    /// контейнер. Порядок вызовов записывается для проверки «прокрутка до выделения».
    /// </summary>
    private sealed class FakeRestoreHost
    {
        private readonly List<string> _calls = new();

        /// <summary>Строка уже выделена (подтверждение восстановления).</summary>
        public bool TargetSelected;

        /// <summary>Контейнер строки реализован (виден).</summary>
        public bool ContainerRealized;

        /// <summary>Через сколько вызовов прокрутки контейнер станет реализованным (0 — сразу).</summary>
        public int LayoutPassesUntilRealized;

        /// <summary>Цель внутри свёрнутой группы: без прокрутки к домашней группе не материализуется.</summary>
        public bool RequireHomeScroll;

        /// <summary>Прокрутка к домашней группе выполнена.</summary>
        public bool HomeScrolled;

        /// <summary>Последняя запись журнала.</summary>
        public string? LastLog;

        public IReadOnlyList<string> Calls => _calls;

        public int IndexOf(string call) => _calls.IndexOf(call);

        public void ResetCalls()
        {
            _calls.Clear();
            LastLog = null;
        }

        public bool IsTargetSelected()
        {
            _calls.Add("isSelected");
            return TargetSelected;
        }

        public bool ScrollToHome()
        {
            _calls.Add("scrollHome");
            HomeScrolled = true;
            return true;
        }

        public bool ScrollToTarget()
        {
            _calls.Add("scrollTarget");
            if (!ContainerRealized && (!RequireHomeScroll || HomeScrolled))
            {
                LayoutPassesUntilRealized--;
                if (LayoutPassesUntilRealized <= 0)
                    ContainerRealized = true;
            }
            return ContainerRealized;
        }

        public bool SelectTarget()
        {
            _calls.Add("select");
            if (!ContainerRealized)
                return false;
            TargetSelected = true;
            return true;
        }

        public void Log(string message)
        {
            _calls.Add("log");
            LastLog = message;
        }
    }

    /// <summary>Выполняет попытки восстановления до успеха или исчерпания лимита.</summary>
    private static SelectionRestoreAttempt RunUntilDone(
        FakeRestoreHost host,
        int maxAttempts = SelectionRestoreSequence.MaxAttempts)
    {
        SelectionRestoreAttempt last = default;
        for (var attempt = 0; attempt <= maxAttempts; attempt++)
        {
            last = SelectionRestoreSequence.RunAttempt(
                attempt,
                "base-182",
                host.IsTargetSelected,
                host.ScrollToHome,
                host.ScrollToTarget,
                host.SelectTarget,
                host.Log);

            if (last.Succeeded || !SelectionRestoreSequence.ShouldRetry(attempt))
                break;
        }
        return last;
    }

    [Theory]
    [InlineData(0, "начало")]
    [InlineData(2, "середина")]
    [InlineData(5, "конец")]
    public void Sequence_RestoresTargetAtAnyPosition(int layoutPasses, string position)
    {
        var host = new FakeRestoreHost
        {
            ContainerRealized = layoutPasses == 0,
            LayoutPassesUntilRealized = layoutPasses
        };

        var result = RunUntilDone(host);

        Assert.True(result.Succeeded, $"цель в позиции «{position}» должна восстанавливаться");
        Assert.True(host.TargetSelected);
        Assert.True(result.ScrolledToHome);
        Assert.True(result.ScrolledToTarget);
        Assert.True(result.SelectionApplied);
    }

    [Fact]
    public void Sequence_ScrollsBeforeSelecting()
    {
        var host = new FakeRestoreHost
        {
            ContainerRealized = false,
            LayoutPassesUntilRealized = 2
        };

        var result = RunUntilDone(host);

        Assert.True(result.Succeeded);

        var home = host.IndexOf("scrollHome");
        var target = host.IndexOf("scrollTarget");
        var select = host.IndexOf("select");
        Assert.True(home >= 0, "прокрутка к домашней группе должна выполняться");
        Assert.True(target >= 0, "прокрутка к строке должна выполняться");
        Assert.True(select >= 0, "выделение должно выполняться");
        Assert.True(home < select, "прокрутка к домашней группе должна идти ДО выделения");
        Assert.True(target < select, "прокрутка к строке должна идти ДО выделения");
    }

    [Fact]
    public void Sequence_TargetInsideCollapsedGroup_ScrollsHomeFirst()
    {
        // Свёрнутая группа: контейнер строки не материализуется, пока не прокрутили
        // к домашней группе (модель раскрывает её заранее, но строки появляются
        // только после прокрутки/раскладки).
        var host = new FakeRestoreHost
        {
            ContainerRealized = false,
            LayoutPassesUntilRealized = 1,
            RequireHomeScroll = true
        };

        var result = RunUntilDone(host);

        Assert.True(result.Succeeded);
        Assert.True(result.ScrolledToHome);
        Assert.True(host.HomeScrolled);
        Assert.True(host.IndexOf("scrollHome") < host.IndexOf("select"));
    }

    [Fact]
    public void Sequence_AlreadySelected_DoesNotScrollOrReselect()
    {
        var host = new FakeRestoreHost { ContainerRealized = true, TargetSelected = true };

        var result = SelectionRestoreSequence.RunAttempt(
            0, "base-182",
            host.IsTargetSelected, host.ScrollToHome, host.ScrollToTarget, host.SelectTarget, host.Log);

        Assert.True(result.Succeeded);
        Assert.True(result.AlreadySelected);
        Assert.Equal(-1, host.IndexOf("scrollHome"));
        Assert.Equal(-1, host.IndexOf("select"));
    }

    [Fact]
    public void Sequence_ExpansionAfterRestore_ReappliesSelection()
    {
        var host = new FakeRestoreHost { ContainerRealized = true };

        var first = RunUntilDone(host);
        Assert.True(first.Succeeded);
        Assert.True(host.TargetSelected);

        // Раскрытие группы пересоздало контейнеры: подсветка слетела, модель выбор
        // сохранила (SelectedInfobase не менялся).
        host.TargetSelected = false;
        host.ResetCalls();

        Assert.True(SelectionRestoreSequence.ShouldPreserveModelSelection(
            restorePending: false, treeChanging: false, groupExpansionInProgress: true));

        var again = RunUntilDone(host);
        Assert.True(again.Succeeded);
        Assert.True(host.TargetSelected);
        Assert.True(host.IndexOf("select") >= 0);
    }

    [Fact]
    public void Sequence_ExhaustsAttempts_WhenContainerNeverRealized()
    {
        var host = new FakeRestoreHost
        {
            ContainerRealized = false,
            LayoutPassesUntilRealized = int.MaxValue
        };

        var result = RunUntilDone(host);

        Assert.False(result.Succeeded);
        Assert.False(host.TargetSelected);
        // Каждая попытка обязана пытаться прокрутить строку до выделения.
        Assert.True(host.IndexOf("scrollTarget") >= 0);
        Assert.True(host.IndexOf("scrollTarget") < host.IndexOf("select"));
    }

    [Fact]
    public void Sequence_LogsTargetAttemptAndSelectionState()
    {
        var host = new FakeRestoreHost
        {
            ContainerRealized = false,
            LayoutPassesUntilRealized = 1
        };

        var result = RunUntilDone(host);

        Assert.True(result.Succeeded);
        Assert.NotNull(host.LastLog);
        Assert.Contains("attempt=0", host.LastLog);
        Assert.Contains("target=base-182", host.LastLog);
        Assert.Contains("scrolledHome=", host.LastLog);
        Assert.Contains("scrolledTarget=", host.LastLog);
        Assert.Contains("confirmed=True", host.LastLog);
    }

    // ===================== Политика сохранения выбора при перестроении =====================

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    public void Policy_PreservesSelectionDuringRestoreRebuildAndExpansion(
        bool restorePending, bool treeChanging, bool expansion)
    {
        Assert.True(SelectionRestoreSequence.ShouldPreserveModelSelection(
            restorePending, treeChanging, expansion));
    }

    [Fact]
    public void Policy_ClearsSelectionOnOrdinaryTabSwitch()
    {
        // Обычная смена вкладки: выбор стал недостижим — модель очищается как раньше.
        Assert.False(SelectionRestoreSequence.ShouldPreserveModelSelection(
            restorePending: false, treeChanging: false, groupExpansionInProgress: false));
    }

    [Fact]
    public void Policy_RetriesAreLimited()
    {
        Assert.True(SelectionRestoreSequence.ShouldRetry(0));
        Assert.True(SelectionRestoreSequence.ShouldRetry(SelectionRestoreSequence.MaxAttempts - 1));
        Assert.False(SelectionRestoreSequence.ShouldRetry(SelectionRestoreSequence.MaxAttempts));
    }

    // ===================== Раскрытие групп с большим числом элементов (1.0.1.135) =====================
    //
    // Последнее требование 7OH (2026-11-29 07:49:34): «при раскрытии групп с большим
    // количеством элементов выделение всё ещё теряется». Раскрытие такой группы
    // пересоздаёт контейнеры строк несколькими проходами раскладки; повторное
    // применение выбора должно НЕ прокручивать список (позиция прокрутки сохраняется),
    // держать модель выбора до восстановления подсветки и возвращать подсветку, когда
    // контейнер снова материализован.

    /// <summary>
    /// Фейковый UI-хост раскрытия группы: контейнер строки может быть уничтожен
    /// виртуализацией и появляется снова через N проходов раскладки. Прокрутки нет —
    /// сценарий проверяет, что подсветка возвращается без изменения позиции списка.
    /// </summary>
    private sealed class FakeExpansionHost
    {
        private readonly List<string> _calls = new();

        /// <summary>Строка выделена (подсветка на месте).</summary>
        public bool TargetSelected;

        /// <summary>Контейнер строки реализован (строка в видимой области).</summary>
        public bool ContainerRealized;

        /// <summary>Через сколько проверок реализованности контейнер появится снова.</summary>
        public int LayoutPassesUntilRealized;

        /// <summary>Последняя запись журнала.</summary>
        public string? LastLog;

        public IReadOnlyList<string> Calls => _calls;

        public int IndexOf(string call) => _calls.IndexOf(call);

        public bool IsTargetSelected()
        {
            _calls.Add("isSelected");
            return TargetSelected;
        }

        public bool IsTargetRealized()
        {
            _calls.Add("isRealized");
            if (!ContainerRealized)
            {
                LayoutPassesUntilRealized--;
                if (LayoutPassesUntilRealized <= 0)
                    ContainerRealized = true;
            }
            return ContainerRealized;
        }

        public bool SelectTarget()
        {
            _calls.Add("select");
            if (!ContainerRealized)
                return false;
            TargetSelected = true;
            return true;
        }

        public void Log(string message)
        {
            _calls.Add("log");
            LastLog = message;
        }
    }

    /// <summary>Выполняет попытки возврата подсветки до успеха или исчерпания лимита.</summary>
    private static SelectionReapplyAttempt RunExpansionUntilDone(FakeExpansionHost host)
    {
        SelectionReapplyAttempt last = default;
        for (var attempt = 0; attempt <= SelectionRestoreSequence.MaxExpansionReapplyAttempts; attempt++)
        {
            last = SelectionRestoreSequence.RunExpansionReapply(
                attempt,
                "base-182",
                host.IsTargetSelected,
                host.IsTargetRealized,
                host.SelectTarget,
                host.Log);

            if (last.Succeeded || !SelectionRestoreSequence.ShouldRetryExpansionReapply(attempt))
                break;
        }
        return last;
    }

    [Fact]
    public void ExpansionReapply_RestoresHighlightOnRealizedRow()
    {
        var host = new FakeExpansionHost { ContainerRealized = true, TargetSelected = false };

        var result = SelectionRestoreSequence.RunExpansionReapply(
            0, "base-182",
            host.IsTargetSelected, host.IsTargetRealized, host.SelectTarget, host.Log);

        Assert.True(result.Succeeded);
        Assert.True(result.ContainerRealized);
        Assert.True(result.SelectionApplied);
        Assert.True(host.TargetSelected);
    }

    [Fact]
    public void ExpansionReapply_DoesNotScroll_PreservesListPosition()
    {
        // Раскрытие группы не должно сдвигать список: в последовательности нет
        // ни прокрутки к домашней группе, ни прокрутки к строке.
        var host = new FakeExpansionHost { ContainerRealized = true };

        var result = RunExpansionUntilDone(host);

        Assert.True(result.Succeeded);
        Assert.Equal(-1, host.IndexOf("scrollHome"));
        Assert.Equal(-1, host.IndexOf("scrollTarget"));
        Assert.Equal(-1, host.IndexOf("scroll"));
    }

    [Fact]
    public void ExpansionReapply_AlreadySelected_DoesNothing()
    {
        var host = new FakeExpansionHost { ContainerRealized = true, TargetSelected = true };

        var result = SelectionRestoreSequence.RunExpansionReapply(
            0, "base-182",
            host.IsTargetSelected, host.IsTargetRealized, host.SelectTarget, host.Log);

        Assert.True(result.Succeeded);
        Assert.True(result.AlreadySelected);
        Assert.Equal(-1, host.IndexOf("select"));
    }

    [Fact]
    public void ExpansionReapply_RetriesAcrossLayoutPasses_WhenContainersRecreated()
    {
        // Раскрытие группы с большим числом элементов: контейнер уничтожен и
        // появляется только через несколько проходов раскладки.
        var host = new FakeExpansionHost
        {
            ContainerRealized = false,
            LayoutPassesUntilRealized = 4
        };

        var result = RunExpansionUntilDone(host);

        Assert.True(result.Succeeded);
        Assert.True(host.TargetSelected);
        Assert.True(result.Attempt >= 3, "подсветка должна возвращаться после нескольких проходов раскладки");
    }

    [Fact]
    public void ExpansionReapply_UnrealizedContainer_ReportsPendingWithoutSelecting()
    {
        // Строка вне видимой области: прокрутку не трогаем, подсветка остаётся
        // «отложенной» до материализации контейнера.
        var host = new FakeExpansionHost
        {
            ContainerRealized = false,
            LayoutPassesUntilRealized = int.MaxValue
        };

        var result = SelectionRestoreSequence.RunExpansionReapply(
            0, "base-182",
            host.IsTargetSelected, host.IsTargetRealized, host.SelectTarget, host.Log);

        Assert.False(result.Succeeded);
        Assert.False(result.ContainerRealized);
        Assert.False(result.SelectionApplied);
        Assert.False(host.TargetSelected);
        Assert.Equal(-1, host.IndexOf("select"));
    }

    [Fact]
    public void ExpansionReapply_RetriesAreLimited()
    {
        Assert.True(SelectionRestoreSequence.ShouldRetryExpansionReapply(0));
        Assert.True(SelectionRestoreSequence.ShouldRetryExpansionReapply(
            SelectionRestoreSequence.MaxExpansionReapplyAttempts - 1));
        Assert.False(SelectionRestoreSequence.ShouldRetryExpansionReapply(
            SelectionRestoreSequence.MaxExpansionReapplyAttempts));
    }

    [Fact]
    public void ExpansionReapply_LogsAttemptAndRealization()
    {
        var host = new FakeExpansionHost { ContainerRealized = true };

        var result = SelectionRestoreSequence.RunExpansionReapply(
            3, "base-182",
            host.IsTargetSelected, host.IsTargetRealized, host.SelectTarget, host.Log);

        Assert.True(result.Succeeded);
        Assert.NotNull(host.LastLog);
        Assert.Contains("attempt=3", host.LastLog);
        Assert.Contains("target=base-182", host.LastLog);
        Assert.Contains("realized=True", host.LastLog);
        Assert.Contains("confirmed=True", host.LastLog);
    }

    [Fact]
    public void ExpansionScenario_LargeGroup_KeepsSelectionUntilHighlightRestored()
    {
        // Сценарий 7OH: строка выбрана, пользователь раскрывает группы с большим
        // числом элементов. Контейнер выбранной строки уничтожается, дерево присылает
        // пустой SelectedItem несколько проходов подряд, затем контейнер появляется.
        var host = new FakeExpansionHost { ContainerRealized = true, TargetSelected = true };

        // Раскрытие группы: контейнеры пересоздаются (подсветка слетела).
        host.TargetSelected = false;
        host.ContainerRealized = false;
        host.LayoutPassesUntilRealized = 3;

        // «Окно сохранения выбора» открыто, пока подсветка не вернулась.
        var guardActive = true;
        for (var pass = 0; pass < 6; pass++)
        {
            // Пустой SelectedItem на проходе виртуализации не должен очищать модель.
            Assert.True(SelectionRestoreSequence.ShouldPreserveModelSelection(
                restorePending: false, treeChanging: false, groupExpansionInProgress: guardActive));
        }

        var result = RunExpansionUntilDone(host);
        Assert.True(result.Succeeded);
        Assert.True(host.TargetSelected);

        // Подсветка восстановлена — окно сохранения закрыто, обычная смена выбора
        // снова очищает модель.
        guardActive = false;
        Assert.False(SelectionRestoreSequence.ShouldPreserveModelSelection(
            restorePending: false, treeChanging: false, groupExpansionInProgress: guardActive));
    }

    [Fact]
    public void ExpansionScenario_UserSelectsOtherRow_StopsRestoringPreviousHighlight()
    {
        // Пользователь выбрал другую строку во время раскрытия группы: окно
        // сохранения закрывается, прежняя подсветка не возвращается.
        var host = new FakeExpansionHost
        {
            ContainerRealized = false,
            LayoutPassesUntilRealized = int.MaxValue
        };

        Assert.True(SelectionRestoreSequence.ShouldPreserveModelSelection(
            restorePending: false, treeChanging: false, groupExpansionInProgress: true));

        var result = SelectionRestoreSequence.RunExpansionReapply(
            0, "base-182",
            host.IsTargetSelected, host.IsTargetRealized, host.SelectTarget, host.Log);
        Assert.False(result.Succeeded);

        // Новый выбор пользователя: guard закрыт, возврат прежней подсветки не нужен.
        Assert.False(SelectionRestoreSequence.ShouldPreserveModelSelection(
            restorePending: false, treeChanging: false, groupExpansionInProgress: false));
        Assert.False(host.TargetSelected);
    }

    [Fact]
    public void StartupRestore_BottomRowInLargeGroup_StillSucceeds()
    {
        // Регресс: восстановление нижней строки при старте (1.0.1.133/1.0.1.134)
        // продолжает работать и после правки раскрытия групп.
        var host = new FakeRestoreHost
        {
            ContainerRealized = false,
            LayoutPassesUntilRealized = 8,
            RequireHomeScroll = true
        };

        var result = RunUntilDone(host);

        Assert.True(result.Succeeded);
        Assert.True(host.TargetSelected);
        Assert.True(result.ScrolledToTarget);
    }

    // ===================== issue #187: раскрытие только видимого вхождения =====================

    /// <summary>
    /// После перезапуска закреплённая база восстанавливается в «Закреплённых» и её
    /// физическая папка НЕ раскрывается (issue #187). Вхождения строятся по реальному
    /// дереву: копия в «Закреплённых» + строка в физической группе.
    /// </summary>
    [Fact]
    public void PinnedInfobase_RestoreExpansion_DoesNotExpandPhysicalGroup()
    {
        var target = CreateBase("Закреплённая", "A / B / C");
        var pinned = new GroupNodeViewModel(null, marker: GroupNodeViewModel.PinnedMarker);
        pinned.Infobases.Add(target);

        var a = new GroupNodeViewModel(new Group { Id = "a", Name = "A" });
        var b = new GroupNodeViewModel(new Group { Id = "b", Name = "B" }, parent: a);
        var c = new GroupNodeViewModel(new Group { Id = "c", Name = "C" }, parent: b);
        a.Children.Add(b);
        b.Children.Add(c);
        c.Infobases.Add(target);

        var roots = new[] { pinned, a };
        var restoreTarget = new LastSelectionTarget(LastSelectionTargetKind.Infobase, target.Id);

        var occurrences = SelectionOccurrenceBuilder.Build(
            roots, restoreTarget, SelectionListMode.Grouped, target);
        var expansion = SelectionRestoreExpansionPlanner.Plan(
            restoreTarget, occurrences, SelectionListMode.Grouped);

        // Оба вхождения найдены: копия в «Закреплённых» и строка в физической группе.
        Assert.Contains(occurrences, o => o.Kind == SelectionOccurrenceKind.Pinned);
        Assert.Contains(occurrences, o =>
            o.Kind == SelectionOccurrenceKind.Group && o.Path == "A / B / C");

        // Но раскрывается только видимое вхождение — узел «Закреплённые» (корневой).
        Assert.Equal(SelectionExpansionReason.PinnedVisible, expansion.Reason);
        Assert.Empty(expansion.PathsToExpand);
        Assert.DoesNotContain("A", expansion.PathsToExpand);
        Assert.DoesNotContain("A / B", expansion.PathsToExpand);
        Assert.DoesNotContain("A / B / C", expansion.PathsToExpand);
    }

    /// <summary>
    /// Незакреплённая база по-прежнему раскрывает цепочку предков своей группы
    /// (issue #182/#187: поведение не изменилось).
    /// </summary>
    [Fact]
    public void UnpinnedInfobase_RestoreExpansion_ExpandsAncestorChain()
    {
        var target = CreateBase("Обычная", "A / B / C");
        var a = new GroupNodeViewModel(new Group { Id = "a", Name = "A" });
        var b = new GroupNodeViewModel(new Group { Id = "b", Name = "B" }, parent: a);
        var c = new GroupNodeViewModel(new Group { Id = "c", Name = "C" }, parent: b);
        a.Children.Add(b);
        b.Children.Add(c);
        c.Infobases.Add(target);

        var roots = new[] { a };
        var restoreTarget = new LastSelectionTarget(LastSelectionTargetKind.Infobase, target.Id);

        var occurrences = SelectionOccurrenceBuilder.Build(
            roots, restoreTarget, SelectionListMode.Grouped, target);
        var expansion = SelectionRestoreExpansionPlanner.Plan(
            restoreTarget, occurrences, SelectionListMode.Grouped);

        Assert.DoesNotContain(occurrences, o => o.Kind == SelectionOccurrenceKind.Pinned);
        Assert.Equal(SelectionExpansionReason.GroupPath, expansion.Reason);
        Assert.Equal(new[] { "A", "A / B", "A / B / C" }, expansion.PathsToExpand);
    }

    /// <summary>
    /// Свёрнутый узел «Закреплённые» разрешается для раскрытия (issue #187): его строки
    /// не материализуются, пока узел свёрнут. Развёрнутый/скрытый/отсутствующий узел
    /// раскрывать не нужно.
    /// </summary>
    [Fact]
    public void ResolvePinnedSectionPath_ReturnsKeyOnlyForCollapsedVisiblePinnedNode()
    {
        var target = CreateBase("Закреплённая", "A / B");
        var pinned = new GroupNodeViewModel(null, marker: GroupNodeViewModel.PinnedMarker);
        pinned.Infobases.Add(target);
        var roots = new[] { pinned };

        // По умолчанию узел развёрнут — раскрывать нечего.
        Assert.True(pinned.IsExpanded);
        Assert.Null(SelectionOccurrenceBuilder.ResolvePinnedSectionPath(roots));

        // Свёрнутый видимый узел раскрывается по своему ключу.
        pinned.SetExpandedSilent(false);
        Assert.Equal(
            GroupNodeViewModel.PinnedMarker,
            SelectionOccurrenceBuilder.ResolvePinnedSectionPath(roots));

        // Скрытый узел не раскрывается.
        pinned.IsVisible = false;
        Assert.Null(SelectionOccurrenceBuilder.ResolvePinnedSectionPath(roots));
    }

    /// <summary>
    /// Интеграция с политикой (issue #187): для свёрнутого узла «Закреплённые» план
    /// раскрывает только его ключ и НЕ раскрывает физическую группу закреплённой базы.
    /// </summary>
    [Fact]
    public void PinnedInfobase_WithCollapsedPinnedNode_ExpandsOnlyPinnedSection()
    {
        var target = CreateBase("Закреплённая", "A / B / C");
        var pinned = new GroupNodeViewModel(null, marker: GroupNodeViewModel.PinnedMarker);
        pinned.Infobases.Add(target);
        pinned.SetExpandedSilent(false);

        var a = new GroupNodeViewModel(new Group { Id = "a", Name = "A" });
        var b = new GroupNodeViewModel(new Group { Id = "b", Name = "B" }, parent: a);
        var c = new GroupNodeViewModel(new Group { Id = "c", Name = "C" }, parent: b);
        a.Children.Add(b);
        b.Children.Add(c);
        c.Infobases.Add(target);

        var roots = new[] { pinned, a };
        var restoreTarget = new LastSelectionTarget(LastSelectionTargetKind.Infobase, target.Id);

        var occurrences = SelectionOccurrenceBuilder.Build(
            roots, restoreTarget, SelectionListMode.Grouped, target);
        var pinnedSectionPath = SelectionOccurrenceBuilder.ResolvePinnedSectionPath(roots);
        var expansion = SelectionRestoreExpansionPlanner.Plan(
            restoreTarget, occurrences, SelectionListMode.Grouped, pinnedSectionPath);

        Assert.Equal(SelectionExpansionReason.PinnedVisible, expansion.Reason);
        Assert.Equal(new[] { GroupNodeViewModel.PinnedMarker }, expansion.PathsToExpand);
        Assert.DoesNotContain("A", expansion.PathsToExpand);
        Assert.DoesNotContain("A / B", expansion.PathsToExpand);
        Assert.DoesNotContain("A / B / C", expansion.PathsToExpand);
    }

    /// <summary>
    /// Source-guard: в ветке Infobase обеих оболочек больше нет прямого раскрытия
    /// физической группы; окно раскрывает только пути планировщика (issue #187).
    /// </summary>
    [Fact]
    public void RestoreViews_InfobaseBranch_UsePlannerNotPhysicalGroup()
    {
        var wpf = ReadRepoFile("Workspace1C", "Views", "MainWindow.Tree.cs");
        var avalonia = ReadRepoFile(
            "Workspace1C", "Views", "MainWindow.Avalonia.Scroll.cs");

        foreach (var source in new[] { wpf, avalonia })
        {
            Assert.Contains("PlanLastSelectionExpansion", source, StringComparison.Ordinal);
            Assert.DoesNotContain("ExpandGroupPathForRestore(groupPath)", source, StringComparison.Ordinal);
            Assert.DoesNotContain("ExpandGroupPathForRestore(ib.Group)", source, StringComparison.Ordinal);
            Assert.DoesNotContain("(target as Infobase)?.Group", source, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Source-guard: подготовка раскрытия в WPF-ViewModel идёт через
    /// <see cref="SelectionRestoreExpansionPlanner"/> и раскрывает только его пути.
    /// </summary>
    [Fact]
    public void PrepareLastSelectionExpansion_UsesExpansionPlanner()
    {
        var source = ReadRepoFile(
            "Workspace1C", "ViewModels", "MainViewModel.cs");

        Assert.Contains("PrepareLastSelectionExpansion", source, StringComparison.Ordinal);
        Assert.Contains("SelectionRestoreExpansionPlanner.Plan", source, StringComparison.Ordinal);
        Assert.Contains("PathsToExpand", source, StringComparison.Ordinal);
        Assert.Contains("ResolvePinnedSectionPath", source, StringComparison.Ordinal);
    }

    /// <summary>
    /// Source-guard: обе оболочки передают путь «Закреплённых» в политику и умеют
    /// раскрыть служебный узел (issue #187).
    /// </summary>
    [Fact]
    public void RestoreViewModels_PassPinnedSectionPathToPlanner()
    {
        var wpf = ReadRepoFile("Workspace1C", "ViewModels", "MainViewModel.cs");
        var avalonia = ReadRepoFile(
            "Workspace1C", "ViewModels", "MainViewModel.Avalonia.cs");

        foreach (var source in new[] { wpf, avalonia })
        {
            Assert.Contains("PlanLastSelectionExpansion", source, StringComparison.Ordinal);
            Assert.Contains("ResolvePinnedSectionPath", source, StringComparison.Ordinal);
            Assert.Contains("SelectionRestoreExpansionPlanner.Plan", source, StringComparison.Ordinal);
        }

        // WPF резолвит служебный узел по NodeKey, Avalonia — через FindNode с тем же условием.
        Assert.Contains("FindSpecialNodeByKey", wpf, StringComparison.Ordinal);
        Assert.Contains("FindNode(n => n.Group is null", avalonia, StringComparison.Ordinal);
    }

    private static Infobase CreateBase(string name, string group) => new()
    {
        Id = "id-" + name,
        Name = name,
        Group = group,
        Connection = new ConnectionSettings { Type = ConnectionType.File, FilePath = @"C:\bases\demo" }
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
