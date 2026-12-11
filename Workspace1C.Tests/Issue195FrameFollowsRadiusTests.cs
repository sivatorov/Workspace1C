using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #195-1/-C/-D/-E (цикл 1.0.2.6): рамка и полоса заголовка — производные
/// авторитета формы. В <c>System</c> (DwmRounded) собственная рамка <b>скрыта</b> —
/// ребро/тень рисует DWM; в <c>OwnRegion</c> рамка рисуется строго <b>ВНУТРИ</b> формы
/// (без инсета) радиусом фактического региона (диаметр/2/DPI), поэтому линия не
/// «обрывается» на скруглении (C/E в RDP). Полоса заголовка <b>не скругляется в
/// software</b> (<c>CornerRadius=0</c>) — нет двойного скругления внизу шапки (H2/D).
/// <para>
/// Единый помощник <c>ApplyLayerCornerRadius(window, mode, radius)</c> применяет всё
/// это по одному режиму авторитета формы; решение о радиусе принимает чистая политика
/// <see cref="WindowSizeMath.ResolveFrameCornerRadius"/>.
/// </para>
/// </summary>
public sealed class Issue195FrameFollowsRadiusTests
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

    // ===================== Source-гварды: рамка и шапка по радиусу, внутри формы =====================

    [Fact]
    public void FrameAndTitleBar_FollowAuthority()
    {
        // Issue #195-C/-E: единый помощник задаёт CornerRadius рамки (= активный радиус)
        // и НЕ скругляет шапку в software (CornerRadius=0) — верхние углы окна обрезает
        // сам авторитет (DWM/регион), поэтому нет двойного скругления (H2).
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.Contains("frame.CornerRadius=newCornerRadius(radius);", code, StringComparison.Ordinal);
        Assert.Contains("bar.CornerRadius=newCornerRadius(0);", code, StringComparison.Ordinal);
        // Низ заголовка прямой: шапка вообще не скругляется в software (H2/D).
        Assert.DoesNotContain("bar.CornerRadius=newCornerRadius(radius,radius,0,0);", code,
            StringComparison.Ordinal);
        // В System-режиме своя рамка скрыта (ребро рисует DWM).
        Assert.Contains("frame.Visibility=visibility;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void FrameStroke_NoInsetInsideShape()
    {
        // Issue #195-D (1.0.2.6): инсет FrameStrokeInset убран — он сдвигал внешний
        // край рамки внутрь ~на 1 px («рамка на пиксель меньше» — E). Рамка рисуется
        // строго внутри формы (Margin=0), её внешний край совпадает с кромкой окна.
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var code = Squash(helper);

        Assert.DoesNotContain("private const double FrameStrokeInset", helper, StringComparison.Ordinal);
        Assert.Contains("frame.Margin=newThickness(0);", code, StringComparison.Ordinal);
        Assert.DoesNotContain("newThickness(FrameStrokeInset)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ApplyFrameCornerRadius_AppliesLayerRadiusFromAuthority()
    {
        // ApplyFrameCornerRadius вызывает ApplyLayerCornerRadius с режимом авторитета
        // формы и фактическим радиусом (в регион-режиме — радиус региона).
        var helper = Squash(ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs"));
        Assert.Contains("ApplyLayerCornerRadius(window,mode,frameRadius);", helper, StringComparison.Ordinal);
    }

    // ===================== Чистая политика: радиус = авторитету среды =====================

    [Fact]
    public void FrameRadius_MatchesAuthorityPerEnvironment()
    {
        // Локально Win11 + композиция: авторитет формы — DWM, рамка по системному радиусу.
        var dwm = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true, DwmRounded: true, WindowShown: true, Maximized: false,
            CompositionEnabled: true, OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius, SystemRadius: 8));
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.DwmRounded, dwm.Policy);
        Assert.Equal(8, dwm.Radius);

        // RDP: DWM фактически НЕ скругляет — авторитет формы регион (ContentRadius).
        // На Windows 11 с композицией радиус унифицирован с системным (8) под
        // best-effort DWMWCP_ROUND (issue #195-D).
        var rdp = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true, DwmRounded: false, WindowShown: true, Maximized: false,
            CompositionEnabled: true, OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius, SystemRadius: 8,
            RemoteSession: true));
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, rdp.Policy);
        Assert.Equal(8, rdp.Radius);

        // RDP: DWM фактически скругляет (DWMWCS_ROUNDED), но клиент RDP окно не клипует —
        // авторитет формы всё равно регион (ContentRadius), радиус системный (8).
        var rdpRounded = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
            DwmStateKnown: true, DwmRounded: true, WindowShown: true, Maximized: false,
            CompositionEnabled: true, OsRoundsWindows: true,
            ContentCornerRadius: WindowSizeMath.DefaultContentCornerRadius, SystemRadius: 8,
            RemoteSession: true));
        Assert.Equal(WindowSizeMath.FrameCornerPolicy.ContentRadius, rdpRounded.Policy);
        Assert.Equal(8, rdpRounded.Radius);
    }
}
