using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using ManagedShell.Common.Helpers;
using RetroBar.Borders;
using RetroBar.StartMenu;
using RetroBar.Utilities;
using System.Windows;
using ManagedShell.Common.Logging;
using Microsoft.Win32;
using ManagedShell.AppBar;
using System.Windows.Forms;
using ManagedShell.WindowsTray;
using System.Runtime.CompilerServices;
using System.IO;

namespace RetroBar
{
    /// <summary>
    /// Interaction logic for PropertiesWindow.xaml
    /// </summary>
    public partial class PropertiesWindow : Window, INotifyPropertyChanged
    {
        private static PropertiesWindow _instance;

        private readonly double _barSize;
        private readonly DictionaryManager _dictionaryManager;
        private readonly double _dpiScale;
        private readonly NotificationArea _notificationArea;
        private readonly AppBarScreen _screen;

        private FileSystemWatcher _themesWatcher;

        public event PropertyChangedEventHandler PropertyChanged;

        // Previews should always assume bottom edge
        public AppBarEdge AppBarEdge
        {
            get => AppBarEdge.Bottom;
        }

        // Previews should always assume horizontal orientation
        public Orientation Orientation
        {
            get => Orientation.Horizontal;
        }

        // Previews should always assume normal mode
        public AppBarMode AppBarMode
        {
            get => AppBarMode.Normal;
        }

        // Previews should reflect the locked setting
        public bool IsLocked
        {
            get => Settings.Instance.LockTaskbar;
        }

        // Previews should never be scaled
        public bool IsScaled
        {
            get => false;
        }

        // Previews should always assume 1 row
        public int Rows
        {
            get => 1;
        }

        private PropertiesWindow(NotificationArea notificationArea, DictionaryManager dictionaryManager, AppBarScreen screen, double dpiScale, double barSize)
        {
            _barSize = barSize;
            _dictionaryManager = dictionaryManager;
            _dpiScale = dpiScale;
            _notificationArea = notificationArea;
            _screen = screen;

            InitializeComponent();
            ThemedControls.Attach(this);

            LoadPreviewHeight();
            LoadAutoStart();
            LoadLanguages();
            LoadOSSupport();
            LoadRows();
            LoadThemes();
            LoadWidth();
            LoadAppInfo();
            LoadClockActions();

            Settings.Instance.PropertyChanged += Settings_PropertyChanged;
        }

        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.LockTaskbar))
            {
                OnPropertyChanged(nameof(IsLocked));
                LoadPreviewHeight();
            }
            else if (e.PropertyName == nameof(Settings.Theme))
            {
                LoadPreviewHeight();
                // The new theme may not be loaded yet
                Dispatcher.BeginInvoke(LoadStartMenuThemeOptions);
                Dispatcher.BeginInvoke(UpdateWindowBordersPreview);
            }
            else if (e.PropertyName == nameof(Settings.WindowBordersTheme))
            {
                UpdateWindowBordersPreview();
            }
            else if (e.PropertyName is nameof(Settings.StartMenuTheme) or nameof(Settings.StartMenuLayout))
            {
                LoadStartMenuThemeOptions();
            }
            else if (e.PropertyName == nameof(Settings.Language))
            {
                LoadAppInfo();
                LoadClockActions();
                LoadFirstItems();
                LoadWindowBordersOptionNames();
            }
        }

        public static PropertiesWindow Open(NotificationArea notificationArea, DictionaryManager dictionaryManager, AppBarScreen screen, double dpiScale, double barSize)
        {
            if (_instance == null)
            {
                _instance = new PropertiesWindow(notificationArea, dictionaryManager, screen, dpiScale, barSize);
                _instance.Show();
            }
            else
            {
                _instance.Activate();
            }

            return _instance;
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private void LoadPreviewHeight()
        {
            double size = System.Windows.Application.Current.FindResource("TaskbarHeight") as double? ?? 0;

            if (!IsLocked)
            {
                size += System.Windows.Application.Current.FindResource("TaskbarUnlockedSize") as double? ?? 0;
            }

            TaskbarAppearancePreviewControl.Height = size;
            NotificationAreaPreviewControl.Height = size;
        }

        private void LoadAutoStart()
        {
            try
            {
                using RegistryKey rKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false);

                if (rKey != null)
                {
                    cbAutoStart.IsChecked = rKey.GetValue("RetroBar") != null;
                }
            }
            catch (Exception e)
            {
                ShellLogger.Error($"PropertiesWindow: Unable to load autorun setting from registry: {e.Message}");
            }
        }

        private void LoadLanguages()
        {
            foreach (var language in _dictionaryManager.GetLanguages())
            {
                cboLanguageSelect.Items.Add(language);
            }
        }

        private void LoadOSSupport()
        {
            if (!EnvironmentHelper.IsWindows10OrBetter)
            {
                cbAllowBlurBehind.Visibility = Visibility.Collapsed;
                cbShowStartButtonMultiMon.Visibility = Visibility.Collapsed;
            }
        }

        private void LoadRows()
        {
            for (int i = 1; i <= Settings.Instance.RowLimit; i++)
            {
                cboRowCount.Items.Add(i.ToString());
            }

            // The text comes from LoadFirstItems
            cboQuickLaunchLimit.Items.Add("");

            for (int i = 1; i <= Settings.MaxQuickLaunchLimit; i++)
            {
                cboQuickLaunchLimit.Items.Add(i.ToString());
            }

            // There was nothing to select before. Dragging the edge of the Quick Launch changes this too.
            cboQuickLaunchLimit.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty, new System.Windows.Data.Binding(nameof(Settings.QuickLaunchLimit)) { Source = Settings.Instance });
        }

        private void LoadAppInfo()
        {
            gbRetroBar.Header = System.Windows.Forms.Application.ProductName;
            txtVersion.Text = string.Format((string)FindResource("version"), System.Windows.Forms.Application.ProductVersion);
        }

        private void LoadWidth()
        {
            sldTaskbarWidth.Maximum = Settings.Instance.TaskbarWidthLimit;
        }

        private void LoadThemes()
        {
            foreach (var theme in _dictionaryManager.GetThemes())
            {
                cboThemeSelect.Items.Add(theme);
            }

            LoadStartMenuOptions();
            LoadWindowBordersOptions();

            try
            {
                string path = _dictionaryManager.GetThemeInstallDir();
                Directory.CreateDirectory(path);

                _themesWatcher = new FileSystemWatcher(_dictionaryManager.GetThemeInstallDir());
                _themesWatcher.Created += ThemesWatcher_Created;
                _themesWatcher.Deleted += ThemesWatcher_Deleted;
                _themesWatcher.Renamed += ThemesWatcher_Renamed;
                _themesWatcher.Filter = "*.xaml";
                _themesWatcher.EnableRaisingEvents = true;
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"Unable to watch custom themes directory: {e}");
            }
        }

        private void ThemesWatcher_Created(object sender, FileSystemEventArgs e)
        {
            string newTheme = Path.GetFileNameWithoutExtension(e.FullPath);
            Dispatcher.BeginInvoke(() => AddTheme(newTheme));
        }

        private void ThemesWatcher_Deleted(object sender, FileSystemEventArgs e)
        {
            string removedTheme = Path.GetFileNameWithoutExtension(e.FullPath);
            Dispatcher.BeginInvoke(() => RemoveTheme(removedTheme));
        }

        private void ThemesWatcher_Renamed(object sender, RenamedEventArgs e)
        {
            string removedTheme = Path.GetFileNameWithoutExtension(e.OldFullPath);
            string newTheme = Path.GetFileNameWithoutExtension(e.FullPath);
            Dispatcher.BeginInvoke(() =>
            {
                RemoveTheme(removedTheme);
                AddTheme(newTheme);
            });
        }

        private void AddTheme(string theme)
        {
            foreach (System.Windows.Controls.ComboBox comboBox in new[] { cboThemeSelect, cboStartMenuTheme, cboWindowBordersTheme })
            {
                if (!comboBox.Items.Contains(theme))
                {
                    comboBox.Items.Add(theme);
                }
            }
        }

        private void RemoveTheme(string theme)
        {
            foreach (System.Windows.Controls.ComboBox comboBox in new[] { cboThemeSelect, cboStartMenuTheme, cboWindowBordersTheme })
            {
                if (comboBox.Items.Contains(theme))
                {
                    if (comboBox.SelectedItem is string selected && selected == theme)
                    {
                        comboBox.SelectedIndex = 0;
                    }
                    comboBox.Items.Remove(theme);
                }
            }
        }

        private void UpdateWindowPosition()
        {
            switch (Settings.Instance.Edge)
            {
                case AppBarEdge.Left:
                    Left = (_screen.Bounds.Left / _dpiScale) + _barSize + 10;
                    Top = (_screen.WorkingArea.Top / _dpiScale) + 10;
                    break;
                case AppBarEdge.Top:
                    Left = (_screen.WorkingArea.Left / _dpiScale) + 10;
                    Top = (_screen.Bounds.Top / _dpiScale) + _barSize + 10;
                    break;
                case AppBarEdge.Right:
                    Left = (_screen.Bounds.Right / _dpiScale) - _barSize - Width - 10;
                    Top = (_screen.WorkingArea.Top / _dpiScale) + 10;
                    break;
                case AppBarEdge.Bottom:
                    Left = (_screen.WorkingArea.Left / _dpiScale) + 10;
                    Top = (_screen.Bounds.Bottom / _dpiScale) - _barSize - Height - 10;
                    break;
            }
        }

        private void OK_OnClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void SetQuickLaunchLocation_OnClick(object sender, RoutedEventArgs e)
        {
            using FolderBrowserDialog fbd = new FolderBrowserDialog();
            fbd.Description = (string)FindResource("quick_launch_folder");
#if NETCOREAPP3_0_OR_GREATER
            fbd.UseDescriptionForTitle = true;
#endif
            fbd.ShowNewFolderButton = false;
            fbd.SelectedPath = Settings.Instance.QuickLaunchPath;

            if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                Settings.Instance.QuickLaunchPath = fbd.SelectedPath;
            }
        }

        private void PropertiesWindow_OnClosing(object sender, CancelEventArgs e)
        {
            _instance = null;
            if (_themesWatcher != null)
            {
                _themesWatcher.Created -= ThemesWatcher_Created;
                _themesWatcher.Deleted -= ThemesWatcher_Deleted;
                _themesWatcher.Renamed -= ThemesWatcher_Renamed;
                _themesWatcher.Dispose();
                _themesWatcher = null;
            }
            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
        }

        private void PropertiesWindow_OnLoaded(object sender, RoutedEventArgs e)
        {
            StartMenuUser.PictureChanged += StartMenuUser_PictureChanged;
            Closed += (closed, args) => StartMenuUser.PictureChanged -= StartMenuUser_PictureChanged;
            // Programs can be removed in the Start menu while this window is open
            Activated += (activated, args) => UpdateStartMenuTab();
            LoadStartMenuPicture();

            Left = 10;
            Top = (ScreenHelper.PrimaryMonitorDeviceSize.Height / DpiHelper.DpiScale) - Height - 40;
            UpdateWindowPosition();
        }

        #region Start menu
        private void UpdateStartMenuTab()
        {
            btnRestoreStartMenuPrograms.IsEnabled = StartMenuStore.HasHidden;
            btnResetStartMenuPicture.IsEnabled = StartMenuUser.HasCustomPicture;
        }

        private void LoadStartMenuOptions()
        {
            // The first item of these two gets its name below
            cboStartMenuTheme.Items.Add("");
            foreach (var theme in cboThemeSelect.Items)
            {
                cboStartMenuTheme.Items.Add(theme);
            }

            cboStartMenuRecentLimit.Items.Add("");
            for (int i = 1; i <= Settings.MaxStartMenuRecentLimit; i++)
            {
                cboStartMenuRecentLimit.Items.Add(i);
            }

            for (int i = 1; i <= Settings.MaxStartMenuPinnedLimit; i++)
            {
                cboStartMenuPinnedLimit.Items.Add(i);
            }

            // Not found, and so the first item, if the theme has been removed
            cboStartMenuTheme.SelectedIndex = Settings.Instance.StartMenuTheme == "" ? 0 : Math.Max(0, cboStartMenuTheme.Items.IndexOf(Settings.Instance.StartMenuTheme));
            cboStartMenuRecentLimit.SelectedIndex = Settings.Instance.StartMenuRecentLimit;
            cboStartMenuPinnedLimit.SelectedIndex = Settings.Instance.StartMenuPinnedLimit - 1;
            LoadFirstItems();
            LoadStartMenuThemeOptions();
        }

        private void LoadStartMenuThemeOptions()
        {
            StartMenuTheme.Update();
            cbShowStartMenuRecentlyAdded.Visibility = StartMenuTheme.UsesTenLayout() ? Visibility.Visible : Visibility.Collapsed;
            cbShowStartMenuUserName.Visibility = StartMenuTheme.GetFlag("StartMenuHasLogo") ? Visibility.Visible : Visibility.Collapsed;
            cbAnimateStartMenuBackground.Visibility = StartMenuTheme.GetScene() != null ? Visibility.Visible : Visibility.Collapsed;
            pnlStartMenuLayout.Visibility = StartMenuTheme.GetFlag("StartMenuHasLayouts") ? Visibility.Visible : Visibility.Collapsed;
            pnlStartMenuSubmenuStyle.Visibility = StartMenuTheme.GetFlag("StartMenuHasSubmenuStyles") ? Visibility.Visible : Visibility.Collapsed;
        }

        private void LoadFirstItems()
        {
            SetFirstItem(cboStartMenuTheme, (string)FindResource("start_menu_theme_same"));
            SetFirstItem(cboStartMenuRecentLimit, (string)FindResource("start_menu_recent_automatic"));
            SetFirstItem(cboQuickLaunchLimit, (string)FindResource("quick_launch_limit_none"));
        }

        private static void SetFirstItem(System.Windows.Controls.ComboBox comboBox, string name)
        {
            // Replacing the selected item clears the selection
            int selected = comboBox.SelectedIndex;
            comboBox.Items[0] = name;
            comboBox.SelectedIndex = selected;
        }

        private void CboStartMenuTheme_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboStartMenuTheme.SelectedIndex >= 0)
            {
                Settings.Instance.StartMenuTheme = cboStartMenuTheme.SelectedIndex == 0 ? "" : (string)cboStartMenuTheme.SelectedItem;
            }
        }

        private void CboStartMenuRecentLimit_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboStartMenuRecentLimit.SelectedIndex >= 0)
            {
                Settings.Instance.StartMenuRecentLimit = cboStartMenuRecentLimit.SelectedIndex;
            }
        }

        private void CboStartMenuPinnedLimit_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboStartMenuPinnedLimit.SelectedIndex >= 0)
            {
                Settings.Instance.StartMenuPinnedLimit = cboStartMenuPinnedLimit.SelectedIndex + 1;
            }
        }

        private void LoadWindowBordersOptions()
        {
            // The first item gets its name below
            cboWindowBordersTheme.Items.Add("");
            foreach (var theme in cboThemeSelect.Items)
            {
                cboWindowBordersTheme.Items.Add(theme);
            }

            // Not found, and so the first item, if the theme has been removed
            cboWindowBordersTheme.SelectedIndex = Settings.Instance.WindowBordersTheme == "" ? 0 : Math.Max(0, cboWindowBordersTheme.Items.IndexOf(Settings.Instance.WindowBordersTheme));
            LoadWindowBordersOptionNames();
        }

        private void LoadWindowBordersOptionNames()
        {
            SetFirstItem(cboWindowBordersTheme, (string)FindResource("start_menu_theme_same"));
        }

        private void CboWindowBordersTheme_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboWindowBordersTheme.SelectedIndex >= 0)
            {
                Settings.Instance.WindowBordersTheme = cboWindowBordersTheme.SelectedIndex == 0 ? "" : (string)cboWindowBordersTheme.SelectedItem;
            }
        }

        // Each time that the tab is opened
        private void WindowBordersPreview_OnLoaded(object sender, RoutedEventArgs e)
        {
            UpdateWindowBordersPreview();
        }

        private void UpdateWindowBordersPreview()
        {
            if (!imgWindowBordersPreview.IsLoaded)
            {
                // Another tab is open
                return;
            }

            try
            {
                string theme = Settings.Instance.WindowBordersTheme == "" ? Settings.Instance.Theme : Settings.Instance.WindowBordersTheme;
                double scale = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
                imgWindowBordersPreview.Source = BorderPreview.Create(WindowBorderService.LoadTheme(), imgWindowBordersPreview.Width, imgWindowBordersPreview.Height, scale, Icon, theme, "RetroBar");
            }
            catch (Exception e)
            {
                imgWindowBordersPreview.Source = null;
                ShellLogger.Warning($"PropertiesWindow: Unable to draw the preview of the title bars: {e.Message}");
            }
        }

        private async void LoadStartMenuPicture()
        {
            UpdateStartMenuTab();
            imgStartMenuPicture.Source = await System.Threading.Tasks.Task.Run(() => StartMenuUser.GetCustomPicture()?.Frames[0] ?? StartMenuUser.GetPicture());
        }

        private void StartMenuUser_PictureChanged(object sender, EventArgs e)
        {
            LoadStartMenuPicture();
        }

        private void CboStartMenuLayout_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboStartMenuLayout.SelectedItem == null)
            {
                // The names were replaced, because another language was chosen
                cboStartMenuLayout.SelectedIndex = Math.Max(0, (int)Settings.Instance.StartMenuLayout);
            }
        }

        private void CboStartMenuSubmenuStyle_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboStartMenuSubmenuStyle.SelectedItem == null)
            {
                // The names were replaced, because another language was chosen
                cboStartMenuSubmenuStyle.SelectedIndex = Math.Max(0, (int)Settings.Instance.StartMenuSubmenuStyle);
            }
        }

        private void CboStartMenuProgramOrder_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboStartMenuProgramOrder.SelectedItem == null)
            {
                // The names were replaced, because another language was chosen
                cboStartMenuProgramOrder.SelectedIndex = Math.Max(0, (int)Settings.Instance.StartMenuProgramOrder);
            }
        }

        private void RestoreStartMenuPrograms_OnClick(object sender, RoutedEventArgs e)
        {
            StartMenuStore.ClearHidden();
            UpdateStartMenuTab();
        }

        private async void ChangeStartMenuPicture_OnClick(object sender, RoutedEventArgs e)
        {
            await StartMenuUser.ChoosePicture(this);
        }

        private void ResetStartMenuPicture_OnClick(object sender, RoutedEventArgs e)
        {
            StartMenuUser.ResetPicture();
        }
        #endregion

        private void PropertiesWindow_OnContentRendered(object sender, EventArgs e)
        {
            UpdateWindowPosition();
        }

        private void CbAutoStart_OnChecked(object sender, RoutedEventArgs e)
        {
            try
            {
                using RegistryKey rKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                var chkBox = (System.Windows.Controls.CheckBox)sender;

                if (chkBox.IsChecked.Equals(false))
                {
                    rKey?.DeleteValue("RetroBar", false);
                }
                else
                {
                    // Registry Run values are command lines; quote the executable path to handle spaces in usernames/paths.
                    rKey?.SetValue("RetroBar", $"\"{ExePath.GetExecutablePath()}\"");
                }
            }
            catch (Exception exception)
            {
                ShellLogger.Error($"PropertiesWindow: Unable to update registry autorun setting: {exception.Message}");
            }
        }

        private void LoadClockActions()
        {
            if (EnvironmentHelper.IsWindows10OrBetter)
            {
                return;
            }

            // Remove options unsupported prior to Windows 10, and the one after them, because these are chosen by their place in the list.
            var availableClockActions = (FindResource("clock_click_action_values") as Array)?.Cast<object>().ToList();
            if (availableClockActions == null)
            {
                return;
            }

            availableClockActions.RemoveAt((int)ClockClickOption.OpenThemedCalendar);
            availableClockActions.RemoveAt((int)ClockClickOption.OpenNotificationCenter);
            availableClockActions.RemoveAt((int)ClockClickOption.OpenModernCalendar);
            cboClockAction.ItemsSource = availableClockActions;
        }

        private void CboEdgeSelect_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboEdgeSelect.SelectedItem == null)
            {
                cboEdgeSelect.SelectedValue = cboEdgeSelect.Items[(int)Settings.Instance.Edge];
            }
        }

        private void CboMultiMonMode_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboMultiMonMode.SelectedItem == null)
            {
                cboMultiMonMode.SelectedValue = cboMultiMonMode.Items[(int)Settings.Instance.MultiMonMode];
            }
        }

        private void CboInvertIconsMode_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboInvertIconsMode.SelectedItem == null)
            {
                cboInvertIconsMode.SelectedValue = cboInvertIconsMode.Items[(int)Settings.Instance.InvertIconsMode];
            }
        }

        private void CboMiddleMouseAction_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboMiddleMouseAction.SelectedItem == null)
            {
                cboMiddleMouseAction.SelectedValue = cboMiddleMouseAction.Items[(int)Settings.Instance.TaskMiddleClickAction];
            }
        }

        private void CheckForUpdates_OnClick(object sender, RoutedEventArgs e)
        {
            bool isWanted = cbCheckForUpdates.IsChecked == true;

            if (isWanted && System.Windows.MessageBox.Show(this, $"{FindResource("update_warning_text")}\n\n{FindResource("update_warning_question")}",
                "RetroBar", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                isWanted = false;
                // Not by assigning it, because that would replace the binding
                cbCheckForUpdates.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
            }

            Settings.Instance.CheckForOriginalUpdates = isWanted;
        }

        private void CboClockAction_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboClockAction.SelectedItem == null)
            {
                cboClockAction.SelectedValue = cboClockAction.Items[(int)Settings.Instance.ClockClickAction];
            }
        }

        private void Displays_OnClick(object sender, RoutedEventArgs e)
        {
            DisplaysWindow.Open(this);
        }

        private void CboQuickLaunchPosition_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboQuickLaunchPosition.SelectedItem == null)
            {
                cboQuickLaunchPosition.SelectedValue = cboQuickLaunchPosition.Items[(int)Settings.Instance.QuickLaunchPosition];
            }
            else if (e.RemovedItems.Count > 0 && cboQuickLaunchPosition.SelectedIndex >= (int)QuickLaunchPositionOption.RowAtEdge)
            {
                // A row of its own needs a second one
                if (Settings.Instance.Edge is AppBarEdge.Top or AppBarEdge.Bottom)
                {
                    Settings.Instance.RowCount = Math.Max(2, Settings.Instance.RowCount);
                }
                else
                {
                    Settings.Instance.TaskbarWidth = Math.Max(2, Settings.Instance.TaskbarWidth);
                }
            }
        }

        private void CboTaskGrouping_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboTaskGrouping.SelectedItem == null)
            {
                cboTaskGrouping.SelectedValue = cboTaskGrouping.Items[(int)Settings.Instance.TaskGrouping];
            }
        }

        private void CboTaskWheelAction_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboTaskWheelAction.SelectedItem == null)
            {
                cboTaskWheelAction.SelectedValue = cboTaskWheelAction.Items[(int)Settings.Instance.TaskWheelAction];
            }
        }

        private void CboRowCount_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cboRowCount.SelectedItem == null)
            {
                cboRowCount.SelectedValue = cboRowCount.Items[Settings.Instance.RowCount - 1];
            }
        }

        private void CboWinNumHotkeysAction_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (this != _instance)
            {
                // Don't pop a message box if we're closed but haven't been GC'd yet
                return;
            }
            if (cboWinNumHotkeysAction.SelectedItem == null)
            {
                cboWinNumHotkeysAction.SelectedValue = cboWinNumHotkeysAction.Items[(int)Settings.Instance.WinNumHotkeysAction];
            }
            else if (e.RemovedItems.Count > 0 && e.RemovedItems[0] == cboWinNumHotkeysAction.Items[0])
            {
                System.Windows.MessageBox.Show((string)System.Windows.Application.Current.FindResource("hotkey_warning_text"), (string)System.Windows.Application.Current.FindResource("hotkey_warning_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void CustomizeNotifications_OnClick(object sender, RoutedEventArgs e)
        {
            OpenCustomizeNotifications();
        }

        public void OpenCustomizeNotifications()
        {
            NotificationPropertiesWindow.Open(_notificationArea, new Point(Left, Top));
        }

        private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            ShellHelper.ExecuteProcess(e.Uri.AbsoluteUri);
            e.Handled = true;
        }

        private void OpenCustomThemesFolder_OnClick(object sender, RoutedEventArgs e)
        {
            string path = _dictionaryManager.GetThemeInstallDir();
            Directory.CreateDirectory(path);
            ShellHelper.StartProcess(path);
        }

        private void ClockFormatHelpButton_Click(object sender, RoutedEventArgs e)
        {
            ShellHelper.ExecuteProcess("https://learn.microsoft.com/dotnet/standard/base-types/custom-date-and-time-format-strings#table");
        }
    }
}