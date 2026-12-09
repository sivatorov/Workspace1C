using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195 «Края окна 2» (этап 7, цикл 1.0.1.170): стражи ЕДИНОГО механизма
/// отрисовки скруглений — главное окно и диалоги (WPF и Avalonia) используют один
/// набор функций <see cref="WindowContentRoundingPolicy"/> / <see cref="WindowSizeMath"/>
/// для фона окна, углов/клипа слоёв и диаметра региона.
/// <para>
/// Фиксируют исправление регресса 1.0.1.169 (H1/H2/H3): фон окна непрозрачен в средах
/// без композиции (RDP/системная рамка/непрозрачный режим), шапка клипуется только по
/// верхним углам безусловно, а охватывающий слой главного окна скруглён только снизу —
/// ровно как <c>contentHost</c> диалогов.
/// </para>
/// </summary>
public sealed class Issue195UnifiedChromeTests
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

    /// <summary>Тело блока в фигурных скобках, начиная с открывающей скобки (с учётом вложенности).</summary>
    private static string ExtractBlock(string source, int openBraceIndex)
    {
        int depth = 0;
        for (int i = openBraceIndex; i < source.Length; i++)
        {
            if (source[i] == '{')
            {
                depth++;
            }
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                    return source[openBraceIndex..(i + 1)];
            }
        }
        return source[openBraceIndex..];
    }

    // ===================== Фон окна: единая политика (H1/H3) =====================

    [Fact]
    public void WindowBackground_RemoteSession_Opaque()
    {
        // Issue #195 (H1/H3): в удалённом сеансе фон окна непрозрачен, пока рисуется
        // собственное скругление — прозрачные пиксели в RDP не композитятся и дают
        // «заливку» за скруглением (чёрную у главного окна — H1, белую у дочернего — H3).
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius,
            remoteSession: true, systemFrame: false, opaqueMode: false));
    }

    [Fact]
    public void WindowBackground_SystemFrame_Opaque()
    {
        // Системная рамка: собственного скругления нет — прозрачный фон не нужен.
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius,
            remoteSession: false, systemFrame: true, opaqueMode: false));
    }

    [Fact]
    public void WindowBackground_OpaqueMode_Opaque()
    {
        // Непрозрачный режим (X11 без композитора/виртуализация): прозрачные пиксели
        // не композитятся — фон непрозрачен (иначе «белые треугольники» в углах).
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius,
            remoteSession: false, systemFrame: false, opaqueMode: true));
    }

    [Fact]
    public void WindowBackground_Composited_Transparent()
    {
        // Issue #195/#206 (1.0.2.3): фон прозрачен ТОЛЬКО там, где композитор это
        // гарантирует (compositorGuaranteesTransparency: true) — Avalonia/Wayland.
        // Для WPF (по умолчанию, без флага) фон всегда непрозрачен.
        Assert.True(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius,
            remoteSession: false, systemFrame: false, opaqueMode: false,
            compositorGuaranteesTransparency: true));
        // Прямые углы (radius <= 0) — прозрачность не нужна в любом режиме.
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            0, remoteSession: false, systemFrame: false, opaqueMode: false,
            compositorGuaranteesTransparency: true));
        // WPF-семантика (флаг не задан → false): фон непрозрачен даже при композиции.
        Assert.False(WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
            WindowSizeMath.DefaultContentCornerRadius,
            remoteSession: false, systemFrame: false, opaqueMode: false));
    }

    // ===================== Единый путь отрисовки (source-guards) =====================

    [Fact]
    public void MainWindow_ApplyGlassBackground_ConsultsSharedPolicy()
    {
        // H1: главное окно больше не решает о прозрачности фона «само» — оно спрашивает
        // ЕДИНУЮ политику (как диалоги). Раньше безусловное
        // `Background = Brushes.Transparent` в RDP давало чёрную заливку за скруглением.
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        int idx = code.IndexOf("private void ApplyGlassBackground()", StringComparison.Ordinal);
        Assert.True(idx >= 0, "MainWindow.ApplyGlassBackground не найден");
        int next = code.IndexOf("private void UpdateTitleBarAppearance", idx, StringComparison.Ordinal);
        Assert.True(next > idx, "Не найден конец MainWindow.ApplyGlassBackground");
        string body = code[idx..next];

        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(", body, StringComparison.Ordinal);
        Assert.Contains("RemoteSessionDetector.IsRemoteSession()", body, StringComparison.Ordinal);
        Assert.Contains("systemFrame: _usesSystemTitleBar", body, StringComparison.Ordinal);
        Assert.Contains("opaqueMode: false", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Helper_ApplyGlassBackground_ConsultsSharedPolicy()
    {
        // H3: фон диалогов определяется ЕДИНОЙ политикой с полным набором флагов среды,
        // без безусловного перебивания `desired = Colors.Transparent;` после её вызова.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        int idx = code.IndexOf("private static void ApplyGlassBackground(Window window)", StringComparison.Ordinal);
        Assert.True(idx >= 0, "WindowChromeHelper.ApplyGlassBackground не найден");
        int next = code.IndexOf("private static bool OwnRoundingActive(", idx, StringComparison.Ordinal);
        Assert.True(next > idx, "Не найден конец ApplyGlassBackground");
        string body = code[idx..next];

        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(", body, StringComparison.Ordinal);
        Assert.Contains("systemFrame: UseSystemTitleBar", body, StringComparison.Ordinal);
        Assert.Contains("opaqueMode: false", body, StringComparison.Ordinal);
        Assert.DoesNotContain("desired = Colors.Transparent;", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MainWindow.xaml.cs")]
    [InlineData("WindowChromeHelper.cs")]
    public void WpfChrome_ConsultsSharedRoundingFunctions(string file)
    {
        // Оба «движка» WPF (главное окно и helper диалогов) вызывают один набор общих
        // функций радиуса/региона/углов — путь отрисовки единый.
        var code = ReadProjectFile("Workspace1C", "Views", file);
        Assert.Contains("WindowContentRoundingPolicy.", code, StringComparison.Ordinal);
        Assert.Contains("WindowSizeMath.", code, StringComparison.Ordinal);
    }

    [Fact]
    public void MainAndDialog_UseSameRoundingFunctions()
    {
        // Issue #195 (единый путь): и главное окно (WPF + Avalonia), и диалоги
        // (WindowChromeHelper + ModalWindowBase) решают о фоне/клипе скругления через
        // WindowContentRoundingPolicy. Ни один путь не решает это «сам по себе».
        var mainWpf = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var helperWpf = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var mainAvalonia = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var modalAvalonia = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        foreach (var code in new[] { mainWpf, helperWpf, mainAvalonia, modalAvalonia })
            Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(",
                code, StringComparison.Ordinal);

        // Единая точка набора углов скругления слоя (внешний/шапка/содержимое) —
        // ResolveLayerCorners (issue #195/#206, 1.0.2.3) — и самого внешнего
        // непрозрачного слоя.
        Assert.Contains("WindowContentRoundingPolicy.ResolveLayerCorners(", helperWpf, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(", helperWpf, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindow_ContentHost_RoundsBottomOnly()
    {
        // H2: корневой контейнер главного окна — Border (охватывающий непрозрачный слой,
        // как contentHost диалогов), а не Grid, и скругляет ТОЛЬКО нижние (внешние) углы.
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");
        Assert.Contains("<Border x:Name=\"RootContentHost\">", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<Grid x:Name=\"RootContentHost\">", xaml, StringComparison.Ordinal);

        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        // Issue #195/#206 (1.0.2.3): CornerRadius и Clip охватывающего слоя главного
        // окна (ContentRoot) и контейнера содержимого диалогов задаются ВМЕСТЕ единым
        // помощником ApplyLayerRounding — только нижние (внешние) углы.
        Assert.Contains("ApplyLayerRounding(contentRoot, layerRadius,", helper, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerRounding(content, layerRadius,", helper, StringComparison.Ordinal);
        Assert.Contains("WindowContentRoundingPolicy.WindowRoundingLayer.Content", helper, StringComparison.Ordinal);
    }

    [Fact]
    public void HeaderLayer_ClipsTopOnly_Unconditionally()
    {
        // H2: шапка клипуется ТОЛЬКО по верхним углам (ResolveLayerClipCorners → Header),
        // а её CornerRadius (radius, radius, 0, 0) задаётся БЕЗУСЛОВНО — вне ветки
        // `if (changed)`. Иначе при отложенном пересчёте/смене темы клип и радиус шапки
        // рассинхронизировались, и низ шапки главного окна показывал скругление
        // охватывающего слоя.
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        int methodIdx = code.IndexOf(
            "private static void ApplyFrameCornerRadius(Window window, string reason)",
            StringComparison.Ordinal);
        Assert.True(methodIdx >= 0, "ApplyFrameCornerRadius(window, reason) не найден");
        int methodEnd = code.IndexOf("private static bool ApplyWindowRegion(", methodIdx, StringComparison.Ordinal);
        Assert.True(methodEnd > methodIdx, "Не найден конец ApplyFrameCornerRadius");
        string body = code[methodIdx..methodEnd];

        // Клип и CornerRadius шапки — только верхние углы, через единый помощник
        // ApplyLayerRounding (из одного набора углов ResolveLayerCorners → Header).
        Assert.Contains("ApplyLayerRounding(bar, layerRadius,", body, StringComparison.Ordinal);
        Assert.Contains("WindowRoundingLayer.Header", body, StringComparison.Ordinal);

        // CornerRadius/Clip шапки — ВНЕ ветки `if (changed)`.
        int changedIdx = body.IndexOf("if (changed)", StringComparison.Ordinal);
        Assert.True(changedIdx >= 0, "Ветка if (changed) не найдена");
        int openBrace = body.IndexOf('{', changedIdx);
        Assert.True(openBrace > changedIdx, "Не найдено тело if (changed)");
        string changedBlock = ExtractBlock(body, openBrace);
        Assert.DoesNotContain("ApplyLayerRounding(bar,", changedBlock, StringComparison.Ordinal);
    }

    [Fact]
    public void HeaderLayer_ResolveLayerClipCorners_MatchesLayerPolicy()
    {
        // Единая точка набора углов клипа: Header → только верхние, Content → только
        // нижние, Outermost → контур рамки (все четыре, пока рисуется скругление).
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
    }

    [Theory]
    [InlineData(1.0, 20)]
    [InlineData(1.25, 25)]
    [InlineData(1.5, 30)]
    [InlineData(2.0, 40)]
    public void RegionDiameter_EqualsCeilRadiusScaleTwo(double scale, int expectedDiameter)
    {
        // Диаметр региона HWND — ceil(radius × scale × 2), а угловой радиус региона в DIP
        // равен радиусу клипа/рамки. Единый расчёт для главного окна и диалогов.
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

    // ===================== Паритет Avalonia (фон окна) =====================

    [Theory]
    [InlineData("MainWindow.Avalonia.cs")]
    [InlineData("ModalWindowBase.cs")]
    public void Avalonia_UsesSharedBackgroundPolicyWithEnvironmentFlags(string file)
    {
        // Паритет: обе Avalonia-ветки передают в единую политику полный набор флагов
        // среды, поэтому в RDP/системной рамке/непрозрачном режиме фон непрозрачен.
        var code = ReadProjectFile("Workspace1C", "Views", file);
        Assert.Contains("WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(", code, StringComparison.Ordinal);
        Assert.Contains("RemoteSessionDetector.IsRemoteSession()", code, StringComparison.Ordinal);
        Assert.Contains("systemFrame:", code, StringComparison.Ordinal);
        Assert.Contains("opaqueMode:", code, StringComparison.Ordinal);
    }
}
