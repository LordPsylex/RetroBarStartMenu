using System;
using System.Windows;
using System.Windows.Data;
using ManagedShell.WindowsTasks;

namespace RetroBar.Converters
{
    [ValueConversion(typeof(bool), typeof(Style))]
    public class TaskButtonStyleConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (!(values[0] is FrameworkElement fxElement))
            {
                return null;
            }

            if (fxElement.ContextMenu?.IsOpen == true)
            {
                // Always show as active with an open context menu
                return fxElement.FindResource("TaskButtonActive");
            }

            switch (values[1])
            {
                case ApplicationWindow.WindowState.Active:
                    return fxElement.FindResource("TaskButtonActive");

                case ApplicationWindow.WindowState.Flashing:
                    return fxElement.FindResource("TaskButtonFlashing");

                default:
                    return fxElement.FindResource("TaskButton");
            }
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
