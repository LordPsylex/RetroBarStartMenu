using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;
using ManagedShell.WindowsTasks;
using ManagedShell.WindowsTray;
using RetroBar.StartMenu;
using RetroBar.Utilities;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Application = System.Windows.Application;

namespace RetroBar
{
    /// <summary>
    /// Interaction logic for Taskbar.xaml
    /// </summary>
    public partial class Taskbar : AppBarWindow
    {
        private DispatcherTimer _maximizedWindowTimer;

        public static readonly DependencyProperty HasMaximizedWindowProperty =
            DependencyProperty.Register("HasMaximizedWindow", typeof(bool), typeof(Taskbar),
                new PropertyMetadata(false));

        public bool HasMaximizedWindow
        {
            get => (bool)GetValue(HasMaximizedWindowProperty);
            private set => SetValue(HasMaximizedWindowProperty, value);
        }
        public bool IsLocked => Settings.Instance.LockTaskbar;
        public bool IsScaled => DpiScale > 1 || Settings.Instance.TaskbarScale > 1;

        private double _unlockedMargin;
        public double DesiredRowHeight { get; private set; }

        public int Rows
        {
            get => Settings.Instance.GetDisplay(Screen)?.RowCount ?? Settings.Instance.RowCount;
            set
            {
                if (Settings.Instance.GetDisplay(Screen)?.RowCount is not int rows)
                {
                    Settings.Instance.RowCount = value;
                }
                else if (rows != value)
                {
                    Settings.Instance.ChangeDisplay(MonitorIdentifier.GetMonitorId(Screen.DeviceName), display => display.RowCount = value);
                }
            }
        }

        /// <summary>
        /// The rows that are left for the task buttons.
        /// </summary>
        public int TaskRows => Orientation == Orientation.Horizontal && HasQuickLaunchRow ? Rows - 1 : Rows;

        /// <summary>
        /// Whether the Quick Launch has a row or column of its own. This needs at least two.
        /// </summary>
        private bool HasQuickLaunchRow => ShowsQuickLaunch && (Settings.Instance.QuickLaunchPosition is QuickLaunchPositionOption.RowAtEdge or QuickLaunchPositionOption.RowAtCenter) &&
            (Orientation == Orientation.Horizontal ? Rows : Settings.Instance.TaskbarWidth) > 1;

        private bool ShowsQuickLaunch => Settings.Instance.GetDisplay(Screen)?.ShowQuickLaunch ?? Settings.Instance.ShowQuickLaunch;

        private bool _startMenuOpen;

        // While the taskbar is moved or resized with the mouse
        private System.Drawing.Point? _dragStart;
        private bool _isResizing;
        private bool _isMoving;
        private AppBarEdge _edgeBeforeDrag;
        private int _rowsBeforeDrag;
        private int _widthBeforeDrag;

        private readonly DictionaryManager _dictionaryManager;
        private readonly ShellManager _shellManager;
        private readonly StartMenuMonitor _startMenuMonitor;
        private readonly Updater _updater;
        private bool _fullScreenSuppressed;
        private int _openMenus;
        
        public WindowManager windowManager;
        public HotkeyManager hotkeyManager;

        public Taskbar(WindowManager windowManager, DictionaryManager dictionaryManager, ShellManager shellManager, StartMenuMonitor startMenuMonitor, Updater updater, HotkeyManager hotkeyManager, AppBarScreen screen, AppBarEdge edge, AppBarMode mode)
            : base(shellManager.AppBarManager, shellManager.ExplorerHelper, shellManager.FullScreenHelper, screen, edge, mode, 0)
        {
            _dictionaryManager = dictionaryManager;
            _shellManager = shellManager;
            _startMenuMonitor = startMenuMonitor;
            _updater = updater;
            this.windowManager = windowManager;
            this.hotkeyManager = hotkeyManager;

            InitializeComponent();

            _maximizedWindowTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };

            _maximizedWindowTimer.Tick += MaximizedWindowTimer_Tick;

            // Only themes that opt in via AlternatesAppearanceWhenMaximized need the polling.
            if (AlternatesAppearanceWhenMaximized())
            {
                _maximizedWindowTimer.Start();
            }

            DataContext = _shellManager;
            
            StartButton.StartMenuMonitor = startMenuMonitor;
            
            RecalculateSize(false);

            AllowsTransparency = mode == AppBarMode.AutoHide || ThemeResources.GetFlag("AllowsTransparency");

            FlowDirection = Application.Current.FindResource("flow_direction") as FlowDirection? ?? FlowDirection.LeftToRight;

            Settings.Instance.PropertyChanged += Settings_PropertyChanged;

            if (Settings.Instance.ShowDesktopButton)
            {
                ShowDesktopButtonTray.Visibility = Visibility.Visible;
            }

            UpdateParts();

            AutoHideElement = TaskbarContentControl;

            PropertyChanged += Taskbar_PropertyChanged;

            _startMenuMonitor.StartMenuVisibilityChanged += StartMenuMonitor_StartMenuVisibilityChanged;
            _shellManager.TasksService.WindowActivated += TasksService_WindowActivated;
        }

        private void TasksService_WindowActivated(object sender, ManagedShell.WindowsTasks.WindowEventArgs e)
        {
            // If full-screen is suppressed, and a full-screen window is activated, it's time to un-suppress.

            if (!_fullScreenSuppressed)
            {
                return;
            }

            _fullScreenSuppressed = false;

            if (!HasFullScreenApp())
            {
                return;
            }

            foreach (FullScreenApp app in _fullScreenHelper.FullScreenApps)
            {
                if (app.hWnd == e.Window.Handle)
                {
                    OnFullScreenEnter(app);
                    return;
                }
            }
        }

        private void StartMenuMonitor_StartMenuVisibilityChanged(object sender, StartMenuMonitor.StartMenuMonitorEventArgs e)
        {
            if (!HasFullScreenApp() || !e.Visible)
            {
                return;
            }

            _fullScreenSuppressed = true;
            OnFullScreenLeave();
        }

        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.Theme))
            {
                bool newTransparency = AppBarMode == AppBarMode.AutoHide || ThemeResources.GetFlag("AllowsTransparency");

                if (AllowsTransparency != newTransparency && Screen.Primary)
                {
                    // Transparency cannot be changed on an open window.
                    windowManager.ReopenTaskbars();
                    return;
                }

                UpdateGlass();
                PeekDuringAutoHide();
                RecalculateSize();
                UpdateParts();
                UpdateMaximizedWindowTimer();
            }
            else if (e.PropertyName is nameof(Settings.ShowQuickLaunch) or nameof(Settings.QuickLaunchPosition) or nameof(Settings.ShowClock) or nameof(Settings.ShowStartButtonMultiMon))
            {
                UpdateParts();
            }
            else if (e.PropertyName is nameof(Settings.Displays) or nameof(Settings.ShowMultiMon))
            {
                UpdateRows();
            }
            else if (e.PropertyName == nameof(Settings.Edge))
            {
                PeekDuringAutoHide();
                AppBarEdge = Settings.Instance.Edge;
                UpdateParts();
                UpdatePosition();
            }
            else if (e.PropertyName == nameof(Settings.Language))
            {
                FlowDirection newFlowDirection = Application.Current.FindResource("flow_direction") as FlowDirection? ?? FlowDirection.LeftToRight;

                if (FlowDirection != newFlowDirection && Screen.Primary)
                {
                    // It is necessary to reopen the taskbars to refresh menu sizes.
                    windowManager.ReopenTaskbars();
                    return;
                }
            }
            else if (e.PropertyName == nameof(Settings.ShowDesktopButton))
            {
                ShowDesktopButtonTray.Visibility = Settings.Instance.ShowDesktopButton ? Visibility.Visible : Visibility.Collapsed;
            }
            else if (e.PropertyName == nameof(Settings.TaskbarScale))
            {
                PeekDuringAutoHide();
                RecalculateSize();
                UpdateParts();
                OnPropertyChanged(nameof(IsScaled));
            }
            else if (e.PropertyName == nameof(Settings.AutoHide))
            {
                bool newTransparency = Settings.Instance.AutoHide || ThemeResources.GetFlag("AllowsTransparency");

                if (AllowsTransparency == newTransparency)
                {
                    AppBarMode = Settings.Instance.AutoHide ? AppBarMode.AutoHide : AppBarMode.Normal;
                }
                else if (Screen.Primary)
                {
                    // Auto hide requires transparency
                    // Transparency cannot be changed on an open window.
                    windowManager.ReopenTaskbars();
                }
            }
            else if (e.PropertyName == nameof(Settings.LockTaskbar))
            {
                OnPropertyChanged(nameof(IsLocked));
                PeekDuringAutoHide();
                RecalculateSize();
            }
            else if (e.PropertyName == nameof(Settings.RowCount))
            {
                UpdateRows();
            }
            else if (e.PropertyName == nameof(Settings.TaskbarWidth))
            {
                PeekDuringAutoHide();
                RecalculateSize();
                UpdateParts();
            }
            else if (e.PropertyName == nameof(Settings.AutoHideTransparent))
            {
                PeekDuringAutoHide();
            }
            else if (e.PropertyName == nameof(Settings.AllowBlurBehind))
            {
                UpdateGlass();
            }
            else if (e.PropertyName == nameof(Settings.AllowAlternateMaximizedAppearance))
            {
                UpdateMaximizedWindowTimer();
            }
        }

        private void UpdateMaximizedWindowTimer()
        {
            if (AlternatesAppearanceWhenMaximized())
            {
                _maximizedWindowTimer?.Start();
            }
            else
            {
                _maximizedWindowTimer?.Stop();
                HasMaximizedWindow = false;
            }
        }

        private bool AlternatesAppearanceWhenMaximized()
        {
            return Settings.Instance.AllowAlternateMaximizedAppearance &&
                   ThemeResources.GetFlag("AlternatesAppearanceWhenMaximized");
        }

        public bool ShowsTask(ApplicationWindow window)
        {
            if (!window.ShowInTaskbar)
            {
                return false;
            }

            if (!Settings.Instance.ShowMultiMon || Settings.Instance.MultiMonMode == MultiMonOption.AllTaskbars)
            {
                return true;
            }

            if (Settings.Instance.MultiMonMode == MultiMonOption.SameAsWindowAndPrimary && Screen.Primary)
            {
                return true;
            }

            IntPtr hMonitor = window.HMonitor;
            if (Screen.Primary && !windowManager.IsValidHMonitor(hMonitor))
            {
                return true;
            }

            return hMonitor == Screen.HMonitor;
        }

        private bool IsAnyWindowMaximizedOnThisScreen()
        {
            foreach (ApplicationWindow window in _shellManager.Tasks.GroupedWindows)
            {
                if (window.ShowStyle == NativeMethods.WindowShowStyle.ShowMaximized && ShowsTask(window))
                {
                    return true;
                }
            }

            return false;
        }

        private void MaximizedWindowTimer_Tick(object sender, EventArgs e)
        {
            HasMaximizedWindow = IsAnyWindowMaximizedOnThisScreen();
        }

        #region AppBarWindow overrides
        protected override void OnSourceInitialized(object sender, EventArgs e)
        {
            base.OnSourceInitialized(sender, e);

            SetLayoutRounding();
            UpdateGlass();
            UpdateTrayPosition();
        }
            
        protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            base.WndProc(hwnd, msg, wParam, lParam, ref handled);

            if (msg == (int)NativeMethods.WM.SETTINGCHANGE && lParam != IntPtr.Zero && Marshal.PtrToStringAuto(lParam) == "Environment")
            {
                // Programs started from here get a copy of our environment variables, so keep them current
                EnvironmentRefresher.Refresh();
            }
            else if (msg == (int)NativeMethods.WM.SETTINGCHANGE && wParam == (IntPtr)NativeMethods.SPI.SETWORKAREA)
            {
                if (Settings.Instance.ShowMultiMon)
                {
                    windowManager.NotifyWorkAreaChange();
                }
            }
            else if ((msg == (int)NativeMethods.WM.SYSCOLORCHANGE || msg == (int)NativeMethods.WM.SETTINGCHANGE) &&
                Settings.Instance.Theme.StartsWith(DictionaryManager.THEME_DEFAULT))
            {
                handled = true;
                StartMenuTheme.MarkOutdated();

                // If the color scheme changes, re-apply the current theme to get updated colors.
                _dictionaryManager.QueueThemeRefresh();
            }
            else if (msg == (int)NativeMethods.WM.SYSCOLORCHANGE || msg == (int)NativeMethods.WM.SETTINGCHANGE)
            {
                StartMenuTheme.MarkOutdated();
            }

            return IntPtr.Zero;
        }

        protected override void CustomClosing()
        {
            if (!AllowClose)
            {
                return;
            }

            if (_maximizedWindowTimer != null)
            {
                _maximizedWindowTimer.Stop();
                _maximizedWindowTimer.Tick -= MaximizedWindowTimer_Tick;
                _maximizedWindowTimer = null;
            }

            EndDrag();
            QuickLaunchToolbar.Visibility = Visibility.Collapsed;

            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
            _startMenuMonitor.StartMenuVisibilityChanged -= StartMenuMonitor_StartMenuVisibilityChanged;
            _shellManager.TasksService.WindowActivated -= TasksService_WindowActivated;
        }

        protected override void SetScreenProperties(ScreenSetupReason reason)
        {
            // The displays may have other names now
            MonitorIdentifier.ClearCache();

            if (reason == ScreenSetupReason.DpiChange)
            {
                // DPI change is per-monitor, update ourselves
                UpdatePosition();
                SetLayoutRounding();
                return;
            }

            if (Settings.Instance.ShowMultiMon)
            {
                // Re-create RetroBar windows based on new screen setup
                windowManager.NotifyDisplayChange(reason);
            }
            else
            {
                // Update window as necessary
                base.SetScreenProperties(reason);
            }
        }

        protected override bool ShouldAllowAutoHide()
        {
            return (!_startMenuOpen || !Screen.Primary) && _openMenus < 1 && base.ShouldAllowAutoHide();
        }

        protected override void OnAutoHideAnimationBegin(bool isHiding)
        {
            base.OnAutoHideAnimationBegin(isHiding);

            // Prevent focus indicators and tooltips while hidden
            ResetControlFocus();

            if (!isHiding && Opacity < 1)
            {
                Opacity = 1;
                OnPropertyChanged(nameof(Opacity));
            }
            if (!isHiding)
            {
                StartButton?.UpdateFloatingStartVisible(true);
            }
        }

        protected override void OnAutoHideAnimationComplete(bool isHiding)
        {
            base.OnAutoHideAnimationComplete(isHiding);

            if (!isHiding)
            {
                RefreshGlass();
            }

            if (isHiding && Settings.Instance.AutoHideTransparent && AllowsTransparency && AllowAutoHide)
            {
                Opacity = 0.004;
                OnPropertyChanged(nameof(Opacity));
            }
            if (isHiding && AllowAutoHide)
            {
                StartButton?.UpdateFloatingStartVisible(false);
            }
        }
        
        protected override void OnFullScreenEnter(FullScreenApp app)
        {
            base.OnFullScreenEnter(app);
            StartButton?.UpdateFloatingStartTopmost(false);
        }

        protected override void OnFullScreenLeave()
        {
            base.OnFullScreenLeave();
            StartButton?.UpdateFloatingStartTopmost(true);
        }
        #endregion

        #region Taskbar events
        private void Taskbar_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DpiScale))
            {
                OnPropertyChanged(nameof(IsScaled));
            }
        }

        private void Taskbar_OnLocationChanged(object sender, EventArgs e)
        {
            UpdateTrayPosition();
            StartButton?.UpdateFloatingStartCoordinates();
        }

        private void Taskbar_OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateTrayPosition();
            StartButton?.UpdateFloatingStartCoordinates();
        }

        private void Taskbar_Deactivated(object sender, EventArgs e)
        {
            if (AppBarMode != AppBarMode.AutoHide)
            {
                // Prevent focus indicators and tooltips while not the active window
                // When auto-hide is enabled, this is performed by auto-hide events instead
                ResetControlFocus();
            }
        }
        #endregion

        #region Context menu
        private void ContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            if (_updater.IsUpdateAvailable)
            {
                UpdateAvailableMenuItem.Visibility = Visibility.Visible;
            }

            bool isShiftPressed = NativeMethods.GetAsyncKeyState((int)System.Windows.Forms.Keys.ShiftKey) < 0;
            RestartMenuItem.Visibility = isShiftPressed && Settings.Instance.ShowExitMenuItem ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SetTimeMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            ShellHelper.StartProcess("timedate.cpl");
        }

        private void CustomizeNotificationsMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            CustomizeNotifications();
        }

        internal void CustomizeNotifications()
        {
            PropertiesWindow propWindow = PropertiesWindow.Open(_shellManager.NotificationArea, _dictionaryManager, Screen, DpiScale, Orientation == Orientation.Horizontal ? DesiredHeight : DesiredWidth);
            propWindow.OpenCustomizeNotifications();
        }

        private void TaskManagerMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            ShellHelper.StartTaskManager();
        }

        private void UpdateAvailableMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = _updater.DownloadUrl,
                UseShellExecute = true
            };

            using Process process = Process.Start(psi);
        }

        private void PropertiesMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            PropertiesWindow.Open(_shellManager.NotificationArea, _dictionaryManager, Screen, DpiScale, Orientation == Orientation.Horizontal ? DesiredHeight : DesiredWidth);
        }

        private void ExitMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            ((App)Application.Current).ExitGracefully();
        }

        private void RestartMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ((App)Application.Current).RestartApp();
        }
        #endregion

        private void RecalculateSize(bool performResize = true)
        {
            _unlockedMargin = Settings.Instance.TaskbarScale * (Application.Current.FindResource("TaskbarUnlockedSize") as double? ?? 0);
            DesiredRowHeight = Settings.Instance.TaskbarScale * (Application.Current.FindResource("TaskbarRowHeight") as double? ?? 0);
            double newWidth = (Settings.Instance.TaskbarScale * (Application.Current.FindResource("TaskbarWidth") as double? ?? 0)) + DesiredRowHeight * (Settings.Instance.TaskbarWidth - 1);
            double newHeight = (Settings.Instance.TaskbarScale * (Application.Current.FindResource("TaskbarHeight") as double? ?? 0)) + DesiredRowHeight * (Rows - 1);

            if (AppBarMode == AppBarMode.AutoHide || !Settings.Instance.LockTaskbar)
            {
                newHeight += _unlockedMargin;
                newWidth += _unlockedMargin;
            }

            bool heightChanged = newHeight != DesiredHeight;
            bool widthChanged = newWidth != DesiredWidth;

            DesiredHeight = newHeight;
            DesiredWidth = newWidth;

            if (!performResize)
            {
                return;
            }

            if ((Orientation == Orientation.Horizontal && heightChanged) || (Orientation == Orientation.Vertical && widthChanged))
            {
                UpdatePosition();
            }
        }

        private void ResetControlFocus()
        {
            FocusDummyButton.MoveFocus(new TraversalRequest(FocusNavigationDirection.Left));
        }

        private void SetLayoutRounding()
        {
            // Layout rounding causes incorrect sizing on non-integer scales
            UseLayoutRounding = DpiScale % 1 == 0;
        }

        public void SetStartMenuOpen(bool isOpen)
        {
            bool currentAutoHide = AllowAutoHide;
            _startMenuOpen = isOpen;

            if (AllowAutoHide != currentAutoHide)
            {
                OnPropertyChanged(nameof(AllowAutoHide));
            }
        }

        public void SetTrayHost()
        {
            _shellManager.NotificationArea.SetTrayHostSizeData(new TrayHostSizeData
            {
                edge = (NativeMethods.ABEdge)AppBarEdge,
                rc = WindowRect
            });
        }

        public void AddOpenMenu()
        {
            bool currentAutoHide = AllowAutoHide;
            _openMenus++;

            if (AllowAutoHide != currentAutoHide)
            {
                OnPropertyChanged(nameof(AllowAutoHide));
            }
        }

        public void RemoveOpenMenu()
        {
            bool currentAutoHide = AllowAutoHide;
            _openMenus--;

            if (AllowAutoHide != currentAutoHide)
            {
                OnPropertyChanged(nameof(AllowAutoHide));
            }
        }

        /// <summary>
        /// Raised when this taskbar was given another display, or its display changed.
        /// </summary>
        public event EventHandler ScreenUpdated;

        public void OnScreenUpdated()
        {
            // This display may have become the main one, or no longer be it
            MonitorIdentifier.ClearCache();
            UpdateRows();
            UpdateTrayPosition();
            ScreenUpdated?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Call when the owner of an open context menu goes away, such as the button of a window that closes.
        /// The app bar is then never told that the menu closed, and would not hide automatically anymore.
        /// </summary>
        public void OnContextMenuAbandoned()
        {
            FieldInfo field = typeof(AppBarWindow).GetField("_isContextMenuOpen", BindingFlags.Instance | BindingFlags.NonPublic);

            if (field?.GetValue(this) is not true)
            {
                return;
            }

            bool currentAutoHide = AllowAutoHide;
            field.SetValue(this, false);

            if (AllowAutoHide != currentAutoHide)
            {
                OnPropertyChanged(nameof(AllowAutoHide));
            }
        }

        private void UpdateTrayPosition()
        {
            if (Screen.Primary)
            {
                SetTrayHost();
            }
        }

        private void UpdateRows()
        {
            PeekDuringAutoHide();
            RecalculateSize();
            OnPropertyChanged(nameof(Rows));
            UpdateParts();
        }

        /// <summary>
        /// Shows, hides and places the parts that can differ for each display.
        /// </summary>
        private void UpdateParts()
        {
            DisplaySettings display = Settings.Instance.GetDisplay(Screen);
            bool showsIcons = display?.ShowNotifyIcons ?? true;
            bool showsClock = display?.ShowClock ?? Settings.Instance.ShowClock;

            StartButton.Visibility = GetVisibility(display?.ShowStartButton ?? (Screen.Primary || Settings.Instance.ShowStartButtonMultiMon));
            QuickLaunchToolbar.Visibility = GetVisibility(ShowsQuickLaunch);
            TrayIcons.Visibility = GetVisibility(showsIcons);
            TrayClock.IsShown = showsClock;
            Tray.Visibility = GetVisibility(showsIcons || showsClock);
            PlaceQuickLaunch();
        }

        private static Visibility GetVisibility(bool isVisible)
        {
            return isVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PlaceQuickLaunch()
        {
            bool isHorizontal = Orientation == Orientation.Horizontal;
            bool hasRow = HasQuickLaunchRow;
            bool isAtEnd = !hasRow && Settings.Instance.QuickLaunchPosition == QuickLaunchPositionOption.End;
            DockPanel panel = hasRow ? TaskParts : Parts;
            Dock dock;

            if (hasRow)
            {
                bool isAtEdge = Settings.Instance.QuickLaunchPosition == QuickLaunchPositionOption.RowAtEdge;
                // Left and right are the other way around in languages that are read from right to left
                bool isFirst = ((AppBarEdge is AppBarEdge.Top or AppBarEdge.Left) == isAtEdge) != (!isHorizontal && FlowDirection == FlowDirection.RightToLeft);
                dock = isHorizontal ? (isFirst ? Dock.Top : Dock.Bottom) : (isFirst ? Dock.Left : Dock.Right);
            }
            else
            {
                dock = isHorizontal ? (isAtEnd ? Dock.Right : Dock.Left) : (isAtEnd ? Dock.Bottom : Dock.Top);
            }

            // What comes first in the panel is the closest to its edge. The task buttons are last, and get the space that is left.
            UIElement after = hasRow || isAtEnd ? null : StartButton;
            int index = after != null ? panel.Children.IndexOf(after) + 1 : panel.Children.Count - 1;

            if (QuickLaunchToolbar.Parent != panel || panel.Children.IndexOf(QuickLaunchToolbar) != (after != null ? index : index - 1))
            {
                // This loads the icons again, so only when needed
                ((DockPanel)QuickLaunchToolbar.Parent).Children.Remove(QuickLaunchToolbar);
                panel.Children.Insert(after != null ? panel.Children.IndexOf(after) + 1 : panel.Children.Count - 1, QuickLaunchToolbar);
            }

            DockPanel.SetDock(QuickLaunchToolbar, dock);
            // The size without the scale, because the whole content is scaled
            double rowSize = DesiredRowHeight / Settings.Instance.TaskbarScale;
            QuickLaunchToolbar.Height = hasRow && isHorizontal ? rowSize : double.NaN;
            QuickLaunchToolbar.Width = hasRow && !isHorizontal ? rowSize : double.NaN;
            QuickLaunchToolbar.Rows = !isHorizontal ? 0 : hasRow ? 1 : Rows;
            OnPropertyChanged(nameof(TaskRows));
        }

        public void ResizeQuickLaunch(double change)
        {
            // Otherwise it is not next to the edge that is dragged
            if (!IsLocked && Settings.Instance.QuickLaunchPosition == QuickLaunchPositionOption.Start)
            {
                QuickLaunchToolbar.ResizeBy(change);
            }
        }

        private bool HasFullScreenApp()
        {
            foreach (var app in _fullScreenHelper.FullScreenApps)
            {
                if (app.screen.DeviceName == Screen.DeviceName || app.screen.IsVirtualScreen)
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateGlass()
        {
            SetBlur(AllowsBlur());
            RefreshGlass();
        }

        /// <summary>
        /// Uses the kind of blur that the theme asks for, since the app bar itself only knows one.
        /// </summary>
        private void RefreshGlass()
        {
            bool isHidden = AppBarMode == AppBarMode.AutoHide && AllowAutoHide;

            if (AllowsTransparency && Handle != IntPtr.Zero && AllowsBlur() && !isHidden)
            {
                GlassHelper.SetBlur(Handle, true);
            }
        }

        private bool AllowsBlur()
        {
            return Settings.Instance.AllowBlurBehind &&
                   ThemeResources.GetFlag("AllowsTransparency");
        }

        #region Unlocked taskbar drag
        private void Taskbar_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Without having the mouse, there would be no way to know when to stop
            if (IsLocked || !CaptureMouse())
            {
                return;
            }

            _dragStart = System.Windows.Forms.Cursor.Position;
            _isResizing = IsMouseInResizeArea();
            _isMoving = false;
            _edgeBeforeDrag = Settings.Instance.Edge;
            _rowsBeforeDrag = Rows;
            _widthBeforeDrag = Settings.Instance.TaskbarWidth;
        }

        private void Taskbar_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            EndDrag();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);

            // This is also raised for everything in the taskbar
            if (e.OriginalSource == this)
            {
                EndDrag();
            }
        }

        private void EndDrag()
        {
            if (_dragStart != null)
            {
                _dragStart = null;
                _isResizing = false;
                ReleaseMouseCapture();
            }
        }

        private void CancelDrag()
        {
            EndDrag();
            Settings.Instance.Edge = _edgeBeforeDrag;
            Rows = _rowsBeforeDrag;
            Settings.Instance.TaskbarWidth = _widthBeforeDrag;
        }

        private void Taskbar_MouseMove(object sender, MouseEventArgs e)
        {
            // Show resize cursor for resizable taskbars
            if (_isResizing || (_dragStart == null && IsMouseInResizeArea()))
            {
                Cursor = Orientation == Orientation.Horizontal ? Cursors.SizeNS : Cursors.SizeWE;
            }
            else
            {
                Cursor = Cursors.Arrow;
            }

            if (_dragStart is not System.Drawing.Point start)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndDrag();
                return;
            }

            if (NativeMethods.GetAsyncKeyState((int)System.Windows.Forms.Keys.Escape) < 0)
            {
                CancelDrag();
                return;
            }

            System.Drawing.Point mouse = System.Windows.Forms.Cursor.Position;

            if (_isResizing)
            {
                Resize(mouse);
                return;
            }

            // A click near a corner should not move the taskbar
            _isMoving = _isMoving || Math.Abs(mouse.X - start.X) > SystemParameters.MinimumHorizontalDragDistance * DpiScale ||
                Math.Abs(mouse.Y - start.Y) > SystemParameters.MinimumVerticalDragDistance * DpiScale;

            if (_isMoving)
            {
                // Does nothing if it is the same
                Settings.Instance.Edge = DragCoordsToScreenEdge(mouse.X, mouse.Y);
            }
        }

        /// <summary>
        /// Gives the taskbar the size that is the closest to the mouse.
        /// </summary>
        private void Resize(System.Drawing.Point mouse)
        {
            double step = DesiredRowHeight * DpiScale;

            if (step <= 0)
            {
                return;
            }

            if (Orientation == Orientation.Horizontal)
            {
                int size = AppBarEdge == AppBarEdge.Bottom ? Screen.Bounds.Bottom - mouse.Y : mouse.Y - Screen.Bounds.Top;
                double oneRow = (DesiredHeight * DpiScale) - (step * (Rows - 1));
                Rows = Math.Clamp(1 + (int)Math.Round((size - oneRow) / step), 1, Settings.Instance.RowLimit);
            }
            else
            {
                int size = AppBarEdge == AppBarEdge.Right ? Screen.Bounds.Right - mouse.X : mouse.X - Screen.Bounds.Left;
                double smallest = (DesiredWidth * DpiScale) - (step * (Settings.Instance.TaskbarWidth - 1));
                Settings.Instance.TaskbarWidth = Math.Clamp(1 + (int)Math.Round((size - smallest) / step), 1, Settings.Instance.TaskbarWidthLimit);
            }
        }

        private AppBarEdge DragCoordsToScreenEdge(int x, int y)
        {
            // The areas of the screen which determine the dragged-to edge are divided in an X.
            // To determine the edge, split the screen into quadrants, and then split the quadrants diagonally, alternating.
            double relativeX = ((double)x - Screen.Bounds.Left) / Screen.Bounds.Width;
            double relativeY = ((double)y - Screen.Bounds.Top) / Screen.Bounds.Height;

            // We will use the relative coordinates to form quadrants
            // Determine the edge based on the quadrant

            if (relativeX < 0.5 && relativeY < 0.5)
            {
                // top-left quadrant
                if (relativeX >= relativeY)
                {
                    return AppBarEdge.Top;
                }
                else
                {
                    return AppBarEdge.Left;
                }
            }
            else if (relativeX >= 0.5 && relativeY < 0.5)
            {
                // top-right quadrant
                // adjust relativeX to the same base as relativeY
                relativeX -= 0.5;

                if (relativeX + relativeY < 0.5)
                {
                    return AppBarEdge.Top;
                }
                else
                {
                    return AppBarEdge.Right;
                }
            }
            else if (relativeX < 0.5 && relativeY >= 0.5)
            {
                // bottom-left quadrant
                // adjust relativeY to the same base as relativeX
                relativeY -= 0.5;

                if (relativeX + relativeY < 0.5)
                {
                    return AppBarEdge.Left;
                }
                else
                {
                    return AppBarEdge.Bottom;
                }
            }
            else
            {
                // bottom-right quadrant
                if (relativeX >= relativeY)
                {
                    return AppBarEdge.Right;
                }
                else
                {
                    return AppBarEdge.Bottom;
                }
            }
        }

        private bool IsMouseInResizeArea()
        {
            if (IsLocked) return false;

            int resizeRegionSize = (int)((_unlockedMargin > 0 ? _unlockedMargin : SystemParameters.MinimumVerticalDragDistance * Settings.Instance.TaskbarScale) * DpiScale);
            int mouseX = System.Windows.Forms.Cursor.Position.X;
            int mouseY = System.Windows.Forms.Cursor.Position.Y;

            if (AppBarEdge == AppBarEdge.Bottom && mouseY <= (int)(Top * DpiScale) + resizeRegionSize)
            {
                return true;
            }
            else if (AppBarEdge == AppBarEdge.Top && mouseY >= (int)((Top + Height) * DpiScale) - resizeRegionSize)
            {
                return true;
            }
            else if (AppBarEdge == AppBarEdge.Left && mouseX >= (int)((Left + Width) * DpiScale) - resizeRegionSize)
            {
                return true;
            }
            else if (AppBarEdge == AppBarEdge.Right && mouseX <= (int)(Left * DpiScale) + resizeRegionSize)
            {
                return true;
            }

            return false;
        }
        #endregion
    }
}
