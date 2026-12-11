using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195-X5 (1.0.2.11) / X7a (1.0.2.13): видимая линия скругления в RDP. Радиус
/// ВИДИМОЙ рамки и диаметр региона HWND <b>развязаны</b> единым чистым помощником
/// <see cref="WindowSizeMath.ResolveOwnRoundedGeometry"/>: радиус рамки = радиус политики
/// (НЕ производный от диаметра региона), диаметр региона уменьшен на <b>малый</b> зазор
/// так, что арка региона почти совпадает с аркой рамки (<c>R_региона ≈ R_рамки</c>,
/// инвариант <c>R_региона ≤ R_рамки</c>).
/// <para>
/// Причина X5: GDI-регион <c>CreateRoundRectRgn</c> без антиалиасинга, совпадая с аркой
/// WPF-рамки, мог срезать внешнюю часть AA-штриха — линия невидима. Раньше
/// <c>frameRadius</c> выводился из <c>region.DiameterPixels</c>, поэтому зазор двигал и
/// регион, и рамку вместе (дуги совпадали).
/// </para>
/// <para>
/// Причина X7 (1.0.2.13): большой зазор (5 px) делал радиус региона заметно меньше
/// радиуса рамки; из-за геометрии скруглённого угла (меньший радиус сохраняет больше
/// площади у угла) кромка региона оказывалась СНАРУЖИ дуги рамки — за рамкой выглядывала
/// непрозрачная подложка окна. Зазор снижен до <c>1</c>: регион не выступает за рамку,
/// а утолщённая рамка (X7b) перекрывает остаточную субпиксельную полосу.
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
    [InlineData(1.0, 19)]
    [InlineData(1.25, 24)]
    [InlineData(1.5, 29)]
    [InlineData(2.0, 39)]
    public void OwnRoundedGeometry_RegionArcNotOutsideFrame_OnDpiMatrix(double scale, int expectedDiameter)
    {
        // Issue #195-X7a (1.0.2.13): зазор региона снижен (0..1) — арка региона почти
        // совпадает с аркой видимой рамки (R_региона ≈ R_рамки). Инвариант: кромка региона
        // НЕ выходит за дугу рамки (R_региона ≤ R_рамки), поэтому за рамкой не остаётся
        // полосы непрозрачного фона окна (X7). Жёсткая GDI-кромка не «резче» рамки — AA-штрих
        // не срезается (X5 не возвращается), а остаток перекрывает утолщённая рамка (X7b).
        const int inset = 1;
        var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius,
            WindowSizeMath.DefaultContentCornerRadius,
            frameOptOut: false, dpiScale: scale, regionInsetPixels: inset);

        Assert.True(geometry.RegionApply);
        Assert.Equal(expectedDiameter, geometry.RegionDiameterPixels);
        // Радиус рамки = радиус политики (НЕ производный от региона).
        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, geometry.FrameRadiusDip, precision: 6);

        // Инвариант X7a: кромка региона не снаружи арки рамки (R_региона ≤ R_рамки).
        double regionRadiusDip = geometry.RegionDiameterPixels / 2.0 / scale;
        Assert.True(regionRadiusDip <= geometry.FrameRadiusDip + 1e-9,
            $"R_региона={regionRadiusDip} должен быть ≤ R_рамки={geometry.FrameRadiusDip} (scale={scale})");

        // Арка региона ≈ арка рамки: зазор ≤ 1 физического пикселя.
        double gapPixels = geometry.FrameRadiusDip * scale - geometry.RegionDiameterPixels / 2.0;
        Assert.InRange(gapPixels, 0.0, 1.0);

        // Диаметр не больше базового ceil(radius·scale·2) и не ниже 2.
        int baseDiameter = (int)Math.Ceiling(WindowSizeMath.DefaultContentCornerRadius * scale * 2);
        Assert.True(geometry.RegionDiameterPixels <= baseDiameter);
        Assert.True(geometry.RegionDiameterPixels >= 2);
    }

    [Fact]
    public void OwnRoundedGeometry_RdpWin11_SystemRadius8_RegionNearFrameArc()
    {
        // RDP + Win11 + композиция: радиус политики — системный (8). Регион почти совпадает
        // с аркой рамки (R_региона = 7.5 ≤ 8, зазор 0.5px) — полосы фона за рамкой нет (X7).
        var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 8,
            frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 1);

        Assert.True(geometry.RegionApply);
        Assert.Equal(8, geometry.FrameRadiusDip, precision: 6);
        Assert.Equal(15, geometry.RegionDiameterPixels); // ceil(8·1·2) − 1 = 15
        Assert.True(geometry.RegionDiameterPixels / 2.0 / 1.0 <= geometry.FrameRadiusDip);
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
            frameOptOut: true, dpiScale: 1.0, regionInsetPixels: 1);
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
                policy, 10, frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 1);
            Assert.False(straight.RegionApply);
            Assert.Equal(0, straight.RegionDiameterPixels);
        }

        var zeroRadius = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 0,
            frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 1);
        Assert.False(zeroRadius.RegionApply);
        Assert.Equal(0, zeroRadius.RegionDiameterPixels);
    }

    [Fact]
    public void OwnRoundedGeometry_InvalidDpi_FallsBackTo100Percent()
    {
        var nan = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 10,
            frameOptOut: false, dpiScale: double.NaN, regionInsetPixels: 1);
        Assert.True(nan.RegionApply);
        Assert.Equal(19, nan.RegionDiameterPixels);

        var zero = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius, 10,
            frameOptOut: false, dpiScale: 0, regionInsetPixels: 1);
        Assert.True(zero.RegionApply);
        Assert.Equal(19, zero.RegionDiameterPixels);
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

        // Тот же расчёт с боевым зазором X7a (1 px): результаты помощников совпадают.
        var withInset = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
            FrameOptOut: false, DpiScale: 1.0, InsetPixels: 1));
        var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
            WindowSizeMath.FrameCornerPolicy.ContentRadius,
            WindowSizeMath.DefaultContentCornerRadius,
            frameOptOut: false, dpiScale: 1.0, regionInsetPixels: 1);
        Assert.Equal(geometry.RegionDiameterPixels, withInset.DiameterPixels);
        Assert.Equal(19, withInset.DiameterPixels);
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
        // Issue #195-X7a (1.0.2.13): зазор региона (RegionArcInsetPixels) снижен до 1 и
        // подключён к единому помощнику — регион почти совпадает с аркой видимой рамки.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("regionInsetPixels:RegionArcInsetPixels", code, StringComparison.Ordinal);
        Assert.Contains("privateconstintRegionArcInsetPixels=1;", code, StringComparison.Ordinal);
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
