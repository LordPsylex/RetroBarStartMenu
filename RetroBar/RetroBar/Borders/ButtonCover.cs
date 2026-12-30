using ManagedShell.Common.Logging;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using static RetroBar.Borders.BorderNative;

namespace RetroBar.Borders
{
    /// <summary>
    /// An invisible window over the real buttons of a title bar, which are wider than ours. It handles the mouse there,
    /// and asks the program to do what its own buttons and title bar would.
    /// </summary>
    internal sealed class ButtonCover : NativeWindow, IDisposable
    {
        // How far the mouse has to go before it moves the window
        private const int DragDistance = 4;
        private const int WM_SETCURSOR = 0x0020;
        private const int IDC_ARROW = 32512;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int WM_SYSCOMMAND = 0x0112;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_LBUTTONDBLCLK = 0x0203;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_CAPTURECHANGED = 0x0215;
        private const int WM_MOUSELEAVE = 0x02A3;
        private const int WM_POPUPSYSTEMMENU = 0x0313;
        private const int MA_NOACTIVATE = 3;
        private const int SC_MINIMIZE = 0xF020;
        private const int SC_MAXIMIZE = 0xF030;
        private const int SC_CLOSE = 0xF060;
        private const int SC_RESTORE = 0xF120;
        private const int SC_CONTEXTHELP = 0xF180;

        private readonly IntPtr _target;
        private readonly BorderStrip _strip;
        private int _width;
        private int _height;
        private int _pressed = -1;
        // Where the mouse went down on the title bar, until it goes up again, and where the window was
        private POINT? _dragStart;
        private RECT _dragPlace;
        private bool _isDragging;
        private bool _isTracking;

        /// <param name="target">The window that the buttons are for.</param>
        public ButtonCover(IntPtr target)
        {
            _target = target;
            _strip = new BorderStrip(this);
        }

        /// <summary>
        /// Another button lights up or is held down.
        /// </summary>
        public event Action Changed;

        /// <summary>
        /// A button was clicked, or something that does the same. Call the last part to make the window do it.
        /// </summary>
        public event Action<BorderButton, Action> Clicked;

        /// <summary>
        /// The mouse went down. Has to make sure that this is right above its window.
        /// </summary>
        public event Action Pressing;

        /// <summary>
        /// Windows doesn't let us send anything to the program.
        /// </summary>
        public event Action Refused;

        /// <summary>
        /// The buttons, with the places where the mouse can click them, from the top left corner of this window.
        /// </summary>
        public List<(BorderButton Button, Rect Place, bool IsEnabled)> Buttons { get; set; } = [];

        public int HoveredButton { get; private set; } = -1;

        /// <summary>
        /// The button that is held down, if the mouse is still on it.
        /// </summary>
        public int PressedButton => _pressed == HoveredButton ? _pressed : -1;

        public void SetSize(int width, int height, int x, int y)
        {
            if (_width == width && _height == height)
            {
                return;
            }

            _width = width;
            _height = height;

            // The mouse goes through pixels that are fully transparent, so these are almost
            byte[] pixels = new byte[width * height * 4];

            for (int i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 1;
            }

            _strip.SetPicture(new BorderPicture(pixels, width, height), x, y);
        }

        public void Dispose()
        {
            _strip.Dispose();
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_SETCURSOR:
                    // Otherwise, it stays what it was before, such as busy
                    SetCursor(LoadCursor(IntPtr.Zero, new IntPtr(IDC_ARROW)));
                    m.Result = new IntPtr(1);
                    return;
                case WM_MOUSEACTIVATE:
                    m.Result = new IntPtr(MA_NOACTIVATE);
                    return;
                case WM_MOUSEMOVE:
                    if (_dragStart is POINT start)
                    {
                        Drag(start);
                        return;
                    }

                    TrackLeave();
                    Hover(FindButton(m.LParam));
                    return;
                case WM_MOUSELEAVE:
                    _isTracking = false;
                    Hover(-1);
                    return;
                case WM_LBUTTONDOWN:
                    Press(m.LParam, false);
                    return;
                case WM_LBUTTONDBLCLK:
                    Press(m.LParam, true);
                    return;
                case WM_LBUTTONUP:
                    Release(m.LParam);
                    return;
                case WM_RBUTTONUP:
                    if (Activate())
                    {
                        Post(WM_POPUPSYSTEMMENU, 0, GetCursor());
                    }
                    return;
                case WM_CAPTURECHANGED:
                    _dragStart = null;

                    if (_pressed >= 0)
                    {
                        _pressed = -1;
                        Changed?.Invoke();
                    }
                    return;
            }

            base.WndProc(ref m);
        }

        private void Press(IntPtr position, bool isDoubleClick)
        {
            Pressing?.Invoke();
            GetCursorPos(out POINT cursor);

            if (WindowFromPoint(cursor) != Handle)
            {
                // This was above another window by mistake, so the click was meant for that one
                return;
            }

            int button = FindButton(position);
            _dragStart = null;

            if (button >= 0)
            {
                if (!IsWindowEnabled(_target))
                {
                    Activate();
                }
                else if (Buttons[button].IsEnabled)
                {
                    HoveredButton = button;
                    _pressed = button;
                    SetCapture(Handle);
                    Changed?.Invoke();
                }

                return;
            }

            // The rest is title bar
            if (!Activate())
            {
                return;
            }

            if (isDoubleClick)
            {
                if ((GetWindowLong(_target, GWL_STYLE) & WS_MAXIMIZEBOX) != 0)
                {
                    Click(IsZoomed(_target) ? BorderButton.Restore : BorderButton.Maximize);
                }
            }
            else
            {
                GetWindowRect(_target, out _dragPlace);
                _isDragging = false;
                SetCapture(Handle);
                _dragStart = cursor;
            }
        }

        private void Drag(POINT start)
        {
            GetCursorPos(out POINT cursor);

            int right = cursor.X - start.X;
            int down = cursor.Y - start.Y;

            if ((!_isDragging && Math.Abs(right) < DragDistance && Math.Abs(down) < DragDistance) || IsZoomed(_target))
            {
                return;
            }

            // Not left to the program, because that doesn't always find out that the mouse button went up here
            _isDragging = true;
            SetWindowPos(_target, IntPtr.Zero, _dragPlace.Left + right, _dragPlace.Top + down, 0, 0,
                SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNCWINDOWPOS);
        }

        private void Release(IntPtr position)
        {
            if (_dragStart != null)
            {
                _dragStart = null;
                ReleaseCapture();
                return;
            }

            if (_pressed < 0)
            {
                return;
            }

            int pressed = _pressed;
            _pressed = -1;
            ReleaseCapture();
            bool isClick = FindButton(position) == pressed;
            Hover(FindButton(position));
            Changed?.Invoke();

            if (isClick && pressed < Buttons.Count)
            {
                Click(Buttons[pressed].Button);
            }
        }

        private void Click(BorderButton button)
        {
            if (button != BorderButton.Minimize && !Activate())
            {
                return;
            }

            ShellLogger.Info($"ButtonCover: {button} was clicked");
            IntPtr cursor = GetCursor();
            Clicked?.Invoke(button, () => Post(WM_SYSCOMMAND, button switch
            {
                BorderButton.Minimize => SC_MINIMIZE,
                BorderButton.Maximize => SC_MAXIMIZE,
                BorderButton.Restore => SC_RESTORE,
                BorderButton.Help => SC_CONTEXTHELP,
                _ => SC_CLOSE
            }, cursor));
        }

        /// <summary>
        /// Brings the window to the front, or the dialog that it is waiting for.
        /// </summary>
        /// <returns>Whether the window itself can be used.</returns>
        private bool Activate()
        {
            bool isEnabled = IsWindowEnabled(_target);
            SetForegroundWindow(isEnabled ? _target : GetLastActivePopup(_target));
            return isEnabled;
        }

        private void Post(int message, int wParam, IntPtr lParam)
        {
            if (!PostMessage(_target, (uint)message, new IntPtr(wParam), lParam))
            {
                Refused?.Invoke();
            }
        }

        private void Hover(int button)
        {
            if (HoveredButton != button)
            {
                HoveredButton = button;
                Changed?.Invoke();
            }
        }

        private void TrackLeave()
        {
            if (!_isTracking)
            {
                TRACKMOUSEEVENT request = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = TME_LEAVE, Window = Handle };
                _isTracking = TrackMouseEvent(ref request);
            }
        }

        private int FindButton(IntPtr position)
        {
            int value = unchecked((int)position.ToInt64());
            // These can be negative while a button is held down
            Point point = new Point(unchecked((short)value), unchecked((short)(value >> 16)));
            return Buttons.FindIndex(button => button.Place.Contains(point));
        }

        /// <summary>
        /// Gets the place of the mouse on the display, the way that messages have it.
        /// </summary>
        private static IntPtr GetCursor()
        {
            GetCursorPos(out POINT point);
            return new IntPtr(unchecked((point.Y << 16) | (point.X & 0xffff)));
        }
    }
}
