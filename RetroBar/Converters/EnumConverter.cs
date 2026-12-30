using System;
using System.Globalization;
using System.Windows.Data;

namespace RetroBar.Converters
{
    public class EnumConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return (int)value;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // A list has nothing selected while its names are being replaced, which should not change the setting
            return value is int index && index >= 0 ? Enum.ToObject(targetType, index) : Binding.DoNothing;
        }
    }
}
