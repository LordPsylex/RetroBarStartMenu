using ManagedShell.WindowsTray;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace RetroBar.Extensions
{
    public static class NotifyIconExtensions
    {
        public static string GetInvertIdentifier(this NotifyIcon icon)
        {
            if (icon.GUID != default) return icon.GUID.ToString();
            else return icon.Path + ":" + icon.UID.ToString();
        }

        public static NotifyIconBehavior GetBehavior(this NotifyIcon icon)
        {
            List<NotifyIconBehaviorSetting> settings = Settings.Instance.NotifyIconBehaviors;
            int index = icon.FindSetting(settings);

            if (index >= 0)
            {
                return settings[index].Behavior;
            }

            return NotifyIconBehavior.HideWhenInactive;
        }

        // A folder with a version in its name, such as "1.2.3" or "app-1.0.9"
        private static readonly Regex VersionFolder = new Regex(@"\\(?:app-|v)?\d+(?:\.\d+)+[^\\]*(?=\\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Finds the saved setting for an icon. Identifiers of most icons have the tooltip in them, which can change at any time,
        /// and the location of the program, which some programs change with each update.
        /// </summary>
        private static int FindSetting(this NotifyIcon icon, List<NotifyIconBehaviorSetting> settings)
        {
            string identifier = icon.Identifier;
            int index = settings.FindIndex(setting => setting.Identifier == identifier);

            if (index < 0)
            {
                index = settings.FindIndex(setting => setting.Identifier != null && icon.IsEqualByIdentifier(setting.Identifier));
            }

            if (index < 0 && icon.GUID == default && icon.Path != null && VersionFolder.IsMatch(icon.Path))
            {
                string location = VersionFolder.Replace(icon.Path, "") + ":" + icon.UID + ":";
                index = settings.FindIndex(setting => setting.Identifier != null &&
                    (VersionFolder.Replace(setting.Identifier, "") + ":").StartsWith(location, StringComparison.OrdinalIgnoreCase));
            }

            return index;
        }

        public static void SetBehavior(this NotifyIcon icon, NotifyIconBehavior behavior)
        {
            var settings = new List<NotifyIconBehaviorSetting>(Settings.Instance.NotifyIconBehaviors);

            // There can be several for one icon, from when its tooltip was different
            for (int index = icon.FindSetting(settings); index >= 0; index = icon.FindSetting(settings))
            {
                settings.RemoveAt(index);
            }

            if (behavior != NotifyIconBehavior.HideWhenInactive)
            {
                // Only save what differs from the default
                settings.Add(new NotifyIconBehaviorSetting
                {
                    Identifier = icon.Identifier,
                    Behavior = behavior
                });
            }

            Settings.Instance.NotifyIconBehaviors = settings;

            if (icon.IsPinned != (behavior == NotifyIconBehavior.AlwaysShow))
            {
                // Update pinned values in ManagedShell
                if (behavior == NotifyIconBehavior.AlwaysShow)
                {
                    icon.Pin();
                }
                else
                {
                    icon.Unpin();
                }
            }
            else
            {
                // Trigger a refresh of the collections
                icon.OnPropertyChanged("IsPinned");
            }
        }

        public static bool CanInvert(this NotifyIcon icon) {
            return Settings.Instance.InvertNotifyIcons.Contains(icon.GetInvertIdentifier());
        }

        public static void SetCanInvert(this NotifyIcon icon, bool canInvert)
        {
            var identifier = icon.GetInvertIdentifier();
            var settings = new List<string>(Settings.Instance.InvertNotifyIcons);
            var changed = false;

            if (!canInvert)
            {
                changed = settings.Remove(identifier);
            }
            else if (!settings.Contains(identifier))
            {
                settings.Add(identifier);
                changed = true;
            }

            if (changed)
            {
                Settings.Instance.InvertNotifyIcons = settings;
            }
        }
    }
}
