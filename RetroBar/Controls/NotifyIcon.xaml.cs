using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;
using ManagedShell.WindowsTray;
using RetroBar.Extensions;
using RetroBar.Utilities;
using RetroBar.Volume;

namespace RetroBar.Controls
{
    /// <summary>
    /// Interaction logic for NotifyIcon.xaml
    /// </summary>
    public partial class NotifyIcon : UserControl
    {
        private bool isLoaded;
        private bool isUsingThemeIcon;
        private bool wasOnLight;
        private bool isWatchingNetwork;
        private bool isWatchingMute;
        private Taskbar subscribedHost;
        private ManagedShell.WindowsTray.NotifyIcon TrayIcon;

        public static DependencyProperty HostProperty = DependencyProperty.Register(nameof(Host), typeof(Taskbar), typeof(NotifyIcon));

        public Taskbar Host
        {
            get { return (Taskbar)GetValue(HostProperty); }
            set { SetValue(HostProperty, value); }
        }

        /// <summary>
        /// Whether this is in the box for hidden icons, instead of on the taskbar.
        /// </summary>
        public bool IsInFlyout { get; set; }

        public NotifyIcon()
        {
            InitializeComponent();
        }

        #region Icons from theme
        /// <summary>
        /// Shows the theme's own version of this icon, if it has one. Otherwise, shows the icon from Windows.
        /// </summary>
        private void UpdateThemeIcon()
        {
            if (!isLoaded)
            {
                return;
            }

            if (!ThemeNotifyIcons.IsReplaceable(TrayIcon))
            {
                if (IsOnLight || wasOnLight)
                {
                    // Programs can change their icon to one in another color
                    applyEffects();
                }

                return;
            }

            ImageSource themeIcon = ThemeNotifyIcons.GetImage(TrayIcon, Host?.IsScaled == true);

            if (themeIcon != null)
            {
                NotifyIconImage.Source = themeIcon;
                // Theme icons are already in the right colors
                NotifyIconImage.Effect = null;
                isUsingThemeIcon = true;

                if (IsOnLight)
                {
                    applyEffects();
                }
            }
            else if (isUsingThemeIcon)
            {
                NotifyIconImage.SetBinding(Image.SourceProperty, new Binding("Icon") { Mode = BindingMode.OneWay });
                isUsingThemeIcon = false;
                applyEffects();
            }
            else if (IsOnLight || wasOnLight)
            {
                applyEffects();
            }
        }

        private void TrayIcon_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            // Windows updates the icon or tooltip whenever the volume, audio device or security state changes
            if (e.PropertyName == nameof(TrayIcon.Icon) || e.PropertyName == nameof(TrayIcon.Title))
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (isWatchingMute)
                    {
                        MuteMonitor.Refresh();
                    }

                    UpdateThemeIcon();
                }));
            }
        }

        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.Theme))
            {
                WatchNetwork(ThemeNotifyIcons.UsesNetworkActivity(TrayIcon));
                WatchMute(ThemeNotifyIcons.UsesMuteState(TrayIcon));
                UpdateThemeIcon();
            }
        }

        private void NetworkActivityMonitor_ActivityChanged(object sender, EventArgs e)
        {
            // This is called from a background thread
            Dispatcher.BeginInvoke(new Action(UpdateThemeIcon));
        }

        private void MuteMonitor_MuteChanged(object sender, EventArgs e)
        {
            UpdateThemeIcon();
        }

        private void WatchMute(bool watch)
        {
            if (watch == isWatchingMute)
            {
                return;
            }

            isWatchingMute = watch;

            if (watch)
            {
                MuteMonitor.MuteChanged += MuteMonitor_MuteChanged;
            }
            else
            {
                MuteMonitor.MuteChanged -= MuteMonitor_MuteChanged;
            }
        }

        private void WatchNetwork(bool watch)
        {
            if (watch == isWatchingNetwork)
            {
                return;
            }

            isWatchingNetwork = watch;

            if (watch)
            {
                NetworkActivityMonitor.ActivityChanged += NetworkActivityMonitor_ActivityChanged;
            }
            else
            {
                NetworkActivityMonitor.ActivityChanged -= NetworkActivityMonitor_ActivityChanged;
            }
        }

        private void Host_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Taskbar.IsScaled))
            {
                UpdateThemeIcon();
            }
        }

        private void SubscribeThemeIcon()
        {
            if (!ThemeNotifyIcons.IsReplaceable(TrayIcon))
            {
                return;
            }

            TrayIcon.PropertyChanged += TrayIcon_PropertyChanged;
            Settings.Instance.PropertyChanged += Settings_PropertyChanged;
            subscribedHost = Host;
            if (subscribedHost != null)
            {
                subscribedHost.PropertyChanged += Host_PropertyChanged;
            }

            WatchNetwork(ThemeNotifyIcons.UsesNetworkActivity(TrayIcon));
            WatchMute(ThemeNotifyIcons.UsesMuteState(TrayIcon));
            UpdateThemeIcon();
        }

        private void UnsubscribeThemeIcon()
        {
            WatchNetwork(false);
            WatchMute(false);

            if (TrayIcon != null)
            {
                TrayIcon.PropertyChanged -= TrayIcon_PropertyChanged;
            }
            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
            if (subscribedHost != null)
            {
                subscribedHost.PropertyChanged -= Host_PropertyChanged;
                subscribedHost = null;
            }
        }
        #endregion

        /// <summary>
        /// Whether this is on something so light that white icons would not be visible.
        /// </summary>
        private bool IsOnLight => ThemeResources.GetFlag(IsInFlyout ? "TrayFlyoutIsLight" : "TrayIsLight");

        private void applyEffects()
        {
            if (!IsOnLight && wasOnLight)
            {
                // Another theme has the icon as it is, unless the user chose otherwise below
                NotifyIconImage.Effect = null;
            }

            wasOnLight = IsOnLight;

            if (wasOnLight)
            {
                // Here, only the icon itself decides
                bool isWhite = IsWhite(NotifyIconImage.Source as BitmapSource);

                if (isWhite != (NotifyIconImage.Effect != null))
                {
                    NotifyIconImage.Effect = isWhite ? new InvertEffect() : null;
                }

                return;
            }

            if (TrayIcon == null || Settings.Instance.InvertIconsMode == InvertIconsOption.Never)
            {
                return;
            }

            if (!TrayIcon.CanInvert())
            {
                return;
            }

            bool invertByTheme = ThemeResources.GetFlag("InvertSystemNotifyIcons");
            bool performInvert = invertByTheme || Settings.Instance.InvertIconsMode == InvertIconsOption.Always;

            if (NotifyIconImage.Effect == null != performInvert)
            {
                return;
            }

            if (performInvert)
            {
                NotifyIconImage.Effect = new InvertEffect();
            }
            else
            {
                NotifyIconImage.Effect = null;
            }
        }

        /// <summary>
        /// Gets whether an icon is almost completely white or light gray, like the ones that Windows 10 has for its dark taskbar.
        /// </summary>
        private static bool IsWhite(BitmapSource image)
        {
            if (image == null || image.PixelWidth == 0 || image.PixelHeight == 0)
            {
                return false;
            }

            BitmapSource bitmap = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int stride = bitmap.PixelWidth * 4;
            byte[] pixels = new byte[stride * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, stride, 0);

            int visible = 0;
            int white = 0;

            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] < 96)
                {
                    continue;
                }

                int darkest = Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
                int lightest = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
                visible++;

                if (darkest > 176 && lightest - darkest < 28)
                {
                    white++;
                }
            }

            return visible > 0 && white >= visible * 0.9;
        }

        private void NotifyIcon_OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!isLoaded)
            {
                TrayIcon = DataContext as ManagedShell.WindowsTray.NotifyIcon;

                if (TrayIcon == null)
                {
                    return;
                }

                applyEffects();

                TrayIcon.NotificationBalloonShown += TrayIcon_NotificationBalloonShown;

                // If a notification was received before we started listening, it will be here. Show the first one that is not expired.
                NotificationBalloon firstUnexpiredNotification = TrayIcon.MissedNotifications.FirstOrDefault(balloon => balloon.Received.AddMilliseconds(balloon.Timeout) > DateTime.Now);

                if (firstUnexpiredNotification != null && Host != null && ShowsBalloons)
                {
                    BalloonControl.Show(firstUnexpiredNotification, NotifyIconBorder);
                    TrayIcon.MissedNotifications.Remove(firstUnexpiredNotification);
                }

                isLoaded = true;
                SubscribeThemeIcon();
            }
        }

        private void NotifyIcon_OnUnloaded(object sender, RoutedEventArgs e)
        {
            UnsubscribeThemeIcon();

            if (TrayIcon != null)
            {
                TrayIcon.NotificationBalloonShown -= TrayIcon_NotificationBalloonShown;
            }
            isLoaded = false;
        }

        private bool ShowsBalloons => Host.Screen.Primary && Settings.Instance.GetDisplay(Host.Screen)?.ShowNotifyIcons != false;

        private void TrayIcon_NotificationBalloonShown(object sender, NotificationBalloonEventArgs e)
        {
            if (Host == null || !ShowsBalloons)
            {
                return;
            }

            if (TrayIcon == null || TrayIcon.GetBehavior() == NotifyIconBehavior.AlwaysHide || TrayIcon.GetBehavior() == NotifyIconBehavior.Remove)
            {
                return;
            }

            if (NotifyIconBorder.DataContext != e.Balloon.NotifyIcon)
            {
                return;
            }

            BalloonControl.Show(e.Balloon, NotifyIconBorder);
            e.Handled = true;
        }

        private void NotifyIcon_OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            Host?.SetTrayHost();
            if (e.ChangedButton != MouseButton.Left && !HasThemedMenu(e))
            {
                TrayIcon?.IconMouseDown(e.ChangedButton, MouseHelper.GetCursorPositionParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
            }
        }

        private bool HasThemedMenu(MouseButtonEventArgs e)
        {
            return e.ChangedButton == MouseButton.Right && Host != null && ThemedTrayMenus.IsAvailable(TrayIcon);
        }

        private void NotifyIcon_OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;

            if (HasThemedMenu(e))
            {
                ThemedTrayMenus.Show(TrayIcon, Host);
                return;
            }

            if (e.ChangedButton == MouseButton.Left && Settings.Instance.UseThemedVolume && ThemeNotifyIcons.IsVolume(TrayIcon) && Host != null && VolumeWindow.Toggle(Host, NotifyIconBorder))
            {
                return;
            }

            if (e.ChangedButton == MouseButton.Left)
            {
                TrayIcon?.IconMouseDown(e.ChangedButton, MouseHelper.GetCursorPositionParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
            }
            TrayIcon?.IconMouseUp(e.ChangedButton, MouseHelper.GetCursorPositionParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
        }

        private void NotifyIcon_OnMouseEnter(object sender, MouseEventArgs e)
        {
            e.Handled = true;

            if (TrayIcon != null)
            {
                // update icon position for Shell_NotifyIconGetRect
                Decorator sendingDecorator = sender as Decorator;
                Point location = sendingDecorator.PointToScreen(new Point(0, 0));
                double dpiScale = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;

                TrayIcon.Placement = new NativeMethods.Rect { Top = (int)location.Y, Left = (int)location.X, Bottom = (int)(sendingDecorator.ActualHeight * dpiScale), Right = (int)(sendingDecorator.ActualWidth * dpiScale) };
                TrayIcon.IconMouseEnter(MouseHelper.GetCursorPositionParam());
            }
        }

        private void NotifyIcon_OnMouseLeave(object sender, MouseEventArgs e)
        {
            e.Handled = true;
            TrayIcon?.IconMouseLeave(MouseHelper.GetCursorPositionParam());
        }

        private void NotifyIcon_OnMouseMove(object sender, MouseEventArgs e)
        {
            e.Handled = true;
            TrayIcon?.IconMouseMove(MouseHelper.GetCursorPositionParam());
        }

        private bool HandleNotificationIconMouseWheel(bool upOrDown)
        {
            switch (TrayIcon?.GUID.ToString())
            {
                case NotificationArea.VOLUME_GUID:
                    VolumeChanger.ChangeVolume(WindowHelper.FindWindowsTray(IntPtr.Zero), upOrDown);
                    return true;
                default:
                    return false;
            }
        }

        private void NotifyIcon_OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            HandleNotificationIconMouseWheel(e.Delta > 0);
            e.Handled = true;
        }
    }
}
