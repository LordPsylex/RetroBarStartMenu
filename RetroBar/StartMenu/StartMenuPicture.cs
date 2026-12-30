using ManagedShell.Common.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// A user picture. Animated GIFs have more than one frame.
    /// </summary>
    internal sealed class StartMenuPicture
    {
        // The picture is 48 units wide, so this is sharp on displays with a scale of up to 300%
        private const int MaxSize = 144;
        private const int MaxFrames = 600;
        private const int DefaultDelay = 100;

        public List<BitmapSource> Frames { get; } = [];

        /// <summary>
        /// How long to show each frame, in milliseconds.
        /// </summary>
        public List<int> Delays { get; } = [];

        /// <summary>
        /// Loads a picture, and returns null if that is not possible. Can be called from any thread.
        /// </summary>
        public static StartMenuPicture Load(string path)
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
                StartMenuPicture picture = new StartMenuPicture();

                if (decoder is GifBitmapDecoder && decoder.Frames.Count > 1)
                {
                    picture.AddGifFrames(decoder);
                }
                else
                {
                    picture.Frames.Add(CreateFrame(decoder.Frames[0]));
                    picture.Delays.Add(DefaultDelay);
                }

                return picture;
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuPicture: Unable to load {path}: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// The frames in a GIF often have only the part that changed, so each one is drawn on top of the ones before it.
        /// </summary>
        private void AddGifFrames(BitmapDecoder decoder)
        {
            int width = GetNumber(decoder.Metadata, "/logscrdesc/Width", decoder.Frames[0].PixelWidth);
            int height = GetNumber(decoder.Metadata, "/logscrdesc/Height", decoder.Frames[0].PixelHeight);
            byte[] canvas = new byte[width * height * 4];
            int count = Math.Min(decoder.Frames.Count, MaxFrames);

            for (int i = 0; i < count; i++)
            {
                BitmapFrame frame = decoder.Frames[i];
                BitmapMetadata metadata = frame.Metadata as BitmapMetadata;
                int left = GetNumber(metadata, "/imgdesc/Left", 0);
                int top = GetNumber(metadata, "/imgdesc/Top", 0);
                int delay = GetNumber(metadata, "/grctlext/Delay", 0) * 10;
                int disposal = GetNumber(metadata, "/grctlext/Disposal", 0);
                byte[] previous = disposal == 3 ? (byte[])canvas.Clone() : null;

                FormatConvertedBitmap converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                int frameStride = converted.PixelWidth * 4;
                byte[] pixels = new byte[frameStride * converted.PixelHeight];
                converted.CopyPixels(pixels, frameStride, 0);

                int right = Math.Min(width, left + converted.PixelWidth);
                int bottom = Math.Min(height, top + converted.PixelHeight);

                for (int y = top; y < bottom; y++)
                {
                    int source = (y - top) * frameStride;
                    int target = (y * width + left) * 4;

                    for (int x = left; x < right; x++, source += 4, target += 4)
                    {
                        // Pixels in a GIF are either solid or fully transparent
                        if (pixels[source + 3] != 0)
                        {
                            canvas[target] = pixels[source];
                            canvas[target + 1] = pixels[source + 1];
                            canvas[target + 2] = pixels[source + 2];
                            canvas[target + 3] = 255;
                        }
                    }
                }

                Frames.Add(CreateFrame(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, canvas, width * 4)));
                // Like web browsers do for GIFs that ask for no delay at all
                Delays.Add(delay < 20 ? DefaultDelay : delay);

                if (disposal == 2)
                {
                    for (int y = top; y < bottom && right > left; y++)
                    {
                        Array.Clear(canvas, (y * width + left) * 4, (right - left) * 4);
                    }
                }
                else if (disposal == 3)
                {
                    canvas = previous;
                }
            }
        }

        /// <summary>
        /// Takes the square in the middle, in the size that is needed.
        /// </summary>
        private static BitmapSource CreateFrame(BitmapSource source)
        {
            int size = Math.Min(source.PixelWidth, source.PixelHeight);
            BitmapSource result = new CroppedBitmap(source, new Int32Rect((source.PixelWidth - size) / 2, (source.PixelHeight - size) / 2, size, size));

            if (size > MaxSize)
            {
                double scale = (double)MaxSize / size;
                result = new TransformedBitmap(new FormatConvertedBitmap(result, PixelFormats.Pbgra32, null, 0), new ScaleTransform(scale, scale));
            }

            // Keep only the finished pixels, and not the file
            result = new CachedBitmap(result, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            result.Freeze();
            return result;
        }

        private static int GetNumber(ImageMetadata metadata, string query, int fallback)
        {
            try
            {
                return metadata is BitmapMetadata bitmapMetadata && bitmapMetadata.GetQuery(query) is object value ? Convert.ToInt32(value) : fallback;
            }
            catch (Exception)
            {
                // Not every GIF has all of this
                return fallback;
            }
        }
    }
}
