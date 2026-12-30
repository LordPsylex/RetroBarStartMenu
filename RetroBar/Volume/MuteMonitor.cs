using ManagedShell.Common.Logging;
using System;
using System.Windows.Threading;

namespace RetroBar.Volume
{
    /// <summary>
    /// Watches whether the sound is muted. Only runs while something is listening, and only for use by the main thread.
    /// </summary>
    internal static class MuteMonitor
    {
        private const int ErrorNotFound = unchecked((int)0x80070490);
        // After there was no device. A new one also makes Windows update its icon, so this is only to be sure.
        private const int RetryInterval = 10000;

        private static readonly DispatcherTimer Timer = CreateTimer();

        private static EventHandler _muteChanged;
        // Kept to not look for the device each time
        private static AudioOutput _output;
        private static long _retryTime;

        public static bool IsMuted { get; private set; }

        public static event EventHandler MuteChanged
        {
            add
            {
                _muteChanged += value;

                if (!Timer.IsEnabled)
                {
                    Timer.Start();
                    Refresh();
                }
            }
            remove
            {
                _muteChanged -= value;

                if (_muteChanged == null)
                {
                    Timer.Stop();
                    _output = null;
                }
            }
        }

        /// <summary>
        /// Call when Windows updates its volume icon, because that can be for another device.
        /// </summary>
        public static void Refresh()
        {
            _output = null;
            _retryTime = 0;
            Check();
        }

        private static DispatcherTimer CreateTimer()
        {
            // Windows can update its icon before the new state can be read, and doesn't always do it again after
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (sender, e) => Check();
            return timer;
        }

        private static void Check()
        {
            if (_output == null && Environment.TickCount64 < _retryTime)
            {
                return;
            }

            bool isMuted;

            try
            {
                _output ??= AudioOutput.GetDefault();
                isMuted = _output.IsMuted;
            }
            catch (Exception e)
            {
                _output = null;

                if (e.HResult != ErrorNotFound)
                {
                    // Such as when the device is just being changed. This is asked again soon.
                    ShellLogger.Debug($"MuteMonitor: Unable to get mute state: {e.Message}");
                    return;
                }

                // There is no audio device
                _retryTime = Environment.TickCount64 + RetryInterval;
                isMuted = true;
            }

            if (isMuted != IsMuted)
            {
                IsMuted = isMuted;
                _muteChanged?.Invoke(null, EventArgs.Empty);
            }
        }
    }
}
