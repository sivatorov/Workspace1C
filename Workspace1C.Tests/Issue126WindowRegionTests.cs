using System;
using System.IO;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #126 «Рамки для окон 2», доработка 1.0.1.65: после появления рамки и
/// скругления остались «белые углы за пределами рамки» (RDP, Windows 10 22H2).
/// Причина: клип содержимого обрезает только содержимое, а <c>Window.Background</c>
/// заливает весь прямоугольник HWND — на Windows 10 DWM не обрезает окно по
/// скруглению, и четыре треугольника вне рамки остаются фоном темы.
/// <para>
/// Решение проверяется на трёх уровнях:
/// <list type="bullet">
/// <item>чистая логика <see cref="WindowSizeMath.ResolveWindowRegion"/> — нужен ли
/// регион окна и какой диаметр скругления (Win10/RDP, Win11, maximized,
/// выключенная композиция, opt-out, DPI 100/125/150%);</item>
/// <item>source-гварды WPF: <c>CreateRoundRectRgn</c>/<c>SetWindowRgn</c>, снятие
/// региона при maximized/Windows 11/opt-out, пересчёт на <c>WM_SIZE</c>,
/// прозрачный фон окна и подложка темы на контейнере содержимого, поля
/// диагностики <c>regionApplied</c>/<c>regionRadius</c>;</item>
/// <item>Avalonia: fallback «прямые углы» там, где прозрачность недоступна
/// (иначе белые треугольники появились бы и на Linux/в непрозрачном режиме).</item>
/// </list>
/// </para>
/// Существующие <c>Issue126WindowFrameTests</c>, <c>Issue126FrameCornerRadiusTests</c>
/// и <c>Issue126FrameVisibilityTests</c> не дублируются.
/// </summary>
public sealed class Issue126WindowRegionTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Workspace1C", "Views")) &&
                Directory.Exists(Path.Combine(dir.FullName, "Workspace1C.Tests")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Корень репозитория не найден из тестового каталога.");
    }

    private static string ReadProjectFile(string relativePath)
    {
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }

    /// <summary>
    /// Приводит исходник к виду, устойчивому к форматированию: любые последовательности
    /// пробельных символов (включая переводы строк и отступы) становятся одним пробелом.
    /// </summary>
    private static string NormalizeWhitespace(string code)
    {
        var result = new System.Text.StringBuilder(code.Length);
        var inWhitespace = false;
        foreach (var ch in code)
        {
            if (char.IsWhiteSpace(ch))
            {
                inWhitespace = true;
                continue;
            }

            if (inWhitespace && result.Length > 0)
                result.Append(' ');
            inWhitespace = false;
            result.Append(ch);
        }

        return result.ToString();
    }

    // ===================== Чистая логика: ResolveWindowRegion =====================

    /// <summary>Системный радиус скругления DWM на Windows 11 (DIP), как в WindowChromeHelper.</summary>
    private const double SystemRadius = 8;

    /// <summary>Ровно входы RDP на Windows 10 из журнала frame-corner (issue #126).</summary>
    private static WindowSizeMath.FrameCornerRadiusResult RdpWin10Frame(
        bool maximized = false,
        bool compositionEnabled = true,
        bool shown = true) =>
        WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: shown,
            Maximized: maximized,
            CompositionEnabled: compositionEnabled,
            OsRoundsWindows: false,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: SystemRadius));

    /// <summary>Windows 11 с системным скруглением DWM.</summary>
    private static WindowSizeMath.FrameCornerRadiusResult Win11Frame(bool maximized = false) =>
        WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true,
            DwmRounded: true,
            WindowShown: true,
            Maximized: maximized,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: SystemRadius));

    private static WindowSizeMath.WindowRegionResult Region(
        WindowSizeMath.FrameCornerRadiusResult frame,
        bool frameOptOut = false,
        double dpiScale = 1.0) =>
        WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy,
            RadiusDip: frame.Radius,
            FrameOptOut: frameOptOut,
            DpiScale: dpiScale));

    [Fact]
    public void ResolveWindowRegion_RdpWin10_OwnRounding_AppliesRegion()
    {
        // Windows 10/RDP: DWM не скругляет окно, скругление рисуем мы сами
        // (policy=ContentRadius, радиус 10) — HWND нужно обрезать регионом,
        // иначе вне рамки остаются «белые углы».
        var frame = RdpWin10Frame();
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, frame.Policy);

        var region = Region(frame);

        Assert.True(region.Apply);
        Assert.Equal((int)Math.Ceiling(frame.Radius * 2), region.DiameterPixels);
        Assert.Equal(20, region.DiameterPixels);
    }

    [Fact]
    public void ResolveWindowRegion_Win11_DwmRounded_NoRegion()
    {
        // Issue #195/#206 (1.0.2.5): на Windows 11 с фактическим скруглением DWM форму
        // окна даёт DWM — регион HWND НЕ применяется (жёсткий SetWindowRgn резал бы
        // сглаженную кромку и ломал системную тень).
        var frame = Win11Frame();
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.DwmRounded, frame.Policy);

        var region = Region(frame);

        Assert.False(region.Apply);
        Assert.Equal(0, region.DiameterPixels);
    }

    [Fact]
    public void ResolveWindowRegion_Maximized_NoRegion()
    {
        // В maximized углы прямые: регион не нужен и должен быть снят.
        var region = Region(RdpWin10Frame(maximized: true));

        Assert.False(region.Apply);
        Assert.Equal(0, region.DiameterPixels);
    }

    [Fact]
    public void ResolveWindowRegion_CompositionDisabledWithOwnRounding_AppliesRegion()
    {
        // Композиция выключена, но содержимое скругляем мы сами: DWM окно
        // не обрезает — регион нужен (та же логика, что и в RDP).
        var frame = RdpWin10Frame(compositionEnabled: false);
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, frame.Policy);

        var region = Region(frame);

        Assert.True(region.Apply);
        Assert.Equal(20, region.DiameterPixels);
    }

    [Fact]
    public void ResolveWindowRegion_CompositionDisabledWithoutOwnRounding_NoRegion()
    {
        // Композиция выключена и своего скругления нет — прямые углы, регион не нужен.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: false,
            OsRoundsWindows: false,
            ContentCornerRadius: 0,
            SystemRadius: SystemRadius));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.CompositionOff, frame.Policy);
        Assert.False(Region(frame).Apply);
    }

    [Fact]
    public void ResolveWindowRegion_FrameOptOut_NoRegion()
    {
        // Окно отказалось от рамки/скругления (ShowWindowFrame=false) — регион не нужен.
        var region = Region(RdpWin10Frame(), frameOptOut: true);

        Assert.False(region.Apply);
        Assert.Equal(0, region.DiameterPixels);
    }

    [Fact]
    public void ResolveWindowRegion_OwnChrome_AppliesRegionRegardlessOfDwm()
    {
        // Issue #195/#206 (1.0.2.4): DWM-состояние больше не влияет на решение — при
        // собственном каркасе скругление рисуем сами, регион применяется.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true,
            DwmRounded: false,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: SystemRadius));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, frame.Policy);
        Assert.True(Region(frame).Apply);
    }

    [Fact]
    public void ResolveWindowRegion_ZeroRadius_NoRegion()
    {
        // Радиус 0 — регион с нулевым диаметром не создаём.
        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: 0,
            FrameOptOut: false,
            DpiScale: 1.0));

        Assert.False(region.Apply);
        Assert.Equal(0, region.DiameterPixels);
    }

    [Theory]
    [InlineData(1.0, 20)]
    [InlineData(1.25, 25)]
    [InlineData(1.5, 30)]
    public void ResolveWindowRegion_DiameterScalesWithDpi(double dpiScale, int expectedDiameter)
    {
        // Диаметр региона — в физических пикселях: radius(10) × scale × 2.
        // На 125%/150% регион не должен оказаться меньше фактического скругления.
        var region = Region(RdpWin10Frame(), dpiScale: dpiScale);

        Assert.True(region.Apply);
        Assert.Equal(expectedDiameter, region.DiameterPixels);
    }

    [Fact]
    public void ResolveWindowRegion_DiameterRoundsUp()
    {
        // Округление вверх: 7.3 × 1.25 × 2 = 18.25 → 19 физических пикселей.
        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: 7.3,
            FrameOptOut: false,
            DpiScale: 1.25));

        Assert.True(region.Apply);
        Assert.Equal(19, region.DiameterPixels);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void ResolveWindowRegion_InvalidDpi_FallsBackTo100Percent(double dpiScale)
    {
        // Некорректный DPI не должен «обнулять» регион — считаем масштаб 1.0.
        var region = Region(RdpWin10Frame(), dpiScale: dpiScale);

        Assert.True(region.Apply);
        Assert.Equal(20, region.DiameterPixels);
    }

    // ===================== Source-гварды: WPF (WindowChromeHelper) =====================

    [Fact]
    public void WindowChromeHelper_Wpf_AppliesRoundedWindowRegion()
    {
        // Основное детерминированное решение #126: HWND обрезается по скруглённому
        // прямоугольнику тем же радиусом, что и рамка/клип содержимого.
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "WindowChromeHelper.cs"));

        Assert.Contains("CreateRoundRectRgn", code, StringComparison.Ordinal);
        Assert.Contains("SetWindowRgn", code, StringComparison.Ordinal);
        // Issue #195-X5 (1.0.2.11): решение о регионе — производная единого помощника
        // развязки рамки/региона (ResolveWindowRegion делегирует в него).
        Assert.Contains("WindowSizeMath.ResolveOwnRoundedGeometry(", code, StringComparison.Ordinal);
        Assert.Contains("policy.Policy", code, StringComparison.Ordinal);
        Assert.Contains("regionInsetPixels: RegionArcInsetPixels", code, StringComparison.Ordinal);
        Assert.Contains("bool regionApplied = ApplyWindowRegion(window, hwnd, region);", code,
            StringComparison.Ordinal);
    }

    [Fact]
    public void WindowChromeHelper_Wpf_RemovesRegionWhenNotNeeded()
    {
        // Windows 11 с системным скруглением, maximized, opt-out и прямые углы —
        // регион снимается, иначе пропала бы системная тень/анимация DWM.
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "WindowChromeHelper.cs"));

        Assert.Contains("SetWindowRgn(hwnd, IntPtr.Zero, true)", code, StringComparison.Ordinal);
        Assert.Contains("if (!region.Apply)", code, StringComparison.Ordinal);
        Assert.Contains("FrameOptOut: !GetShowWindowFrame(window)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowChromeHelper_Wpf_ReappliesRegionOnResize()
    {
        // Регион задан в координатах HWND: после изменения размера его нужно
        // пересоздать, иначе углы обрежутся по прежнему размеру окна.
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "WindowChromeHelper.cs"));

        Assert.Contains("private const int WmSize = 0x0005;", code, StringComparison.Ordinal);
        Assert.Contains("if (msg == WmSize)", code, StringComparison.Ordinal);
        // Issue #206: пересчёт синхронный — через лёгкий ResizeWindowRegion
        // (только регион, по последнему диаметру WindowSizeMath), а не через
        // отложенный RefreshFrameCornerRadius.
        Assert.Contains("ResizeWindowRegion(window,", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowChromeHelper_Wpf_ResizeRegionIsSynchronous()
    {
        // Issue #206 «Заливка поплыла»: регион задаётся в координатах HWND и должен
        // следовать за размером в ТОМ ЖЕ кадре (синхронно в WndProc, без отложенного
        // Dispatcher.BeginInvoke). Issue #195-D/-206-A (1.0.2.7): во время интерактивного
        // перетаскивания регион НЕ снимается и обновляется ТИХО (bRedraw=false); финальное
        // применение — одно на WM_EXITSIZEMOVE (через полный пересчёт), без дубля. Это
        // убирает «тряску» (в RDP особенно).
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Views", "WindowChromeHelper.cs"));

        // Границы блока обработчика WM_SIZE (до WM_ENTERSIZEMOVE).
        int sizeIdx = code.IndexOf("if (msg == WmSize)", StringComparison.Ordinal);
        Assert.True(sizeIdx >= 0, "Обработчик WM_SIZE не найден.");
        int enterIdx = code.IndexOf("if (msg == WmEnterSizeMove)", StringComparison.Ordinal);
        Assert.True(enterIdx > sizeIdx, "Обработчик WM_ENTERSIZEMOVE не найден после WM_SIZE.");
        var sizeBlock = code.Substring(sizeIdx, enterIdx - sizeIdx);

        // Синхронный лёгкий пересчёт региона в самом сообщении (тихо во время ресайза).
        Assert.Contains("ResizeWindowRegion(window,", sizeBlock, StringComparison.Ordinal);
        // Никакого отложенного пересчёта внутри WM_SIZE.
        Assert.DoesNotContain("Dispatcher.BeginInvoke", sizeBlock, StringComparison.Ordinal);
        Assert.DoesNotContain("RefreshFrameCornerRadius", sizeBlock, StringComparison.Ordinal);

        // Начало/конец перетаскивания размера: регион НЕ снимается (форма стабильна),
        // финальное применение — одно (через полный пересчёт), без дубля.
        Assert.Contains("private const int WmEnterSizeMove = 0x0231;", code, StringComparison.Ordinal);
        Assert.Contains("private const int WmExitSizeMove = 0x0232;", code, StringComparison.Ordinal);
        Assert.Contains("if (msg == WmEnterSizeMove)", code, StringComparison.Ordinal);
        Assert.Contains("if (msg == WmExitSizeMove)", code, StringComparison.Ordinal);
        Assert.Contains("RefreshFrameCornerRadius(window, \"resize-end\")", code, StringComparison.Ordinal);
        Assert.DoesNotContain("RemoveWindowRegion(window)", code, StringComparison.Ordinal);
        Assert.DoesNotContain("ResizeWindowRegion(window, redraw: true, force: true)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowChromeHelper_Wpf_ResizeUsesSingleRegionDiameter()
    {
        // Issue #206: диаметр региона для синхронного пересчёта берётся из единого
        // расчёта WindowSizeMath (сохранён в LastRegion), формула не дублируется;
        // ResizeWindowRegion вызывает ApplyWindowRegion с готовым решением региона.
        var code = NormalizeWhitespace(
            ReadProjectFile(Path.Combine("Workspace1C", "Views", "WindowChromeHelper.cs")));

        Assert.Contains("tracking.LastRegion = region;", code, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowRegion(window, hwnd, tracking.LastRegion, redraw, force);", code,
            StringComparison.Ordinal);
    }

    [Fact]
    public void WindowChromeHelper_Wpf_LogsRegionFields()
    {
        // По ZIP-диагностике (CM_THEMES, frame-corner) должно быть видно, что
        // регион применён и с каким радиусом/диаметром.
        var code = NormalizeWhitespace(
            ReadProjectFile(Path.Combine("Workspace1C", "Views", "WindowChromeHelper.cs")));

        Assert.Contains("regionApplied=", code, StringComparison.Ordinal);
        Assert.Contains("regionRadius=", code, StringComparison.Ordinal);
        Assert.Contains("regionDiameter=", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowChromeHelper_Wpf_MovesThemeBackgroundToContentHost()
    {
        // Страховка от «белых углов»: подложка темы переносится на контейнер
        // содержимого (обрезан по скруглению), а фон окна решает ЕДИНАЯ политика
        // WindowContentRoundingPolicy (issue #195, исправление 1.0.1.170): прозрачен
        // ТОЛЬКО там, где пиксели композитятся; в RDP/системной рамке/непрозрачном
        // режиме фон непрозрачен (= подложке), поэтому «заливок» за скруглением нет.
        var code = NormalizeWhitespace(
            ReadProjectFile(Path.Combine("Workspace1C", "Views", "WindowChromeHelper.cs")));

        Assert.Contains("if (GetContentBorder(window) is { } content)", code, StringComparison.Ordinal);
        Assert.Contains("content.Background = new SolidColorBrush(glassColor)", code, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(", code,
            StringComparison.Ordinal);
        Assert.Contains("remoteSession", code, StringComparison.Ordinal);
        Assert.Contains("? Colors.Transparent : glassColor", code, StringComparison.Ordinal);
    }

    // ===================== Source-гварды: Avalonia (fallback) =====================

    [Fact]
    public void Avalonia_Dialogs_DropRoundingWithoutTransparency()
    {
        // На Linux без прозрачности (X11 без композитора, виртуализация) скруглённая
        // подложка оставляла бы в углах непрозрачную заливку окна — «белые
        // треугольники». Fallback — прямые углы (вариант 7OH «убирать скругления»).
        var code = NormalizeWhitespace(
            ReadProjectFile(Path.Combine("Workspace1C", "Views", "ModalWindowBase.cs")));

        Assert.Contains("ShouldRenderOpaque ? 0 : WindowSizeMath.DefaultContentCornerRadius", code,
            StringComparison.Ordinal);
        Assert.Contains("CornerRadius = new CornerRadius(GlassCornerRadius)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_MainWindow_DropsRoundingWithoutTransparency()
    {
        // Главное окно Avalonia: тот же fallback — без прозрачности (системный
        // заголовок/непрозрачный режим) углы прямые, чтобы не было белых углов.
        var code = NormalizeWhitespace(
            ReadProjectFile(Path.Combine("Workspace1C", "Views", "MainWindow.Avalonia.cs")));

        Assert.Contains("_useSystemTitleBar || _opaqueWindow ? 0 : WindowSizeMath.DefaultContentCornerRadius", code,
            StringComparison.Ordinal);
        Assert.Contains("CornerRadius = new CornerRadius(GlassCornerRadius)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_RoundedClip_FollowsWindowResize()
    {
        // Issue #206, паритет WPF/Avalonia: на Linux регион HWND не используется —
        // скругление даёт managed-клип контейнера. Он ОБЯЗАН пересчитываться при
        // изменении размера окна (обновление RectangleGeometry по фактическим
        // Bounds), иначе клип «отстал» бы от размера — как регион HWND до правки.
        var main = NormalizeWhitespace(
            ReadProjectFile(Path.Combine("Workspace1C", "Views", "MainWindow.Avalonia.cs")));
        var dialog = NormalizeWhitespace(
            ReadProjectFile(Path.Combine("Workspace1C", "Views", "ModalWindowBase.cs")));

        Assert.Contains("glass.SizeChanged += (_, _) => UpdateGlassClip();", main, StringComparison.Ordinal);
        Assert.Contains("new RectangleGeometry(new Rect(size), radius, radius)", main, StringComparison.Ordinal);
        Assert.Contains("glass.SizeChanged += (_, _) => UpdateGlassClip();", dialog, StringComparison.Ordinal);
        Assert.Contains("new RectangleGeometry(new Rect(size), radius, radius)", dialog, StringComparison.Ordinal);
    }

    // ===================== Чистая политика — общая для платформ =====================

    [Fact]
    public void WindowSizeMath_ResolveWindowRegion_IsCrossPlatform()
    {
        // Политика региона — чистая логика без платформенных директив: покрывается
        // юнит-тестами и не зависит от UI-фреймворка.
        var code = ReadProjectFile(Path.Combine("Workspace1C", "Services", "WindowSizeMath.cs"));

        Assert.Contains("ResolveWindowRegion", code, StringComparison.Ordinal);
        Assert.DoesNotContain("#if WINDOWS", code, StringComparison.Ordinal);
    }
}
