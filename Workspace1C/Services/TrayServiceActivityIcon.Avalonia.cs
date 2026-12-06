#if LINUX
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Workspace1C.Services;

/// <summary>
/// Платформенный композит иконки трея для Avalonia/Linux (issue #200): рисует базовую
/// картинку (<see cref="Bitmap"/>) и, если операция активна, закрашивает <b>правый
/// нижний</b> квадратик акцентным цветом — зеркально постоянно закрашенному левому
/// верхнему квадратику <c>app.ico</c>. Композиты Idle/Busy кэшируются по базовой
/// картинке, чтобы не пересобирать иконку на каждое нажатие.
/// </summary>
public sealed partial class TrayServiceActivityIcon
{
    private readonly object _composeGate = new();
    private Bitmap? _baseBitmap;
    private WindowIcon? _idleIcon;
    private WindowIcon? _busyIcon;

    /// <summary>
    /// Иконка трея для текущего состояния: обычная (Idle) либо с индикатором (Busy).
    /// Композиты строятся один раз на базовую картинку и переиспользуются.
    /// </summary>
    public WindowIcon? Compose(Bitmap baseBitmap)
    {
        ArgumentNullException.ThrowIfNull(baseBitmap);
        lock (_composeGate)
        {
            if (!ReferenceEquals(_baseBitmap, baseBitmap))
            {
                _baseBitmap = baseBitmap;
                _idleIcon = ComposeIcon(baseBitmap, busy: false);
                _busyIcon = ComposeIcon(baseBitmap, busy: true);
            }

            return IsBusy ? _busyIcon : _idleIcon;
        }
    }

    /// <summary>Освобождает кэш композитов (при смене/освобождении базовой картинки).</summary>
    public void ResetIconCache()
    {
        lock (_composeGate)
        {
            _idleIcon = null;
            _busyIcon = null;
            _baseBitmap = null;
        }
    }

    /// <summary>Рисует базовую картинку и, если <paramref name="busy"/>, закрашивает правый нижний квадратик.</summary>
    public static WindowIcon? ComposeIcon(Bitmap baseBitmap, bool busy)
    {
        ArgumentNullException.ThrowIfNull(baseBitmap);
        var width = baseBitmap.PixelSize.Width;
        var height = baseBitmap.PixelSize.Height;
        if (width <= 0 || height <= 0)
            return null;

        // Композит собирается из тех же примитивов, что и обычный интерфейс:
        // базовая картинка + (при Busy) акцентный квадратик справа-снизу.
        var canvas = new Canvas { Width = width, Height = height };

        var image = new Image { Source = baseBitmap, Width = width, Height = height };
        Canvas.SetLeft(image, 0);
        Canvas.SetTop(image, 0);
        canvas.Children.Add(image);

        if (busy)
        {
            // Скруглённый индикатор внутри ячейки: радиус скругления в стиле иконки,
            // Skia сглаживает края фигур по умолчанию (антиалиасинг).
            var size = Math.Min(width, height);
            var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(size);
            var radius = TrayServiceActivityIconLayout.SquareCornerRadius(side);
            var square = new Rectangle
            {
                Width = side,
                Height = side,
                RadiusX = radius,
                RadiusY = radius,
                Fill = new SolidColorBrush(Color.Parse(TrayServiceActivityIconLayout.AccentColorHex))
            };
            Canvas.SetLeft(square, x);
            Canvas.SetTop(square, y);
            canvas.Children.Add(square);
        }

        canvas.Measure(new Size(width, height));
        canvas.Arrange(new Rect(0, 0, width, height));

        var target = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        target.Render(canvas);
        return new WindowIcon(target);
    }
}
#endif
