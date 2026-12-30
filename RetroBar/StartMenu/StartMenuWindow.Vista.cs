using ManagedShell.Common.Enums;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static RetroBar.Utilities.ThemeResources;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// The Windows Vista and Windows 7 layout: a glass frame, a search box, and a program list that opens inside the menu.
    /// </summary>
    public partial class StartMenuWindow
    {
        private const string VistaProgramStyle = "StartMenuVistaProgram";
        private const string VistaListStyle = "StartMenuVistaListItem";
        private const string VistaPlaceStyle = "StartMenuVistaPlace";
        private const string VistaPowerStyle = "StartMenuVistaPowerItem";
        private const string SevenPowerStyle = "StartMenuSevenPowerItem";
        private const string DevicesAndPrinters = "shell:::{A8A91A66-3A7D-4424-8D24-04E180695C7A}";
        private const string StoreAppsFolder = "storeapps:";
        private const int MaxVistaRecentPrograms = 9;
        private const double VistaListRowHeight = 22;
        private const double VistaOtherHeight = 200;
        private const double GlassCornerRadius = 6;

        private readonly HashSet<string> _expandedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _isVistaListShown;
        private bool _seven;
        private StartMenuGlass _glass;

        #region Contents
        private void PopulateVista()
        {
            _seven = StartMenuTheme.GetFlag("StartMenuSevenLayout");
            SearchHint.SetResourceReference(TextBlock.TextProperty, _seven ? "start_menu_search_programs" : "start_menu_start_search");

            // Windows 7 no longer has the Internet and E-mail items
            List<StartMenuItem> pinned = (_seven ? Enumerable.Empty<StartMenuItem>() : CreateDefaultAppItems(VistaProgramStyle))
                .Concat(CreatePinnedItems(VistaProgramStyle).Take(Settings.Instance.StartMenuPinnedLimit))
                .ToList();
            List<string> defaultAppNames = pinned.Where(item => item.IsDefaultApp).Select(item => item.Program.Name).ToList();

            (double top, double bottom) = GetVerticalSpace();
            double programsHeight = Math.Max(ProgramHeight * 3, bottom - top - VistaOtherHeight);
            List<StartMenuItem> recent = StartMenuPrograms.GetFrequent(GetRecentCount(programsHeight, pinned.Count, MaxVistaRecentPrograms), defaultAppNames)
                .Select(program => CreateProgramItem(program, VistaProgramStyle, IconSize.Large))
                .ToList();

            if ((pinned.Count + recent.Count) * ProgramHeight > programsHeight)
            {
                foreach (StartMenuItem item in pinned.Concat(recent))
                {
                    MakeCompact(item);
                }
            }

            VistaProgramsScroller.MaxHeight = programsHeight;

            foreach (StartMenuItem item in pinned)
            {
                if (item.IsDefaultApp)
                {
                    item.FontWeight = FontWeights.Bold;
                }

                VistaProgramsPanel.Children.Add(item);
            }

            if (pinned.Count > 0 && recent.Count > 0)
            {
                VistaProgramsPanel.Children.Add(CreateSeparator());
            }

            foreach (StartMenuItem item in recent)
            {
                item.IsRecentItem = true;
                VistaProgramsPanel.Children.Add(item);
            }

            PopulateVistaPlaces();
            PopulateVistaPower();

            SearchBox.Text = string.Empty;
            ShowVistaHome();
        }

        private void PopulateVistaPlaces()
        {
            AddVistaPlaces(
                CreatePlaceItem("shell:UsersFilesFolder", "userfolder", UserName.Text, VistaPlaceStyle),
                CreatePlaceItem("shell:Personal", "documents", GetShellName("shell:Personal", "Documents"), VistaPlaceStyle),
                CreatePlaceItem("shell:My Pictures", "pictures", GetShellName("shell:My Pictures", "Pictures"), VistaPlaceStyle),
                CreatePlaceItem("shell:My Music", "music", GetShellName("shell:My Music", "Music"), VistaPlaceStyle));
            VistaPlacesPanel.Children.Add(CreateVistaPlaceSeparator());

            StartMenuItem defaultPrograms = CreateDefaultProgramsItem(VistaPlaceStyle);
            defaultPrograms.Text = GetText("start_menu_vista_default_programs");

            if (_seven)
            {
                AddVistaPlaces(CreatePlaceItem("shell:MyComputerFolder", "computer", GetText("start_menu_computer"), VistaPlaceStyle));
                VistaPlacesPanel.Children.Add(CreateVistaPlaceSeparator());

                AddVistaPlaces(
                    CreateControlPanelItem(VistaPlaceStyle),
                    CreatePlaceItem(DevicesAndPrinters, "printers", GetText("start_menu_devices_printers"), VistaPlaceStyle),
                    defaultPrograms,
                    CreateHelpItem(VistaPlaceStyle));
                return;
            }

            StartMenuItem connect = CreateItem(VistaPlaceStyle, GetText("start_menu_connect_to"));
            connect.Invoked = () =>
            {
                if (EnvironmentHelper.IsWindows10OrBetter)
                {
                    ShellHelper.StartProcess("ms-availablenetworks:");
                }
                else
                {
                    ShellHelper.StartProcess("explorer.exe", "shell:ConnectionsFolder");
                }
            };
            SetShellIcon(connect, "connect", "shell:ConnectionsFolder", IconSizeFor(VistaPlaceStyle));

            AddVistaPlaces(
                CreateRecentItem(VistaPlaceStyle, GetText("start_menu_recent_items")),
                CreatePlaceItem("shell:MyComputerFolder", "computer", GetText("start_menu_computer"), VistaPlaceStyle),
                CreatePlaceItem("shell:NetworkPlacesFolder", "network", GetShellName("shell:NetworkPlacesFolder", "Network"), VistaPlaceStyle),
                connect);
            VistaPlacesPanel.Children.Add(CreateVistaPlaceSeparator());

            AddVistaPlaces(
                CreateControlPanelItem(VistaPlaceStyle),
                defaultPrograms,
                CreateHelpItem(VistaPlaceStyle));
        }

        private static Separator CreateVistaPlaceSeparator()
        {
            Separator separator = new Separator();
            separator.SetResourceReference(StyleProperty, "StartMenuVistaPlaceSeparator");
            return separator;
        }

        private void AddVistaPlaces(params StartMenuItem[] items)
        {
            foreach (StartMenuItem item in items)
            {
                item.HighlightChanged = isHighlighted => ShowPlaceIcon(isHighlighted ? item : null);
                VistaPlacesPanel.Children.Add(item);
            }
        }

        private void PopulateVistaPower()
        {
            StartMenuItem more = CreateItem(VistaPowerStyle, GetText("start_menu_shut_down_options"));
            more.HasSubmenu = true;
            more.SubmenuFactory = CreatePowerMenuItems;
            more.OpensOnClick = _seven;
            more.Width = _seven ? 21 : 24;
            more.IconSize = 10;
            more.SetResourceReference(StartMenuItem.IconProperty, "StartMenuVistaForwardIcon");

            if (_seven)
            {
                AddVistaPower(CreatePowerItem(SevenPowerStyle, "start_menu_seven_shut_down", ShutDown), more);
                return;
            }

            StartMenuItem sleep = CreatePowerItem(VistaPowerStyle, "start_menu_sleep", () =>
            {
                if (PowerHelper.CanSleep())
                {
                    PowerHelper.Sleep();
                }
                else
                {
                    ShowShutDownDialog();
                }
            });
            SetDrawnIcon(sleep, "vistapower", "StartMenuVistaPowerIcon");
            sleep.SetResourceReference(BackgroundProperty, "StartMenuVistaPowerButton");

            StartMenuItem lockItem = CreatePowerItem(VistaPowerStyle, "start_menu_lock", ShellHelper.Lock);
            SetDrawnIcon(lockItem, "vistalock", "StartMenuVistaLockIcon");

            AddVistaPower(sleep, lockItem, more);
        }

        private void AddVistaPower(params StartMenuItem[] items)
        {
            foreach (StartMenuItem item in items)
            {
                item.ToolTip = item.Text;
                if (VistaPowerPanel.Children.Count > 0)
                {
                    item.BorderThickness = new Thickness(1, 0, 0, 0);
                }
                VistaPowerPanel.Children.Add(item);
            }
        }

        private List<UIElement> CreatePowerMenuItems()
        {
            string style = SubItemStyle;
            List<UIElement> items =
            [
                CreatePowerItem(style, "start_menu_vista_switch_user", ShellHelper.Lock),
                CreatePowerItem(style, "start_menu_log_off", ShellHelper.Logoff),
                CreatePowerItem(style, "start_menu_lock", ShellHelper.Lock)
            ];

            if (!_seven)
            {
                items.Add(CreateSeparator());
            }

            items.Add(CreatePowerItem(style, "start_menu_vista_restart", PowerDialog.Restart));

            if (_seven && (PowerHelper.CanSleep() || PowerHelper.CanHibernate()))
            {
                items.Add(CreateSeparator());
            }

            if (PowerHelper.CanSleep())
            {
                items.Add(CreatePowerItem(style, "start_menu_sleep", PowerHelper.Sleep));
            }

            if (PowerHelper.CanHibernate())
            {
                items.Add(CreatePowerItem(style, "start_menu_hibernate", PowerHelper.Hibernate));
            }

            if (!_seven)
            {
                items.Add(CreateSeparator());
                items.Add(CreatePowerItem(style, "start_menu_vista_shut_down", ShutDown));
            }

            return items;
        }

        private StartMenuItem CreatePowerItem(string style, string textKey, Action action)
        {
            StartMenuItem item = CreateItem(style, GetText(textKey));
            // Close the menu first
            item.Invoked = () => Dispatcher.BeginInvoke(DispatcherPriority.Background, action);
            return item;
        }
        #endregion

        #region Program list and search
        private Panel VistaLeftPanel => _isVistaListShown ? VistaListPanel : VistaProgramsPanel;

        private void UpdateVistaItems()
        {
            SetMainItems(VistaLeftPanel.Children.OfType<StartMenuItem>()
                .Append(VistaAllProgramsItem)
                .Concat(VistaPlacesPanel.Children.OfType<StartMenuItem>())
                .Concat(VistaPowerPanel.Children.OfType<StartMenuItem>()));
        }

        private void ShowVistaHome()
        {
            SetCurrent(_levels[0], null);
            _isVistaListShown = false;
            _expandedFolders.Clear();
            VistaListPanel.Children.Clear();
            VistaListScroller.Visibility = Visibility.Collapsed;
            VistaProgramsScroller.Visibility = Visibility.Visible;
            VistaAllProgramsItem.Text = GetText("start_menu_all_programs");

            if (Settings.Instance.OpenAllProgramsInFlyout)
            {
                // Like Windows XP: the arrow is on the right, and the programs open next to the menu
                VistaAllProgramsItem.Icon = null;
                VistaAllProgramsItem.SubmenuFactory = CreateAllProgramsItems;
                VistaAllProgramsItem.HasSubmenu = true;
            }
            else
            {
                VistaAllProgramsItem.SetResourceReference(StartMenuItem.IconProperty, "StartMenuVistaAllProgramsIcon");
                VistaAllProgramsItem.SubmenuFactory = null;
                VistaAllProgramsItem.HasSubmenu = false;
            }

            UpdateVistaItems();
        }

        private void ShowVistaList(IEnumerable<UIElement> elements)
        {
            CloseLevelsAfter(0);
            SetCurrent(_levels[0], null);

            // The list takes the place of the other programs, and scrolls instead of changing the size of the menu.
            VistaListScroller.Height = VistaProgramsScroller.ActualHeight;
            VistaProgramsScroller.Visibility = Visibility.Hidden;
            VistaListScroller.Visibility = Visibility.Visible;
            _isVistaListShown = true;

            VistaListPanel.Children.Clear();
            foreach (UIElement element in elements)
            {
                VistaListPanel.Children.Add(element);
            }

            VistaAllProgramsItem.Text = GetText("start_menu_back");
            VistaAllProgramsItem.SetResourceReference(StartMenuItem.IconProperty, "StartMenuVistaBackIcon");
            // Search results also show here, and then this is the button to go back
            VistaAllProgramsItem.SubmenuFactory = null;
            VistaAllProgramsItem.HasSubmenu = false;
            UpdateVistaItems();
        }

        private void ToggleVistaAllPrograms()
        {
            if (SearchBox.Text.Length > 0)
            {
                // Also goes back to the start
                SearchBox.Clear();
            }
            else if (_isVistaListShown)
            {
                ShowVistaHome();
            }
            else
            {
                ShowVistaList(CreateVistaPrograms());
                VistaListScroller.ScrollToTop();
            }

            SearchBox.Focus();
        }

        private List<UIElement> CreateVistaPrograms()
        {
            if (!StartMenuPrograms.IsLoaded)
            {
                return [CreatePlaceholder("start_menu_loading")];
            }

            List<StartMenuProgram> programs = new List<StartMenuProgram>(StartMenuPrograms.Programs);

            if (StartMenuPrograms.StoreApps.Count > 0)
            {
                programs.Add(new StartMenuProgram { Name = GetText("start_menu_windows_apps"), Path = StoreAppsFolder, Children = StartMenuPrograms.StoreApps });
            }

            List<UIElement> rows = [];
            AddVistaRows(rows, StartMenuPrograms.Organize(programs, Settings.Instance.StartMenuProgramOrder), 0);
            return rows;
        }

        /// <summary>
        /// Adds the programs and folders, and below each folder that is open its contents.
        /// </summary>
        private void AddVistaRows(List<UIElement> rows, List<StartMenuProgram> programs, int depth)
        {
            if (Settings.Instance.StartMenuProgramOrder == StartMenuProgramOrder.Folder)
            {
                // Vista and 7 have the programs first, and then the folders
                programs = programs.Where(program => !program.IsFolder)
                    .Concat(programs.Where(program => program.IsFolder).OrderBy(program => program.Name, StringComparer.CurrentCultureIgnoreCase))
                    .ToList();
            }

            foreach (StartMenuProgram entry in programs)
            {
                if (!entry.IsFolder)
                {
                    rows.Add(CreateVistaRow(entry, depth));
                    continue;
                }

                StartMenuItem row = CreateVistaRow(entry, depth);
                row.HasSubmenu = false;
                row.SubmenuFactory = null;
                row.StaysOpen = true;
                row.Invoked = () => ToggleVistaFolder(row, entry);
                rows.Add(row);

                if (_expandedFolders.Contains(entry.Path))
                {
                    AddVistaRows(rows, entry.Children, depth + 1);
                }
            }
        }

        private StartMenuItem CreateVistaRow(StartMenuProgram program, int depth)
        {
            StartMenuItem row = CreateProgramItem(program, VistaListStyle, IconSize.Small);
            row.Padding = new Thickness(5 + depth * 16, 2, 4, 2);
            row.Depth = depth;
            return row;
        }

        /// <summary>
        /// Shows or hides the contents of a folder below it, and leaves the rest of the list as it is.
        /// </summary>
        private void ToggleVistaFolder(StartMenuItem row, StartMenuProgram folder)
        {
            UIElementCollection list = VistaListPanel.Children;
            int index = list.IndexOf(row) + 1;

            if (index == 0)
            {
                // The list was replaced in the meantime
                return;
            }

            CloseLevelsAfter(0);
            SetCurrent(_levels[0], null);

            if (_expandedFolders.Remove(folder.Path))
            {
                int count = 0;

                while (index + count < list.Count && list[index + count] is StartMenuItem child && child.Depth > row.Depth)
                {
                    count++;
                }

                list.RemoveRange(index, count);
            }
            else
            {
                _expandedFolders.Add(folder.Path);

                List<UIElement> contents = [];
                AddVistaRows(contents, folder.Children, row.Depth + 1);

                foreach (UIElement element in contents)
                {
                    list.Insert(index++, element);
                }
            }

            UpdateVistaItems();
            SetCurrent(_levels[0], row);
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            string text = SearchBox.Text.Trim();
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (!_vista || !IsOpen)
            {
                return;
            }

            if (text.Length == 0)
            {
                ShowVistaHome();
                return;
            }

            int maxResults = Math.Max(3, (int)((VistaProgramsScroller.ActualHeight - 60) / VistaListRowHeight));
            List<StartMenuProgram> results = StartMenuPrograms.Search(text, maxResults);
            List<UIElement> rows = [];

            if (results.Count > 0)
            {
                TextBlock heading = new TextBlock { Text = GetText("start_menu_programs") };
                heading.SetResourceReference(StyleProperty, "StartMenuVistaHeading");
                rows.Add(heading);
                rows.AddRange(results.Select(program => CreateVistaRow(program, 0)));
                rows.Add(CreateSeparator());
            }

            StartMenuItem everywhere = CreateItem(VistaListStyle, GetText(_seven ? "start_menu_see_more_results" : "start_menu_see_all_results"));
            everywhere.Invoked = () => ShellHelper.StartProcess("search-ms:query=" + Uri.EscapeDataString(text));
            SetDrawnIcon(everywhere, "search", "StartMenuVistaSearchIcon");
            rows.Add(everywhere);

            ShowVistaList(rows);
            VistaListScroller.ScrollToTop();

            if (results.Count > 0)
            {
                SetCurrent(_levels[0], _levels[0].Items[0]);
            }
        }

        /// <summary>
        /// Opens what was typed as if it was entered in the Run dialog. If that is not possible, searches for it.
        /// </summary>
        private void RunSearchText()
        {
            string text = SearchBox.Text.Trim();
            string command = text;
            string arguments = string.Empty;
            int space = text.IndexOf(' ');

            if (space > 0 && !File.Exists(text) && !Directory.Exists(text))
            {
                command = text.Substring(0, space);
                arguments = text.Substring(space + 1);
            }

            Opacity = 0;

            if (!ShellHelper.StartProcess(command, arguments))
            {
                ShellHelper.StartProcess("search-ms:query=" + Uri.EscapeDataString(text));
            }

            HideMenu();
        }

        /// <summary>
        /// Handles the keys that work differently because of the search box.
        /// </summary>
        /// <returns>True if the key needs no further handling.</returns>
        private bool HandleVistaKey(KeyEventArgs e)
        {
            if (_levels.Count > 1)
            {
                return false;
            }

            bool hasText = SearchBox.Text.Length > 0;

            switch (e.Key)
            {
                case Key.Left:
                case Key.Right:
                case Key.Home:
                case Key.End:
                    // Leave these to the search box when there is something to move through
                    return hasText && SearchBox.IsKeyboardFocused;
                case Key.Enter when hasText && _levels[0].Current == null:
                    RunSearchText();
                    e.Handled = true;
                    return true;
                case Key.Escape when hasText:
                    SearchBox.Clear();
                    e.Handled = true;
                    return true;
                case Key.Escape when _isVistaListShown:
                    ShowVistaHome();
                    e.Handled = true;
                    return true;
                default:
                    return false;
            }
        }
        #endregion

        #region Appearance
        /// <summary>
        /// Shows the icon of a place where the user picture is, or the user picture again if there is no place.
        /// </summary>
        private void ShowPlaceIcon(StartMenuItem item)
        {
            bool showIcon = item?.Icon != null;

            if (showIcon)
            {
                VistaPlaceIcon.Source = item.Icon;
            }

            Duration duration = TimeSpan.FromMilliseconds(180);
            VistaPlaceIcon.BeginAnimation(OpacityProperty, new DoubleAnimation(showIcon ? 1 : 0, duration));
            VistaUserPicture.BeginAnimation(OpacityProperty, new DoubleAnimation(showIcon ? 0 : 1, duration));
        }

        /// <summary>
        /// Fades the menu in, as Windows Vista does.
        /// </summary>
        private void FadeIn()
        {
            UpdateGlass();
            Opacity = 1;
            StartPicture();

            if (SystemParameters.ClientAreaAnimation)
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)) { FillBehavior = FillBehavior.Stop });
            }

            // The round Start button sits on top of the corner of the menu
            _taskbar.StartButton?.UpdateFloatingStartTopmost(true);
        }

        private void StopFade()
        {
            BeginAnimation(OpacityProperty, null);

            // Otherwise the blur would still be there after the menu has disappeared
            _glass?.HideGlass();
        }

        /// <summary>
        /// Blurs what is behind the glass of the menu.
        /// </summary>
        private void UpdateGlass()
        {
            if (_handle == IntPtr.Zero || _taskbar == null || PresentationSource.FromVisual(VistaBody) == null)
            {
                return;
            }

            if (!Settings.Instance.AllowBlurBehind || !StartMenuTheme.GetFlag("AllowsTransparency"))
            {
                _glass?.HideGlass();
                return;
            }

            // In right to left languages, the first corner is the right one
            Point corner1 = VistaBody.PointToScreen(new Point(0, 0));
            Point corner2 = VistaBody.PointToScreen(new Point(VistaBody.ActualWidth, VistaBody.ActualHeight));
            int left = (int)Math.Round(Math.Min(corner1.X, corner2.X));
            int top = (int)Math.Round(corner1.Y);
            int width = (int)Math.Round(Math.Max(corner1.X, corner2.X)) - left;
            int height = (int)Math.Round(corner2.Y) - top;

            if (width <= 0 || height <= 0)
            {
                return;
            }

            _glass ??= new StartMenuGlass();
            _glass.ShowBehind(_handle, left, top, width, height, (int)Math.Round(GlassCornerRadius * 2 * _taskbar.DpiScale));
        }

        private void VistaLayout_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_vista && IsOpen && Opacity > 0)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    if (_vista && IsOpen)
                    {
                        UpdateGlass();
                    }
                }));
            }
        }
        #endregion
    }
}
