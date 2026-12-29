#if LINUX
using System;
using System.Collections.Concurrent;
using System.IO;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Workspace1C.Services;

/// <summary>
/// Генератор мини-иконок 16×16 для пунктов нативного меню трея на Linux (issue #241):
/// цветные кружки статусов служб и цветные значки действий (Запустить / Остановить /
/// Пауза / Продолжить / Перезапустить / Настроить). Кешируется по ключу, не требует
/// внешних файлов ресурсов.
/// </summary>
internal static class TrayMenuIconFactory
{
    private const int Size = 16;
    private static readonly ConcurrentDictionary<string, Bitmap> Cache = new(StringComparer.Ordinal);

    public static Bitmap ForStatusHex(string? hex)
    {
        var key = "dot:" + (hex ?? "#6B7280");
        return Cache.GetOrAdd(key, _ =>
        {
            var (r, g, b) = ParseHex(hex, 0x6B, 0x72, 0x80);
            return Render(pixels =>
            {
                const double cx = 7.5, cy = 7.5, radius = 4.6;
                for (var y = 0; y < Size; y++)
                for (var x = 0; x < Size; x++)
                {
                    var dx = x - cx;
                    var dy = y - cy;
                    var dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist <= radius)
                        SetPixel(pixels, x, y, r, g, b, 255);
                    else if (dist <= radius + 1.0)
                        SetPixel(pixels, x, y, r, g, b, (byte)(255 * (radius + 1.0 - dist)));
                }
            });
        });
    }

    public static Bitmap ForAction(ServiceAction action)
    {
        var key = "act:" + action;
        return Cache.GetOrAdd(key, _ => action switch
        {
            ServiceAction.Start => RenderPlay(0x16, 0xA3, 0x4A),
            ServiceAction.Stop => RenderStop(0xDC, 0x26, 0x26),
            ServiceAction.Pause => RenderPause(0xD9, 0x77, 0x06),
            ServiceAction.Continue => RenderPlay(0x25, 0x63, 0xEB),
            ServiceAction.Restart => RenderRestart(0x25, 0x63, 0xEB),
            _ => ForStatusHex("#6B7280")
        });
    }

    public static Bitmap ForSettings()
    {
        return Cache.GetOrAdd("act:settings", _ => RenderRing(0x6B, 0x72, 0x80));
    }

    private static Bitmap RenderPlay(byte r, byte g, byte b) => Render(pixels =>
    {
        for (var y = 3; y <= 12; y++)
        {
            var half = Math.Abs(y - 7.5);
            var maxX = (int)Math.Round(12.5 - half * 1.45);
            for (var x = 4; x <= maxX; x++)
                SetPixel(pixels, x, y, r, g, b, 255);
        }
    });

    private static Bitmap RenderStop(byte r, byte g, byte b) => Render(pixels =>
    {
        for (var y = 4; y <= 11; y++)
        for (var x = 4; x <= 11; x++)
            SetPixel(pixels, x, y, r, g, b, 255);
    });

    private static Bitmap RenderPause(byte r, byte g, byte b) => Render(pixels =>
    {
        for (var y = 3; y <= 12; y++)
        {
            for (var x = 4; x <= 6; x++)
                SetPixel(pixels, x, y, r, g, b, 255);
            for (var x = 9; x <= 11; x++)
                SetPixel(pixels, x, y, r, g, b, 255);
        }
    });

    private static Bitmap RenderRestart(byte r, byte g, byte b) => Render(pixels =>
    {
        const double cx = 7.5, cy = 7.5;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var dx = x - cx;
            var dy = y - cy;
            var dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist >= 3.6 && dist <= 5.6 && !(dx > 1.5 && dy < -1.0))
                SetPixel(pixels, x, y, r, g, b, 255);
        }
        // Стрелка вверху справа.
        for (var x = 9; x <= 13; x++)
            SetPixel(pixels, x, 4, r, g, b, 255);
        for (var y = 2; y <= 6; y++)
            SetPixel(pixels, 11, y, r, g, b, 255);
    });

    private static Bitmap RenderRing(byte r, byte g, byte b) => Render(pixels =>
    {
        const double cx = 7.5, cy = 7.5;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var dist = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            if (dist >= 2.6 && dist <= 5.2)
                SetPixel(pixels, x, y, r, g, b, 255);
        }
    });

    private static Bitmap Render(Action<byte[]> draw)
    {
        var pixels = new byte[Size * Size * 4];
        draw(pixels);
        var wb = new WriteableBitmap(
            new PixelSize(Size, Size),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Unpremul);
        using (var fb = wb.Lock())
        {
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, fb.Address, pixels.Length);
        }
        return wb;
    }

    private static void SetPixel(byte[] pixels, int x, int y, byte r, byte g, byte b, byte a)
    {
        if ((uint)x >= Size || (uint)y >= Size)
            return;
        var idx = (y * Size + x) * 4;
        pixels[idx + 0] = b;
        pixels[idx + 1] = g;
        pixels[idx + 2] = r;
        pixels[idx + 3] = a;
    }

    private static (byte R, byte G, byte B) ParseHex(string? hex, byte dr, byte dg, byte db)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return (dr, dg, db);
        var s = hex.Trim().TrimStart('#');
        if (s.Length == 6
            && byte.TryParse(s.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, null, out var r)
            && byte.TryParse(s.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, null, out var g)
            && byte.TryParse(s.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
            return (r, g, b);
        return (dr, dg, db);
    }
}
#endif
