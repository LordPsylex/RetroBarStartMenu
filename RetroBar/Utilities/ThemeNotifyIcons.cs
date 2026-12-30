using ManagedShell.Common.Logging;
using ManagedShell.WindowsTray;
using RetroBar.Volume;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RetroBar.Utilities
{
    /// <summary>
    /// Lets themes replace the volume, network and Windows Security icons in the notification area.
    /// </summary>
    internal static class ThemeNotifyIcons
    {
        private const string SecurityIconProcess = "SecurityHealthSystray.exe";
        private const int WSC_SECURITY_PROVIDER_ALL = 0xF;
        private const int WSC_SECURITY_PROVIDER_HEALTH_GOOD = 0;
        private const int WSC_SECURITY_PROVIDER_HEALTH_POOR = 2;
        private const int E_NOTFOUND = unchecked((int)0x80070490);

        private static readonly Guid NetworkGuid = new Guid(NotificationArea.NETWORK_GUID);
        private static readonly Guid VolumeGuid = new Guid(NotificationArea.VOLUME_GUID);

        private enum SecurityState
        {
            Good,
            Problem,
            Error
        }

        [DllImport("wscapi.dll")]
        private static extern int WscGetSecurityProviderHealth(int providers, out int health);

        /// <summary>
        /// Whether this is one of the icons that themes can replace.
        /// </summary>
        public static bool IsReplaceable(NotifyIcon icon)
        {
            return IsVolume(icon) || IsNetwork(icon) || IsSecurity(icon);
        }

        /// <summary>
        /// Gets the image the theme has for the current state of the icon, or null to use the icon from Windows.
        /// </summary>
        public static ImageSource GetImage(NotifyIcon icon, bool useLarge)
        {
            string size = useLarge ? "Large" : "Small";

            if (UsesMuteState(icon))
            {
                return FindImage((IsMuted() ? "VolumeMutedIconImage" : "VolumeIconImage") + size);
            }

            if (UsesNetworkActivity(icon))
            {
                return FindImage($"Network{NetworkActivityMonitor.Current}IconImage{size}");
            }

            if (IsSecurity(icon) && HasImage("SecurityGoodIconImage" + size))
            {
                return FindImage($"Security{GetSecurityState(icon)}IconImage{size}");
            }

            return null;
        }

        /// <summary>
        /// Whether this is the volume icon, and the theme has images for it.
        /// </summary>
        public static bool UsesMuteState(NotifyIcon icon)
        {
            return IsVolume(icon) && HasImage("VolumeIconImageSmall");
        }

        /// <summary>
        /// Whether this is the network icon, and the theme has images for it.
        /// </summary>
        public static bool UsesNetworkActivity(NotifyIcon icon)
        {
            return IsNetwork(icon) && HasImage("NetworkIdleIconImageSmall");
        }

        private static bool IsNetwork(NotifyIcon icon)
        {
            return icon?.GUID == NetworkGuid;
        }

        public static bool IsVolume(NotifyIcon icon)
        {
            return icon?.GUID == VolumeGuid;
        }

        private static bool IsSecurity(NotifyIcon icon)
        {
            return icon?.Path?.EndsWith(SecurityIconProcess, StringComparison.OrdinalIgnoreCase) == true;
        }

        private static bool HasImage(string key)
        {
            return FindImage(key) != null;
        }

        private static ImageSource FindImage(string key)
        {
            return Application.Current.TryFindResource(key) as ImageSource;
        }

        private static bool IsMuted()
        {
            try
            {
                return AudioOutput.GetDefault().IsMuted;
            }
            catch (Exception e)
            {
                if (e.HResult == E_NOTFOUND)
                {
                    // There is no audio device
                    return true;
                }

                // Such as when the device is just being changed. This is asked again soon.
                ShellLogger.Debug($"ThemeNotifyIcons: Unable to get mute state: {e.Message}");
                return false;
            }
        }

        #region Windows Security
        private static SecurityState GetSecurityState(NotifyIcon icon)
        {
            try
            {
                // Windows Security does not share the exact state it shows, but its icon has a green, yellow or red badge.
                return GetStateFromBadge(icon.Icon as BitmapSource) ?? GetStateFromSecurityCenter();
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"ThemeNotifyIcons: Unable to get security state: {e.Message}");
                return SecurityState.Error;
            }
        }

        private static SecurityState? GetStateFromBadge(BitmapSource icon)
        {
            if (icon == null)
            {
                return null;
            }

            byte[] pixels = BitmapPixels.Get(icon);

            int visible = 0;
            int green = 0;
            int yellow = 0;
            int red = 0;

            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] < 128)
                {
                    continue;
                }

                visible++;

                System.Drawing.Color color = System.Drawing.Color.FromArgb(pixels[i + 2], pixels[i + 1], pixels[i]);
                int max = Math.Max(color.R, Math.Max(color.G, color.B));
                int min = Math.Min(color.R, Math.Min(color.G, color.B));

                if (max < 80 || (max - min) * 100 < max * 45)
                {
                    // Gray, white or black
                    continue;
                }

                float hue = color.GetHue();

                if (hue < 25 || hue >= 335)
                {
                    red++;
                }
                else if (hue < 75)
                {
                    yellow++;
                }
                else if (hue < 170)
                {
                    green++;
                }
            }

            int most = Math.Max(green, Math.Max(yellow, red));

            if (most == 0 || most * 50 < visible)
            {
                return null;
            }

            if (most == red)
            {
                return SecurityState.Problem;
            }

            return most == yellow ? SecurityState.Error : SecurityState.Good;
        }

        private static SecurityState GetStateFromSecurityCenter()
        {
            if (WscGetSecurityProviderHealth(WSC_SECURITY_PROVIDER_ALL, out int health) != 0)
            {
                return SecurityState.Error;
            }

            return health switch
            {
                WSC_SECURITY_PROVIDER_HEALTH_GOOD => SecurityState.Good,
                WSC_SECURITY_PROVIDER_HEALTH_POOR => SecurityState.Problem,
                _ => SecurityState.Error
            };
        }
        #endregion
    }
}
