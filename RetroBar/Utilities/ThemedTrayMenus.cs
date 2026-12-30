using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTray;
using System;
using System.IO;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace RetroBar.Utilities
{
    /// <summary>
    /// Shows right-click menus for the icons of Windows itself. Theirs do the same, but can't have the look of the theme.
    /// </summary>
    internal static class ThemedTrayMenus
    {
        private const string SoundTroubleshooter = "AudioPlaybackDiagnostic";
        private const string NetworkTroubleshooter = "NetworkDiagnosticsWeb";

        /// <summary>
        /// Whether there is a menu for this icon. For others, the program that owns the icon has to show it.
        /// </summary>
        public static bool IsAvailable(NotifyIcon icon)
        {
            return Settings.Instance.UseThemedTrayMenus && ThemeNotifyIcons.IsReplaceable(icon);
        }

        /// <summary>
        /// Opens the menu at the mouse. Only for icons that have one.
        /// </summary>
        public static void Show(NotifyIcon icon, Taskbar taskbar)
        {
            // The icon can be in the box for hidden icons, which closes when the menu is clicked. So the menu belongs to the taskbar.
            ContextMenu menu = new ContextMenu { PlacementTarget = taskbar, Placement = PlacementMode.MousePoint };
            BindingOperations.SetBinding(menu, TextOptions.TextRenderingModeProperty, new Binding(nameof(Settings.AllowFontSmoothingMenu))
            {
                Source = Settings.Instance,
                Converter = (IValueConverter)taskbar.FindResource("menuTextRenderingModeConverter")
            });

            if (ThemeNotifyIcons.IsVolume(icon))
            {
                Add(menu, "tray_sound_settings", () => ShellHelper.StartProcess("ms-settings:sound"));
                Add(menu, "tray_volume_mixer", () => ShellHelper.StartProcess("sndvol.exe"));
                menu.Items.Add(new Separator());
                // The last tab, with the sounds of Windows
                Add(menu, "tray_sounds", () => ShellHelper.StartProcess("rundll32.exe", "shell32.dll,Control_RunDLL mmsys.cpl,,2"));
                Add(menu, "tray_troubleshoot_sound", () => Troubleshoot(SoundTroubleshooter));
            }
            else if (ThemeNotifyIcons.IsNetwork(icon))
            {
                Add(menu, "tray_troubleshoot", () => Troubleshoot(NetworkTroubleshooter));
                Add(menu, "tray_network_settings", () => ShellHelper.StartProcess("ms-settings:network"));
            }
            else
            {
                Add(menu, "tray_security_dashboard", () => ShellHelper.StartProcess("windowsdefender://"));
                Add(menu, "tray_security_scan", () => ShellHelper.StartProcess("windowsdefender://quickscan/"));
                Add(menu, "tray_security_updates", () => ShellHelper.StartProcess("windowsdefender://update/"));
                Add(menu, "tray_security_notifications", () => ShellHelper.StartProcess("windowsdefender://settings/"));
            }

            // Keeps the taskbar from hiding
            taskbar.AddOpenMenu();
            menu.Closed += (sender, e) => taskbar.RemoveOpenMenu();
            menu.IsOpen = true;
        }

        private static void Add(ContextMenu menu, string text, Action action)
        {
            MenuItem item = new MenuItem();
            item.SetResourceReference(HeaderedItemsControl.HeaderProperty, text);
            item.Click += (sender, e) => action();
            menu.Items.Add(item);
        }

        private static void Troubleshoot(string id)
        {
            // Newer versions of Windows 11 don't have this program anymore
            string program = Path.Combine(Environment.SystemDirectory, "msdt.exe");

            if (File.Exists(program))
            {
                ShellHelper.StartProcess(program, $"/id {id}");
            }
            else
            {
                ShellHelper.StartProcess("ms-settings:troubleshoot");
            }
        }
    }
}
