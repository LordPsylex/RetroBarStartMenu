using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTray;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace RetroBar.Utilities
{
    internal class Settings : INotifyPropertyChanged, IMigratableSettings
    {
        private static Settings instance;

        public static Settings Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = _settingsManager.Settings;
                    _isInitializing = false;
                }

                return instance;
            }
        }

        private static string _settingsPath = "settings.json".InLocalAppData();
        private static bool _isInitializing = true;
        private static SettingsManager<Settings> _settingsManager = new(_settingsPath, new Settings());

        public const int MaxStartMenuPinnedLimit = 50;
        public const int MaxStartMenuRecentLimit = 30;
        public const int MaxQuickLaunchLimit = 30;

        private bool _migrationPerformed = false;
        public bool MigrationPerformed { get => _migrationPerformed; }
        public event PropertyChangedEventHandler PropertyChanged;

        // This should not be used directly! Unfortunately it must be public for JsonSerializer.
        public Settings()
        {
            PropertyChanged += Settings_PropertyChanged;
        }

        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            _settingsManager.Settings = this;
        }

        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected void Set<T>(ref T field, T value, [CallerMemberName] string propertyName = "")
        {
            if (!EqualityComparer<T>.Default.Equals(field, value))
            {
                field = value;
                OnPropertyChanged(propertyName);
            }
        }

        protected void SetEnum<T>(ref T field, T value, [CallerMemberName] string propertyName = "") where T : Enum
        {
            if (!EqualityComparer<T>.Default.Equals(field, value))
            {
                if (!Enum.IsDefined(typeof(T), value))
                {
                    return;
                }

                field = value;
                OnPropertyChanged(propertyName);
            }
        }

        #region Properties
        private string _language = "System";
        public string Language
        {
            get => _language;
            set => Set(ref _language, value);
        }

        private string _theme = "Windows 95-98";
        public string Theme
        {
            get => _theme;
            set => Set(ref _theme, value);
        }

        private bool _showInputLanguage = false;
        public bool ShowInputLanguage
        {
            get => _showInputLanguage;
            set => Set(ref _showInputLanguage, value);
        }

        private bool _showClock = true;
        public bool ShowClock
        {
            get => _showClock;
            set => Set(ref _showClock, value);
        }

        private bool _overrideClockFormat = false;
        public bool OverrideClockFormat
        {
            get => _overrideClockFormat;
            set => Set(ref _overrideClockFormat, value);
        }

        private string _clockFormat = "ddd MMM d  h:mm:ss tt";
        public string ClockFormat
        {
            get => _clockFormat;
            set => Set(ref _clockFormat, value);
        }

        private bool _overrideAMPMDesignators = false;
        public bool OverrideAMPMDesignators
        {
            get => _overrideAMPMDesignators;
            set => Set(ref _overrideAMPMDesignators, value);
        }

        private string _amDesignator = "a.m.";
        public string AMDesignator
        {
            get => _amDesignator;
            set => Set(ref _amDesignator, value);
        }

        private string _pmDesignator = "p.m.";
        public string PMDesignator
        {
            get => _pmDesignator;
            set => Set(ref _pmDesignator, value);
        }

        private bool _showDesktopButton = false;
        public bool ShowDesktopButton
        {
            get => _showDesktopButton;
            set => Set(ref _showDesktopButton, value);
        }

        private bool _peekAtDesktop = false;
        public bool PeekAtDesktop
        {
            get => _peekAtDesktop;
            set => Set(ref _peekAtDesktop, value);
        }

        private bool _showMultiMon = false;
        public bool ShowMultiMon
        {
            get => _showMultiMon;
            set => Set(ref _showMultiMon, value);
        }

        private bool _showQuickLaunch = true;
        public bool ShowQuickLaunch
        {
            get => _showQuickLaunch;
            set => Set(ref _showQuickLaunch, value);
        }

        private string _quickLaunchPath = "%appdata%\\Microsoft\\Internet Explorer\\Quick Launch\\User Pinned\\TaskBar";
        public string QuickLaunchPath
        {
            get => _quickLaunchPath;
            set => Set(ref _quickLaunchPath, value);
        }

        private bool _collapseNotifyIcons = false;
        public bool CollapseNotifyIcons
        {
            get => _collapseNotifyIcons;
            set => Set(ref _collapseNotifyIcons, value);
        }

        private List<string> _invertNotifyIcons = new List<string> { NotificationArea.HARDWARE_GUID, NotificationArea.UPDATE_GUID, NotificationArea.MICROPHONE_GUID, NotificationArea.LOCATION_GUID, NotificationArea.MEETNOW_GUID, NotificationArea.NETWORK_GUID, NotificationArea.POWER_GUID, NotificationArea.VOLUME_GUID };
        public List<string> InvertNotifyIcons
        {
            get => _invertNotifyIcons;
            set => Set(ref _invertNotifyIcons, value);
        }

        private List<NotifyIconBehaviorSetting> _notifyIconBehaviors = new List<NotifyIconBehaviorSetting>
        {
            new NotifyIconBehaviorSetting
            {
                Identifier = NotificationArea.HEALTH_GUID,
                Behavior = NotifyIconBehavior.AlwaysShow
            },
            new NotifyIconBehaviorSetting
            {
                Identifier = NotificationArea.POWER_GUID,
                Behavior = NotifyIconBehavior.AlwaysShow
            },
            new NotifyIconBehaviorSetting
            {
                Identifier = NotificationArea.NETWORK_GUID,
                Behavior = NotifyIconBehavior.AlwaysShow
            },
            new NotifyIconBehaviorSetting
            {
                Identifier = NotificationArea.VOLUME_GUID,
                Behavior = NotifyIconBehavior.AlwaysShow
            },
        };
        public List<NotifyIconBehaviorSetting> NotifyIconBehaviors
        {
            get => _notifyIconBehaviors;
            set => Set(ref _notifyIconBehaviors, value);
        }

        private List<string> _notifyIconOrder = new List<string>();
        public List<string> NotifyIconOrder
        {
            get => _notifyIconOrder;
            set => Set(ref _notifyIconOrder, value);
        }

        private bool _allowFontSmoothing = false;
        public bool AllowFontSmoothing
        {
            get => _allowFontSmoothing;
            set => Set(ref _allowFontSmoothing, value);
        }

        private bool _allowFontSmoothingMenu = true;
        public bool AllowFontSmoothingMenu
        {
            get => _allowFontSmoothingMenu;
            set => Set(ref _allowFontSmoothingMenu, value);
        }

        private bool _useSoftwareRendering = false;
        public bool UseSoftwareRendering
        {
            get => _useSoftwareRendering;
            set => Set(ref _useSoftwareRendering, value);
        }

        private AppBarEdge _edge = AppBarEdge.Bottom;
        public AppBarEdge Edge
        {
            get => _edge;
            set => SetEnum(ref _edge, value);
        }

        private int _rowCount = 1;
        public int RowCount
        {
            get => _rowCount;
            set => Set(ref _rowCount, value);
        }

        private int _rowLimit = 5;
        public int RowLimit
        {
            get => _rowLimit;
            set => Set(ref _rowLimit, value);
        }

        private int _taskbarWidth = 1;
        public int TaskbarWidth
        {
            get => _taskbarWidth;
            set => Set(ref _taskbarWidth, value);
        }

        private int _taskbarWidthLimit = 7;
        public int TaskbarWidthLimit
        {
            get => _taskbarWidthLimit;
            set => Set(ref _taskbarWidthLimit, value);
        }

        private List<string> _quickLaunchOrder = [];
        public List<string> QuickLaunchOrder
        {
            get => _quickLaunchOrder;
            set => Set(ref _quickLaunchOrder, value);
        }

        private bool _showTaskThumbnails = false;
        public bool ShowTaskThumbnails
        {
            get => _showTaskThumbnails;
            set => Set(ref _showTaskThumbnails, value);
        }

        private MultiMonOption _multiMonMode = MultiMonOption.AllTaskbars;
        public MultiMonOption MultiMonMode
        {
            get => _multiMonMode;
            set => SetEnum(ref _multiMonMode, value);
        }

        private double _taskbarScale = 1.0;
        public double TaskbarScale
        {
            get => _taskbarScale;
            set => Set(ref _taskbarScale, value);
        }

        private bool _debugLogging = false;
        public bool DebugLogging
        {
            get => _debugLogging;
            set => Set(ref _debugLogging, value);
        }

        private bool _autoHide = false;
        public bool AutoHide
        {
            get => _autoHide;
            set => Set(ref _autoHide, value);
        }

        // Alt+T turns AutoHide on and off
        private bool _autoHideHotkey = false;
        public bool AutoHideHotkey
        {
            get => _autoHideHotkey;
            set => Set(ref _autoHideHotkey, value);
        }

        private QuickLaunchPositionOption _quickLaunchPosition = QuickLaunchPositionOption.Start;
        public QuickLaunchPositionOption QuickLaunchPosition
        {
            get => _quickLaunchPosition;
            set => SetEnum(ref _quickLaunchPosition, value);
        }

        // The most icons to show, or 0 for all that fit. A menu has the others.
        private int _quickLaunchLimit = 0;
        public int QuickLaunchLimit
        {
            get => _quickLaunchLimit;
            set => Set(ref _quickLaunchLimit, Math.Clamp(value, 0, MaxQuickLaunchLimit));
        }

        // With several rows, instead of column by column
        private bool _quickLaunchFillsRows = false;
        public bool QuickLaunchFillsRows
        {
            get => _quickLaunchFillsRows;
            set => Set(ref _quickLaunchFillsRows, value);
        }

        // Only for displays that have something different
        private List<DisplaySettings> _displays = [];
        public List<DisplaySettings> Displays
        {
            get => _displays;
            set => Set(ref _displays, value ?? []);
        }

        /// <summary>
        /// Gets what a display has different, or null if there is nothing.
        /// </summary>
        public DisplaySettings GetDisplay(AppBarScreen screen)
        {
            return ShowMultiMon && screen != null ? GetDisplay(MonitorIdentifier.GetMonitorId(screen.DeviceName)) : null;
        }

        public DisplaySettings GetDisplay(string monitor)
        {
            return _displays.Find(display => display.Monitor == monitor);
        }

        /// <summary>
        /// Changes what a display has different.
        /// </summary>
        public void ChangeDisplay(string monitor, Action<DisplaySettings> change)
        {
            DisplaySettings display = GetDisplay(monitor)?.Clone() ?? new DisplaySettings { Monitor = monitor };
            change(display);
            // A new list, because that is how everything else finds out
            Displays = [.. _displays.FindAll(other => other.Monitor != monitor), display];
        }

        /// <summary>
        /// Makes a display the same as the others again.
        /// </summary>
        public void ResetDisplay(string monitor)
        {
            Displays = _displays.FindAll(other => other.Monitor != monitor);
        }

        private TaskGroupingOption _taskGrouping = TaskGroupingOption.Never;
        public TaskGroupingOption TaskGrouping
        {
            get => _taskGrouping;
            set => SetEnum(ref _taskGrouping, value);
        }

        private bool _sortTasksByProgram = false;
        public bool SortTasksByProgram
        {
            get => _sortTasksByProgram;
            set => Set(ref _sortTasksByProgram, value);
        }

        private bool _lockTaskbar = false;
        public bool LockTaskbar
        {
            get => _lockTaskbar;
            set => Set(ref _lockTaskbar, value);
        }

        private InvertIconsOption _invertIconsMode = EnvironmentHelper.IsWindows10OrBetter ? InvertIconsOption.WhenNeededByTheme : InvertIconsOption.Never;
        public InvertIconsOption InvertIconsMode
        {
            get => _invertIconsMode;
            set => SetEnum(ref _invertIconsMode, value);
        }

        private bool _showTaskBadges = true;
        public bool ShowTaskBadges
        {
            get => _showTaskBadges;
            set => Set(ref _showTaskBadges, value);
        }

        private TaskMiddleClickOption _taskMiddleClickAction = TaskMiddleClickOption.OpenNewInstance;
        public TaskMiddleClickOption TaskMiddleClickAction
        {
            get => _taskMiddleClickAction;
            set => SetEnum(ref _taskMiddleClickAction, value);
        }

        private TaskWheelActionOption _taskWheelAction = TaskWheelActionOption.DoNothing;
        public TaskWheelActionOption TaskWheelAction
        {
            get => _taskWheelAction;
            set => SetEnum(ref _taskWheelAction, value);
        }

        private ClockClickOption _clockClickAction = EnvironmentHelper.IsWindows10OrBetter ? ClockClickOption.OpenNotificationCenter : ClockClickOption.DoNothing;
        public ClockClickOption ClockClickAction
        {
            get
            {
                // On Windows versions prior to 10, neither the Modern calendar nor the Notification Center is available
                if (!EnvironmentHelper.IsWindows10OrBetter && _clockClickAction > ClockClickOption.OpenAeroCalendar)
                {
                    return ClockClickOption.DoNothing;
                }

                return _clockClickAction;
            }
            set => SetEnum(ref _clockClickAction, value);
        }

        // These come from the original RetroBar and would replace this fork, so this is off.
        // It is not CheckForUpdates like there, because that is on in the settings that people already have.
        private bool _checkForOriginalUpdates = false;
        public bool CheckForOriginalUpdates
        {
            get => _checkForOriginalUpdates;
            set => Set(ref _checkForOriginalUpdates, value);
        }

        private bool _showExitMenuItem = true;
        public bool ShowExitMenuItem
        {
            get => _showExitMenuItem;
            set => Set(ref _showExitMenuItem, value);
        }

        private bool _showEndTaskButton = false;
        public bool ShowEndTaskButton
        {
            get => _showEndTaskButton;
            set => Set(ref _showEndTaskButton, value);
        }

        private bool _showStartButtonMultiMon = false;
        public bool ShowStartButtonMultiMon
        {
            get => _showStartButtonMultiMon;
            set => Set(ref _showStartButtonMultiMon, value);
        }

        private bool _useThemedStartMenu = true;
        public bool UseThemedStartMenu
        {
            get => _useThemedStartMenu;
            set => Set(ref _useThemedStartMenu, value);
        }

        private bool _themedStartMenuWindowsKey = true;
        public bool ThemedStartMenuWindowsKey
        {
            get => _themedStartMenuWindowsKey;
            set => Set(ref _themedStartMenuWindowsKey, value);
        }

        private bool _showStartMenuRecentPrograms = true;
        public bool ShowStartMenuRecentPrograms
        {
            get => _showStartMenuRecentPrograms;
            set => Set(ref _showStartMenuRecentPrograms, value);
        }

        // Only for the Windows 10 layout
        private bool _showStartMenuRecentlyAdded = true;
        public bool ShowStartMenuRecentlyAdded
        {
            get => _showStartMenuRecentlyAdded;
            set => Set(ref _showStartMenuRecentlyAdded, value);
        }

        // Only for themes that have these styles
        private StartMenuSubmenuStyle _startMenuSubmenuStyle = StartMenuSubmenuStyle.Black;
        public StartMenuSubmenuStyle StartMenuSubmenuStyle
        {
            get => _startMenuSubmenuStyle;
            set => Set(ref _startMenuSubmenuStyle, value);
        }

        // Only for themes that can have more than one
        private StartMenuLayout _startMenuLayout = StartMenuLayout.Theme;
        public StartMenuLayout StartMenuLayout
        {
            get => _startMenuLayout;
            set => Set(ref _startMenuLayout, value);
        }

        private bool _showWindowBorders = false;
        public bool ShowWindowBorders
        {
            get => _showWindowBorders;
            set => Set(ref _showWindowBorders, value);
        }

        private bool _useThemedTrayMenus = true;
        public bool UseThemedTrayMenus
        {
            get => _useThemedTrayMenus;
            set => Set(ref _useThemedTrayMenus, value);
        }

        private bool _useThemedVolume = true;
        public bool UseThemedVolume
        {
            get => _useThemedVolume;
            set => Set(ref _useThemedVolume, value);
        }

        // Empty to use the theme of the taskbar
        private string _windowBordersTheme = "";
        public string WindowBordersTheme
        {
            get => _windowBordersTheme;
            set => Set(ref _windowBordersTheme, value ?? "");
        }

        // Only for themes that have a moving background
        private bool _animateStartMenuBackground = true;
        public bool AnimateStartMenuBackground
        {
            get => _animateStartMenuBackground;
            set => Set(ref _animateStartMenuBackground, value);
        }

        // Instead of the logo that some themes have
        private bool _showStartMenuUserName = false;
        public bool ShowStartMenuUserName
        {
            get => _showStartMenuUserName;
            set => Set(ref _showStartMenuUserName, value);
        }

        // Without it, shutting down happens right away
        private bool _showStartMenuShutDownDialog = true;
        public bool ShowStartMenuShutDownDialog
        {
            get => _showStartMenuShutDownDialog;
            set => Set(ref _showStartMenuShutDownDialog, value);
        }

        private int _startMenuPinnedLimit = 20;
        public int StartMenuPinnedLimit
        {
            get => _startMenuPinnedLimit;
            set => Set(ref _startMenuPinnedLimit, Math.Clamp(value, 1, MaxStartMenuPinnedLimit));
        }

        // 0 to have as many as the menu of the theme had in Windows
        private int _startMenuRecentLimit = 0;
        public int StartMenuRecentLimit
        {
            get => _startMenuRecentLimit;
            set => Set(ref _startMenuRecentLimit, Math.Clamp(value, 0, MaxStartMenuRecentLimit));
        }

        // Empty to use the theme of the taskbar
        private string _startMenuTheme = "";
        public string StartMenuTheme
        {
            get => _startMenuTheme;
            set => Set(ref _startMenuTheme, value ?? "");
        }

        private bool _openAllProgramsInFlyout = false;
        public bool OpenAllProgramsInFlyout
        {
            get => _openAllProgramsInFlyout;
            set => Set(ref _openAllProgramsInFlyout, value);
        }

        private StartMenuProgramOrder _startMenuProgramOrder = StartMenuProgramOrder.Folder;
        public StartMenuProgramOrder StartMenuProgramOrder
        {
            get => _startMenuProgramOrder;
            set => Set(ref _startMenuProgramOrder, value);
        }

        private bool _autoHideTransparent = false;
        public bool AutoHideTransparent
        {
            get => _autoHideTransparent;
            set => Set(ref _autoHideTransparent, value);
        }

        private bool _slideTaskbarButtons = false;
        public bool SlideTaskbarButtons
        {
            get => _slideTaskbarButtons;
            set => Set(ref _slideTaskbarButtons, value);
        }

        private bool _showClockSeconds = false;
        public bool ShowClockSeconds
        {
            get => _showClockSeconds;
            set => Set(ref _showClockSeconds, value);
        }

        private WinNumHotkeysOption _winNumHotkeysAction = WinNumHotkeysOption.WindowsDefault;
        public WinNumHotkeysOption WinNumHotkeysAction
        {
            get => _winNumHotkeysAction;
            set => SetEnum(ref _winNumHotkeysAction, value);
        }

        private bool _allowBlurBehind = true;
        public bool AllowBlurBehind
        {
            get => _allowBlurBehind;
            set => Set(ref _allowBlurBehind, value);
        }
        
        private bool _allowAlternateMaximizedAppearance = true;
        public bool AllowAlternateMaximizedAppearance
        {
          get => _allowAlternateMaximizedAppearance;
          set => Set(ref _allowAlternateMaximizedAppearance, value);
        }
        #endregion
        
        #region Old Properties
        public bool? MiddleMouseToClose
        {
            get => null;
            set
            {
                // Migrate to TaskMiddleClickAction
                if (value != null)
                {
                    TaskMiddleClickAction = (bool)value ? TaskMiddleClickOption.CloseTask : TaskMiddleClickOption.OpenNewInstance;
                    _migrationPerformed = true;
                }
            }
        }

        public string[] PinnedNotifyIcons
        {
            get => [];
            set
            {
                // Migrate to NotifyIconBehaviors
                if (value?.Length > 0)
                {
                    var newSettings = new List<NotifyIconBehaviorSetting>();

                    foreach (var identifier in value)
                    {
                        newSettings.Add(new NotifyIconBehaviorSetting
                        {
                            Identifier = identifier,
                            Behavior = NotifyIconBehavior.AlwaysShow
                        });
                    }

                    NotifyIconBehaviors = newSettings;
                    _migrationPerformed = true;
                }
            }
        }
        #endregion
    }

    #region Enums
    public enum InvertIconsOption
    {
        WhenNeededByTheme,
        Always,
        Never
    }

    // Themes have the colors of each style, except for the first one, which is how they normally look
    public enum StartMenuSubmenuStyle
    {
        Black,
        Metallic,
        White,
        Grey,
        Carbon
    }

    public enum StartMenuLayout
    {
        Theme,
        WindowsXP,
        Windows10
    }

    public enum StartMenuProgramOrder
    {
        Folder,
        Name,
        MostUsed,
        DateInstalled
    }

    public enum MultiMonOption
    {
        AllTaskbars,
        SameAsWindow,
        SameAsWindowAndPrimary
    }

    public enum TaskMiddleClickOption
    {
        DoNothing,
        OpenNewInstance,
        CloseTask
    }
    public enum TaskWheelActionOption
    {
        DoNothing,
        ShowHideWindow
    }

    public enum QuickLaunchPositionOption
    {
        Start,
        End,
        // A row of its own, or a column if the taskbar is on the left or right
        RowAtEdge,
        RowAtCenter
    }

    public enum TaskGroupingOption
    {
        Never,
        WhenFull,
        Always
    }

    public enum ClockClickOption
    {
        DoNothing,
        OpenAeroCalendar,
        OpenModernCalendar,
        OpenNotificationCenter,
        OpenThemedCalendar,
    }

    public enum WinNumHotkeysOption
    {
        WindowsDefault,
        SwitchTasks,
        InvokeQuickLaunch,
    }

    public enum NotifyIconBehavior
    {
        HideWhenInactive,
        AlwaysHide,
        AlwaysShow,
        Remove
    }
    #endregion

    #region Structs
    public struct NotifyIconBehaviorSetting
    {
        public string Identifier {  get; set; }
        public NotifyIconBehavior Behavior { get; set; }
    }
    #endregion
}
