using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ThreeDHelper.Ui.Views;

public class PresentToVisibleConverter : IValueConverter
{
    protected virtual bool Invert => false;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not (null or "" or false or 0) != Invert ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class AbsentToVisibleConverter : PresentToVisibleConverter
{
    protected override bool Invert => true;
}
