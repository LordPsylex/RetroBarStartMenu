using ManagedShell.AppBar;
using ManagedShell.Common.Enums;
using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using ManagedShell.Interop;
using ManagedShell.ShellFolders;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LogoText = RetroBar.Controls.LogoText;
using static RetroBar.Utilities.ThemeResources;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// A Start menu drawn by RetroBar, so that it follows the RetroBar theme.
    /// The window is kept and hidden between uses, because creating it is the slow part of opening it.
    /// </summary>
    public partial class StartMenuWindow : Window
    {
        private const string SettingsAppPath = @"shell:AppsFolder\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel";
        private const string RunDialogPath = "shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}";
        private const string StoreAppPath = StartMenuProgram.StoreAppPrefix + "Microsoft.WindowsStore_8wekyb3d8bbwe!App";
        private const string HelpUrl = "https://support.microsoft.com/windows";
        private const double AllProgramsOverlap = 38;
        private const int MaxFrequentPrograms = 6;
        // Heights of the rows in the left column, and of everything else in the menu
        private const double ProgramHeight = 40;
        private const double CompactProgramHeight = 28;
        private const double TwoColumnOtherHeight = 170;
        private const double ClassicItemHeight = 32;
        private const double CompactClassicItemHeight = 22;
        private const double ClassicOtherHeight = 320;
        private const int MaxRecentDocuments = 15;

        /// <summary>
        /// The menu itself is the first level. Each open submenu adds one more.
        /// </summary>
        private class MenuLevel
        {
            public StartMenuItem Owner;
            public Popup Popup;
            public List<StartMenuItem> Items = [];
            public StartMenuItem Current;
        }

        private readonly List<MenuLevel> _levels = [new MenuLevel()];
        private readonly DispatcherTimer _hoverTimer;
        private readonly Dictionary<string, string> _shellNames = new();

        private bool _allowClose;
        private bool _twoColumn;
        private bool _xpItems;
        private ResourceDictionary _appliedTheme;
        private bool _vista;
        private IntPtr _handle;
        private IntPtr _foregroundWhenOpened;
        private StartMenuItem _hoverItem;
        private StartMenuItem _dragItem;
        private Point _dragStart;
        private bool _isDragging;
        private readonly DispatcherTimer _hideTimer;
        private StartMenuSlide _slide;
        private int _openCount;
        private System.Drawing.Point _lastMousePosition;
        private Taskbar _taskbar;

        public bool IsOpen { get; private set; }

        public IntPtr HMonitor => _taskbar?.Screen?.HMonitor ?? IntPtr.Zero;

        public StartMenuWindow()
        {
            InitializeComponent();

            AllProgramsItem.SubmenuFactory = CreateAllProgramsItems;
            AttachEvents(AllProgramsItem);

            VistaAllProgramsItem.StaysOpen = true;
            VistaAllProgramsItem.Invoked = ToggleVistaAllPrograms;
            AttachEvents(VistaAllProgramsItem);

            _hoverTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(1, SystemParameters.MenuShowDelay))
            };
            _hoverTimer.Tick += HoverTimer_Tick;

            _hideTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50)
            };
            _hideTimer.Tick += HideTimer_Tick;
            StartMenuUser.PictureChanged += StartMenuUser_PictureChanged;
            Closed += (sender, e) =>
            {
                _hideTimer.Stop();
                StartMenuUser.PictureChanged -= StartMenuUser_PictureChanged;
            };

            LoadUser();
        }

        #region Open and close
        /// <summary>
        /// Loads the programs and icons ahead of time, so that the menu is ready the first time it is opened.
        /// </summary>
        public async void Prepare(Taskbar taskbar)
        {
            await StartMenuPrograms.RefreshAsync();

            if (!IsOpen && _taskbar == null)
            {
                _taskbar = taskbar;
                Populate();
            }
        }

        public async void Open(Taskbar taskbar)
        {
            if (IsOpen)
            {
                return;
            }

            int openCount = ++_openCount;
            bool IsCurrent() => IsOpen && openCount == _openCount;

            Task refresh = StartMenuPrograms.RefreshAsync();
            StartMenuIcons.ResetCustomIcons();

            _hideTimer.Stop();
            _taskbar = taskbar;
            _foregroundWhenOpened = NativeMethods.GetForegroundWindow();
            _lastMousePosition = System.Windows.Forms.Cursor.Position;
            IsOpen = true;

            // Move to the right display before layout, so that WPF uses the DPI of that display.
            new WindowInteropHelper(this).EnsureHandle();
            NativeMethods.SetWindowPos(_handle, IntPtr.Zero, taskbar.WindowRect.Left, taskbar.WindowRect.Top, 0, 0,
                (int)(NativeMethods.SetWindowPosFlags.SWP_NOSIZE | NativeMethods.SetWindowPosFlags.SWP_NOZORDER | NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE));

            Opacity = 0;
            Show();
            TakeFocus();
            StartWatchingClicks();

            if (!StartMenuPrograms.IsLoaded)
            {
                await Task.WhenAny(refresh, Task.Delay(500));

                if (!IsCurrent())
                {
                    return;
                }
            }

            bool wasLoaded = StartMenuPrograms.IsLoaded;
            Populate();
            TenListScroller.ScrollToTop();
            TenScene.Reset();
            TwoColumnScene.Reset();

            if (_vista)
            {
                SearchBox.Focus();
            }

            // Icons that are not there yet would pop in after the animation
            await StartMenuIcons.WaitForLoading(200);

            if (!IsCurrent())
            {
                return;
            }

            // Let the window reach its final size, since the animation ends exactly there
            UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Loaded);

            if (!IsCurrent())
            {
                return;
            }

            UpdatePosition();
            StartSlide();

            if (!wasLoaded)
            {
                // First use: the menu opened before the programs were known.
                await refresh;

                if (IsCurrent())
                {
                    Populate();
                }
            }
        }

        public void HideMenu()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            StopWatchingClicks();
            StopPicture();
            StopScene();
            StopDrag();
            // Like Windows 10, folders are closed again the next time
            _tenOpenFolders.Clear();
            _slide?.Stop();
            _slide = null;
            StopFade();
            CloseLevelsAfter(0);
            SetCurrent(_levels[0], null);

            // Windows keeps the last image of a transparent window, and shows it for a moment the next time it opens.
            // Let it draw an empty image before hiding it.
            Opacity = 0;
            _hideTimer.Start();
        }

        private void HideTimer_Tick(object sender, EventArgs e)
        {
            _hideTimer.Stop();

            if (!IsOpen)
            {
                Hide();
            }
        }

        private void StartSlide()
        {
            if (_vista)
            {
                FadeIn();
                return;
            }

            NativeMethods.GetWindowRect(_handle, out NativeMethods.Rect target);

            if (!SystemParameters.ClientAreaAnimation || target.Width <= 0 || target.Height <= 0)
            {
                // Animations are turned off in Windows
                Opacity = 1;
                StartPicture();
                return;
            }

            double dpi = 96 * _taskbar.DpiScale;
            RenderTargetBitmap rendered = new RenderTargetBitmap(target.Width, target.Height, dpi, dpi, PixelFormats.Pbgra32);
            rendered.Render(Root);

            BitmapSource picture = rendered;
            if (FlowDirection == FlowDirection.RightToLeft)
            {
                // Right to left windows are drawn mirrored, and only flipped when shown
                picture = new TransformedBitmap(rendered, new ScaleTransform(-1, 1));
            }

            StartMenuSlide slide = null;
            slide = new StartMenuSlide(picture, target, _taskbar.AppBarEdge, () => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_slide == slide)
                {
                    FinishSlide();
                }
            })));
            _slide = slide;
            slide.Start();
        }

        /// <summary>
        /// Replaces the picture that was sliding with the real menu, which is in the same place.
        /// </summary>
        private async void FinishSlide()
        {
            if (_slide == null)
            {
                return;
            }

            StartMenuSlide slide = _slide;
            _slide = null;
            Opacity = 1;
            StartPicture();
            StartScene();

            // Give the menu time to be drawn before the picture goes away
            await Task.Delay(80);
            slide.Stop();
        }

        public void CloseForGood()
        {
            HideMenu();
            _allowClose = true;
            _glass?.Close();
            _glass = null;
            Close();
        }

        /// <summary>
        /// Normally the menu closes when it is deactivated. This covers the case where Windows did not let it activate.
        /// </summary>
        public void CloseIfForegroundChanged()
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();

            if (IsOpen && foreground != IntPtr.Zero && foreground != _handle && foreground != _foregroundWhenOpened)
            {
                HideMenu();
            }
        }

        private void TakeFocus()
        {
            TakeForeground(this, _handle);
            Focus();
        }

        internal static void TakeForeground(Window window, IntPtr handle)
        {
            window.Activate();

            if (NativeMethods.GetForegroundWindow() != handle)
            {
                // Windows only lets a process take the foreground if it made the last input, such as when opened by the
                // Windows key. An empty input event is enough to qualify.
                NativeMethods.SendInput(1, new NativeMethods.INPUT[1], Marshal.SizeOf(typeof(NativeMethods.INPUT)));
                NativeMethods.SetForegroundWindow(handle);
            }
        }

        private void UpdatePosition()
        {
            if (_taskbar == null || _handle == IntPtr.Zero)
            {
                return;
            }

            NativeMethods.GetWindowRect(_handle, out NativeMethods.Rect menu);
            (int x, int y) = GetPosition(menu.Width, menu.Height);

            if (x == menu.Left && y == menu.Top)
            {
                return;
            }

            NativeMethods.SetWindowPos(_handle, IntPtr.Zero, x, y, 0, 0,
                (int)(NativeMethods.SetWindowPosFlags.SWP_NOSIZE | NativeMethods.SetWindowPosFlags.SWP_NOZORDER | NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE));
        }

        /// <summary>
        /// Gets where a menu of the given size belongs, so that it touches the taskbar.
        /// </summary>
        private (int, int) GetPosition(int width, int height)
        {
            NativeMethods.Rect taskbar = _taskbar.WindowRect;
            int x = FlowDirection == FlowDirection.RightToLeft ? taskbar.Right - width : taskbar.Left;

            return _taskbar.AppBarEdge switch
            {
                AppBarEdge.Left => (taskbar.Right, taskbar.Top),
                AppBarEdge.Right => (taskbar.Left - width, taskbar.Top),
                AppBarEdge.Top => (x, taskbar.Bottom),
                _ => (x, taskbar.Top - height)
            };
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == (int)NativeMethods.WM.WINDOWPOSCHANGING && IsOpen && _taskbar != null)
            {
                NativeMethods.WINDOWPOS position = NativeMethods.WINDOWPOS.FromMessage(lParam);

                if ((position.flags & NativeMethods.SetWindowPosFlags.SWP_NOSIZE) == 0)
                {
                    // The menu is about to change size, such as when a program is pinned. Windows would keep the top in place
                    // and let the bottom run over the taskbar. Move it in the same step, so that it never shows in the wrong place.
                    (position.x, position.y) = GetPosition(position.cx, position.cy);
                    position.flags &= ~NativeMethods.SetWindowPosFlags.SWP_NOMOVE;
                    position.UpdateMessage(lParam);
                }
            }

            return IntPtr.Zero;
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            _handle = new WindowInteropHelper(this).Handle;
            WindowHelper.HideWindowFromTasks(_handle);
            HwndSource.FromHwnd(_handle).AddHook(WndProc);
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            HideMenu();
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (!_allowClose)
            {
                // Alt+F4
                e.Cancel = true;
                HideMenu();
            }
        }
        #endregion

        #region Contents
        private async void LoadUser()
        {
            UserName.Text = Environment.UserName;
            UserPictureFrame.Visibility = Visibility.Collapsed;

            await LoadPicture();

            // On a work network, looking up the name can take a while
            UserName.Text = await Task.Run(() => StartMenuUser.GetDisplayName());
            ShowHeader();
        }

        private void ShowHeader()
        {
            bool hasLogo = StartMenuTheme.GetFlag("StartMenuHasLogo");
            bool showName = !hasLogo || Settings.Instance.ShowStartMenuUserName;

            // Names with characters that the logo has no letters for are in a normal font
            bool useLogoLetters = hasLogo && showName && LogoText.CanDraw(UserName.Text);

            HeaderLogo.Visibility = showName ? Visibility.Collapsed : Visibility.Visible;
            HeaderEmblem.Visibility = hasLogo && showName ? Visibility.Visible : Visibility.Collapsed;
            LogoUserName.Visibility = useLogoLetters ? Visibility.Visible : Visibility.Collapsed;
            UserName.Visibility = showName && !useLogoLetters ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Populate()
        {
            CloseLevelsAfter(0);
            SetCurrent(_levels[0], null);

            ApplyTheme();

            ShowHeader();

            _twoColumn = StartMenuTheme.GetFlag("StartMenuTwoColumn");
            _xpItems = _twoColumn && StartMenuTheme.GetFlag("StartMenuXpItems");
            _vista = _twoColumn && StartMenuTheme.GetFlag("StartMenuVistaLayout");
            VistaLayout.Visibility = _vista ? Visibility.Visible : Visibility.Collapsed;
            TwoColumnLayout.Visibility = _twoColumn && !_vista ? Visibility.Visible : Visibility.Collapsed;
            ClassicLayout.Visibility = _twoColumn ? Visibility.Collapsed : Visibility.Visible;
            _ten = _twoColumn && !_vista && StartMenuTheme.UsesTenLayout();
            ShowTenLayout();
            ShowScene();

            ProgramsPanel.Children.Clear();
            PlacesPanel.Children.Clear();
            FooterPanel.Children.Clear();
            ClassicPanel.Children.Clear();
            VistaProgramsPanel.Children.Clear();
            VistaPlacesPanel.Children.Clear();
            VistaPowerPanel.Children.Clear();

            if (!_vista)
            {
                _glass?.HideGlass();
            }

            if (_vista)
            {
                PopulateVista();
            }
            else if (_ten)
            {
                PopulateTen();
            }
            else if (_twoColumn)
            {
                PopulateTwoColumn();
            }
            else
            {
                PopulateClassic();
            }
        }

        /// <summary>
        /// Puts the moving background of the theme in place, if it has one and it is turned on.
        /// </summary>
        private void ShowScene()
        {
            StartMenuScene scene = _twoColumn && !_vista && Settings.Instance.AnimateStartMenuBackground ? StartMenuTheme.GetScene() : null;
            StartMenuScene twoColumnScene = _ten ? null : scene;
            TenScene.SetScene(_ten ? scene : null);
            TwoColumnScene.SetScene(twoColumnScene);

            // It is one picture behind both columns, in place of their own
            if (twoColumnScene != null)
            {
                ProgramsColumn.Background = Brushes.Transparent;
                PlacesColumn.Background = Brushes.Transparent;
            }
            else
            {
                ProgramsColumn.SetResourceReference(Border.BackgroundProperty, "StartMenuLeftBackground");
                PlacesColumn.SetResourceReference(Border.BackgroundProperty, "StartMenuRightBackground");
            }
        }

        private void StartScene()
        {
            TenScene.Start();
            TwoColumnScene.Start();
        }

        private void StopScene()
        {
            TenScene.Stop();
            TwoColumnScene.Stop();
        }

        /// <summary>
        /// Uses the theme that was chosen for the menu, if it is not the one of the taskbar.
        /// </summary>
        private void ApplyTheme()
        {
            StartMenuTheme.Update();

            if (_appliedTheme == StartMenuTheme.Current)
            {
                return;
            }

            if (_appliedTheme != null)
            {
                Resources.MergedDictionaries.Remove(_appliedTheme);
            }

            _appliedTheme = StartMenuTheme.Current;
            StartMenuTheme.Apply(this);
        }

        /// <summary>
        /// Gets how many recent programs there can be. Pinned programs always show, so these get what is left of the display.
        /// </summary>
        /// <param name="themeLimit">How many there are if the user has not chosen a number.</param>
        private static int GetRecentCount(double programsHeight, int pinnedCount, int themeLimit)
        {
            if (!Settings.Instance.ShowStartMenuRecentPrograms)
            {
                return 0;
            }

            int chosen = Settings.Instance.StartMenuRecentLimit;
            // The rows get smaller if that is what it takes to show as many as the user wants
            int rows = (int)(programsHeight / (chosen > 0 ? CompactProgramHeight : ProgramHeight));
            return Math.Clamp(rows - pinnedCount, 0, chosen > 0 ? chosen : themeLimit);
        }

        /// <summary>
        /// Makes a program smaller, for when there are too many to fit.
        /// </summary>
        private static void MakeCompact(StartMenuItem item)
        {
            item.IconSize = 24;
            item.Padding = new Thickness(4, 0, 4, 0);
            item.MinHeight = CompactProgramHeight;
        }

        /// <summary>
        /// Rebuilds the menu once the context menu has finished closing, since the context menu belongs to an item being replaced.
        /// </summary>
        private void PopulateLater()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (IsOpen)
                {
                    double scrolled = TenListScroller.VerticalOffset;
                    Populate();

                    if (_ten)
                    {
                        TenListScroller.ScrollToVerticalOffset(scrolled);
                    }
                }
            }));
        }

        private void PopulateTwoColumn()
        {
            List<StartMenuItem> pinned = CreateDefaultAppItems("StartMenuTwoColumnProgram")
                .Concat(CreatePinnedItems("StartMenuTwoColumnProgram").Take(Settings.Instance.StartMenuPinnedLimit))
                .ToList();
            List<string> defaultAppNames = pinned.Where(item => item.IsDefaultApp).Select(item => item.Program.Name).ToList();

            (double top, double bottom) = GetVerticalSpace();
            double programsHeight = Math.Max(ProgramHeight * 3, bottom - top - TwoColumnOtherHeight);
            int recentCount = GetRecentCount(programsHeight, pinned.Count, MaxFrequentPrograms);
            List<StartMenuItem> frequent = StartMenuPrograms.GetFrequent(recentCount, defaultAppNames)
                .Select(program => CreateProgramItem(program, "StartMenuTwoColumnProgram", IconSize.Large))
                .ToList();

            ProgramsScroller.MaxHeight = programsHeight;

            if ((pinned.Count + frequent.Count) * ProgramHeight > programsHeight)
            {
                foreach (StartMenuItem item in pinned.Concat(frequent))
                {
                    MakeCompact(item);
                }
            }

            foreach (StartMenuItem item in pinned)
            {
                item.FontWeight = FontWeights.Bold;
                ProgramsPanel.Children.Add(item);
            }

            if (pinned.Count > 0 && frequent.Count > 0)
            {
                ProgramsPanel.Children.Add(CreateSeparator());
            }

            foreach (StartMenuItem item in frequent)
            {
                item.IsRecentItem = true;
                ProgramsPanel.Children.Add(item);
            }

            if (_xpItems)
            {
                PopulateXpPlaces("StartMenuTwoColumnPlace");
            }
            else
            {
                PopulatePlaces("StartMenuTwoColumnPlace");
            }

            FooterPanel.Children.Add(CreateLogOffItem("StartMenuTwoColumnFooterItem"));
            FooterPanel.Children.Add(CreateShutDownItem("StartMenuTwoColumnFooterItem", GetText(_xpItems ? "start_menu_turn_off" : "start_menu_shut_down")));

            SetMainItems(ProgramsPanel.Children.OfType<StartMenuItem>()
                .Append(AllProgramsItem)
                .Concat(PlacesPanel.Children.OfType<StartMenuItem>())
                .Concat(FooterPanel.Children.OfType<StartMenuItem>()));
        }

        /// <summary>
        /// The right column as it was in Windows XP.
        /// </summary>
        private void PopulateXpPlaces(string style)
        {
            AddPlaces(true,
                CreatePlaceItem("shell:Personal", "documents", GetText("start_menu_my_documents"), style),
                CreateRecentItem(style, GetText("start_menu_my_recent_documents")),
                CreatePlaceItem("shell:My Pictures", "pictures", GetText("start_menu_my_pictures"), style),
                CreatePlaceItem("shell:My Music", "music", GetText("start_menu_my_music"), style),
                CreatePlaceItem("shell:MyComputerFolder", "computer", GetText("start_menu_my_computer"), style));

            PlacesPanel.Children.Add(CreatePlaceSeparator());

            AddPlaces(false,
                CreateControlPanelItem(style),
                CreateDefaultProgramsItem(style),
                CreatePlaceItem("shell:PrintersFolder", "printers", GetText("start_menu_printers"), style));

            PlacesPanel.Children.Add(CreatePlaceSeparator());

            AddPlaces(false,
                CreateHelpItem(style),
                CreateSearchItem(style),
                CreateRunItem(style));
        }

        private void PopulatePlaces(string style)
        {
            AddPlaces(true,
                CreatePlaceItem("shell:Personal", "documents", GetShellName("shell:Personal", "Documents"), style),
                CreatePlaceItem("shell:My Pictures", "pictures", GetShellName("shell:My Pictures", "Pictures"), style),
                CreatePlaceItem("shell:My Music", "music", GetShellName("shell:My Music", "Music"), style),
                CreatePlaceItem("shell:Downloads", "downloads", GetShellName("shell:Downloads", "Downloads"), style),
                CreatePlaceItem("shell:MyComputerFolder", "computer", GetShellName("shell:MyComputerFolder", "Computer"), style));

            PlacesPanel.Children.Add(CreatePlaceSeparator());
            AddPlaces(false, CreateSettingsItems(style).ToArray());
            PlacesPanel.Children.Add(CreatePlaceSeparator());
            AddPlaces(false, CreateSearchItem(style), CreateRunItem(style));
        }

        private void AddPlaces(bool isBold, params StartMenuItem[] items)
        {
            foreach (StartMenuItem item in items)
            {
                if (isBold)
                {
                    item.FontWeight = FontWeights.Bold;
                }
                PlacesPanel.Children.Add(item);
            }
        }

        private void PopulateClassic()
        {
            const string itemStyle = "StartMenuClassicItem";

            // The registry of Windows 11 still says Windows 10
            BannerText.Text = EnvironmentHelper.IsWindows11OrBetter ? "Windows 11" : EnvironmentHelper.WindowsProductName ?? "Windows";

            (double top, double bottom) = GetVerticalSpace();
            // This menu doesn't scroll, so there can't be more than fit
            int rows = Math.Max(1, (int)((bottom - top - ClassicOtherHeight) / CompactClassicItemHeight));
            List<StartMenuItem> pinned = CreatePinnedItems(itemStyle).Take(Math.Min(Settings.Instance.StartMenuPinnedLimit, rows)).ToList();
            bool isCompact = pinned.Count * ClassicItemHeight > bottom - top - ClassicOtherHeight;
            foreach (StartMenuItem item in pinned)
            {
                if (isCompact)
                {
                    item.IconSize = 16;
                    item.Padding = new Thickness(10, 2, 6, 2);
                }
                ClassicPanel.Children.Add(item);
            }
            if (pinned.Count > 0)
            {
                ClassicPanel.Children.Add(CreateSeparator());
            }

            StartMenuItem programs = CreateItem(itemStyle, GetText("start_menu_programs"));
            programs.HasSubmenu = true;
            programs.SubmenuFactory = CreateAllProgramsItems;
            StartMenuIcons.LoadInto(programs, "shell:Programs", IconSize.Large);
            ClassicPanel.Children.Add(programs);

            ClassicPanel.Children.Add(CreatePlaceItem("shell:Personal", "documents", GetShellName("shell:Personal", "Documents"), itemStyle));
            ClassicPanel.Children.Add(CreatePlaceItem("shell:MyComputerFolder", "computer", GetShellName("shell:MyComputerFolder", "Computer"), itemStyle));

            StartMenuItem settings = CreateItem(itemStyle, GetText("start_menu_settings"));
            settings.HasSubmenu = true;
            settings.SubmenuFactory = () => CreateSettingsItems("StartMenuClassicSubItem").Cast<UIElement>().ToList();
            StartMenuIcons.LoadInto(settings, "shell:ControlPanelFolder", IconSize.Large);
            ClassicPanel.Children.Add(settings);

            ClassicPanel.Children.Add(CreateSearchItem(itemStyle));
            ClassicPanel.Children.Add(CreateRunItem(itemStyle));
            ClassicPanel.Children.Add(CreateSeparator());
            ClassicPanel.Children.Add(CreateLogOffItem(itemStyle));
            ClassicPanel.Children.Add(CreateShutDownItem(itemStyle, GetText("start_menu_shut_down")));

            SetMainItems(ClassicPanel.Children.OfType<StartMenuItem>());
        }

        private void SetMainItems(IEnumerable<StartMenuItem> items)
        {
            _levels[0].Items = items.ToList();
        }

        /// <summary>
        /// Gets the top and bottom of the part of the display that the menu can use, in the units used for layout.
        /// </summary>
        private (double, double) GetVerticalSpace()
        {
            double top = _taskbar.AppBarEdge == AppBarEdge.Top ? _taskbar.WindowRect.Bottom : _taskbar.Screen.Bounds.Top;
            double bottom = _taskbar.AppBarEdge == AppBarEdge.Bottom ? _taskbar.WindowRect.Top : _taskbar.Screen.Bounds.Bottom;
            return (top / _taskbar.DpiScale, bottom / _taskbar.DpiScale);
        }

        private List<UIElement> CreateAllProgramsItems()
        {
            if (!StartMenuPrograms.IsLoaded)
            {
                return [CreatePlaceholder("start_menu_loading")];
            }

            List<UIElement> items = [];

            if (_xpItems)
            {
                items.Add(CreateDefaultProgramsItem(SubItemStyle));

                StartMenuProgram store = StartMenuPrograms.Find(StoreAppPath);
                if (store != null)
                {
                    StartMenuItem catalog = CreateItem(SubItemStyle, GetText("start_menu_windows_catalog"));
                    catalog.Invoked = () => ShellHelper.StartProcess(store.Path);
                    SetShellIcon(catalog, "catalog", store.IconPath, IconSize.Small);
                    items.Add(catalog);
                }

                if (EnvironmentHelper.IsWindows10OrBetter)
                {
                    StartMenuItem update = CreateItem(SubItemStyle, GetText("start_menu_windows_update"));
                    update.Invoked = () => ShellHelper.StartProcess("ms-settings:windowsupdate");
                    SetDrawnIcon(update, "update", "StartMenuUpdateIcon");
                    items.Add(update);
                }

                items.Add(CreateSeparator());
            }

            StartMenuProgramOrder order = Settings.Instance.StartMenuProgramOrder;

            if (StartMenuPrograms.StoreApps.Count > 0)
            {
                StartMenuItem storeApps = CreateItem(SubItemStyle, GetText("start_menu_windows_apps"));
                storeApps.HasSubmenu = true;
                storeApps.SubmenuFactory = () => CreateProgramItems(StartMenuPrograms.Organize(StartMenuPrograms.StoreApps, order));
                SetDrawnIcon(storeApps, "programfolder", "StartMenuProgramFolderIcon");
                items.Add(storeApps);

                if (!_xpItems)
                {
                    items.Add(CreateSeparator());
                }
            }

            items.AddRange(CreateProgramItems(StartMenuPrograms.Organize(StartMenuPrograms.Programs, order)));

            return items;
        }

        private List<UIElement> CreateProgramItems(List<StartMenuProgram> programs)
        {
            if (programs.Count == 0)
            {
                return [CreatePlaceholder("start_menu_empty")];
            }

            return programs.Select(program => CreateProgramItem(program, SubItemStyle, IconSize.Small)).Cast<UIElement>().ToList();
        }

        private IEnumerable<StartMenuItem> CreatePinnedItems(string style)
        {
            foreach (string path in StartMenuStore.Pinned)
            {
                StartMenuProgram program = StartMenuPrograms.Find(path);

                // The program may have been uninstalled
                if (program != null)
                {
                    StartMenuItem item = CreateProgramItem(program, style, IconSize.Large);
                    item.IsPinnedItem = true;
                    yield return item;
                }
            }
        }

        private List<StartMenuItem> CreateSettingsItems(string style)
        {
            List<StartMenuItem> items = [CreateControlPanelItem(style)];

            if (EnvironmentHelper.IsWindows10OrBetter)
            {
                StartMenuItem settings = CreateItem(style, GetShellName(SettingsAppPath, "Settings"));
                settings.Invoked = () => ShellHelper.StartProcess("ms-settings:");
                StartMenuIcons.LoadInto(settings, SettingsAppPath, IconSizeFor(style));
                items.Add(settings);
            }

            items.Add(CreatePlaceItem("shell:PrintersFolder", "printers", GetShellName("shell:PrintersFolder", "Printers"), style));

            return items;
        }

        private StartMenuItem CreateProgramItem(StartMenuProgram program, string style, IconSize iconSize)
        {
            StartMenuItem item = CreateItem(style, program.Name);

            if (program.IsFolder)
            {
                SetDrawnIcon(item, "programfolder", "StartMenuProgramFolderIcon");
                item.HasSubmenu = true;
                item.SubmenuFactory = () => CreateProgramItems(program.Children);
            }
            else
            {
                StartMenuIcons.LoadInto(item, program.IconPath, iconSize);
                item.Program = program;
                item.Invoked = () => Launch(program);
            }

            return item;
        }

        /// <summary>
        /// Creates the Internet and E-mail items at the top of the menu.
        /// </summary>
        private IEnumerable<StartMenuItem> CreateDefaultAppItems(string style)
        {
            StartMenuProgram browser = StartMenuDefaultApps.GetBrowser();
            StartMenuProgram mail = StartMenuDefaultApps.GetMail();

            if (browser != null && !StartMenuStore.IsHidden(browser.Path))
            {
                yield return CreateDefaultAppItem(browser, "internet", GetText("start_menu_internet"), style);
            }

            // Browsers can handle e-mail links too, but listing the same program twice is not useful
            if (mail != null && !StartMenuStore.IsHidden(mail.Path) && !string.Equals(mail.Path, browser?.Path, StringComparison.OrdinalIgnoreCase))
            {
                yield return CreateDefaultAppItem(mail, "email", GetText("start_menu_email"), style);
            }
        }

        private StartMenuItem CreateDefaultAppItem(StartMenuProgram program, string iconName, string text, string style)
        {
            StartMenuItem item = CreateItem(style, text);
            item.SubText = program.Name;
            item.Program = program;
            item.IsDefaultApp = true;
            item.Invoked = () => ShellHelper.StartProcess(program.Path);
            SetShellIcon(item, iconName, program.IconPath, IconSize.Large);
            return item;
        }

        private StartMenuItem CreatePlaceItem(string shellPath, string iconName, string text, string style)
        {
            StartMenuItem item = CreateItem(style, text);
            item.Invoked = () => ShellHelper.StartProcess("explorer.exe", $"\"{shellPath}\"");
            SetShellIcon(item, iconName, shellPath, IconSizeFor(style));
            return item;
        }

        private StartMenuItem CreateRecentItem(string style, string text)
        {
            StartMenuItem item = CreateItem(style, text);
            item.HasSubmenu = true;
            item.SubmenuFactory = CreateRecentDocumentItems;
            SetShellIcon(item, "recent", "shell:Recent", IconSizeFor(style));
            return item;
        }

        private List<UIElement> CreateRecentDocumentItems()
        {
            List<UIElement> items = [];

            try
            {
                // Windows keeps a shortcut here for each recently opened file, named after the file with its extension.
                // Shortcuts without one are for folders.
                IEnumerable<FileInfo> shortcuts = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent))
                    .EnumerateFiles("*.lnk")
                    .Where(file => Path.HasExtension(Path.GetFileNameWithoutExtension(file.Name)))
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .Take(MaxRecentDocuments);

                foreach (FileInfo file in shortcuts)
                {
                    string path = file.FullName;
                    StartMenuItem item = CreateItem(SubItemStyle, Path.GetFileNameWithoutExtension(file.Name));
                    item.Invoked = () => ShellHelper.StartProcess(path);
                    StartMenuIcons.LoadInto(item, path, IconSize.Small);
                    items.Add(item);
                }
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuWindow: Unable to list recent documents: {e.Message}");
            }

            if (items.Count == 0)
            {
                items.Add(CreatePlaceholder("start_menu_empty"));
            }

            return items;
        }

        private StartMenuItem CreateControlPanelItem(string style)
        {
            StartMenuItem item = CreateItem(style, GetText("start_menu_control_panel"));
            item.Invoked = () => ShellHelper.StartProcess("control.exe");
            SetShellIcon(item, "controlpanel", "shell:ControlPanelFolder", IconSizeFor(style));
            return item;
        }

        private StartMenuItem CreateDefaultProgramsItem(string style)
        {
            StartMenuItem item = CreateItem(style, GetText("start_menu_default_programs"));
            item.Invoked = () =>
            {
                if (EnvironmentHelper.IsWindows10OrBetter)
                {
                    ShellHelper.StartProcess("ms-settings:defaultapps");
                }
                else
                {
                    ShellHelper.StartProcess("control.exe", "/name Microsoft.DefaultPrograms");
                }
            };
            SetDrawnIcon(item, "defaults", "StartMenuDefaultProgramsIcon");
            return item;
        }

        private StartMenuItem CreateHelpItem(string style)
        {
            StartMenuItem item = CreateItem(style, GetText("start_menu_help"));
            item.Invoked = () => ShellHelper.StartProcess(HelpUrl);
            SetDrawnIcon(item, "help", "StartMenuHelpIcon");
            return item;
        }

        private StartMenuItem CreateSearchItem(string style)
        {
            StartMenuItem item = CreateItem(style, GetText("start_menu_search"));
            item.Invoked = ShowSearch;
            SetDrawnIcon(item, "search", "StartMenuSearchIcon");
            return item;
        }

        private StartMenuItem CreateRunItem(string style)
        {
            StartMenuItem item = CreateItem(style, GetText("start_menu_run"));
            item.Invoked = () => ShellHelper.StartProcess("explorer.exe", RunDialogPath);
            SetShellIcon(item, "run", RunDialogPath, IconSizeFor(style));
            return item;
        }

        private StartMenuItem CreateLogOffItem(string style)
        {
            StartMenuItem item = CreateItem(style, GetText("start_menu_log_off"));
            item.Invoked = () => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(LogOff));
            SetDrawnIcon(item, "logoff", "StartMenuLogOffIcon");
            return item;
        }

        private StartMenuItem CreateShutDownItem(string style, string text)
        {
            StartMenuItem item = CreateItem(style, text);
            item.Invoked = () => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ShutDown));
            SetDrawnIcon(item, "shutdown", "StartMenuShutDownIcon");
            return item;
        }

        /// <summary>
        /// Uses the icon Windows has for a location, unless the user supplied their own.
        /// </summary>
        private static void SetShellIcon(StartMenuItem item, string iconName, string shellPath, IconSize size)
        {
            if (StartMenuIcons.GetCustomIcon(iconName) is ImageSource customIcon)
            {
                item.Icon = customIcon;
            }
            else
            {
                StartMenuIcons.LoadInto(item, shellPath, size);
            }
        }

        /// <summary>
        /// Uses an icon from the theme, unless the user supplied their own.
        /// </summary>
        private static void SetDrawnIcon(StartMenuItem item, string iconName, string resourceKey)
        {
            if (StartMenuIcons.GetCustomIcon(iconName) is ImageSource customIcon)
            {
                item.Icon = customIcon;
            }
            else
            {
                item.SetResourceReference(StartMenuItem.IconProperty, resourceKey);
            }
        }

        private StartMenuItem CreatePlaceholder(string textKey)
        {
            StartMenuItem item = CreateItem(SubItemStyle, GetText(textKey));
            item.IsEnabled = false;
            return item;
        }

        private StartMenuItem CreateItem(string style, string text)
        {
            StartMenuItem item = new StartMenuItem { Text = text };
            item.SetResourceReference(StyleProperty, style);
            AttachEvents(item);
            return item;
        }

        private Separator CreateSeparator()
        {
            Separator separator = new Separator();
            separator.SetResourceReference(StyleProperty, _vista ? "StartMenuVistaSeparator" : _twoColumn ? "StartMenuTwoColumnSeparator" : "StartMenuClassicSeparator");
            return separator;
        }

        private static Separator CreatePlaceSeparator()
        {
            Separator separator = new Separator();
            separator.SetResourceReference(StyleProperty, "StartMenuTwoColumnPlaceSeparator");
            return separator;
        }

        private string SubItemStyle => _vista ? "StartMenuVistaSubItem" : _twoColumn ? "StartMenuTwoColumnSubItem" : "StartMenuClassicSubItem";

        private static IconSize IconSizeFor(string style)
        {
            if (style == VistaPlaceStyle)
            {
                // Shown in place of the user picture
                return IconSize.ExtraLarge;
            }

            return style.EndsWith("SubItem") ? IconSize.Small : IconSize.Large;
        }

        /// <summary>
        /// Gets the name Windows uses for a location, which is already in the user's language.
        /// </summary>
        private string GetShellName(string shellPath, string fallbackName)
        {
            if (!_shellNames.TryGetValue(shellPath, out string name))
            {
                using (ShellItem shellItem = new ShellItem(shellPath))
                {
                    name = shellItem.DisplayName;
                }

                if (string.IsNullOrEmpty(name))
                {
                    name = fallbackName;
                }

                _shellNames[shellPath] = name;
            }

            return name;
        }
        #endregion

        #region Actions
        private void Invoke(StartMenuItem item)
        {
            // Disappear first, because starting a program can take a moment. The window is only really hidden afterwards,
            // since the new program may take the foreground only if it is started by the foreground process.
            Opacity = 0;
            CloseLevelsAfter(0);

            try
            {
                item.Invoked?.Invoke();
            }
            catch (Exception e)
            {
                ShellLogger.Error($"StartMenuWindow: Unable to open {item.Text}: {e.Message}");
            }

            HideMenu();
        }

        private static void Launch(StartMenuProgram program)
        {
            StartMenuStore.AddLaunch(program.Path);
            ShellHelper.StartProcess(program.Path);
        }

        /// <summary>
        /// Opens Windows Search by pressing Win+S.
        /// </summary>
        private static void ShowSearch()
        {
            ushort windowsKey = (ushort)NativeMethods.VK.LWIN;
            ushort searchKey = (ushort)NativeMethods.VK.KEY_S;
            ushort[] keys = [windowsKey, searchKey, searchKey, windowsKey];
            NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[keys.Length];

            for (int i = 0; i < inputs.Length; i++)
            {
                inputs[i].type = NativeMethods.INPUT_KEYBOARD;
                inputs[i].mkhi.ki.wVk = keys[i];
                // The first two are presses, and the last two are releases
                inputs[i].mkhi.ki.dwFlags = i < 2 ? 0 : NativeMethods.KEYEVENTF_KEYUP;
            }

            NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
        }

        private bool Confirm(string text, string title)
        {
            return MessageBox.Show(this, text, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        }

        private void LogOff()
        {
            if (_xpItems)
            {
                PowerDialog.ShowLogOff(_taskbar.Screen);
            }
            else if (Confirm(GetText("start_menu_log_off_confirm"), GetText("start_menu_log_off")))
            {
                ShellHelper.Logoff();
            }
        }

        /// <summary>
        /// What the button to shut down does.
        /// </summary>
        private void ShutDown()
        {
            if (Settings.Instance.ShowStartMenuShutDownDialog)
            {
                ShowShutDownDialog();
            }
            else
            {
                PowerDialog.TurnOff();
            }
        }

        /// <summary>
        /// Asks whether to shut down, restart, sleep and so on. Themes without their own dialog use the one from Windows.
        /// </summary>
        private void ShowShutDownDialog()
        {
            if (_xpItems)
            {
                PowerDialog.ShowTurnOff(_taskbar.Screen);
                return;
            }

            object shell = null;

            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application", true);
                shell = Activator.CreateInstance(shellType);
                shellType.InvokeMember("ShutdownWindows", BindingFlags.InvokeMethod, null, shell, null);
            }
            catch (Exception e)
            {
                ShellLogger.Error($"StartMenuWindow: Unable to show the shut down dialog: {e.Message}");
            }
            finally
            {
                if (shell != null)
                {
                    Marshal.FinalReleaseComObject(shell);
                }
            }
        }

        /// <summary>
        /// Shows the options for the Start menu itself.
        /// </summary>
        private void ShowMenuContextMenu()
        {
            ContextMenu menu = CreateContextMenu(this);
            SetTextRendering(menu);

            if (_twoColumn)
            {
                menu.Items.Add(CreateOptionMenuItem("start_menu_show_recent", Settings.Instance.ShowStartMenuRecentPrograms, isChecked => Settings.Instance.ShowStartMenuRecentPrograms = isChecked));
            }

            if (_vista)
            {
                menu.Items.Add(CreateOptionMenuItem("start_menu_all_programs_flyout", Settings.Instance.OpenAllProgramsInFlyout, isChecked => Settings.Instance.OpenAllProgramsInFlyout = isChecked));
            }

            if (_ten)
            {
                menu.Items.Add(CreateOptionMenuItem("start_menu_show_recently_added", Settings.Instance.ShowStartMenuRecentlyAdded, isChecked => Settings.Instance.ShowStartMenuRecentlyAdded = isChecked));

                MenuItem copy = new MenuItem { Header = GetText("start_menu_ten_copy"), IsEnabled = !_isCopyingTiles };
                copy.Click += (sender, args) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(AskToCopyWindowsTiles));
                menu.Items.Add(copy);
            }
            else
            {
                menu.Items.Add(CreateOrganizeMenuItem());
            }

            MenuItem restore = new MenuItem
            {
                Header = GetText("start_menu_restore_removed"),
                IsEnabled = StartMenuStore.HasHidden
            };
            restore.Click += (sender, args) =>
            {
                StartMenuStore.ClearHidden();
                PopulateLater();
            };
            menu.Items.Add(restore);

            menu.IsOpen = true;
        }

        /// <summary>
        /// Creates a menu item that turns an option on or off, and then shows the menu with the change.
        /// </summary>
        private MenuItem CreateOptionMenuItem(string textKey, bool isChecked, Action<bool> set)
        {
            MenuItem option = new MenuItem
            {
                Header = GetText(textKey),
                IsCheckable = true,
                IsChecked = isChecked
            };
            option.Click += (sender, args) =>
            {
                set(option.IsChecked);
                PopulateLater();
            };
            return option;
        }

        private static bool CanRunAsAdministrator(StartMenuProgram program)
        {
            string extension = program.IsStoreApp ? string.Empty : Path.GetExtension(program.Path).ToLowerInvariant();
            return extension is ".lnk" or ".exe" or ".bat" or ".cmd" or ".msc";
        }

        private void RunAsAdministrator(StartMenuProgram program)
        {
            Opacity = 0;
            CloseLevelsAfter(0);
            ShellHelper.StartProcess(program.Path, "", "runas");
            HideMenu();
        }

        private void Uninstall(StartMenuProgram program)
        {
            if (program.IsStoreApp)
            {
                StartMenuUninstaller.ShowStoreApp(program);
                HideMenu();
                return;
            }

            StartMenuUninstaller.InstalledProgram installed = StartMenuUninstaller.Find(program);

            if (installed == null)
            {
                // Let the user pick it from the list instead of guessing
                StartMenuUninstaller.ShowInstalledPrograms();
            }
            else if (Confirm(string.Format(GetText("start_menu_uninstall_confirm"), installed.Name), program.Name))
            {
                StartMenuUninstaller.Start(installed);
            }

            HideMenu();
        }

        /// <summary>
        /// Moves a Start menu shortcut to the Recycle Bin.
        /// </summary>
        private void DeleteShortcut(StartMenuProgram program)
        {
            if (Confirm(string.Format(GetText("start_menu_delete_confirm"), program.Name), program.Name))
            {
                ShellHelper.SendToRecycleBin(program.Path);

                if (!File.Exists(program.Path))
                {
                    StartMenuStore.Unpin(program.Path);
                    _ = StartMenuPrograms.RefreshAsync();
                }
            }

            HideMenu();
        }
        #endregion

        #region Submenus
        private void OpenSubmenu(StartMenuItem item, bool selectFirst)
        {
            int levelIndex = GetLevelIndex(item);

            if (levelIndex < 0 || item.SubmenuFactory == null)
            {
                return;
            }

            _hoverTimer.Stop();
            // The submenu is placed next to where the item ends up
            FinishSlide();

            if (_levels.Count > levelIndex + 1 && _levels[levelIndex + 1].Owner == item)
            {
                // Already open
                CloseLevelsAfter(levelIndex + 1);
            }
            else
            {
                CloseLevelsAfter(levelIndex);
                SetCurrent(_levels[levelIndex], item);

                StackPanel panel = new StackPanel();
                foreach (UIElement element in item.SubmenuFactory())
                {
                    panel.Children.Add(element);
                }

                ContentControl frame = new ContentControl
                {
                    Content = new ScrollViewer
                    {
                        Content = panel,
                        Focusable = false,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                    },
                    UseLayoutRounding = true
                };
                // A popup does not inherit these from the window
                StartMenuTheme.Apply(frame);
                StartMenuTheme.ApplySubmenuStyle(frame);
                frame.SetResourceReference(StyleProperty, _vista ? "StartMenuVistaFrame" : _twoColumn ? "StartMenuTwoColumnFrame" : "StartMenuClassicFrame");
                frame.SetResourceReference(FlowDirectionProperty, "flow_direction");
                TextOptions.SetTextFormattingMode(frame, TextFormattingMode.Display);
                SetTextRendering(frame);

                Popup popup = new Popup
                {
                    AllowsTransparency = true,
                    Child = frame,
                    Placement = PlacementMode.Right,
                    PlacementTarget = item,
                    StaysOpen = true
                };
                PlaceSubmenu(popup, frame, item);

                _levels.Add(new MenuLevel
                {
                    Owner = item,
                    Popup = popup,
                    Items = panel.Children.OfType<StartMenuItem>().ToList()
                });

                if (IsProgramsFlyoutOpen)
                {
                    frame.MouseRightButtonUp += ProgramsFrame_MouseRightButtonUp;
                }

                popup.IsOpen = true;
            }

            if (selectFirst)
            {
                MenuLevel level = _levels[levelIndex + 1];
                SetCurrent(level, level.Items.FirstOrDefault(child => child.IsEnabled));
            }
        }

        /// <summary>
        /// Lines the submenu up with the item it belongs to. It goes down from the item if there is room, and otherwise up.
        /// </summary>
        private void PlaceSubmenu(Popup popup, FrameworkElement frame, StartMenuItem item)
        {
            const double border = 1;
            double scale = _taskbar.DpiScale;
            (double screenTop, double screenBottom) = GetVerticalSpace();
            double itemTop = item.PointToScreen(new Point(0, 0)).Y / scale;
            double itemBottom = itemTop + item.ActualHeight;
            bool isAllPrograms = item == AllProgramsItem || item == VistaAllProgramsItem;

            // All Programs always goes up from its button
            frame.MaxHeight = Math.Max(100, (isAllPrograms ? itemBottom : screenBottom) - screenTop);
            frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double height = frame.DesiredSize.Height;

            double top = itemTop - border;
            if (isAllPrograms)
            {
                top = itemBottom - height;
            }
            else if (top + height > screenBottom)
            {
                top = itemBottom + border - height;

                if (top < screenTop)
                {
                    top = Math.Max(screenTop, screenBottom - height);
                }
            }

            popup.VerticalOffset = top - itemTop;

            if (item == AllProgramsItem && FlowDirection == FlowDirection.LeftToRight)
            {
                // Covers the right side of the button, up to its arrow
                popup.HorizontalOffset = -AllProgramsOverlap;
            }
        }

        private void CloseLevelsAfter(int levelIndex)
        {
            _hoverTimer.Stop();

            for (int i = _levels.Count - 1; i > levelIndex; i--)
            {
                _levels[i].Popup.IsOpen = false;
                _levels[i].Popup.Child = null;
                _levels.RemoveAt(i);
            }
        }

        private bool IsSubmenuOpen(StartMenuItem item)
        {
            return _levels.Any(level => level.Owner == item);
        }

        private int GetLevelIndex(StartMenuItem item)
        {
            return _levels.FindIndex(level => level.Items.Contains(item));
        }

        private static void SetCurrent(MenuLevel level, StartMenuItem item)
        {
            if (level.Current == item)
            {
                return;
            }

            if (level.Current != null)
            {
                level.Current.IsHighlighted = false;
            }

            level.Current = item;

            if (item != null)
            {
                item.IsHighlighted = true;

                // For the keyboard. A list should not move because the mouse goes over it.
                if (!item.IsMouseOver)
                {
                    item.BringIntoView();
                }
            }
        }

        private static ContextMenu CreateContextMenu(UIElement target)
        {
            ContextMenu menu = new ContextMenu { PlacementTarget = target };
            StartMenuTheme.Apply(menu);
            return menu;
        }

        private static void SetTextRendering(DependencyObject element)
        {
            BindingOperations.SetBinding(element, TextOptions.TextRenderingModeProperty, new Binding(nameof(Settings.AllowFontSmoothingMenu))
            {
                Source = Settings.Instance,
                Converter = (IValueConverter)Application.Current.FindResource("menuTextRenderingModeConverter")
            });
        }
        #endregion

        #region Mouse
        private void AttachEvents(StartMenuItem item)
        {
            item.MouseEnter += Item_MouseEnter;
            item.MouseLeave += Item_MouseLeave;
            item.MouseLeftButtonDown += Item_MouseLeftButtonDown;
            item.MouseLeftButtonUp += Item_MouseLeftButtonUp;
            item.MouseMove += Item_MouseMove;
            item.LostMouseCapture += Item_LostMouseCapture;
            item.MouseRightButtonUp += Item_MouseRightButtonUp;
        }

        private void Item_MouseEnter(object sender, MouseEventArgs e)
        {
            System.Drawing.Point position = System.Windows.Forms.Cursor.Position;

            if (position == _lastMousePosition)
            {
                // The menu moved under the mouse, rather than the other way around. Don't take over from the keyboard.
                return;
            }

            _lastMousePosition = position;

            StartMenuItem item = (StartMenuItem)sender;
            int levelIndex = GetLevelIndex(item);

            if (levelIndex < 0)
            {
                return;
            }

            // Highlight the path to this item, in case the mouse crossed other items on the way here
            for (int i = 1; i <= levelIndex; i++)
            {
                SetCurrent(_levels[i - 1], _levels[i].Owner);
            }
            SetCurrent(_levels[levelIndex], item);

            _hoverItem = item;
            _hoverTimer.Stop();
            _hoverTimer.Start();
        }

        private void Item_MouseLeave(object sender, MouseEventArgs e)
        {
            StartMenuItem item = (StartMenuItem)sender;
            int levelIndex = GetLevelIndex(item);

            if (levelIndex >= 0 && levelIndex == _levels.Count - 1 && _levels[levelIndex].Current == item)
            {
                SetCurrent(_levels[levelIndex], null);
                _hoverTimer.Stop();
            }
        }

        private void HoverTimer_Tick(object sender, EventArgs e)
        {
            _hoverTimer.Stop();

            StartMenuItem item = _hoverItem;
            int levelIndex = item == null ? -1 : GetLevelIndex(item);

            if (!IsOpen || levelIndex < 0 || _levels[levelIndex].Current != item)
            {
                return;
            }

            if (item.HasSubmenu && (!item.OpensOnClick || IsSubmenuOpen(item)))
            {
                OpenSubmenu(item, false);
            }
            else
            {
                CloseLevelsAfter(levelIndex);
            }
        }

        private void Item_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            StartMenuItem item = (StartMenuItem)sender;
            e.Handled = true;

            if (_dragItem == item)
            {
                bool wasDragging = _isDragging;
                StopDrag();

                if (wasDragging || !new Rect(item.RenderSize).Contains(e.GetPosition(item)))
                {
                    return;
                }
            }

            Choose(item, false);
        }

        private void Item_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            StartMenuItem item = (StartMenuItem)sender;

            if (item.IsPinnedItem)
            {
                _dragItem = item;
                _dragStart = e.GetPosition(this);
                _isDragging = false;
                item.CaptureMouse();
            }
        }

        private void Item_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragItem == null || _dragItem != sender)
            {
                return;
            }

            if (!_isDragging)
            {
                Vector distance = e.GetPosition(this) - _dragStart;

                if (Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance && (!_ten || Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance))
                {
                    return;
                }

                _isDragging = true;
                CloseLevelsAfter(0);
                _dragItem.Opacity = 0.6;
            }

            DragTo(e);
        }

        private void Item_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_dragItem != null && _dragItem == sender)
            {
                StopDrag();
            }
        }

        /// <summary>
        /// Moves the other pinned items around the dragged one. The dragged item itself stays put in the panel,
        /// because removing it would end the drag.
        /// </summary>
        private void DragTo(MouseEventArgs e)
        {
            if (_dragItem.Parent is not Panel panel)
            {
                return;
            }

            if (panel is StartMenuTilePanel tiles)
            {
                DragTile(tiles, e);
                return;
            }

            for (int moves = 0; moves < panel.Children.Count; moves++)
            {
                List<StartMenuItem> pinned = GetPinnedItems(panel);
                int index = pinned.IndexOf(_dragItem);
                double y = e.GetPosition(panel).Y;

                if (index > 0 && y < GetMiddle(pinned[index - 1], panel))
                {
                    panel.Children.Remove(pinned[index - 1]);
                    panel.Children.Insert(panel.Children.IndexOf(_dragItem) + 1, pinned[index - 1]);
                }
                else if (index < pinned.Count - 1 && y > GetMiddle(pinned[index + 1], panel))
                {
                    panel.Children.Remove(pinned[index + 1]);
                    panel.Children.Insert(panel.Children.IndexOf(_dragItem), pinned[index + 1]);
                }
                else
                {
                    return;
                }

                panel.UpdateLayout();
            }
        }

        private void StopDrag()
        {
            StartMenuItem item = _dragItem;
            bool wasDragging = _isDragging;

            // Clear these first, because releasing the mouse calls this again
            _dragItem = null;
            _isDragging = false;

            if (item == null)
            {
                return;
            }

            item.Opacity = 1;
            item.ReleaseMouseCapture();

            if (wasDragging && item.Parent is StartMenuTilePanel)
            {
                FinishTileDrag();
                PopulateLater();
            }
            else if (wasDragging && item.Parent is Panel panel)
            {
                StartMenuStore.SetPinnedOrder(GetPinnedItems(panel).Select(pinned => pinned.Program.Path).ToList());
                PopulateLater();
            }
        }

        private static List<StartMenuItem> GetPinnedItems(Panel panel)
        {
            return panel.Children.OfType<StartMenuItem>().Where(item => item.IsPinnedItem).ToList();
        }

        private static double GetMiddle(StartMenuItem item, Panel panel)
        {
            return item.TranslatePoint(new Point(0, item.ActualHeight / 2), panel).Y;
        }

        private void Item_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            StartMenuItem item = (StartMenuItem)sender;
            _hoverTimer.Stop();

            // Other items have no menu of their own, so they show the one for the Start menu
            if (item.Program != null)
            {
                ShowProgramContextMenu(item);
                e.Handled = true;
            }
            else if (item.Tile != null)
            {
                ShowTileFolderMenu(item);
                e.Handled = true;
            }
        }

        private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (SearchBox.IsMouseOver)
            {
                // The search box has its own menu, with commands such as Paste
                return;
            }

            CloseLevelsAfter(0);
            ShowMenuContextMenu();
            e.Handled = true;
        }

        private void UserPicture_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            Opacity = 0;

            // The Control Panel version, rather than the page in Windows Settings
            ShellHelper.StartProcess("control.exe", "/name Microsoft.UserAccounts");

            HideMenu();
        }

        private void Choose(StartMenuItem item, bool selectFirst)
        {
            if (item.OpensOnClick && !selectFirst && IsSubmenuOpen(item))
            {
                // The second click closes it again
                CloseLevelsAfter(GetLevelIndex(item));
            }
            else if (item.HasSubmenu)
            {
                OpenSubmenu(item, selectFirst);
            }
            else if (item.StaysOpen)
            {
                item.Invoked?.Invoke();
            }
            else
            {
                Invoke(item);
            }
        }
        #endregion

        #region Keyboard
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if ((_vista && HandleVistaKey(e)) || (_ten && HandleTenKey(e)))
            {
                return;
            }

            MenuLevel level = _levels[_levels.Count - 1];
            bool isRightToLeft = FlowDirection == FlowDirection.RightToLeft;

            switch (e.Key)
            {
                case Key.Down:
                    MoveSelection(level, 1);
                    break;
                case Key.Up:
                    MoveSelection(level, -1);
                    break;
                case Key.Tab:
                    MoveSelection(level, Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
                    break;
                case Key.Home:
                    SetCurrent(level, level.Items.FirstOrDefault(item => item.IsEnabled));
                    break;
                case Key.End:
                    SetCurrent(level, level.Items.LastOrDefault(item => item.IsEnabled));
                    break;
                case Key.Right:
                case Key.Left:
                    if ((e.Key == Key.Right) != isRightToLeft)
                    {
                        MoveForward(level);
                    }
                    else
                    {
                        MoveBack(level);
                    }
                    break;
                case Key.Enter:
                    if (level.Current != null)
                    {
                        Choose(level.Current, true);
                    }
                    break;
                case Key.Apps:
                    if (level.Current != null)
                    {
                        ShowProgramContextMenu(level.Current);
                    }
                    break;
                case Key.Escape:
                    if (_levels.Count > 1)
                    {
                        CloseLevelsAfter(_levels.Count - 2);
                    }
                    else
                    {
                        HideMenu();
                    }
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }

        private void Window_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (_ten && _levels.Count == 1)
            {
                HandleTenText(e);
                return;
            }

            // The Vista menu has a search box for this
            if (_vista || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0]))
            {
                return;
            }

            // Go to the next item that starts with the typed letter
            MenuLevel level = _levels[_levels.Count - 1];
            int start = level.Current == null ? 0 : level.Items.IndexOf(level.Current) + 1;
            StartMenuItem match = level.Items.Skip(start).Concat(level.Items.Take(start))
                .FirstOrDefault(item => item.IsEnabled && item.Text.StartsWith(e.Text, StringComparison.CurrentCultureIgnoreCase));

            if (match != null)
            {
                SetCurrent(level, match);
            }

            e.Handled = true;
        }

        private static void MoveSelection(MenuLevel level, int direction)
        {
            List<StartMenuItem> items = level.Items.Where(item => item.IsEnabled).ToList();

            if (items.Count == 0)
            {
                return;
            }

            int index = level.Current == null ? (direction > 0 ? -1 : items.Count) : items.IndexOf(level.Current);
            SetCurrent(level, items[(index + direction + items.Count) % items.Count]);
        }

        private Panel LeftPanel => _vista ? VistaLeftPanel : _ten ? TenListPanel : ProgramsPanel;

        private Panel RightPanel => _vista ? VistaPlacesPanel : _ten ? TenTilesPanel : PlacesPanel;

        private void MoveForward(MenuLevel level)
        {
            if (level.Current != null && level.Current.HasSubmenu)
            {
                OpenSubmenu(level.Current, true);
            }
            else if (_twoColumn && _levels.Count == 1 && !IsInPanel(level.Current, RightPanel))
            {
                MoveToPanel(level, RightPanel);
            }
        }

        private void MoveBack(MenuLevel level)
        {
            if (_levels.Count > 1)
            {
                CloseLevelsAfter(_levels.Count - 2);
            }
            else if (_twoColumn && IsInPanel(level.Current, RightPanel))
            {
                MoveToPanel(level, LeftPanel);
            }
        }

        private static bool IsInPanel(StartMenuItem item, Panel panel)
        {
            return item != null && panel.Children.Contains(item);
        }

        /// <summary>
        /// Moves to the item in the other column that is closest in height.
        /// </summary>
        private void MoveToPanel(MenuLevel level, Panel panel)
        {
            double top = level.Current?.TranslatePoint(new Point(0, 0), this).Y ?? 0;
            StartMenuItem closest = panel.Children.OfType<StartMenuItem>()
                .OrderBy(item => Math.Abs(item.TranslatePoint(new Point(0, 0), this).Y - top))
                .FirstOrDefault();

            if (closest != null)
            {
                SetCurrent(level, closest);
            }
        }
        #endregion
    }
}
