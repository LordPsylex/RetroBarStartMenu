using ManagedShell.Common.Helpers;
using ManagedShell.Interop;
using RetroBar.Utilities;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// An empty window that blurs the desktop behind the Start menu.
    /// Windows blurs a whole window, but the user picture sticks out of the menu, and next to it there should be no glass.
    /// So the blur is not on the menu itself, but on this window, which is only as large as the glass.
    /// </summary>
    internal sealed class StartMenuGlass : Window
    {
        private readonly IntPtr _handle;

        public StartMenuGlass()
        {
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Content = new Border { Background = Brushes.Transparent };
            Focusable = false;
            IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize;
            ShowActivated = false;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            Width = 1;
            Height = 1;

            _handle = new WindowInteropHelper(this).EnsureHandle();
            WindowHelper.HideWindowFromTasks(_handle);

            // Let clicks through
            NativeMethods.SetWindowLong(_handle, NativeMethods.WindowLongFlags.GWL_EXSTYLE,
                NativeMethods.GetWindowLong(_handle, NativeMethods.WindowLongFlags.GWL_EXSTYLE) | (int)NativeMethods.ExtendedWindowStyles.WS_EX_TRANSPARENT);
        }

        /// <summary>
        /// Shows the blur directly behind the menu.
        /// </summary>
        /// <param name="menu">The window of the menu.</param>
        /// <param name="left">Position and size of the glass, in pixels.</param>
        /// <param name="corner">The diameter of the round corners at the top, in pixels.</param>
        public void ShowBehind(IntPtr menu, int left, int top, int width, int height, int corner)
        {
            if (!IsVisible)
            {
                Show();
            }

            int flags = (int)NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE;
            NativeMethods.SetWindowPos(_handle, menu, left, top, width, height, flags);
            // Moving to a display with another scale changes the size, so set it once more
            NativeMethods.SetWindowPos(_handle, menu, left, top, width, height, flags);

            // Going past the bottom of the window leaves the bottom corners square
            GlassHelper.SetRoundCorners(_handle, width, height + corner, corner);
            GlassHelper.SetBlur(_handle, true, StartMenuTheme.GetFlag("UseClearGlass"));
        }

        public void HideGlass()
        {
            if (IsVisible)
            {
                GlassHelper.SetBlur(_handle, false);
                Hide();
            }
        }
    }
}
