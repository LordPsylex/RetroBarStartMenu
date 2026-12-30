using ManagedShell.AppBar;
using ManagedShell.Interop;
using ManagedShell.WindowsTray;
using RetroBar.Extensions;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Tray = ManagedShell.WindowsTray;

namespace RetroBar.Controls
{
    /// <summary>
    /// Interaction logic for NotifyIconList.xaml
    /// </summary>
    public partial class NotifyIconList : UserControl
    {
        // The space for each icon in the flyout
        public const double FlyoutIconSize = 32;
        private const double FlyoutGap = 4;

        private bool _isLoaded;
        private ListCollectionView flyoutView;
        private Taskbar flyoutTaskbar;
        private ObservableCollection<Tray.NotifyIcon> promotedIcons = new ObservableCollection<Tray.NotifyIcon>();
        private NotifyIconDragHandler dragHandler;
        private DispatcherTimer openFlyoutTimer;
        private ListCollectionView collectionView;
        private LowLevelMouseHook outsideClickHook;
        private bool isOutsideClick;

        public static DependencyProperty NotificationAreaProperty = DependencyProperty.Register(nameof(NotificationArea), typeof(NotificationArea), typeof(NotifyIconList), new PropertyMetadata(NotificationAreaChangedCallback));

        public NotificationArea NotificationArea
        {
            get { return (NotificationArea)GetValue(NotificationAreaProperty); }
            set { SetValue(NotificationAreaProperty, value); }
        }

        public NotifyIconList()
        {
            InitializeComponent();

            NotifyIconToggleButton.Checked += (sender, e) =>
            {
                StartOutsideClickHook();
                OpenFlyout();
            };
            NotifyIconToggleButton.Unchecked += (sender, e) =>
            {
                StopOutsideClickHook();
                CloseFlyout();
            };
            Flyout.CustomPopupPlacementCallback = PlaceFlyout;
        }

        #region Collapse on outside click
        /// <summary>
        /// Watches for clicks anywhere on screen. Only needed while the icons are expanded.
        /// </summary>
        private void StartOutsideClickHook()
        {
            if (outsideClickHook != null)
            {
                return;
            }

            isOutsideClick = false;
            outsideClickHook = new LowLevelMouseHook();
            outsideClickHook.LowLevelMouseEvent += OutsideClickHook_LowLevelMouseEvent;
            outsideClickHook.Initialize();
        }

        private void StopOutsideClickHook()
        {
            if (outsideClickHook == null)
            {
                return;
            }

            outsideClickHook.LowLevelMouseEvent -= OutsideClickHook_LowLevelMouseEvent;
            outsideClickHook.Dispose();
            outsideClickHook = null;
        }

        private void OutsideClickHook_LowLevelMouseEvent(object sender, LowLevelMouseHook.LowLevelMouseEventArgs e)
        {
            switch (e.Message)
            {
                case NativeMethods.WM.LBUTTONDOWN:
                case NativeMethods.WM.RBUTTONDOWN:
                case NativeMethods.WM.MBUTTONDOWN:
                    isOutsideClick = !IsPointInList(e.HookStruct.pt.X, e.HookStruct.pt.Y);
                    break;
                case NativeMethods.WM.LBUTTONUP:
                case NativeMethods.WM.RBUTTONUP:
                case NativeMethods.WM.MBUTTONUP:
                    // Dropping an icon is not a click, so the box stays open for the next one
                    if (isOutsideClick && NotifyIconDragHandler.DraggedIcon == null)
                    {
                        // Collapsing moves the task buttons, so wait until the click has reached whatever was clicked.
                        isOutsideClick = false;
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(CollapseIcons));
                    }
                    break;
            }
        }

        private bool IsPointInList(int x, int y)
        {
            // Some themes place the toggle button partly outside of this control, so check it separately.
            Point point = new Point(x, y);

            if (Flyout.IsOpen)
            {
                return FlyoutFrame.ContainsScreenPoint(point) || NotifyIconToggleButton.ContainsScreenPoint(point);
            }

            return this.ContainsScreenPoint(point) || NotifyIconToggleButton.ContainsScreenPoint(point);
        }

        private void CollapseIcons()
        {
            if (NotifyIconToggleButton.IsChecked != true)
            {
                return;
            }

            NotifyIconToggleButton.IsChecked = false;
            collectionView?.Refresh();
        }
        #endregion

        #region Flyout
        /// <summary>
        /// Whether hidden icons show in a box, instead of on the taskbar.
        /// </summary>
        private static bool UsesFlyout => ThemeResources.GetFlag("TrayUsesFlyout");

        private void OpenFlyout()
        {
            if (!UsesFlyout || NotificationArea == null || Flyout.IsOpen)
            {
                return;
            }

            flyoutView = CreateIconView(icon => icon is Tray.NotifyIcon notifyIcon && !notifyIcon.IsPinned && !notifyIcon.IsHidden && notifyIcon.GetBehavior() != NotifyIconBehavior.Remove);

            // About as many rows as columns, but not too narrow for what is below the icons
            int columns = Math.Clamp((int)Math.Ceiling(Math.Sqrt(flyoutView.Count)), 3, 6);
            FlyoutIcons.Width = columns * FlyoutIconSize;
            flyoutTaskbar = Window.GetWindow(this) as Taskbar;
            // Keeps a taskbar that hides by itself in view
            flyoutTaskbar?.AddOpenMenu();
            FlyoutIcons.Tag = flyoutTaskbar;
            FlyoutIcons.Resources["NotifyIcon"] = TryFindResource("TrayFlyoutIcon");
            FlyoutIcons.ItemsSource = flyoutView;
            Flyout.IsOpen = true;
        }

        private void CloseFlyout()
        {
            Flyout.IsOpen = false;

            if (flyoutView != null)
            {
                FlyoutIcons.ItemsSource = null;
                flyoutView.Release();
                flyoutView = null;
                flyoutTaskbar?.RemoveOpenMenu();
                flyoutTaskbar = null;
            }
        }

        /// <summary>
        /// Places the flyout next to the taskbar, with the arrow at its center. Windows keeps it on the display.
        /// </summary>
        private CustomPopupPlacement[] PlaceFlyout(Size popupSize, Size targetSize, Point offset)
        {
            Window window = Window.GetWindow(this);

            if (window == null)
            {
                return new[] { new CustomPopupPlacement(new Point(0, -popupSize.Height), PopupPrimaryAxis.Horizontal) };
            }

            // The sizes that we get are in pixels
            DpiScale scale = VisualTreeHelper.GetDpi(this);
            Point target = NotifyIconToggleButton.TranslatePoint(new Point(0, 0), window);
            double targetX = target.X * scale.DpiScaleX;
            double targetY = target.Y * scale.DpiScaleY;
            double gap = FlyoutGap * scale.DpiScaleY;
            double centerX = (targetSize.Width - popupSize.Width) / 2;
            double centerY = (targetSize.Height - popupSize.Height) / 2;

            Point position = Settings.Instance.Edge switch
            {
                AppBarEdge.Top => new Point(centerX, (window.ActualHeight * scale.DpiScaleY) - targetY + gap),
                AppBarEdge.Left => new Point((window.ActualWidth * scale.DpiScaleX) - targetX + gap, centerY),
                AppBarEdge.Right => new Point(-targetX - popupSize.Width - gap, centerY),
                _ => new Point(centerX, -targetY - popupSize.Height - gap)
            };

            return new[] { new CustomPopupPlacement(position, PopupPrimaryAxis.Horizontal) };
        }

        private void Flyout_Opened(object sender, EventArgs e)
        {
            // Keeps it above the taskbar
            if (PresentationSource.FromVisual(FlyoutFrame) is HwndSource flyoutSource && PresentationSource.FromVisual(this) is HwndSource taskbarSource)
            {
                NativeMethods.SetWindowLongPtr(flyoutSource.Handle, NativeMethods.WindowLongFlags.GWLP_HWNDPARENT, taskbarSource.Handle);
            }
        }

        private void FlyoutFrame_MouseRightButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // Prevent taskbar context menu from appearing
            e.Handled = true;
        }

        private void Customize_OnClick(object sender, RoutedEventArgs e)
        {
            Taskbar taskbar = Window.GetWindow(this) as Taskbar;
            CollapseIcons();
            taskbar?.CustomizeNotifications();
        }
        #endregion

        private bool IsCollapsed()
        {
            return Settings.Instance.CollapseNotifyIcons && (NotifyIconToggleButton.IsChecked != true || UsesFlyout);
        }

        /// <summary>
        /// Creates a list of the icons that stays up to date by itself.
        /// </summary>
        private ListCollectionView CreateIconView(Predicate<object> filter)
        {
            ListCollectionView view = new ListCollectionView(NotificationArea.TrayIcons)
            {
                CustomSort = new NotifyIconComparer(this),
                Filter = filter,
                IsLiveFiltering = true
            };
            view.LiveFilteringProperties.Add("IsHidden");
            view.LiveFilteringProperties.Add("IsPinned");
            return view;
        }

        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.CollapseNotifyIcons))
            {
                if (Settings.Instance.CollapseNotifyIcons)
                {
                    SetToggleVisibility();
                }
                else
                {
                    NotifyIconToggleButton.IsChecked = false;
                    NotifyIconToggleButton.Visibility = Visibility.Collapsed;
                }
                collectionView?.Refresh();
            }
            else if (e.PropertyName == nameof(Settings.Theme))
            {
                // The next theme may show the hidden icons in another way
                CollapseIcons();
            }
            else if (e.PropertyName == nameof(Settings.InvertIconsMode) || e.PropertyName == nameof(Settings.InvertNotifyIcons) || e.PropertyName == nameof(Settings.NotifyIconOrder))
            {
                // Reload icons
                collectionView?.Refresh();
                flyoutView?.Refresh();
            }
        }

        private void SetNotificationAreaCollections()
        {
            if (!_isLoaded && NotificationArea != null)
            {
                NotificationArea.NotificationBalloonShown += NotificationArea_NotificationBalloonShown;
                NotificationArea.TrayIcons.CollectionChanged += TrayIcons_CollectionChanged;
                NotificationArea.UnpinnedIcons.CollectionChanged += UnpinnedIcons_CollectionChanged;
                NotificationArea.UnpinnedIcons.Filter = UnpinnedNotifyIcons_Filter;
                Settings.Instance.PropertyChanged += Settings_PropertyChanged;

                collectionView = CreateIconView(NotifyIcons_Filter);
                NotifyIcons.ItemsSource = collectionView;

                if (Settings.Instance.CollapseNotifyIcons)
                {
                    SetToggleVisibility();
                }

                _isLoaded = true;
            }
        }

        private static void NotificationAreaChangedCallback(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is NotifyIconList notifyIconList && e.OldValue == null && e.NewValue != null)
            {
                notifyIconList.SetNotificationAreaCollections();
            }
        }

        private bool NotifyIcons_Filter(object icon)
        {
            if (icon is Tray.NotifyIcon notifyIcon)
            {
                return (!IsCollapsed() || notifyIcon.IsPinned)
                    && !notifyIcon.IsHidden
                    && notifyIcon.GetBehavior() != NotifyIconBehavior.Remove;
            }
            return false;
        }

        private static bool UnpinnedNotifyIcons_Filter(object obj)
        {
            // This filter is used when we check if the toggle should hide
            if (obj is Tray.NotifyIcon notifyIcon)
            {
                return !notifyIcon.IsPinned && !notifyIcon.IsHidden && notifyIcon.GetBehavior() != NotifyIconBehavior.Remove;
            }

            return true;
        }

        private void NotificationArea_NotificationBalloonShown(object sender, NotificationBalloonEventArgs e)
        {
            // This is used to promote unpinned icons to show when the tray is collapsed.

            if (NotificationArea == null)
            {
                return;
            }

            Tray.NotifyIcon notifyIcon = e.Balloon.NotifyIcon;

            if (NotificationArea.PinnedIcons.Contains(notifyIcon))
            {
                // Do not promote pinned icons (they're already there!)
                return;
            }

            if (notifyIcon.GetBehavior() != NotifyIconBehavior.HideWhenInactive)
            {
                // Do not promote icons that are always hidden
                return;
            }

            if (promotedIcons.Contains(notifyIcon))
            {
                // Do not duplicate promoted icons
                return;
            }

            notifyIcon.IsPinned = true;
            promotedIcons.Add(notifyIcon);

            DispatcherTimer unpromoteTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(e.Balloon.Timeout + 500) // Keep it around for a few ms for the animation to complete
            };
            unpromoteTimer.Tick += (object sender, EventArgs e) =>
            {
                if (promotedIcons.Contains(notifyIcon))
                {
                    if (notifyIcon.GetBehavior() != NotifyIconBehavior.AlwaysShow)
                    {
                        // Don't unpin if settings were changed to always show
                        notifyIcon.IsPinned = false;
                    }
                    promotedIcons.Remove(notifyIcon);
                }
                unpromoteTimer.Stop();
            };
            unpromoteTimer.Start();
        }

        private void NotifyIconList_Loaded(object sender, RoutedEventArgs e)
        {
            SetNotificationAreaCollections();

            // Set up drag/drop handlers
            if (dragHandler == null)
            {
                dragHandler = new NotifyIconDragHandler(this);
                SetDragDropHandlers(NotifyIcons, false);
                SetDragDropHandlers(FlyoutIcons, true);
            }
        }

        private void NotifyIconList_OnUnloaded(object sender, RoutedEventArgs e)
        {
            StopOutsideClickHook();
            openFlyoutTimer?.Stop();
            CloseFlyout();

            if (!_isLoaded)
            {
                return;
            }

            if (NotificationArea != null)
            {
                NotificationArea.NotificationBalloonShown -= NotificationArea_NotificationBalloonShown;
                NotificationArea.TrayIcons.CollectionChanged -= TrayIcons_CollectionChanged;
                NotificationArea.UnpinnedIcons.CollectionChanged -= UnpinnedIcons_CollectionChanged;
                Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
            }

            if (collectionView != null)
            {
                NotifyIcons.ItemsSource = null;
                collectionView.Release();
                collectionView = null;
            }

            _isLoaded = false;
        }

        private void TrayIcons_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Add)
            {
                return;
            }

            foreach (Tray.NotifyIcon icon in e.NewItems)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    // ManagedShell doesn't recognize programs that have moved to another folder in an update
                    if (!icon.IsPinned && icon.GetBehavior() == NotifyIconBehavior.AlwaysShow)
                    {
                        icon.Pin();
                    }
                }));
            }
        }

        private void UnpinnedIcons_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            SetToggleVisibility();
        }

        private void NotifyIconToggleButton_OnClick(object sender, RoutedEventArgs e)
        {
            collectionView?.Refresh();
        }

        private void SetToggleVisibility()
        {
            if (!Settings.Instance.CollapseNotifyIcons || NotificationArea == null) return;

            if (NotificationArea.UnpinnedIcons.IsEmpty && !IsDragTarget())
            {
                NotifyIconToggleButton.Visibility = Visibility.Collapsed;

                if (NotifyIconToggleButton.IsChecked == true)
                {
                    NotifyIconToggleButton.IsChecked = false;
                }
            }
            else
            {
                NotifyIconToggleButton.Visibility = Visibility.Visible;
            }
        }

        #region Dragging icons
        private void SetDragDropHandlers(ItemsControl icons, bool isFlyout)
        {
            GongSolutions.Wpf.DragDrop.DragDrop.SetDragHandler(icons, dragHandler);
            GongSolutions.Wpf.DragDrop.DragDrop.SetDropHandler(icons, new NotifyIconDropHandler(this, isFlyout));
            GongSolutions.Wpf.DragDrop.DragDrop.SetRootElementFinder(icons, dragHandler);
        }

        /// <summary>
        /// Whether an icon is being dragged that could go into the box, so that there has to be a way into it.
        /// </summary>
        private static bool IsDragTarget()
        {
            return UsesFlyout && NotifyIconDragHandler.DraggedIcon != null;
        }

        public void IconDragStarted()
        {
            // Without hidden icons there is no arrow, but the first one has to get there somehow
            SetToggleVisibility();
        }

        public void IconDragFinished()
        {
            openFlyoutTimer?.Stop();

            // After the icon has moved
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(SetToggleVisibility));
        }

        private void NotifyIconToggleButton_DragEnter(object sender, DragEventArgs e)
        {
            NotifyIconToggleButton_DragOver(sender, e);

            if (!IsDragTarget() || NotifyIconToggleButton.IsChecked == true)
            {
                return;
            }

            if (openFlyoutTimer == null)
            {
                openFlyoutTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                openFlyoutTimer.Tick += (_, _) =>
                {
                    openFlyoutTimer.Stop();

                    if (IsDragTarget())
                    {
                        NotifyIconToggleButton.IsChecked = true;
                    }
                };
            }

            openFlyoutTimer.Start();
        }

        private void NotifyIconToggleButton_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = IsDragTarget() ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void NotifyIconToggleButton_DragLeave(object sender, DragEventArgs e)
        {
            openFlyoutTimer?.Stop();
        }

        private void NotifyIconToggleButton_Drop(object sender, DragEventArgs e)
        {
            openFlyoutTimer?.Stop();
            e.Handled = true;

            if (IsDragTarget())
            {
                DropIcon(NotifyIconDragHandler.DraggedIcon, -1, true);
            }
        }

        /// <summary>
        /// Moves an icon to a place on the taskbar or in the box for hidden icons.
        /// </summary>
        /// <param name="index">The place among the icons there, or -1 if it doesn't matter.</param>
        public void DropIcon(Tray.NotifyIcon icon, int index, bool toFlyout)
        {
            // Moving the last icon out of the box closes it, which can't be done while Windows is still busy with the drop
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (NotificationArea == null)
                {
                    return;
                }

                if (index >= 0)
                {
                    UpdateIconOrder(icon, index, toFlyout ? flyoutView : collectionView);
                }

                if (toFlyout && icon.IsPinned)
                {
                    promotedIcons.Remove(icon);
                    icon.SetBehavior(icon.GetBehavior() == NotifyIconBehavior.AlwaysHide ? NotifyIconBehavior.AlwaysHide : NotifyIconBehavior.HideWhenInactive);
                }
                else if (!toFlyout && !icon.IsPinned && IsCollapsed())
                {
                    icon.SetBehavior(NotifyIconBehavior.AlwaysShow);
                }
            }));
        }
        #endregion

        private void UpdateIconOrder(Tray.NotifyIcon draggedIcon, int insertIndex, ListCollectionView view)
        {
            if (view == null) return;

            // Do not save temporary promoted icons
            bool skipPromoted = view == collectionView && IsCollapsed();
            bool IsSkipped(Tray.NotifyIcon icon) => icon == draggedIcon || (skipPromoted && promotedIcons.Contains(icon));

            var visibleIcons = view.Cast<Tray.NotifyIcon>().ToList();
            int newIndex = visibleIcons.Take(insertIndex).Count(icon => !IsSkipped(icon));

            visibleIcons.RemoveAll(IsSkipped);
            visibleIcons.Insert(newIndex, draggedIcon);

            // Never overwrite the list to prevent clearing out settings for non-visible icons
            var oldOrder = Settings.Instance.NotifyIconOrder ?? new List<string>();
            var result = new List<string>();
            int replaceIndex = 0;
            
            foreach (var id in oldOrder)
            {
                if (visibleIcons.Find(i => i.IsEqualByIdentifier(id)) != null)
                {
                    if (replaceIndex < visibleIcons.Count)
                    {
                        result.Add(visibleIcons[replaceIndex++].Identifier);
                    }
                }
                else
                {
                    result.Add(id);
                }
            }

            while (replaceIndex < visibleIcons.Count)
            {
                result.Add(visibleIcons[replaceIndex++].Identifier);
            }

            Settings.Instance.NotifyIconOrder = result;
        }

        public class NotifyIconComparer : System.Collections.IComparer
        {
            private NotifyIconList _host;

            public NotifyIconComparer(NotifyIconList host)
            {
                _host = host;
            }

            public int Compare(object x, object y)
            {
                if (x is Tray.NotifyIcon xIcon && y is Tray.NotifyIcon yIcon && Settings.Instance.NotifyIconOrder is List<string> setting)
                {
                    if (_host.IsCollapsed())
                    {
                        bool xPromoted = _host.promotedIcons.Contains(xIcon);
                        bool yPromoted = _host.promotedIcons.Contains(yIcon);
                        if (xPromoted && !yPromoted)
                        {
                            return -1;
                        }
                        if (!xPromoted && yPromoted)
                        {
                            return 1;
                        }
                    }
                    int xIndex = setting.FindIndex(s => xIcon.IsEqualByIdentifier(s));
                    int yIndex = setting.FindIndex(s => yIcon.IsEqualByIdentifier(s));
                    return xIndex.CompareTo(yIndex);
                }
                return 0;
            }
        }
    }
}