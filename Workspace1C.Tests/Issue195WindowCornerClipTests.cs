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
/// <para>
/// Исправление 1.0.1.158 (регресс 1.0.1.156): «собственное скругление» включается
/// только там, где DWM окно НЕ скругляет (Windows 10/RDP, выключенная композиция,
/// DWM явно «не скруглять»). На Windows 11, где DWM скругляет окно сам, регион HWND
/// не применяется, backdrop не выключается, а фон/скругление доверены системе —
/// именно это убирает «белый край» (жёсткий <c>SetWindowRgn</c> резал сглаженную
/// кромку) и цветную заливку за рамкой до угла.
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
        // Issue #195/#206 (1.0.2.3): для WPF (окно не многослойное, AllowsTransparency
        // == false) композитор прозрачность НЕ гарантирует — фон окна всегда непрозрачен.
        // Прозрачность допустима только там, где её гарантирует композитор
        // (compositorGuaranteesTransparency: true).
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius));
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(0));
        Assert.True(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius,
            remoteSession: false, systemFrame: false, opaqueMode: false,
            compositorGuaranteesTransparency: true));
    }

    // ===================== WPF: главное окно == дочерние (issue #195, 1.0.1.152) =====================

    [Fact]
    public void WpfMainWindow_ClipsOwnContentToRoundedContour()
    {
        // Главное окно WPF регистрирует корневой контейнер содержимого как ContentRoot
        // и клипуется по скруглённому контуру тем же механизмом, что и диалоги.
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        // Issue #195: главное окно регистрирует корневой контейнер (с колбэком смены
        // режима скругления) — фон окна прозрачный, подложка на обрезанном контейнере.
        Assert.Contains("WindowChromeHelper.AttachOwnContentRounding(this, RootContentHost",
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
        // Issue #195: «своё скруглённое содержимое» — устойчивый признак
        // HasOwnRoundedChrome (рамка/контейнер/корневой контейнер), поэтому главное
        // окно в RDP не может получить contentRadius=0 и стать «с углом».
        Assert.Contains("HasOwnRoundedChrome(window) ? FrameContentCornerRadius : 0",
            code, StringComparison.Ordinal);
        // Клип самого внешнего непрозрачного слоя идёт через общий предикат.
        Assert.Contains("ApplyOutermostOpaqueLayerClip(window, contentRoot)", code, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(",
            code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_NoOpaqueBackingBehindRoundedFrame()
    {
        // Непрозрачная подложка не вылезает за круглую рамку: фон самого окна прозрачен
        // ТАМ, ГДЕ ПИКСЕЛИ КОМПОЗИТЯТСЯ (единая политика с флагами среды), а подложка
        // темы лежит на контейнере, обрезанном по скруглению. В RDP/системной рамке фон
        // непрозрачен (= подложке), поэтому рассинхрон региона/клипа невидим. Раньше
        // безусловное `desired = Colors.Transparent;` перебивало политику и возвращало
        // «заливку» за скруглением (H3, регресс 1.0.1.169).
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(",
            code, StringComparison.Ordinal);
        Assert.DoesNotContain("desired = Colors.Transparent;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfMainWindow_MovesSurfaceToContentRoot()
    {
        // Подложка темы лежит на корневом контейнере (клип по скруглению), а фон окна
        // НЕПРОЗРАЧЕН (issue #195/#206, 1.0.2.3): окно WPF не многослойное, прозрачные
        // пиксели не композитятся — безусловного `Background = Brushes.Transparent;` нет.
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("RootContentHost.Background = surface;", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Background = Brushes.Transparent;", code, StringComparison.Ordinal);
        Assert.Contains("var windowSurface = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));",
            code, StringComparison.Ordinal);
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
    public void FrameCorner_Win11UnknownDwm_TrustsDwmRounding()
    {
        // Issue #195 (1.0.1.158): Windows 11, dwmState=unknown (RDP/виртуализация,
        // dwmCornerHr=0x80070057), но композиция включена — доверяем системному
        // скруглению DWM (policy=DwmRounded, радиус 8), регион HWND НЕ применяем.
        // Прошлый заход 1.0.1.156 форсировал собственный регион даже здесь — жёсткий
        // SetWindowRgn резал сглаженную кромку («белый край») и давал заливку до угла.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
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
    public void SourceGuard_OwnRoundingDeferredToDwm()
    {
        // Issue #195 (1.0.1.158): «собственное скругление» включается только там, где
        // DWM окно НЕ скругляет. И главное окно, и помощник дочерних окон спрашивают
        // WindowChromeHelper.IsDwmRoundingExpected — на Windows 11 собственный регион и
        // выключение backdrop/скругления DWM не применяются (регресс 1.0.1.156).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("public static bool IsDwmRoundingExpected(Window window)", helper, StringComparison.Ordinal);
        Assert.Contains("&& !IsDwmRoundingExpected(window);", helper, StringComparison.Ordinal);

        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("!WindowChromeHelper.IsDwmRoundingExpected(this)", main, StringComparison.Ordinal);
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
        // Единая точка (issue #195, 1.0.1.158): расчёт радиуса рамки на Windows 11 с
        // композицией доверяет системному скруглению DWM (policy=DwmRounded), а регион
        // HWND применяется только при policy=ContentRadius (Windows 10/RDP).
        var math = ReadProjectFile("Workspace1C", "Services", "WindowSizeMath.cs");
        Assert.Contains("FrameCornerPolicy.DwmRounded", math, StringComparison.Ordinal);
        Assert.Contains("if (inputs.Policy != FrameCornerPolicy.ContentRadius)", math, StringComparison.Ordinal);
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
        // Issue #195 (регресс 1.0.1.163): в журнал пишется CornerRadius контейнера
        // содержимого — видно, что контейнер скругляет только нижние углы (0,0,10,10),
        // а верхние углы окна даёт шапка.
        Assert.Contains("contentCornerRadius={DescribeContentCornerRadius(window)}", code, StringComparison.Ordinal);
    }

    // ====== Уточнение 1.0.1.156: регион HWND при собственном скруглении ВСЕГДА ======

    [Fact]
    public void ResolveWindowRegion_OwnRounding_AppliesRegionOnlyWhenDwmDoesNotRound()
    {
        // Issue #195 (1.0.1.158): собственное скругление (policy=ContentRadius,
        // Windows 10/RDP) по-прежнему обрезает HWND регионом — иначе вне рамки
        // остаются «белые углы». На Windows 11 (policy=DwmRounded) регион не нужен.
        var own = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
            FrameOptOut: false,
            DpiScale: 1.0));
        Assert.True(own.Apply);
        Assert.Equal(20, own.DiameterPixels);

        var dwm = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.DwmRounded,
            RadiusDip: 8,
            FrameOptOut: false,
            DpiScale: 1.0));
        Assert.False(dwm.Apply);
    }

    [Fact]
    public void WpfHelper_ConsultsDwmRoundingExpectation()
    {
        // Source-гвард (issue #195, 1.0.1.158): решение «собственное скругление или
        // системное» принимает IsDwmRoundingExpected, а расчёт региона больше не
        // форсирует SetWindowRgn при системном скруглении DWM.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("IsDwmRoundingExpected(window)", code, StringComparison.Ordinal);
        Assert.Contains("TryReadDwmCornerState(hwnd, out bool rounded, out _)", code, StringComparison.Ordinal);
        Assert.DoesNotContain("OwnRounding: ownRoundingRegion", code, StringComparison.Ordinal);
        Assert.DoesNotContain("ShouldClipWindowRegionForOwnRounding", code, StringComparison.Ordinal);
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
    public void Policy_OwnRounding_RegionOnlyWhenDwmDoesNotRound()
    {
        // Issue #195 (1.0.1.158): регион HWND применяется только при
        // policy=ContentRadius (DWM окно не скругляет). На Windows 11 (policy=DwmRounded)
        // жёсткий регион НЕ применяется — доверяем системному скруглению DWM.
        var dwm = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.DwmRounded,
            RadiusDip: 8, FrameOptOut: false, DpiScale: 1.0));
        Assert.False(dwm.Apply);

        var own = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
            FrameOptOut: false, DpiScale: 1.0));
        Assert.True(own.Apply);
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
        // Issue #195/#206 (1.0.2.3): фон окна WPF непрозрачен — безусловного
        // `Background = Brushes.Transparent;` больше нет.
        Assert.DoesNotContain("Background = Brushes.Transparent;", main, StringComparison.Ordinal);

        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("DwmBackdropNone", helper, StringComparison.Ordinal);
        Assert.Contains("IsBackdropForbiddenForOwnRounding(", helper, StringComparison.Ordinal);
        Assert.Contains("ShouldRoundViaDwm(", helper, StringComparison.Ordinal);
        Assert.Contains("private static bool OwnRoundingActive(Window window)",
            helper, StringComparison.Ordinal);
        // Issue #195 (1.0.1.158): собственный режим включается только там, где DWM
        // окно не скругляет — иначе на Windows 11 backdrop/скругление не трогаем.
        Assert.Contains("IsDwmRoundingExpected", helper, StringComparison.Ordinal);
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

    // ====== Регресс 1.0.1.163 (issue #195): верхние углы контейнера = шапка, единый radius ======

    [Fact]
    public void WpfContentContainer_RoundsOnlyBottomCorners_NotSeparatelyFromHeader()
    {
        // Регресс 1.0.1.163: контейнер содержимого скруглял ВСЕ 4 угла «сам по себе»
        // (new CornerRadius(radius)), из-за чего в нижней части шапки появлялся «шов»,
        // а в четырёх углах — разноцветные «заплатки» подложки. Теперь контейнер
        // скругляет только НИЖНИЕ (внешние) углы окна; верхние углы окна даёт полоса
        // заголовка. Это и есть регресс-гвард: старое поведение не должно вернуться.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Начальное скругление контейнера диалога — только нижние углы.
        Assert.Contains("new CornerRadius(0, 0, FrameContentCornerRadius, FrameContentCornerRadius)",
            code, StringComparison.Ordinal);
        // Issue #195/#206 (1.0.2.3): CornerRadius и Clip слоя задаются ВМЕСТЕ единым
        // помощником ApplyLayerRounding: контейнер содержимого — только нижние углы,
        // полоса заголовка — только верхние (низ заголовка прямой, H2).
        Assert.Contains("ApplyLayerRounding(content, layerRadius,", code, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.WindowRoundingLayer.Content",
            code, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.WindowRoundingLayer.Header",
            code, StringComparison.Ordinal);
        // Старое «скругление всех 4 углов контейнера» не должно вернуться.
        Assert.DoesNotContain("content.CornerRadius = new CornerRadius(radius);",
            code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfClipRadius_EqualsFrameRadius_SingleSource()
    {
        // Единый источник радиуса (issue #195/#206, 1.0.2.3): рамка, шапка, контейнер и
        // скруглённый клип слоя используют ОДИН radius, а CornerRadius и Clip каждого
        // слоя задаются ВМЕСТЕ единым помощником из одного набора углов.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        // Клип внешнего слоя берёт ровно тот же radius, что и рамка.
        Assert.Contains("ShouldClipOutermostOpaqueLayer(radius, maximized) ? radius : 0",
            code, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerRounding(content, layerRadius,", code, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerRounding(contentRoot, layerRadius,", code, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerRounding(frame, layerRadius,", code, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ResolveLayerCorners(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfTitleBar_ClipsOnlyTopCorners_NoDoubleRoundingAtHeaderBottom()
    {
        // Issue #195 (H2, 1.0.1.166): шапка клипуется ТОЛЬКО по верхним углам —
        // низ заголовка прямой, поэтому «двойного скругления внизу заголовка» быть
        // не может. Набор углов — из единой политики (ResolveLayerCorners → Header),
        // что гарантирует паритет с Avalonia и отсутствие «лишнего радиуса».
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("WindowContentRoundingPolicy.WindowRoundingLayer.Header", code, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerRounding(bar, layerRadius,", code, StringComparison.Ordinal);
        // Скруглённый клип с явным набором углов реально строится (не все 4).
        Assert.Contains("private static void ApplyRoundedCornersClip(", code, StringComparison.Ordinal);
        Assert.Contains("private static Geometry BuildCornerClip(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfTitleBar_InitialRadius_UsesContentRadiusNotDwmSystemRadius()
    {
        // Issue #195 (H4, 1.0.1.166): шапка диалога инициализируется ЕДИНЫМ радиусом
        // собственного скругления содержимого (FrameContentCornerRadius = 10), а не
        // системным радиусом DWM (8): в RDP системный радиус DWM не используется.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains(
            "CornerRadius = new CornerRadius(FrameContentCornerRadius, FrameContentCornerRadius, 0, 0)",
            code, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "CornerRadius = new CornerRadius(DwmCornerRadius, DwmCornerRadius, 0, 0)",
            code, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MainWindow.Avalonia.cs")]
    [InlineData("ModalWindowBase.cs")]
    public void AvaloniaContainerRounding_MatchesClipRadius_AndTransparentBackground(string file)
    {
        // Симметричное исправление Avalonia: скругление контейнера и скруглённый клип
        // используют один и тот же радиус (GlassCornerRadius), а фон самого окна
        // прозрачный, пока рисуется собственное скругление — за скруглением ничего
        // не рисуется (единая политика WindowContentRoundingPolicy, паритет с WPF).
        var code = ReadProjectFile("Workspace1C", "Views", file);
        Assert.Contains("CornerRadius = new CornerRadius(GlassCornerRadius)", code, StringComparison.Ordinal);
        Assert.Contains("new RectangleGeometry(new Rect(size), radius, radius)", code, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ShouldClipContent(", code, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(", code, StringComparison.Ordinal);
    }

    // ====== Issue #195 (1.0.1.167): единый радиус окна обновления/диалога сообщений ======

    [Fact]
    public void UpdateAvailableWindow_NoHardcodedTwelve_UsesSharedRadiusResource()
    {
        // Issue #195 (H3, 1.0.1.167): окно обновления рисовало видимое скругление своим
        // контентом (Border) жёстко зашитым CornerRadius="12", из-за чего его радиус
        // отличался от главного/дочерних окон (10) — «разные размеры скруглений».
        // Теперь радиус берётся из общего ресурса WindowContentCornerRadius.
        var xaml = ReadProjectFile("Workspace1C", "Services", "UpdateAvailableWindow.xaml");
        Assert.DoesNotContain("CornerRadius=\"12\"", xaml, StringComparison.Ordinal);
        Assert.Contains("CornerRadius=\"{DynamicResource WindowContentCornerRadius}\"",
            xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void MaterialMessageWindow_NoHardcodedTwelve_UsesSharedRadiusResource()
    {
        // Тот же единый радиус у диалога сообщений (он тоже рисовал скругление своим
        // Border жёстким CornerRadius="12") — все окна скруглены одинаково.
        var xaml = ReadProjectFile("Workspace1C", "Services", "MaterialMessageWindow.xaml");
        Assert.DoesNotContain("CornerRadius=\"12\"", xaml, StringComparison.Ordinal);
        Assert.Contains("CornerRadius=\"{DynamicResource WindowContentCornerRadius}\"",
            xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void SharedCornerRadiusResource_MatchesContentRadiusConstant()
    {
        // Общий ресурс радиуса окна равен единой константе содержимого (10) — главное,
        // дочерние окна и окно обновления скруглены одинаково (единый источник радиуса).
        // Тест не даёт ресурсу и константе разойтись.
        var app = ReadProjectFile("Workspace1C", "App.xaml");
        Assert.Contains("x:Key=\"WindowContentCornerRadius\"", app, StringComparison.Ordinal);

        var match = System.Text.RegularExpressions.Regex.Match(
            app, "<CornerRadius x:Key=\"WindowContentCornerRadius\">([0-9.]+)</CornerRadius>");
        Assert.True(match.Success, "Ресурс WindowContentCornerRadius не найден в App.xaml");
        Assert.Equal(
            WindowSizeMath.DefaultContentCornerRadius,
            double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
    }
}
