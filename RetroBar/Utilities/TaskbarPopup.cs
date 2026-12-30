using ManagedShell.AppBar;
using ManagedShell.Interop;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace RetroBar.Utilities
{
    /// <summary>
    /// A window that opens next to something on the taskbar, and closes with a click anywhere else. It has the look of the theme.
    /// </summary>
    public abstract class TaskbarPopup : Window
    {
        private static TaskbarPopup _current;
        private static Type _closedType;
        private static DateTime _closedAt;

        private readonly Taskbar _taskbar;
        // The middle of what this belongs to, in pixels
        private readonly Point _target;
        private bool _isClosing;

        protected TaskbarPopup(Taskbar taskbar, FrameworkElement target)
        {
            _taskbar = taskbar;
            _target = target.PointToScreen(new Point(target.ActualWidth / 2, target.ActualHeight / 2));
            Loaded += (sender, e) => UpdatePlace();
        }

        /// <summary>
        /// The distance to the taskbar and the edges of the display.
        /// </summary>
        protected double Gap { get; set; }

        protected AppBarEdge TaskbarEdge => _taskbar.AppBarEdge;

        /// <summary>
        /// The version of Windows that the controls look like, such as Classic or Luna.NormalColor.
        /// </summary>
        protected string ControlStyle => TryFindResource("ControlStyle") as string ?? string.Empty;

        protected bool IsAero => ControlStyle.StartsWith("Aero");

        /// <summary>
        /// Whether the theme is not a version of Windows. These have the plain controls of Windows 2000, in colors of their own.
        /// </summary>
        protected bool HasOwnColors => TryFindResource("WindowFrameStyle") != null && (ControlStyle.Length == 0 || ControlStyle.StartsWith("Classic"));

        /// <summary>
        /// Gives this the look of the theme. Call after InitializeComponent.
        /// </summary>
        protected void ApplyTheme()
        {
            ThemedControls.Attach(this);
        }

        /// <summary>
        /// Sets the edge. None has a title bar, because a click anywhere else closes this.
        /// </summary>
        protected void SetFrame(string name)
        {
            Template = (ControlTemplate)FindResource(name);
        }

        /// <summary>
        /// Closes the window of this type if there is one.
        /// </summary>
        /// <returns>Whether there was one, or the same click has just closed it.</returns>
        protected static bool CloseIfOpen(Type type)
        {
            if (_current?.GetType() == type)
            {
                _current.CloseOnce();
                return true;
            }

            return _closedType == type && DateTime.UtcNow - _closedAt < TimeSpan.FromMilliseconds(300);
        }

        protected void Open()
        {
            Show();

            if (!_isClosing)
            {
                _current = this;
                Activate();
            }
        }

        protected void CloseOnce()
        {
            // Closing also deactivates the window, which would close it again
            if (!_isClosing)
            {
                Close();
            }
        }

        private void UpdatePlace()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;

            if (handle == IntPtr.Zero || !NativeMethods.GetWindowRect(_taskbar.Handle, out NativeMethods.Rect taskbar))
            {
                return;
            }

            // The window itself can still have its last size at this point, so it is not asked
            DpiScale scale = VisualTreeHelper.GetDpi(this);
            int gap = (int)Math.Round(Gap * scale.DpiScaleX);
            int width = (int)Math.Ceiling(ActualWidth * scale.DpiScaleX);
            int height = (int)Math.Ceiling(ActualHeight * scale.DpiScaleY);
            System.Drawing.Rectangle screen = _taskbar.Screen.Bounds;
            int left = (int)_target.X - (width / 2);
            int top = (int)_target.Y - (height / 2);

            switch (_taskbar.AppBarEdge)
            {
                case AppBarEdge.Left:
                    left = taskbar.Right + gap;
                    break;
                case AppBarEdge.Right:
                    left = taskbar.Left - gap - width;
                    break;
                case AppBarEdge.Top:
                    top = taskbar.Bottom + gap;
                    break;
                default:
                    top = taskbar.Top - gap - height;
                    break;
            }

            left = Math.Max(screen.Left + gap, Math.Min(left, screen.Right - gap - width));
            top = Math.Max(screen.Top + gap, Math.Min(top, screen.Bottom - gap - height));
            NativeMethods.SetWindowPos(handle, IntPtr.Zero, left, top, 0, 0,
                (int)NativeMethods.SetWindowPosFlags.SWP_NOSIZE | (int)NativeMethods.SetWindowPosFlags.SWP_NOZORDER | (int)NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            UpdatePlace();
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            // On a display with another scale only the size in pixels changes
            Dispatcher.BeginInvoke(new Action(UpdatePlace));
        }

        protected override void OnDeactivated(EventArgs e)
        {
            base.OnDeactivated(e);
            CloseOnce();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            _isClosing = true;
            _closedType = GetType();
            _closedAt = DateTime.UtcNow;

            if (_current == this)
            {
                _current = null;
            }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);

            if (e.Key == Key.Escape)
            {
                CloseOnce();
                e.Handled = true;
            }
        }
    }
}
