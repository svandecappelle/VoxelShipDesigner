using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ShipDesign.App.Converters;

/// <summary>
/// Shows something only when a count is above zero.
///
/// For the warnings the HUD carries. A line reading "buried 0" is a warning light that is on all
/// the time, which is the same as no warning light at all; the count only means anything when it is
/// telling you something has gone wrong.
/// </summary>
public sealed class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int count && count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
