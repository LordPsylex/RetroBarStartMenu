using System;
using ManagedShell;
using RetroBar.Utilities;
using System.Windows;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;
using Microsoft.Win32;
using Application = System.Windows.Application;
using System.Windows.Interop;
using System.Windows.Media;
using ManagedShell.Common.Enums;
using System.Diagnostics;
using System.Reflection;
using ManagedShell.Common.Logging;
using System.Linq;

namespace RetroBar
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private bool _errorVisible;
        private bool _hasExited;
        private ManagedShellLogger _logger;
        private WindowManager _windowManager;

        private readonly DictionaryManager _dictionaryManager;
        private readonly ExplorerMonitor _explorerMonitor;
        private readonly ShellManager _shellManager;
        private readonly StartMenuMonitor _startMenuMonitor;
        private readonly Updater _updater;
        private readonly HotkeyManager _hotkeyManager;

        public App()
        {
            _shellManager = SetupManagedShell();

            _explorerMonitor = new ExplorerMonitor();
            _startMenuMonitor = new StartMenuMonitor(new AppVisibilityHelper(false));
            _dictionaryManager = new DictionaryManager();
            _updater = new Updater();
            _hotkeyManager = new HotkeyManager();

            Settings.Instance.PropertyChanged += Settings_PropertyChanged;
        }

        public void ExitGracefully()
        {
            _shellManager.AppBarManager.SignalGracefulShutdown();
            Current.Shutdown();
        }

        private void App_OnStartup(object sender, StartupEventArgs e)
        {
            if (Settings.Instance.UseSoftwareRendering)
            {
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            }

            EnvironmentRefresher.Initialize();
            _dictionaryManager.SetLanguageFromSettings();
            loadTheme();
            _windowManager = new WindowManager(_dictionaryManager, _explorerMonitor, _shellManager, _startMenuMonitor, _updater, _hotkeyManager);
            _startMenuMonitor.SetWindowManager(_windowManager);
            Borders.WindowBorderService.Initialize();
        }

        private void App_OnExit(object sender, ExitEventArgs e)
        {
            ExitApp();
        }

        private void App_OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
        {
            ExitApp();
        }

        private void Settings_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.UseSoftwareRendering))
            {
                RenderOptions.ProcessRenderMode = Settings.Instance.UseSoftwareRendering ? RenderMode.SoftwareOnly : RenderMode.Default;
            }
            else if (e.PropertyName == nameof(Settings.Theme) || e.PropertyName == nameof(Settings.TaskbarScale))
            {
                setTaskIconSize();
            }
        }

        private void loadTheme()
        {
            _dictionaryManager.SetThemeFromSettings();
            setTaskIconSize();
        }

        private void setTaskIconSize()
        {
            bool useLargeIcons = Settings.Instance.TaskbarScale > 1 || ThemeResources.GetFlag("UseLargeIcons");

            if (_shellManager.TasksService.TaskIconSize != IconSize.Small != useLargeIcons)
            {
                _shellManager.TasksService.TaskIconSize = useLargeIcons ? IconSize.Large : IconSize.Small;
            }
        }

        private ShellManager SetupManagedShell()
        {
            EnvironmentHelper.IsAppRunningAsShell = !WaitForExplorer();

            _logger = new ManagedShellLogger();

            ShellConfig config = ShellManager.DefaultShellConfig;
            config.PinnedNotifyIcons = Settings.Instance.NotifyIconBehaviors.Where(setting => setting.Behavior == NotifyIconBehavior.AlwaysShow).Select(setting => setting.Identifier).ToArray();

            return new ShellManager(config);
        }

        /// <summary>
        /// Gets whether Explorer is running. When signing in to Windows, RetroBar can be started before it, so wait for a while.
        /// Without this, RetroBar would act as if there was no Explorer, and end up below its taskbar or in the wrong place.
        /// </summary>
        private static bool WaitForExplorer()
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            bool? isExpected = null;

            while (NativeMethods.GetShellWindow() == IntPtr.Zero)
            {
                isExpected ??= IsExplorerTheShell();

                if (isExpected == false || stopwatch.Elapsed > TimeSpan.FromSeconds(20))
                {
                    return false;
                }

                System.Threading.Thread.Sleep(200);
            }

            return true;
        }

        /// <summary>
        /// Gets whether Windows is set to start Explorer when signing in, rather than something else.
        /// </summary>
        private static bool IsExplorerTheShell()
        {
            const string winlogonKey = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";

            try
            {
                using RegistryKey userKey = Registry.CurrentUser.OpenSubKey(winlogonKey, false);
                using RegistryKey machineKey = Registry.LocalMachine.OpenSubKey(winlogonKey, false);
                string shell = userKey?.GetValue("Shell") as string ?? machineKey?.GetValue("Shell") as string;

                return shell == null || shell.Contains("explorer.exe", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"Unable to read which shell Windows uses: {e.Message}");
                return true;
            }
        }

        public void RestartApp()
        {
            try
            {
                // run the program again
                using Process process = Process.Start(ExePath.GetExecutablePath());

                // close this instance
                ExitGracefully();
            }
            catch (Exception e)
            {
                ShellLogger.Error($"Unable to restart: {e.Message}");
            }
        }

        private void ExitApp()
        {
            if (_hasExited)
            {
                // Both events are raised when Windows shuts down
                return;
            }

            _hasExited = true;
            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;

            Borders.WindowBorderService.Stop();
            _explorerMonitor.Dispose();
            _windowManager?.Dispose();
            _dictionaryManager.Dispose();
            _shellManager.Dispose();
            _startMenuMonitor.Dispose();
            _updater.Dispose();
            _hotkeyManager.Dispose();
            _logger.Dispose();
        }

        private static bool IsDragError(Exception exception)
        {
            return (exception is System.Runtime.InteropServices.COMException || exception is NotImplementedException) &&
                exception.StackTrace?.Contains("DragDrop") == true;
        }

        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            if (IsDragError(e.Exception))
            {
                // Windows refused a drag, such as when another one is still going on. Nothing is broken, so don't bother the user.
                ShellLogger.Warning($"Drag failed: {e.Exception.Message}");
                e.Handled = true;
                return;
            }

            // Not from the file, because there is no path to it when published as a single file
            string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString();

            string inner = "";
            if (e.Exception.InnerException != null)
                inner = "\r\n\r\nInner exception:\r\nMessage: " + e.Exception.InnerException.Message + "\r\nTarget Site: " + e.Exception.InnerException.TargetSite + "\r\n\r\n" + e.Exception.InnerException.StackTrace;

            string msg = "Would you like to restart RetroBar?\r\n\r\nPlease submit a bug report with a screenshot of this error. Thanks! \r\nMessage: " + e.Exception.Message + "\r\nTarget Site: " + e.Exception.TargetSite + "\r\nVersion: " + version + "\r\n\r\n" + e.Exception.StackTrace + inner;

            ShellLogger.Error(msg, e.Exception);

            string dMsg;

            if (msg.Length > 1000)
                dMsg = msg.Substring(0, 999) + "...";
            else
                dMsg = msg;

            try
            {
                if (!_errorVisible)
                {
                    _errorVisible = true;

                    // Automatically restart for known render thread failure messages.
                    if (e.Exception.Message.StartsWith("UCEERR_RENDERTHREADFAILURE"))
                    {
                        RestartApp();
                        Environment.FailFast("Automatically restarted RetroBar due to a render thread failure.");
                    }
                    else
                    {
                        if (MessageBox.Show(dMsg, "RetroBar Error", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                        {
                            // it's like getting a morning coffee.
                            RestartApp();
                            Environment.FailFast("User restarted RetroBar due to an exception.");
                        }
                    }

                    _errorVisible = false;
                }
            }
            catch
            {
                // If this fails we're probably up the creek. Abandon ship!
                ExitGracefully();
            }

            e.Handled = true;
        }
    }
}