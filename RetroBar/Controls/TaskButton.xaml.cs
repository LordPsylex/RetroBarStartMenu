using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;
using ManagedShell.WindowsTasks;
using RetroBar.Borders;
using RetroBar.Converters;
using RetroBar.Utilities;

namespace RetroBar.Controls
{
    /// <summary>
    /// Interaction logic for TaskButton.xaml
    /// </summary>
    public partial class TaskButton : UserControl
    {
        public static DependencyProperty HostProperty = DependencyProperty.Register(nameof(Host), typeof(TaskList), typeof(TaskButton));

        public TaskList Host
        {
            get { return (TaskList)GetValue(HostProperty); }
            set { SetValue(HostProperty, value); }
        }

        public static readonly DependencyProperty StateProperty = DependencyProperty.Register(nameof(State), typeof(ApplicationWindow.WindowState), typeof(TaskButton), new PropertyMetadata(ApplicationWindow.WindowState.Unknown));

        /// <summary>
        /// What the button shows. For a group, that is what matters most of its windows.
        /// </summary>
        public ApplicationWindow.WindowState State
        {
            get => (ApplicationWindow.WindowState)GetValue(StateProperty);
            private set => SetValue(StateProperty, value);
        }

        public static readonly DependencyProperty GroupNameProperty = DependencyProperty.Register(nameof(GroupName), typeof(string), typeof(TaskButton));

        /// <summary>
        /// The name of the program if there is more than one window, or else null.
        /// </summary>
        public string GroupName
        {
            get => (string)GetValue(GroupNameProperty);
            private set => SetValue(GroupNameProperty, value);
        }

        // More would not fit on most displays
        private const int MaxThumbnails = 6;
        private const int IconSize = 16;

        private static readonly List<TaskButton> LoadedButtons = [];
        // The first one, if this is a group
        private ApplicationWindow Window;
        private TaskGroup _group;
        private IReadOnlyList<ApplicationWindow> _windows = [];
        private bool _isGroupMenuOpen;
        private DateTime _groupMenuClosedAt;
        private static readonly TaskButtonStyleConverter StyleConverter = new TaskButtonStyleConverter();
        private ApplicationWindow.WindowState PressedWindowState = ApplicationWindow.WindowState.Inactive;

        private DelayedActivationHandler dragHandler;
        private bool _isLoaded;
        private Taskbar _taskbar;

        public TaskButton()
        {
            InitializeComponent();
            SetStyle();
        }

        private void SetStyle()
        {
            MultiBinding multiBinding = new MultiBinding();
            multiBinding.Converter = StyleConverter;

            multiBinding.Bindings.Add(new Binding { RelativeSource = RelativeSource.Self });
            multiBinding.Bindings.Add(new Binding { Source = this, Path = new PropertyPath(StateProperty) });

            AppButton.SetBinding(StyleProperty, multiBinding);
        }

        private void ScrollIntoView()
        {
            if (_windows.Any(window => window.State == ApplicationWindow.WindowState.Active))
            {
                BringIntoView();
            }
        }

        private void Animate()
        {
            var ease = new SineEase();
            ease.EasingMode = EasingMode.EaseInOut;

            DoubleAnimation animation = new DoubleAnimation();
            animation.From = 0;
            animation.To = Host?.ButtonWidth ?? ActualWidth;
            animation.Duration = new Duration(TimeSpan.FromMilliseconds(250));
            animation.FillBehavior = FillBehavior.Stop;
            animation.EasingFunction = ease;
            Storyboard.SetTarget(animation, this);
            Storyboard.SetTargetProperty(animation, new PropertyPath(WidthProperty));

            Storyboard storyboard = new Storyboard();
            storyboard.Children.Add(animation);
            storyboard.Begin();
        }

        private void TaskButton_OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_isLoaded)
            {
                // This can be raised again without having been unloaded
                Unsubscribe();
            }

            _group = DataContext as TaskGroup;

            if (_group != null)
            {
                _group.WindowsChanged += Group_WindowsChanged;
            }

            SetWindows();
            _taskbar = Host?.Host;

            Settings.Instance.PropertyChanged += Settings_PropertyChanged;

            dragHandler = new DelayedActivationHandler(() =>
            {
                Window?.BringToFront();
            });

            if (Settings.Instance.SlideTaskbarButtons && Host?.Host?.Orientation == Orientation.Horizontal)
            {
                Animate();
            }

            TextScaler.Update(this);
            LoadedButtons.Add(this);
            _isLoaded = true;
        }

        private void Group_WindowsChanged(object sender, EventArgs e)
        {
            SetWindows();
        }

        private void SetWindows()
        {
            FollowWindows(false);
            _windows = _group?.Windows ?? new[] { DataContext }.OfType<ApplicationWindow>().ToList();
            Window = _windows.FirstOrDefault();
            FollowWindows(true);

            if (_group != null)
            {
                AppButton.DataContext = Window;
            }

            // The previews
            AppButton.Tag = _windows.Take(MaxThumbnails).ToList();
            UpdateGroupName();
            UpdateState();
        }

        private void FollowWindows(bool isFollowing)
        {
            foreach (ApplicationWindow window in _windows)
            {
                window.GetButtonRect -= Window_GetButtonRect;
                window.PropertyChanged -= Window_PropertyChanged;

                if (isFollowing)
                {
                    window.GetButtonRect += Window_GetButtonRect;
                    window.PropertyChanged += Window_PropertyChanged;
                }
            }
        }

        private void UpdateGroupName()
        {
            bool isGroup = _windows.Count > 1;
            GroupName = isGroup ? TaskGroup.GetProgramName(Window) : null;
            GroupCount.Text = isGroup ? _windows.Count.ToString() : string.Empty;

            if (isGroup)
            {
                ToolTipText.Text = $"{GroupName} ({_windows.Count})";
            }
            else
            {
                ToolTipText.SetBinding(TextBlock.TextProperty, nameof(ApplicationWindow.Title));
            }

            // The styles of the theme can hide these too
            GroupParts.Visibility = GroupArrow.Visibility = isGroup ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateState()
        {
            if (_isGroupMenuOpen || _windows.Any(window => window.State == ApplicationWindow.WindowState.Active))
            {
                State = ApplicationWindow.WindowState.Active;
            }
            else
            {
                State = _windows.Any(window => window.State == ApplicationWindow.WindowState.Flashing) ? ApplicationWindow.WindowState.Flashing : ApplicationWindow.WindowState.Inactive;
            }
        }

        /// <summary>
        /// Gets where the button of a window is on the display, or null if it has none.
        /// </summary>
        internal static BorderNative.RECT? FindPlace(IntPtr window)
        {
            TaskButton button = LoadedButtons.Where(loaded => loaded.IsVisible && loaded._windows.Any(shown => shown.Handle == window))
                .OrderByDescending(loaded => loaded.Host?.Host?.Screen.Primary == true)
                .FirstOrDefault();

            if (button == null)
            {
                return null;
            }

            Point topLeft = button.PointToScreen(new Point(0, 0));
            Point bottomRight = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
            return new BorderNative.RECT { Left = (int)topLeft.X, Top = (int)topLeft.Y, Right = (int)bottomRight.X, Bottom = (int)bottomRight.Y };
        }

        private void BringWindowToFront()
        {
            if (Window is ApplicationWindow window)
            {
                WindowBorderService.Restore(window.Handle, () => window.BringToFront());
            }
        }

        private void Window_GetButtonRect(ref NativeMethods.ShortRect rect)
        {
            if (Host?.Host?.Screen.Primary != true && Settings.Instance.MultiMonMode != MultiMonOption.SameAsWindow)
            {
                // If there are multiple instances of a button, use the button on the primary display only
                return;
            }

            Point buttonTopLeft = PointToScreen(new Point(0, 0));
            Point buttonBottomRight = PointToScreen(new Point(ActualWidth, ActualHeight));
            rect.Top = (short)buttonTopLeft.Y;
            rect.Left = (short)buttonTopLeft.X;
            rect.Bottom = (short)buttonBottomRight.Y;
            rect.Right = (short)buttonBottomRight.X;
        }

        private void Window_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ApplicationWindow.State))
            {
                UpdateState();
                ScrollIntoView();
            }
            else if (e.PropertyName == nameof(ApplicationWindow.Title) && _windows.Count > 1)
            {
                UpdateGroupName();
            }
        }

        private void TaskButton_OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (!_isLoaded)
            {
                return;
            }

            Unsubscribe();

            if (AppButton.ContextMenu?.IsOpen == true)
            {
                // The window closed while its menu was open
                AppButton.ContextMenu.IsOpen = false;
                _taskbar?.OnContextMenuAbandoned();
            }
        }

        private void Unsubscribe()
        {
            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
            dragHandler?.Dispose();
            LoadedButtons.Remove(this);

            FollowWindows(false);

            if (_group != null)
            {
                _group.WindowsChanged -= Group_WindowsChanged;
                _group = null;
            }

            _isLoaded = false;
        }

        private void AppButton_OnContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (Window == null)
            {
                return;
            }

            bool isGroup = _windows.Count > 1;

            foreach (FrameworkElement item in AppButton.ContextMenu.Items)
            {
                bool isForGroup = item == MinimizeGroupMenuItem || item == CloseGroupMenuItem;
                // Not by assigning it, because one of them has a binding for this
                item.SetCurrentValue(VisibilityProperty, isForGroup == isGroup ? Visibility.Visible : Visibility.Collapsed);
            }

            if (isGroup)
            {
                MinimizeGroupMenuItem.IsEnabled = _windows.Any(window => window.CanMinimize && window.ShowStyle != NativeMethods.WindowShowStyle.ShowMinimized);
                return;
            }

            EndTaskMenuItem.GetBindingExpression(VisibilityProperty)?.UpdateTarget();

            NativeMethods.WindowShowStyle wss = Window.ShowStyle;
            int ws = Window.WindowStyles;

            // disable window operations depending on current window state. originally tried implementing via bindings but found there is no notification we get regarding maximized state
            MaximizeMenuItem.IsEnabled = wss != NativeMethods.WindowShowStyle.ShowMaximized && (ws & (int)NativeMethods.WindowStyles.WS_MAXIMIZEBOX) != 0;
            MinimizeMenuItem.IsEnabled = wss != NativeMethods.WindowShowStyle.ShowMinimized && Window.CanMinimize;
            if (RestoreMenuItem.IsEnabled = wss != NativeMethods.WindowShowStyle.ShowNormal)
            {
                CloseMenuItem.FontWeight = FontWeights.Normal;
                RestoreMenuItem.FontWeight = FontWeights.Bold;
            }
            if (!RestoreMenuItem.IsEnabled || RestoreMenuItem.IsEnabled && !MaximizeMenuItem.IsEnabled)
            {
                CloseMenuItem.FontWeight = FontWeights.Bold;
                RestoreMenuItem.FontWeight = FontWeights.Normal;
            }
            MoveMenuItem.IsEnabled = wss == NativeMethods.WindowShowStyle.ShowNormal;
            SizeMenuItem.IsEnabled = wss == NativeMethods.WindowShowStyle.ShowNormal && (ws & (int)NativeMethods.WindowStyles.WS_MAXIMIZEBOX) != 0;
        }

        private void MinimizeGroupMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            foreach (ApplicationWindow window in _windows.Where(window => window.CanMinimize).ToList())
            {
                window.Minimize();
            }
        }

        private void CloseGroupMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            foreach (ApplicationWindow window in _windows.ToList())
            {
                window.Close();
            }
        }

        private void CloseMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            Window?.Close();
        }

        private void EndTaskMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            if (Window != null)
            {
                ForceEndTask();
            }
        }

        private void ForceEndTask()
        {
            try
            {
                if (Window.ProcId.HasValue && Window.ProcId.Value != 0)
                {
                    // Don't kill RetroBar itself - just close the window gracefully
                    if (Window.ProcId.Value == Environment.ProcessId)
                    {
                        Window?.Close();
                        return;
                    }

                    using Process process = Process.GetProcessById((int)Window.ProcId.Value);
                    process.Kill();
                }
            }
            catch (Exception)
            {
                Window?.Close();
            }
        }

        private void RestoreMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            if (Window is ApplicationWindow window)
            {
                WindowBorderService.Restore(window.Handle, () => window.Restore());
            }
        }

        private void MoveMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            Window?.Move();
        }

        private void SizeMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            Window?.Size();
        }

        private void MinimizeMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            Window?.Minimize();
        }

        private void MaximizeMenuItem_OnClick(object sender, RoutedEventArgs e)
        {
            Window?.Maximize();
        }

        /// <summary>
        /// Lists the windows of the group, to choose one.
        /// </summary>
        private void OpenGroupMenu()
        {
            ContextMenu menu = ThemedControls.CreateMenu();

            foreach (ApplicationWindow window in _windows)
            {
                Image icon = new Image { Width = IconSize, Height = IconSize };
                icon.SetBinding(Image.SourceProperty, new Binding(nameof(ApplicationWindow.Icon)) { Source = window, Mode = BindingMode.OneWay });
                // Not the title itself, because an underscore in it would be taken for an access key
                TextBlock title = new TextBlock { MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis };
                title.SetBinding(TextBlock.TextProperty, new Binding(nameof(ApplicationWindow.Title)) { Source = window, Mode = BindingMode.OneWay });
                MenuItem item = new MenuItem { Header = title, Icon = icon };
                item.Click += (sender, e) => WindowBorderService.Restore(window.Handle, () => window.BringToFront());
                menu.Items.Add(item);
            }

            menu.PlacementTarget = AppButton;
            menu.Placement = Settings.Instance.Edge switch
            {
                AppBarEdge.Left => PlacementMode.Right,
                AppBarEdge.Right => PlacementMode.Left,
                AppBarEdge.Top => PlacementMode.Bottom,
                _ => PlacementMode.Top
            };

            Taskbar taskbar = _taskbar;
            taskbar?.AddOpenMenu();
            menu.Closed += (sender, e) =>
            {
                taskbar?.RemoveOpenMenu();
                _isGroupMenuOpen = false;
                _groupMenuClosedAt = DateTime.UtcNow;
                UpdateState();
            };

            _isGroupMenuOpen = true;
            UpdateState();
            menu.IsOpen = true;
        }

        private void AppButton_OnClick(object sender, RoutedEventArgs e)
        {
            if (_windows.Count > 1)
            {
                // The same click may have just closed it
                if (!_isGroupMenuOpen && DateTime.UtcNow - _groupMenuClosedAt > TimeSpan.FromMilliseconds(300))
                {
                    OpenGroupMenu();
                }

                return;
            }

            if (PressedWindowState == ApplicationWindow.WindowState.Active && Window?.CanMinimize == true)
            {
                Window?.Minimize();
            }
            else
            {
                BringWindowToFront();
            }
        }

        private void AppButton_OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_windows.Count > 1 || Settings.Instance.TaskWheelAction == TaskWheelActionOption.DoNothing || (Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            {
                return;
            }

            if (e.Delta > 0)
            {
                // SetForegroundWindow can fail if the process doesn't have foreground rights
                // We need to trigger a keyboard event for Windows to grant us this ability
                // The key code of 0xE8 is unassigned, so no apps should handle it
                var input = new NativeMethods.INPUT[]
                {
                    new() { type = NativeMethods.INPUT_KEYBOARD, mkhi = new() { ki = new() { wVk = 0xE8 } } },
                    new() { type = NativeMethods.INPUT_KEYBOARD, mkhi = new() { ki = new() { wVk = 0xE8, dwFlags = NativeMethods.KEYEVENTF_KEYUP } } }
                };
                NativeMethods.SendInput((uint)input.Length, input, Marshal.SizeOf<NativeMethods.INPUT>());
                BringWindowToFront();
            }
            else if (Window?.CanMinimize == true)
            {
                Window?.Minimize();
            }
            e.Handled = true;
        }

        private void AppButton_OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                PressedWindowState = Window?.State ?? ApplicationWindow.WindowState.Inactive;
            }
        }

        private void AppButton_OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                if (Window == null || Settings.Instance.TaskMiddleClickAction == TaskMiddleClickOption.DoNothing)
                {
                    return;
                }
                if (Settings.Instance.TaskMiddleClickAction == TaskMiddleClickOption.CloseTask !=
                    (Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift)))
                {
                    // This is too easy to do by mistake for several windows at once
                    if (_windows.Count == 1)
                    {
                        Window.Close();
                    }
                }
                else
                {
                    ShellHelper.StartProcess(Window.IsUWP ? "appx:" + Window.AppUserModelID : Window.WinFileName);
                }
            }
        }

        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.Theme))
            {
                SetStyle();
            }

            if (e.PropertyName is nameof(Settings.TaskbarScale) or nameof(Settings.Theme))
            {
                // A new theme is not in use yet
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => TextScaler.Update(this)));
            }
        }

        private void AppButton_OnDragEnter(object sender, DragEventArgs e)
        {
            dragHandler?.OnDragEnter(e);
        }

        private void AppButton_OnDragLeave(object sender, DragEventArgs e)
        {
            dragHandler?.OnDragLeave();
        }

        private void ContextMenu_OpenedOrClosed(object sender, RoutedEventArgs e)
        {
            BindingOperations.GetMultiBindingExpression(AppButton, StyleProperty)?.UpdateTarget();

            if (!_isLoaded && AppButton.ContextMenu?.IsOpen == false)
            {
                _taskbar?.OnContextMenuAbandoned();
            }
        }
    }
}