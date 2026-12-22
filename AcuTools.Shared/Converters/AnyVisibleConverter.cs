using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;

namespace AcuTools.Shared.Converters
{
    /// <summary>Returns <see cref="Visibility.Visible"/> when any of the bound <see cref="Visibility"/> values is visible.</summary>
    public class AnyVisibleConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values.Any(v => v is Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
