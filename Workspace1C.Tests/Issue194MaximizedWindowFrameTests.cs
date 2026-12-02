using System;
using System.IO;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #194.2: «Белая рамка по краям окна в развёрнутом виде». Раньше
/// <see cref="WindowFramePolicy.Resolve"/> даже в <c>Maximized</c> возвращал рамку
/// толщиной 1 DIP (и мог усиливать контраст), из-за чего по краям максимального
/// окна оставалась светлая линия, не совпадающая с ребром DWM.
/// <para>
/// Исправление: в развёрнутом окне локальная рамка полностью отключается
/// (толщина 0, без усиления контраста, без линии тени и привязки к пикселям) —
/// отрисовку краёв берёт на себя ОС. Тесты фиксируют это поведение для всех
/// комбинаций входов и сторожат, что окно использует решение политики.
/// </para>
/// </summary>
public sealed class Issue194MaximizedWindowFrameTests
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

    private static WindowFrameInputs Inputs(
        bool compositionEnabled = true,
        bool osRoundsWindows = true,
        bool dwmStateKnown = false,
        bool dwmRounded = false,
        bool maximized = false,
        bool remoteSession = false,
        double dpiScale = 1.0) =>
        new(compositionEnabled, osRoundsWindows, dwmStateKnown, dwmRounded,
            maximized, remoteSession, dpiScale);

    // ===================== Политика =====================

    [Theory]
    [InlineData(true, true, true, true, false)]   // Win11 + DWM rounded
    [InlineData(false, false, false, false, false)] // композиция выключена
    [InlineData(true, true, true, false, false)]  // DWM просит не скруглять
    [InlineData(true, true, true, true, true)]    // удалённый сеанс
    public void Resolve_Maximized_DisablesLocalFrame(
        bool composition, bool osRounds, bool dwmKnown, bool dwmRounded, bool remote)
    {
        var visual = WindowFramePolicy.Resolve(Inputs(
            compositionEnabled: composition,
            osRoundsWindows: osRounds,
            dwmStateKnown: dwmKnown,
            dwmRounded: dwmRounded,
            maximized: true,
            remoteSession: remote));

        Assert.Equal(0, visual.ThicknessDip);
        Assert.False(visual.StrengthenContrast);
        Assert.False(visual.AddOuterShadowLine);
        Assert.False(visual.SnapToPixels);
    }

    [Fact]
    public void Resolve_NormalWindow_KeepsLocalFrame()
    {
        // В обычном (не развёрнутом) окне рамка остаётся — регрессии #126/#170 нет.
        var win11 = WindowFramePolicy.Resolve(Inputs(
            compositionEnabled: true, osRoundsWindows: true,
            dwmStateKnown: true, dwmRounded: true, maximized: false));

        Assert.Equal(WindowFramePolicy.FrameThicknessDip, win11.ThicknessDip);

        var fallback = WindowFramePolicy.Resolve(Inputs(
            compositionEnabled: false, osRoundsWindows: false, maximized: false));

        Assert.Equal(WindowFramePolicy.FrameThicknessDip, fallback.ThicknessDip);
        Assert.True(fallback.StrengthenContrast);
        Assert.True(fallback.AddOuterShadowLine);
    }

    // ===================== Гварды исходников =====================

    [Fact]
    public void Policy_DocumentsMaximizedZeroFrame()
    {
        var code = ReadProjectFile("Workspace1C", "Services", "WindowFramePolicy.cs");

        // Ранний выход по maximized до вычисления dwmDrawsEdge.
        Assert.Contains("if (inputs.Maximized)", code, StringComparison.Ordinal);
        Assert.Contains("ThicknessDip: 0", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Windows_UsesResolvedFrameThickness()
    {
        // WPF и Avalonia применяют решение политики, а не локальную константу.
        var wpfHelper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var avaloniaMain = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var avaloniaModal = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        Assert.Contains("WindowFramePolicy.Resolve", wpfHelper, StringComparison.Ordinal);
        Assert.Contains("ThicknessDip", wpfHelper, StringComparison.Ordinal);
        Assert.Contains("WindowFramePolicy.Resolve", avaloniaMain, StringComparison.Ordinal);
        Assert.Contains("WindowFramePolicy.Resolve", avaloniaModal, StringComparison.Ordinal);
    }
}
