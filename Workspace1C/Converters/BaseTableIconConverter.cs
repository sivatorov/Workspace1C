#if WINDOWS
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C.Converters;

/// <summary>
/// Конвертер для отображения цветного значка информационной базы в строках
/// табличного (древовидного) списка (WPF). Поддерживает режимы через ConverterParameter:
/// «Geometry» (контур значка), «Background» (фон бейджа), «Foreground» (цвет контура).
/// Кэширует замороженные Geometry и SolidColorBrush для плавной прокрутки списка.
/// </summary>
public sealed class BaseTableIconConverter : IMultiValueConverter
{
    private static readonly ConcurrentDictionary<string, Geometry> GeometryCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, SolidColorBrush> BrushCache = new(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        Infobase? ib = null;
        if (values.Length > 0)
        {
            if (values[0] is Infobase direct)
                ib = direct;
            else if (values[0] is PinnedInfobaseItem pinned)
                ib = pinned.Base;
        }

        if (ib is null)
            return null;

        var mode = parameter as string ?? "Geometry";
        var desc = CardIconResolver.Resolve(ib);
        var isDark = string.Equals(ThemeManager.CurrentTheme, ThemeManager.DarkThemeName, StringComparison.Ordinal);

        return mode switch
        {
            "Background" => GetBrush(isDark ? desc.DarkBackgroundHex : desc.LightBackgroundHex),
            "Foreground" => GetBrush(isDark ? desc.DarkForegroundHex : desc.LightForegroundHex),
            _ => GetGeometry(desc.SvgPathData)
        };
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private static Geometry GetGeometry(string pathData)
    {
        return GeometryCache.GetOrAdd(pathData, data =>
        {
            var g = Geometry.Parse(data);
            g.Freeze();
            return g;
        });
    }

    private static SolidColorBrush GetBrush(string hex)
    {
        return BrushCache.GetOrAdd(hex, h =>
        {
            try
            {
                var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h));
                b.Freeze();
                return b;
            }
            catch
            {
                return Brushes.Transparent;
            }
        });
    }
}
#endif
