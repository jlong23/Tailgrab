using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Tailgrab.PlayerManagement.Converter
{
    public class GreaterThanZeroToVisibilityConverter : IValueConverter
    {
        public static readonly GreaterThanZeroToVisibilityConverter Instance = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is int intValue && intValue > 0)
            {
                return Visibility.Visible;
            }
            return Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
