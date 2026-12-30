using ManagedShell.Common.Enums;
using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using ManagedShell.ShellFolders;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Loads icons from the shell in the background, and keeps them for the next time the menu is opened.
    /// </summary>
    internal static class StartMenuIcons
    {
        private static readonly Dictionary<(string, IconSize), Task<ImageSource>> _icons = new();
        private static readonly Dictionary<string, ImageSource> _customIcons = new();
        private static bool? _hasCustomIcons;

        public static Task<ImageSource> GetAsync(string parsingName, IconSize size)
        {
            if (!_icons.TryGetValue((parsingName, size), out Task<ImageSource> task))
            {
                task = Task.Factory.StartNew(() => Load(parsingName, size), CancellationToken.None, TaskCreationOptions.None, IconHelper.IconScheduler);
                _icons[(parsingName, size)] = task;
            }

            return task;
        }

        /// <summary>
        /// Call from the UI thread only.
        /// </summary>
        public static async void LoadInto(StartMenuItem item, string parsingName, IconSize size)
        {
            try
            {
                item.Icon = await GetAsync(parsingName, size);

                if (item.Icon == null)
                {
                    // Try again next time
                    _icons.Remove((parsingName, size));
                }
            }
            catch (Exception e)
            {
                _icons.Remove((parsingName, size));
                ShellLogger.Warning($"StartMenuIcons: Unable to load icon for {parsingName}: {e.Message}");
            }
        }

        /// <summary>
        /// Waits until the requested icons are ready, but not for longer than the given time.
        /// </summary>
        public static Task WaitForLoading(int milliseconds)
        {
            List<Task> loading = new List<Task>();

            foreach (Task<ImageSource> task in _icons.Values)
            {
                if (!task.IsCompleted)
                {
                    loading.Add(task);
                }
            }

            return loading.Count == 0 ? Task.CompletedTask : Task.WhenAny(Task.WhenAll(loading), Task.Delay(milliseconds));
        }

        private static ImageSource Load(string parsingName, IconSize size)
        {
            using ShellItem shellItem = new ShellItem(parsingName) { AllowAsync = false };
            ImageSource icon = size switch
            {
                IconSize.Small => shellItem.SmallIcon,
                IconSize.ExtraLarge => shellItem.ExtraLargeIcon,
                _ => shellItem.LargeIcon
            };

            return icon is BitmapSource bitmap && IsWhite(bitmap) ? AddPlate(bitmap) : icon;
        }

        /// <summary>
        /// Looks for a replacement for one of the built-in icons, in the StartMenuIcons folder next to the RetroBar settings.
        /// </summary>
        public static ImageSource GetCustomIcon(string name)
        {
            _hasCustomIcons ??= Directory.Exists("StartMenuIcons".InLocalAppData());

            if (_hasCustomIcons == false)
            {
                return null;
            }

            if (!_customIcons.TryGetValue(name, out ImageSource icon))
            {
                icon = LoadCustomIcon(name);
                _customIcons[name] = icon;
            }

            return icon;
        }

        /// <summary>
        /// Looks at the disk again for the next icon, in case the user added or changed some.
        /// </summary>
        public static void ResetCustomIcons()
        {
            _hasCustomIcons = null;
            _customIcons.Clear();
        }

        private static ImageSource LoadCustomIcon(string name)
        {
            foreach (string extension in new[] { ".png", ".ico" })
            {
                string path = "StartMenuIcons".InLocalAppData(name + extension);

                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    // Icon files hold several sizes, so take the largest
                    using FileStream stream = File.OpenRead(path);
                    BitmapSource largest = null;
                    foreach (BitmapFrame frame in BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames)
                    {
                        if (largest == null || frame.PixelWidth > largest.PixelWidth)
                        {
                            largest = frame;
                        }
                    }
                    largest?.Freeze();
                    return largest;
                }
                catch (Exception e)
                {
                    ShellLogger.Warning($"StartMenuIcons: Unable to load {path}: {e.Message}");
                }
            }

            return null;
        }

        /// <summary>
        /// Many Store apps have a plain white icon, which would not be visible on a light menu.
        /// </summary>
        private static bool IsWhite(BitmapSource bitmap)
        {
            byte[] pixels = BitmapPixels.Get(bitmap);

            bool hasContent = false;
            bool hasTransparency = false;

            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] < 128)
                {
                    hasTransparency = true;
                    continue;
                }

                hasContent = true;

                if (pixels[i] < 215 || pixels[i + 1] < 215 || pixels[i + 2] < 215)
                {
                    return false;
                }
            }

            return hasContent && hasTransparency;
        }

        private static ImageSource AddPlate(BitmapSource bitmap)
        {
            // Sized in pixels, and scaled to the icon size by the menu
            double width = bitmap.PixelWidth;
            double height = bitmap.PixelHeight;

            DrawingGroup group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x4a, 0x6f, 0xa5)), null,
                new RectangleGeometry(new Rect(0, 0, width, height), width / 8, height / 8)));
            group.Children.Add(new ImageDrawing(bitmap, new Rect(width * 0.12, height * 0.12, width * 0.76, height * 0.76)));

            DrawingImage image = new DrawingImage(group);
            image.Freeze();
            return image;
        }
    }
}
