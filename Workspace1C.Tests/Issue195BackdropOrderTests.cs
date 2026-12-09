using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195 «Края окна 2» (цикл 1.0.2.2): стражи <b>порядка</b> синхронизации
/// DWM-backdrop/скругления с собственным скруглением окна.
/// <para>
/// Первопричина H1 (по выводу архитектора): DWM-backdrop включается в
/// <c>OnWindowSourceInitialized</c> <b>до</b> регистрации собственного каркаса, поэтому
/// признак «у окна есть наше скругление» (<c>HasOwnRoundedChrome</c>, зависящий от момента
/// регистрации <c>FrameBorder</c>/<c>ContentBorder</c>/<c>ContentRoot</c>) на первом кадре
/// ложен — включается прямоугольный backdrop DWM, и «чёрная заливка» за скруглением
/// главного окна (H1) «пропадает после первого перетаскивания» (первый
/// <c>WM_EXITSIZEMOVE</c> пересинхронизирует DWM).
/// </para>
/// <para>
/// Исправление: единый <b>регистрационно-независимый</b> предикат
/// <c>OwnRoundingExpected</c> (его спрашивают <c>ApplySystemBackdrop</c> и
/// <c>ApplyCornerPreference</c>), порядок «регистрация каркаса → синхронизация DWM» в
/// <c>OnWindowSourceInitialized</c> и пересинхронизация backdrop при ресайзе
/// (<c>EnsureDwmBackdropForbidden</c>). <c>HasOwnRoundedChrome</c> остаётся только для
/// клипа/региона (через <c>contentRadius</c>), но НЕ управляет DWM-backdrop.
/// </para>
/// </summary>
public sealed class Issue195BackdropOrderTests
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

    /// <summary>Текст метода: от сигнатуры до следующей сигнатуры (<c>private static …</c>).</summary>
    private static string MethodBody(string source, string signature)
    {
        int idx = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(idx >= 0, $"Метод не найден: {signature}");
        int next = source.IndexOf("private static ", idx + signature.Length, StringComparison.Ordinal);
        return next > idx ? source[idx..next] : source[idx..];
    }

    // ===================== A. Регистрационно-независимый предикат =====================

    [Fact]
    public void OwnRoundingExpected_DoesNotDependOnChromeRegistration()
    {
        // «Своё скругление» НЕ должно вычисляться по признаку «каркас уже
        // зарегистрирован» (HasOwnRoundedChrome): иначе на первом кадре он ложен и
        // включается прямоугольный backdrop DWM (H1).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        string body = MethodBody(helper, "private static bool OwnRoundingExpected(Window window)");

        Assert.DoesNotContain("HasOwnRoundedChrome", body, StringComparison.Ordinal);
        Assert.Contains("!UseSystemTitleBar", body, StringComparison.Ordinal);
        Assert.Contains("WindowState.Maximized", body, StringComparison.Ordinal);
        Assert.Contains("GetShowWindowFrame(window)", body, StringComparison.Ordinal);
        Assert.Contains("!IsDwmRoundingExpected(window)", body, StringComparison.Ordinal);
    }

    [Fact]
    public void OwnRoundingActive_DelegatesToRegistrationIndependentPredicate()
    {
        // Существующий метод OwnRoundingActive (его спрашивают backdrop/corner) теперь
        // делегирует в регистрационно-независимый OwnRoundingExpected — DWM-backdrop
        // больше не зависит от момента регистрации каркаса.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        Assert.Contains(
            "OwnRoundingActive(Windowwindow)=>OwnRoundingExpected(window);",
            Squash(helper), StringComparison.Ordinal);
        // Признак «есть наш каркас» остаётся, но только для клипа/региона.
        Assert.Contains("HasOwnRoundedChrome", helper, StringComparison.Ordinal);
        Assert.Contains(
            "contentRadius=HasOwnRoundedChrome(window)?FrameContentCornerRadius:0",
            Squash(helper), StringComparison.Ordinal);
    }

    [Fact]
    public void ApplySystemBackdrop_AndCornerPreference_DoNotUseRegistrationPredicate()
    {
        // Ни backdrop, ни системное скругление не должны зависеть от
        // HasOwnRoundedChrome (момент регистрации) — только от OwnRoundingExpected
        // (через OwnRoundingActive).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        string backdrop = MethodBody(helper, "private static void ApplySystemBackdrop(Window window)");
        Assert.DoesNotContain("HasOwnRoundedChrome", backdrop, StringComparison.Ordinal);
        Assert.Contains("IsBackdropForbiddenForOwnRounding(OwnRoundingActive(window))",
            backdrop, StringComparison.Ordinal);

        string corner = MethodBody(helper, "private static void ApplyCornerPreference(Window window)");
        Assert.DoesNotContain("HasOwnRoundedChrome", corner, StringComparison.Ordinal);
        Assert.Contains("OwnRoundingActive(window)", corner, StringComparison.Ordinal);
    }

    // ===================== B. Порядок: каркас → DWM =====================

    [Fact]
    public void OnWindowSourceInitialized_RegistersChromeBeforeDwmSync()
    {
        // Сначала регистрируем собственный каркас (FrameBorder/TitleBar/ContentRoot),
        // и только потом применяем режим окна из ЕДИНОЙ точки ApplyBackdropMode
        // (backdrop + corner preference + glass frame) — устранение H1/H3 первого кадра
        // и единый «авторитет» скругления/фона (issue #195/#206, 1.0.2.3).
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");

        int start = code.IndexOf("private void OnWindowSourceInitialized", StringComparison.Ordinal);
        Assert.True(start >= 0, "OnWindowSourceInitialized не найден");
        int end = code.IndexOf("private bool OwnContentRoundingActive", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец OnWindowSourceInitialized");
        string body = code[start..end];

        int attachFrame = body.IndexOf(
            "AttachFrameCornerTracking(this, WindowFrameBorder, TitleBarBorder)", StringComparison.Ordinal);
        int attachContent = body.IndexOf(
            "AttachOwnContentRounding(this, RootContentHost, ApplyGlassBackground)", StringComparison.Ordinal);
        int mode = body.IndexOf("WindowChromeHelper.ApplyBackdropMode(this)", StringComparison.Ordinal);

        Assert.True(attachFrame >= 0, "AttachFrameCornerTracking не найден");
        Assert.True(attachContent >= 0, "AttachOwnContentRounding не найден");
        Assert.True(mode >= 0, "ApplyBackdropMode(this) не найден");

        Assert.True(attachFrame < mode,
            "Регистрация каркаса (AttachFrameCornerTracking) должна идти ДО ApplyBackdropMode");
        Assert.True(attachContent < mode,
            "Регистрация содержимого (AttachOwnContentRounding) должна идти ДО ApplyBackdropMode");
    }

    // ===================== C. Пересинхронизация backdrop при ресайзе =====================

    [Fact]
    public void EnsureDwmBackdropForbidden_ConsultsRegistrationIndependentPredicate()
    {
        // Лёгкая пересинхронизация backdrop: спрашивает OwnRoundingExpected, а не
        // HasOwnRoundedChrome, и идемпотентна (не трогает DWM для того же режима).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        string body = MethodBody(helper, "private static void EnsureDwmBackdropForbidden(Window window)");

        Assert.Contains("OwnRoundingExpected(window)", body, StringComparison.Ordinal);
        Assert.DoesNotContain("HasOwnRoundedChrome", body, StringComparison.Ordinal);
        Assert.Contains("ApplyCornerPreference(window);", body, StringComparison.Ordinal);
        Assert.Contains("ApplySystemBackdrop(window);", body, StringComparison.Ordinal);
        Assert.Contains("BackdropSyncedForOwnRounding", body, StringComparison.Ordinal);
    }

    [Fact]
    public void HookFrameCornerMessages_ResyncsBackdropOnEnterSizeMoveAndSize()
    {
        // WM_ENTERSIZEMOVE — снять backdrop ДО растягивания; WM_SIZE — гарантировать
        // снятый backdrop во время ресайза (#206 «заливка поплыла»).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        int sizeIdx = helper.IndexOf("if (msg == WmSize)", StringComparison.Ordinal);
        int enterIdx = helper.IndexOf("if (msg == WmEnterSizeMove)", sizeIdx, StringComparison.Ordinal);
        int exitIdx = helper.IndexOf("if (msg == WmExitSizeMove)", enterIdx, StringComparison.Ordinal);
        Assert.True(sizeIdx >= 0 && enterIdx > sizeIdx && exitIdx > enterIdx,
            "Не найдены блоки WM_SIZE / WM_ENTERSIZEMOVE / WM_EXITSIZEMOVE");

        string sizeBlock = helper[sizeIdx..enterIdx];
        string enterBlock = helper[enterIdx..exitIdx];

        Assert.Contains("EnsureDwmBackdropForbidden(window)", sizeBlock, StringComparison.Ordinal);
        Assert.Contains("EnsureDwmBackdropForbidden(window)", enterBlock, StringComparison.Ordinal);

        // В WM_ENTERSIZEMOVE backdrop снимается ДО применения региона.
        int ensure = enterBlock.IndexOf("EnsureDwmBackdropForbidden(window)", StringComparison.Ordinal);
        int region = enterBlock.IndexOf("ResizeWindowRegion(window, redraw: false)", StringComparison.Ordinal);
        Assert.True(ensure >= 0 && region > ensure,
            "В WM_ENTERSIZEMOVE backdrop должен сниматься ДО ResizeWindowRegion(redraw: false)");
    }

    // ===================== D. CornerRadius и Clip слоя — вместе (H2) =====================

    [Fact]
    public void OuterLayerCornerRadius_AppliedTogetherWithClip_NotOnlyOnRadiusChange()
    {
        // H2 (issue #195/#206, 1.0.2.3): CornerRadius и Clip охватывающего слоя и шапки
        // задаются ВМЕСТЕ единым помощником ApplyLayerRounding (из одного набора углов) —
        // БЕЗУСЛОВНО, вне ветки if (changed). Иначе при отложенном пересчёте/смене темы
        // (radius не менялся) клип и CornerRadius рассинхронизировались бы, и низ шапки
        // главного окна показал бы скругление охватывающего слоя.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        string body = MethodBody(
            helper, "private static void ApplyFrameCornerRadius(Window window, string reason)");

        int changedIdx = body.IndexOf("if (changed)", StringComparison.Ordinal);
        Assert.True(changedIdx >= 0, "Ветка if (changed) не найдена");
        int openBrace = body.IndexOf('{', changedIdx);
        Assert.True(openBrace > changedIdx, "Не найдено тело if (changed)");
        string changedBlock = ExtractBlock(body, openBrace);

        // Скругление внешнего слоя/шапки — ВНЕ ветки if (changed).
        Assert.DoesNotContain("ApplyLayerRounding(content,", changedBlock, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyLayerRounding(contentRoot,", changedBlock, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyLayerRounding(bar,", changedBlock, StringComparison.Ordinal);

        // ...и присутствуют в теле метода (вместе с клипом внешнего слоя).
        Assert.Contains("ApplyLayerRounding(content, layerRadius,", body, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerRounding(contentRoot, layerRadius,", body, StringComparison.Ordinal);
        Assert.Contains("ApplyLayerRounding(bar, layerRadius,", body, StringComparison.Ordinal);
    }
}
