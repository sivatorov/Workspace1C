using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195 «Края окна 2» (подзадача цикла 1.0.1.161): в удалённом сеансе (RDP) на
/// Windows 11 DWM формально «обещает» скругление (build ≥ 22000, композиция включена),
/// но фактически окно не клипует. Из-за этого оставались непрозрачная подложка темы в
/// четырёх углах («заливка») и расхождение радиусов рамки/содержимого («разные размеры
/// скругления»).
/// <para>
/// Корневая причина повторного дефекта (1.0.1.160 не помогло в RDP): детекция сеанса по
/// одному <c>SM_REMOTESESSION</c> ненадёжна — значение кэшируется на время жизни
/// процесса, поэтому подключение по RDP ПОСЛЕ локального старта приложения не
/// распознавалось, и ветка собственного скругления не активировалась (окно оставалось с
/// непрозрачной подложкой в углах). Уточнение 1.0.1.161: динамическая проверка протокола
/// сеанса <c>WTSQuerySessionInformation(WTSClientProtocolType)</c>, плюс синхронизация
/// состояния DWM (<c>ApplyCornerPreference</c>/<c>ApplySystemBackdrop</c>) при каждом
/// пересчёте радиуса — DWM не рисует своё скругление поверх нашего.
/// </para>
/// <para>
/// Единый детектор <see cref="RemoteSessionDetector"/>; чистая политика
/// <see cref="WindowSizeMath.ResolveFrameCornerRadius"/> при <c>RemoteSession=true</c> не
/// доверяет DWM и уходит в <see cref="WindowSizeMath.FrameCornerPolicy.ContentRadius"/>
/// (радиус содержимого 10), а <c>WindowChromeHelper.IsDwmRoundingExpected</c> возвращает
/// <c>false</c> — включается собственное скругление (регион HWND, backdrop off,
/// прозрачный фон), радиус рамки, содержимого, полосы заголовка и клипа совпадает.
/// Версия не менялась.
/// </para>
/// </summary>
public sealed class Issue195RdpRoundingTests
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

    // ===================== Чистая политика: RDP не доверяет DWM =====================

    [Fact]
    public void RemoteSession_UnknownDwm_OwnRounded_UnifiedSystemRadius_AppliesRegion()
    {
        // Issue #195-A/-D (1.0.2.8): правило физического клипа. В удалённом сеансе
        // состояние DWM недостоверно — форму задаёт регион HWND (policy=ContentRadius),
        // даже если ОС «обещает» скругление (Win11, композиция включена). Радиус
        // унифицирован с системным (8), чтобы best-effort DWMWCP_ROUND совпал с аркой
        // региона (нет «белой полосы»/рассинхрона).
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: 8,
            RemoteSession: true));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, frame.Policy);
        Assert.Equal(8, frame.Radius);

        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy,
            RadiusDip: frame.Radius,
            FrameOptOut: false,
            DpiScale: 1.0));
        Assert.True(region.Apply);
        Assert.Equal(16, region.DiameterPixels);
    }

    [Fact]
    public void RemoteSession_DwmDoNotRound_OwnRounded_AppliesRegion()
    {
        // Issue #195-A/-D (1.0.2.8): RDP, DWM фактически НЕ скругляет — форму задаёт
        // регион HWND (policy=ContentRadius). На Windows 11 с композицией радиус
        // унифицирован с системным (8): диаметр региона 16 при DPI 1.0, арка региона
        // совпадает с best-effort DWMWCP_ROUND (нет «белой полосы»), в углах нет заливки.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true,
            DwmRounded: false,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: 8,
            RemoteSession: true));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, frame.Policy);
        Assert.Equal(8, frame.Radius);

        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy, RadiusDip: frame.Radius, FrameOptOut: false, DpiScale: 1.0));
        Assert.True(region.Apply);
        Assert.Equal(16, region.DiameterPixels);
    }

    [Fact]
    public void RemoteSession_Win10_OwnRounded_ContentRadius_AppliesRegion()
    {
        // Issue #195-A (1.0.2.8): RDP на Windows 10 (ОС окна не скругляет) — радиус
        // региона берётся из содержимого (10), регион применяется (диаметр 20), DWM
        // получает DWMWCP_DONOTROUND (нет второго арка). Кромка физически обрезана.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: false,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: 8,
            RemoteSession: true));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, frame.Policy);
        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, frame.Radius);

        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy, RadiusDip: frame.Radius, FrameOptOut: false, DpiScale: 1.0));
        Assert.True(region.Apply);
        Assert.Equal(20, region.DiameterPixels);
    }

    [Fact]
    public void LocalSession_DwmRounded_NoRegion()
    {
        // Issue #195/#206 (1.0.2.5): локально (Win11 + композиция, не RDP) форму окна
        // даёт DWM — рамка следует системному радиусу (8), регион HWND НЕ применяется
        // (жёсткий SetWindowRgn резал бы сглаженную кромку и ломал системную тень).
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: 8,
            RemoteSession: false));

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
    public void LocalSession_DefaultFalse_UsesDwmRadius()
    {
        // Issue #195/#206 (1.0.2.5): при RemoteSession=false (локально) и ОС Windows 11
        // с композицией политика доверяет DWM — системный радиус 8, policy=DwmRounded.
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
    }

    [Fact]
    public void RemoteSession_Maximized_StraightCorners()
    {
        // Развёрнутое окно — прямые углы и в RDP: скругление и регион не нужны.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: true,
            Maximized: true,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: 8,
            RemoteSession: true));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.Maximized, frame.Policy);
        Assert.Equal(0, frame.Radius);
        Assert.False(WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy, RadiusDip: frame.Radius, FrameOptOut: false, DpiScale: 1.0)).Apply);
    }

    [Fact]
    public void RemoteSession_DwmRounded_StillOwnRounded_AppliesRegion()
    {
        // Issue #195-A (1.0.2.8): в удалённом сеансе фактическое DWMWCS_ROUNDED НЕ делает
        // DWM авторитетом формы — клиент RDP не клипует окно по системному скруглению,
        // поэтому форму задаёт регион HWND (policy=ContentRadius). Радиус унифицирован с
        // системным (8), регион применяется (диаметр 16) — нет «заливки» (X1/X2/X3).
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true,
            DwmRounded: true,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius,
            SystemRadius: 8,
            RemoteSession: true));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, frame.Policy);
        Assert.Equal(8, frame.Radius);

        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy, RadiusDip: frame.Radius, FrameOptOut: false, DpiScale: 1.0));
        Assert.True(region.Apply);
        Assert.Equal(16, region.DiameterPixels);
    }

    [Theory]
    [InlineData(1.0, 20)]
    [InlineData(1.25, 25)]
    [InlineData(1.5, 30)]
    [InlineData(2.0, 40)]
    public void RemoteSession_RegionDiameterMatchesContentRadiusAtDpi(double scale, int expectedDiameter)
    {
        // Issue #195 (H2): кромка GDI-региона согласована с радиусом содержимого по DPI —
        // diameter = ceil(radius × scale × 2), т.е. угловой радиус региона (diameter/2)
        // в физических пикселях точно соответствует радиусу клипа/рамки (radius DIP).
        // Поэтому кромка региона и WPF-рамки совпадают, а не дают «разные размеры».
        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
            RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
            FrameOptOut: false,
            DpiScale: scale));

        Assert.True(region.Apply);
        Assert.Equal(expectedDiameter, region.DiameterPixels);
        Assert.Equal(
            WindowSizeMath.DefaultContentCornerRadius,
            region.DiameterPixels / 2.0 / scale,
            precision: 6);
    }

    [Fact]
    public void RemoteSession_WithoutOwnRounding_StraightCorners()
    {
        // В RDP, но окно не рисует собственного скругления (contentRadius=0) — углы
        // прямые: не «угадываем» скругление там, где его нет.
        var frame = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: false,
            DwmRounded: false,
            WindowShown: true,
            Maximized: false,
            CompositionEnabled: true,
            OsRoundsWindows: true,
            ContentCornerRadius: 0,
            SystemRadius: 8,
            RemoteSession: true));

        Assert.Equal(WindowSizeMath.FrameCornerPolicy.CompositionOff, frame.Policy);
        Assert.Equal(0, frame.Radius);
    }

    // ===================== Source-гварды: единый детектор и передача RemoteSession =====================

    [Fact]
    public void SourceGuard_IsDwmRoundingExpected_NoRemoteSessionVeto()
    {
        // Issue #195-A (1.0.2.7): безусловный запрет DWM-скругления в RDP УБРАН —
        // IsDwmRoundingExpected больше не возвращает false по RemoteSession, а решает
        // по фактическому состоянию DWM (DWMWCS_ROUNDED) показанного окна.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        int idx = helper.IndexOf(
            "public static bool IsDwmRoundingExpected(Window window)", StringComparison.Ordinal);
        Assert.True(idx >= 0, "IsDwmRoundingExpected не найден в WindowChromeHelper.cs");

        int next = helper.IndexOf("public static ", idx + 10, StringComparison.Ordinal);
        string body = next > idx ? helper[idx..next] : helper[idx..];
        Assert.DoesNotContain("RemoteSessionDetector.IsRemoteSession()", body, StringComparison.Ordinal);
        Assert.Contains("TryReadDwmCornerState(hwnd, out bool rounded, out _)", body, StringComparison.Ordinal);
        Assert.Contains("return rounded;", body, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_FrameRoundingInputs_CarriesRemoteSession()
    {
        // Issue #195 (1.0.1.160): в построении FrameRoundingInputs
        // (WindowChromeHelper.ApplyFrameCornerRadius) передаётся RemoteSession.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        int idx = helper.IndexOf("new WindowSizeMath.FrameRoundingInputs(", StringComparison.Ordinal);
        Assert.True(idx >= 0, "FrameRoundingInputs не найден в WindowChromeHelper.cs");

        int end = helper.IndexOf(
            "RemoteSession: RemoteSessionDetector.IsRemoteSession()", idx, StringComparison.Ordinal);
        Assert.True(end > idx,
            "RemoteSession не передаётся в FrameRoundingInputs (WindowChromeHelper.ApplyFrameCornerRadius)");
    }

    [Fact]
    public void SourceGuard_FrameContentAndTitleBar_ShareSameRadius()
    {
        // Issue #195 (1.0.1.160): в RDP радиус рамки, содержимого и полосы заголовка —
        // один и тот же (единая переменная layerRadius), поэтому нет «разных размеров».
        // Issue #195/#206 (1.0.2.3): CornerRadius и Clip каждого слоя задаются ВМЕСТЕ
        // единым помощником ApplyLayerRounding (контейнер — нижние углы, шапка — верхние).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        // Issue #195/#206 (1.0.2.4): WPF-клипы по контуру окна убраны — форму окна
        // задаёт единый регион HWND (один радиус, нет рассинхрона слоёв).
        Assert.DoesNotContain("ApplyLayerRounding(frame, layerRadius,", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyLayerRounding(content, layerRadius,", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyLayerRounding(bar, layerRadius,", helper, StringComparison.Ordinal);
        // Issue #195-X5 (1.0.2.11): регион — из единого помощника развязки рамки/региона.
        Assert.Contains("ResolveOwnRoundedGeometry(", helper, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MainWindow.Avalonia.cs")]
    [InlineData("ModalWindowBase.cs")]
    public void SourceGuard_BothPlatforms_UseSharedRemoteSessionDetector(string file)
    {
        // Issue #195 (1.0.1.160): обе платформы (WPF через WindowChromeHelper и
        // Avalonia-окна) используют один детектор вместо хардкода RemoteSession: false.
        var code = ReadProjectFile("Workspace1C", "Views", file);
        Assert.Contains("RemoteSessionDetector.IsRemoteSession()", code, StringComparison.Ordinal);
        Assert.DoesNotContain("RemoteSession: false", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_RemoteSessionDetector_UsesSmRemoteSession()
    {
        // Issue #195 (1.0.1.160): детектор — SM_REMOTESESSION (GetSystemMetrics(0x1000))
        // под #if WINDOWS, публичный IsRemoteSession() без исключений.
        var code = ReadProjectFile("Workspace1C", "Services", "RemoteSessionDetector.cs");
        Assert.Contains("public static bool IsRemoteSession()", code, StringComparison.Ordinal);
        Assert.Contains("SM_REMOTESESSION", code, StringComparison.Ordinal);
        Assert.Contains("0x1000", code, StringComparison.Ordinal);
        Assert.Contains("GetSystemMetrics", code, StringComparison.Ordinal);
        Assert.Contains("#if WINDOWS", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_FrameCorner_SyncsDwmRoundingAndBackdrop()
    {
        // Issue #195 (уточнение 1.0.1.161): при КАЖДОМ пересчёте радиуса
        // ApplyFrameCornerRadius синхронизирует состояние DWM — снимает системное
        // скругление (ApplyCornerPreference) и подложку (ApplySystemBackdrop). Иначе
        // после смены OwnRoundingActive/RemoteSession DWM оставался бы в прежнем режиме
        // и скруглял окно сам (радиус 8) поверх нашей рамки 10 (H1).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        int idx = helper.IndexOf(
            "private static void ApplyFrameCornerRadius(Window window, string reason)",
            StringComparison.Ordinal);
        Assert.True(idx >= 0, "ApplyFrameCornerRadius(window, reason) не найден");
        int next = helper.IndexOf("private static bool ApplyWindowRegion(", idx, StringComparison.Ordinal);
        Assert.True(next > idx, "Не найден конец ApplyFrameCornerRadius");
        string body = helper[idx..next];

        Assert.Contains("ApplyCornerPreference(window);", body, StringComparison.Ordinal);
        Assert.Contains("ApplySystemBackdrop(window);", body, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_RemoteSessionDetector_UsesDynamicProtocolCheck()
    {
        // Issue #195 (уточнение 1.0.1.161): детектор дополнительно проверяет фактический
        // протокол сеанса (WTSQuerySessionInformation/WTSClientProtocolType). Иначе
        // подключение по RDP ПОСЛЕ локального старта приложения (SM_REMOTESESSION
        // закэширован как 0) не активировало бы ветку собственного скругления.
        var code = ReadProjectFile("Workspace1C", "Services", "RemoteSessionDetector.cs");
        Assert.Contains("WTSQuerySessionInformation", code, StringComparison.Ordinal);
        Assert.Contains("WTSClientProtocolType", code, StringComparison.Ordinal);
        Assert.Contains("IsRemoteSession(out string reason)", code, StringComparison.Ordinal);

        // Признак удалённого сеанса пишется в журнал frame-corner (remoteReason=…).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("remoteReason={remoteReason}", helper, StringComparison.Ordinal);
    }

    [Fact]
    public void RemoteSessionDetector_WithReason_DoesNotThrow()
    {
        // Детектор с причиной не бросает исключений и всегда возвращает непустую
        // причину (для журнала): на локальной машине — local/non-windows, в RDP — признак.
        var ex = Record.Exception(() =>
        {
            var remote = RemoteSessionDetector.IsRemoteSession(out var reason);
            Assert.False(string.IsNullOrWhiteSpace(reason));
            _ = remote;
        });
        Assert.Null(ex);
    }

    [Fact]
    public void RemoteSessionDetector_DoesNotThrow()
    {
        // Детектор не бросает исключений: на локальной машине/не-Windows возвращает
        // false, в RDP — true; тест фиксирует только отсутствие исключения.
        var ex = Record.Exception(() => RemoteSessionDetector.IsRemoteSession());
        Assert.Null(ex);
    }

    // ============ Единая политика радиуса содержимого (главное и дочерние окна) ============

    [Fact]
    public void ContentRoundingPolicy_MainAndChildShareSameRadius()
    {
        // Issue #195: единый источник радиуса содержимого для главного и дочерних
        // окон (WindowContentRoundingPolicy.ResolveRadius) — оба получают один и тот
        // же радиус, поэтому главное окно не может быть «с углом», а дочерние —
        // со скруглением.
        Assert.Equal(
            WindowSizeMath.DefaultContentCornerRadius,
            WindowContentRoundingPolicy.ResolveRadius(
                ownChrome: true, systemFrame: false, opaqueMode: false, maximized: false));
    }

    [Theory]
    [InlineData(false, false, false, false)]   // нет собственного каркаса
    [InlineData(true, true, false, false)]     // системная рамка
    [InlineData(true, false, true, false)]     // непрозрачный режим (X11 без композитора)
    [InlineData(true, false, false, true)]     // развёрнутое окно
    public void ContentRoundingPolicy_StraightCorners_WhenNotOwnChrome(
        bool ownChrome, bool systemFrame, bool opaqueMode, bool maximized)
    {
        // Прямые углы: нет своего каркаса, системная рамка, непрозрачный режим
        // (X11 без композитора/виртуализация) или развёрнутое окно — единое решение
        // обеих платформ.
        Assert.Equal(0, WindowContentRoundingPolicy.ResolveRadius(
            ownChrome, systemFrame, opaqueMode, maximized));
    }

    [Fact]
    public void ContentRoundingPolicy_TransparentBackgroundOutsideRounding()
    {
        // Issue #195/#206 (1.0.2.3): WPF-окно не многослойное — фон окна всегда
        // непрозрачен (композитор прозрачность не гарантирует). Прозрачность допустима
        // только там, где её гарантирует композитор (compositorGuaranteesTransparency: true).
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius));
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(0));
        Assert.True(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius,
            remoteSession: false, systemFrame: false, opaqueMode: false,
            compositorGuaranteesTransparency: true));
    }

    [Fact]
    public void RemoteSession_WindowBackgroundOpaqueWhenRounded()
    {
        // Issue #195 (H1/H3, исправление регресса 1.0.1.169): в удалённом сеансе (RDP)
        // фон окна НЕ прозрачный, пока рисуется собственное скругление. Прозрачные
        // пиксели в RDP не композитятся и дают «заливку» за скруглением (чёрную у
        // главного окна — H1, белую у дочернего — H3).
        // Issue #195/#206 (1.0.2.3): прозрачность допустима только при гарантии
        // композитора (Avalonia/Wayland); локально в WPF фон тоже непрозрачен.
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius, remoteSession: true));
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius, remoteSession: false));
        Assert.True(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius, remoteSession: false,
            systemFrame: false, opaqueMode: false, compositorGuaranteesTransparency: true));
        // При прямых углах фон прозрачным быть не обязан.
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            0, remoteSession: false));
    }

    [Fact]
    public void SourceGuard_RemoteSession_KeepsWindowBackgroundOpaque()
    {
        // Issue #195 (H1/H3): все ветки прозрачности фона окна (WPF ApplyGlassBackground
        // и обе Avalonia-ветки — главное окно и диалоги) решают по ЕДИНОЙ политике с
        // полным набором флагов среды (remoteSession/systemFrame/opaqueMode). В RDP фон
        // остаётся непрозрачным. Раньше после вызова политики стояло безусловное
        // `desired = Colors.Transparent;` — оно перебивало политику и возвращало
        // «заливку» за скруглением у подчинённых окон (регресс 1.0.1.169).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        int idx = helper.IndexOf(
            "private static void ApplyGlassBackground(Window window)", StringComparison.Ordinal);
        Assert.True(idx >= 0, "ApplyGlassBackground не найден");
        int next = helper.IndexOf("private static bool OwnRoundingActive(", idx, StringComparison.Ordinal);
        Assert.True(next > idx, "Не найден конец ApplyGlassBackground");
        string body = helper[idx..next];
        Assert.Contains("RemoteSessionDetector.IsRemoteSession()", body, StringComparison.Ordinal);
        Assert.Contains("ShouldWindowBackgroundBeTransparent(", body, StringComparison.Ordinal);
        // Фон не перебивается безусловным Transparent после вызова политики (H3).
        Assert.DoesNotContain("desired = Colors.Transparent;", body, StringComparison.Ordinal);

        var mainAvalonia = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var modalAvalonia = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");
        // Сравниваем без пробелов/переносов: не зависим от отступов и CRLF/LF.
        static string Squash(string s) =>
            new string(s.Where(ch => !char.IsWhiteSpace(ch)).ToArray());
        const string call =
            "ShouldWindowBackgroundBeTransparent(GlassCornerRadius,RemoteSessionDetector.IsRemoteSession(),";
        Assert.Contains(Squash(call), Squash(mainAvalonia), StringComparison.Ordinal);
        Assert.Contains(Squash(call), Squash(modalAvalonia), StringComparison.Ordinal);

        // Решение политики: в RDP непрозрачно, а прозрачно — только при гарантии
        // композитора (Avalonia/Wayland); локально в WPF фон тоже непрозрачен.
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius, remoteSession: true));
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius, remoteSession: false));
        Assert.True(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius, remoteSession: false,
            systemFrame: false, opaqueMode: false, compositorGuaranteesTransparency: true));
    }

    [Fact]
    public void ContentRoundingPolicy_OutermostLayerClippedAtSameRadius()
    {
        // Issue #195: самый внешний непрозрачный слой клипуется по скруглённому контуру
        // тем же радиусом, что и рамка/содержимое, и не клипуется в maximized/при
        // прямых углах.
        Assert.True(WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(
            WindowSizeMath.DefaultContentCornerRadius, maximized: false));
        Assert.False(WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(
            WindowSizeMath.DefaultContentCornerRadius, maximized: true));
        Assert.False(WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(0, maximized: false));
    }

    // ===================== Source-гварды: единое решение в WPF =====================

    [Fact]
    public void SourceGuard_OwnRounding_UsesStableChromePredicate()
    {
        // Issue #195: «своё скруглённое содержимое» определяется устойчивым признаком
        // HasOwnRoundedChrome (рамка/контейнер/корневой контейнер), а не моментом
        // регистрации ContentRoot — иначе главное окно в RDP могло получить
        // contentRadius=0 и стать «с углом», как дочерние со скруглением.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("HasOwnRoundedChrome", helper, StringComparison.Ordinal);
        Assert.Contains("double contentRadius = HasOwnRoundedChrome(window) ? FrameContentCornerRadius : 0;",
            helper, StringComparison.Ordinal);
        Assert.DoesNotContain("contentRadius <= 0 && GetContentRoot(window) is not null",
            helper, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_OwnRounding_SuppressesDwmGlassFrame()
    {
        // Issue #195: при собственном скруглении расширенная «стеклянная» рамка DWM
        // снимается (GlassFrameThickness=0) — DWM не рисует белое ребро/подложку за
        // нашим скруглением (в RDP DWM окно не клипует).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("ApplyGlassFrameThicknessForRounding", helper, StringComparison.Ordinal);
        // Issue #195/#206 (1.0.2.4): расширенная стеклянная рамка выключена ВСЕГДА.
        Assert.Contains("double desired = 0;", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("ownRounding ? 0 : -1", helper, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_MainWindow_HeaderSharesFrameRadius()
    {
        // Issue #195: шапке главного окна передаётся тот же радиус верхних углов, что
        // рамке и содержимому (TitleBarBorder передаётся в AttachFrameCornerTracking) —
        // «рамка, шапка и содержимое используют один радиус».
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("AttachFrameCornerTracking(this, WindowFrameBorder, TitleBarBorder)",
            code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_MainWindow_OpaqueSurfaceOnOwnRounding()
    {
        // Issue #195: при собственном скруглении подложка главного окна непрозрачна
        // (полупрозрачный слой поверх непрокомпозированного белого фона давал светлый
        // «белый артефакт» в углах); фон окна при этом прозрачный, подложка — на
        // корневом контейнере, обрезанном по скруглению.
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("|| OwnContentRoundingActive", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_OwnRounding_NotifiesModeChange()
    {
        // Issue #195: смена режима «своё скругление ↔ системное DWM» сообщается окну
        // (OnOwnRoundingChanged), чтобы оно переключило подложку (вход/выход из RDP),
        // и подложка не осталась в прежнем режиме.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("OnOwnRoundingChanged", helper, StringComparison.Ordinal);
        Assert.Contains("tracking.OnOwnRoundingChanged?.Invoke();", helper, StringComparison.Ordinal);
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        Assert.Contains("AttachOwnContentRounding(this, RootContentHost, ApplyGlassBackground)",
            code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_FrameCorner_LogsRoundingSourceAndGlassFrame()
    {
        // Issue #195: журнал frame-corner показывает источник скругления
        // (roundingSource) и толщину «стеклянной» рамки (glassFrame) — по ним видно,
        // что при своём скруглении расширенная рамка снята (glassFrame=0).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("roundingSource={DescribeRoundingSource(policy)}", helper, StringComparison.Ordinal);
        Assert.Contains("glassFrame={DescribeGlassFrame(window)}", helper, StringComparison.Ordinal);
    }

    // ===================== Source-гварды: паритет платформ =====================

    [Theory]
    [InlineData("MainWindow.Avalonia.cs")]
    [InlineData("ModalWindowBase.cs")]
    public void SourceGuard_Avalonia_UsesSharedRadiusConstantAndClipPolicy(string file)
    {
        // Issue #195: Avalonia-слой использует ту же общую константу радиуса содержимого,
        // что и WPF (WindowSizeMath.DefaultContentCornerRadius), и общий предикат клипа
        // (WindowContentRoundingPolicy.ShouldClipContent) — паритет платформ.
        var code = ReadProjectFile("Workspace1C", "Views", file);
        Assert.Contains("WindowSizeMath.DefaultContentCornerRadius", code, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ShouldClipContent(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_RemoteSessionDetector_SupportsForcedOverride()
    {
        // Issue #195 (диагностика): детектор поддерживает принудительный режим
        // (WS1C_FORCE_REMOTE_SESSION) для локального воспроизведения RDP-ветки и
        // записи признака в журнал frame-corner (remoteReason=forced-remote).
        var code = ReadProjectFile("Workspace1C", "Services", "RemoteSessionDetector.cs");
        Assert.Contains("WS1C_FORCE_REMOTE_SESSION", code, StringComparison.Ordinal);
        Assert.Contains("forced-remote", code, StringComparison.Ordinal);
    }

    // ===================== Единый радиус и углы слоёв (issue #195, 1.0.1.166) =====================

    [Fact]
    public void CornerPolicy_HeaderRoundsTop_ContentRoundsBottom_OutermostAll()
    {
        // Issue #195 (H2/H3, 1.0.1.166): шапка скругляет ТОЛЬКО верхние углы,
        // содержимое — ТОЛЬКО нижние, самый внешний непрозрачный слой — все четыре
        // (контур рамки). Именно это убирает «двойное скругление внизу заголовка» (H2)
        // и «белую заливку за границей» (H3): каждый слой скругляет ровно свои углы.
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.Top,
            WindowContentRoundingPolicy.ResolveLayerCorners(
                WindowContentRoundingPolicy.WindowRoundingLayer.Header));
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.Bottom,
            WindowContentRoundingPolicy.ResolveLayerCorners(
                WindowContentRoundingPolicy.WindowRoundingLayer.Content));
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.All,
            WindowContentRoundingPolicy.ResolveLayerCorners(
                WindowContentRoundingPolicy.WindowRoundingLayer.Outermost));
    }

    [Fact]
    public void CornerPolicy_HeaderCorners_ContainOnlyTopFlags()
    {
        // Флаги верхних углов содержат ровно верхние, а не нижние — гарантия, что низ
        // заголовка не скругляется.
        var top = WindowContentRoundingPolicy.ResolveLayerCorners(
            WindowContentRoundingPolicy.WindowRoundingLayer.Header);
        Assert.True(top.HasFlag(WindowContentRoundingPolicy.RoundedCorners.TopLeft));
        Assert.True(top.HasFlag(WindowContentRoundingPolicy.RoundedCorners.TopRight));
        Assert.False(top.HasFlag(WindowContentRoundingPolicy.RoundedCorners.BottomLeft));
        Assert.False(top.HasFlag(WindowContentRoundingPolicy.RoundedCorners.BottomRight));
    }

    [Fact]
    public void ClipCorners_OwnRoundingAll_StraightCornersNone()
    {
        // Issue #195 (H4): клип внешнего слоя скругляет все четыре угла контура рамки,
        // пока окно рисует собственное скругление (радиус > 0) и не развёрнуто; в
        // maximized/при прямых углах клип прямоугольный (None).
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.All,
            WindowContentRoundingPolicy.ResolveClipCorners(
                WindowSizeMath.DefaultContentCornerRadius, maximized: false));
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.None,
            WindowContentRoundingPolicy.ResolveClipCorners(
                WindowSizeMath.DefaultContentCornerRadius, maximized: true));
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.None,
            WindowContentRoundingPolicy.ResolveClipCorners(0, maximized: false));
    }

    [Fact]
    public void CornerPolicy_TopAndBottomFlags_ComposeAll()
    {
        // Top | Bottom == All — единый контур рамки собирается из верхних и нижних углов.
        Assert.Equal(
            WindowContentRoundingPolicy.RoundedCorners.All,
            WindowContentRoundingPolicy.RoundedCorners.Top | WindowContentRoundingPolicy.RoundedCorners.Bottom);
    }

    // ====== Issue #195 (1.0.1.167): единый радиус главное/диалог/окно обновления ======

    [Fact]
    public void SingleRadius_MainChildAndUpdateWindow_AllTen()
    {
        // Issue #195 (H3): главное окно, дочерние диалоги и окно обновления используют
        // ОДИН радиус (10). Окно обновления больше не зашито жёстко CornerRadius="12",
        // а берёт радиус из общего ресурса — «разные размеры скруглений» устранены.
        Assert.Equal(10, WindowSizeMath.DefaultContentCornerRadius);
        Assert.Equal(
            WindowSizeMath.DefaultContentCornerRadius,
            WindowContentRoundingPolicy.ResolveRadius(
                ownChrome: true, systemFrame: false, opaqueMode: false, maximized: false));

        var updateXaml = ReadProjectFile("Workspace1C", "Services", "UpdateAvailableWindow.xaml");
        Assert.DoesNotContain("CornerRadius=\"12\"", updateXaml, StringComparison.Ordinal);
        Assert.Contains("WindowContentCornerRadius", updateXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void RegionCornerRadius_EqualsClipRadius_AtStandardDpi()
    {
        // Issue #195: угловой радиус региона HWND (diameter/2 в физических пикселях,
        // приведённый к DIP) совпадает с радиусом WPF-клипа/рамки (radius DIP) — регион
        // и клип дают один и тот же контур, а не «разные размеры скруглений». Проверяем
        // на стандартных масштабах, где diameter = ceil(radius × scale × 2) — целое.
        foreach (var scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.0 })
        {
            var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
                Policy: WindowSizeMath.FrameCornerPolicy.ContentRadius,
                RadiusDip: WindowSizeMath.DefaultContentCornerRadius,
                FrameOptOut: false,
                DpiScale: scale));
            Assert.True(region.Apply);
            Assert.Equal(
                WindowSizeMath.DefaultContentCornerRadius,
                region.DiameterPixels / 2.0 / scale,
                precision: 6);
        }
    }

    // ========== Issue #195-C/-D/-E (1.0.2.6): рамка/шапка — производные авторитета ==========

    [Fact]
    public void SourceGuard_TitleBarNotSoftwareRounded_FrameHiddenInSystem()
    {
        // Issue #195-C/-E (1.0.2.6): полоса заголовка не скругляется в software
        // (CornerRadius=0) — нет двойного скругления внизу шапки (H2/D); в System-режиме
        // (DwmRounded) собственная рамка скрыта — ребро/тень рисует DWM (лечит B/C/E
        // локально). В OwnRegion рамка видима и следует радиусу региона (C/E в RDP).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("bar.CornerRadius = new CornerRadius(0);", helper, StringComparison.Ordinal);
        Assert.Contains("? Visibility.Collapsed", helper, StringComparison.Ordinal);
        Assert.Contains("mode == WindowBackdropMode.DwmRounded", helper, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerCornerRadius(window, mode, frameRadius);", helper, StringComparison.Ordinal);
        // Инсет штриха убран — рамка строго внутри формы (не «меньше на пиксель»).
        Assert.DoesNotContain("private const double FrameStrokeInset", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("new Thickness(FrameStrokeInset)", helper, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuard_ResolveBackdropMode_PassesWindowShownGate()
    {
        // Issue #195-A (1.0.2.6): единый решатель режима получает гейт WindowShown —
        // до показа окна DwmDoNotRound игнорируется (нет «прямых углов на первом кадре»).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("WindowShown: shown", helper, StringComparison.Ordinal);
        Assert.Contains("DwmDoNotRound: stateKnown && !dwmRounded", helper, StringComparison.Ordinal);
    }
}
