using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static RetroBar.Borders.BorderNative;

namespace RetroBar.Borders
{
    /// <summary>
    /// A small window of our own that shows one side of a border.
    /// </summary>
    internal sealed class BorderStrip : IDisposable
    {
        private const uint ULW_ALPHA = 2;
        private const byte AC_SRC_ALPHA = 1;

        private const int CS_DBLCLKS = 0x0008;

        private readonly NativeWindow _window;

        /// <param name="mouseWindow">Handles the mouse. Without it, the mouse goes through.</param>
        public BorderStrip(NativeWindow mouseWindow = null)
        {
            _window = mouseWindow ?? new NativeWindow();
            _window.CreateHandle(new CreateParams
            {
                Style = WS_POPUP,
                ClassStyle = CS_DBLCLKS,
                ExStyle = WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | (mouseWindow == null ? WS_EX_TRANSPARENT : 0),
                Width = 1,
                Height = 1
            });
        }

        public IntPtr Handle => _window.Handle;

        /// <summary>
        /// Changes the picture, and with it the size.
        /// </summary>
        public void SetPicture(BorderPicture picture, int x, int y, byte alpha = 255)
        {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
            IntPtr bitmap = IntPtr.Zero;
            IntPtr previous = IntPtr.Zero;

            try
            {
                BITMAPINFO info = new BITMAPINFO
                {
                    Size = 40,
                    Width = picture.Width,
                    Height = -picture.Height, // Top row first
                    Planes = 1,
                    BitCount = 32
                };
                bitmap = CreateDIBSection(dc, ref info, 0, out IntPtr bits, IntPtr.Zero, 0);

                if (bitmap == IntPtr.Zero)
                {
                    return;
                }

                Marshal.Copy(picture.Pixels, 0, bits, picture.Pixels.Length);
                previous = SelectObject(dc, bitmap);

                POINT position = new POINT { X = x, Y = y };
                POINT source = new POINT();
                SIZE size = new SIZE { Width = picture.Width, Height = picture.Height };
                BLENDFUNCTION blend = new BLENDFUNCTION { SourceConstantAlpha = alpha, AlphaFormat = AC_SRC_ALPHA };
                UpdateLayeredWindow(Handle, IntPtr.Zero, ref position, ref size, dc, ref source, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                if (previous != IntPtr.Zero)
                {
                    SelectObject(dc, previous);
                }

                if (bitmap != IntPtr.Zero)
                {
                    DeleteObject(bitmap);
                }

                DeleteDC(dc);
            }
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                _window.DestroyHandle();
            }
        }
    }

    /// <summary>
    /// Pixels with premultiplied transparency, which is what Windows wants.
    /// </summary>
    internal sealed record BorderPicture(byte[] Pixels, int Width, int Height);
}
