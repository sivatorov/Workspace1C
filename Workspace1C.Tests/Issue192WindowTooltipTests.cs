using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #192 «Неверная подсказка для своей системной кнопки 🗗» — для кнопки
/// «развернуть/свернуть в окно» в собственном заголовке нужна единая подсказка
/// «Свернуть в окно» во всех окнах: главном (WPF и Avalonia) и дочерних.
/// <para>
/// Проверяется словарная запись <c>Window.RestoreInWindow</c>, source-guard
/// обновления подсказки в главном окне и дочерних окнах, а также сохранение
/// прежней подсказки при <c>Minimized</c> (по аналогии с глифом).
/// UI-дерево не поднимается — по стилю <c>Issue188WindowControlGlyphTests</c>.
/// </para>
/// </summary>
public sealed class Issue192WindowTooltipTests
{
    // ===================== Локализация =====================

    [Theory]
    [InlineData("ru", "Свернуть в окно")]
    [InlineData("en", "Restore Down")]
    public void Localization_RestoreInWindow_IsDefinedWithExpectedText(
        string language, string expected)
    {
        using var document = JsonDocument.Parse(
            ReadProjectFile("Workspace1C", "Localization", "Languages", language + ".json"));

        var strings = document.RootElement.GetProperty("strings");
        Assert.True(strings.TryGetProperty("Window.RestoreInWindow", out var value),
            $"Ключ Window.RestoreInWindow отсутствует в {language}.json");
        Assert.Equal(expected, value.GetString());

        // Существующие ключи не удалены и не переименованы.
        Assert.True(strings.TryGetProperty("Window.Restore", out _));
        Assert.True(strings.TryGetProperty("Window.Maximize", out _));
    }

    // ===================== Главное окно WPF =====================

    [Fact]
    public void MainWindowWpf_SyncUpdatesMaximizeTooltip()
    {
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var body = ExtractMethod(window, "private void SyncWindowControlGlyphs");

        // В развёрнутом состоянии — единая подсказка «Свернуть в окно».
        Assert.Contains("Window.RestoreInWindow", body, StringComparison.Ordinal);
        Assert.Contains("Window.Maximize", body, StringComparison.Ordinal);
        Assert.Contains("MaximizeButton.ToolTip", body, StringComparison.Ordinal);
        // Доступное имя синхронизируется с подсказкой.
        Assert.Contains("UiAutomation.SetNameFromTip(MaximizeButton)", body, StringComparison.Ordinal);
        // При Minimized подсказку не сбрасываем (ветка/условие пропуска).
        Assert.Contains("!= WindowState.Minimized", body, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindowWpf_XamlKeepsInitialMaximizeTooltip()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        Assert.Contains("{loc:Loc Window.Maximize}", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("{loc:Loc Window.RestoreInWindow}", xaml, StringComparison.Ordinal);
    }

    // ===================== Главное окно Avalonia =====================

    [Fact]
    public void MainWindowAvalonia_UpdateGlyphUpdatesMaximizeTooltip()
    {
        var window = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Controls.cs");
        var body = ExtractMethod(window, "private void UpdateGlyph");

        Assert.Contains("Window.RestoreInWindow", body, StringComparison.Ordinal);
        Assert.Contains("Window.Maximize", body, StringComparison.Ordinal);
        Assert.Contains("ToolTip.SetTip(this", body, StringComparison.Ordinal);
        Assert.Contains("UiAutomation.SetNameFromTip(this)", body, StringComparison.Ordinal);
        // При Minimized подсказку не меняем.
        Assert.Contains("!= WindowState.Minimized", body, StringComparison.Ordinal);
    }

    // ===================== Дочерние окна =====================

    [Theory]
    [InlineData("ModalWindowBase.cs")]
    [InlineData("WindowChromeHelper.cs")]
    public void ChildWindows_UseRestoreInWindowTooltip(string fileName)
    {
        var source = ReadProjectFile("Workspace1C", "Views", fileName);

        // Единая подсказка «Свернуть в окно» вместо старого «Восстановить».
        Assert.Contains("Window.RestoreInWindow", source, StringComparison.Ordinal);
        Assert.DoesNotContain("T(\"Window.Restore\")", source, StringComparison.Ordinal);
        // Обычное состояние по-прежнему подсказывает «Развернуть».
        Assert.Contains("Window.Maximize", source, StringComparison.Ordinal);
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
