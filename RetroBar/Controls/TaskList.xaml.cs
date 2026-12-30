using ManagedShell.AppBar;
using ManagedShell.WindowsTasks;
using ManagedShell.Common.Helpers;
using RetroBar.Extensions;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace RetroBar.Controls
{
    /// <summary>
    /// Interaction logic for TaskList.xaml
    /// </summary>
    public partial class TaskList : UserControl
    {
        private bool isLoaded;
        private bool isScrollable;
        private double DefaultButtonWidth;
        private double MinButtonWidth;
        private double TaskButtonLeftMargin;
        private double TaskButtonRightMargin;
        private ICollectionView taskbarItems;
        // What the buttons are for, unless each window always has its own
        private readonly TaskGroupList groups = new TaskGroupList();

        public static DependencyProperty ButtonWidthProperty = DependencyProperty.Register(nameof(ButtonWidth), typeof(double), typeof(TaskList), new PropertyMetadata(new double()));

        public double ButtonWidth
        {
            get { return (double)GetValue(ButtonWidthProperty); }
            set { SetValue(ButtonWidthProperty, value); }
        }

        public static DependencyProperty ButtonsPerRowProperty = DependencyProperty.Register(nameof(ButtonsPerRow), typeof(int), typeof(TaskList), new PropertyMetadata(0));

        public int ButtonsPerRow
        {
            get { return (int)GetValue(ButtonsPerRowProperty); }
            set { SetValue(ButtonsPerRowProperty, value); }
        }

        // Number of columns in a full row that get one extra pixel, so the row fills the
        // taskbar exactly instead of leaving the floored remainder empty.
        public static DependencyProperty ExtraWidthCountProperty = DependencyProperty.Register(nameof(ExtraWidthCount), typeof(int), typeof(TaskList), new PropertyMetadata(0));

        public int ExtraWidthCount
        {
            get { return (int)GetValue(ExtraWidthCountProperty); }
            set { SetValue(ExtraWidthCountProperty, value); }
        }

        public static DependencyProperty TasksProperty = DependencyProperty.Register(nameof(Tasks), typeof(Tasks), typeof(TaskList), new PropertyMetadata(TasksChangedCallback));

        public Tasks Tasks
        {
            get { return (Tasks)GetValue(TasksProperty); }
            set { SetValue(TasksProperty, value); }
        }

        public static DependencyProperty HostProperty = DependencyProperty.Register(nameof(Host), typeof(Taskbar), typeof(TaskList), new PropertyMetadata(TasksChangedCallback));

        public Taskbar Host
        {
            get { return (Taskbar)GetValue(HostProperty); }
            set { SetValue(HostProperty, value); }
        }

        public TaskList()
        {
            InitializeComponent();
        }

        private void SetStyles()
        {
            DefaultButtonWidth = Application.Current.FindResource("TaskButtonWidth") as double? ?? 0;
            MinButtonWidth = Application.Current.FindResource("TaskButtonMinWidth") as double? ?? 0;
            Thickness buttonMargin;

            if (Settings.Instance.Edge == AppBarEdge.Left || Settings.Instance.Edge == AppBarEdge.Right)
            {
                buttonMargin = Application.Current.FindResource("TaskButtonVerticalMargin") as Thickness? ?? new Thickness();
            }
            else
            {
                buttonMargin = Application.Current.FindResource("TaskButtonMargin") as Thickness? ?? new Thickness();
            }

            TaskButtonLeftMargin = buttonMargin.Left;
            TaskButtonRightMargin = buttonMargin.Right;
        }

        private void TaskList_OnLoaded(object sender, RoutedEventArgs e)
        {
            SetStyles();
            SetTasksCollection();
        }

        private void SetTasksCollection()
        {
            if (!isLoaded && Tasks != null && Host != null)
            {
                taskbarItems = Tasks.CreateGroupedWindowsCollection();
                if (taskbarItems != null)
                {
                    taskbarItems.CollectionChanged += GroupedWindows_CollectionChanged;
                    taskbarItems.Filter = Tasks_Filter;
                    SetSorting();
                }

                SetItemsSource();

                Settings.Instance.PropertyChanged += Settings_PropertyChanged;
                Host.hotkeyManager.TaskbarHotkeyPressed += TaskList_TaskbarHotkeyPressed;
                Host.ScreenUpdated += Host_ScreenUpdated;

                isLoaded = true;
            }
        }

        private void SetItemsSource()
        {
            bool canGroup = Settings.Instance.TaskGrouping != TaskGroupingOption.Never;

            if (canGroup)
            {
                UpdateGroups();
            }

            GongSolutions.Wpf.DragDrop.DragDrop.SetDropHandler(TasksList, canGroup ? new TaskGroupDropHandler(groups, () => taskbarItems?.SourceCollection as ObservableCollection<ApplicationWindow>) : null);
            TasksList.ItemsSource = canGroup ? groups : taskbarItems;

            if (!canGroup)
            {
                groups.Clear();
            }
        }

        private void UpdateGroups()
        {
            if (taskbarItems != null && Settings.Instance.TaskGrouping != TaskGroupingOption.Never)
            {
                List<ApplicationWindow> windows = taskbarItems.OfType<ApplicationWindow>().ToList();
                groups.Update(windows, Settings.Instance.TaskGrouping == TaskGroupingOption.Always || IsFull(windows.Count));
            }
        }

        /// <summary>
        /// Gets whether there is too little space for a number of buttons, even when they are half as wide as usual.
        /// </summary>
        private bool IsFull(int buttons)
        {
            if (Host == null || ActualWidth <= 0 || ActualHeight <= 0)
            {
                return false;
            }

            if (Host.Orientation == Orientation.Vertical)
            {
                return buttons * Host.DesiredRowHeight / Settings.Instance.TaskbarScale > ActualHeight;
            }

            double width = (DefaultButtonWidth / 2) + TaskButtonLeftMargin + TaskButtonRightMargin;
            return Math.Ceiling((double)buttons / Host.TaskRows) * width > ActualWidth;
        }

        private void SetSorting()
        {
            if (taskbarItems is ListCollectionView view)
            {
                view.CustomSort = Settings.Instance.SortTasksByProgram && view.SourceCollection is IList<ApplicationWindow> windows ? new TaskProgramSorter(windows) : null;
            }
        }

        private static void TasksChangedCallback(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is TaskList taskList && e.OldValue == null && e.NewValue != null)
            {
                taskList.SetTasksCollection();
            }
        }

        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.MultiMonMode))
            {
                taskbarItems?.Refresh();
            }
            else if (e.PropertyName == nameof(Settings.ShowMultiMon))
            {
                if (Settings.Instance.MultiMonMode != MultiMonOption.AllTaskbars)
                {
                    taskbarItems?.Refresh();
                }
            }
            else if (e.PropertyName == nameof(Settings.TaskGrouping))
            {
                SetItemsSource();
                SetTaskButtonWidth();
            }
            else if (e.PropertyName == nameof(Settings.SortTasksByProgram))
            {
                SetSorting();
            }
            else if (e.PropertyName == nameof(Settings.Theme))
            {
                // Themes can use a different button size
                SetStyles();
                UpdateGroups();
                SetTaskButtonWidth();
            }
        }

        private void Host_ScreenUpdated(object sender, EventArgs e)
        {
            // Which windows show here can depend on the display
            taskbarItems?.Refresh();
        }

        private void TaskList_TaskbarHotkeyPressed(object sender, HotkeyManager.TaskbarHotkeyEventArgs e)
        {
            if (Settings.Instance.WinNumHotkeysAction == WinNumHotkeysOption.SwitchTasks && Host.Screen.Primary)
            {
                try
                {
                    ApplicationWindow window = e.index < TasksList.Items.Count ? GetWindowToSwitchTo(TasksList.Items[e.index]) : null;

                    if (window != null)
                    {
                        if (e.isShiftPressed)
                        {
                            // Open new instance when Shift is pressed
                            ShellHelper.StartProcess(window.IsUWP ? "appx:" + window.AppUserModelID : window.WinFileName);
                        }
                        else
                        {
                            // Normal behavior - switch to existing window
                            if (window.State == ApplicationWindow.WindowState.Active && window.CanMinimize)
                            {
                                window.Minimize();
                            }
                            else
                            {
                                Borders.WindowBorderService.Restore(window.Handle, () => window.BringToFront());
                            }
                        }
                    }
                }
                catch (ArgumentOutOfRangeException) { }
            }
        }

        /// <summary>
        /// Gets the window of a button. For a group, this is the one after the active one.
        /// </summary>
        private static ApplicationWindow GetWindowToSwitchTo(object item)
        {
            if (item is not TaskGroup group)
            {
                return item as ApplicationWindow;
            }

            int active = group.Windows.ToList().FindIndex(window => window.State == ApplicationWindow.WindowState.Active);
            return group.Windows[(active + 1) % group.Windows.Count];
        }

        private bool Tasks_Filter(object obj)
        {
            // The taskbar can already be gone while it is closing
            return obj is not ApplicationWindow window || (Host?.ShowsTask(window) ?? window.ShowInTaskbar);
        }

        private void TaskList_OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (taskbarItems != null)
            {
                taskbarItems.CollectionChanged -= GroupedWindows_CollectionChanged;
                TasksList.ItemsSource = null;
                groups.Clear();
                (taskbarItems as ListCollectionView)?.Release();
                taskbarItems = null;
            }

            if (Host != null)
            {
                Host.hotkeyManager.TaskbarHotkeyPressed -= TaskList_TaskbarHotkeyPressed;
                Host.ScreenUpdated -= Host_ScreenUpdated;
            }

            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;

            isLoaded = false;
        }

        private void GroupedWindows_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            UpdateGroups();
            SetTaskButtonWidth();
        }

        private void TaskList_OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateGroups();
            SetTaskButtonWidth();
        }

        private void SetTaskButtonWidth()
        {
            if (Host is null)
                return; // The state is trashed, but presumably it's just a transition

            if (Settings.Instance.Edge == AppBarEdge.Left || Settings.Instance.Edge == AppBarEdge.Right)
            {
                ExtraWidthCount = 0;
                ButtonWidth = ActualWidth;
                SetScrollable(true); // while technically not always scrollable, we don't run into DPI-specific issues with it enabled while vertical
                return;
            }

            double height = ActualHeight;
            int rows = Host.TaskRows;

            int taskCount = TasksList.Items.Count;
            TasksList.AlternationCount = taskCount; // keep in sync for correct AlternationIndex

            double margin = TaskButtonLeftMargin + TaskButtonRightMargin;
            ButtonsPerRow = Math.Max(1, (int)Math.Ceiling((double)taskCount / rows));
            double maxWidth = TasksList.ActualWidth / ButtonsPerRow;
            double defaultWidth = DefaultButtonWidth + margin;
            double minWidth = MinButtonWidth + margin;

            if (maxWidth > defaultWidth)
            {
                // Room to spare: keep the default width and leave the trailing gap.
                ExtraWidthCount = 0;
                ButtonWidth = defaultWidth;
                SetScrollable(false);
            }
            else if (maxWidth < minWidth)
            {
                ExtraWidthCount = 0;
                ButtonWidth = Math.Ceiling(defaultWidth / 2);
                SetScrollable(true);
            }
            else
            {
                // Buttons are shrunk to fit a full row: spread the pixels lost to flooring
                // across the columns so the row fills the taskbar.
                double baseWidth = Math.Floor(maxWidth);
                ButtonWidth = baseWidth;
                ExtraWidthCount = (int)Math.Floor(TasksList.ActualWidth) - (int)baseWidth * ButtonsPerRow;
                SetScrollable(false);
            }
        }

        private void SetScrollable(bool canScroll)
        {
            if (canScroll == isScrollable) return;

            TasksScrollViewer.VerticalScrollBarVisibility = canScroll ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            isScrollable = canScroll;
        }

        private void Thumb_OnDragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
        {
            // The part before this is the one that gets another size
            Host?.ResizeQuickLaunch(Host.Orientation == Orientation.Vertical ? e.VerticalChange : e.HorizontalChange);
        }

        private void TasksScrollViewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (!isScrollable && Settings.Instance.TaskWheelAction == TaskWheelActionOption.DoNothing)
            {
                e.Handled = true;
            }
        }
    }
}