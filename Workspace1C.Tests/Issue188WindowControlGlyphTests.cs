using System;
using System.IO;
using System.Linq;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #188 «Не восстанавливается WindowState окна, только его размеры (2)» —
/// вторая итерация по комментарию автора (ArtyoZ, 01.12.2026 06:11): дело не в
/// <c>WindowState</c>, а в рисуемых системных кнопках собственного заголовка —
/// для <c>Maximized</c> должен рисоваться 🗗, для <c>Normal</c> — 🗖.
/// <para>
/// Проверяется чистая политика <see cref="WindowControlGlyphPolicy"/> (все состояния,
/// включая <c>Minimized</c> и невалидные значения), source-guard синхронизации глифа
/// в точках жизненного цикла главного окна и подтверждение <c>Maximized</c> после
/// старта в безрамковом режиме (<see cref="WindowStateRestorePolicy.ShouldReapplyMaximizedAfterStartup"/>).
/// UI-дерево не поднимается — по стилю <c>Issue188WindowStateRegressionTests</c> и
/// <c>Issue179WindowTitleBarTests</c>.
/// </para>
/// </summary>
public sealed class Issue188WindowControlGlyphTests
{
    // ===================== Политика: все состояния =====================

    [Theory]
    [InlineData("Normal", WindowControlGlyph.Maximize)]
    [InlineData("Maximized", WindowControlGlyph.Restore)]
    [InlineData("normal", WindowControlGlyph.Maximize)]
    [InlineData("maximized", WindowControlGlyph.Restore)]
    [InlineData("  Normal  ", WindowControlGlyph.Maximize)]
    [InlineData("  MAXIMIZED  ", WindowControlGlyph.Restore)]
    public void Resolve_NormalAndMaximized_MapToCorrectGlyph(
        string state,
        WindowControlGlyph expected)
    {
        // Maximized → 🗗 (Restore), Normal → 🗖 (Maximize) — требование автора issue.
        Assert.Equal(expected, WindowControlGlyphPolicy.Resolve(state));
    }

    [Theory]
    [InlineData(WindowControlGlyph.Maximize)]
    [InlineData(WindowControlGlyph.Restore)]
    public void Resolve_Minimized_KeepsPreviousGlyph(WindowControlGlyph previous)
    {
        // Окно свёрнуто — заголовок не виден, глиф не должен мигать/меняться.
        Assert.Equal(previous, WindowControlGlyphPolicy.Resolve("Minimized", previous));
        Assert.Equal(previous, WindowControlGlyphPolicy.Resolve("minimized", previous));
        Assert.Equal(previous, WindowControlGlyphPolicy.Resolve("  MINIMIZED  ", previous));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Unknown")]
    [InlineData("Hover")]
    [InlineData("Maximizedish")]
    public void Resolve_InvalidState_KeepsPreviousGlyph(string? state)
    {
        // Мусор/пустое состояние не должно менять нарисованный глиф.
        Assert.Equal(WindowControlGlyph.Maximize,
            WindowControlGlyphPolicy.Resolve(state, WindowControlGlyph.Maximize));
        Assert.Equal(WindowControlGlyph.Restore,
            WindowControlGlyphPolicy.Resolve(state, WindowControlGlyph.Restore));
    }

    [Fact]
    public void Resolve_DefaultPrevious_IsMaximize()
    {
        // До первого применения состояния в XAML видим MaximizeGlyphPath — политика
        // должна вести себя так же, чтобы стартовый кадр не мигал.
        Assert.Equal(WindowControlGlyphPolicy.DefaultGlyph, WindowControlGlyph.Maximize);
        Assert.Equal(WindowControlGlyph.Maximize, WindowControlGlyphPolicy.Resolve(null));
        Assert.Equal(WindowControlGlyph.Maximize, WindowControlGlyphPolicy.Resolve("Minimized"));
    }

    [Theory]
    [InlineData(WindowControlGlyph.Maximize, true, false)]
    [InlineData(WindowControlGlyph.Restore, false, true)]
    public void VisibilityHelpers_ExposeExactlyOneGlyph(
        WindowControlGlyph glyph,
        bool maximizeVisible,
        bool restoreVisible)
    {
        // В каждый момент виден ровно один путь: 🗖 или 🗗.
        Assert.Equal(maximizeVisible, WindowControlGlyphPolicy.IsMaximizeVisible(glyph));
        Assert.Equal(restoreVisible, WindowControlGlyphPolicy.IsRestoreVisible(glyph));
        Assert.NotEqual(
            WindowControlGlyphPolicy.IsMaximizeVisible(glyph),
            WindowControlGlyphPolicy.IsRestoreVisible(glyph));
    }

    // ===================== Подтверждение Maximized после старта =====================

    [Theory]
    [InlineData("Maximized", "Normal", true, true)]
    // Сохранённый Maximized потерян, даже если применены restore-bounds (границы
    // меньше рабочей области) — развёрнутость всё равно возвращаем.
    [InlineData("Maximized", "Normal", false, true)]
    [InlineData("maximized", "normal", false, true)]
    // Свёрнутое окно не трогаем: заголовка нет, показ из трея — отдельный сценарий.
    [InlineData("Maximized", "Minimized", true, false)]
    // Состояние уже верное — повторно не разворачиваем.
    [InlineData("Maximized", "Maximized", true, false)]
    [InlineData("Normal", "Normal", true, false)]
    [InlineData("Normal", "Maximized", true, false)]
    [InlineData(null, "Normal", true, false)]
    [InlineData("", "Normal", true, false)]
    // Неизвестное текущее состояние: без подтверждения границами не трогаем.
    [InlineData("Maximized", "Unknown", false, false)]
    [InlineData("Maximized", "Unknown", true, true)]
    public void ShouldReapplyMaximizedAfterStartup_ReturnsExpected(
        string? savedState,
        string? currentState,
        bool boundsMatchWorkArea,
        bool expected)
    {
        Assert.Equal(
            expected,
            WindowStateRestorePolicy.ShouldReapplyMaximizedAfterStartup(
                savedState, currentState, boundsMatchWorkArea));
    }

    [Fact]
    public void BorderlessStartup_SavedMaximizedButNormalAndWorkAreaSized_IsReapplied()
    {
        // Регресс #188 (вторая итерация): в безрамковом режиме окно открылось
        // размером с рабочую область, но в Normal — рисуется 🗖 вместо 🗗.
        var workArea = new WindowLayoutBounds(1920, 1040, 0, 0);
        var actual = new WindowLayoutBounds(1936, 1056, -8, -8);

        var boundsMatch = WindowStateRestorePolicy.IsMaximizedSizedBounds(
            actual, workArea, tolerance: 2);

        Assert.True(WindowStateRestorePolicy.ShouldReapplyMaximizedAfterStartup(
            "Maximized", "Normal", boundsMatch));
    }

    // ===================== Source-guard: главное окно WPF =====================

    [Fact]
    public void MainWindow_SyncMethodUsesPurePolicy()
    {
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var body = ExtractMethod(window, "private void SyncWindowControlGlyphs");

        Assert.Contains("WindowControlGlyphPolicy.Resolve", body, StringComparison.Ordinal);
        Assert.Contains("IsMaximizeVisible", body, StringComparison.Ordinal);
        Assert.Contains("IsRestoreVisible", body, StringComparison.Ordinal);
        Assert.Contains("MaximizeGlyphPath.Visibility", body, StringComparison.Ordinal);
        Assert.Contains("RestoreGlyphPath.Visibility", body, StringComparison.Ordinal);
        // Метод должен быть null-safe: разметка может быть ещё не готова.
        Assert.Contains("MaximizeGlyphPath is null", body, StringComparison.Ordinal);
        Assert.Contains("RestoreGlyphPath is null", body, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindow_InitializationSynchronizesGlyphs()
    {
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var constructor = ExtractMethod(
            window, "public MainWindow(ViewModels.MainViewModel? viewModel = null)");

        Assert.Contains("UpdateWindowControlGlyphs();", constructor, StringComparison.Ordinal);
        Assert.Contains("SyncWindowControlGlyphs();", constructor, StringComparison.Ordinal);
    }

    [Fact]
    public void OnWindowStateChanged_SynchronizesGlyphs()
    {
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var body = ExtractMethod(window, "private void OnWindowStateChanged");

        Assert.Contains("SyncWindowControlGlyphs();", body, StringComparison.Ordinal);
        // Прямое переключение Visibility заменено единым методом (не дублируем логику).
        Assert.DoesNotContain("MaximizeGlyphPath.Visibility = maximized", body, StringComparison.Ordinal);
        Assert.DoesNotContain("RestoreGlyphPath.Visibility = maximized", body, StringComparison.Ordinal);
    }

    [Fact]
    public void OnWindowSourceInitialized_SynchronizesGlyphs()
    {
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var body = ExtractMethod(window, "private void OnWindowSourceInitialized");

        Assert.Contains("EnsureSavedWindowState(finalAttempt: false);", body, StringComparison.Ordinal);
        Assert.Contains("SyncWindowControlGlyphs();", body, StringComparison.Ordinal);
    }

    [Fact]
    public void OnWindowLoaded_SynchronizesGlyphs()
    {
        var events = ReadProjectFile("Workspace1C", "Views", "MainWindow.Events.cs");
        var body = ExtractMethod(events, "private void OnWindowLoaded");

        Assert.Contains("EnsureSavedWindowState(finalAttempt: true);", body, StringComparison.Ordinal);
        Assert.Contains("SyncWindowControlGlyphs();", body, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureSavedWindowState_SynchronizesGlyphsAfterApplyingState()
    {
        var events = ReadProjectFile("Workspace1C", "Views", "MainWindow.Events.cs");
        var body = ExtractMethod(events, "private void EnsureSavedWindowState");

        Assert.Contains("SyncWindowControlGlyphs();", body, StringComparison.Ordinal);
    }

    [Fact]
    public void ReconfirmMaximizedState_UsesPolicyAndSynchronizesGlyphs()
    {
        var events = ReadProjectFile("Workspace1C", "Views", "MainWindow.Events.cs");
        var body = ExtractMethod(events, "private void ReconfirmMaximizedState");

        Assert.Contains("ShouldReapplyMaximizedAfterStartup", body, StringComparison.Ordinal);
        Assert.Contains("IsMaximizedSizedBounds", body, StringComparison.Ordinal);
        Assert.Contains("SyncWindowControlGlyphs();", body, StringComparison.Ordinal);
    }

    [Fact]
    public void OnThemeChanged_SynchronizesGlyphs()
    {
        var menu = ReadProjectFile("Workspace1C", "Views", "MainWindow.UtilitiesMenu.cs");
        var body = ExtractMethod(menu, "private void OnThemeChanged");

        Assert.Contains("UpdateWindowControlGlyphs();", body, StringComparison.Ordinal);
        Assert.Contains("SyncWindowControlGlyphs();", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Xaml_DefinesBothGlyphPathsWithMaximizeVisibleByDefault()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        Assert.Contains("x:Name=\"MaximizeGlyphPath\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"RestoreGlyphPath\"", xaml, StringComparison.Ordinal);

        // Restore по умолчанию скрыт: стартовый кадр — 🗖, затем политика уточняет.
        var restore = xaml.IndexOf("x:Name=\"RestoreGlyphPath\"", StringComparison.Ordinal);
        Assert.True(restore >= 0);
        var restoreTagEnd = xaml.IndexOf("/>", restore, StringComparison.Ordinal);
        Assert.True(restoreTagEnd > restore);
        var restoreTag = xaml.Substring(restore, restoreTagEnd - restore);
        Assert.Contains("Visibility=\"Collapsed\"", restoreTag, StringComparison.Ordinal);
    }

    // ===================== Вспомогательные методы =====================

    /// <summary>
    /// Извлекает тело метода от сигнатуры до следующего объявления метода того же
    /// уровня (8 пробелов отступа). Не зависит от позиции метода в файле.
    /// </summary>
    private static string ExtractMethod(string code, string signature)
    {
        var start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Не найден метод: {signature}");

        var end = code.Length;
        foreach (var marker in new[]
                 {
                     "\n        private ", "\n        protected ", "\n        public ",
                     "\n        internal ", "\n        static "
                 })
        {
            var candidate = code.IndexOf(marker, start + signature.Length, StringComparison.Ordinal);
            if (candidate > start && candidate < end)
                end = candidate;
        }

        return code.Substring(start, end - start);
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
