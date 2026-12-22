using System;
using System.Globalization;
using System.Windows.Data;

namespace AcuTools.Shared.Converters
{
    /// <summary>
    /// Enables a row's Clean button when no cleanup is running, or when the running cleanup is for that very row (so it can be canceled).
    /// Values: CanClean, row item, cleaning item.
    /// </summary>
    public class CleanRowButtonStateConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length != 3)
                return false;

            return values[0] is true || (values[1] != null && ReferenceEquals(values[1], values[2]));
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>Returns <c>true</c> when both bound values are the same non-null instance.</summary>
    public class ReferenceMatchConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values.Length == 2 && values[0] != null && ReferenceEquals(values[0], values[1]);

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
