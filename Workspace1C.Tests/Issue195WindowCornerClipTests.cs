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
/// <para>
/// Уточнение 1.0.1.154 (третий заход): попытка 1.0.1.153 через регион HWND не помогла
/// — настоящая причина в том, что <b>самый внешний непрозрачный слой</b> окна не был
/// обрезан по <b>скруглённому</b> контуру (<c>ClipToBounds</c>/прямоугольный клип
/// обрезают по прямоугольнику HWND, и подложка темы заливает углы). Введён единый
/// предикат <see cref="WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer"/>,
/// клип навешивается на самый внешний непрозрачный слой обеих платформ, а регион HWND
/// пересчитывается сразу после регистрации корневого контейнера (раньше у главного
/// окна <c>contentRadius</c> был 0 в момент attach, и регион не применялся). В журнал
/// <c>frame-corner</c> добавлена диагностика фактического фона окна и скруглённого
/// клипа.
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
        // Клип самого внешнего непрозрачного слоя идёт через общий предикат.
        Assert.Contains("ApplyOutermostOpaqueLayerClip(window, contentRoot)", code, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(",
            code, StringComparison.Ordinal);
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

    // ====== Уточнение 1.0.1.154: клип на самом внешнем непрозрачном слое (issue #195) ======

    [Fact]
    public void ContentRoundingPolicy_OutermostOpaqueLayerClippedOnlyWhenRounded()
    {
        // Настоящая причина «белой заливки»: самый внешний непрозрачный слой окна не
        // был обрезан по скруглённому контуру. Предикат обязан требовать клип, пока
        // окно рисует собственное скругление, и не требовать его в maximized/при
        // прямых углах.
        Assert.True(WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(
            WindowSizeMath.DefaultContentCornerRadius, maximized: false));
        Assert.False(WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(
            WindowSizeMath.DefaultContentCornerRadius, maximized: true));
        Assert.False(WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(0, maximized: false));
    }

    [Fact]
    public void BothPlatforms_UseSharedOutermostLayerClipPolicy()
    {
        // Обе платформы решают «какой слой обязан быть обрезан» одним предикатом:
        // WPF — ShouldClipOutermostOpaqueLayer, Avalonia — ShouldClipContent (тот же
        // смысл; ShouldClipOutermostOpaqueLayer делегирует ему). Source-гвард не даёт
        // платформам снова разойтись в решении о клипе (issue #195).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(",
            helper, StringComparison.Ordinal);

        var mainAvalonia = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var modalAvalonia = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");
        Assert.Contains("WindowContentRoundingPolicy.ShouldClipContent(", mainAvalonia, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ShouldClipContent(", modalAvalonia, StringComparison.Ordinal);
    }

    [Fact]
    public void BothPlatforms_MakeWindowBackgroundTransparentWhenRounded()
    {
        // Фон самого окна прозрачный, пока рисуется собственное скругление — обе
        // платформы используют единый предикат (WPF-диалоги и главное окно, Avalonia).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(",
            helper, StringComparison.Ordinal);

        var mainAvalonia = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var modalAvalonia = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");
        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(",
            mainAvalonia, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(",
            modalAvalonia, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_RecomputesRegionRightAfterContentRootAttach()
    {
        // Регресс 1.0.1.153: у главного окна contentRadius был 0 в момент attach
        // (ContentRoot ещё не зарегистрирован), политика выбирала DwmRounded и регион
        // не применялся до отложенного повтора. Теперь после регистрации корневого
        // контейнера регион пересчитывается сразу (issue #195).
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("ApplyFrameCornerRadius(window, \"attach-content\")", code, StringComparison.Ordinal);
        Assert.Contains("private static void ApplyOutermostOpaqueLayerClip(",
            code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_LogsWindowBackgroundAndRoundedClipForDiagnostics()
    {
        // Диагностика настоящей причины (issue #195): в журнал frame-corner пишется
        // фактический фон окна, применённый радиус клипа внешнего слоя и радиусы клипа
        // contentHost/ContentRoot — по ним однозначно видно, какой слой непрозрачен.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("windowBackground={windowBackground}", code, StringComparison.Ordinal);
        Assert.Contains("contentClipRadius={outerClipRadius:0.#}", code, StringComparison.Ordinal);
        Assert.Contains("contentHostClip=", code, StringComparison.Ordinal);
        Assert.Contains("contentRootClip=", code, StringComparison.Ordinal);
        Assert.Contains("DescribeWindowBackground(window)", code, StringComparison.Ordinal);
        Assert.Contains("GetClipCornerRadius(", code, StringComparison.Ordinal);
    }

    // ====== Уточнение 1.0.1.156: регион HWND при собственном скруглении ВСЕГДА ======

    [Fact]
    public void ContentRoundingPolicy_OwnRoundingRegion_AlwaysWhenOwnRounding()
    {
        // Issue #195 (1.0.1.156): при собственном скруглении окна регион HWND обязателен
        // ВСЕГДА — в т.ч. на Windows 11, где DWM заявляет системное скругление. Иначе
        // непрозрачная подложка/backdrop заливает четыре угла за круглой рамкой.
        Assert.True(WindowContentRoundingPolicy.ShouldClipWindowRegionForOwnRounding(
            ownRounding: true, maximized: false, systemFrame: false));
        // Развёрнуто — углы прямые.
        Assert.False(WindowContentRoundingPolicy.ShouldClipWindowRegionForOwnRounding(
            ownRounding: true, maximized: true, systemFrame: false));
        // Системная рамка — собственного скругления нет.
        Assert.False(WindowContentRoundingPolicy.ShouldClipWindowRegionForOwnRounding(
            ownRounding: true, maximized: false, systemFrame: true));
        // Нет собственного скругления — обрезать нечего.
        Assert.False(WindowContentRoundingPolicy.ShouldClipWindowRegionForOwnRounding(
            ownRounding: false, maximized: false, systemFrame: false));
    }

    [Fact]
    public void ResolveWindowRegion_OwnRounding_AppliesEvenWhenDwmRounds()
    {
        // Windows 11, DWM подтвердил скругление (policy=DwmRounded, radius=8), но окно
        // рисует собственное скруглённое содержимое: с флагом OwnRounding регион
        // применяется — физически срезает углы HWND (issue #195, 1.0.1.156).
        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.DwmRounded,
            RadiusDip: 8,
            FrameOptOut: false,
            DpiScale: 1.0,
            OwnRounding: true));

        Assert.True(region.Apply);
        Assert.Equal(16, region.DiameterPixels);

        // Без флага (окно без собственного скругления) — прежнее поведение: без региона.
        var noOwn = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.DwmRounded,
            RadiusDip: 8,
            FrameOptOut: false,
            DpiScale: 1.0));

        Assert.False(noOwn.Apply);
    }

    [Fact]
    public void WpfHelper_PassesOwnRoundingToRegionPolicy()
    {
        // Source-гвард: расчёт региона в WPF передаёт флаг собственного скругления
        // (иначе на Windows 11 регион не применялся бы и углы оставались белыми).
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("ShouldClipWindowRegionForOwnRounding(", code, StringComparison.Ordinal);
        Assert.Contains("OwnRounding: ownRoundingRegion", code, StringComparison.Ordinal);
        Assert.Contains("ownRounding={contentRadius > 0}", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_SkipsBackdropWhenOwnRounding()
    {
        // Source-гвард: при собственном скруглении acrylic/mica (прямоугольная подложка
        // DWM) не включается — в собственном режиме явно выставляется DWMSBT_NONE,
        // иначе backdrop заливает четыре угла (issue #195, 1.0.1.156).
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("IsBackdropForbiddenForOwnRounding(OwnRoundingActive(window))",
            code, StringComparison.Ordinal);
        Assert.Contains("int none = DwmBackdropNone;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindow_SkipsBackdropWhenOwnRounding()
    {
        // Source-гвард: главное окно не включает backdrop, пока рисует собственное
        // скругление (OwnContentRoundingActive) — вместо mica/acrylic явно ставится
        // DWMSBT_NONE, иначе белые углы (issue #195, 1.0.1.156).
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("private bool OwnContentRoundingActive", code, StringComparison.Ordinal);
        Assert.Contains("IsBackdropForbiddenForOwnRounding(OwnContentRoundingActive)",
            code, StringComparison.Ordinal);
        Assert.Contains("int none = DwmBackdropNone;", code, StringComparison.Ordinal);
    }

    // ====== Уточнение 1.0.1.156 (2): backdrop DWM выключен, углы даёт регион HWND ======

    [Fact]
    public void Policy_OwnRounding_BackdropForbidden()
    {
        // При собственном скруглении системный acrylic/mica (прямоугольная подложка
        // DWM на всю площадь HWND) запрещён — иначе «белая заливка» в четырёх углах.
        Assert.True(SystemTitleBarCompositionPolicy.IsBackdropForbiddenForOwnRounding(ownRounding: true));
        Assert.False(SystemTitleBarCompositionPolicy.IsBackdropForbiddenForOwnRounding(ownRounding: false));

        // Скругление даёт не DWM, а регион HWND: при собственном скруглении — не DWM.
        Assert.False(SystemTitleBarCompositionPolicy.ShouldRoundViaDwm(ownRounding: true, maximized: false));
        Assert.True(SystemTitleBarCompositionPolicy.ShouldRoundViaDwm(ownRounding: false, maximized: false));
        // Развёрнутое окно — прямые углы (тоже не скругляет DWM).
        Assert.False(SystemTitleBarCompositionPolicy.ShouldRoundViaDwm(ownRounding: false, maximized: true));
    }

    [Fact]
    public void Policy_OwnRounding_RegionAlwaysApplied()
    {
        // При собственном скруглении регион HWND обязателен ВСЕГДА — в том числе на
        // Windows 11, где DWM заявляет системное скругление: регион физически срезает
        // углы HWND, поэтому непрозрачный слой в углах не рисуется (issue #195, 1.0.1.156).
        Assert.True(WindowContentRoundingPolicy.ShouldClipWindowRegionForOwnRounding(
            ownRounding: true, maximized: false, systemFrame: false));
        // Развёрнуто — углы прямые.
        Assert.False(WindowContentRoundingPolicy.ShouldClipWindowRegionForOwnRounding(
            ownRounding: true, maximized: true, systemFrame: false));
        // Системная рамка — собственного скругления нет.
        Assert.False(WindowContentRoundingPolicy.ShouldClipWindowRegionForOwnRounding(
            ownRounding: true, maximized: false, systemFrame: true));
    }

    [Fact]
    public void SourceGuard_WpfOwnRounding_DisablesBackdropAndDwmRounding()
    {
        // Source-гвард: и главное окно, и общий помощник дочерних окон в собственном
        // режиме выставляют DWMSBT_NONE (backdrop выключен) и DWMWCP_DONOTROUND
        // (скругление даёт регион HWND), фон окна прозрачный (issue #195, 1.0.1.156).
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("DwmBackdropNone", main, StringComparison.Ordinal);
        Assert.Contains("IsBackdropForbiddenForOwnRounding(OwnContentRoundingActive)",
            main, StringComparison.Ordinal);
        Assert.Contains("ShouldRoundViaDwm(", main, StringComparison.Ordinal);
        Assert.Contains("DwmCornerDoNotRound", main, StringComparison.Ordinal);
        Assert.Contains("Background = Brushes.Transparent;", main, StringComparison.Ordinal);

        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("DwmBackdropNone", helper, StringComparison.Ordinal);
        Assert.Contains("IsBackdropForbiddenForOwnRounding(", helper, StringComparison.Ordinal);
        Assert.Contains("ShouldRoundViaDwm(", helper, StringComparison.Ordinal);
        Assert.Contains("private static bool OwnRoundingActive(Window window)",
            helper, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_FrameCorner_LogsBackdropCornerAndContentBackgrounds()
    {
        // Диагностика 1.0.1.156: журнал frame-corner пишет фон окна, прозрачность окна,
        // фон контейнеров содержимого и фактический backdrop/corner preference DWM —
        // по этим полям однозначно видно настоящую причину «белой заливки» в углах.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("allowsTransparency={window.AllowsTransparency}", code, StringComparison.Ordinal);
        Assert.Contains("backdropType={TryReadDwmInt(hwnd, DwmSystemBackdropType)}",
            code, StringComparison.Ordinal);
        Assert.Contains("cornerPreference={TryReadDwmInt(hwnd, DwmWindowCornerPreference)}",
            code, StringComparison.Ordinal);
        Assert.Contains("contentHostBackground=", code, StringComparison.Ordinal);
        Assert.Contains("contentRootBackground=", code, StringComparison.Ordinal);
    }
}
