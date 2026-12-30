using ManagedShell.AppBar;
using ManagedShell.Common.Logging;
using ManagedShell.Interop;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace RetroBar.Volume
{
    /// <summary>
    /// Changes the volume, in the look of the theme. It is there instead of the one of Windows, which can't have another look.
    /// </summary>
    public partial class VolumeWindow : Window
    {
        // The distance to the taskbar and the edges of the display
        private const double Gap = 6;
        private const double WheelChange = 2;

        private static VolumeWindow _instance;
        private static DateTime _closedAt;

        private readonly Taskbar _taskbar;
        // The middle of the icon, in pixels
        private readonly Point _iconPlace;
        // Other programs and the keyboard can change the volume too
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };

        // The one of the layout that is in use
        private readonly Slider _slider;
        private readonly double _gap;
        // Null to have the one of the version of Windows
        private readonly Style _deviceStyle;

        private AudioOutput _output;
        private bool _isShowingVolume;
        private bool _isClosing;

        private VolumeWindow(Taskbar taskbar, Point iconPlace, AudioOutput output)
        {
            _taskbar = taskbar;
            _iconPlace = iconPlace;

            InitializeComponent();
            ThemedControls.Attach(this);

            bool isUpright = IsUpright();
            _slider = isUpright ? sldUpright : sldVolume;
            _gap = isUpright ? 0 : Gap;

            // None has a title bar, because a click anywhere else closes this
            Template = (ControlTemplate)FindResource(isUpright ? "RaisedFrame" : GetControlStyle().StartsWith("Aero") ? "GlassFrame" : "FlatFrame");

            if (isUpright)
            {
                pnlSideways.Visibility = Visibility.Collapsed;
                pnlUpright.Visibility = Visibility.Visible;
                Width = double.NaN;
                SizeToContent = SizeToContent.WidthAndHeight;
            }

            // Themes with this are not a version of Windows, but have the plain controls of Windows 2000 in colors of their own
            if (TryFindResource("WindowFrameStyle") != null && GetControlStyle().StartsWith("Classic"))
            {
                _slider.Style = (Style)FindResource(isUpright ? "AccentUprightSlider" : "AccentSlider");
                _deviceStyle = (Style)FindResource("AccentRadioButton");
            }

            if (_taskbar.AppBarEdge == AppBarEdge.Top)
            {
                // The list opens down there
                pnlSideways.Children.Remove(pnlDevices);
                pnlSideways.Children.Add(pnlDevices);
            }

            ShowDevicesArrow();
            LoadOutput(output);
            _timer.Tick += Timer_Tick;
        }

        /// <summary>
        /// Gets whether to look like Windows XP and older versions, and not like Windows 10.
        /// Themes that have a Start menu of both follow the choice for that.
        /// </summary>
        private bool IsUpright()
        {
            if (GetControlStyle().StartsWith("Aero"))
            {
                return false;
            }

            StartMenuLayout layout = ThemeResources.GetFlag("StartMenuHasLayouts") ? Settings.Instance.StartMenuLayout : StartMenuLayout.Theme;
            return layout == StartMenuLayout.Theme ? !ThemeResources.GetFlag("StartMenuTenLayout") : layout == StartMenuLayout.WindowsXP;
        }

        private string GetControlStyle()
        {
            return TryFindResource("ControlStyle") as string ?? string.Empty;
        }

        /// <summary>
        /// Opens the window next to the volume icon, or closes it if it is open.
        /// </summary>
        /// <returns>Whether this was possible. Without a sound device it is not.</returns>
        public static bool Toggle(Taskbar taskbar, FrameworkElement icon)
        {
            if (_instance != null)
            {
                _instance.CloseOnce();
                return true;
            }

            if (DateTime.UtcNow - _closedAt < TimeSpan.FromMilliseconds(300))
            {
                // The same click has just closed it
                return true;
            }

            try
            {
                // This fails if there is none
                AudioOutput output = AudioOutput.GetDefault();
                VolumeWindow window = new VolumeWindow(taskbar, icon.PointToScreen(new Point(icon.ActualWidth / 2, icon.ActualHeight / 2)), output);
                _instance = window;
                window.Show();
                window.Activate();
                return true;
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"VolumeWindow: Unable to open: {e.Message}");
                VolumeWindow window = _instance;
                _instance = null;
                window?.CloseOnce();
                return false;
            }
        }

        private void CloseOnce()
        {
            // Closing also deactivates the window, which would close it again
            if (!_isClosing)
            {
                Close();
            }
        }

        #region Sound
        private void LoadOutput(AudioOutput output)
        {
            _output = output;
            Title = output.GetName();
            ShowVolume();
            LoadDevices();
        }

        private void ShowVolume()
        {
            double volume = _output.Volume;
            bool isMuted = _output.IsMuted;

            _isShowingVolume = true;
            _slider.Value = volume;
            _isShowingVolume = false;

            txtVolume.Text = volume.ToString();
            _slider.ToolTip = $"{Title}: {volume}";
            btnMute.IsChecked = isMuted;
            cbMute.IsChecked = isMuted;
            SpeakerWaves.Visibility = isMuted ? Visibility.Collapsed : Visibility.Visible;
            SpeakerCross.Visibility = isMuted ? Visibility.Visible : Visibility.Collapsed;
        }

        private void LoadDevices()
        {
            List<AudioOutput> outputs = AudioOutput.GetAll();
            pnlDevices.Children.Clear();
            btnDevices.Visibility = outputs.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

            foreach (AudioOutput output in outputs)
            {
                TextBlock name = new TextBlock { Text = output.GetName(), TextTrimming = TextTrimming.CharacterEllipsis };
                name.SetResourceReference(TextBlock.ForegroundProperty, SystemColors.ControlTextBrushKey);
                RadioButton button = new RadioButton { Content = name, IsChecked = output.Id == _output.Id, Margin = new Thickness(0, 3, 0, 3) };

                if (_deviceStyle != null)
                {
                    button.Style = _deviceStyle;
                }

                button.Click += (sender, e) => Try(() =>
                {
                    output.MakeDefault();
                    LoadOutput(AudioOutput.GetDefault());
                });
                pnlDevices.Children.Add(button);
            }
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            Try(() =>
            {
                AudioOutput current = AudioOutput.GetDefault();

                if (current.Id != _output.Id)
                {
                    LoadOutput(current);
                }
                else if (Mouse.LeftButton != MouseButtonState.Pressed)
                {
                    ShowVolume();
                }
            });
        }

        private void SetVolume(double volume)
        {
            Try(() =>
            {
                _output.Volume = volume;

                if (volume > 0 && _output.IsMuted)
                {
                    _output.IsMuted = false;
                }

                ShowVolume();
            });
        }

        /// <summary>
        /// Does something with the sound device. When that fails, such as because it was unplugged, there is nothing left to show.
        /// </summary>
        private void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"VolumeWindow: Closing because of an error: {e.Message}");
                CloseOnce();
            }
        }
        #endregion

        #region Place
        private void UpdatePlace()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;

            if (handle == IntPtr.Zero || !NativeMethods.GetWindowRect(_taskbar.Handle, out NativeMethods.Rect taskbar))
            {
                return;
            }

            // The window itself can still have its last size at this point, so it is not asked
            DpiScale scale = VisualTreeHelper.GetDpi(this);
            int gap = (int)Math.Round(_gap * scale.DpiScaleX);
            int width = (int)Math.Ceiling(ActualWidth * scale.DpiScaleX);
            int height = (int)Math.Ceiling(ActualHeight * scale.DpiScaleY);
            System.Drawing.Rectangle screen = _taskbar.Screen.Bounds;
            int left = (int)_iconPlace.X - (width / 2);
            int top = (int)_iconPlace.Y - (height / 2);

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
        #endregion

        #region Events
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            UpdatePlace();
            _slider.Focus();
            _timer.Start();
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdatePlace();
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            // On a display with another scale only the size in pixels changes
            Dispatcher.BeginInvoke(new Action(UpdatePlace));
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            CloseOnce();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _isClosing = true;
            _timer.Stop();
            _closedAt = DateTime.UtcNow;

            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                CloseOnce();
                e.Handled = true;
            }
        }

        private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            SetVolume(_slider.Value + (e.Delta > 0 ? WheelChange : -WheelChange));
            e.Handled = true;
        }

        private void Volume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isShowingVolume && _output != null)
            {
                SetVolume(e.NewValue);
            }
        }

        private void Volume_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            // To hear how loud it is, like Windows does
            System.Media.SystemSounds.Beep.Play();
        }

        private void Mute_OnClick(object sender, RoutedEventArgs e)
        {
            Try(() =>
            {
                _output.IsMuted = !_output.IsMuted;
                ShowVolume();
            });
        }

        private void Devices_OnClick(object sender, RoutedEventArgs e)
        {
            pnlDevices.Visibility = btnDevices.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            ShowDevicesArrow();
        }

        /// <summary>
        /// Points the arrow to where the list opens, or back when it is open.
        /// </summary>
        private void ShowDevicesArrow()
        {
            bool isDown = (btnDevices.IsChecked == true) != (_taskbar.AppBarEdge == AppBarEdge.Top);
            DevicesArrow.LayoutTransform = isDown ? new ScaleTransform(1, -1) : null;
        }
        #endregion
    }
}
