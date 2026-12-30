using ManagedShell.AppBar;
using RetroBar.Utilities;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace RetroBar
{
    /// <summary>
    /// Lets the taskbar of each display have different rows and parts.
    /// </summary>
    public partial class DisplaysWindow : Window
    {
        private static DisplaysWindow _instance;

        private bool _isLoading;

        private sealed class DisplayItem
        {
            public string Monitor { get; init; }

            public bool IsPrimary { get; init; }

            public string Name { get; init; }

            public override string ToString()
            {
                return Name;
            }
        }

        private DisplaysWindow()
        {
            InitializeComponent();
            ThemedControls.Attach(this);

            for (int i = 1; i <= Settings.Instance.RowLimit; i++)
            {
                cboRows.Items.Add(i);
            }

            foreach (AppBarScreen screen in AppBarScreen.FromAllScreens())
            {
                MonitorIdentifier.MonitorInfo monitor = MonitorIdentifier.GetMonitor(screen.DeviceName);
                string name = $"{cboDisplay.Items.Count + 1}: {monitor.Name}";
                cboDisplay.Items.Add(new DisplayItem
                {
                    Monitor = monitor.Id,
                    IsPrimary = screen.Primary,
                    Name = screen.Primary ? $"{name} {FindResource("displays_primary")}" : name
                });
            }

            Settings.Instance.PropertyChanged += Settings_PropertyChanged;
            // Also loads the options
            cboDisplay.SelectedIndex = 0;
        }

        public static void Open(Window owner)
        {
            if (_instance == null)
            {
                _instance = new DisplaysWindow { Owner = owner };
                _instance.Show();
            }

            _instance.Activate();
        }

        private DisplayItem Selected => (DisplayItem)cboDisplay.SelectedItem;

        private void LoadOptions()
        {
            if (Selected == null)
            {
                return;
            }

            Settings settings = Settings.Instance;
            DisplaySettings display = settings.GetDisplay(Selected.Monitor);
            _isLoading = true;
            pnlRows.Visibility = settings.Edge is AppBarEdge.Top or AppBarEdge.Bottom ? Visibility.Visible : Visibility.Collapsed;
            cboRows.SelectedItem = display?.RowCount ?? settings.RowCount;
            cbStartButton.IsChecked = display?.ShowStartButton ?? (Selected.IsPrimary || settings.ShowStartButtonMultiMon);
            cbQuickLaunch.IsChecked = display?.ShowQuickLaunch ?? settings.ShowQuickLaunch;
            cbNotifyIcons.IsChecked = display?.ShowNotifyIcons ?? true;
            cbClock.IsChecked = display?.ShowClock ?? settings.ShowClock;
            btnShowQuickLaunchItems.IsEnabled = display?.HiddenQuickLaunchItems?.Count > 0;
            btnReset.IsEnabled = display != null;
            _isLoading = false;
        }

        private void Change(Action<DisplaySettings> change)
        {
            Settings.Instance.ChangeDisplay(Selected.Monitor, change);
        }

        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            // Includes other settings, because displays follow those unless they have something different
            LoadOptions();
        }

        private void CboDisplay_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadOptions();
        }

        private void CboRows_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isLoading && cboRows.SelectedItem is int rows)
            {
                Change(display => display.RowCount = rows);
            }
        }

        private void Option_OnClick(object sender, RoutedEventArgs e)
        {
            bool isShown = ((CheckBox)sender).IsChecked == true;
            Change(display =>
            {
                if (sender == cbStartButton)
                {
                    display.ShowStartButton = isShown;
                }
                else if (sender == cbQuickLaunch)
                {
                    display.ShowQuickLaunch = isShown;
                }
                else if (sender == cbNotifyIcons)
                {
                    display.ShowNotifyIcons = isShown;
                }
                else
                {
                    display.ShowClock = isShown;
                }
            });
        }

        private void ShowQuickLaunchItems_OnClick(object sender, RoutedEventArgs e)
        {
            Change(display => display.HiddenQuickLaunchItems = null);
        }

        private void Reset_OnClick(object sender, RoutedEventArgs e)
        {
            Settings.Instance.ResetDisplay(Selected.Monitor);
        }

        private void Ok_OnClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
            _instance = null;
        }
    }
}
