using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace RetroBar.Controls
{
    /// <summary>
    /// Glowing text in the wide capital letters of the DarkMatter logo. It gets narrower, and then smaller, to fit in the space it has.
    /// </summary>
    public sealed class LogoText : FrameworkElement
    {
        // All of these are in the units of the letters below, which are drawn along the middle of their lines
        private const double LetterBottom = 8;
        private const double LineWidth = 2.4;
        private const double LetterGap = 3;
        private const double WordGap = 9;
        private const double GlowSize = 4;
        private const double MinSqueeze = 0.72;

        private static readonly Dictionary<char, (double Width, Geometry Lines)> Letters = CreateLetters();

        // From the outside in: how much wider than the lines, and how strong
        private static readonly (double Size, double Opacity)[] GlowSteps =
        {
            (2 * GlowSize, 0.08), (6, 0.12), (4.2, 0.2), (2.6, 0.32), (1.2, 0.5)
        };

        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(LogoText),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(nameof(Foreground), typeof(Brush), typeof(LogoText),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty GlowProperty = DependencyProperty.Register(nameof(Glow), typeof(Brush), typeof(LogoText),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty LetterHeightProperty = DependencyProperty.Register(nameof(LetterHeight), typeof(double), typeof(LogoText),
            new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        public Brush Foreground
        {
            get => (Brush)GetValue(ForegroundProperty);
            set => SetValue(ForegroundProperty, value);
        }

        public Brush Glow
        {
            get => (Brush)GetValue(GlowProperty);
            set => SetValue(GlowProperty, value);
        }

        public double LetterHeight
        {
            get => (double)GetValue(LetterHeightProperty);
            set => SetValue(LetterHeightProperty, value);
        }

        /// <summary>
        /// Gets whether there are letters for all of a text. The logo has no accents or other alphabets.
        /// </summary>
        public static bool CanDraw(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            foreach (char character in text)
            {
                if (character != ' ' && !Letters.ContainsKey(char.ToUpperInvariant(character)))
                {
                    return false;
                }
            }

            return true;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            (double x, double y) = GetScale(availableSize.Width);

            return new Size(GetTextWidth() * x, (LetterBottom + LineWidth + (2 * GlowSize)) * y);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            GeometryGroup lines = new GeometryGroup();
            double position = 0;

            foreach (char character in Text ?? string.Empty)
            {
                if (Letters.TryGetValue(char.ToUpperInvariant(character), out (double Width, Geometry Lines) letter))
                {
                    lines.Children.Add(new GeometryGroup { Children = { letter.Lines }, Transform = new TranslateTransform(position, 0) });
                    position += letter.Width + LineWidth + LetterGap;
                }
                else
                {
                    position += WordGap;
                }
            }

            if (lines.Children.Count == 0)
            {
                return;
            }

            (double x, double y) = GetScale(RenderSize.Width);

            drawingContext.PushTransform(new ScaleTransform(x, y));
            drawingContext.PushTransform(new TranslateTransform(GlowSize + (LineWidth / 2), GlowSize + (LineWidth / 2)));

            if (Glow != null)
            {
                foreach ((double size, double opacity) in GlowSteps)
                {
                    drawingContext.PushOpacity(opacity);
                    drawingContext.DrawGeometry(null, CreatePen(Glow, LineWidth + size, PenLineCap.Round, PenLineJoin.Round), lines);
                    drawingContext.Pop();
                }
            }

            drawingContext.DrawGeometry(null, CreatePen(Foreground, LineWidth, PenLineCap.Square, PenLineJoin.Miter), lines);

            drawingContext.Pop();
            drawingContext.Pop();
        }

        private static Pen CreatePen(Brush brush, double width, PenLineCap cap, PenLineJoin join)
        {
            return new Pen(brush, width) { StartLineCap = cap, EndLineCap = cap, LineJoin = join, MiterLimit = 2 };
        }

        private double GetTextWidth()
        {
            double width = 0;

            foreach (char character in Text ?? string.Empty)
            {
                width += Letters.TryGetValue(char.ToUpperInvariant(character), out (double Width, Geometry Lines) letter) ? letter.Width + LineWidth + LetterGap : WordGap;
            }

            return width == 0 ? 0 : width - LetterGap + (2 * GlowSize);
        }

        private (double X, double Y) GetScale(double availableWidth)
        {
            double scale = LetterHeight / (LetterBottom + LineWidth);
            double width = GetTextWidth() * scale;

            if (width <= availableWidth || width == 0)
            {
                return (scale, scale);
            }

            double fit = availableWidth / width;

            return (scale * fit, scale * Math.Min(1, fit / MinSqueeze));
        }

        private static Dictionary<char, (double Width, Geometry Lines)> CreateLetters()
        {
            Dictionary<char, (double Width, Geometry Lines)> letters = new Dictionary<char, (double Width, Geometry Lines)>();

            void Add(char character, double width, string lines)
            {
                Geometry geometry = Geometry.Parse(lines);
                geometry.Freeze();
                letters[character] = (width, geometry);
            }

            Add('A', 16, "M0,8 L0,1.2 L1.2,0 L14.8,0 L16,1.2 L16,8 M0,5 L16,5");
            Add('B', 16, "M0,8 L0,0 L14,0 L15,1 L15,3 L14,4 L0,4 M14,4 L15,4 L16,5 L16,7 L15,8 L0,8");
            Add('C', 16, "M16,0 L1.2,0 L0,1.2 L0,6.8 L1.2,8 L16,8");
            Add('D', 16, "M0,0 L14.8,0 L16,1.2 L16,6.8 L14.8,8 L0,8 Z");
            Add('E', 16, "M16,0 L1.2,0 L0,1.2 L0,6.8 L1.2,8 L16,8 M0,4 L15.4,4");
            Add('F', 16, "M0,8 L0,1.2 L1.2,0 L16,0 M0,4 L14.4,4");
            Add('G', 16, "M16,0 L1.2,0 L0,1.2 L0,6.8 L1.2,8 L14.8,8 L16,6.8 L16,4.4");
            Add('H', 16, "M0,0 L0,8 M16,0 L16,8 M0,4 L16,4");
            Add('I', 0, "M0,0 L0,8");
            Add('J', 14, "M14,0 L14,6.8 L12.8,8 L1.2,8 L0,6.8 L0,5.4");
            Add('K', 16, "M0,0 L0,8 M0,4 L14.8,4 L16,5.2 L16,8 M8,4 L14.6,0.2");
            Add('L', 15, "M0,0 L0,6.8 L1.2,8 L15,8");
            Add('M', 20, "M0,8 L0,1.2 L1.2,0 L18.8,0 L20,1.2 L20,8 M10,0 L10,8");
            Add('N', 16, "M0,8 L0,1.2 L1.2,0 L14.8,0 L16,1.2 L16,8");
            Add('O', 16, "M1.2,0 L14.8,0 L16,1.2 L16,6.8 L14.8,8 L1.2,8 L0,6.8 L0,1.2 Z");
            Add('P', 16, "M0,8 L0,1.2 L1.2,0 L14.8,0 L16,1.2 L16,3.8 L14.8,5 L0,5");
            Add('Q', 16, "M1.2,0 L14.8,0 L16,1.2 L16,6.8 L14.8,8 L1.2,8 L0,6.8 L0,1.2 Z M10,4.8 L15,8");
            Add('R', 16, "M0,8 L0,1.2 L1.2,0 L14.8,0 L16,1.2 L16,3.4 L14.8,4.6 L6.4,4.6 M8.6,4.8 L15.2,8");
            Add('S', 16, "M16,0 L1,0 L0,1 L0,3 L1,4 L15,4 L16,5 L16,7 L15,8 L0,8");
            Add('T', 16, "M0,0 L16,0 M8,0 L8,8");
            Add('U', 16, "M0,0 L0,6.8 L1.2,8 L14.8,8 L16,6.8 L16,0");
            Add('V', 16, "M0,0 L8,8 L16,0");
            Add('W', 20, "M0,0 L0,6.8 L1.2,8 L18.8,8 L20,6.8 L20,0 M10,0 L10,8");
            Add('X', 16, "M0.6,0 L15.4,8 M15.4,0 L0.6,8");
            Add('Y', 16, "M0,8 L14.8,8 L16,6.8 L16,0 M2.4,0.4 L12.6,7.6");
            Add('Z', 16, "M0,0 L15.6,0 L0.4,8 L16,8");
            Add('0', 13, "M1.2,0 L11.8,0 L13,1.2 L13,6.8 L11.8,8 L1.2,8 L0,6.8 L0,1.2 Z");
            Add('1', 3, "M0,0.6 L3,0 L3,8");
            Add('2', 14, "M0,0 L12.8,0 L14,1.2 L14,3 L13,4 L1,4 L0,5 L0,8 L14,8");
            Add('3', 14, "M0,0 L12.8,0 L14,1.2 L14,6.8 L12.8,8 L0,8 M3,4 L14,4");
            Add('4', 14, "M0,0 L0,4 L1,5 L14,5 M12,0 L12,8");
            Add('5', 14, "M14,0 L0,0 L0,4 L13,4 L14,5 L14,6.8 L12.8,8 L0,8");
            Add('6', 14, "M13,0 L1.2,0 L0,1.2 L0,6.8 L1.2,8 L12.8,8 L14,6.8 L14,5 L13,4 L0,4");
            Add('7', 14, "M0,0 L14,0 L14,1 L6,8");
            Add('8', 14, "M1.2,0 L12.8,0 L14,1.2 L14,6.8 L12.8,8 L1.2,8 L0,6.8 L0,1.2 Z M0,4 L14,4");
            Add('9', 14, "M1,8 L12.8,8 L14,6.8 L14,1.2 L12.8,0 L1.2,0 L0,1.2 L0,3 L1,4 L14,4");
            Add('.', 0, "M0,7.9 L0,8");
            Add('-', 7, "M0,4 L7,4");
            Add('_', 14, "M0,8 L14,8");
            Add('\'', 0, "M0,0 L0,1.6");
            Add(',', 1, "M1,8 L0,9.6");
            Add(':', 0, "M0,1.4 L0,1.5 M0,7.4 L0,7.5");
            Add('+', 8, "M0,4 L8,4 M4,0.4 L4,7.6");

            return letters;
        }
    }
}
