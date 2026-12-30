using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RetroBar.Utilities
{
    /// <summary>
    /// Keeps text sharp on a scaled taskbar. The taskbar would stretch it from its normal size, which puts letters between pixels.
    /// This gives text the size that it ends up with, and takes the scale of the taskbar away again.
    /// </summary>
    internal static class TextScaler
    {
        /// <summary>
        /// Updates all text in a control. Call again when the scale or the theme changes.
        /// </summary>
        public static void Update(FrameworkElement control)
        {
            // Previews of the taskbar are not scaled
            Update(control, Window.GetWindow(control) is Taskbar ? Settings.Instance.TaskbarScale : 1);
        }

        private static void Update(DependencyObject parent, double scale)
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);

            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);

                if (child is TextBlock text)
                {
                    Update(text, scale);
                }

                Update(child, scale);
            }
        }

        private static void Update(TextBlock text, double scale)
        {
            // Back to what the theme has, which may have changed
            text.ClearValue(TextBlock.FontSizeProperty);
            text.ClearValue(TextBlock.PaddingProperty);
            text.ClearValue(FrameworkElement.HeightProperty);
            text.ClearValue(FrameworkElement.MinWidthProperty);
            text.ClearValue(FrameworkElement.LayoutTransformProperty);

            if (scale <= 1)
            {
                return;
            }

            Thickness padding = text.Padding;
            text.FontSize = Math.Round(text.FontSize * scale);
            text.Padding = new Thickness(padding.Left * scale, padding.Top * scale, padding.Right * scale, padding.Bottom * scale);
            text.MinWidth = Math.Round(text.MinWidth * scale);

            if (!double.IsNaN(text.Height))
            {
                text.Height = Math.Round(text.Height * scale);
            }

            text.LayoutTransform = new ScaleTransform(1 / scale, 1 / scale);
        }
    }
}
