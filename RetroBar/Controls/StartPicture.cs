using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RetroBar.Controls
{
    /// <summary>
    /// A start button from pictures that exist in several sizes, each for one display scale, so that it is sharp on all of them.
    /// Each picture has three states below each other: normal, under the mouse, and pressed.
    /// </summary>
    public sealed class StartPicture : FrameworkElement
    {
        private const int StateCount = 3;

        public static readonly DependencyProperty Source100Property = RegisterSource(nameof(Source100));
        public static readonly DependencyProperty Source125Property = RegisterSource(nameof(Source125));
        public static readonly DependencyProperty Source150Property = RegisterSource(nameof(Source150));

        public static readonly DependencyProperty StateProperty = DependencyProperty.Register(nameof(State), typeof(int), typeof(StartPicture),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty TaskbarScaleProperty = DependencyProperty.Register(nameof(TaskbarScale), typeof(double), typeof(StartPicture),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public BitmapSource Source100
        {
            get => (BitmapSource)GetValue(Source100Property);
            set => SetValue(Source100Property, value);
        }

        public BitmapSource Source125
        {
            get => (BitmapSource)GetValue(Source125Property);
            set => SetValue(Source125Property, value);
        }

        public BitmapSource Source150
        {
            get => (BitmapSource)GetValue(Source150Property);
            set => SetValue(Source150Property, value);
        }

        /// <summary>
        /// 0 is normal, 1 is under the mouse, and 2 is pressed.
        /// </summary>
        public int State
        {
            get => (int)GetValue(StateProperty);
            set => SetValue(StateProperty, value);
        }

        public double TaskbarScale
        {
            get => (double)GetValue(TaskbarScaleProperty);
            set => SetValue(TaskbarScaleProperty, value);
        }

        private static DependencyProperty RegisterSource(string name)
        {
            return DependencyProperty.Register(name, typeof(BitmapSource), typeof(StartPicture),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        }

        private double DisplayScale => VisualTreeHelper.GetDpi(this).DpiScaleX * TaskbarScale;

        /// <summary>
        /// Gets the picture for the scale of the display, or else the next larger one.
        /// </summary>
        /// <param name="isExact">Whether each pixel of the picture is one on the display.</param>
        private BitmapSource GetPicture(out bool isExact)
        {
            double scale = DisplayScale;
            (double Scale, BitmapSource Source)[] pictures = { (1, Source100), (1.25, Source125), (1.5, Source150) };
            BitmapSource picture = null;
            isExact = false;

            foreach ((double pictureScale, BitmapSource source) in pictures)
            {
                if (source == null)
                {
                    continue;
                }

                picture = source;
                isExact = Math.Abs(pictureScale - scale) < 0.01;

                if (isExact || pictureScale > scale)
                {
                    break;
                }
            }

            return picture;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            BitmapSource picture = GetPicture(out bool isExact);

            if (picture == null)
            {
                return new Size();
            }

            // The size of the smallest picture is the size of the button, but rounded differently for the others
            BitmapSource sizeSource = isExact ? picture : Source100 ?? picture;
            double scale = isExact ? DisplayScale : 1;
            return new Size(sizeSource.PixelWidth / scale, sizeSource.PixelHeight / StateCount / scale);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            return DesiredSize;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            BitmapSource picture = GetPicture(out bool isExact);

            if (picture == null)
            {
                return;
            }

            int height = picture.PixelHeight / StateCount;
            CroppedBitmap state = new CroppedBitmap(picture, new Int32Rect(0, height * Math.Clamp(State, 0, StateCount - 1), picture.PixelWidth, height));
            ImageBrush brush = new ImageBrush(state) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, isExact ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            drawingContext.DrawRectangle(brush, null, new Rect(RenderSize));
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }
}
