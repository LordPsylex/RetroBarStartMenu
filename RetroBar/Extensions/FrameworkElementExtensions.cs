using System.Windows;

namespace RetroBar.Extensions
{
    internal static class FrameworkElementExtensions
    {
        /// <summary>
        /// Gets whether a point on the screen, in pixels, is inside a visible element.
        /// </summary>
        public static bool ContainsScreenPoint(this FrameworkElement element, Point point)
        {
            if (element == null || !element.IsVisible || PresentationSource.FromVisual(element) == null)
            {
                return false;
            }

            // The corners are swapped when the element is right to left, which this constructor accounts for
            Rect bounds = new Rect(element.PointToScreen(new Point(0, 0)), element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));
            return bounds.Contains(point);
        }
    }
}
