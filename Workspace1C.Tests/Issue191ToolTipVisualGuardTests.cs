using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #191 «Ошибка при открытии что нового»: при открытии окна «Доступна новая версия»
/// (и потере фокуса главным окном) <c>ToolTipCloser</c> обходил цепочку родителей от
/// <c>Keyboard.FocusedElement</c>/<c>Mouse.DirectlyOver</c> и вызывал
/// <c>VisualTreeHelper.GetParent</c> для произвольного <c>DependencyObject</c>. Если фокус/курсор
/// попадали на <c>Paragraph</c>/<c>Run</c> из FlowDocument окна «Что нового», WPF бросал
/// <c>InvalidOperationException</c> («не является Visual или Visual3D»).
/// <para>
/// Source-guard: проверяем, что перед <c>VisualTreeHelper.GetParent</c> и
/// <c>VisualTreeHelper.GetChildrenCount/GetChild</c> стоит проверка на Visual/Visual3D и что
/// небезопасный обход без такой проверки отсутствует.
/// </para>
/// </summary>
public sealed class Issue191ToolTipVisualGuardTests
{
    private const string VisualGuard =
        "node is not Visual && node is not System.Windows.Media.Media3D.Visual3D";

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

    private static string ReadToolTipCloserSource() =>
        ReadProjectFile("Workspace1C", "Views", "ToolTipCloser.cs");

    /// <summary>Извлекает тело метода по имени (открывающая скобка → парная закрывающая).</summary>
    private static string ExtractMethodBody(string source, string signature)
    {
        var signatureIndex = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(signatureIndex >= 0, $"Не найден метод: {signature}");

        var openBrace = source.IndexOf('{', signatureIndex);
        Assert.True(openBrace >= 0, $"Не найдено тело метода: {signature}");

        var depth = 0;
        for (var i = openBrace; i < source.Length; i++)
        {
            if (source[i] == '{')
                depth++;
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                    return source.Substring(openBrace, i - openBrace + 1);
            }
        }

        Assert.Fail($"Не удалось выделить тело метода: {signature}");
        return string.Empty;
    }

    [Fact]
    public void CloseToolTipByMouseOrFocus_GuardsParentTraversal()
    {
        var body = ExtractMethodBody(ReadToolTipCloserSource(),
            "private static bool CloseToolTipByMouseOrFocus(bool suppressReopen)");

        var loopIndex = body.IndexOf(
            "for (var node = candidate; node is not null; node = VisualTreeHelper.GetParent(node))",
            StringComparison.Ordinal);
        Assert.True(loopIndex >= 0, "Ожидался обход родителей через VisualTreeHelper.GetParent.");

        var guardIndex = body.IndexOf(VisualGuard, StringComparison.Ordinal);
        Assert.True(guardIndex >= 0,
            "Перед VisualTreeHelper.GetParent нужна проверка node is Visual/Visual3D (issue #191).");

        // Проверка обязана стоять в теле цикла и прерывать обход на не-визуальном узле,
        // то есть до следующей итерации с VisualTreeHelper.GetParent.
        Assert.True(guardIndex > loopIndex,
            "Проверка Visual/Visual3D должна стоять внутри цикла обхода родителей (issue #191).");
        Assert.Contains("break;", body.Substring(guardIndex), StringComparison.Ordinal);
    }

    [Fact]
    public void CloseToolTipsIn_GuardsChildrenTraversal()
    {
        var body = ExtractMethodBody(ReadToolTipCloserSource(),
            "private static bool CloseToolTipsIn(DependencyObject root, bool suppressReopen)");

        var childrenCountIndex = body.IndexOf("VisualTreeHelper.GetChildrenCount(node)", StringComparison.Ordinal);
        Assert.True(childrenCountIndex >= 0, "Ожидался обход детей через VisualTreeHelper.GetChildrenCount.");

        var guardIndex = body.IndexOf(VisualGuard, StringComparison.Ordinal);
        Assert.True(guardIndex >= 0,
            "Перед VisualTreeHelper.GetChildrenCount/GetChild нужна проверка Visual/Visual3D (issue #191).");
        Assert.True(guardIndex < childrenCountIndex,
            "Проверка Visual/Visual3D должна стоять до VisualTreeHelper.GetChildrenCount (issue #191).");

        // Проверка закрывает не-визуальные узлы до раскрытия детей.
        Assert.Contains("continue;", body.Substring(guardIndex), StringComparison.Ordinal);
    }

    [Fact]
    public void ToolTipCloser_HasNoUnguardedVisualTreeTraversal()
    {
        var source = ReadToolTipCloserSource();

        // Небезопасная форма цикла без проверки Visual/Visual3D не должна остаться.
        var unsafeLoop = "for (var node = candidate; node is not null; node = VisualTreeHelper.GetParent(node))";
        Assert.DoesNotContain(
            unsafeLoop + "\n                {\n                    if (TryCloseToolTip(node))",
            source, StringComparison.Ordinal);

        // Все обращения к VisualTreeHelper.GetParent в файле должны сопровождаться guard'ом.
        var guardedGetParent = source.IndexOf("if (node is not Visual", StringComparison.Ordinal);
        Assert.True(guardedGetParent >= 0,
            "В ToolTipCloser.cs должна присутствовать проверка node is not Visual перед обходом дерева.");
        Assert.Contains(VisualGuard, source, StringComparison.Ordinal);
    }
}
