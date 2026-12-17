using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace PDFWorkbench.Presentation.Views;

/// <summary>True -> GridLength(parameter), False -> 0. Used to show/hide side panes.</summary>
public sealed class BoolToGridLengthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var width = parameter is string s && double.TryParse(s, CultureInfo.InvariantCulture, out var w) ? w : 240;
        return value is true ? new GridLength(width) : new GridLength(0);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
