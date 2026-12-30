using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RetroBar.Borders
{
    internal enum BorderButton
    {
        Help,
        Minimize,
        Maximize,
        Restore,
        Close
    }

    /// <summary>
    /// Everything that a title bar shows, with places in pixels from its top left corner.
    /// </summary>
    internal sealed class BorderTitle
    {
        public int Width { get; init; }

        public int Height { get; init; }

        public double Scale { get; init; }

        public string Text { get; init; }

        public ImageSource Icon { get; init; }

        public bool IsActive { get; init; }

        public bool IsMaximized { get; init; }

        public List<(BorderButton Button, Rect Place, bool IsEnabled)> Buttons { get; init; }

        public int HoveredButton { get; init; }

        public int PressedButton { get; init; }
    }

    /// <summary>
    /// Draws title bars and borders in the look of the theme.
    /// </summary>
    internal sealed class BorderPainter
    {
        // The size of a side, and how far the title bar goes above the one it covers, for its round corners
        public const double SideSize = 4;
        public const double TopSize = 2;

        private static readonly Brush HoverShade = CreateBrush(0x40, 0xff, 0xff, 0xff);
        private static readonly Brush PressShade = CreateBrush(0x50, 0, 0, 0);
        private static readonly Brush ButtonFace = CreateGradient((0x70, 0xff, 0xff, 0xff, 0), (0x30, 0xff, 0xff, 0xff, 0.5), (0x10, 0xff, 0xff, 0xff, 1));
        private static readonly Brush GlassOuterLine = CreateBrush(0xd0, 0x10, 0x18, 0x20);
        private static readonly Brush GlassInnerLine = CreateBrush(0xb0, 0xff, 0xff, 0xff);
        private static readonly Brush GlassButtonEdge = CreateBrush(0x90, 0x20, 0x28, 0x30);
        private static readonly Brush GlassGlow = CreateBrush(0x60, 0xff, 0xff, 0xff);
        private static readonly Brush GlassGlyph = CreateBrush(0xff, 0xff, 0xff, 0xff);
        private static readonly Brush GlassGlyphEdge = CreateBrush(0xa0, 0x30, 0x38, 0x40);
        private static readonly Brush GlassClose = CreateGradient((0xff, 0xe6, 0xa9, 0x9c, 0), (0xff, 0xcd, 0x70, 0x5f, 0.48), (0xff, 0xa9, 0x2f, 0x1c, 0.5), (0xff, 0xcf, 0x6a, 0x4c, 1));
        private static readonly Brush GlassCloseHover = CreateGradient((0xff, 0xf7, 0xc0, 0xb4, 0), (0xff, 0xec, 0x75, 0x60, 0.48), (0xff, 0xd8, 0x2e, 0x14, 0.5), (0xff, 0xf8, 0xb0, 0x60, 1));
        private static readonly Brush GlassHover = CreateGradient((0xe0, 0xe0, 0xf2, 0xff, 0), (0xc0, 0x9c, 0xd2, 0xf5, 0.48), (0xc0, 0x3c, 0x98, 0xd8, 0.5), (0xc0, 0x80, 0xe0, 0xff, 1));

        private readonly BorderTheme _theme;

        public BorderPainter(BorderTheme theme)
        {
            _theme = theme;
        }

        public BorderPicture PaintTitle(BorderTitle title)
        {
            return Paint(title.Width, title.Height, context =>
            {
                switch (_theme.Style)
                {
                    case BorderStyle.Luna:
                        PaintLunaTitle(context, title);
                        break;
                    case BorderStyle.Aero:
                        PaintAeroTitle(context, title);
                        break;
                    default:
                        PaintClassicTitle(context, title);
                        break;
                }
            });
        }

        /// <summary>
        /// Gets where the buttons go in a title bar, in the sizes and distances that they have in the Windows version of the style.
        /// </summary>
        public List<Rect> PlaceButtons(IReadOnlyList<BorderButton> buttons, int width, int height, double scale, bool isMaximized)
        {
            double line = Math.Max(1, Math.Round(scale));
            double inset = _theme.Style == BorderStyle.Classic && !isMaximized ? Math.Round(3 * scale) : 0;
            double barHeight = height - inset;
            double right;
            double top;
            double size;

            switch (_theme.Style)
            {
                case BorderStyle.Luna:
                    // 21 of 30 pixels in Windows XP
                    size = Math.Round(isMaximized ? barHeight - (4 * scale) : barHeight * 0.7);
                    right = width - Math.Round((isMaximized ? 2 : 6) * scale);
                    top = Math.Round((barHeight - size) / 2);
                    break;
                case BorderStyle.Aero:
                    size = Math.Round(Math.Min(20 * scale, barHeight - (4 * scale)));
                    right = width - Math.Round((isMaximized ? 2 : 6) * scale);
                    top = isMaximized ? 0 : line;
                    break;
                default:
                    size = Math.Round(barHeight * 0.75);
                    right = width - inset - Math.Round(2 * scale);
                    top = inset + Math.Round((barHeight - size) / 2);
                    break;
            }

            List<Rect> places = [];

            for (int i = buttons.Count - 1; i >= 0; i--)
            {
                bool isClose = buttons[i] == BorderButton.Close;
                double buttonWidth = _theme.Style switch
                {
                    BorderStyle.Luna => size,
                    BorderStyle.Aero => Math.Round((isClose ? 48 : 28) * scale),
                    _ => Math.Round(size * 1.14)
                };
                double gap = _theme.Style switch
                {
                    BorderStyle.Luna => Math.Round(2 * scale),
                    // They share the line in between
                    BorderStyle.Aero => -line,
                    // Only the close button is apart from the others
                    _ => isClose ? Math.Round(2 * scale) : 0
                };

                places.Insert(0, new Rect(right - buttonWidth, top, buttonWidth, Math.Max(1, size)));
                right -= buttonWidth + gap;
            }

            return places;
        }

        /// <summary>
        /// Paints the left, right and bottom side. There is no picture for one that has no room.
        /// </summary>
        public BorderPicture[] PaintSides(BorderLayout layout, bool isActive)
        {
            BorderPicture[] sides = new BorderPicture[3];
            int size = layout.SideSize;
            int width = layout.OuterRight - layout.OuterLeft;
            int height = layout.Bottom - 1 - layout.TitleBottom;

            if (size > 0 && height > 0)
            {
                sides[0] = PaintSide(Edge.Left, size, height, layout.Scale, isActive);
                sides[1] = PaintSide(Edge.Right, size, height, layout.Scale, isActive);
            }

            if (size > 0 && width > 0)
            {
                sides[2] = PaintSide(Edge.Bottom, width, size, layout.Scale, isActive);
            }

            return sides;
        }

        private BorderPicture PaintSide(Edge edge, int width, int height, double scale, bool isActive)
        {
            return Paint(width, height, context =>
            {
                Rect area = new Rect(0, 0, width, height);
                double line = Math.Max(1, Math.Round(scale));

                switch (_theme.Style)
                {
                    case BorderStyle.Luna:
                        context.DrawRectangle(Choose(edge switch { Edge.Left => _theme.Left, Edge.Right => _theme.Right, _ => _theme.Bottom }, isActive), null, area);
                        break;
                    case BorderStyle.Aero:
                        context.DrawRectangle(_theme.Backing, null, area);
                        context.DrawRectangle(Choose(_theme.Glass, isActive), null, area);
                        DrawLine(context, edge, area, 0, line, GlassOuterLine);
                        DrawLine(context, edge, area, line, line, GlassInnerLine);
                        break;
                    default:
                        context.DrawRectangle(_theme.Control, null, area);
                        DrawLine(context, edge, area, 0, line, edge == Edge.Left ? _theme.ControlLight : _theme.ControlDarkDark);
                        DrawLine(context, edge, area, line, line, edge == Edge.Left ? _theme.ControlLightLight : _theme.ControlDark);
                        break;
                }
            });
        }

        #region Luna
        private void PaintLunaTitle(DrawingContext context, BorderTitle title)
        {
            double scale = title.Scale;
            context.DrawGeometry(Choose(_theme.Title, title.IsActive), null, CreateShape(title.Width, title.Height, title.IsMaximized ? 0 : _theme.CornerRadius * scale));

            double textRight = title.Width - (8 * scale);

            for (int i = 0; i < title.Buttons.Count; i++)
            {
                (BorderButton button, Rect face, bool isEnabled) = title.Buttons[i];
                textRight = Math.Min(textRight, face.Left - (4 * scale));
                bool isClose = button == BorderButton.Close;

                context.PushOpacity(!isEnabled ? 0.35 : title.IsActive || title.HoveredButton == i ? 1 : 0.6);
                Pen edge = CreatePen(_theme.CloseBorder, Math.Max(1, Math.Round(scale)));
                Rect inner = Rect.Inflate(face, -edge.Thickness / 2, -edge.Thickness / 2);
                context.DrawRoundedRectangle(isClose ? _theme.CloseBackground : ButtonFace, edge, inner, 3 * scale, 3 * scale);

                if (title.HoveredButton == i && isEnabled)
                {
                    context.DrawRoundedRectangle(title.PressedButton == i ? PressShade : HoverShade, null, inner, 3 * scale, 3 * scale);
                }

                DrawGlyph(context, button, face, face.Width / 21, isClose ? _theme.CloseForeground : Choose(_theme.Text, title.IsActive), 2);
                context.Pop();
            }

            DrawTitleText(context, title, "Trebuchet MS", 13, FontWeights.Bold, 0, textRight, title.IsActive ? _theme.TextShadow : null);
        }
        #endregion

        #region Aero
        private void PaintAeroTitle(DrawingContext context, BorderTitle title)
        {
            double scale = title.Scale;
            double line = Math.Max(1, Math.Round(scale));
            double radius = title.IsMaximized ? 0 : 7 * scale;
            Geometry shape = CreateShape(title.Width, title.Height, radius);
            context.DrawGeometry(_theme.Backing, null, shape);
            context.DrawGeometry(Choose(_theme.Glass, title.IsActive), null, shape);

            if (!title.IsMaximized)
            {
                // The bottom of these is outside of the picture
                Rect outer = new Rect(line / 2, line / 2, title.Width - line, title.Height + (20 * scale));
                context.DrawRoundedRectangle(null, CreatePen(GlassOuterLine, line), outer, radius, radius);
                Rect inner = Rect.Inflate(outer, -line, -line);
                context.DrawRoundedRectangle(null, CreatePen(GlassInnerLine, line), inner, radius - line, radius - line);
            }

            double textRight = title.Width - (8 * scale);
            bool hasButtons = title.Buttons.Count > 0;

            if (hasButtons)
            {
                // Together, these have round corners at the bottom. The top is outside of the picture.
                Rect first = title.Buttons[0].Place;
                Rect last = title.Buttons[^1].Place;
                Rect group = new Rect(first.Left, -20 * scale, last.Right - first.Left, last.Bottom + (20 * scale));
                Geometry groupShape = new RectangleGeometry(group, 5 * scale, 5 * scale);
                groupShape.Freeze();
                context.PushClip(groupShape);
            }

            for (int i = 0; i < title.Buttons.Count; i++)
            {
                (BorderButton button, Rect face, bool isEnabled) = title.Buttons[i];
                textRight = Math.Min(textRight, face.Left - (6 * scale));
                bool isHovered = title.HoveredButton == i && isEnabled;
                bool isClose = button == BorderButton.Close;

                Brush background = isClose
                    ? isHovered ? GlassCloseHover : title.IsActive ? GlassClose : ButtonFace
                    : isHovered ? GlassHover : ButtonFace;

                context.PushOpacity(isEnabled ? 1 : 0.5);
                context.DrawRectangle(background, CreatePen(GlassButtonEdge, line), Rect.Inflate(face, -line / 2, -line / 2));

                if (title.PressedButton == i)
                {
                    context.DrawRectangle(PressShade, null, face);
                }

                DrawGlyph(context, button, face, scale, GlassGlyphEdge, 3.4);
                DrawGlyph(context, button, face, scale, GlassGlyph, 1.8);
                context.Pop();
            }

            if (hasButtons)
            {
                context.Pop();
            }

            DrawTitleText(context, title, "Segoe UI", 12, FontWeights.Normal, 0, textRight, null, GlassGlow);
        }
        #endregion

        #region Classic
        private void PaintClassicTitle(DrawingContext context, BorderTitle title)
        {
            double scale = title.Scale;
            double line = Math.Max(1, Math.Round(scale));
            Rect area = new Rect(0, 0, title.Width, title.Height);
            context.DrawRectangle(_theme.Control, null, area);
            double inset = 0;

            if (!title.IsMaximized)
            {
                DrawLine(context, Edge.Top, area, 0, line, _theme.ControlLight);
                DrawLine(context, Edge.Top, area, line, line, _theme.ControlLightLight);
                DrawLine(context, Edge.Left, area, 0, line, _theme.ControlLight);
                DrawLine(context, Edge.Left, area, line, line, _theme.ControlLightLight);
                DrawLine(context, Edge.Right, area, 0, line, _theme.ControlDarkDark);
                DrawLine(context, Edge.Right, area, line, line, _theme.ControlDark);
                inset = Math.Round(3 * scale);
            }

            Rect bar = new Rect(inset, inset, title.Width - (2 * inset), Math.Max(1, title.Height - inset));
            context.DrawRectangle(Choose(_theme.Title, title.IsActive), null, bar);

            double textRight = bar.Right - (4 * scale);

            for (int i = 0; i < title.Buttons.Count; i++)
            {
                (BorderButton button, Rect face, bool isEnabled) = title.Buttons[i];
                textRight = Math.Min(textRight, face.Left - (4 * scale));
                bool isPressed = title.PressedButton == i;
                (Brush light, Brush dark, Brush darkest) = isPressed
                    ? (_theme.ControlDarkDark, _theme.Control, _theme.ControlLightLight)
                    : (_theme.ControlLightLight, _theme.ControlDark, _theme.ControlDarkDark);
                context.DrawRectangle(_theme.Control, null, face);
                DrawLine(context, Edge.Left, face, 0, line, light);
                DrawLine(context, Edge.Top, face, 0, line, light);
                DrawLine(context, Edge.Right, face, line, line, dark);
                DrawLine(context, Edge.Bottom, face, line, line, dark);
                DrawLine(context, Edge.Right, face, 0, line, darkest);
                DrawLine(context, Edge.Bottom, face, 0, line, darkest);
                DrawGlyph(context, button, face, face.Height / 20, isEnabled ? _theme.ControlText : _theme.ControlDark, 2);
            }

            DrawTitleText(context, title, "Tahoma", 11.5, FontWeights.Bold, inset, textRight, null);
        }
        #endregion

        #region Parts
        private void DrawTitleText(DrawingContext context, BorderTitle title, string font, double size, FontWeight weight, double inset, double right, Brush shadow, Brush glow = null)
        {
            double scale = title.Scale;
            double left = (title.IsMaximized ? 6 : 8) * scale;
            double middle = inset + ((title.Height - inset) / 2);

            if (title.Icon != null)
            {
                double iconSize = Math.Round(16 * scale);
                context.DrawImage(title.Icon, Snap(left, middle - (iconSize / 2), iconSize, iconSize));
                left += iconSize + (5 * scale);
            }

            if (string.IsNullOrEmpty(title.Text) || right - left < 10 * scale)
            {
                return;
            }

            FormattedText Format(Brush brush)
            {
                return new FormattedText(title.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily(font), FontStyles.Normal, weight, FontStretches.Normal), size * scale, brush, 1)
                {
                    MaxTextWidth = right - left,
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis
                };
            }

            FormattedText text = Format(Choose(_theme.Text, title.IsActive));
            Point place = new Point(Math.Round(left), Math.Round(middle - (text.Height / 2)));

            if (glow != null)
            {
                // Keeps the title readable on dark glass
                Rect area = new Rect(place.X - (4 * scale), place.Y, text.Width + (8 * scale), text.Height);
                context.DrawRoundedRectangle(glow, null, area, 6 * scale, 6 * scale);
            }

            if (shadow != null)
            {
                double distance = Math.Max(1, Math.Round(scale));
                context.DrawText(Format(shadow), new Point(place.X + distance, place.Y + distance));
            }

            context.DrawText(text, place);
        }

        private static void DrawGlyph(DrawingContext context, BorderButton button, Rect face, double scale, Brush brush, double thickness)
        {
            double middleX = face.Left + (face.Width / 2);
            double middleY = face.Top + (face.Height / 2);
            double size = 4.5 * scale;
            Pen pen = CreatePen(brush, thickness * scale);
            Pen thinPen = CreatePen(brush, Math.Max(1, thickness * scale * 0.6));

            switch (button)
            {
                case BorderButton.Minimize:
                    context.DrawLine(pen, new Point(middleX - size, middleY + size - scale), new Point(middleX + (size * 0.5), middleY + size - scale));
                    break;
                case BorderButton.Maximize:
                    DrawFrame(context, new Rect(middleX - size, middleY - size, size * 2, size * 2), pen, thinPen);
                    break;
                case BorderButton.Restore:
                    DrawFrame(context, new Rect(middleX - (size * 0.4), middleY - size, size * 1.4, size * 1.3), pen, thinPen);
                    DrawFrame(context, new Rect(middleX - size, middleY - (size * 0.2), size * 1.4, size * 1.3), pen, thinPen);
                    break;
                case BorderButton.Close:
                    context.DrawLine(pen, new Point(middleX - size, middleY - size), new Point(middleX + size, middleY + size));
                    context.DrawLine(pen, new Point(middleX + size, middleY - size), new Point(middleX - size, middleY + size));
                    break;
                case BorderButton.Help:
                    FormattedText text = new FormattedText("?", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Tahoma"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 13 * scale, brush, 1);
                    context.DrawText(text, new Point(middleX - (text.Width / 2), middleY - (text.Height / 2)));
                    break;
            }
        }

        /// <summary>
        /// Draws the outline of a small window, which has a thicker line at the top.
        /// </summary>
        private static void DrawFrame(DrawingContext context, Rect area, Pen topPen, Pen pen)
        {
            context.DrawRectangle(null, pen, area);
            context.DrawLine(topPen, new Point(area.Left - (pen.Thickness / 2), area.Top), new Point(area.Right + (pen.Thickness / 2), area.Top));
        }

        /// <summary>
        /// Draws a line along the inside of one side of an area.
        /// </summary>
        private static void DrawLine(DrawingContext context, Edge edge, Rect area, double distance, double thickness, Brush brush)
        {
            if (area.Width <= distance + thickness || area.Height <= distance + thickness)
            {
                return;
            }

            context.DrawRectangle(brush, null, edge switch
            {
                Edge.Left => new Rect(area.Left + distance, area.Top, thickness, area.Height),
                Edge.Right => new Rect(area.Right - distance - thickness, area.Top, thickness, area.Height),
                Edge.Top => new Rect(area.Left, area.Top + distance, area.Width, thickness),
                _ => new Rect(area.Left, area.Bottom - distance - thickness, area.Width, thickness)
            });
        }

        /// <summary>
        /// Creates a rectangle with round corners at the top.
        /// </summary>
        private static Geometry CreateShape(double width, double height, double radius)
        {
            radius = Math.Min(radius, Math.Min(width / 2, height));

            if (radius <= 0)
            {
                return new RectangleGeometry(new Rect(0, 0, width, height));
            }

            StreamGeometry geometry = new StreamGeometry();

            using (StreamGeometryContext context = geometry.Open())
            {
                Size corner = new Size(radius, radius);
                context.BeginFigure(new Point(0, height), true, true);
                context.LineTo(new Point(0, radius), true, false);
                context.ArcTo(new Point(radius, 0), corner, 0, false, SweepDirection.Clockwise, true, false);
                context.LineTo(new Point(width - radius, 0), true, false);
                context.ArcTo(new Point(width, radius), corner, 0, false, SweepDirection.Clockwise, true, false);
                context.LineTo(new Point(width, height), true, false);
            }

            geometry.Freeze();
            return geometry;
        }

        private static BorderPicture Paint(int width, int height, Action<DrawingContext> draw)
        {
            DrawingVisual visual = new DrawingVisual();

            using (DrawingContext context = visual.RenderOpen())
            {
                draw(context);
            }

            RenderTargetBitmap bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            byte[] pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            return new BorderPicture(pixels, width, height);
        }

        private static Rect Snap(double x, double y, double width, double height)
        {
            return new Rect(Math.Round(x), Math.Round(y), Math.Max(1, Math.Round(width)), Math.Max(1, Math.Round(height)));
        }

        private static Brush Choose((Brush Active, Brush Inactive) brushes, bool isActive)
        {
            return isActive ? brushes.Active : brushes.Inactive;
        }

        private static Pen CreatePen(Brush brush, double thickness)
        {
            Pen pen = new Pen(brush, thickness);
            pen.Freeze();
            return pen;
        }

        private static Brush CreateBrush(byte alpha, byte red, byte green, byte blue)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
            brush.Freeze();
            return brush;
        }

        private static Brush CreateGradient(params (byte Alpha, byte Red, byte Green, byte Blue, double Offset)[] stops)
        {
            LinearGradientBrush brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };

            foreach ((byte alpha, byte red, byte green, byte blue, double offset) in stops)
            {
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, red, green, blue), offset));
            }

            brush.Freeze();
            return brush;
        }
        #endregion
    }

    internal enum Edge
    {
        Left,
        Top,
        Right,
        Bottom
    }
}
