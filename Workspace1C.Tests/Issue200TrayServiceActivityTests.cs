using System;
using System.Threading.Tasks;
using Workspace1C.Services;
using Xunit;

#if !LINUX
using System.Drawing;
using System.Drawing.Imaging;
#endif

namespace Workspace1C.Tests;

/// <summary>
/// Issue #200 «Индикация работы со службами»: индикатор обработки команды по работе
/// со службами в трее. Проверяется чистая логика <see cref="TrayServiceActivityIcon"/>
/// (состояние Idle/Busy, счётчик «на всю группу целиком», гарантированный сброс в
/// <c>finally</c>), геометрия правого нижнего квадратика и платформенный композит
/// иконки (Windows/WPF — по пикселям). Avalonia-композит собирается только под
/// <c>#if LINUX</c> — на Windows проверяется исходник (source-guard).
/// </summary>
public sealed class Issue200TrayServiceActivityTests
{
    // ===================== Состояние Idle/Busy и счётчик =====================

    [Fact]
    public void Initially_Idle()
    {
        var icon = new TrayServiceActivityIcon();

        Assert.False(icon.IsBusy);
        Assert.Equal(TrayServiceActivity.Idle, icon.State);
        Assert.Equal(0, icon.BusyCount);
    }

    [Fact]
    public void Begin_SetsBusy_AndRaisesChangedOnce()
    {
        var icon = new TrayServiceActivityIcon();
        var raised = 0;
        icon.Changed += (_, _) => raised++;

        icon.Begin();

        Assert.True(icon.IsBusy);
        Assert.Equal(TrayServiceActivity.Busy, icon.State);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void SecondBegin_DoesNotRaiseChangedAgain()
    {
        var icon = new TrayServiceActivityIcon();
        var raised = 0;
        icon.Changed += (_, _) => raised++;

        icon.Begin();
        icon.Begin();

        Assert.True(icon.IsBusy);
        Assert.Equal(2, icon.BusyCount);
        // Переход Idle→Busy был один — событие одно (индикатор для группы не мигает).
        Assert.Equal(1, raised);
    }

    /// <summary>
    /// Счётчик «на всю группу целиком»: для группы служб Begin/End вызываются один раз
    /// на весь пакет. Пока есть хотя бы одна активная операция — индикатор Busy; в Idle
    /// иконка возвращается только после завершения последней.
    /// </summary>
    [Fact]
    public void Group_OneIndicatorPerGroup_UntilLastOperationCompletes()
    {
        var icon = new TrayServiceActivityIcon();

        // Группа: один Begin на пакет.
        icon.Begin();
        Assert.True(icon.IsBusy);

        // Параллельно началась ещё одна операция (например из другого окна).
        icon.Begin();
        Assert.True(icon.IsBusy);

        // Первая завершилась — вторая ещё идёт: индикатор остаётся.
        icon.End();
        Assert.True(icon.IsBusy);

        // Завершилась последняя — обычная иконка.
        icon.End();
        Assert.False(icon.IsBusy);
        Assert.Equal(TrayServiceActivity.Idle, icon.State);
    }

    [Fact]
    public void End_WithoutBegin_StaysIdle()
    {
        var icon = new TrayServiceActivityIcon();
        var raised = 0;
        icon.Changed += (_, _) => raised++;

        icon.End();

        Assert.False(icon.IsBusy);
        Assert.Equal(0, icon.BusyCount);
        Assert.Equal(0, raised);
    }

    [Fact]
    public void Reset_ReturnsToIdle_AndRaisesChanged()
    {
        var icon = new TrayServiceActivityIcon();
        icon.Begin();
        icon.Begin();
        var raised = 0;
        icon.Changed += (_, _) => raised++;

        icon.Reset();

        Assert.False(icon.IsBusy);
        Assert.Equal(0, icon.BusyCount);
        Assert.Equal(1, raised);
    }

    // ===================== Гарантированный сброс в finally =====================

    [Fact]
    public void Run_ResetsToIdle_OnSuccess()
    {
        var icon = new TrayServiceActivityIcon();

        icon.Run(() => Assert.True(icon.IsBusy));

        Assert.False(icon.IsBusy);
    }

    [Fact]
    public void Run_ResetsToIdle_OnException()
    {
        var icon = new TrayServiceActivityIcon();

        Assert.Throws<InvalidOperationException>(() =>
            icon.Run(() => throw new InvalidOperationException("boom")));

        // Сброс в finally — иконка гарантированно возвращается в обычную.
        Assert.False(icon.IsBusy);
        Assert.Equal(0, icon.BusyCount);
    }

    [Fact]
    public async Task RunAsync_ResetsToIdle_OnSuccess()
    {
        var icon = new TrayServiceActivityIcon();

        await icon.RunAsync(() =>
        {
            Assert.True(icon.IsBusy);
            return Task.CompletedTask;
        });

        Assert.False(icon.IsBusy);
    }

    [Fact]
    public async Task RunAsync_ResetsToIdle_OnException()
    {
        var icon = new TrayServiceActivityIcon();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            icon.RunAsync(() => throw new InvalidOperationException("boom")));

        Assert.False(icon.IsBusy);
    }

    // ===================== Геометрия правого нижнего квадратика =====================

    [Fact]
    public void Geometry_RightBottomSquare_IsSymmetricToLeftTop()
    {
        const float size = 16f;
        var (cellX, cellY, cellSide) = TrayServiceActivityIconLayout.RightBottomCellRect(size);
        var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(size);

        // Ячейка правого нижнего квадратика зеркальна левому верхнему: тот лежит
        // в [margin, margin+side], эта — в [size-margin-side, size-margin].
        var margin = size * TrayServiceActivityIconLayout.SquareMarginFraction;
        Assert.Equal(size - margin - cellSide, cellX, 3);
        Assert.Equal(size - margin - cellSide, cellY, 3);
        Assert.Equal(size - margin, cellX + cellSide, 3);

        // Индикатор — внутри ячейки: дополнительный внутренний отступ (inset) с каждой стороны.
        var inset = size * TrayServiceActivityIconLayout.SquareInsetFraction;
        Assert.Equal(cellX + inset, x, 3);
        Assert.Equal(cellY + inset, y, 3);
        Assert.Equal(cellSide - 2f * inset, side, 3);
        Assert.True(side > 0);
    }

    [Fact]
    public void Geometry_CornerRadius_IsPositiveAndProportional()
    {
        const float smallSide = 10f;
        const float largeSide = 40f;
        var smallRadius = TrayServiceActivityIconLayout.SquareCornerRadius(smallSide);
        var largeRadius = TrayServiceActivityIconLayout.SquareCornerRadius(largeSide);

        // Радиус строго положителен и меньше половины стороны (иначе форма не «квадрат со скруглением»).
        Assert.True(smallRadius > 0f);
        Assert.True(smallRadius < 0.5f * smallSide);
        Assert.True(largeRadius > 0f);
        Assert.True(largeRadius < 0.5f * largeSide);

        // Пропорционален стороне: доля одинакова для любого размера.
        Assert.Equal(smallRadius / smallSide, largeRadius / largeSide, 3);
        Assert.Equal(TrayServiceActivityIconLayout.SquareCornerRadiusFraction, smallRadius / smallSide, 3);
    }

    [Fact]
    public void Geometry_Indicator_IsInsetFromCell()
    {
        const float size = 32f;
        var (cellX, cellY, cellSide) = TrayServiceActivityIconLayout.RightBottomCellRect(size);
        var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(size);

        // Левая/верхняя кромки индикатора строго правее/ниже кромок ячейки,
        // правая/нижняя — строго левее/выше: со всех сторон зазор до чёрной рамки.
        Assert.True(x > cellX, $"левая кромка индикатора ({x}) не правее кромки ячейки ({cellX})");
        Assert.True(y > cellY, $"верхняя кромка индикатора ({y}) не ниже кромки ячейки ({cellY})");
        Assert.True(x + side < cellX + cellSide, "правая кромка индикатора не левее кромки ячейки");
        Assert.True(y + side < cellY + cellSide, "нижняя кромка индикатора не выше кромки ячейки");
        Assert.True(side < cellSide, "индикатор не меньше ячейки");
        Assert.True(TrayServiceActivityIconLayout.SquareInsetFraction > 0f);
    }

    [Fact]
    public void Geometry_PointClassification()
    {
        const float size = 16f;
        var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(size);

        // Центр правого нижнего квадратика — внутри.
        Assert.True(TrayServiceActivityIconLayout.IsInsideRightBottomSquare(
            size, x + side / 2f, y + side / 2f));
        // Левый верхний угол (там уже закрашен квадратик app.ico) — снаружи.
        Assert.False(TrayServiceActivityIconLayout.IsInsideRightBottomSquare(size, 2f, 2f));
    }

    // ===================== Композит иконки (Windows/WPF) =====================

#if !LINUX
    [Fact]
    public void ComposeBitmap_Idle_KeepsBasePixels()
    {
        using var baseBmp = SolidBitmap(16, Color.Red);

        using var idle = TrayServiceActivityIcon.ComposeBitmap(baseBmp, busy: false);

        var accent = ColorTranslator.FromHtml(TrayServiceActivityIconLayout.AccentColorHex);
        // Idle — без правого нижнего квадратика: в центре квадратика базовая заливка.
        var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(16);
        var center = idle.GetPixel((int)(x + side / 2), (int)(y + side / 2));
        Assert.NotEqual(accent.ToArgb(), center.ToArgb());
        Assert.Equal(Color.Red.ToArgb(), center.ToArgb());
    }

    [Fact]
    public void ComposeBitmap_Busy_PaintsRightBottomSquare_WithAccent()
    {
        using var baseBmp = SolidBitmap(16, Color.Red);

        using var busy = TrayServiceActivityIcon.ComposeBitmap(baseBmp, busy: true);

        var accent = ColorTranslator.FromHtml(TrayServiceActivityIconLayout.AccentColorHex);
        var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(16);

        // Внутри правого нижнего квадратика — акцентный цвет.
        var center = busy.GetPixel((int)(x + side / 2), (int)(y + side / 2));
        Assert.Equal(accent.ToArgb(), center.ToArgb());

        // Левый верхний угол не тронут (там квадратик уже закрашен в самом app.ico).
        Assert.Equal(Color.Red.ToArgb(), busy.GetPixel(2, 2).ToArgb());
    }

    [Fact]
    public void ComposeBitmap_Busy_DoesNotPaintFrame()
    {
        const int size = 64;
        using var baseBmp = SolidBitmap(size, Color.Red);

        using var busy = TrayServiceActivityIcon.ComposeBitmap(baseBmp, busy: true);

        var accent = ColorTranslator.FromHtml(TrayServiceActivityIconLayout.AccentColorHex).ToArgb();
        var (cellX, cellY, cellSide) = TrayServiceActivityIconLayout.RightBottomCellRect(size);

        // Ни один акцентный пиксель не должен выйти за пределы ячейки — иначе задет
        // чёрный зазор (рамка) между ячейками.
        for (var py = 0; py < size; py++)
        {
            for (var px = 0; px < size; px++)
            {
                if (busy.GetPixel(px, py).ToArgb() != accent)
                    continue;
                Assert.True(
                    px >= cellX && px <= cellX + cellSide && py >= cellY && py <= cellY + cellSide,
                    $"Акцентный пиксель ({px},{py}) вне ячейки — задета чёрная рамка.");
            }
        }

        // Явная проверка пикселя в зазоре между ячейками (перекрестье рамки) — остаётся базовым.
        var frame = busy.GetPixel((int)(size / 2f), (int)(size / 2f));
        Assert.NotEqual(accent, frame.ToArgb());
        Assert.Equal(Color.Red.ToArgb(), frame.ToArgb());
    }

    [Fact]
    public void ComposeBitmap_Busy_CornerIsRounded()
    {
        const int size = 64;
        using var baseBmp = SolidBitmap(size, Color.Red);

        using var busy = TrayServiceActivityIcon.ComposeBitmap(baseBmp, busy: true);

        var accent = ColorTranslator.FromHtml(TrayServiceActivityIconLayout.AccentColorHex).ToArgb();
        var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(size);

        // Крайний угловой пиксель bbox индикатора срезан скруглением — не чистый акцент.
        var cornerX = (int)Math.Ceiling(x);
        var cornerY = (int)Math.Ceiling(y);
        Assert.NotEqual(accent, busy.GetPixel(cornerX, cornerY).ToArgb());

        // Середина верхней кромки — чистый акцент (форма скруглённого квадрата).
        var midX = (int)(x + side / 2f);
        Assert.Equal(accent, busy.GetPixel(midX, cornerY).ToArgb());
    }

    [Fact]
    public void ComposeBitmap_Busy_HasAntiAliasedEdge()
    {
        const int size = 64;
        using var baseBmp = SolidBitmap(size, Color.Red);

        using var busy = TrayServiceActivityIcon.ComposeBitmap(baseBmp, busy: true);

        var accent = ColorTranslator.FromHtml(TrayServiceActivityIconLayout.AccentColorHex).ToArgb();
        var background = Color.Red.ToArgb();
        var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(size);

        // На границе индикатора должен найтись пиксель-смесь (ни чистый фон, ни чистый акцент).
        var foundBlend = false;
        var left = Math.Max(0, (int)Math.Floor(x) - 1);
        var right = Math.Min(size - 1, (int)Math.Ceiling(x + side) + 1);
        var top = Math.Max(0, (int)Math.Floor(y) - 1);
        var bottom = Math.Min(size - 1, (int)Math.Ceiling(y + side) + 1);
        for (var py = top; py <= bottom && !foundBlend; py++)
        {
            for (var px = left; px <= right; px++)
            {
                var argb = busy.GetPixel(px, py).ToArgb();
                if (argb != accent && argb != background)
                {
                    foundBlend = true;
                    break;
                }
            }
        }

        Assert.True(foundBlend, "На границе индикатора нет пикселя-смеси — антиалиасинг не работает.");
    }

    [Fact]
    public void ComposeIcon_BusyAndIdle_Differ()
    {
        using var baseBmp = SolidBitmap(16, Color.Red);
        using var baseIcon = Icon.FromHandle(baseBmp.GetHicon());

        using var idle = TrayServiceActivityIcon.ComposeIcon(baseIcon, busy: false);
        using var busy = TrayServiceActivityIcon.ComposeIcon(baseIcon, busy: true);

        using var idleBmp = idle.ToBitmap();
        using var busyBmp = busy.ToBitmap();
        var accent = ColorTranslator.FromHtml(TrayServiceActivityIconLayout.AccentColorHex).ToArgb();
        var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(16);
        var px = (int)(x + side / 2);
        var py = (int)(y + side / 2);

        Assert.NotEqual(idleBmp.GetPixel(px, py).ToArgb(), busyBmp.GetPixel(px, py).ToArgb());
        Assert.Equal(accent, busyBmp.GetPixel(px, py).ToArgb());
    }

    [Fact]
    public void Compose_ReturnsBusyComposition_WhenActivityIsBusy()
    {
        using var baseBmp = SolidBitmap(16, Color.Red);
        using var baseIcon = Icon.FromHandle(baseBmp.GetHicon());

        var activity = new TrayServiceActivityIcon();
        using var idle = activity.Compose(baseIcon);
        var accent = ColorTranslator.FromHtml(TrayServiceActivityIconLayout.AccentColorHex).ToArgb();
        var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(16);
        var px = (int)(x + side / 2);
        var py = (int)(y + side / 2);

        using (var idleBmp = idle.ToBitmap())
            Assert.NotEqual(accent, idleBmp.GetPixel(px, py).ToArgb());

        activity.Begin();
        using var busy = activity.Compose(baseIcon);
        using (var busyBmp = busy.ToBitmap())
            Assert.Equal(accent, busyBmp.GetPixel(px, py).ToArgb());

        activity.End();
        using var idleAgain = activity.Compose(baseIcon);
        using (var idleAgainBmp = idleAgain.ToBitmap())
            Assert.NotEqual(accent, idleAgainBmp.GetPixel(px, py).ToArgb());
    }

    private static Bitmap SolidBitmap(int size, Color color)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(color);
        return bmp;
    }
#endif

    // ===================== Source-guard: Avalonia-композит =====================

    /// <summary>
    /// Avalonia-композит собирается только под <c>#if LINUX</c> (как в проекте);
    /// на Windows его проверяем по исходнику: тот же сервис, Skia-рендер и закраска
    /// правого нижнего квадратика.
    /// </summary>
    [Fact]
    public void Avalonia_Composite_SourceGuards()
    {
        var path = System.IO.Path.Combine(
            FindRepoRoot(), "Workspace1C", "Services", "TrayServiceActivityIcon.Avalonia.cs");
        Assert.True(System.IO.File.Exists(path), $"Файл не найден: {path}");

        var code = System.IO.File.ReadAllText(path);
        Assert.Contains("#if LINUX", code, StringComparison.Ordinal);
        Assert.Contains("RenderTargetBitmap", code, StringComparison.Ordinal);
        Assert.Contains("RightBottomSquare", code, StringComparison.Ordinal);
        Assert.Contains("AccentColorHex", code, StringComparison.Ordinal);
        // Скруглённая форма индикатора (Avalonia Rectangle с RadiusX/RadiusY или Border) и радиус.
        Assert.True(
            code.Contains("RadiusX", StringComparison.Ordinal) ||
            code.Contains("RadiusY", StringComparison.Ordinal) ||
            code.Contains("Border", StringComparison.Ordinal),
            "Avalonia-композит должен рисовать скруглённую форму (RadiusX/RadiusY или Border).");
        Assert.Contains("SquareCornerRadius", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// WPF-композит (<c>TrayServiceActivityIcon.Windows.cs</c>) должен рисовать скруглённый
    /// индикатор с антиалиасингом вторым проходом. Проверяем по исходнику — одинаково на обеих ОС.
    /// </summary>
    [Fact]
    public void Windows_Composite_SourceGuards()
    {
        var path = System.IO.Path.Combine(
            FindRepoRoot(), "Workspace1C", "Services", "TrayServiceActivityIcon.Windows.cs");
        Assert.True(System.IO.File.Exists(path), $"Файл не найден: {path}");

        var code = System.IO.File.ReadAllText(path);
        Assert.Contains("RightBottomSquare", code, StringComparison.Ordinal);
        Assert.Contains("SquareCornerRadius", code, StringComparison.Ordinal);
        Assert.Contains("AntiAlias", code, StringComparison.Ordinal);
        Assert.Contains("AddArc", code, StringComparison.Ordinal);
        Assert.Contains("FillPath", code, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "Workspace1C", "Views")) &&
                System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "Workspace1C.Tests")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Корень репозитория не найден из тестового каталога.");
    }
}
