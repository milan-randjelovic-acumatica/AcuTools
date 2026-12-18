using Microsoft.TeamFoundation.Build.WebApi;
using System;
using System.Globalization;
using System.Windows.Data;

namespace AcuTools.Shared.Converters
{
    /// <summary>
    /// Converts a <see cref="Build"/> to its display status: the result for a completed build, otherwise the current status.
    /// </summary>
    public class BuildStatusConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is Build build ? GetDisplayStatus(build) : string.Empty;
        }

        public static string GetDisplayStatus(Build build)
        {
            if (build.Status == BuildStatus.Completed && build.Result.HasValue)
                return SplitWords(build.Result.Value.ToString());

            return build.Status.HasValue ? SplitWords(build.Status.Value.ToString()) : string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();

        private static string SplitWords(string text)
            => System.Text.RegularExpressions.Regex.Replace(text, "(?<=[a-z])(?=[A-Z])", " ");
    }
}
