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
    public void RemoteSession_ResolvesOwnContentRadiusAndAppliesRegion()
    {
        // RDP на Windows 11: композиция включена, ОС «скругляет окна», но состояние
        // DWM недоступно (dwmState=unknown). Системному скруглению НЕ доверяем —
        // рамка повторяет радиус собственного содержимого (10), регион HWND
        // применяется (диаметр 20 при DPI 1.0), иначе в углах остаётся заливка.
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
        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, frame.Radius);

        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy,
            RadiusDip: frame.Radius,
            FrameOptOut: false,
            DpiScale: 1.0));
        Assert.True(region.Apply);
        Assert.Equal(20, region.DiameterPixels);
    }

    [Fact]
    public void LocalSession_TrustsDwmRoundingAndSkipsRegion()
    {
        // Локальный сеанс (RemoteSession=false) сохраняет прежнее поведение 1.0.1.158:
        // доверяем системному скруглению DWM (policy=DwmRounded, радиус 8), регион HWND
        // не применяется — жёсткий SetWindowRgn резал сглаженную кромку.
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
    public void RemoteSession_DefaultFalse_KeepsExistingCallersBehavior()
    {
        // Новое поле RemoteSession имеет дефолт false: существующие вызовы (без него)
        // не меняют поведение — как локальный сеанс (DwmRounded, радиус 8).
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
    public void RemoteSession_DwmClaimsRounded_StillOwnContentRadius()
    {
        // Issue #195 (уточнение 1.0.1.161): даже если DWM формально сообщил скругление
        // (dwmState=rounded, osRounds=true), в RDP ему НЕ доверяем — политика уходит в
        // ContentRadius (радиус 10) и регион HWND. Иначе DWM скруглял бы окно по
        // системному радиусу 8 поверх нашей рамки 10 — «разные размеры скругления».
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
        Assert.Equal(WindowSizeMath.DefaultContentCornerRadius, frame.Radius);

        var region = WindowSizeMath.ResolveWindowRegion(new WindowSizeMath.WindowRegionInputs(
            Policy: frame.Policy, RadiusDip: frame.Radius, FrameOptOut: false, DpiScale: 1.0));
        Assert.True(region.Apply);
        Assert.Equal(20, region.DiameterPixels);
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
    public void SourceGuard_IsDwmRoundingExpected_ConsultsRemoteSession()
    {
        // Issue #195 (1.0.1.160): IsDwmRoundingExpected в RDP обязан вернуть false —
        // тогда OwnRoundingActive=true (backdrop off, прозрачный фон, регион HWND).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        int idx = helper.IndexOf(
            "public static bool IsDwmRoundingExpected(Window window)", StringComparison.Ordinal);
        Assert.True(idx >= 0, "IsDwmRoundingExpected не найден в WindowChromeHelper.cs");

        int next = helper.IndexOf("public static ", idx + 10, StringComparison.Ordinal);
        string body = next > idx ? helper[idx..next] : helper[idx..];
        Assert.Contains("RemoteSessionDetector.IsRemoteSession()", body, StringComparison.Ordinal);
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
        // один и тот же (единая переменная radius), поэтому нет «разных размеров».
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains("frame.CornerRadius = new CornerRadius(radius);", helper, StringComparison.Ordinal);
        Assert.Contains("content.CornerRadius = new CornerRadius(radius);", helper, StringComparison.Ordinal);
        Assert.Contains("bar.CornerRadius = new CornerRadius(radius, radius, 0, 0);", helper, StringComparison.Ordinal);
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
}
