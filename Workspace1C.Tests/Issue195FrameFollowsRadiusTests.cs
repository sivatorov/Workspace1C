using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195-1 (цикл 1.0.2.5, лечит R2 «рамка на месте скругления отсутствует»):
/// видимая рамка и верхние углы полосы заголовка следуют <b>ФАКТИЧЕСКОМУ</b> радиусу
/// авторитета формы — DWM локально (системный радиус 8) либо регион HWND в RDP/Win10
/// (радиус содержимого 10) — и рисуются <b>ВНУТРИ</b> формы (инсет штриха ~0.5 DIP),
/// поэтому линия не «обрывается» на скруглении. Низ заголовка остаётся прямым (H2).
/// <para>
/// Единый помощник <c>ApplyLayerCornerRadius</c> задаёт <c>CornerRadius</c> рамки и
/// верхних углов шапки одним и тем же радиусом; решение о самом радиусе принимает
/// чистая политика <see cref="WindowSizeMath.ResolveFrameCornerRadius"/>.
/// </para>
/// </summary>
public sealed class Issue195FrameFollowsRadiusTests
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

    private static string Squash(string s) =>
        new string(s.Where(ch => !char.IsWhiteSpace(ch)).ToArray());

    // ===================== Source-гварды: рамка и шапка по радиусу, внутри формы =====================

    [Fact]
    public void FrameAndTitleBar_FollowActiveRadius()
    {
        // Единый помощник задаёт CornerRadius рамки (= активный радиус) и верхние углы
        // шапки тем же радиусом; низ шапки прямой (0,0,radius,radius → radius,radius,0,0).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("frame.CornerRadius=newCornerRadius(radius);", code, StringComparison.Ordinal);
        Assert.Contains("bar.CornerRadius=newCornerRadius(radius,radius,0,0);", code, StringComparison.Ordinal);
        // Низ заголовка прямой: нижние углы шапки НЕ скругляются (H2).
        Assert.DoesNotContain("bar.CornerRadius=newCornerRadius(radius,radius,radius,radius);", code,
            StringComparison.Ordinal);
    }

    [Fact]
    public void FrameStroke_IsInsetInsideShape()
    {
        // Инсет штриха внутрь формы — антиалиасинговый край рамки не обрезается
        // регионом HWND/DWM-скруглением (лечит R2, смягчает R1).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("private const double FrameStrokeInset", helper, StringComparison.Ordinal);
        Assert.Contains("frame.Margin=radius>0?newThickness(FrameStrokeInset):newThickness(0);", code,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ApplyFrameCornerRadius_AppliesLayerRadius()
    {
        // ApplyFrameCornerRadius вызывает ApplyLayerCornerRadius с вычисленным радиусом.
        var helper = Squash(ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs"));
        Assert.Contains("ApplyLayerCornerRadius(window,radius);", helper, StringComparison.Ordinal);
    }

    // ===================== Чистая политика: радиус = авторитету среды =====================

    [Fact]
    public void FrameRadius_MatchesAuthorityPerEnvironment()
    {
        // Локально Win11 + композиция: авторитет формы — DWM, рамка по системному радиусу.
        var dwm = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true, DwmRounded: true, WindowShown: true, Maximized: false,
            CompositionEnabled: true, OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius, SystemRadius: 8));
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.DwmRounded, dwm.Policy);
        Assert.Equal(8, dwm.Radius);

        // RDP: DWM окно не скругляет — авторитет формы регион, радиус содержимого.
        var rdp = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false, DwmRounded: false, WindowShown: true, Maximized: false,
            CompositionEnabled: true, OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius, SystemRadius: 8,
            RemoteSession: true));
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, rdp.Policy);
        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, rdp.Radius);
    }
}
