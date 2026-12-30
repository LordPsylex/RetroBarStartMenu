using ManagedShell.Common.Logging;
using RetroBar.Controls;
using RetroBar.Utilities;
using System;
using System.ComponentModel;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace RetroBar.Borders
{
    /// <summary>
    /// Shows the title bars and borders of the theme on the windows of all programs, while the user has this turned on.
    /// They are windows of our own on top of the real ones. Nothing in other programs is changed, so they are gone when RetroBar is.
    /// Use from the UI thread only.
    /// </summary>
    internal static class WindowBorderService
    {
        private static BorderThread _thread;

        public static void Initialize()
        {
            Settings.Instance.PropertyChanged += Settings_PropertyChanged;
            Update();
        }

        /// <summary>
        /// Call after the theme of the taskbar has been loaded.
        /// </summary>
        public static void UpdateTheme()
        {
            _thread?.SetTheme(LoadTheme());
        }

        /// <summary>
        /// Loads the theme that the user has chosen for title bars. If that is not possible, it is the one of the taskbar.
        /// </summary>
        public static BorderTheme LoadTheme()
        {
            string name = Settings.Instance.WindowBordersTheme;
            bool isSeparate = !string.IsNullOrEmpty(name) && name != Settings.Instance.Theme;
            return BorderTheme.Create(isSeparate ? DictionaryManager.LoadSeparateTheme(name) : null);
        }

        public static void Stop()
        {
            _thread?.Stop();
            _thread = null;
        }

        /// <summary>
        /// Brings back a window from the taskbar, with an animation if it is minimized and has a border.
        /// </summary>
        /// <param name="restore">Does it without one. Is called on the UI thread.</param>
        public static void Restore(IntPtr window, Action restore)
        {
            if (_thread?.Restore(window, restore) != true)
            {
                restore();
            }
        }

        /// <summary>
        /// Gets where the taskbar button of a window is. Call from the thread of the borders.
        /// </summary>
        public static BorderNative.RECT? FindButton(IntPtr window)
        {
            try
            {
                return Application.Current?.Dispatcher.Invoke(() => TaskButton.FindPlace(window), DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromMilliseconds(50));
            }
            catch (Exception e) when (e is TimeoutException or OperationCanceledException)
            {
                // The taskbar is busy, and this can do without
                return null;
            }
        }

        private static void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.ShowWindowBorders))
            {
                Update();
            }
            else if (e.PropertyName == nameof(Settings.WindowBordersTheme))
            {
                UpdateTheme();
            }
        }

        private static void Update()
        {
            if (!Settings.Instance.ShowWindowBorders)
            {
                Stop();
            }
            else if (_thread == null)
            {
                _thread = new BorderThread(LoadTheme());
            }
        }

        /// <summary>
        /// The borders have a thread of their own, so that they keep up with windows that are being moved, and never slow down the taskbar.
        /// </summary>
        private sealed class BorderThread
        {
            private readonly Dispatcher _dispatcher;
            // Only used on that thread
            private WindowBorderTracker _tracker;

            public BorderThread(BorderTheme theme)
            {
                Dispatcher dispatcher = null;
                using ManualResetEventSlim isReady = new ManualResetEventSlim();

                Thread thread = new Thread(() =>
                {
                    dispatcher = Dispatcher.CurrentDispatcher;
                    isReady.Set();
                    Run(theme);
                })
                {
                    IsBackground = true,
                    Name = "Window borders",
                    Priority = ThreadPriority.AboveNormal
                };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                isReady.Wait();
                _dispatcher = dispatcher;
            }

            public void SetTheme(BorderTheme theme)
            {
                _dispatcher.BeginInvoke(new Action(() => _tracker?.SetTheme(theme)));
            }

            /// <returns>Whether it will happen.</returns>
            public bool Restore(IntPtr window, Action restore)
            {
                if (_dispatcher.HasShutdownStarted || !BorderNative.IsIconic(window))
                {
                    return false;
                }

                Dispatcher caller = Dispatcher.CurrentDispatcher;
                _dispatcher.BeginInvoke(new Action(() => _tracker.Restore(window, () => caller.BeginInvoke(restore))));
                return true;
            }

            public void Stop()
            {
                // Run cleans up after this
                _dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
            }

            private void Run(BorderTheme theme)
            {
                try
                {
                    using (_tracker = new WindowBorderTracker(theme))
                    {
                        _tracker.Failed += Fail;
                        _tracker.Start();
                        Dispatcher.Run();
                    }
                }
                catch (Exception e)
                {
                    Fail(e);
                }
            }

            /// <summary>
            /// Goes back to the normal borders of Windows.
            /// </summary>
            private void Fail(Exception e)
            {
                ShellLogger.Error($"WindowBorderService: Stopping because of an error: {e}");
                Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
            }
        }
    }
}
