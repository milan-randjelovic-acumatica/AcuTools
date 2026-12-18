using AcuTools.Services.Common;
using AcuTools.Shared.Converters;
using Microsoft.TeamFoundation.Build.WebApi;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace AcuTools.Shared
{
    // Column filters of the instances and packages grids. The filters apply to the full lists, because the grids only hold the current page.
    public partial class AcuToolsView
    {
        // The cells format values with the default binding culture (en-US), so the filters must match the displayed text.
        private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("en-US");

        private static readonly Dictionary<string, Func<IISApp, string>> InstanceColumns = new Dictionary<string, Func<IISApp, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Instance"] = a => a.InstanceName,
            ["Status"] = a => a.Status,
            ["Version"] = a => a.DatabaseVersion,
            ["Installed On"] = a => a.InstalledOn.ToString("d", DisplayCulture),
        };

        private static readonly Dictionary<string, Func<Build, string>> PackageColumns = new Dictionary<string, Func<Build, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Build"] = b => b.BuildNumber ?? string.Empty,
            ["Branch"] = b => BranchNameConverter.GetDisplayBranch(b.SourceBranch),
            ["Status"] = BuildStatusConverter.GetDisplayStatus,
            ["Date"] = b => b.FinishTime?.ToString("g", DisplayCulture) ?? string.Empty,
        };

        private sealed class ColumnFilter
        {
            public string Text { get; set; } = string.Empty;

            /// <summary>The values that are unchecked in the filter list.</summary>
            public HashSet<string> Hidden { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public bool IsActive => Text.Length > 0 || Hidden.Count > 0;

            public bool Matches(string value)
                => !Hidden.Contains(value) && (Text.Length == 0 || value.IndexOf(Text, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void ApplyInstanceFilter()
        {
            _filteredApps = _allApps.Where(a => _filterParameters.Matches(a) && MatchesFilters(_instanceFilters, InstanceColumns, a)).ToList();
            instancesPager.SetTotalCount(_filteredApps.Count);
            ShowAppsPage();
            instanceCountLabel.Text = FormatFoundCount(_filteredApps.Count, _allApps.Count);
        }

        private void ApplyPackageFilter()
        {
            _filteredPackages = _allPackages.Where(b => MatchesFilters(_packageFilters, PackageColumns, b)).ToList();
            packagesPager.SetTotalCount(_filteredPackages.Count);
            ShowPackagesPage();
            packagesCountLabel.Text = FormatFoundCount(_filteredPackages.Count, _allPackages.Count);
        }

        private static string FormatFoundCount(int shown, int total)
            => shown == total ? $"{total} found" : $"{shown} of {total} found";

        private static bool MatchesFilters<T>(Dictionary<string, ColumnFilter> filters, Dictionary<string, Func<T, string>> columns, T item)
        {
            foreach (var filter in filters)
            {
                if (filter.Value.IsActive && columns.TryGetValue(filter.Key, out var selector) && !filter.Value.Matches(selector(item)))
                    return false;
            }

            return true;
        }

        private static List<string> GetColumnValues<T>(IEnumerable<T> items, Dictionary<string, Func<T, string>> columns, string column, ColumnFilter filter)
        {
            var values = columns.TryGetValue(column, out var selector) ? items.Select(selector) : Enumerable.Empty<string>();
            return values.Concat(filter.Hidden)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(v => v, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void ColumnFilterButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is not Button { DataContext: string column } button)
                return;

            bool isInstances = ReferenceEquals(FindVisualParent<DataGrid>(button), dataGrid);
            var filters = isInstances ? _instanceFilters : _packageFilters;
            if (!filters.TryGetValue(column, out var filter))
                filters[column] = filter = new ColumnFilter();

            var values = isInstances
                ? GetColumnValues(_allApps, InstanceColumns, column, filter)
                : GetColumnValues(_allPackages, PackageColumns, column, filter);

            void FilterChanged()
            {
                button.Tag = filter.IsActive ? "Filtered" : null;
                if (isInstances)
                    ApplyInstanceFilter();
                else
                    ApplyPackageFilter();
            }

            var foreground = TryFindResource("TextFillColorPrimaryBrush") as Brush;

            var textBox = new TextBox { Text = filter.Text, ToolTip = "Show only values that contain this text" };
            var checkBoxes = new List<CheckBox>();
            var list = new StackPanel();
            foreach (var value in values)
            {
                var checkBox = new CheckBox
                {
                    Content = value.Length == 0 ? "(Blank)" : value,
                    IsChecked = !filter.Hidden.Contains(value),
                    Margin = new Thickness(0, 2, 0, 2),
                };
                if (foreground != null)
                    checkBox.Foreground = foreground;

                var current = value;
                checkBox.Click += (_, _) =>
                {
                    if (checkBox.IsChecked == true)
                        filter.Hidden.Remove(current);
                    else
                        filter.Hidden.Add(current);

                    FilterChanged();
                };
                checkBoxes.Add(checkBox);
                list.Children.Add(checkBox);
            }

            if (values.Count == 0)
            {
                var empty = new TextBlock { Text = "No values to filter", Margin = new Thickness(0, 2, 0, 2) };
                if (foreground != null)
                    empty.Foreground = foreground;
                list.Children.Add(empty);
            }

            textBox.TextChanged += (_, _) =>
            {
                filter.Text = textBox.Text.Trim();
                FilterChanged();
            };

            var clearButton = new Button { Content = "Clear filter", Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
            clearButton.Click += (_, _) =>
            {
                filter.Text = string.Empty;
                filter.Hidden.Clear();
                textBox.Text = string.Empty;
                foreach (var checkBox in checkBoxes)
                    checkBox.IsChecked = true;

                FilterChanged();
            };

            var content = new StackPanel { Width = 240 };
            content.Children.Add(textBox);
            content.Children.Add(new ScrollViewer
            {
                MaxHeight = 220,
                Margin = new Thickness(0, 6, 0, 0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = list,
            });
            content.Children.Add(clearButton);

            // Same colors as the context menu, with slightly rounded edges (which needs a transparent popup window).
            var border = new Border
            {
                Padding = new Thickness(8),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Child = content,
            };
            // Opaque, and slightly lighter (dark theme) or darker (light theme) than the view, so the popup stands out from the grid behind it.
            var baseBrush = (TryFindResource("CardBackgroundFillColorDefaultBrush") ?? TryFindResource("VsMenuBackgroundBrush")) as SolidColorBrush;
            if (baseBrush is { Color.A: 255 })
            {
                var c = baseBrush.Color;
                byte target = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) < 128 ? (byte)255 : (byte)0;
                byte Mix(byte from) => (byte)(from + (target - from) * 0.08);
                border.Background = new SolidColorBrush(Color.FromRgb(Mix(c.R), Mix(c.G), Mix(c.B)));
            }
            else
            {
                // Some themes (Fluent) use a translucent card color, so there is no real theme color to read: pick opaque flyout colors by the text color.
                var text = (foreground as SolidColorBrush)?.Color ?? SystemColors.WindowTextColor;
                bool darkTheme = (0.299 * text.R + 0.587 * text.G + 0.114 * text.B) > 128;
                border.Background = new SolidColorBrush(darkTheme ? Color.FromRgb(0x2C, 0x2C, 0x2C) : Color.FromRgb(0xFC, 0xFC, 0xFC));
            }
            if ((TryFindResource("VsMenuBorderBrush") ?? TryFindResource("CardStrokeColorDefaultBrush")) is Brush stroke)
                border.BorderBrush = stroke;
            if ((TryFindResource("VsForegroundBrush") as Brush ?? foreground) is Brush textBrush)
                System.Windows.Documents.TextElement.SetForeground(border, textBrush);

            var popup = new Popup
            {
                PlacementTarget = button,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = border,
            };

            // A detached popup does not inherit the host's control styles, so it is attached to the logical tree while open.
            AddLogicalChild(popup);
            popup.Closed += (_, _) => RemoveLogicalChild(popup);
            popup.Opened += (_, _) => textBox.Focus();
            popup.IsOpen = true;
        }
    }
}
