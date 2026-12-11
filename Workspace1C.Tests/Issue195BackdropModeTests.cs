using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195 «Края окна 2» / #206 «Заливка поплыла» (цикл 1.0.2.3): стражи единого
/// «авторитета» скругления и фона на окно:
/// <list type="bullet">
/// <item>чистая политика режима окна <see cref="WindowBackdropModePolicy"/>
/// (<c>DwmRounded</c>/<c>OwnRounded</c>/<c>Square</c>) — матрица сред §3 дизайна;</item>
/// <item>единая точка применения режима <c>ApplyBackdropMode</c>;</item>
/// <item>единый помощник скругления слоя <c>ApplyLayerRounding</c> (CornerRadius и Clip
/// вместе из одного набора углов — H2);</item>
/// <item>регион с перерисовкой на ресайзе (#206).</item>
/// </list>
/// </summary>
public sealed class Issue195BackdropModeTests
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

    private static string ExtractBetween(string source, string startAnchor, string endAnchor)
    {
        int start = source.IndexOf(startAnchor, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Не найден якорь начала: {startAnchor}");
        int end = source.IndexOf(endAnchor, start, StringComparison.Ordinal);
        Assert.True(end > start, $"Не найден якорь конца: {endAnchor}");
        return source[start..end];
    }

    private static WindowBackdropModePolicy.Inputs Inputs(
        bool composition = true, bool remote = false, bool osRounds = true,
        bool maximized = false, bool systemFrame = false, bool optOut = false,
        bool doNotRound = false, bool ownChrome = true, bool shown = true) =>
        new(CompositionEnabled: composition, RemoteSession: remote, OsRoundsWindows: osRounds,
            Maximized: maximized, SystemFrame: systemFrame, FrameOptOut: optOut,
            DwmDoNotRound: doNotRound, HasOwnChrome: ownChrome, WindowShown: shown);

    // ===================== Матрица сред (§3): ровно один режим =====================

    [Fact]
    public void Resolve_LocalWindows11_DwmRounded_RegionNotNeeded()
    {
        // Issue #195/#206 (1.0.2.6): на локальной Windows 11 с композицией форму даёт
        // DWM (антиалиасинг + системное ребро) — регион HWND не нужен, фон непрозрачен,
        // системный backdrop выключен (нет прямоугольного слоя за скруглением — H1/F).
        var mode = WindowBackdropModePolicy.Resolve(Inputs());

        Assert.Equal(WindowBackdropMode.DwmRounded, mode);
        Assert.False(WindowBackdropModePolicy.AllowsSystemBackdrop(mode));
        Assert.False(WindowBackdropModePolicy.RequiresWindowRegion(mode));
        Assert.True(WindowBackdropModePolicy.RequiresOpaqueWindowBackground(mode));
    }

    [Fact]
    public void Resolve_BeforeShow_IgnoresDwmDoNotRound()
    {
        // Issue #195-A (1.0.2.6): до показа окна состояние DWM недостоверно (часто
        // DWMWCS_DO_NOT_ROUND у невидимого окна) — DwmDoNotRound НЕ учитывается, локально
        // Windows 11 даёт DwmRounded (нет «прямых углов на первом кадре», лечит A).
        var beforeShow = WindowBackdropModePolicy.Resolve(Inputs(doNotRound: true, shown: false));
        Assert.Equal(WindowBackdropMode.DwmRounded, beforeShow);

        // Показанное окно с DWM «не скруглять» — OwnRounded (форму задаёт регион).
        var shown = WindowBackdropModePolicy.Resolve(Inputs(doNotRound: true, shown: true));
        Assert.Equal(WindowBackdropMode.OwnRounded, shown);
    }

    [Fact]
    public void AllowsSystemBackdrop_AlwaysFalse()
    {
        // Issue #195-C (1.0.2.6): системный backdrop выключен во ВСЕХ режимах — фон окна
        // WPF непрозрачен, а прямоугольный слой DWM за скруглением давал «закраску».
        Assert.False(WindowBackdropModePolicy.AllowsSystemBackdrop(WindowBackdropMode.DwmRounded));
        Assert.False(WindowBackdropModePolicy.AllowsSystemBackdrop(WindowBackdropMode.OwnRounded));
        Assert.False(WindowBackdropModePolicy.AllowsSystemBackdrop(WindowBackdropMode.Square));
    }

    [Fact]
    public void Resolve_RemoteSession_OwnRounded_RegionRequired()
    {
        // Issue #195-A (1.0.2.8): правило физического клипа — в удалённом сеансе (RDP/ICA)
        // DWM не гарантирует обрезку окна по системному скруглению, поэтому авторитет
        // формы — регион HWND (OwnRounded), даже если среда «обещает» скругление
        // (композиция включена, Windows 11). Прямоугольный непрозрачный фон окна
        // физически обрезается регионом — нет «заливки» в углах (X1/X2/X3).
        var mode = WindowBackdropModePolicy.Resolve(Inputs(remote: true));

        Assert.Equal(WindowBackdropMode.OwnRounded, mode);
        Assert.True(WindowBackdropModePolicy.RequiresWindowRegion(mode));
        Assert.False(WindowBackdropModePolicy.AllowsSystemBackdrop(mode));
        Assert.True(WindowBackdropModePolicy.RequiresOpaqueWindowBackground(mode));
    }

    [Fact]
    public void Resolve_RemoteSession_DwmDoNotRound_OwnRounded()
    {
        // Issue #195-A (1.0.2.7): RDP, но DWM фактически НЕ скругляет
        // (DWMWCS_DO_NOT_ROUND показанного окна) — режим OwnRounded: форму задаёт
        // регион HWND (последний резерв), фон непрозрачен.
        var mode = WindowBackdropModePolicy.Resolve(Inputs(remote: true, doNotRound: true));

        Assert.Equal(WindowBackdropMode.OwnRounded, mode);
        Assert.True(WindowBackdropModePolicy.RequiresWindowRegion(mode));
        Assert.False(WindowBackdropModePolicy.AllowsSystemBackdrop(mode));
        Assert.True(WindowBackdropModePolicy.RequiresOpaqueWindowBackground(mode));
    }

    [Theory]
    [InlineData(false, true)]  // Windows 10 (ОС не скругляет окна)
    [InlineData(true, false)]  // композиция выключена
    [InlineData(false, false)] // и то, и другое
    public void Resolve_Win10OrCompositionOff_OwnRounded(bool composition, bool osRounds)
    {
        var mode = WindowBackdropModePolicy.Resolve(Inputs(composition: composition, osRounds: osRounds));

        Assert.Equal(WindowBackdropMode.OwnRounded, mode);
        Assert.True(WindowBackdropModePolicy.RequiresWindowRegion(mode));
    }

    [Fact]
    public void Resolve_DwmDoNotRound_OwnRounded()
    {
        // DWM явно «не скруглять» (DWMWCS_DO_NOT_ROUND): скругление рисуем сами.
        var mode = WindowBackdropModePolicy.Resolve(Inputs(doNotRound: true));
        Assert.Equal(WindowBackdropMode.OwnRounded, mode);
    }

    [Fact]
    public void Resolve_Maximized_Square()
    {
        var mode = WindowBackdropModePolicy.Resolve(Inputs(maximized: true));
        Assert.Equal(WindowBackdropMode.Square, mode);
        Assert.False(WindowBackdropModePolicy.RequiresWindowRegion(mode));
        Assert.True(WindowBackdropModePolicy.RequiresOpaqueWindowBackground(mode));
    }

    [Fact]
    public void Resolve_SystemFrame_Square()
    {
        // Системная рамка (#183): своего скругления нет — прямые углы.
        var mode = WindowBackdropModePolicy.Resolve(Inputs(systemFrame: true));
        Assert.Equal(WindowBackdropMode.Square, mode);
        Assert.False(WindowBackdropModePolicy.AllowsSystemBackdrop(mode));
    }

    [Fact]
    public void Resolve_FrameOptOut_Square()
    {
        // Отказ от собственной рамки (ShowWindowFrame=false) — прямые углы.
        var mode = WindowBackdropModePolicy.Resolve(Inputs(optOut: true));
        Assert.Equal(WindowBackdropMode.Square, mode);
    }

    [Fact]
    public void Resolve_NoOwnChrome_StraightCorners()
    {
        // Нет собственного каркаса — не «угадываем» скругление даже там, где оно
        // в принципе могло бы рисоваться своими средствами (RDP/Win10).
        var mode = WindowBackdropModePolicy.Resolve(Inputs(remote: true, ownChrome: false));
        Assert.Equal(WindowBackdropMode.Square, mode);
    }

    [Fact]
    public void Resolve_Priority_MaximizedBeatsOwnRounding()
    {
        // Приоритет: maximized/systemFrame/opt-out перебивают собственное скругление.
        Assert.Equal(WindowBackdropMode.Square,
            WindowBackdropModePolicy.Resolve(Inputs(remote: true, maximized: true)));
        Assert.Equal(WindowBackdropMode.Square,
            WindowBackdropModePolicy.Resolve(Inputs(remote: true, systemFrame: true)));
        Assert.Equal(WindowBackdropMode.Square,
            WindowBackdropModePolicy.Resolve(Inputs(remote: true, optOut: true)));
    }

    [Fact]
    public void Resolve_Priority_RemoteSessionForcesOwnRounded()
    {
        // Issue #195-A (1.0.2.8): в удалённом сеансе решение НЕ зависит от фактического
        // состояния DWM (оно недостоверно) — авторитет формы всегда регион (OwnRounded):
        // и при «не скруглять», и при «скруглять». Решение детерминировано (нет флипов
        // на ресайзе — X3).
        Assert.Equal(WindowBackdropMode.OwnRounded,
            WindowBackdropModePolicy.Resolve(Inputs(
                remote: true, osRounds: true, composition: true, doNotRound: true)));
        Assert.Equal(WindowBackdropMode.OwnRounded,
            WindowBackdropModePolicy.Resolve(Inputs(
                remote: true, osRounds: true, composition: true, doNotRound: false)));
    }

    [Fact]
    public void Resolve_StableAcrossGeometry_NotFlippingWithShowState()
    {
        // Issue #195-A (1.0.2.8): решение о режиме не зависит от геометрии/показа окна —
        // одинаковые значимые входы дают одинаковый режим (нет флипов на WM_SIZE).
        var a = WindowBackdropModePolicy.Resolve(Inputs(shown: true));
        var b = WindowBackdropModePolicy.Resolve(Inputs(shown: true));
        Assert.Equal(a, b);
        // В удалённом сеансе — стабильно OwnRounded независимо от «показано/нет».
        Assert.Equal(WindowBackdropModePolicy.Resolve(Inputs(remote: true, shown: false)),
            WindowBackdropModePolicy.Resolve(Inputs(remote: true, shown: true)));
    }

    [Fact]
    public void RequiresDwmCornerRounding_LocalDwm_RemoteBestEffort_ElseDoNotRound()
    {
        // Issue #195-D (1.0.2.8): системное скругление DWM включается локально в
        // DwmRounded и best-effort в удалённом сеансе на Windows 11 с композицией; на
        // Win10/композиции off/прямых углах — DWMWCP_DONOTROUND (нет второго арка, X4).
        Assert.True(WindowBackdropModePolicy.RequiresDwmCornerRounding(Inputs()));                 // локально Win11
        Assert.True(WindowBackdropModePolicy.RequiresDwmCornerRounding(Inputs(remote: true)));    // RDP → Win11 (AA)
        Assert.False(WindowBackdropModePolicy.RequiresDwmCornerRounding(Inputs(osRounds: false))); // Win10
        Assert.False(WindowBackdropModePolicy.RequiresDwmCornerRounding(Inputs(composition: false)));
        Assert.False(WindowBackdropModePolicy.RequiresDwmCornerRounding(Inputs(maximized: true)));
        Assert.False(WindowBackdropModePolicy.RequiresDwmCornerRounding(Inputs(optOut: true)));
        Assert.False(WindowBackdropModePolicy.RequiresDwmCornerRounding(Inputs(ownChrome: false)));
        // Локально DWM «не скруглять» показанного окна → не просим ROUND.
        Assert.False(WindowBackdropModePolicy.RequiresDwmCornerRounding(Inputs(doNotRound: true)));
    }

    [Fact]
    public void BackgroundOpacity_AllModes_Opaque()
    {
        // Issue #195/#206 (1.0.2.4): фон непрозрачен ВСЕГДА — окно WPF не
        // многослойное, прозрачные пиксели не композитятся (H1/H3).
        Assert.True(WindowBackdropModePolicy.RequiresOpaqueWindowBackground(WindowBackdropMode.OwnRounded));
        Assert.True(WindowBackdropModePolicy.RequiresOpaqueWindowBackground(WindowBackdropMode.Square));
        Assert.True(WindowBackdropModePolicy.RequiresOpaqueWindowBackground(WindowBackdropMode.DwmRounded));
    }

    // ===================== Единая точка применения режима =====================

    [Fact]
    public void Helper_HasSingleApplyBackdropModeUsingPolicy()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var body = ExtractBetween(helper,
            "public static void ApplyBackdropMode(Window window)",
            "private static WindowBackdropMode ResolveBackdropMode(Window window)");

        Assert.Contains("ResolveBackdropMode(window)", body, StringComparison.Ordinal);
        Assert.Contains("ApplyCornerPreference(window)", body, StringComparison.Ordinal);
        Assert.Contains("ApplySystemBackdrop(window)", body, StringComparison.Ordinal);
        Assert.Contains("ApplyGlassFrameThicknessForRounding(", body, StringComparison.Ordinal);

        // Issue #195-A (1.0.2.8): решатель режима делегирует в единую политику, а входы
        // собираются отдельным помощником ResolveBackdropInputs (тот же набор флагов
        // используется решением о системном скруглении DWM — согласованность).
        var resolve = ExtractBetween(helper,
            "private static WindowBackdropMode ResolveBackdropMode(Window window)",
            "/// <summary>");
        Assert.Contains("WindowBackdropModePolicy.Resolve(ResolveBackdropInputs(window))",
            resolve, StringComparison.Ordinal);

        var inputs = ExtractBetween(helper,
            "private static WindowBackdropModePolicy.Inputs ResolveBackdropInputs(Window window)",
            "/// <summary>");
        Assert.Contains("new WindowBackdropModePolicy.Inputs(", inputs, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindow_AppliesModeFromSinglePoint()
    {
        // OnWindowSourceInitialized применяет режим из ЕДИНОЙ точки и больше НЕ вызывает
        // разрозненные ApplySystemBackdrop(hwnd)/ApplyCornerPreference().
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var body = ExtractBetween(code,
            "private void OnWindowSourceInitialized",
            "private bool OwnContentRoundingActive");

        Assert.Contains("WindowChromeHelper.ApplyBackdropMode(this)", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplySystemBackdrop(hwnd)", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyCornerPreference();", body, StringComparison.Ordinal);
    }

    // ===================== Непрозрачный фон WPF (нет Transparent) =====================

    [Theory]
    [InlineData("MainWindow.xaml.cs")]
    [InlineData("WindowChromeHelper.cs")]
    public void WpfPaths_NoUnconditionalTransparentWindowBackground(string file)
    {
        // В WPF-путях нет безусловного `Background = Brushes.Transparent;` (окно не
        // многослойное — фон всегда непрозрачен).
        var code = ReadProjectFile("Workspace1C", "Views", file);
        Assert.DoesNotContain("Background = Brushes.Transparent;", code, StringComparison.Ordinal);
    }

    // ===================== H2: единый помощник скругления слоя =====================

    [Fact]
    public void Helper_ApplyLayerRounding_SetsCornerAndClipTogether()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var body = ExtractBetween(helper,
            "private static void ApplyLayerRounding(",
            "private static CornerRadius ToCornerRadius(");

        // CornerRadius и Clip задаются ВМЕСТЕ из одного набора углов.
        Assert.Contains("border.CornerRadius = ToCornerRadius(radius, corners)", body, StringComparison.Ordinal);
        Assert.Contains("ApplyRoundedCornersClip(element, radius, corners)", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Helper_NoWindowContourClip_RegionIsAuthority()
    {
        // Issue #195/#206 (1.0.2.4): WPF-клипы/CornerRadius по контуру окна УБРАНЫ —
        // форму окна задаёт только регион HWND (иначе — первопричина H1/H2/H3).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.DoesNotContain("ApplyLayerRounding(content, layerRadius,", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyLayerRounding(contentRoot, layerRadius,", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyLayerRounding(bar, layerRadius,", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyLayerRounding(frame, layerRadius,", helper, StringComparison.Ordinal);
        // Углы окна определяет регион HWND.
        Assert.Contains("SetWindowRgn", helper, StringComparison.Ordinal);
    }

    [Fact]
    public void Helper_ToCornerRadius_MapsCornersToOneRadius()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var body = ExtractBetween(helper,
            "private static CornerRadius ToCornerRadius(",
            "/// <summary>");

        Assert.Contains("RoundedCorners.TopLeft", body, StringComparison.Ordinal);
        Assert.Contains("RoundedCorners.TopRight", body, StringComparison.Ordinal);
        Assert.Contains("RoundedCorners.BottomRight", body, StringComparison.Ordinal);
        Assert.Contains("RoundedCorners.BottomLeft", body, StringComparison.Ordinal);
    }

    // ===================== #206-A: регион не пересоздаётся при ресайзе =====================

    [Fact]
    public void WmSize_RegionUpdatedSilentlyDuringResize()
    {
        // Issue #195-D/-206-A (1.0.2.7): во время интерактивного перетаскивания размера
        // регион обновляется ТИХО (bRedraw=false) без записей DWM-атрибутов; вне ресайза —
        // с перерисовкой по готовому размеру. Регион НЕ снимается на WM_ENTERSIZEMOVE
        // (форма окна стабильна), нет «тряски» (J).
        var helper = Squash(ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs"));

        int sizeIdx = helper.IndexOf("if(msg==WmSize)", StringComparison.Ordinal);
        int enterIdx = helper.IndexOf("if(msg==WmEnterSizeMove)", sizeIdx, StringComparison.Ordinal);
        Assert.True(sizeIdx >= 0 && enterIdx > sizeIdx, "Не найден блок WM_SIZE");
        string sizeBlock = helper[sizeIdx..enterIdx];

        Assert.Contains("varresizing=GetFrameTracking(window)?.Resizing==true;", sizeBlock, StringComparison.Ordinal);
        // Регион обновляется тихо во время ресайза и с перерисовкой вне него.
        Assert.Contains("ResizeWindowRegion(window,redraw:!resizing);", sizeBlock, StringComparison.Ordinal);
        // Никаких записей DWM-атрибутов на WM_SIZE (лечит J).
        Assert.DoesNotContain("EnsureDwmBackdropForbidden(window)", sizeBlock, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyCornerPreference(window)", sizeBlock, StringComparison.Ordinal);
    }
}
