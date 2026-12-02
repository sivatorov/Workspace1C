using System;
using System.IO;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #194.1: «Лишняя рамка фокуса на кнопках заголовка». Кнопки управления
/// окном (свернуть/развернуть/закрыть) раньше могли получать клавиатурный фокус
/// (Tab/Alt+Tab), и на них загоралось акцентное кольцо — заголовок выглядел
/// «обведённым». Исправление: кнопки окна выводятся из цепочки фокуса.
/// <para>
/// WPF — <c>Focusable=False</c> + <c>IsTabStop=False</c> в стиле
/// <c>WindowControlButton</c>. Avalonia — <c>Focusable=false</c> +
/// <c>FocusAdorner=null</c> в конструкторах кнопок главного окна и диалогов.
/// Тесты — source-guard'ы: они ловят удаление этих настроек.
/// </para>
/// </summary>
public sealed class Issue194WindowControlFocusTests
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

    // ===================== WPF =====================

    [Fact]
    public void Wpf_WindowControlButton_IsNotFocusable()
    {
        var app = ReadProjectFile("Workspace1C", "App.xaml");

        Assert.Contains("x:Key=\"WindowControlButton\"", app, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"Focusable\" Value=\"False\"/>", app,
            StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"IsTabStop\" Value=\"False\"/>", app,
            StringComparison.Ordinal);
    }

    // ===================== Avalonia =====================

    [Fact]
    public void Avalonia_MainWindowControlButton_IsNotFocusable()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Controls.cs");

        Assert.Contains("private sealed class WindowControlButton", code, StringComparison.Ordinal);
        Assert.Contains("Focusable = false;", code, StringComparison.Ordinal);
        Assert.Contains("FocusAdorner = null;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_DialogWindowControlButton_IsNotFocusable()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        Assert.Contains("private sealed class DialogWindowControlButton", code, StringComparison.Ordinal);
        Assert.Contains("Focusable = false;", code, StringComparison.Ordinal);
        Assert.Contains("FocusAdorner = null;", code, StringComparison.Ordinal);
    }
}
