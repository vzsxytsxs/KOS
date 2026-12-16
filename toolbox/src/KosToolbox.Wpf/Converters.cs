using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace KosToolbox.Views;

public sealed class InverseBoolToVisibility : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Visible when the value is neither null nor empty text.</summary>
public sealed class NotEmptyToVisibility : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is null or "" ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
