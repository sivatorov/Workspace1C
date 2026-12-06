#if WINDOWS
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Workspace1C.Services;

/// <summary>
/// Платформенный композит иконки трея для Windows/WPF (issue #200): рисует базовую
/// иконку (<c>System.Drawing.Icon</c>) и, если операция активна, закрашивает
/// <b>правый нижний</b> квадратик акцентным цветом — зеркально постоянно закрашенному
/// левому верхнему квадратику <c>app.ico</c>. Композиты Idle/Busy кэшируются по базовой
/// иконке, чтобы не пересобирать картинку на каждое нажатие.
/// </summary>
public sealed partial class TrayServiceActivityIcon
{
    private readonly object _composeGate = new();
    private Icon? _baseIcon;
    private Icon? _idleIcon;
    private Icon? _busyIcon;

    /// <summary>
    /// Иконка для текущего состояния: обычная (Idle) либо с индикатором (Busy).
    /// Композиты строятся один раз на базовую иконку и переиспользуются.
    /// </summary>
    public Icon Compose(Icon baseIcon)
    {
        ArgumentNullException.ThrowIfNull(baseIcon);
        lock (_composeGate)
        {
            if (!ReferenceEquals(_baseIcon, baseIcon))
            {
                _idleIcon?.Dispose();
                _busyIcon?.Dispose();
                _baseIcon = baseIcon;
                _idleIcon = ComposeIcon(baseIcon, busy: false);
                _busyIcon = ComposeIcon(baseIcon, busy: true);
            }

            return (IsBusy ? _busyIcon : _idleIcon) ?? baseIcon;
        }
    }

    /// <summary>Освобождает кэш композитов (при смене/освобождении базовой иконки).</summary>
    public void ResetIconCache()
    {
        lock (_composeGate)
        {
            _idleIcon?.Dispose();
            _busyIcon?.Dispose();
            _idleIcon = null;
            _busyIcon = null;
            _baseIcon = null;
        }
    }

    /// <summary>Рисует базовую иконку и, если <paramref name="busy"/>, закрашивает правый нижний квадратик.</summary>
    public static Icon ComposeIcon(Icon baseIcon, bool busy)
    {
        ArgumentNullException.ThrowIfNull(baseIcon);
        using var source = baseIcon.ToBitmap();
        using var composed = ComposeBitmap(source, busy);
        var handle = composed.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(handle);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    /// <summary>
    /// Рисует базовую картинку и, если <paramref name="busy"/>, закрашивает правый нижний
    /// квадратик акцентным цветом. Чистый пиксельный композит — используется и иконкой, и тестами.
    /// </summary>
    public static Bitmap ComposeBitmap(Bitmap baseBitmap, bool busy)
    {
        ArgumentNullException.ThrowIfNull(baseBitmap);
        var width = baseBitmap.Width;
        var height = baseBitmap.Height;
        var result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(result))
        {
            // Первый проход — базовая картинка «как есть» (без интерполяции и сглаживания).
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(baseBitmap, new Rectangle(0, 0, width, height));

            if (busy)
            {
                // Второй проход — индикатор: скруглённый прямоугольник с антиалиасингом,
                // наложенный поверх базовой картинки (SourceOver).
                g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                var size = Math.Min(width, height);
                var (x, y, side) = TrayServiceActivityIconLayout.RightBottomSquare(size);
                var radius = TrayServiceActivityIconLayout.SquareCornerRadius(side);
                using var path = RoundedRectanglePath(x, y, side, radius);
                using var brush = new SolidBrush(
                    ColorTranslator.FromHtml(TrayServiceActivityIconLayout.AccentColorHex));
                g.FillPath(brush, path);
            }
        }

        return result;
    }

    /// <summary>Путь скруглённого квадрата (4 дуги + соединяющие линии) для антиалиасинговой заливки.</summary>
    private static GraphicsPath RoundedRectanglePath(float x, float y, float side, float radius)
    {
        var diameter = radius * 2f;
        var path = new GraphicsPath();
        path.AddArc(x, y, diameter, diameter, 180f, 90f);
        path.AddArc(x + side - diameter, y, diameter, diameter, 270f, 90f);
        path.AddArc(x + side - diameter, y + side - diameter, diameter, diameter, 0f, 90f);
        path.AddArc(x, y + side - diameter, diameter, diameter, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);
}
#endif
