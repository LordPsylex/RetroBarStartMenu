using ManagedShell.Interop;
using RetroBar.Extensions;
using RetroBar.Utilities;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Closes the menu when something else is clicked. Losing the focus closes it too, but not every click takes the focus away.
    /// </summary>
    public partial class StartMenuWindow
    {
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(LowLevelMouseHook.POINT point);

        private LowLevelMouseHook _clickHook;

        private void StartWatchingClicks()
        {
            if (_clickHook != null)
            {
                return;
            }

            _clickHook = new LowLevelMouseHook();
            _clickHook.LowLevelMouseEvent += ClickHook_LowLevelMouseEvent;
            _clickHook.Initialize();
        }

        private void StopWatchingClicks()
        {
            if (_clickHook == null)
            {
                return;
            }

            _clickHook.LowLevelMouseEvent -= ClickHook_LowLevelMouseEvent;
            _clickHook.Dispose();
            _clickHook = null;
        }

        private void ClickHook_LowLevelMouseEvent(object sender, LowLevelMouseHook.LowLevelMouseEventArgs e)
        {
            if (e.Message is not (NativeMethods.WM.LBUTTONDOWN or NativeMethods.WM.RBUTTONDOWN or NativeMethods.WM.MBUTTONDOWN))
            {
                return;
            }

            // Windows waits for this method, so leave the work for later
            LowLevelMouseHook.POINT point = e.HookStruct.pt;
            int openCount = _openCount;

            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (IsOpen && openCount == _openCount && IsOutsideClick(point))
                {
                    HideMenu();
                }
            }));
        }

        private static bool IsOutsideClick(LowLevelMouseHook.POINT point)
        {
            IntPtr window = WindowFromPoint(point);
            NativeMethods.GetWindowThreadProcessId(window, out uint processId);

            if (processId != (uint)Environment.ProcessId)
            {
                return true;
            }

            if (HwndSource.FromHwnd(window)?.RootVisual is Taskbar taskbar)
            {
                // The Start button closes the menu by itself
                return !taskbar.StartButton.ContainsScreenPoint(new Point(point.X, point.Y));
            }

            // The menu, its submenus and its right-click menus
            return false;
        }

        /// <summary>
        /// A click elsewhere in the menu closes the submenus. Clicks inside submenus do not come here, since those are other windows.
        /// </summary>
        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_levels.Count > 1 && !_levels[1].Owner.IsMouseOver)
            {
                CloseLevelsAfter(0);
                SetCurrent(_levels[0], null);
            }
        }
    }
}
