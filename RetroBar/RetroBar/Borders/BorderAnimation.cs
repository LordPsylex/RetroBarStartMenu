using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using static RetroBar.Borders.BorderNative;

namespace RetroBar.Borders
{
    /// <summary>
    /// What is needed to draw the border of a window without the window.
    /// </summary>
    internal sealed record BorderLook(string Text, ImageSource Icon, bool IsActive, List<(BorderButton Button, bool IsEnabled)> Buttons, BorderLayout Layout);

    /// <summary>
    /// A copy of a window and its border that flies from one place to another. The one of Windows doesn't know about our borders.
    /// </summary>
    internal sealed class BorderAnimation : IDisposable
    {
        private const int FlyMilliseconds = 200;
        private const int MaxWaitMilliseconds = 400;
        private const int MinWidthForButtons = 130;

        private readonly BorderPainter _painter;
        private readonly BorderLook _look;
        private readonly BorderStrip[] _strips = { new BorderStrip(), new BorderStrip(), new BorderStrip(), new BorderStrip() };
        private readonly WindowPicture _picture;
        private readonly DispatcherTimer _endTimer = new DispatcherTimer();
        private readonly Stopwatch _clock = new Stopwatch();
        private BorderLayout _from;
        private BorderLayout _to;
        private double _fromOpacity;
        private double _toOpacity;
        private BorderLayout _current;
        private double _opacity;
        private Action _arrived;
        private bool _isShown;
        private bool _isDisposed;

        public BorderAnimation(IntPtr window, BorderPainter painter, BorderLook look)
        {
            Window = window;
            _painter = painter;
            _look = look;
            _picture = new WindowPicture(window, look.Layout);
            _endTimer.Tick += (_, _) => End();
        }

        /// <summary>
        /// Call Dispose when this happens.
        /// </summary>
        public event Action<BorderAnimation> Ended;

        public IntPtr Window { get; }

        /// <summary>
        /// Where it is now.
        /// </summary>
        public BorderLayout Layout => _current;

        public bool IsFlying { get; private set; }

        /// <summary>
        /// Whether this is only there until the window itself has caught up.
        /// </summary>
        public bool IsWaiting { get; private set; }

        /// <summary>
        /// What the window has to become before this can go on.
        /// </summary>
        public bool? AwaitedMaximized { get; private set; }

        /// <param name="opacity">From 0 to 1.</param>
        public void Show(BorderLayout layout, double opacity)
        {
            _current = layout;
            _opacity = opacity;
            byte alpha = (byte)Math.Round(255 * Math.Clamp(opacity, 0, 1));
            int width = layout.OuterRight - layout.OuterLeft;
            int height = layout.TitleBottom - layout.Top + layout.TopSize;

            if (width <= 0 || height <= 0)
            {
                return;
            }

            SetPicture(0, _painter.PaintTitle(new BorderTitle
            {
                Width = width,
                Height = height,
                Scale = layout.Scale,
                Text = _look.Text,
                Icon = _look.Icon,
                IsActive = _look.IsActive,
                IsMaximized = layout.IsMaximized,
                Buttons = GetButtons(width, height),
                HoveredButton = -1,
                PressedButton = -1
            }), alpha);

            BorderPicture[] sides = _painter.PaintSides(layout, _look.IsActive);

            for (int i = 0; i < sides.Length; i++)
            {
                SetPicture(i + 1, sides[i], alpha);
            }

            _picture.Update(layout, alpha);

            if (!_isShown)
            {
                _isShown = true;
                Raise();
            }
        }

        /// <param name="arrived">Is always called, even if this ends before that.</param>
        public void Fly(BorderLayout to, double toOpacity, Action arrived)
        {
            _endTimer.Stop();
            IsWaiting = false;
            IsFlying = true;
            _from = _current;
            _fromOpacity = _opacity;
            _to = to;
            _toOpacity = toOpacity;
            _arrived = arrived;
            _clock.Restart();
            Step();
        }

        /// <summary>
        /// Changes where it is going to.
        /// </summary>
        public void Redirect(BorderLayout to)
        {
            _to = to;
        }

        /// <summary>
        /// Call when the window itself has another size, so that all of it is shown.
        /// </summary>
        public void SetSource(BorderLayout source)
        {
            _picture.Source = source;
        }

        /// <summary>
        /// Stays until the window has caught up, but not forever.
        /// </summary>
        public void Wait(bool? awaitedMaximized)
        {
            IsWaiting = true;
            AwaitedMaximized = awaitedMaximized;
            EndAfter(MaxWaitMilliseconds);
        }

        public void EndAfter(int milliseconds)
        {
            _endTimer.Stop();
            _endTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
            _endTimer.Start();
        }

        public void End()
        {
            if (!_isDisposed)
            {
                Ended?.Invoke(this);
            }
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _endTimer.Stop();
            _picture.Dispose();

            foreach (BorderStrip strip in _strips)
            {
                strip.Dispose();
            }

            Arrive();
        }

        private void Step()
        {
            if (_isDisposed || !IsFlying)
            {
                return;
            }

            double time = Math.Min(1, _clock.Elapsed.TotalMilliseconds / FlyMilliseconds);
            // Starts fast and slows down
            double progress = 1 - Math.Pow(1 - time, 3);
            // Only see-through near the taskbar button
            double opacity = _toOpacity < _fromOpacity
                ? _fromOpacity + ((_toOpacity - _fromOpacity) * Math.Max(0, (time - 0.4) / 0.6))
                : _fromOpacity + ((_toOpacity - _fromOpacity) * Math.Min(1, time / 0.4));

            Show(BorderLayout.Between(_from, _to, progress), opacity);
            // Until the display has shown it
            DwmFlush();

            if (time < 1)
            {
                // Lets everything else go first
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Step));
            }
            else
            {
                IsFlying = false;
                Arrive();
            }
        }

        private void Arrive()
        {
            Action arrived = _arrived;
            _arrived = null;
            arrived?.Invoke();
        }

        private List<(BorderButton Button, Rect Place, bool IsEnabled)> GetButtons(int width, int height)
        {
            List<(BorderButton Button, Rect Place, bool IsEnabled)> buttons = [];

            if (width < MinWidthForButtons * _current.Scale)
            {
                return buttons;
            }

            List<Rect> places = _painter.PlaceButtons(_look.Buttons.ConvertAll(button => button.Button), width, height, _current.Scale, _current.IsMaximized);

            for (int i = 0; i < places.Count; i++)
            {
                buttons.Add((_look.Buttons[i].Button, places[i], _look.Buttons[i].IsEnabled));
            }

            return buttons;
        }

        private void SetPicture(int strip, BorderPicture picture, byte alpha)
        {
            (int x, int y) = _current.GetPlace(strip);

            // Without a picture, there is no room for it
            _strips[strip].SetPicture(picture ?? new BorderPicture(new byte[4], 1, 1), x, y, alpha);
        }

        /// <summary>
        /// Shows everything above all windows.
        /// </summary>
        private void Raise()
        {
            const uint Flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW;
            SetWindowPos(_picture.Handle, HWND_TOPMOST, 0, 0, 0, 0, Flags);

            foreach (BorderStrip strip in _strips)
            {
                SetWindowPos(strip.Handle, HWND_TOPMOST, 0, 0, 0, 0, Flags);
            }
        }
    }
}
