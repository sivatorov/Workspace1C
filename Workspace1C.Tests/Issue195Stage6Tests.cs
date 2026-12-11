using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195 «Края окна 2» (цикл 1.0.2.10, ЭТАП 6): стражи остаточных артефактов
/// <b>X4</b> (скругление/«угол» в нижней части заголовка — только у главного окна) и
/// <b>X5</b> («рваная»/«пропадающая» линия скругления).
/// <para>
/// X4: единственный клип, который вообще может задеть шапку, — клип охватывающего
/// непрозрачного слоя (<c>RootContentHost</c> главного окна / <c>contentHost</c>
/// диалогов). Он скруглял <b>все четыре</b> угла (жёстко <c>RoundedCorners.All</c>), а у
/// главного окна рамка <c>WindowFrameBorder</c> была его <b>ребёнком</b> (внутри клипа).
/// Исправление: охватывающий слой скругляет <b>только внешние (нижние)</b> углы (набор
/// из единой политики <see cref="WindowContentRoundingPolicy.ResolveLayerClipCorners"/>),
/// рамка вынесена <b>сиблингом</b> (как <c>frame</c> у диалогов), главное и дочерние окна
/// используют <b>один</b> помощник <c>ApplyWindowLayerRounding</c>.
/// </para>
/// <para>
/// X5: GDI-регион <c>CreateRoundRectRgn</c> без AA «обрезал больше», чем рисует AA-рамка
/// (совпадая с её аркой). Диаметр региона уменьшается на <c>InsetPixels</c> (1–2 px),
/// чтобы регион «вписался» внутрь дуги рамки; радиус единый; best-effort
/// <c>DWMWCP_ROUND</c> сохранён.
/// </para>
/// </summary>
public sealed class Issue195Stage6Tests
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

    private static string MethodBody(string source, string signature)
    {
        int idx = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(idx >= 0, $"Метод не найден: {signature}");
        int next = source.IndexOf("private static ", idx + 10, StringComparison.Ordinal);
        return next > idx ? source[idx..next] : source[idx..];
    }

    // ===================== X4: клип охватывающего слоя — только нижние углы =====================

    [Fact]
    public void OutermostOpaqueLayer_ClipsExternalBottomCornersOnly()
    {
        // Issue #195-X4: охватывающий непрозрачный слой скругляет ТОЛЬКО внешние
        // (нижние) углы окна; верхние углы окна/шапки даёт авторитет формы (регион/DWM)
        // + видимая рамка — низ заголовка не получает второго арка.
        var corners = WindowContentRoundingPolicy.ResolveLayerClipCorners(
            WindowContentRoundingPolicy.WindowRoundingLayer.Content,
            WindowSizeMath.DefaultContentCornerRadius, maximized: false);

        Assert.Equal(WindowContentRoundingPolicy.RoundedCorners.Bottom, corners);
        Assert.True(corners.HasFlag(WindowContentRoundingPolicy.RoundedCorners.BottomLeft));
        Assert.True(corners.HasFlag(WindowContentRoundingPolicy.RoundedCorners.BottomRight));
        Assert.False(corners.HasFlag(WindowContentRoundingPolicy.RoundedCorners.TopLeft));
        Assert.False(corners.HasFlag(WindowContentRoundingPolicy.RoundedCorners.TopRight));
    }

    [Fact]
    public void SourceGuard_OutermostClip_NoHardcodedAllCorners()
    {
        // Боевой путь клипа охватывающего слоя больше НЕ ставит жёстко все четыре угла —
        // набор приходит из единой политики (Content → Bottom).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        string body = MethodBody(helper, "private static void ApplyOutermostOpaqueLayerClip(");

        Assert.DoesNotContain("RoundedCorners.All", body, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowLayerRounding(", body, StringComparison.Ordinal);
        Assert.Contains("WindowRoundingLayer.Content", body, StringComparison.Ordinal);
        // Предикат включения/снятия клипа сохранён.
        Assert.Contains("WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(",
            body, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_SingleHelper_UsesLayerClipCornersPolicy()
    {
        // ЕДИНЫЙ помощник набора углов/клипа: corners из ResolveLayerClipCorners, а
        // CornerRadius и Clip задаются ВМЕСТЕ через ApplyLayerRounding.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        string body = MethodBody(helper, "private static void ApplyWindowLayerRounding(");

        Assert.Contains("ResolveLayerClipCorners(", body, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerRounding(element, radius, corners);", body, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_MainAndDialog_FunnelThroughSingleHelper()
    {
        // Диалог (contentHost) и главное окно (ContentRoot = RootContentHost) идут через
        // ОДИН помощник: ApplyContentHostRounding / AttachOwnContentRounding →
        // ApplyOutermostOpaqueLayerClip → ApplyWindowLayerRounding.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("ApplyOutermostOpaqueLayerClip(window,contentHost)", code, StringComparison.Ordinal);
        Assert.Contains("ApplyOutermostOpaqueLayerClip(window,contentRoot)", code, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowLayerRounding(", code, StringComparison.Ordinal);

        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("AttachOwnContentRounding(this, RootContentHost, ApplyGlassBackground)",
            main, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_FrameNesting_MainMatchesDialog()
    {
        // Главное окно: WindowFrameBorder — СИБЛИНГ клипуемого RootContentHost (вне клипа).
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");
        int hostIdx = xaml.IndexOf("<Border x:Name=\"RootContentHost\">", StringComparison.Ordinal);
        int frameIdx = xaml.IndexOf("x:Name=\"WindowFrameBorder\"", StringComparison.Ordinal);
        Assert.True(hostIdx >= 0, "RootContentHost не найден");
        Assert.True(frameIdx > hostIdx, "WindowFrameBorder не найден после RootContentHost");
        // Между ними есть закрывающий </Border> — значит рамка вынесена из клипуемого слоя.
        Assert.Contains("</Border>", xaml[hostIdx..frameIdx], StringComparison.Ordinal);

        // Диалоги: frame — сиблинг contentHost вне клипа (добавляется в root ПОСЛЕ него).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        int contentAdd = helper.IndexOf("root.Children.Add(contentHost);", StringComparison.Ordinal);
        int frameAdd = helper.IndexOf("root.Children.Add(frame);", StringComparison.Ordinal);
        Assert.True(contentAdd >= 0, "root.Children.Add(contentHost) не найден");
        Assert.True(frameAdd > contentAdd,
            "frame диалога должен добавляться в root ПОСЛЕ contentHost (сиблинг вне клипа)");
    }

    [Fact]
    public void SourceGuard_HeaderBottom_StraightByConstruction()
    {
        // Низ заголовка прямой: полоса не скругляется в software.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("bar.CornerRadius = new CornerRadius(0);", helper, StringComparison.Ordinal);
    }

    // ===================== X5: регион не обрезает больше арки рамки =====================

    [Theory]
    [InlineData(1.0, 20, 18)]
    [InlineData(1.25, 25, 23)]
    [InlineData(1.5, 30, 28)]
    [InlineData(2.0, 40, 38)]
    public void RegionInset_ReducesDiameter_NotBiggerThanFrameArc(double scale, int baseDiameter, int expected)
    {
        // Issue #195-X5: диаметр региона уменьшается на InsetPixels и НЕ больше базового
        // ceil(radius × scale × 2) — регион «вписан» внутрь арки AA-рамки.
        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
            FrameOptOut: false,
            DpiScale: scale,
            InsetPixels: 2));

        Assert.True(region.Apply);
        Assert.Equal(expected, region.DiameterPixels);
        Assert.True(region.DiameterPixels <= baseDiameter);
    }

    [Fact]
    public void RegionInset_NeverBelowTwo()
    {
        // Инсет не «обнуляет» скругление: диаметр не падает ниже 2 физических пикселей.
        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: 1.0,
            FrameOptOut: false,
            DpiScale: 1.0,
            InsetPixels: 100));

        Assert.True(region.Apply);
        Assert.Equal(2, region.DiameterPixels);
    }

    [Fact]
    public void Region_DefaultInsetZero_KeepsBaseDiameter()
    {
        // Значение по умолчанию (InsetPixels=0) не меняет прежний результат.
        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
            FrameOptOut: false,
            DpiScale: 1.0));

        Assert.True(region.Apply);
        Assert.Equal(20, region.DiameterPixels);
    }

    [Fact]
    public void SourceGuard_FrameFollowsRegionArc_AndRegionInsetWired()
    {
        // Issue #195-X5 (цикл 1.0.2.11): рамка и регион РАЗВЯЗАНЫ — боевой путь
        // БОЛЬШЕ НЕ выводит радиус рамки из region.DiameterPixels (старая связка
        // устраняемая: инсет двигал и регион, и рамку вместе). Обе величины приходят
        // из единого чистого помощника ResolveOwnRoundedGeometry: радиус рамки = радиус
        // политики, диаметр региона = base − зазор (R_региона < R_рамки). Регион
        // остаётся авторитетом формы (SetWindowRgn).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        // Старая связка (радиус рамки из диаметра региона) УСТРАНЕНА.
        Assert.DoesNotContain(
            "region.DiameterPixels/2.0/Math.Max(0.0001,GetWindowDpiScale(window).X)",
            code, StringComparison.Ordinal);
        Assert.DoesNotContain("region.DiameterPixels/2.0/", code, StringComparison.Ordinal);
        // Единый помощник используется; радиус ВИДИМОЙ рамки — радиус политики.
        Assert.Contains("ResolveOwnRoundedGeometry(", code, StringComparison.Ordinal);
        Assert.Contains("doubleframeRadius=geometry.FrameRadiusDip;", code, StringComparison.Ordinal);
        // Регион строится из геометрии помощника и остаётся авторитетом формы.
        Assert.Contains(
            "newWindowSizeMath.WindowRegionResult(geometry.RegionApply,geometry.RegionDiameterPixels)",
            code, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowRegion(window,hwnd,region)", code, StringComparison.Ordinal);
        // Зазор региона подключён к помощнику (RegionArcInsetPixels).
        Assert.Contains("regionInsetPixels:RegionArcInsetPixels", code, StringComparison.Ordinal);
        Assert.Contains("privateconstintRegionArcInsetPixels=5;", code, StringComparison.Ordinal);
        // Единый радиус региона/рамки/клипа: ApplyLayerCornerRadius(window, mode, frameRadius).
        Assert.Contains("ApplyLayerCornerRadius(window,mode,frameRadius);", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_BestEffortDwmRound_KeptInRemoteSession()
    {
        // Issue #195-D: в удалённом сеансе на Windows 11 с композицией DWM best-effort
        // сглаживает кромку региона (DWMWCP_ROUND) — политика сохранена.
        Assert.True(WindowBackdropModePolicy.RequiresDwmCornerRounding(new WindowBackdropModePolicy.Inputs(
            CompositionEnabled: true, RemoteSession: true, OsRoundsWindows: true,
            Maximized: false, SystemFrame: false, FrameOptOut: false, DwmDoNotRound: false,
            HasOwnChrome: true, WindowShown: true)));
        // На Windows 10 / композиции off — DWMWCP_DONOTROUND (нет второго арка, X4).
        Assert.False(WindowBackdropModePolicy.RequiresDwmCornerRounding(new WindowBackdropModePolicy.Inputs(
            CompositionEnabled: true, RemoteSession: true, OsRoundsWindows: false,
            Maximized: false, SystemFrame: false, FrameOptOut: false, DwmDoNotRound: false,
            HasOwnChrome: true, WindowShown: true)));
    }

    // ===================== Юнит: наборы углов слоёв и режимы =====================

    [Fact]
    public void LayerClipCorners_HeaderTop_ContentBottom_OutermostAll()
    {
        // Единая точка набора углов клипа: шапка — верх, содержимое — низ, охватывающий
        // контур рамки — все четыре (пока рисуется скругление).
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.Top,
            WindowContentRoundingPolicy.ResolveLayerClipCorners(
                WindowContentRoundingPolicy.WindowRoundingLayer.Header,
                WindowSizeMath.DefaultContentCornerRadius, maximized: false));
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.Bottom,
            WindowContentRoundingPolicy.ResolveLayerClipCorners(
                WindowContentRoundingPolicy.WindowRoundingLayer.Content,
                WindowSizeMath.DefaultContentCornerRadius, maximized: false));
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.All,
            WindowContentRoundingPolicy.ResolveLayerClipCorners(
                WindowContentRoundingPolicy.WindowRoundingLayer.Outermost,
                WindowSizeMath.DefaultContentCornerRadius, maximized: false));
        // Maximized/прямые углы — клип прямоугольный.
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.None,
            WindowContentRoundingPolicy.ResolveLayerClipCorners(
                WindowContentRoundingPolicy.WindowRoundingLayer.Outermost,
                WindowSizeMath.DefaultContentCornerRadius, maximized: true));
    }

    [Fact]
    public void FrameCornerRadius_Modes_UnifiedRadius()
    {
        // Локально Win11 → системный радиус (DwmRounded).
        var dwm = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true, DwmRounded: true, WindowShown: true, Maximized: false,
            CompositionEnabled: true, OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius, SystemRadius: 8));
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.DwmRounded, dwm.Policy);
        Assert.Equal(8, dwm.Radius);

        // RDP + Win11 + композиция → системный радиус (ContentRadius, best-effort AA).
        var rdpWin11 = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true, DwmRounded: false, WindowShown: true, Maximized: false,
            CompositionEnabled: true, OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius, SystemRadius: 8,
            RemoteSession: true));
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, rdpWin11.Policy);
        Assert.Equal(8, rdpWin11.Radius);

        // RDP + Win10 → радиус содержимого (10, ContentRadius).
        var rdpWin10 = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false, DwmRounded: false, WindowShown: true, Maximized: false,
            CompositionEnabled: true, OsRoundsWindows: false,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius, SystemRadius: 8,
            RemoteSession: true));
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, rdpWin10.Policy);
        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, rdpWin10.Radius);
    }

    [Fact]
    public void Region_AppliesOnlyForContentRadiusPolicy()
    {
        // Регион HWND нужен только там, где скругление рисуем сами (ContentRadius).
        foreach (var policy in new[]
                 {
                     WindowSizeMath.FrameCornerPolicy.DwmRounded,
                     WindowSizeMath.FrameCornerPolicy.Maximized,
                     WindowSizeMath.FrameCornerPolicy.DwmDoNotRound,
                     WindowSizeMath.FrameCornerPolicy.CompositionOff
                 })
        {
            Assert.False(WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
                Policy: policy, RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
                FrameOptOut: false, DpiScale: 1.0)).Apply);
        }

        Assert.True(WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
            FrameOptOut: false, DpiScale: 1.0)).Apply);
    }
}
