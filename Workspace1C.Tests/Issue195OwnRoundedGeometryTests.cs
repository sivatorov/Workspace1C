using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195-X5 (цикл 1.0.2.11): видимая линия скругления в RDP. Радиус ВИДИМОЙ рамки
/// и диаметр региона HWND <b>развязаны</b> единым чистым помощником
/// <see cref="WindowSizeMath.ResolveOwnRoundedGeometry"/>: радиус рамки = радиус политики
/// (НЕ производный от диаметра региона), диаметр региона уменьшен на зазор так, что
/// регион лежит <b>строго внутри</b> AA-дуги рамки (<c>R_региона < R_рамки</c>).
/// <para>
/// Причина X5: GDI-регион <c>CreateRoundRectRgn</c> без антиалиасинга, совпадая с аркой
/// WPF-рамки, срезал внешнюю половину 1-DIP AA-штриха — линия невидима. Раньше
/// <c>frameRadius</c> выводился из <c>region.DiameterPixels</c>, поэтому зазор двигал и
/// регион, и рамку вместе (дуги совпадали). Теперь рамка следует политике, а регион
/// вписан внутрь дуги с запасом.
/// </para>
/// </summary>
public sealed class Issue195OwnRoundedGeometryTests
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

    // ===================== Юнит: развязка радиуса рамки и диаметра региона =====================

    [Theory]
    [InlineData(1.0, 15)]
    [InlineData(1.25, 20)]
    [InlineData(1.5, 25)]
    [InlineData(2.0, 35)]
    public void OwnRoundedGeometry_RegionStrictlyInsideFrameArc_OnDpiMatrix(double scale, int expectedDiameter)
    {
        // Матрица DPI: регион строго внутри дуги рамки (R_региона < R_рамки), зазор
        // в физических пикселях ≥ 2.4 (ориентир §2.3 дизайна) — AA-штрих рамки целиком
        // лежит внутри региона и не срезается жёстким GDI-клипом.
        const int inset = 5;
        var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius,
            WindowSizeMath.DefaultContentCornerRadius,
            frameOptOut: false, dpiScale: scale, regionInsetPixels: inset);

        Assert.True(geometry.RegionApply);
        Assert.Equal(expectedDiameter, geometry.RegionDiameterPixels);
        // Радиус рамки = радиус политики (НЕ производный от региона).
        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, geometry.FrameRadiusDip, precision: 6);

        // R_региона (DIP) строго меньше R_рамки (DIP).
        double regionRadiusDip = geometry.RegionDiameterPixels / 2.0 / scale;
        Assert.True(regionRadiusDip < geometry.FrameRadiusDip,
            $"R_региона={regionRadiusDip} должен быть < R_рамки={geometry.FrameRadiusDip} (scale={scale})");

        // Зазор в физических пикселях ≈ inset/2 ≥ 2.4 px.
        double gapPixels = geometry.FrameRadiusDip * scale - geometry.RegionDiameterPixels / 2.0;
        Assert.True(gapPixels >= 2.4,
            $"Зазор R_рамки−R_региона={gapPixels}px должен быть ≥ 2.4px (scale={scale})");
        // Запас (пиксели) ≈ 0.4142·зазора — больше нуля (рамка видна).
        Assert.True(0.4142 * gapPixels > 0);
    }

    [Fact]
    public void OwnRoundedGeometry_RdpWin11_SystemRadius8_RegionInside()
    {
        // RDP + Win11 + композиция: радиус политики — системный (8). Регион вписан
        // внутрь дуги (R_региона = 5.5 < 8), зазор 2.5px.
        var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 8,
            frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 5);

        Assert.True(geometry.RegionApply);
        Assert.Equal(8, geometry.FrameRadiusDip, precision: 6);
        Assert.Equal(11, geometry.RegionDiameterPixels); // ceil(8·1·2) − 5 = 11
        Assert.True(geometry.RegionDiameterPixels / 2.0 / 1.0 < geometry.FrameRadiusDip);
    }

    [Fact]
    public void OwnRoundedGeometry_RegionDiameterNeverBelowTwo()
    {
        // Инсет не «обнуляет» скругление: диаметр не падает ниже 2 физических пикселей.
        var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 1.0,
            frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 100);

        Assert.True(geometry.RegionApply);
        Assert.Equal(2, geometry.RegionDiameterPixels);
    }

    [Fact]
    public void OwnRoundedGeometry_NoRegion_OptOut_StraightCorners_ZeroRadius()
    {
        // Отказ от рамки (opt-out), прямые углы (не ContentRadius) и нулевой радиус —
        // регион не применяется; диаметр 0.
        var optOut = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 10,
            frameOptOut: true, dpiScale: 1.0, regionInsetPixels: 5);
        Assert.False(optOut.RegionApply);
        Assert.Equal(0, optOut.RegionDiameterPixels);

        foreach (var policy in new[]
                 {
                     WindowSizeMath.FrameCornerPolicy.DwmRounded,
                     WindowSizeMath.FrameCornerPolicy.Maximized,
                     WindowSizeMath.FrameCornerPolicy.DwmDoNotRound,
                     WindowSizeMath.FrameCornerPolicy.CompositionOff
                 })
        {
            var straight = WindowSizeMath.ResolveOwnRoundedGeometry(
                policy, 10, frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 5);
            Assert.False(straight.RegionApply);
            Assert.Equal(0, straight.RegionDiameterPixels);
        }

        var zeroRadius = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 0,
            frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 5);
        Assert.False(zeroRadius.RegionApply);
        Assert.Equal(0, zeroRadius.RegionDiameterPixels);
    }

    [Fact]
    public void OwnRoundedGeometry_InvalidDpi_FallsBackTo100Percent()
    {
        var nan = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 10,
            frameOptOut: false, dpiScale: double.NaN, regionInsetPixels: 5);
        Assert.True(nan.RegionApply);
        Assert.Equal(15, nan.RegionDiameterPixels);

        var zero = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 10,
            frameOptOut: false, dpiScale: 0, regionInsetPixels: 5);
        Assert.True(zero.RegionApply);
        Assert.Equal(15, zero.RegionDiameterPixels);
    }

    [Fact]
    public void ResolveWindowRegion_DelegatesToOwnRoundedGeometry_KeepsBehaviour()
    {
        // Совместимость: ResolveWindowRegion — производная единого помощника.
        // Значение по умолчанию (InsetPixels = 0) не меняет прежний результат.
        var noInset = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
            FrameOptOut: false, DpiScale: 1.0));
        Assert.True(noInset.Apply);
        Assert.Equal(20, noInset.DiameterPixels);

        var withInset = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
            FrameOptOut: false, DpiScale: 1.0, InsetPixels: 5));
        var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius,
            WindowSizeMath.DefaultContentCornerRadius,
            frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 5);
        Assert.Equal(geometry.RegionDiameterPixels, withInset.DiameterPixels);
    }

    // ===================== Source-guard: боевой путь =====================

    [Fact]
    public void SourceGuard_BattlePath_NoFrameRadiusFromRegionDiameter()
    {
        // Issue #195-X5: боевой путь БОЛЬШЕ НЕ выводит радиус рамки из диаметра региона
        // (устраняемая связка). Рамка берётся из политики, регион — из помощника.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.DoesNotContain(
            "region.DiameterPixels/2.0/Math.Max(0.0001,GetWindowDpiScale(window).X)",
            code, StringComparison.Ordinal);
        Assert.DoesNotContain("region.DiameterPixels/2.0/", code, StringComparison.Ordinal);
        // Единый помощник используется, радиус рамки = FrameRadiusDip.
        Assert.Contains("ResolveOwnRoundedGeometry(", code, StringComparison.Ordinal);
        Assert.Contains("doubleframeRadius=geometry.FrameRadiusDip;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_RegionRemainsShapeAuthority()
    {
        // Регион остаётся авторитетом ФОРМЫ окна (SetWindowRgn/CreateRoundRectRgn),
        // строится из геометрии помощника (RegionApply + RegionDiameterPixels).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains(
            "newWindowSizeMath.WindowRegionResult(geometry.RegionApply,geometry.RegionDiameterPixels)",
            code, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowRegion(window,hwnd,region)", code, StringComparison.Ordinal);
        Assert.Contains("SetWindowRgn", code, StringComparison.Ordinal);
        Assert.Contains("CreateRoundRectRgn", code, StringComparison.Ordinal);
        // Регион запоминается для пересчёта по готовому размеру окна.
        Assert.Contains("tracking.LastRegion=region;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_RegionArcInsetWired()
    {
        // Зазор региона (RegionArcInsetPixels) подключён к единому помощнику.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("regionInsetPixels:RegionArcInsetPixels", code, StringComparison.Ordinal);
        Assert.Contains("privateconstintRegionArcInsetPixels=5;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_FrameVisibleInOwnRounded_AndTitleBarStraight()
    {
        // В OwnRounded рамка ВИДИМА (скрыта только в System/DwmRounded); шапка не
        // скругляется в software (bar.CornerRadius = 0 — нет X4).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("?Visibility.Collapsed:Visibility.Visible", code, StringComparison.Ordinal);
        Assert.Contains("bar.CornerRadius=newCornerRadius(0);", code, StringComparison.Ordinal);
        // Единый помощник рамки/шапки для главного и дочерних окон.
        Assert.Contains("ApplyLayerCornerRadius(window,mode,frameRadius);", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_BestEffortDwmRound_Kept()
    {
        // best-effort DWMWCP_ROUND сохранён: политика RequiresDwmCornerRounding и
        // применение DwmCornerRound в боевом пути.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("WindowBackdropModePolicy.RequiresDwmCornerRounding(inputs)", code, StringComparison.Ordinal);
        Assert.Contains("DwmCornerRound", code, StringComparison.Ordinal);
        Assert.Contains("DwmCornerDoNotRound", code, StringComparison.Ordinal);
        // Политика доступна и подтверждает сглаживание в RDP/Win11.
        Assert.True(WindowBackdropModePolicy.RequiresDwmCornerRounding(new WindowBackdropModePolicy.Inputs(
            CompositionEnabled: true, RemoteSession: true, OsRoundsWindows: true,
            Maximized: false, SystemFrame: false, FrameOptOut: false, DwmDoNotRound: false,
            HasOwnChrome: true, WindowShown: true)));
    }
}
