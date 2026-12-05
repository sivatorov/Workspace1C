using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195 «Края окна 2»: одинаковое скругление главного и дочерних окон (WPF и
/// Avalonia) и отсутствие рисунка за рамкой в четырёх углах.
/// <para>
/// 1.0.1.147 уже ввёл скруглённый клип «стеклянного» корня Avalonia и контейнера
/// содержимого WPF-диалогов. Уточнение 1.0.1.152: главное окно WPF тоже считается
/// окном с собственным скруглённым содержимым (регистрирует корневой контейнер как
/// <c>ContentRoot</c>) и скругляется той же общей константой
/// <see cref="WindowSizeMath.DefaultContentCornerRadius"/>, что и дочерние, — раньше
/// оно оставалось квадратным там, где DWM окно не скругляет. Непрозрачная подложка
/// больше не вылезает за круглую рамку: пока рисуется собственное скругление, фон
/// самого окна прозрачный (подложка темы лежит на обрезанном по скруглению
/// контейнере). В развёрнутом окне углы прямые.
/// </para>
/// </summary>
public sealed class Issue195WindowCornerClipTests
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

    [Fact]
    public void ContentCornerRadius_IsSharedConstant()
    {
        // Единая константа радиуса содержимого окон для WPF и Avalonia.
        Assert.Equal(10, WindowSizeMath.DefaultContentCornerRadius);
    }

    [Theory]
    [InlineData("MainWindow.Avalonia.cs")]
    [InlineData("ModalWindowBase.cs")]
    public void AvaloniaGlass_ClipsToRoundedContour(string file)
    {
        var code = ReadProjectFile("Workspace1C", "Views", file);

        // Радиус содержимого — общая константа.
        Assert.Contains("WindowSizeMath.DefaultContentCornerRadius", code, StringComparison.Ordinal);
        // Явный скруглённый клип вместо прямоугольного ClipToBounds.
        Assert.Contains("RectangleGeometry(new Rect(size), radius, radius)", code, StringComparison.Ordinal);
        Assert.Contains("void UpdateGlassClip()", code, StringComparison.Ordinal);
        // Клип обновляется при изменении размера...
        Assert.Contains("glass.SizeChanged += (_, _) => UpdateGlassClip();", code, StringComparison.Ordinal);
        // ...и при смене состояния окна (в развёрнутом — прямые углы).
        Assert.Contains("var radius = WindowState == WindowState.Maximized ? 0 : GlassCornerRadius;",
            code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfContent_ClipsToRoundedContour()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // WPF-контент диалогов клипуется по скруглённому контуру тем же радиусом.
        Assert.Contains("WindowSizeMath.DefaultContentCornerRadius", helper, StringComparison.Ordinal);
        Assert.Contains("RectangleGeometry", helper, StringComparison.Ordinal);
    }

    // ===================== Единая политика радиуса (issue #195, 1.0.1.152) =====================

    [Fact]
    public void ContentRoundingPolicy_MainAndChild_RoundIdentically()
    {
        // Главное и дочернее окна в одном режиме (собственная шапка, прозрачная
        // подложка, не развёрнуто) скругляются одинаково — общей константой.
        var main = WindowContentRoundingPolicy.ResolveRadius(
            ownChrome: true, systemFrame: false, opaqueMode: false, maximized: false);
        var child = WindowContentRoundingPolicy.ResolveRadius(
            ownChrome: true, systemFrame: false, opaqueMode: false, maximized: false);

        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, main);
        Assert.Equal(main, child);
    }

    [Theory]
    [InlineData(true, false, false, false, 10.0)]   // собственный каркас, прозрачно — скруглено
    [InlineData(true, true, false, false, 0.0)]     // системная рамка — прямые углы
    [InlineData(true, false, true, false, 0.0)]     // непрозрачный режим — прямые углы
    [InlineData(true, false, false, true, 0.0)]     // развёрнуто — прямые углы
    [InlineData(false, false, false, false, 0.0)]   // нет собственного каркаса — прямые углы
    public void ContentRoundingPolicy_ResolveRadius(
        bool ownChrome, bool systemFrame, bool opaqueMode, bool maximized, double expected)
    {
        Assert.Equal(expected, WindowContentRoundingPolicy.ResolveRadius(
            ownChrome, systemFrame, opaqueMode, maximized));
    }

    [Fact]
    public void ContentRoundingPolicy_Maximized_HasNoClip()
    {
        // В развёрнутом окне углы прямые: клип по скруглённому контуру не нужен.
        Assert.False(WindowContentRoundingPolicy.ShouldClipContent(
            WindowSizeMath.DefaultContentCornerRadius, maximized: true));
        Assert.True(WindowContentRoundingPolicy.ShouldClipContent(
            WindowSizeMath.DefaultContentCornerRadius, maximized: false));
        Assert.False(WindowContentRoundingPolicy.ShouldClipContent(0, maximized: false));
    }

    [Fact]
    public void ContentRoundingPolicy_WindowBackgroundTransparentWhenRounded()
    {
        // Пока окно рисует собственное скругление, фон самого окна прозрачный —
        // за круглой рамкой в четырёх углах ничего не рисуется.
        Assert.True(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius));
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(0));
    }

    // ===================== WPF: главное окно == дочерние (issue #195, 1.0.1.152) =====================

    [Fact]
    public void WpfMainWindow_ClipsOwnContentToRoundedContour()
    {
        // Главное окно WPF регистрирует корневой контейнер содержимого как ContentRoot
        // и клипуется по скруглённому контуру тем же механизмом, что и диалоги.
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("WindowChromeHelper.AttachOwnContentRounding(this, RootContentHost)",
            code, StringComparison.Ordinal);

        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");
        Assert.Contains("x:Name=\"RootContentHost\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_RoundsOwnContentRootWithSharedRadius()
    {
        // Окно с собственным каркасом (главное) считается окном с собственным
        // скруглённым содержимым — рамка и содержимое скругляются общей константой.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("ContentRootProperty", code, StringComparison.Ordinal);
        Assert.Contains("public static void AttachOwnContentRounding", code, StringComparison.Ordinal);
        Assert.Contains("if (contentRadius <= 0 && GetContentRoot(window) is not null)",
            code, StringComparison.Ordinal);
        Assert.Contains("ApplyRoundedContentClip(contentRoot, radius)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_NoOpaqueBackingBehindRoundedFrame()
    {
        // Непрозрачная подложка не вылезает за круглую рамку: пока рисуется собственное
        // скругление, фон самого окна прозрачный (единая политика), а подложка темы
        // лежит на контейнере, обрезанном по скруглению.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(",
            code, StringComparison.Ordinal);
        Assert.Contains("desired = Colors.Transparent;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfMainWindow_MovesSurfaceToContentRoot()
    {
        // Подложка темы перенесена на корневой контейнер (клип по скруглению), фон
        // окна прозрачный — в углах за круглой рамкой пусто.
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("RootContentHost.Background = surface;", code, StringComparison.Ordinal);
        Assert.Contains("Background = Brushes.Transparent;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void BothPlatforms_ShareContentCornerRadius()
    {
        // Обе платформы используют одну константу радиуса содержимого: главное и
        // дочерние окна скруглены одинаково (WPF и Avalonia).
        var mainAvalonia = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var modalAvalonia = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");
        Assert.Contains("WindowSizeMath.DefaultContentCornerRadius", mainAvalonia, StringComparison.Ordinal);
        Assert.Contains("WindowSizeMath.DefaultContentCornerRadius", modalAvalonia, StringComparison.Ordinal);
    }

    // ============ Уточнение 1.0.1.153: нет белой заливки при неподтверждённом DWM ============

    [Fact]
    public void ContentRoundingPolicy_ClipsWindowRegionWhenDwmRoundingUnconfirmed()
    {
        // Собственное скругление + DWM скругление НЕ подтверждено (RDP/виртуализация,
        // dwmState=unknown) — регион окна обязателен, иначе в четырёх углах за круглой
        // рамкой просвечивает непрозрачный слой («белая заливка в углах», issue #195).
        Assert.True(WindowContentRoundingPolicy.ShouldClipWindowRegionDespiteOsRounding(
            ownRounding: true, dwmRoundingConfirmed: false));
        // DWM подтвердил скругление — регион не нужен (сохраняем системную тень).
        Assert.False(WindowContentRoundingPolicy.ShouldClipWindowRegionDespiteOsRounding(
            ownRounding: true, dwmRoundingConfirmed: true));
        // Своего скругления нет — обрезать нечего.
        Assert.False(WindowContentRoundingPolicy.ShouldClipWindowRegionDespiteOsRounding(
            ownRounding: false, dwmRoundingConfirmed: false));
    }

    [Fact]
    public void FrameCorner_Win11UnknownDwmWithOwnRounding_ClipsRegion()
    {
        // Ровно случай из журнала frame-corner этого окружения (issue #195, регресс
        // 1.0.1.152): osRounds=True (Windows 11), но dwmState=unknown
        // (dwmCornerHr=0x80070057), окно рисует собственное скруглённое содержимое
        // (contentRadius=10). Раньше выбиралась политика DwmRounded (radius=8) и регион
        // НЕ применялся (regionApplied=False) — в углах оставалась непрозрачная заливка.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: 8));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, frame.Policy);
        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, frame.Radius);

        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy,
            RadiusDip: frame.Radius,
            FrameOptOut: false,
            DpiScale: 1.0));
        Assert.True(region.Apply);
        Assert.Equal((int)Math.Ceiling(frame.Radius * 2), region.DiameterPixels);
        Assert.Equal(20, region.DiameterPixels);
    }

    [Fact]
    public void FrameCorner_Win11ConfirmedRounding_StaysSystemRoundedNoRegion()
    {
        // Windows 11, DWM подтвердил скругление (dwmState=rounded): прежнее поведение —
        // системный радиус, регион не применяется (сохраняется системная тень).
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true,
            DwmRounded: true,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: 8));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.DwmRounded, frame.Policy);
        Assert.Equal(8, frame.Radius);

        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy,
            RadiusDip: frame.Radius,
            FrameOptOut: false,
            DpiScale: 1.0));
        Assert.False(region.Apply);
    }

    [Fact]
    public void FrameCorner_Win11UnknownDwmWithoutOwnRounding_StaysSystemRounded()
    {
        // Окно без собственного скругления (contentRadius=0) на Windows 11 при
        // неизвестном DWM — прежнее поведение (системный радиус): прозрачных углов у
        // такого окна нет, белой заливки не возникает.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: 0,
            SystemRadius: 8));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.DwmRounded, frame.Policy);
    }

    [Fact]
    public void FrameCorner_Maximized_StraightCornersNoClip()
    {
        // В развёрнутом окне углы прямые: клип по скруглённому контуру не нужен — ни для
        // содержимого, ни для региона окна.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: true,
            Maximized: true,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: 8));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.Maximized, frame.Policy);
        Assert.Equal(0, frame.Radius);
        Assert.False(WindowContentRoundingPolicy.ShouldClipContent(frame.Radius, maximized: true));
        Assert.False(WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy, RadiusDip: frame.Radius, FrameOptOut: false, DpiScale: 1.0)).Apply);
    }

    [Fact]
    public void SourceGuard_FrameRoundingConsultsWindowRegionPolicy()
    {
        // Единая точка: расчёт радиуса рамки обращается к политике региона окна, поэтому
        // «белая заливка в углах» при неподтверждённом DWM исключена (issue #195).
        var math = ReadProjectFile("Workspace1C", "Services", "WindowSizeMath.cs");
        Assert.Contains("ShouldClipWindowRegionDespiteOsRounding", math, StringComparison.Ordinal);

        var policy = ReadProjectFile("Workspace1C", "Services", "WindowContentRoundingPolicy.cs");
        Assert.Contains("ShouldClipWindowRegionDespiteOsRounding", policy, StringComparison.Ordinal);
    }
}
