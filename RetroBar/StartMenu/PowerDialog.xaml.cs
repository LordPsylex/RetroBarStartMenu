using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using ManagedShell.Interop;
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static RetroBar.Utilities.ThemeResources;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// The dialogs for turning off the computer and for logging off, with the rest of the screen dimmed.
    /// </summary>
    public partial class PowerDialog : Window
    {
        private const int MoveOnly = (int)(NativeMethods.SetWindowPosFlags.SWP_NOSIZE | NativeMethods.SetWindowPosFlags.SWP_NOZORDER | NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE);

        private readonly AppBarScreen _screen;
        private Action _chosenAction;

        public static bool IsShowing { get; private set; }

        private PowerDialog(AppBarScreen screen, string titleKey)
        {
            _screen = screen;
            InitializeComponent();
            StartMenuTheme.Apply(this);

            Title = GetText(titleKey);
            Heading.Text = Title;
            Logo.Source = StartMenuIcons.GetCustomIcon("dialoglogo");
        }

        public static void ShowTurnOff(AppBarScreen screen)
        {
            PowerDialog dialog = new PowerDialog(screen, "start_menu_turn_off_title");

            Button standBy = dialog.AddChoice("start_menu_stand_by", "standby", "StartMenuStandByIcon", () =>
            {
                // As in Windows XP, hold Shift to hibernate
                if (Keyboard.Modifiers == ModifierKeys.Shift && PowerHelper.CanHibernate())
                {
                    PowerHelper.Hibernate();
                }
                else
                {
                    PowerHelper.Sleep();
                }
            });
            standBy.IsEnabled = PowerHelper.CanSleep();

            dialog.AddChoice("start_menu_turn_off_choice", "shutdown", "StartMenuShutDownIcon", TurnOff);
            dialog.AddChoice("start_menu_restart", "restart", "StartMenuRestartIcon", Restart);
            dialog.ShowDimmed();
        }

        public static void ShowLogOff(AppBarScreen screen)
        {
            PowerDialog dialog = new PowerDialog(screen, "start_menu_log_off_title");
            // The lock screen is where another user can sign in
            dialog.AddChoice("start_menu_switch_user", "switchuser", "StartMenuSwitchUserIcon", ShellHelper.Lock);
            dialog.AddChoice("start_menu_log_off_choice", "logoff", "StartMenuLogOffIcon", ShellHelper.Logoff);
            dialog.ShowDimmed();
        }

        private Button AddChoice(string textKey, string iconName, string iconResource, Action action)
        {
            Button button = new Button
            {
                Content = GetText(textKey),
                Style = (Style)FindResource("ChoiceButton")
            };

            if (StartMenuIcons.GetCustomIcon(iconName) is ImageSource customIcon)
            {
                button.Tag = customIcon;
            }
            else
            {
                button.SetResourceReference(TagProperty, iconResource);
            }

            button.Click += (sender, e) =>
            {
                _chosenAction = action;
                Close();
            };
            Choices.Children.Add(button);

            return button;
        }

        private void ShowDimmed()
        {
            if (IsShowing)
            {
                return;
            }

            IsShowing = true;
            Window backdrop = CreateBackdrop();

            try
            {
                backdrop.Show();
                Owner = backdrop;
                ShowDialog();
            }
            finally
            {
                backdrop.Close();
                IsShowing = false;
            }

            try
            {
                _chosenAction?.Invoke();
            }
            catch (Exception e)
            {
                ShellLogger.Error($"PowerDialog: Unable to perform the chosen action: {e.Message}");
            }
        }

        private static Window CreateBackdrop()
        {
            Window backdrop = new Window
            {
                AllowsTransparency = true,
                Background = new SolidColorBrush(Color.FromArgb(0x80, 0x20, 0x20, 0x20)),
                Opacity = 0,
                ResizeMode = ResizeMode.NoResize,
                ShowActivated = false,
                ShowInTaskbar = false,
                Topmost = true,
                WindowStartupLocation = WindowStartupLocation.Manual,
                WindowStyle = WindowStyle.None
            };

            void CoverScreens()
            {
                IntPtr handle = new WindowInteropHelper(backdrop).Handle;
                System.Drawing.Rectangle screens = System.Windows.Forms.SystemInformation.VirtualScreen;
                NativeMethods.SetWindowPos(handle, IntPtr.Zero, screens.Left, screens.Top, screens.Width, screens.Height,
                    (int)(NativeMethods.SetWindowPosFlags.SWP_NOZORDER | NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE));
            }

            backdrop.SourceInitialized += (sender, e) =>
            {
                WindowHelper.HideWindowFromTasks(new WindowInteropHelper(backdrop).Handle);
                CoverScreens();
            };
            backdrop.Loaded += (sender, e) =>
            {
                CoverScreens();
                backdrop.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.8)));
            };

            return backdrop;
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            WindowHelper.HideWindowFromTasks(handle);
            // Move to the right display first, so that the size follows the DPI of that display
            NativeMethods.SetWindowPos(handle, IntPtr.Zero, _screen.Bounds.Left, _screen.Bounds.Top, 0, 0, MoveOnly);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            NativeMethods.GetWindowRect(handle, out NativeMethods.Rect rect);
            NativeMethods.SetWindowPos(handle, IntPtr.Zero,
                _screen.Bounds.Left + (_screen.Bounds.Width - rect.Width) / 2,
                _screen.Bounds.Top + (_screen.Bounds.Height - rect.Height) / 2,
                0, 0, MoveOnly);

            StartMenuWindow.TakeForeground(this, handle);

            // So that a repeated press of Enter does not turn off the computer
            CancelChoice.Focus();
        }

        // "hybrid" is what the Windows Start menu does when fast startup is on. Neither of these forces programs to close.
        internal static void TurnOff() => RunShutdown(EnvironmentHelper.IsWindows8OrBetter ? "/s /hybrid /t 0" : "/s /t 0");

        internal static void Restart() => RunShutdown("/r /t 0");

        private static void RunShutdown(string arguments)
        {
            using Process process = Process.Start(new ProcessStartInfo("shutdown.exe", arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
    }
}
