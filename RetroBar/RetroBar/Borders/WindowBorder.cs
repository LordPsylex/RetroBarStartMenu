using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static RetroBar.Borders.BorderNative;

namespace RetroBar.Borders
{
    /// <summary>
    /// The border around one window of another program: a title bar on top of the real one, and three sides next to it.
    /// </summary>
    internal sealed class WindowBorder : IDisposable
    {
        private const uint WM_GETICON = 0x007F;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private const uint SWP_HIDEWINDOW = 0x0080;
        private const int GCLP_HICON = -14;
        private const int GCLP_HICONSM = -34;

        // From top to bottom
        private readonly BorderStrip[] _strips = { new BorderStrip(), new BorderStrip(), new BorderStrip(), new BorderStrip() };
        // Above all of those
        private readonly ButtonCover _cover;
        private readonly ImageSource _icon;
        private BorderPainter _painter;
        private BorderLayout _layout;
        private bool _isActive;
        private string _text;
        // From the left of the title bar
        private int _buttonsLeft;

        public WindowBorder(IntPtr window, BorderPainter painter, BorderLayout layout, bool isActive)
        {
            Window = window;
            _painter = painter;
            _layout = layout;
            _isActive = isActive;
            _cover = new ButtonCover(window);
            _cover.Changed += PaintTitle;
            _cover.Clicked += (button, send) => Clicked?.Invoke(this, button, send);
            _cover.Pressing += () =>
            {
                if (!IsInPlace())
                {
                    Restack();
                }
            };
            _cover.Refused += () => Refused?.Invoke(this);
            _icon = GetIcon();
            _text = GetText();
            PaintTitle();
            PaintSides();
            Restack();
        }

        /// <summary>
        /// The buttons can't work for this window.
        /// </summary>
        public event Action<WindowBorder> Refused;

        /// <summary>
        /// A button was clicked. The last part makes the window do it.
        /// </summary>
        public event Action<WindowBorder, BorderButton, Action> Clicked;

        public IntPtr Window { get; }

        public BorderLook Look => new BorderLook(_text, _icon, _isActive, GetButtonKinds(), _layout);

        /// <summary>
        /// How many times in a row the window had moved without Windows telling us.
        /// </summary>
        public int MissedMoves { get; set; }

        /// <summary>
        /// Puts the border around the window again if that has moved or changed.
        /// </summary>
        /// <returns>Whether there was something to do.</returns>
        public bool Update(BorderLayout layout)
        {
            BorderLayout previous = _layout;

            if (layout == previous)
            {
                return false;
            }

            _layout = layout;
            bool isSameKind = layout.Scale == previous.Scale && layout.IsMaximized == previous.IsMaximized;
            bool isSameWidth = layout.Right - layout.Left == previous.Right - previous.Left;
            bool isSameHeight = layout.Bottom - layout.TitleBottom == previous.Bottom - previous.TitleBottom;
            bool isSameTitle = isSameKind && isSameWidth
                && layout.TitleBottom - layout.Top == previous.TitleBottom - previous.Top
                && layout.ButtonsLeft - layout.Left == previous.ButtonsLeft - previous.Left
                && layout.ButtonsRight - layout.Left == previous.ButtonsRight - previous.Left;

            if (!isSameTitle)
            {
                PaintTitle();
            }

            if (!isSameKind || !isSameWidth || !isSameHeight)
            {
                PaintSides();
            }

            if (layout.IsMaximized != previous.IsMaximized)
            {
                // The sides come or go
                Restack();
            }
            else
            {
                Move();
            }

            return true;
        }

        public void SetPainter(BorderPainter painter)
        {
            _painter = painter;
            PaintTitle();
            PaintSides();
        }

        public void SetActive(bool isActive)
        {
            if (_isActive != isActive)
            {
                _isActive = isActive;
                PaintTitle();
                PaintSides();
            }
        }

        public void UpdateText()
        {
            string text = GetText();

            if (_text != text)
            {
                _text = text;
                PaintTitle();
            }
        }

        /// <summary>
        /// Gets whether the strips are right above the window, with nothing in between.
        /// </summary>
        public bool IsInPlace()
        {
            // From the top one down. Hidden ones keep their place as well.
            IntPtr next = GetWindow(_cover.Handle, GW_HWNDNEXT);
            int count = 0;

            while (next != IntPtr.Zero && next != Window && (IsStrip(next) || !IsWindowVisible(next)))
            {
                count += IsStrip(next) ? 1 : 0;
                next = GetWindow(next, GW_HWNDNEXT);
            }

            return next == Window && count == _strips.Length;
        }

        /// <summary>
        /// Puts the strips right above the window, and so below everything that is above the window.
        /// </summary>
        public void Restack()
        {
            bool isTopmost = (GetWindowLong(Window, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
            IntPtr above = GetWindow(Window, GW_HWNDPREV);

            while (above != IntPtr.Zero && IsStrip(above))
            {
                above = GetWindow(above, GW_HWNDPREV);
            }

            if (!isTopmost)
            {
                foreach (IntPtr strip in _strips.Select(strip => strip.Handle).Append(_cover.Handle))
                {
                    if ((GetWindowLong(strip, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0)
                    {
                        SetWindowPos(strip, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
                    }
                }
            }

            if (above == IntPtr.Zero || (!isTopmost && (GetWindowLong(above, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0))
            {
                // The window is the first of its kind
                above = isTopmost ? HWND_TOPMOST : HWND_TOP;
            }

            Move(above);
        }

        public void Dispose()
        {
            _cover.Dispose();

            foreach (BorderStrip strip in _strips)
            {
                strip.Dispose();
            }
        }

        private bool IsStrip(IntPtr window)
        {
            return window == _cover.Handle || Array.Exists(_strips, strip => strip.Handle == window);
        }

        /// <summary>
        /// Moves all strips at once.
        /// </summary>
        /// <param name="above">What to put them below, or null to leave the order as it is.</param>
        private void Move(IntPtr? above = null)
        {
            IntPtr info = BeginDeferWindowPos(_strips.Length + 1);
            uint flags = SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | (above == null ? SWP_NOZORDER : 0);
            IntPtr previous = above ?? IntPtr.Zero;

            if (info != IntPtr.Zero)
            {
                (int x, int y) = CoverPlace;
                info = DeferWindowPos(info, _cover.Handle, previous, x, y, 0, 0, flags | (_cover.Buttons.Count > 0 ? SWP_SHOWWINDOW : SWP_HIDEWINDOW));
                previous = _cover.Handle;
            }

            for (int i = 0; i < _strips.Length && info != IntPtr.Zero; i++)
            {
                (int x, int y) = _layout.GetPlace(i);
                // A maximized window has a title bar only. Hidden ones stay, since they show again soon.
                bool isShown = i == 0 || !_layout.IsMaximized;
                info = DeferWindowPos(info, _strips[i].Handle, previous, x, y, 0, 0, flags | (isShown ? SWP_SHOWWINDOW : SWP_HIDEWINDOW));
                previous = _strips[i].Handle;
            }

            if (info != IntPtr.Zero)
            {
                EndDeferWindowPos(info);
            }
        }

        // Goes over the real buttons, and over ours if those need more room. The rest of the title bar gets the mouse itself.
        private (int X, int Y) CoverPlace => (Math.Min(_layout.ButtonsLeft, _layout.OuterLeft + _buttonsLeft), _layout.Top);

        private void PaintTitle()
        {
            int width = _layout.OuterRight - _layout.OuterLeft;
            int height = _layout.TitleBottom - _layout.Top + _layout.TopSize;

            if (width <= 0 || height <= 0)
            {
                return;
            }

            List<(BorderButton Button, Rect Place, bool IsEnabled)> buttons = GetButtons(width, height);
            UpdateCover(buttons, height);
            BorderPicture picture = _painter.PaintTitle(new BorderTitle
            {
                Width = width,
                Height = height,
                Scale = _layout.Scale,
                Text = _text,
                Icon = _icon,
                IsActive = _isActive,
                IsMaximized = _layout.IsMaximized,
                Buttons = buttons,
                HoveredButton = _cover.HoveredButton,
                PressedButton = _cover.PressedButton
            });
            SetPicture(0, picture);
        }

        private void UpdateCover(List<(BorderButton Button, Rect Place, bool IsEnabled)> buttons, int height)
        {
            _buttonsLeft = buttons.Count == 0 ? _layout.OuterRight - _layout.OuterLeft : (int)buttons[0].Place.Left;
            (int left, int top) = CoverPlace;
            double offset = left - _layout.OuterLeft;

            _cover.Buttons = buttons.ConvertAll(button =>
            {
                Rect place = button.Place;
                double right = place.Right;

                if (_layout.IsMaximized)
                {
                    // So that the corner of the display closes the window
                    place = new Rect(place.Left, 0, place.Width, height);
                    right = button.Button == BorderButton.Close ? _layout.OuterRight - _layout.OuterLeft : right;
                }

                return (button.Button, new Rect(place.Left - offset, place.Top - _layout.TopSize, right - place.Left, place.Height), button.IsEnabled);
            });

            if (buttons.Count > 0)
            {
                int right = Math.Max(_layout.ButtonsRight, Math.Min(_layout.Right, _layout.OuterLeft + (int)buttons[^1].Place.Right));
                _cover.SetSize(right - left, _layout.TitleBottom - _layout.Top, left, top);
            }
        }

        private void PaintSides()
        {
            BorderPicture[] sides = _painter.PaintSides(_layout, _isActive);

            for (int i = 0; i < sides.Length; i++)
            {
                if (sides[i] != null)
                {
                    SetPicture(i + 1, sides[i]);
                }
            }
        }

        private void SetPicture(int strip, BorderPicture picture)
        {
            (int x, int y) = _layout.GetPlace(strip);
            _strips[strip].SetPicture(picture, x, y);
        }

        private List<(BorderButton, Rect, bool)> GetButtons(int width, int height)
        {
            List<(BorderButton Button, bool IsEnabled)> kinds = GetButtonKinds();
            List<Rect> places = _painter.PlaceButtons(kinds.ConvertAll(kind => kind.Button), width, height, _layout.Scale, _layout.IsMaximized);
            return kinds.Select((kind, i) => (kind.Button, places[i], kind.IsEnabled)).ToList();
        }

        /// <summary>
        /// Gets the buttons that the real title bar has.
        /// </summary>
        private List<(BorderButton Button, bool IsEnabled)> GetButtonKinds()
        {
            long style = GetWindowLong(Window, GWL_STYLE);

            if ((style & WS_SYSMENU) == 0 || _layout.ButtonsRight <= _layout.ButtonsLeft)
            {
                return [];
            }

            List<(BorderButton Button, bool IsEnabled)> kinds = [];
            bool canMinimize = (style & WS_MINIMIZEBOX) != 0;
            bool canMaximize = (style & WS_MAXIMIZEBOX) != 0;

            if (canMinimize || canMaximize)
            {
                kinds.Add((BorderButton.Minimize, canMinimize));
                kinds.Add((_layout.IsMaximized ? BorderButton.Restore : BorderButton.Maximize, canMaximize));
            }
            else if ((GetWindowLong(Window, GWL_EXSTYLE) & WS_EX_CONTEXTHELP) != 0)
            {
                kinds.Add((BorderButton.Help, true));
            }

            kinds.Add((BorderButton.Close, true));
            return kinds;
        }

        private string GetText()
        {
            // For windows of other programs, Windows answers this itself, so it works even if one hangs
            StringBuilder text = new StringBuilder(256);
            GetWindowText(Window, text, text.Capacity);
            return text.ToString();
        }

        private ImageSource GetIcon()
        {
            IntPtr icon = IntPtr.Zero;

            // Small icon for the display, small icon, large icon
            foreach (int kind in new[] { 2, 0, 1 })
            {
                if (icon == IntPtr.Zero)
                {
                    if (SendMessageTimeout(Window, WM_GETICON, new IntPtr(kind), IntPtr.Zero, SMTO_ABORTIFHUNG, 50, out icon) == IntPtr.Zero)
                    {
                        icon = IntPtr.Zero;
                        break;
                    }
                }
            }

            if (icon == IntPtr.Zero)
            {
                icon = GetClassLong(Window, GCLP_HICONSM);
            }

            if (icon == IntPtr.Zero)
            {
                icon = GetClassLong(Window, GCLP_HICON);
            }

            if (icon == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            catch (Exception)
            {
                // The program may have deleted it in the meantime
                return null;
            }
        }
    }
}
