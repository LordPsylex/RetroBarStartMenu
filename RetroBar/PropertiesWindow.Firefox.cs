using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using RetroBar.Firefox;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace RetroBar
{
    // The Firefox tab
    public partial class PropertiesWindow
    {
        private FirefoxProfile SelectedFirefoxProfile => cboFirefoxProfile.SelectedItem as FirefoxProfile;

        private string SelectedFirefoxTheme => cboFirefoxTheme.SelectedItem as string;

        // Each time that the tab is opened
        private void FirefoxTab_OnLoaded(object sender, RoutedEventArgs e)
        {
            string lastFolder = SelectedFirefoxProfile?.Folder;
            string lastTheme = SelectedFirefoxTheme;
            List<FirefoxProfile> profiles = new List<FirefoxProfile>();

            try
            {
                profiles = FirefoxThemes.GetProfiles();
            }
            catch (Exception exception)
            {
                ShellLogger.Error($"PropertiesWindow: Unable to find the Firefox profiles: {exception.Message}");
            }

            cboFirefoxTheme.ItemsSource = FirefoxThemes.GetThemes();
            cboFirefoxProfile.ItemsSource = profiles;
            cboFirefoxProfile.SelectedIndex = Math.Max(0, profiles.FindIndex(profile => profile.Folder == lastFolder));

            if (lastTheme != null)
            {
                cboFirefoxTheme.SelectedItem = lastTheme;
            }

            // Selecting a profile has already done this
            if (profiles.Count == 0)
            {
                UpdateFirefoxTab();
            }
        }

        private void CboFirefoxProfile_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SelectedFirefoxProfile != null)
            {
                SelectCurrentFirefoxTheme();
                UpdateFirefoxTab();
            }
        }

        /// <summary>
        /// Selects the theme that Firefox has, or else the one that goes with the taskbar.
        /// </summary>
        private void SelectCurrentFirefoxTheme()
        {
            List<string> themes = cboFirefoxTheme.Items.Cast<string>().ToList();
            string theme = GetCurrentFirefoxTheme(out bool _) ?? FirefoxThemes.FindMatch(themes, Settings.Instance.Theme);
            cboFirefoxTheme.SelectedIndex = Math.Max(0, themes.IndexOf(theme));
        }

        private string GetCurrentFirefoxTheme(out bool isOwnFile)
        {
            try
            {
                return FirefoxThemes.GetCurrentTheme(SelectedFirefoxProfile.Folder, out isOwnFile);
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"PropertiesWindow: Unable to read the theme of Firefox: {e.Message}");
                // To ask before replacing it
                isOwnFile = true;
                return null;
            }
        }

        private void UpdateFirefoxTab()
        {
            bool hasProfile = SelectedFirefoxProfile != null;
            pnlFirefoxTheme.IsEnabled = hasProfile;
            btnApplyFirefoxTheme.IsEnabled = hasProfile;
            btnOpenFirefoxFolder.IsEnabled = hasProfile;
            List<FirefoxBackup> backups = new List<FirefoxBackup>();

            if (hasProfile)
            {
                string theme = GetCurrentFirefoxTheme(out bool isOwnFile);
                txtFirefoxStatus.Text = theme != null
                    ? string.Format((string)FindResource("firefox_now_theme"), theme)
                    : (string)FindResource(isOwnFile ? "firefox_now_own" : "firefox_now_none");

                try
                {
                    backups = FirefoxThemes.GetBackups(SelectedFirefoxProfile);
                }
                catch (Exception e)
                {
                    ShellLogger.Warning($"PropertiesWindow: Unable to read the backups for Firefox: {e.Message}");
                }
            }
            else
            {
                txtFirefoxStatus.Text = (string)FindResource("firefox_no_profile");
            }

            cboFirefoxBackup.ItemsSource = backups;
            cboFirefoxBackup.SelectedIndex = backups.Count > 0 ? 0 : -1;
            cboFirefoxBackup.IsEnabled = backups.Count > 0;
            btnRestoreFirefoxBackup.IsEnabled = backups.Count > 0;
        }

        private void CboFirefoxTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            BitmapImage picture = null;

            try
            {
                string file = SelectedFirefoxTheme != null ? FirefoxThemes.GetPreview(SelectedFirefoxTheme) : null;

                if (file != null)
                {
                    picture = new BitmapImage();
                    picture.BeginInit();
                    picture.CacheOption = BitmapCacheOption.OnLoad;
                    picture.UriSource = new Uri(file);
                    picture.EndInit();
                }
            }
            catch (Exception exception)
            {
                picture = null;
                ShellLogger.Warning($"PropertiesWindow: Unable to load the preview of a Firefox theme: {exception.Message}");
            }

            imgFirefoxPreview.Source = picture;
        }

        private async void ApplyFirefoxTheme_OnClick(object sender, RoutedEventArgs e)
        {
            FirefoxProfile profile = SelectedFirefoxProfile;
            string theme = SelectedFirefoxTheme;

            if (profile == null || theme == null)
            {
                return;
            }

            GetCurrentFirefoxTheme(out bool isOwnFile);

            if (isOwnFile && !ShowFirefoxMessage((string)FindResource("firefox_replace_own"), MessageBoxButton.YesNo, MessageBoxImage.Question))
            {
                return;
            }

            if (await ChangeFirefox(() => FirefoxThemes.Apply(profile, theme), "firefox_apply_failed"))
            {
                ShowFirefoxDone(profile, string.Format((string)FindResource("firefox_applied"), theme));
            }
        }

        private async void RestoreFirefoxBackup_OnClick(object sender, RoutedEventArgs e)
        {
            FirefoxProfile profile = SelectedFirefoxProfile;

            if (profile == null || cboFirefoxBackup.SelectedItem is not FirefoxBackup backup ||
                !ShowFirefoxMessage($"{backup}\n\n{FindResource("firefox_restore_question")}", MessageBoxButton.YesNo, MessageBoxImage.Question))
            {
                return;
            }

            if (await ChangeFirefox(() => FirefoxThemes.Restore(profile, backup), "firefox_restore_failed"))
            {
                SelectCurrentFirefoxTheme();
                ShowFirefoxDone(profile, (string)FindResource("firefox_restored"));
            }
        }

        private async Task<bool> ChangeFirefox(Action change, string errorKey)
        {
            pnlFirefox.IsEnabled = false;

            try
            {
                await Task.Run(change);
                return true;
            }
            catch (Exception e)
            {
                ShellLogger.Error($"PropertiesWindow: Unable to change the theme of Firefox: {e}");
                ShowFirefoxMessage($"{FindResource(errorKey)}\n\n{e.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            finally
            {
                pnlFirefox.IsEnabled = true;
                UpdateFirefoxTab();
            }
        }

        private void ShowFirefoxDone(FirefoxProfile profile, string text)
        {
            ShowFirefoxMessage($"{text}\n\n{FindResource(FirefoxThemes.IsRunning(profile) ? "firefox_restart" : "firefox_start")}", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private bool ShowFirefoxMessage(string text, MessageBoxButton buttons, MessageBoxImage image)
        {
            string title = (string)FindResource("firefox_tab");

            // This window may have been closed during a change
            MessageBoxResult result = _instance == this
                ? MessageBox.Show(this, text, title, buttons, image)
                : MessageBox.Show(text, title, buttons, image);
            return result is MessageBoxResult.Yes or MessageBoxResult.OK;
        }

        private void OpenFirefoxFolder_OnClick(object sender, RoutedEventArgs e)
        {
            if (SelectedFirefoxProfile != null)
            {
                ShellHelper.StartProcess(SelectedFirefoxProfile.Folder);
            }
        }
    }
}
