using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #206 «Заливка поплыла» (цикл 1.0.2.2): стражи того, что при интерактивном
/// изменении размера окна регион HWND и WPF-клип скруглённого слоя следуют за размером
/// в ТОМ ЖЕ кадре, а прямоугольный backdrop DWM не «растягивается» вместе с окном.
/// <para>
/// Первопричина: при <c>WM_ENTERSIZEMOVE … WM_SIZE</c> backdrop не пересинхронизировался,
/// а прямоугольный слой растягивался с окном (в RDP особенно заметно). Решение:
/// снимать backdrop при входе в ресайз (<c>EnsureDwmBackdropForbidden</c>),
/// синхронный пересчёт региона в <c>WM_SIZE</c>, обновление WPF-клипа по
/// <c>SizeChanged</c> для главного окна И диалогов (единый механизм с #195).
/// </para>
/// </summary>
public sealed class Issue206ResizeRegionTests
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

    // ===================== WM_SIZE: синхронный регион + backdrop =====================

    [Fact]
    public void WmSize_ResizesRegionSynchronously_AndResyncsBackdrop()
    {
        // Регион пересчитывается СИНХРОННО в самом WM_SIZE (без Dispatcher.BeginInvoke),
        // и во время ресайза гарантируется снятый backdrop DWM (#206).
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        int sizeIdx = code.IndexOf("if (msg == WmSize)", StringComparison.Ordinal);
        int enterIdx = code.IndexOf("if (msg == WmEnterSizeMove)", sizeIdx, StringComparison.Ordinal);
        Assert.True(sizeIdx >= 0 && enterIdx > sizeIdx, "Не найден блок WM_SIZE");
        string sizeBlock = code[sizeIdx..enterIdx];

        Assert.Contains("ResizeWindowRegion(window,", sizeBlock, StringComparison.Ordinal);
        Assert.Contains("EnsureDwmBackdropForbidden(window)", sizeBlock, StringComparison.Ordinal);
        Assert.Contains("GetFrameTracking(window)?.Resizing == true", sizeBlock, StringComparison.Ordinal);
        // Никакого отложенного пересчёта в WM_SIZE.
        Assert.DoesNotContain("Dispatcher.BeginInvoke", sizeBlock, StringComparison.Ordinal);
        Assert.DoesNotContain("RefreshFrameCornerRadius", sizeBlock, StringComparison.Ordinal);
    }

    [Fact]
    public void WmEnterSizeMove_DropsRegionAndBackdropBeforeResize()
    {
        // Issue #206-A (1.0.2.6): при входе в интерактивный ресайз backdrop снимается ДО
        // растягивания, и регион СНИМАЕТСЯ (окно прямоугольное на время перетаскивания —
        // никакого SetWindowRgn на каждом WM_SIZE, нет «тряски» в RDP).
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        int enterIdx = code.IndexOf("if (msg == WmEnterSizeMove)", StringComparison.Ordinal);
        int exitIdx = code.IndexOf("if (msg == WmExitSizeMove)", enterIdx, StringComparison.Ordinal);
        Assert.True(enterIdx >= 0 && exitIdx > enterIdx, "Не найден блок WM_ENTERSIZEMOVE");
        string enterBlock = code[enterIdx..exitIdx];

        Assert.Contains("enterTracking.Resizing = true;", enterBlock, StringComparison.Ordinal);
        int ensure = enterBlock.IndexOf("EnsureDwmBackdropForbidden(window)", StringComparison.Ordinal);
        int remove = enterBlock.IndexOf("RemoveWindowRegion(window)", StringComparison.Ordinal);
        Assert.True(ensure >= 0, "Backdrop не снимается при входе в ресайз");
        Assert.True(remove > ensure,
            "Backdrop должен сниматься ДО RemoveWindowRegion (снятия региона)");
    }

    [Fact]
    public void ResizeWindowRegion_UsesSingleDiameterFromLastRegion()
    {
        // Диаметр для синхронного пересчёта берётся из единого расчёта WindowSizeMath
        // (сохранён в LastRegion) — формула не дублируется.
        var code = Squash(ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs"));
        Assert.Contains("tracking.LastRegion=region;", code, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowRegion(window,hwnd,tracking.LastRegion,redraw,force);", code,
            StringComparison.Ordinal);
    }

    // ===================== WPF: клип по SizeChanged (главное окно и диалоги) =====================

    [Fact]
    public void SizeChanged_ClipRegisteredForDialogAndMainWindow()
    {
        // Единый механизм: скругление (CornerRadius и Clip вместе) обновляется по
        // SizeChanged и у диалогов (contentHost), и у главного окна (ContentRoot) —
        // «плывущая» кромка исчезает (issue #195/#206, 1.0.2.3).
        var helper = Squash(ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs"));

        Assert.Contains(
            "contentHost.SizeChanged+=(_,_)=>ApplyContentHostRounding(window,contentHost);",
            helper, StringComparison.Ordinal);
        Assert.Contains(
            "contentRoot.SizeChanged+=(_,_)=>ApplyOutermostOpaqueLayerClip(window,contentRoot);",
            helper, StringComparison.Ordinal);
    }

    // ===================== Avalonia: клип следует за размером =====================

    [Theory]
    [InlineData("MainWindow.Avalonia.cs")]
    [InlineData("ModalWindowBase.cs")]
    public void Avalonia_ClipFollowsResize(string file)
    {
        // На Linux регион HWND не используется — скругление даёт managed-клип, который
        // ОБЯЗАН пересчитываться при изменении размера (паритет с WPF-регионом).
        var code = Squash(ReadProjectFile("Workspace1C", "Views", file));
        Assert.Contains("glass.SizeChanged+=(_,_)=>UpdateGlassClip();", code, StringComparison.Ordinal);
        Assert.Contains("newRectangleGeometry(newRect(size),radius,radius)", code, StringComparison.Ordinal);
    }

    // ===================== Чистая математика: диаметр региона =====================

    [Theory]
    [InlineData(1.0, 20)]
    [InlineData(1.25, 25)]
    [InlineData(1.5, 30)]
    [InlineData(2.0, 40)]
    public void RegionDiameter_StaysCeilRadiusScaleTwo(double scale, int expectedDiameter)
    {
        // Диаметр региона при ресайзе не «плывёт»: единый расчёт ceil(radius × scale × 2),
        // угловой радиус региона в DIP равен радиусу клипа/рамки.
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
    public void ResizeWindowRegion_SkipsWhenRegionNotApplied()
    {
        // Регион не нужен (Windows 11 с системным скруглением/maximized/opt-out): пересчёт
        // на WM_SIZE ничего не делает — backdrop/скругление не трогаются.
        var code = Squash(ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs"));
        Assert.Contains("if(!tracking.LastRegion.Apply)return;", code, StringComparison.Ordinal);
        Assert.Contains("tracking.RegionUpdateInProgress=true;", code, StringComparison.Ordinal);
        Assert.Contains("tracking.RegionUpdateInProgress=false;", code, StringComparison.Ordinal);
    }

    // ===================== #206-A: регион не пересоздаётся при ресайзе (jitter) =====================

    [Fact]
    public void WmSize_DuringResize_DoesNotRecreateRegion()
    {
        // Issue #206-A (1.0.2.6): во время интерактивного ресайза регион НЕ пересоздаётся
        // (SetWindowRgn на каждом кадре «колыхал» окно, в RDP особенно). Единственное
        // принудительное применение региона — на WM_EXITSIZEMOVE; снятие — на
        // WM_ENTERSIZEMOVE.
        var helper = Squash(ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs"));

        int sizeIdx = helper.IndexOf("if(msg==WmSize)", StringComparison.Ordinal);
        int enterIdx = helper.IndexOf("if(msg==WmEnterSizeMove)", sizeIdx, StringComparison.Ordinal);
        Assert.True(sizeIdx >= 0 && enterIdx > sizeIdx, "Не найден блок WM_SIZE");
        string sizeBlock = helper[sizeIdx..enterIdx];

        Assert.Contains("varresizing=GetFrameTracking(window)?.Resizing==true;", sizeBlock, StringComparison.Ordinal);
        Assert.Contains("if(resizing)", sizeBlock, StringComparison.Ordinal);
        Assert.Contains("EnsureDwmBackdropForbidden(window)", sizeBlock, StringComparison.Ordinal);
        // Регион пересоздаётся только ВНЕ ресайза (по готовому размеру окна).
        Assert.Contains("ResizeWindowRegion(window,redraw:true);", sizeBlock, StringComparison.Ordinal);
        Assert.DoesNotContain("ResizeWindowRegion(window,redraw:!resizing);", sizeBlock, StringComparison.Ordinal);

        // Финальное применение региона — ровно одно, на WM_EXITSIZEMOVE; снятие — на входе.
        Assert.Contains("ResizeWindowRegion(window,redraw:true,force:true);", helper, StringComparison.Ordinal);
        Assert.Contains("RemoveWindowRegion(window);", helper, StringComparison.Ordinal);
    }
}
