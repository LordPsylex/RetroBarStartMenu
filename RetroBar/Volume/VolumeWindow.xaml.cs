using ManagedShell.AppBar;
using ManagedShell.Common.Logging;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace RetroBar.Volume
{
    /// <summary>
    /// Changes the volume, in the look of the theme. It is there instead of the one of Windows, which can't have another look.
    /// </summary>
    public partial class VolumeWindow : TaskbarPopup
    {
        private const double WheelChange = 2;

        // Other programs and the keyboard can change the volume too
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };

        // The one of the layout that is in use
        private readonly Slider _slider;
        // Null to have the one of the version of Windows
        private readonly Style _deviceStyle;

        private AudioOutput _output;
        private bool _isShowingVolume;
        // What the text and pictures are for. The volume is -1 when they have to be set again.
        private double _shownVolume = -1;
        private bool _isShownMuted;

        private VolumeWindow(Taskbar taskbar, FrameworkElement icon, AudioOutput output) : base(taskbar, icon)
        {
            InitializeComponent();
            ApplyTheme();

            bool isUpright = IsUpright();
            _slider = isUpright ? sldUpright : sldVolume;
            Gap = isUpright ? 0 : 6;
            SetFrame(isUpright ? "PopupRaisedFrame" : IsAero ? "PopupGlassFrame" : "PopupFlatFrame");

            if (isUpright)
            {
                pnlSideways.Visibility = Visibility.Collapsed;
                pnlUpright.Visibility = Visibility.Visible;
                Width = double.NaN;
                SizeToContent = SizeToContent.WidthAndHeight;
            }

            if (HasOwnColors)
            {
                _slider.Style = (Style)FindResource(isUpright ? "AccentUprightSlider" : "AccentSlider");
                _deviceStyle = (Style)FindResource("AccentRadioButton");
            }

            if (TaskbarEdge == AppBarEdge.Top)
            {
                // The list opens down there
                pnlSideways.Children.Remove(pnlDevices);
                pnlSideways.Children.Add(pnlDevices);
            }

            ShowDevicesArrow();
            Try(() => LoadOutput(output));
            _timer.Tick += Timer_Tick;
        }

        /// <summary>
        /// Gets whether to look like Windows XP and older versions, and not like Windows 10.
        /// Themes that have a Start menu of both follow the choice for that.
        /// </summary>
        private bool IsUpright()
        {
            if (IsAero)
            {
                return false;
            }

            StartMenuLayout layout = ThemeResources.GetFlag("StartMenuHasLayouts") ? Settings.Instance.StartMenuLayout : StartMenuLayout.Theme;
            return layout == StartMenuLayout.Theme ? !ThemeResources.GetFlag("StartMenuTenLayout") : layout == StartMenuLayout.WindowsXP;
        }

        /// <summary>
        /// Opens the window next to the volume icon, or closes it if it is open.
        /// </summary>
        /// <returns>Whether this was possible. Without a sound device it is not.</returns>
        public static bool Toggle(Taskbar taskbar, FrameworkElement icon)
        {
            if (CloseIfOpen(typeof(VolumeWindow)))
            {
                return true;
            }

            try
            {
                // This fails if there is none
                AudioOutput output = AudioOutput.GetDefault();
                new VolumeWindow(taskbar, icon, output).Open();
                return true;
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"VolumeWindow: Unable to open: {e.Message}");
                return false;
            }
        }

        #region Sound
        private void LoadOutput(AudioOutput output)
        {
            _output = output;
            Title = output.GetName();
            _shownVolume = -1;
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

            if (volume == _shownVolume && isMuted == _isShownMuted)
            {
                return;
            }

            _shownVolume = volume;
            _isShownMuted = isMuted;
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

        #region Events
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _slider.Focus();
            _timer.Start();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            _timer.Stop();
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
            bool isDown = (btnDevices.IsChecked == true) != (TaskbarEdge == AppBarEdge.Top);
            DevicesArrow.LayoutTransform = isDown ? new ScaleTransform(1, -1) : null;
        }
        #endregion
    }
}
