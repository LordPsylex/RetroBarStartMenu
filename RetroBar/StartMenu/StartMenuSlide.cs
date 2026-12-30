using ManagedShell.AppBar;
using ManagedShell.Common.Logging;
using ManagedShell.Interop;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Slides a picture of the menu out from the taskbar, in a window of its own.
    /// This runs on a separate thread in step with the display, so loading icons and other work in RetroBar can't disturb it.
    /// </summary>
    internal sealed class StartMenuSlide
    {
        private const double Milliseconds = 320;

        private const int WS_POPUP = unchecked((int)0x80000000);
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int SWP_SHOWWINDOW = 0x0040;
        private const uint ULW_ALPHA = 2;
        private const byte AC_SRC_ALPHA = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct GdiPoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GdiSize
        {
            public int Width;
            public int Height;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BlendFunction
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo
        {
            public int Size;
            public int Width;
            public int Height;
            public short Planes;
            public short BitCount;
            public int Compression;
            public int SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public int ColorsUsed;
            public int ColorsImportant;
            public int Colors;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screenDc, ref GdiPoint position, ref GdiSize size, IntPtr sourceDc, ref GdiPoint source, int colorKey, ref BlendFunction blend, uint flags);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr gdiObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr gdiObject);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);

        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();

        private readonly byte[] _pixels;
        private readonly int _width;
        private readonly int _height;
        private readonly NativeMethods.Rect _target;
        private readonly AppBarEdge _edge;
        private readonly Action _arrived;
        private volatile bool _isStopped;

        /// <param name="picture">What the menu looks like, at the size of the target in pixels.</param>
        /// <param name="target">Where the menu ends up, in pixels.</param>
        /// <param name="edge">The side of the display that the taskbar is on.</param>
        /// <param name="arrived">Called on the animation thread at the end. The picture stays until Stop is called.</param>
        public StartMenuSlide(BitmapSource picture, NativeMethods.Rect target, AppBarEdge edge, Action arrived)
        {
            FormatConvertedBitmap converted = new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0);
            _width = converted.PixelWidth;
            _height = converted.PixelHeight;
            _pixels = new byte[_width * _height * 4];
            converted.CopyPixels(_pixels, _width * 4, 0);

            _target = target;
            _edge = edge;
            _arrived = arrived;
        }

        public void Start()
        {
            Thread thread = new Thread(Run)
            {
                IsBackground = true,
                Name = "Start menu slide",
                Priority = ThreadPriority.Highest
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public void Stop()
        {
            _isStopped = true;
        }

        private void Run()
        {
            System.Windows.Forms.NativeWindow window = new System.Windows.Forms.NativeWindow();
            IntPtr dc = IntPtr.Zero;
            IntPtr bitmap = IntPtr.Zero;
            IntPtr previous = IntPtr.Zero;
            bool hasArrived = false;

            try
            {
                window.CreateHandle(new System.Windows.Forms.CreateParams
                {
                    Style = WS_POPUP,
                    ExStyle = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST,
                    X = _target.Left,
                    Y = _target.Top,
                    Width = 1,
                    Height = 1
                });

                dc = CreateCompatibleDC(IntPtr.Zero);
                BitmapInfo info = new BitmapInfo
                {
                    Size = 40,
                    Width = _width,
                    Height = -_height, // Top row first
                    Planes = 1,
                    BitCount = 32
                };
                bitmap = CreateDIBSection(dc, ref info, 0, out IntPtr bits, IntPtr.Zero, 0);

                if (bitmap == IntPtr.Zero)
                {
                    return;
                }

                Marshal.Copy(_pixels, 0, bits, _pixels.Length);
                previous = SelectObject(dc, bitmap);

                Draw(window.Handle, dc, 0);
                NativeMethods.SetWindowPos(window.Handle, (IntPtr)NativeMethods.WindowZOrder.HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_SHOWWINDOW | (int)NativeMethods.SetWindowPosFlags.SWP_NOSIZE | (int)NativeMethods.SetWindowPosFlags.SWP_NOMOVE | (int)NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE);
                WaitForFrame();

                Stopwatch stopwatch = Stopwatch.StartNew();

                while (!_isStopped && !hasArrived)
                {
                    double progress = Math.Min(1, stopwatch.Elapsed.TotalMilliseconds / Milliseconds);

                    // Fast at first, and gently coming to a stop
                    Draw(window.Handle, dc, 1 - Math.Pow(1 - progress, 3));
                    System.Windows.Forms.Application.DoEvents();
                    WaitForFrame();

                    hasArrived = progress >= 1;
                }

                if (hasArrived)
                {
                    _arrived();
                }

                // Stay on top until the real menu has been drawn underneath, so that there is no gap between the two.
                Stopwatch waiting = Stopwatch.StartNew();
                while (!_isStopped && waiting.ElapsedMilliseconds < 1000)
                {
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(5);
                }
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuSlide: Unable to animate: {e.Message}");
            }
            finally
            {
                if (window.Handle != IntPtr.Zero)
                {
                    window.DestroyHandle();
                }

                if (dc != IntPtr.Zero)
                {
                    if (previous != IntPtr.Zero)
                    {
                        SelectObject(dc, previous);
                    }
                    DeleteDC(dc);
                }

                if (bitmap != IntPtr.Zero)
                {
                    DeleteObject(bitmap);
                }

                if (!hasArrived && !_isStopped)
                {
                    // Something went wrong, so show the menu right away
                    _arrived();
                }
            }
        }

        /// <summary>
        /// Shows the part of the picture that has come out so far. The side at the taskbar stays in place.
        /// </summary>
        private void Draw(IntPtr window, IntPtr dc, double progress)
        {
            bool isVertical = _edge == AppBarEdge.Top || _edge == AppBarEdge.Bottom;
            int length = isVertical ? _height : _width;
            int visible = Math.Clamp((int)Math.Round(length * progress), 1, length);
            int hidden = length - visible;

            GdiPoint position = new GdiPoint { X = _target.Left, Y = _target.Top };
            GdiPoint source = new GdiPoint();
            GdiSize size = new GdiSize { Width = isVertical ? _width : visible, Height = isVertical ? visible : _height };

            switch (_edge)
            {
                case AppBarEdge.Bottom:
                    position.Y += hidden;
                    break;
                case AppBarEdge.Right:
                    position.X += hidden;
                    break;
                case AppBarEdge.Top:
                    source.Y = hidden;
                    break;
                case AppBarEdge.Left:
                    source.X = hidden;
                    break;
            }

            BlendFunction blend = new BlendFunction { SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            UpdateLayeredWindow(window, IntPtr.Zero, ref position, ref size, dc, ref source, 0, ref blend, ULW_ALPHA);
        }

        private static void WaitForFrame()
        {
            // Waits for the display to show the current frame, whatever its refresh rate
            if (DwmFlush() != 0)
            {
                Thread.Sleep(8);
            }
        }
    }
}
