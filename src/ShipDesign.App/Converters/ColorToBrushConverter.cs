using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using ShipDesign.Core.Procedural;

namespace ShipDesign.App.Converters;

public sealed class ColorToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        Color c => new SolidColorBrush(c),

        // Core's own colour type, so a livery swatch can bind straight to the record the palette is
        // declared in rather than needing a view model wrapped around four fields that are already
        // exactly what the button wants to paint.
        ShipColor s => new SolidColorBrush(Color.FromRgb(
            (byte)(Math.Clamp(s.R, 0f, 1f) * 255),
            (byte)(Math.Clamp(s.G, 0f, 1f) * 255),
            (byte)(Math.Clamp(s.B, 0f, 1f) * 255))),

        _ => Brushes.Transparent,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
