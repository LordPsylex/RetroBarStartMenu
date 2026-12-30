using System;
using System.Text;
using static RetroBar.Borders.BorderNative;

namespace RetroBar.Borders
{
    /// <summary>
    /// Where the parts of a window are, in pixels of the display.
    /// </summary>
    internal readonly record struct BorderLayout(int Left, int Top, int Right, int Bottom, int TitleBottom, int ButtonsLeft, int ButtonsRight, double Scale, bool IsMaximized)
    {
        private const int MinTitleHeight = 18;
        private const int MaxTitleHeight = 60;
        private const int MinWidth = 120;

        // These have buttons and tabs of their own in the title bar, but leave the rest of it to Windows
        private static readonly string[] RibbonClasses = { "CabinetWClass", "ExploreWClass", "MSPaintApp", "WordPadClass" };

        // From this version on, File Explorer has tabs in its title bar
        private static readonly bool IsWindows11 = Environment.OSVersion.Version.Build >= 22000;

        public int SideSize => IsMaximized ? 0 : (int)Math.Round(BorderPainter.SideSize * Scale);

        /// <summary>
        /// How far our title bar goes above the window.
        /// </summary>
        public int TopSize => IsMaximized ? 0 : (int)Math.Round(BorderPainter.TopSize * Scale);

        // The window has a thin line around it, which the sides go over
        public int OuterLeft => IsMaximized ? Left : Left + 1 - SideSize;

        public int OuterRight => IsMaximized ? Right : Right - 1 + SideSize;

        /// <summary>
        /// Gets where a part of the border goes: the title bar, or the left, right or bottom side.
        /// </summary>
        public (int X, int Y) GetPlace(int strip)
        {
            return strip switch
            {
                0 => (OuterLeft, Top - TopSize),
                1 => (OuterLeft, TitleBottom),
                2 => (Right - 1, TitleBottom),
                _ => (OuterLeft, Bottom - 1)
            };
        }

        /// <summary>
        /// Gets a layout on the way from one to another.
        /// </summary>
        public static BorderLayout Between(BorderLayout from, BorderLayout to, double progress)
        {
            if (progress <= 0 || progress >= 1)
            {
                return progress <= 0 ? from : to;
            }

            int Mix(int first, int second) => (int)Math.Round(first + ((second - first) * progress));

            return to with
            {
                Left = Mix(from.Left, to.Left),
                Top = Mix(from.Top, to.Top),
                Right = Mix(from.Right, to.Right),
                Bottom = Mix(from.Bottom, to.Bottom),
                TitleBottom = Mix(from.TitleBottom, to.TitleBottom),
                Scale = from.Scale + ((to.Scale - from.Scale) * progress),
                IsMaximized = false
            };
        }

        /// <summary>
        /// Gets the layout that the window will most likely have when it is maximized.
        /// </summary>
        public BorderLayout Maximize(IntPtr window)
        {
            MONITORINFO info = new MONITORINFO { Size = 40 };

            if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref info))
            {
                return this;
            }

            // The part of the title bar that resizes the window is outside of the display then
            int titleHeight = Math.Max((int)(MinTitleHeight * Scale), TitleBottom - Top - (int)Math.Round(8 * Scale));
            return this with
            {
                Left = info.Work.Left,
                Top = info.Work.Top,
                Right = info.Work.Right,
                Bottom = info.Work.Bottom,
                TitleBottom = info.Work.Top + titleHeight,
                IsMaximized = true
            };
        }

        /// <summary>
        /// Gets the layout of a window that has shrunk to its button in the taskbar.
        /// </summary>
        /// <param name="button">Where that is, or null if there is none.</param>
        public BorderLayout Minimize(IntPtr window, RECT? button)
        {
            RECT place;

            if (button is RECT known)
            {
                place = known;
            }
            else
            {
                MONITORINFO info = new MONITORINFO { Size = 40 };

                if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref info))
                {
                    return this;
                }

                int middle = (info.Work.Left + info.Work.Right) / 2;
                int halfWidth = (int)(80 * Scale);
                place = new RECT { Left = middle - halfWidth, Top = info.Work.Bottom, Right = middle + halfWidth, Bottom = info.Work.Bottom + (int)(30 * Scale) };
            }

            return this with
            {
                Left = place.Left,
                Top = place.Top,
                Right = place.Right,
                Bottom = place.Bottom,
                TitleBottom = Math.Min(place.Bottom, place.Top + TitleBottom - Top),
                IsMaximized = false
            };
        }

        /// <summary>
        /// Gets the layout of a window, or null if it should not have a border of ours.
        /// </summary>
        public static BorderLayout? Create(IntPtr window)
        {
            if (!IsWindowVisible(window) || IsIconic(window) || !HasNormalTitleBar(window) || IsCloaked(window))
            {
                return null;
            }

            if (DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT bounds, 16) != 0 || !GetWindowRect(window, out RECT outer))
            {
                return null;
            }

            IntPtr monitor = MonitorFromWindow(window, 2);
            double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
            bool isMaximized = IsZoomed(window);

            if (isMaximized)
            {
                // A maximized window is a little larger than the display
                MONITORINFO info = new MONITORINFO { Size = 40 };

                if (GetMonitorInfo(monitor, ref info))
                {
                    bounds.Left = Math.Max(bounds.Left, info.Monitor.Left);
                    bounds.Top = Math.Max(bounds.Top, info.Monitor.Top);
                    bounds.Right = Math.Min(bounds.Right, info.Monitor.Right);
                    bounds.Bottom = Math.Min(bounds.Bottom, info.Monitor.Bottom);
                }
            }

            int titleBottom = GetTitleBottom(window, bounds, scale);

            if (titleBottom == 0 || titleBottom >= bounds.Bottom || bounds.Width < MinWidth * scale)
            {
                return null;
            }

            if (DwmGetWindowAttribute(window, DWMWA_CAPTION_BUTTON_BOUNDS, out RECT buttons, 16) != 0 || buttons.Width <= 0 || buttons.Width >= bounds.Width)
            {
                buttons = new RECT();
            }

            // The buttons are relative to the whole window, with the invisible part around it
            int buttonsLeft = buttons.Width == 0 ? bounds.Right : Math.Max(bounds.Left, outer.Left + buttons.Left);
            int buttonsRight = buttons.Width == 0 ? bounds.Right : Math.Min(bounds.Right, outer.Left + buttons.Right);
            return new BorderLayout(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom, titleBottom, buttonsLeft, buttonsRight, scale, isMaximized);
        }

        /// <summary>
        /// Gets where the title bar ends, or 0 if the program draws its own.
        /// </summary>
        private static int GetTitleBottom(IntPtr window, RECT bounds, double scale)
        {
            bool IsPlausible(int bottom) => bottom - bounds.Top >= MinTitleHeight * scale && bottom - bounds.Top <= MaxTitleHeight * scale;

            POINT client = new POINT();
            ClientToScreen(window, ref client);

            if (GetMenu(window) == IntPtr.Zero && IsPlausible(client.Y))
            {
                return client.Y;
            }

            // Programs with a title bar of their own have their contents start at the very top
            if (client.Y - bounds.Top < MinTitleHeight * scale && !IsRibbonWindow(window))
            {
                return 0;
            }

            TITLEBARINFO info = new TITLEBARINFO { Size = 44 };

            if (GetTitleBarInfo(window, ref info) && IsPlausible(info.TitleBar.Bottom))
            {
                return info.TitleBar.Bottom;
            }

            return 0;
        }

        private static bool HasNormalTitleBar(IntPtr window)
        {
            long style = GetWindowLong(window, GWL_STYLE);
            long extendedStyle = GetWindowLong(window, GWL_EXSTYLE);

            return (style & WS_CAPTION) == WS_CAPTION
                && (extendedStyle & (WS_EX_TOOLWINDOW | WS_EX_LAYOUTRTL)) == 0
                && DwmGetWindowAttribute(window, DWMWA_NCRENDERING_ENABLED, out int isDrawnByWindows, 4) == 0
                && isDrawnByWindows != 0;
        }

        private static bool IsCloaked(IntPtr window)
        {
            // Such as on another virtual desktop
            return DwmGetWindowAttribute(window, DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0;
        }

        private static bool IsRibbonWindow(IntPtr window)
        {
            if (IsWindows11)
            {
                return false;
            }

            StringBuilder name = new StringBuilder(64);
            GetClassName(window, name, name.Capacity);
            return Array.IndexOf(RibbonClasses, name.ToString()) >= 0;
        }
    }
}
