using System;
using System.IO;
using System.Linq;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #188 «Не восстанавливается WindowState окна, только его размеры (2)»:
/// после «развернуть → свернуть в трей → показать → закрыть → перезапустить» окно
/// открывалось размером как развёрнутое, но в состоянии <c>Normal</c>.
/// <para>
/// Проверяется ЧИСТАЯ политика <see cref="WindowStateRestorePolicy"/>: как сохранять
/// обычное окно, чьи фактические границы совпали с рабочей областью (maximized-размеры),
/// как не потерять restore-bounds развёрнутого окна (#171) и как исправлять старые
/// <c>settings.json</c> с <c>Normal</c> + maximized-размерами. Дополнительно —
/// source-guard ограничителя рабочей области и проверка диагностики
/// <see cref="WindowStateTrace"/>.
/// </para>
/// </summary>
public sealed class Issue188WindowStateRegressionTests
{
    private static readonly WindowLayoutBounds WorkArea = new(1920, 1040, 0, 0);

    /// <summary>Границы «развёрнутого» окна WPF: рабочая область плюс невидимая рамка.</summary>
    private static readonly WindowLayoutBounds MaximizedBounds = new(1936, 1056, -8, -8);

    private static readonly WindowLayoutBounds NormalBounds = new(1200, 760, 100, 80);

    // ===================== PlanSave: Normal + maximized-размеры =====================

    [Fact]
    public void PlanSave_NormalWithMaximizedActual_UsesLastRestoreBounds()
    {
        // Сценарий #188: окно свернули в трей, показали, и оно оказалось Normal с
        // maximized-размерами. Снимок _lastRestoreBounds — единственный источник
        // нормального размера, который нельзя потерять при закрытии.
        var plan = WindowStateRestorePolicy.PlanSave(
            "Normal",
            actualBounds: MaximizedBounds,
            restoreBounds: MaximizedBounds,
            savedBounds: null,
            lastRestoreBounds: NormalBounds,
            workArea: WorkArea,
            tolerance: 0,
            minWidth: 900,
            minHeight: 600);

        Assert.True(plan.Save);
        Assert.Equal(WindowRestoreState.Normal, plan.State);
        Assert.True(plan.BoundsValid);
        Assert.Equal(NormalBounds, plan.Bounds);
        Assert.Equal("Normal", WindowStateRestorePolicy.ToStateName(plan.State));
    }

    [Fact]
    public void PlanSave_NormalWithMaximizedActual_FallsBackToSavedNormalBounds()
    {
        var plan = WindowStateRestorePolicy.PlanSave(
            "Normal",
            actualBounds: MaximizedBounds,
            restoreBounds: MaximizedBounds,
            savedBounds: NormalBounds,
            lastRestoreBounds: null,
            workArea: WorkArea,
            tolerance: 0,
            minWidth: 900,
            minHeight: 600);

        Assert.True(plan.Save);
        Assert.Equal(WindowRestoreState.Normal, plan.State);
        Assert.True(plan.BoundsValid);
        Assert.Equal(NormalBounds, plan.Bounds);
    }

    [Fact]
    public void PlanSave_NormalWithMaximizedActualAndNoHistory_BuildsLegacyNormalBounds()
    {
        var plan = WindowStateRestorePolicy.PlanSave(
            "Normal",
            actualBounds: MaximizedBounds,
            restoreBounds: MaximizedBounds,
            savedBounds: null,
            lastRestoreBounds: null,
            workArea: WorkArea,
            tolerance: 0,
            minWidth: 900,
            minHeight: 600);

        Assert.True(plan.Save);
        Assert.Equal(WindowRestoreState.Normal, plan.State);
        Assert.True(plan.BoundsValid);
        // Максимальные размеры не сохранены как обычные: окно меньше рабочей области.
        Assert.True(plan.Bounds.Width < WorkArea.Width);
        Assert.True(plan.Bounds.Height < WorkArea.Height);
        Assert.True(plan.Bounds.Width >= 900);
        Assert.True(plan.Bounds.Height >= 600);
    }

    // ===================== PlanSave: Maximized + restore-bounds (#171) =====================

    [Fact]
    public void PlanSave_MaximizedWithRestoreBounds_KeepsMaximizedAndRestoreBounds()
    {
        // Регресс #171: развёрнутое окно сохраняется как Maximized, а размером —
        // restore-bounds, чтобы следующий запуск не взял maximized-размер как обычный.
        var plan = WindowStateRestorePolicy.PlanSave(
            "Maximized",
            actualBounds: MaximizedBounds,
            restoreBounds: NormalBounds,
            savedBounds: null,
            lastRestoreBounds: null,
            workArea: WorkArea,
            tolerance: 0,
            minWidth: 900,
            minHeight: 600);

        Assert.True(plan.Save);
        Assert.Equal(WindowRestoreState.Maximized, plan.State);
        Assert.True(plan.BoundsValid);
        Assert.Equal(NormalBounds, plan.Bounds);
    }

    [Fact]
    public void PlanSave_MaximizedPrefersLastRestoreBoundsOverPollutedRestoreBounds()
    {
        // Программный разворот до первого показа мог сделать RestoreBounds равным
        // maximized-размерам. Снимок _lastRestoreBounds должен победить.
        var plan = WindowStateRestorePolicy.PlanSave(
            "Maximized",
            actualBounds: MaximizedBounds,
            restoreBounds: MaximizedBounds,
            savedBounds: null,
            lastRestoreBounds: NormalBounds,
            workArea: WorkArea,
            tolerance: 0,
            minWidth: 900,
            minHeight: 600);

        Assert.True(plan.Save);
        Assert.Equal(WindowRestoreState.Maximized, plan.State);
        Assert.True(plan.BoundsValid);
        Assert.Equal(NormalBounds, plan.Bounds);
    }

    // ===================== ShouldReapplyMaximized =====================

    [Theory]
    [InlineData("Maximized", "Normal", true)]
    [InlineData("Maximized", "Minimized", true)]
    [InlineData("maximized", "normal", true)]
    [InlineData("Maximized", "Maximized", false)]
    [InlineData("Normal", "Normal", false)]
    [InlineData("Normal", "Maximized", false)]
    [InlineData(null, "Normal", false)]
    [InlineData("", "Normal", false)]
    public void ShouldReapplyMaximized_ReappliesOnlyWhenSavedMaximizedAndLost(
        string? savedState,
        string? currentState,
        bool expected)
    {
        Assert.Equal(expected, WindowStateRestorePolicy.ShouldReapplyMaximized(savedState, currentState));
    }

    // ===================== IsMaximizedSizedBounds на 100/125/150 % =====================

    [Theory]
    // 100 %: рабочая область 1920×1040 DIP.
    [InlineData(1920, 1040, 0, 0, 1936, 1056, -8, -8)]
    // 125 %: рабочая область 1536×832 DIP.
    [InlineData(1536, 832, 0, 0, 1552, 848, -8, -8)]
    // 150 %: рабочая область 1280×693.333 DIP.
    [InlineData(1280, 693.333, 0, 0, 1296, 709.333, -8, -8)]
    public void IsMaximizedSizedBounds_DetectsMaximizedBoundsAtDifferentDpi(
        double workWidth,
        double workHeight,
        double workLeft,
        double workTop,
        double width,
        double height,
        double left,
        double top)
    {
        var workArea = new WindowLayoutBounds(workWidth, workHeight, workLeft, workTop);
        var bounds = new WindowLayoutBounds(width, height, left, top);

        Assert.True(WindowStateRestorePolicy.IsMaximizedSizedBounds(bounds, workArea));
    }

    [Fact]
    public void IsMaximizedSizedBounds_RejectsNormalAndSnappedWindows()
    {
        Assert.False(WindowStateRestorePolicy.IsMaximizedSizedBounds(NormalBounds, WorkArea));
        // Пристёгнутое к левой половине окно не является maximized.
        Assert.False(WindowStateRestorePolicy.IsMaximizedSizedBounds(
            new WindowLayoutBounds(960, 1040, 0, 0), WorkArea));
    }

    [Fact]
    public void IsMaximizedSizedBounds_RespectsTolerance()
    {
        // Границы чуть меньше рабочей области: без допуска — не maximized, с допуском — да.
        var slightlySmaller = new WindowLayoutBounds(1912, 1032, 4, 4);

        Assert.False(WindowStateRestorePolicy.IsMaximizedSizedBounds(slightlySmaller, WorkArea, tolerance: 0));
        Assert.True(WindowStateRestorePolicy.IsMaximizedSizedBounds(slightlySmaller, WorkArea, tolerance: 8));
    }

    // ===================== Обратная совместимость старых settings.json =====================

    [Fact]
    public void NormalizeBoundsForSave_LegacyNormalWithMaximizedBounds_ProducesNormalBounds()
    {
        // Старые настройки: WindowState=Normal, но размеры как у развёрнутого окна.
        // Сохранять их как обычные нельзя — иначе окно и дальше выглядит развёрнутым.
        var plan = WindowStateRestorePolicy.NormalizeBoundsForSave(
            WindowRestoreState.Normal,
            bounds: MaximizedBounds,
            workArea: WorkArea,
            minWidth: 900,
            minHeight: 600,
            tolerance: 0);

        Assert.True(plan.Save);
        Assert.Equal(WindowRestoreState.Normal, plan.State);
        Assert.True(plan.BoundsValid);
        Assert.True(plan.Bounds.Width < WorkArea.Width);
        Assert.True(plan.Bounds.Height < WorkArea.Height);
        Assert.True(plan.Bounds.Width >= 900);
        Assert.True(plan.Bounds.Height >= 600);
        // Уменьшенный размер центрируется в рабочей области.
        Assert.Equal(
            WorkArea.Left + (WorkArea.Width - plan.Bounds.Width) / 2,
            plan.Bounds.Left,
            precision: 3);
        Assert.Equal(
            WorkArea.Top + (WorkArea.Height - plan.Bounds.Height) / 2,
            plan.Bounds.Top,
            precision: 3);
    }

    [Fact]
    public void NormalizeBoundsForSave_RejectsBoundsBelowMinimumSize()
    {
        var tiny = new WindowLayoutBounds(200, 150, 10, 10);

        var plan = WindowStateRestorePolicy.NormalizeBoundsForSave(
            WindowRestoreState.Normal,
            bounds: tiny,
            workArea: WorkArea,
            minWidth: 900,
            minHeight: 600,
            tolerance: 0);

        Assert.True(plan.Save);
        Assert.True(plan.BoundsValid);
        Assert.True(plan.Bounds.Width >= 900);
        Assert.True(plan.Bounds.Height >= 600);
    }

    // ===================== Source-guard: ограничитель рабочей области =====================

    [Fact]
    public void WpfWorkAreaLimiter_DoesNotAssignWidthHeightToNonNormalWindow()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowWorkAreaLimiter.cs");

        var methodStart = code.IndexOf(
            "private static Rect? ApplySizeConstraints(Window window)",
            StringComparison.Ordinal);
        Assert.True(methodStart >= 0, "ApplySizeConstraints не найден в WindowWorkAreaLimiter.cs.");

        var guard = code.IndexOf(
            "if (window.WindowState != WindowState.Normal)",
            methodStart,
            StringComparison.Ordinal);
        Assert.True(guard > methodStart, "Ожидалась проверка WindowState в ApplySizeConstraints.");

        var widthAssignment = code.IndexOf("window.Width = maxWidth", methodStart, StringComparison.Ordinal);
        var heightAssignment = code.IndexOf("window.Height = maxHeight", methodStart, StringComparison.Ordinal);

        Assert.True(widthAssignment > guard,
            "Присвоение window.Width должно идти после проверки WindowState (issue #188).");
        Assert.True(heightAssignment > guard,
            "Присвоение window.Height должно идти после проверки WindowState (issue #188).");
    }

    // ===================== Диагностика WindowStateTrace =====================

    [Fact]
    public void WindowStateTrace_FormatLine_ContainsAllDiagnosticFields()
    {
        var line = WindowStateTrace.FormatLine(
            "stateChanged",
            "Normal",
            MaximizedBounds,
            NormalBounds,
            isLoaded: true,
            note: "saved=Maximized");

        Assert.Contains("event=stateChanged", line, StringComparison.Ordinal);
        Assert.Contains("state=Normal", line, StringComparison.Ordinal);
        Assert.Contains("actual=1936x1056@-8,-8", line, StringComparison.Ordinal);
        Assert.Contains("restore=1200x760@100,80", line, StringComparison.Ordinal);
        Assert.Contains("loaded=True", line, StringComparison.Ordinal);
        Assert.Contains("note=saved=Maximized", line, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowStateTrace_FormatLine_MarksMissingAndInvalidBounds()
    {
        var missing = WindowStateTrace.FormatLine("loaded", null, null, null, null, null);
        Assert.Contains("state=none", missing, StringComparison.Ordinal);
        Assert.Contains("actual=none", missing, StringComparison.Ordinal);
        Assert.Contains("restore=none", missing, StringComparison.Ordinal);
        Assert.Contains("loaded=none", missing, StringComparison.Ordinal);

        var invalid = new WindowLayoutBounds(double.NaN, double.NaN, double.NaN, double.NaN);
        var line = WindowStateTrace.FormatLine("closing", "Maximized", invalid, invalid, false, null);
        Assert.Contains("actual=invalid", line, StringComparison.Ordinal);
        Assert.Contains("restore=invalid", line, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowStateTrace_IsRegisteredAsDiagnosticFlag()
    {
        Assert.Equal("CM_WINDOWSTATE", TraceFlags.WindowStateFlag);
        Assert.Contains(TraceFlags.WindowStateFlag, TraceFlagsFormat.KnownFlags);
        Assert.Equal("windowstate-debug.log", WindowStateTrace.FileName);
    }

    [Fact]
    public void WpfWindow_LogsKeyWindowStateSteps()
    {
        var events = ReadProjectFile("Workspace1C", "Views", "MainWindow.Events.cs");
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var tray = ReadProjectFile("Workspace1C", "Views", "MainWindow.Tray.cs");

        Assert.Contains("WindowStateTrace.Log", events, StringComparison.Ordinal);
        Assert.Contains("\"closing\"", events, StringComparison.Ordinal);
        Assert.Contains("\"loaded\"", events, StringComparison.Ordinal);
        Assert.Contains("\"sourceInitialized\"", window, StringComparison.Ordinal);
        Assert.Contains("\"stateChanged\"", window, StringComparison.Ordinal);
        Assert.Contains("\"trayShow\"", tray, StringComparison.Ordinal);
    }

    // ===================== Сценарии трея (issue #188, T8) =====================

    [Fact]
    public void TrayScenario_MaximizedClosedToTray_StaysMaximized()
    {
        // «Развернуть → свернуть в трей → показать → закрыть»: снимок restore-bounds
        // фиксирует нормальный размер до разворота, а состояние на диске остаётся
        // Maximized даже если окно при показе оказалось Normal с maximized-размерами.
        var savePlan = WindowStateRestorePolicy.PlanSave(
            "Maximized",
            actualBounds: MaximizedBounds,
            restoreBounds: MaximizedBounds,
            savedBounds: null,
            lastRestoreBounds: NormalBounds,
            workArea: WorkArea,
            tolerance: 0,
            minWidth: 900,
            minHeight: 600);

        Assert.True(savePlan.Save);
        Assert.Equal(WindowRestoreState.Maximized, savePlan.State);
        Assert.True(savePlan.BoundsValid);
        Assert.Equal(NormalBounds, savePlan.Bounds);

        // Показ из трея: сохранено Maximized, текущее состояние Normal — надо вернуть.
        Assert.True(WindowStateRestorePolicy.ShouldReapplyMaximized(
            WindowStateRestorePolicy.ToStateName(savePlan.State),
            WindowStateRestorePolicy.NormalStateName));
    }

    [Fact]
    public void RestoreThenClose_SavesNormalWithNormalBounds()
    {
        // «Развернуть → восстановить → закрыть»: состояние Normal и нормальные
        // размеры, а не maximized-размеры из RestoreBounds.
        var savePlan = WindowStateRestorePolicy.PlanSave(
            "Normal",
            actualBounds: NormalBounds,
            restoreBounds: MaximizedBounds,
            savedBounds: NormalBounds,
            lastRestoreBounds: NormalBounds,
            workArea: WorkArea,
            tolerance: 0,
            minWidth: 900,
            minHeight: 600);

        Assert.True(savePlan.Save);
        Assert.Equal(WindowRestoreState.Normal, savePlan.State);
        Assert.True(savePlan.BoundsValid);
        Assert.Equal(NormalBounds, savePlan.Bounds);
        Assert.False(WindowStateRestorePolicy.IsMaximizedSizedBounds(savePlan.Bounds, WorkArea));
    }

    // ===================== Source-guard: интеграция в трей и закрытие =====================

    [Fact]
    public void WpfTrayShow_ReappliesMaximized()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.Tray.cs");
        AssertMethodContains(code, "private void RestoreFromTray()", "ShouldReapplyMaximized");
    }

    [Fact]
    public void AvaloniaTrayShow_ReappliesMaximized()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Tray.cs");
        AssertMethodContains(code, "public void ShowAndActivate()", "ShouldReapplyMaximized");
    }

    [Fact]
    public void WpfClosing_UsesLastRestoreBounds()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.Events.cs");
        AssertMethodContains(code, "protected override void OnClosing", "_lastRestoreBounds");
        Assert.Contains("GetCurrentWorkAreaBounds()", code, StringComparison.Ordinal);
        Assert.Contains("ReconfirmMaximizedState", code, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaSaveWindowLayout_UsesLastRestoreBounds()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        AssertMethodContains(code, "private void SaveWindowLayout()", "_lastRestoreBounds");
        Assert.Contains("GetCurrentWorkAreaDip()", code, StringComparison.Ordinal);
        Assert.Contains("ReconfirmMaximizedState", code, StringComparison.Ordinal);
    }

    // ===================== Вспомогательные методы =====================

    /// <summary>
    /// Проверяет, что тело метода (от сигнатуры до следующего закрытия блока на том же
    /// отступе) содержит искомый фрагмент. Source-guard не должен зависеть от того, где
    /// именно в файле объявлен метод.
    /// </summary>
    private static void AssertMethodContains(string code, string signature, string expected)
    {
        var start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Не найден метод: {signature}");

        var nextMethod = code.IndexOf("\n        private ", start + signature.Length, StringComparison.Ordinal);
        var nextProtected = code.IndexOf("\n        protected ", start + signature.Length, StringComparison.Ordinal);
        var nextPublic = code.IndexOf("\n        public ", start + signature.Length, StringComparison.Ordinal);

        var end = code.Length;
        foreach (var candidate in new[] { nextMethod, nextProtected, nextPublic })
        {
            if (candidate > start && candidate < end)
                end = candidate;
        }

        var body = code.Substring(start, end - start);
        Assert.Contains(expected, body, StringComparison.Ordinal);
    }

    private static string ReadProjectFile(params string[] parts)
    {
        var path = Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray());
        Assert.True(File.Exists(path), $"Файл проекта не найден: {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Workspace1C.slnx")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
