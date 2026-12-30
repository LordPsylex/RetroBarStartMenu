using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static RetroBar.Borders.BorderNative;

namespace RetroBar.Borders
{
    /// <summary>
    /// Shows what is in another window, without its title bar, in any size. This is what the taskbar of Windows uses for its previews.
    /// </summary>
    internal sealed class WindowPicture : NativeWindow, IDisposable
    {
        private const int WM_ERASEBKGND = 0x0014;

        private readonly IntPtr _thumbnail;

        /// <param name="source">Where the parts of that window are.</param>
        public WindowPicture(IntPtr window, BorderLayout source)
        {
            Source = source;
            CreateHandle(new CreateParams
            {
                Style = WS_POPUP,
                ExStyle = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
                Width = 1,
                Height = 1
            });
            SetLayeredWindowAttributes(Handle, 0, 0, LWA_ALPHA);

            if (DwmRegisterThumbnail(Handle, window, out _thumbnail) != 0)
            {
                _thumbnail = IntPtr.Zero;
            }
        }

        /// <summary>
        /// Where the parts of the window itself are.
        /// </summary>
        public BorderLayout Source { get; set; }

        public void Update(BorderLayout layout, byte alpha)
        {
            int width = layout.Right - layout.Left;
            int height = layout.Bottom - layout.TitleBottom;
            bool isShown = width > 0 && height > 0 && SetSource(width, height);
            SetLayeredWindowAttributes(Handle, 0, isShown ? alpha : (byte)0, LWA_ALPHA);

            if (isShown)
            {
                SetWindowPos(Handle, IntPtr.Zero, layout.Left, layout.TitleBottom, width, height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }
        }

        public void Dispose()
        {
            if (_thumbnail != IntPtr.Zero)
            {
                DwmUnregisterThumbnail(_thumbnail);
            }

            DestroyHandle();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_ERASEBKGND)
            {
                // The picture goes over all of it
                m.Result = new IntPtr(1);
                return;
            }

            base.WndProc(ref m);
        }

        private bool SetSource(int width, int height)
        {
            if (_thumbnail == IntPtr.Zero || DwmQueryThumbnailSourceSize(_thumbnail, out SIZE size) != 0)
            {
                return false;
            }

            int sourceWidth = Source.Right - Source.Left;

            // Windows doesn't always have a picture of a minimized window
            if (size.Width < sourceWidth / 2)
            {
                return false;
            }

            // It may have the invisible edges around the window as well
            int edge = Math.Max(0, (size.Width - sourceWidth) / 2);
            int top = (Source.IsMaximized ? edge : 0) + Source.TitleBottom - Source.Top;

            if (top >= size.Height - edge)
            {
                return false;
            }

            DWM_THUMBNAIL_PROPERTIES properties = new DWM_THUMBNAIL_PROPERTIES
            {
                Flags = DWM_TNP_RECTDESTINATION | DWM_TNP_RECTSOURCE | DWM_TNP_OPACITY | DWM_TNP_VISIBLE,
                Destination = new RECT { Right = width, Bottom = height },
                Source = new RECT { Left = edge, Top = top, Right = size.Width - edge, Bottom = size.Height - edge },
                Opacity = 255,
                // Every byte, since it depends on the version of the headers where this one begins
                IsVisible = 0x01010101
            };
            return DwmUpdateThumbnailProperties(_thumbnail, ref properties) == 0;
        }
    }
}
