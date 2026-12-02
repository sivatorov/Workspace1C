using System;
using System.IO;
using Workspace1C;
using Workspace1C.Models;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #193: «Разный цвет фона у главного и дочерних окон (в тёмной теме)».
/// У главного окна видимый фон — <c>CardBackgroundColor #1E293B</c>, у диалогов был
/// <c>#252C3D</c>. Причина: полупрозрачная «стеклянная» подложка диалогов —
/// <c>ContentBackgroundColor #0F172A</c> с альфой <c>0xE8</c>; поверх белого рабочего
/// стола это даёт ровно <c>#252C3D</c>.
/// <para>
/// Исправление: единая непрозрачная кисть <see cref="ChildWindowSurfacePolicy.BrushKey"/>
/// (тёмная тема — <c>CardBackgroundColor</c>, светлая — <c>ContentBackgroundColor</c>),
/// создаваемая ThemeManager обеих платформ. Тесты проверяют политику, воспроизводят
/// исходный цвет и сторожат использование кисти в WPF/Avalonia.
/// </para>
/// </summary>
public sealed class Issue193ChildWindowSurfaceTests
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
    public void Policy_DarkTheme_MatchesMainWindowSurface()
    {
        // В тёмной теме поверхность диалога равна видимому фону главного окна.
        var scheme = ColorScheme.CreateDark();

        Assert.Equal("CardBackgroundColor", ChildWindowSurfacePolicy.ResolvePaletteKey(dark: true));
        Assert.Equal("#1E293B", scheme.PaletteValue(true, "CardBackgroundColor"));
        Assert.Equal("#1E293B", ChildWindowSurfacePolicy.ResolveHex(scheme, dark: true));
    }

    [Fact]
    public void Policy_LightTheme_KeepsContentBackground()
    {
        // Светлая тема не меняет текущий вид диалогов: страница — фон содержимого,
        // карточки #FFFFFF остаются контрастными.
        var scheme = ColorScheme.CreateLight();

        Assert.Equal("ContentBackgroundColor", ChildWindowSurfacePolicy.ResolvePaletteKey(dark: false));
        Assert.Equal(
            scheme.PaletteValue(false, "ContentBackgroundColor"),
            ChildWindowSurfacePolicy.ResolveHex(scheme, dark: false));
    }

    [Fact]
    public void Policy_SurfaceIsOpaque()
    {
        // Полупрозрачность запрещена: именно она давала зависимость от рабочего стола.
        Assert.Equal(255, ChildWindowSurfacePolicy.Alpha);
    }

    [Fact]
    public void Policy_MissingPalette_FallsBackToBuiltInColors()
    {
        // Повреждённая/пустая пользовательская схема не должна оставить окно без фона.
        Assert.Equal("#1E293B", ChildWindowSurfacePolicy.ResolveHex(null, dark: true));
        Assert.Equal("#F1F5F9", ChildWindowSurfacePolicy.ResolveHex(null, dark: false));
    }

    [Fact]
    public void Blend_ContentBackgroundOverWhite_ReproducesIssueColor()
    {
        // Документирует root cause: #0F172A с альфой 0xE8 (232/255) поверх белого
        // рабочего стола = ровно #252C3D из скриншота issue.
        var blend = ColorScheme.BlendHex("#0F172A", "#FFFFFF", 232.0 / 255.0);

        Assert.Equal("#252C3D", blend);
    }

    // ===================== WPF =====================

    [Fact]
    public void Wpf_UsesChildWindowSurface()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var manager = ReadProjectFile("Workspace1C", "Themes", "ThemeManager.cs");

        // Подложка диалога и фон до показа — из единой непрозрачной кисти.
        Assert.Contains("ChildWindowSurfacePolicy.BrushKey", helper, StringComparison.Ordinal);
        Assert.Contains("ChildWindowSurfacePolicy.Alpha", helper, StringComparison.Ordinal);

        // Кисть создаётся ThemeManager при каждой схеме — DynamicResource обновляется сам.
        Assert.Contains("ChildWindowSurfacePolicy.BrushKey", manager, StringComparison.Ordinal);
        Assert.Contains("ChildWindowSurfacePolicy.ResolveHex(scheme, dark)", manager,
            StringComparison.Ordinal);
    }

    // ===================== Avalonia =====================

    [Fact]
    public void Avalonia_UsesChildWindowSurface()
    {
        var modal = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");
        var manager = ReadProjectFile("Workspace1C", "Themes", "ThemeManager.Avalonia.cs");

        Assert.Contains("ChildWindowSurfacePolicy.BrushKey", modal, StringComparison.Ordinal);
        Assert.Contains("ChildWindowSurfacePolicy.Alpha", modal, StringComparison.Ordinal);
        // Прежняя полупрозрачная константа диалога удалена — иначе #252C3D вернётся.
        Assert.DoesNotContain("GlassBackgroundAlpha", modal, StringComparison.Ordinal);

        Assert.Contains("ChildWindowSurfacePolicy.BrushKey", manager, StringComparison.Ordinal);
        Assert.Contains("ChildWindowSurfacePolicy.ResolveHex(scheme, dark)", manager,
            StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindow_KeepsItsOwnOpaquePanels()
    {
        // Главное окно не переводим: его видимый фон — непрозрачные панели CardBackground.
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        Assert.Contains("Background=\"{DynamicResource CardBackgroundBrush}\"", main,
            StringComparison.Ordinal);
    }
}
