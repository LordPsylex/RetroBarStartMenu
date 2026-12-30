using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RetroBar.Borders
{
    /// <summary>
    /// Draws two small windows, to show what a theme makes of the one in use and of the others.
    /// The title bars and borders come from the same code as the real ones.
    /// </summary>
    internal static class BorderPreview
    {
        private const double TitleHeight = 30;

        private static readonly BorderButton[] Buttons = { BorderButton.Minimize, BorderButton.Maximize, BorderButton.Close };

        /// <param name="width">The size without scaling.</param>
        /// <param name="height">The size without scaling.</param>
        /// <param name="scale">The scale of the display, to have it sharp there.</param>
        public static ImageSource Create(BorderTheme theme, double width, double height, double scale, ImageSource icon, string activeText, string inactiveText)
        {
            BorderPainter painter = new BorderPainter(theme);
            DrawingVisual visual = new DrawingVisual();

            using (DrawingContext context = visual.RenderOpen())
            {
                DrawWindow(context, painter, new Rect(14, 14, width - 84, height - 78), scale, icon, inactiveText, false);
                DrawWindow(context, painter, new Rect(58, 58, width - 74, height - 74), scale, icon, activeText, true);
            }

            RenderTargetBitmap bitmap = new RenderTargetBitmap((int)Math.Round(width * scale), (int)Math.Round(height * scale), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        private static void DrawWindow(DrawingContext context, BorderPainter painter, Rect place, double scale, ImageSource icon, string text, bool isActive)
        {
            int Scale(double value) => (int)Math.Round(value * scale);

            int right = Scale(place.Right);
            BorderLayout layout = new BorderLayout(Scale(place.Left), Scale(place.Top), right, Scale(place.Bottom), Scale(place.Top + TitleHeight), right, right, scale, false);
            int titleWidth = layout.OuterRight - layout.OuterLeft;
            int titleHeight = layout.TitleBottom - layout.Top + layout.TopSize;

            // What is inside belongs to the program, so it is the same for all themes
            context.DrawRectangle(Brushes.White, null, new Rect(layout.Left, layout.TitleBottom, layout.Right - layout.Left, layout.Bottom - layout.TitleBottom));

            List<Rect> buttonPlaces = painter.PlaceButtons(Buttons, titleWidth, titleHeight, scale, false);
            BorderPicture title = painter.PaintTitle(new BorderTitle
            {
                Width = titleWidth,
                Height = titleHeight,
                Scale = scale,
                Text = text,
                Icon = icon,
                IsActive = isActive,
                Buttons = Buttons.Select((button, i) => (button, buttonPlaces[i], true)).ToList(),
                HoveredButton = -1,
                PressedButton = -1
            });
            DrawPicture(context, title, layout.GetPlace(0));

            BorderPicture[] sides = painter.PaintSides(layout, isActive);

            for (int i = 0; i < sides.Length; i++)
            {
                if (sides[i] != null)
                {
                    DrawPicture(context, sides[i], layout.GetPlace(i + 1));
                }
            }
        }

        private static void DrawPicture(DrawingContext context, BorderPicture picture, (int X, int Y) place)
        {
            BitmapSource bitmap = BitmapSource.Create(picture.Width, picture.Height, 96, 96, PixelFormats.Pbgra32, null, picture.Pixels, picture.Width * 4);
            context.DrawImage(bitmap, new Rect(place.X, place.Y, picture.Width, picture.Height));
        }
    }
}
