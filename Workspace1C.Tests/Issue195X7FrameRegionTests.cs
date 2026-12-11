using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195 «Края окна 2», цикл 1.0.2.13 (X7): стражи устранения «цвета за границей»
/// в режиме собственного скругления (<c>OwnRounded</c>: RDP/Windows 10/композиция off).
/// <para>
/// X7a: жёсткий GDI-регион <c>SetWindowRgn</c> задаёт форму окна. При большом зазоре
/// (<c>RegionArcInsetPixels = 5</c>) радиус региона был заметно меньше радиуса видимой
/// рамки; из-за геометрии скруглённого угла (меньший радиус сохраняет БОЛЬШЕ площади у
/// угла) кромка региона оказывалась СНАРУЖИ дуги рамки — в верхних углах за рамкой
/// выглядывала непрозрачная подложка окна. Зазор снижен до <c>1</c>: арка региона почти
/// совпадает с аркой рамки (<c>R_региона ≤ R_рамки</c>).
/// </para>
/// <para>
/// X7b: рамка режима <c>OwnRounded</c> утолщена (<see cref="WindowFramePolicy.OwnRoundedFrameThicknessDip"/>),
/// чтобы сплошная линия перекрыла кромку региона и не было эрозии AA-штриха (риск X5).
/// </para>
/// <para>
/// X6 сохранён: клип охватывающего непрозрачного слоя — все четыре угла
/// (<see cref="WindowContentRoundingPolicy.WindowRoundingLayer.Outermost"/>).
/// </para>
/// </summary>
public sealed class Issue195X7FrameRegionTests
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

    private static WindowFrameInputs Inputs(
        bool? authority,
        bool compositionEnabled = true,
        bool osRoundsWindows = true,
        bool dwmStateKnown = false,
        bool dwmRounded = false,
        bool remoteSession = false) =>
        new(compositionEnabled, osRoundsWindows, dwmStateKnown, dwmRounded,
            false, remoteSession, 1.0, authority);

    // ===================== X7b: утолщение рамки OwnRounded =====================

    [Fact]
    public void OwnRoundedFrame_IsThickerThanDefault()
    {
        // WPF передаёт AuthorityDwmDrawsEdge=false для OwnRounded (регион-режим):
        // рамка утолщена (X7b) — сплошная линия перекрывает кромку региона.
        var visual = WindowFramePolicy.Resolve(Inputs(authority: false));

        Assert.True(visual.StrengthenContrast);
        Assert.Equal(WindowFramePolicy.OwnRoundedFrameThicknessDip, visual.ThicknessDip);
        Assert.True(visual.ThicknessDip > WindowFramePolicy.FrameThicknessDip);
        Assert.Equal(2.0, WindowFramePolicy.OwnRoundedFrameThicknessDip, precision: 6);
    }

    [Fact]
    public void DwmRoundedFrame_KeepsDefaultThickness()
    {
        // В DwmRounded (системное ребро/тень рисует DWM) толщина прежняя — поведение
        // Windows 11 не меняется.
        var visual = WindowFramePolicy.Resolve(Inputs(authority: true));

        Assert.False(visual.StrengthenContrast);
        Assert.Equal(WindowFramePolicy.FrameThicknessDip, visual.ThicknessDip);
    }

    [Fact]
    public void SquareFrame_KeepsDefaultThickness()
    {
        // Square (авторитет не задан, DWM ребра нет) — прежнее поведение: 1 DIP.
        var visual = WindowFramePolicy.Resolve(Inputs(
            authority: null, compositionEnabled: false, osRoundsWindows: false));

        Assert.True(visual.StrengthenContrast);
        Assert.Equal(WindowFramePolicy.FrameThicknessDip, visual.ThicknessDip);
    }

    [Fact]
    public void MaximizedOwnRounded_DisablesFrame()
    {
        // В развёрнутом окне рамка выключена (issue #194.2) независимо от авторитета.
        var visual = WindowFramePolicy.Resolve(new WindowFrameInputs(
            CompositionEnabled: true, OsRoundsWindows: false, DwmStateKnown: false,
            DwmRounded: false, Maximized: true, RemoteSession: false, DpiScale: 1.0,
            AuthorityDwmDrawsEdge: false));

        Assert.Equal(0, visual.ThicknessDip);
    }

    // ===================== X7a: арка региона не снаружи арки рамки =====================

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void RegionArc_NotOutsideFrameArc_OnDpiMatrix(double scale)
    {
        // Issue #195-X7a: при сниженном зазоре (1 px) кромка региона не выходит за дугу
        // видимой рамки (R_региона ≤ R_рамки), зазор ≤ 1 физического пикселя. Радиус
        // рамки = радиус политики (развязка X5 сохранена).
        const int inset = 1;
        var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius,
            WindowSizeMath.DefaultContentCornerRadius,
            frameOptOut: false, dpiScale: scale, regionInsetPixels: inset);

        Assert.True(geometry.RegionApply);
        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, geometry.FrameRadiusDip, precision: 6);

        double regionRadiusDip = geometry.RegionDiameterPixels / 2.0 / scale;
        Assert.True(regionRadiusDip <= geometry.FrameRadiusDip + 1e-9,
            $"R_региона={regionRadiusDip} должен быть ≤ R_рамки={geometry.FrameRadiusDip} (scale={scale})");

        double gapPixels = geometry.FrameRadiusDip * scale - geometry.RegionDiameterPixels / 2.0;
        Assert.InRange(gapPixels, 0.0, 1.0);
        Assert.True(geometry.RegionDiameterPixels >= 2);
    }

    [Fact]
    public void RegionArc_RadiusNeverBelowTwo()
    {
        // Малый зазор не «обнуляет» скругление: диаметр не падает ниже 2 пикселей.
        var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 1.0,
            frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 1);

        Assert.True(geometry.RegionApply);
        Assert.Equal(2, geometry.RegionDiameterPixels);
    }

    // ===================== X6 сохранён: клип Outermost → все четыре угла =====================

    [Fact]
    public void OutermostClip_StillAllFourCorners()
    {
        // Issue #195-X6 не сломан: клип охватывающего слоя — контур рамки (все углы).
        var corners = WindowContentRoundingPolicy.ResolveLayerClipCorners(
            WindowContentRoundingPolicy.WindowRoundingLayer.Outermost,
            WindowSizeMath.DefaultContentCornerRadius, maximized: false);

        Assert.Equal(WindowContentRoundingPolicy.RoundedCorners.All, corners);
    }

    // ===================== Source-guard боевого пути =====================

    [Fact]
    public void SourceGuard_RegionInset_ReducedToOne()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("regionInsetPixels:RegionArcInsetPixels", code, StringComparison.Ordinal);
        Assert.Contains("privateconstintRegionArcInsetPixels=1;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_FrameThickness_ComesFromPolicy()
    {
        // Рамка применяется значением политики (а не локальной константой): в OwnRounded
        // политика вернёт утолщённое значение (X7b).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("frame.BorderThickness=newThickness(visual.ThicknessDip);", code,
            StringComparison.Ordinal);
        Assert.Contains("WindowFramePolicy.Resolve(inputs)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_Policy_DeclaresThickOwnRoundedConstant()
    {
        var policy = ReadProjectFile("Workspace1C", "Services", "WindowFramePolicy.cs");
        var code = Squash(policy);

        Assert.Contains("publicconstdoubleOwnRoundedFrameThicknessDip=2.0;", code,
            StringComparison.Ordinal);
        // Толщина OwnRounded выбирается по явному авторитету формы.
        Assert.Contains("inputs.AuthorityDwmDrawsEdge==false", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_FrameRadius_FromPolicy_RegionIsShapeAuthority()
    {
        // Развязка X5 сохранена: радиус ВИДИМОЙ рамки = радиус политики (FrameRadiusDip),
        // регион — авторитет формы (SetWindowRgn), клип охватывающего слоя — Outermost.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("doubleframeRadius=geometry.FrameRadiusDip;", code, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerCornerRadius(window,mode,frameRadius);", code, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowRegion(window,hwnd,region)", code, StringComparison.Ordinal);
        Assert.Contains("WindowRoundingLayer.Outermost", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_OutermostClip_GuardedByPolicy()
    {
        // Предикат включения/снятия клипа сохранён и берётся из единой политики.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(", code,
            StringComparison.Ordinal);
        Assert.Contains("ApplyOutermostOpaqueLayerClip(window,contentRoot)", code, StringComparison.Ordinal);
    }
}
