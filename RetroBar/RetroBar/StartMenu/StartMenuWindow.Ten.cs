using ManagedShell.Common.Enums;
using ManagedShell.Common.Helpers;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static RetroBar.Utilities.ThemeResources;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// The Windows 10 layout below the header of the theme: buttons on the left, all programs by letter, and tiles.
    /// </summary>
    public partial class StartMenuWindow
    {
        private const string TenListStyle = "StartMenuTenListItem";
        private const string TenLetterStyle = "StartMenuTenLetter";
        private const string TenAlphabetStyle = "StartMenuTenAlphabetItem";
        private const string TenRailStyle = "StartMenuTenRailItem";
        private const string TenTileStyle = "StartMenuTenTile";
        private const double TenMinHeight = 560;
        private const double TenMaxHeight = 760;
        private const double TenOtherWidth = 48 + 264 + 40;
        private const int TenMaxGroupColumns = 3;
        private const double TenOtherHeight = 90;
        private const double TenRailWidth = 48;
        private const double TenRailOpenWidth = 230;
        private const int TenRecentlyAddedCount = 3;
        private const int TenMostUsedCount = 6;
        private const int TenResultCount = 30;

        // Characters of the icon font that comes with Windows 10
        private const string MenuGlyph = "\uE700";
        private const string UserGlyph = "\uE77B";
        private const string DocumentsGlyph = "\uE8A5";
        private const string PicturesGlyph = "\uEB9F";
        private const string SettingsGlyph = "\uE713";
        private const string PowerGlyph = "\uE7E8";
        private const string FolderClosedGlyph = "\uE70D";
        private const string FolderOpenGlyph = "\uE70E";

        private readonly Dictionary<string, StartMenuItem> _tenLetters = new Dictionary<string, StartMenuItem>();
        private readonly HashSet<string> _tenOpenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private DispatcherTimer _tenRailTimer;
        private Vector? _tenGrab;
        private (int Group, int Column, int Row)? _tenDropPlace;
        private List<(StartMenuTileGroup Group, Dictionary<StartMenuTile, (int Column, int Row)> Places)> _tenDrop;
        private bool _isCopyingTiles;
        private bool _ten;
        private bool _isTenRailOpen;
        private string _tenSearch = string.Empty;

        #region Contents
        private void ShowTenLayout()
        {
            Visibility others = _ten ? Visibility.Collapsed : Visibility.Visible;
            TwoColumnBody.Visibility = others;
            TwoColumnFooter.Visibility = others;
            TenBody.Visibility = _ten ? Visibility.Visible : Visibility.Collapsed;

            TenListPanel.Children.Clear();
            TenTilesPanel.Children.Clear();
            TenAlphabetPanel.Children.Clear();
            TenRailTop.Children.Clear();
            TenRailBottom.Children.Clear();
            _tenLetters.Clear();
        }

        private void PopulateTen()
        {
            PopulateTenRail();
            PopulateTenTiles();
            _tenSearch = string.Empty;
            ShowTenPrograms();
        }

        private void PopulateTenRail()
        {
            SetTenRail(false, false);

            StartMenuItem menu = CreateTenRailItem(MenuGlyph, GetText("start_menu_ten_start"), () => SetTenRail(!_isTenRailOpen, true));
            menu.StaysOpen = true;
            TenRailTop.Children.Add(menu);

            TenRailBottom.Children.Add(CreateTenRailMenu(UserGlyph, UserName.Text, CreateTenUserItems));
            TenRailBottom.Children.Add(CreateTenRailItem(DocumentsGlyph, GetShellName("shell:Personal", "Documents"), () => ShellHelper.StartProcess("explorer.exe", "shell:Personal")));
            TenRailBottom.Children.Add(CreateTenRailItem(PicturesGlyph, GetShellName("shell:My Pictures", "Pictures"), () => ShellHelper.StartProcess("explorer.exe", "\"shell:My Pictures\"")));
            TenRailBottom.Children.Add(CreateTenRailItem(SettingsGlyph, GetText("start_menu_settings"), () =>
            {
                if (EnvironmentHelper.IsWindows10OrBetter)
                {
                    ShellHelper.StartProcess("ms-settings:");
                }
                else
                {
                    ShellHelper.StartProcess("control.exe");
                }
            }));
            TenRailBottom.Children.Add(CreateTenRailMenu(PowerGlyph, GetText("start_menu_ten_power"), CreateTenPowerItems));
        }

        private StartMenuItem CreateTenRailItem(string glyph, string text, Action invoked)
        {
            StartMenuItem item = CreateItem(TenRailStyle, text);
            item.SubText = glyph;
            item.ToolTip = text;
            item.Invoked = invoked;
            return item;
        }

        private StartMenuItem CreateTenRailMenu(string glyph, string text, Func<List<UIElement>> createItems)
        {
            StartMenuItem item = CreateTenRailItem(glyph, text, null);
            item.HasSubmenu = true;
            item.SubmenuFactory = createItems;
            item.OpensOnClick = true;
            return item;
        }

        private List<UIElement> CreateTenUserItems()
        {
            StartMenuItem account = CreateItem(SubItemStyle, GetText("start_menu_ten_account"));
            account.Invoked = () => ShellHelper.StartProcess("control.exe", "/name Microsoft.UserAccounts");

            return
            [
                account,
                CreatePowerItem(SubItemStyle, "start_menu_lock", ShellHelper.Lock),
                CreatePowerItem(SubItemStyle, "start_menu_ten_sign_out", ShellHelper.Logoff)
            ];
        }

        private List<UIElement> CreateTenPowerItems()
        {
            List<UIElement> items = [];

            if (PowerHelper.CanSleep())
            {
                items.Add(CreatePowerItem(SubItemStyle, "start_menu_sleep", PowerHelper.Sleep));
            }

            if (PowerHelper.CanHibernate())
            {
                items.Add(CreatePowerItem(SubItemStyle, "start_menu_hibernate", PowerHelper.Hibernate));
            }

            // Like Windows 10, this doesn't ask again
            items.Add(CreatePowerItem(SubItemStyle, "start_menu_ten_shut_down", PowerDialog.TurnOff));
            items.Add(CreatePowerItem(SubItemStyle, "start_menu_vista_restart", PowerDialog.Restart));
            return items;
        }

        private void PopulateTenTiles()
        {
            if (StartMenuStore.TileGroups == null && StartMenuPrograms.IsLoaded)
            {
                // The first time, start with what the user already has
                CopyWindowsTiles(true);
            }

            List<StartMenuTileGroup> groups = StartMenuStore.TileGroups ?? [];
            int columnCount = StartMenuStore.TileColumns;

            if (groups.Any(group => group.Tiles.Any(tile => tile.Row < 0)))
            {
                // Give new tiles their place
                groups.ForEach(group => group.Apply(group.Arrange(columnCount)));
                StartMenuStore.SaveTiles();
            }

            SetTenSize(groups, columnCount);

            for (int i = 0; i < groups.Count; i++)
            {
                TenTilesPanel.Children.Add(CreateTenGroupHeading(groups[i], i));

                foreach ((StartMenuTile tile, (int column, int row)) in groups[i].Arrange(columnCount))
                {
                    if (CreateTenTile(tile) is not StartMenuItem item)
                    {
                        // The program is gone. It may be back after an update, so its tile keeps its place.
                        continue;
                    }

                    StartMenuTilePanel.SetTileSize(item, tile.Size);
                    PlaceTenTile(item, i, column, row);
                    TenTilesPanel.Children.Add(item);
                }
            }

            TenTilesHint.SetResourceReference(TextBlock.TextProperty, _isCopyingTiles ? "start_menu_ten_copying" : "start_menu_ten_tiles_hint");
            TenTilesHint.Visibility = groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// Puts as many groups next to each other as it takes to show them without much scrolling.
        /// </summary>
        private void SetTenSize(List<StartMenuTileGroup> groups, int columnCount)
        {
            (double top, double bottom) = GetVerticalSpace();
            double maxHeight = Math.Clamp(bottom - top - TenOtherHeight, 300, TenMaxHeight);
            double screenWidth = _taskbar.Screen.Bounds.Width / _taskbar.DpiScale;
            List<int> rowCounts = groups.Select(group => group.Tiles.Select(tile => tile.Row + tile.Height).DefaultIfEmpty().Max()).ToList();
            int groupColumnCount = 1;

            while (groupColumnCount < Math.Min(groups.Count, TenMaxGroupColumns)
                && StartMenuTilePanel.GetHeight(rowCounts, groupColumnCount) > maxHeight
                && TenOtherWidth + StartMenuTilePanel.GetWidth(columnCount, groupColumnCount + 1) < screenWidth)
            {
                groupColumnCount++;
            }

            TenTilesPanel.SetColumns(columnCount, groupColumnCount);
            TenBody.Height = Math.Min(maxHeight, Math.Max(TenMinHeight, StartMenuTilePanel.GetHeight(rowCounts, groupColumnCount) + 10));
        }

        private TextBlock CreateTenGroupHeading(StartMenuTileGroup group, int index)
        {
            TextBlock heading = new TextBlock { Text = group.Name, Background = Brushes.Transparent };
            heading.SetResourceReference(StyleProperty, "StartMenuTenHeading");
            heading.Margin = new Thickness(2, 9, 0, 7);
            StartMenuTilePanel.SetGroup(heading, index);
            StartMenuTilePanel.SetIsHeading(heading, true);

            if (string.IsNullOrEmpty(group.Name))
            {
                heading.MouseEnter += (_, _) => heading.Text = GetText("start_menu_ten_name_group");
                heading.MouseLeave += (_, _) => heading.Text = string.Empty;
            }

            heading.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                HideMenu();

                if (RenameDialog.Ask(group.Name ?? string.Empty) is string name)
                {
                    group.Name = name;
                    StartMenuStore.SaveTiles();
                }
            };

            return heading;
        }

        private static void PlaceTenTile(StartMenuItem item, int group, int column, int row)
        {
            StartMenuTilePanel.SetGroup(item, group);
            StartMenuTilePanel.SetColumn(item, column);
            StartMenuTilePanel.SetRow(item, row);
        }

        private StartMenuItem CreateTenTile(StartMenuTile tile)
        {
            StartMenuItem item;

            if (tile.Children != null)
            {
                item = CreateItem(TenTileStyle, string.IsNullOrEmpty(tile.Name) ? GetText("start_menu_ten_folder") : tile.Name);
                SetDrawnIcon(item, "programfolder", "StartMenuProgramFolderIcon");
                item.HasSubmenu = true;
                item.OpensOnClick = true;
                item.SubmenuFactory = () => CreateTenFolderItems(tile);
            }
            else if (FindTenProgram(tile) is StartMenuProgram program)
            {
                item = CreateProgramItem(program, TenTileStyle, IconSize.ExtraLarge);
                item.Text = tile.Name ?? program.Name;
            }
            else
            {
                return null;
            }

            item.Tile = tile;
            item.IsPinnedItem = true;
            item.ToolTip = item.Text;
            return item;
        }

        private List<UIElement> CreateTenFolderItems(StartMenuTile folder)
        {
            List<UIElement> items = [];

            foreach (StartMenuTile tile in folder.Children)
            {
                if (FindTenProgram(tile) is StartMenuProgram program)
                {
                    StartMenuItem item = CreateProgramItem(program, SubItemStyle, IconSize.Small);
                    item.Text = tile.Name ?? program.Name;
                    items.Add(item);
                }
            }

            return items.Count > 0 ? items : [CreatePlaceholder("start_menu_empty")];
        }

        /// <summary>
        /// Finds the program of a tile. Windows can have tiles for programs that are not in the list of all programs.
        /// </summary>
        private static StartMenuProgram FindTenProgram(StartMenuTile tile)
        {
            if (string.IsNullOrEmpty(tile.Path))
            {
                return null;
            }

            if (StartMenuPrograms.Find(tile.Path) is StartMenuProgram program)
            {
                return program;
            }

            bool isApp = tile.Path.StartsWith(StartMenuProgram.StoreAppPrefix);

            // Store apps have an exclamation mark in their ID, and are all in the list as long as they are installed
            if (isApp ? tile.Path.Contains('!') : !File.Exists(tile.Path))
            {
                return null;
            }

            return new StartMenuProgram { Name = tile.Name ?? (isApp ? tile.Path.Substring(StartMenuProgram.StoreAppPrefix.Length) : StartMenuPrograms.GetDisplayName(tile.Path, false)), Path = tile.Path };
        }

        /// <summary>
        /// Takes over the tiles of the real Start menu.
        /// </summary>
        /// <param name="isFirst">Whether this is not something the user asked for.</param>
        private async void CopyWindowsTiles(bool isFirst)
        {
            if (_isCopyingTiles)
            {
                return;
            }

            _isCopyingTiles = true;
            (List<StartMenuTileGroup> groups, int columnCount) = await StartMenuWindowsLayout.LoadAsync();
            _isCopyingTiles = false;

            if (groups.Count > 0)
            {
                StartMenuStore.SetTiles(groups, columnCount);
            }
            else if (isFirst)
            {
                // Then the pinned programs of the other menus are the next best thing
                List<StartMenuTile> tiles = StartMenuStore.Pinned.Select(path => new StartMenuTile { Path = path }).ToList();
                StartMenuStore.SetTiles(tiles.Count > 0 ? [new StartMenuTileGroup { Name = GetText("start_menu_ten_pinned"), Tiles = tiles }] : [], columnCount);
            }
            else
            {
                MessageBox.Show(GetText("start_menu_ten_copy_failed"), GetText("start_menu_ten_copy_title"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (_ten && !IsOpen && _taskbar != null)
            {
                Populate();
            }
            else
            {
                PopulateLater();
            }
        }

        private void AskToCopyWindowsTiles()
        {
            if (StartMenuStore.TileGroups?.Count > 0 && !Confirm(GetText("start_menu_ten_copy_confirm"), GetText("start_menu_ten_copy_title")))
            {
                return;
            }

            CopyWindowsTiles(false);
        }

        private void UpdateTenItems()
        {
            Panel list = TenAlphabetScroller.Visibility == Visibility.Visible ? TenAlphabetPanel : TenListPanel;

            SetMainItems(list.Children.OfType<StartMenuItem>()
                .Concat(TenTilesPanel.GetTiles().OfType<StartMenuItem>())
                .Concat(TenRailTop.Children.OfType<StartMenuItem>())
                .Concat(TenRailBottom.Children.OfType<StartMenuItem>()));
        }
        #endregion

        #region Program list
        private void ShowTenPrograms()
        {
            SetCurrent(_levels[0], null);
            TenListPanel.Children.Clear();
            _tenLetters.Clear();
            TenSearchBar.Visibility = Visibility.Collapsed;
            TenAlphabetScroller.Visibility = Visibility.Collapsed;
            TenListScroller.Visibility = Visibility.Visible;

            if (!StartMenuPrograms.IsLoaded)
            {
                TenListPanel.Children.Add(CreatePlaceholder("start_menu_loading"));
                UpdateTenItems();
                return;
            }

            if (Settings.Instance.ShowStartMenuRecentlyAdded)
            {
                AddTenSection("start_menu_ten_recently_added", StartMenuPrograms.GetRecentlyAdded(TenRecentlyAddedCount));
            }

            if (Settings.Instance.ShowStartMenuRecentPrograms)
            {
                int count = Settings.Instance.StartMenuRecentLimit > 0 ? Settings.Instance.StartMenuRecentLimit : TenMostUsedCount;
                AddTenSection("start_menu_ten_most_used", StartMenuPrograms.GetFrequent(count, []));
            }

            foreach (IGrouping<string, StartMenuProgram> group in StartMenuPrograms.GetByName().GroupBy(program => GetTenLetter(program.Name)).OrderBy(group => group.Key, TenLetterComparer))
            {
                StartMenuItem letter = CreateItem(TenLetterStyle, group.Key);
                letter.StaysOpen = true;
                letter.Invoked = ShowTenAlphabet;
                TenListPanel.Children.Add(letter);
                _tenLetters[group.Key] = letter;

                foreach (StartMenuProgram program in group)
                {
                    TenListPanel.Children.Add(CreateTenRow(program));

                    if (program.IsFolder && _tenOpenFolders.Contains(program.Path))
                    {
                        foreach (StartMenuItem child in CreateTenFolderRows(program))
                        {
                            TenListPanel.Children.Add(child);
                        }
                    }
                }
            }

            UpdateTenItems();
        }

        private void AddTenSection(string textKey, List<StartMenuProgram> programs)
        {
            if (programs.Count == 0)
            {
                return;
            }

            TextBlock heading = new TextBlock { Text = GetText(textKey) };
            heading.SetResourceReference(StyleProperty, "StartMenuTenHeading");
            TenListPanel.Children.Add(heading);

            foreach (StartMenuProgram program in programs)
            {
                StartMenuItem row = CreateTenRow(program);
                row.IsRecentItem = true;
                TenListPanel.Children.Add(row);
            }
        }

        private StartMenuItem CreateTenRow(StartMenuProgram program)
        {
            StartMenuItem row = CreateProgramItem(program, TenListStyle, IconSize.Large);

            if (program.IsFolder)
            {
                row.HasSubmenu = false;
                row.SubmenuFactory = null;
                row.StaysOpen = true;
                row.SubText = _tenOpenFolders.Contains(program.Path) ? FolderOpenGlyph : FolderClosedGlyph;
                row.Invoked = () => ToggleTenFolder(row, program);
            }

            return row;
        }

        private List<StartMenuItem> CreateTenFolderRows(StartMenuProgram folder)
        {
            // Like Windows 10, without the folders in it
            return StartMenuPrograms.GetPrograms(folder).Select(program =>
            {
                StartMenuItem row = CreateTenRow(program);
                row.Padding = new Thickness(row.Padding.Left + 32, 0, 4, 0);
                row.Depth = 1;
                return row;
            }).ToList();
        }

        private void ToggleTenFolder(StartMenuItem row, StartMenuProgram folder)
        {
            UIElementCollection list = TenListPanel.Children;
            int index = list.IndexOf(row) + 1;

            if (index == 0)
            {
                // The list was replaced in the meantime
                return;
            }

            if (_tenOpenFolders.Remove(folder.Path))
            {
                row.SubText = FolderClosedGlyph;

                while (index < list.Count && list[index] is StartMenuItem { Depth: > 0 })
                {
                    list.RemoveAt(index);
                }
            }
            else
            {
                _tenOpenFolders.Add(folder.Path);
                row.SubText = FolderOpenGlyph;

                foreach (StartMenuItem child in CreateTenFolderRows(folder))
                {
                    list.Insert(index++, child);
                }
            }

            UpdateTenItems();
        }
        #endregion

        #region Letters
        private static readonly IComparer<string> TenLetterComparer = Comparer<string>.Create((x, y) =>
        {
            // Symbols and numbers come before the letters
            static int GetGroup(string letter) => letter == "&" ? 0 : letter == "#" ? 1 : 2;

            int difference = GetGroup(x) - GetGroup(y);
            return difference != 0 ? difference : string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase);
        });

        /// <summary>
        /// Gets the heading that a program goes under. Letters with an accent go with the ones without.
        /// </summary>
        private static string GetTenLetter(string name)
        {
            foreach (char character in name.Trim().Normalize(NormalizationForm.FormD))
            {
                if (char.IsDigit(character))
                {
                    return "#";
                }

                return char.IsLetter(character) ? char.ToUpper(character, CultureInfo.CurrentCulture).ToString() : "&";
            }

            return "&";
        }

        /// <summary>
        /// Shows all letters, to get to one of them quickly.
        /// </summary>
        private void ShowTenAlphabet()
        {
            SetCurrent(_levels[0], null);
            TenAlphabetPanel.Children.Clear();

            IEnumerable<string> letters = Enumerable.Range('A', 26).Select(letter => ((char)letter).ToString())
                .Concat(["&", "#"])
                .Union(_tenLetters.Keys)
                .OrderBy(letter => letter, TenLetterComparer);

            foreach (string letter in letters)
            {
                StartMenuItem item = CreateItem(TenAlphabetStyle, letter);
                item.IsEnabled = _tenLetters.ContainsKey(letter);
                item.StaysOpen = true;
                item.Invoked = () => GoToTenLetter(letter);
                TenAlphabetPanel.Children.Add(item);
            }

            TenListScroller.Visibility = Visibility.Hidden;
            TenAlphabetScroller.Visibility = Visibility.Visible;
            UpdateTenItems();
        }

        private void HideTenAlphabet()
        {
            SetCurrent(_levels[0], null);
            TenAlphabetScroller.Visibility = Visibility.Collapsed;
            TenListScroller.Visibility = Visibility.Visible;
            UpdateTenItems();
        }

        private void GoToTenLetter(string letter)
        {
            HideTenAlphabet();

            if (_tenLetters.TryGetValue(letter, out StartMenuItem heading))
            {
                TenListScroller.ScrollToVerticalOffset(heading.TranslatePoint(new Point(0, 0), TenListPanel).Y);
            }
        }
        #endregion

        #region Search
        /// <summary>
        /// Shows the programs with the typed text in their name, in place of the list.
        /// </summary>
        private void SearchTen(string text)
        {
            _tenSearch = text;

            if (text.Length == 0)
            {
                ShowTenPrograms();
                TenListScroller.ScrollToTop();
                return;
            }

            CloseLevelsAfter(0);
            SetCurrent(_levels[0], null);
            TenAlphabetScroller.Visibility = Visibility.Collapsed;
            TenListScroller.Visibility = Visibility.Visible;
            TenSearchBar.Visibility = Visibility.Visible;
            TenSearchText.Text = text;
            TenListPanel.Children.Clear();
            _tenLetters.Clear();

            foreach (StartMenuProgram program in StartMenuPrograms.Search(text, TenResultCount))
            {
                TenListPanel.Children.Add(CreateTenRow(program));
            }

            if (TenListPanel.Children.Count == 0)
            {
                TenListPanel.Children.Add(CreatePlaceholder("start_menu_ten_no_results"));
            }

            TenListScroller.ScrollToTop();
            UpdateTenItems();
            // Enter opens the first one
            SetCurrent(_levels[0], TenListPanel.Children.OfType<StartMenuItem>().FirstOrDefault(item => item.IsEnabled));
        }

        private void HandleTenText(TextCompositionEventArgs e)
        {
            if (_levels.Count == 1 && e.Text.Length > 0 && !e.Text.Any(char.IsControl) && (_tenSearch.Length > 0 || !string.IsNullOrWhiteSpace(e.Text)))
            {
                SearchTen(_tenSearch + e.Text);
                e.Handled = true;
            }
        }
        #endregion

        #region Buttons on the left
        private void SetTenRail(bool isOpen, bool isAnimated)
        {
            _tenRailTimer?.Stop();
            _isTenRailOpen = isOpen;
            TenRail.SetResourceReference(Border.BackgroundProperty, isOpen ? "StartMenuTenRailOpenBackground" : "StartMenuTenRailBackground");

            double width = isOpen ? TenRailOpenWidth : TenRailWidth;

            if (isAnimated)
            {
                TenRail.BeginAnimation(WidthProperty, new DoubleAnimation(width, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            else
            {
                TenRail.BeginAnimation(WidthProperty, null);
                TenRail.Width = width;
            }
        }

        private void TenRail_MouseEnter(object sender, MouseEventArgs e)
        {
            if (_tenRailTimer == null)
            {
                _tenRailTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
                _tenRailTimer.Tick += (_, _) =>
                {
                    _tenRailTimer.Stop();

                    if (IsOpen && TenRail.IsMouseOver && _levels.Count == 1)
                    {
                        SetTenRail(true, true);
                    }
                };
            }

            if (!_isTenRailOpen)
            {
                _tenRailTimer.Start();
            }
        }

        private void TenRail_MouseLeave(object sender, MouseEventArgs e)
        {
            _tenRailTimer?.Stop();

            // The submenus of the buttons would stay behind
            if (_isTenRailOpen && _levels.Count == 1)
            {
                SetTenRail(false, true);
            }
        }
        #endregion

        #region Tiles
        /// <summary>
        /// Moves the dragged tile to the place under the mouse, and the others out of its way. They go back when it moves on.
        /// </summary>
        private void DragTile(StartMenuTilePanel panel, MouseEventArgs e)
        {
            List<StartMenuTileGroup> groups = StartMenuStore.TileGroups;

            if (groups == null || _dragItem.Tile is not StartMenuTile dragged)
            {
                return;
            }

            _tenGrab ??= _dragStart - _dragItem.TranslatePoint(new Point(0, 0), this);
            Dictionary<StartMenuTile, StartMenuItem> items = panel.Children.OfType<StartMenuItem>().ToDictionary(item => item.Tile);
            // The tiles themselves still have the places from before the drag
            List<int> rowCounts = groups.Select(group => group.Tiles.Where(tile => tile != dragged && items.ContainsKey(tile)).Select(tile => tile.Row + tile.Height).DefaultIfEmpty().Max()).ToList();
            (int Group, int Column, int Row) place = panel.GetPlaceAt(e.GetPosition(panel) - _tenGrab.Value, rowCounts);

            if (place == _tenDropPlace)
            {
                return;
            }

            _tenDropPlace = place;
            _tenDrop = [];

            // One more than there are, since a tile below all others starts a new group
            for (int i = 0; i <= groups.Count; i++)
            {
                IEnumerable<StartMenuTile> others = i < groups.Count ? groups[i].Tiles.Where(tile => tile != dragged) : [];
                StartMenuTileGroup group = new StartMenuTileGroup { Name = i < groups.Count ? groups[i].Name : string.Empty, Tiles = others.ToList() };

                if (i == place.Group)
                {
                    group.Tiles.Add(dragged);
                }

                Dictionary<StartMenuTile, (int Column, int Row)> places = group.Arrange(StartMenuStore.TileColumns, i == place.Group ? dragged : null, place.Column, place.Row);
                _tenDrop.Add((group, places));

                foreach ((StartMenuTile tile, (int column, int row)) in places)
                {
                    if (items.TryGetValue(tile, out StartMenuItem item))
                    {
                        PlaceTenTile(item, i, column, row);
                    }
                }
            }
        }

        private void FinishTileDrag()
        {
            if (_tenDrop != null)
            {
                foreach ((StartMenuTileGroup group, Dictionary<StartMenuTile, (int Column, int Row)> places) in _tenDrop)
                {
                    group.Apply(places);
                }

                StartMenuStore.SetTiles(_tenDrop.Select(drop => drop.Group).Where(group => group.Tiles.Count > 0).ToList(), StartMenuStore.TileColumns);
            }

            _tenDrop = null;
            _tenDropPlace = null;
            _tenGrab = null;
        }

        private void ResizeTile(StartMenuTile tile, StartMenuTileSize size)
        {
            if (StartMenuStore.TileGroups?.FirstOrDefault(group => group.Tiles.Contains(tile)) is not StartMenuTileGroup group)
            {
                return;
            }

            tile.Size = size;
            group.Apply(group.Arrange(StartMenuStore.TileColumns, tile, tile.Column, tile.Row));
            StartMenuStore.SaveTiles();
            PopulateLater();
        }

        private void ShowTileFolderMenu(StartMenuItem item)
        {
            ContextMenu menu = CreateContextMenu(item);
            SetTextRendering(menu);

            MenuItem unpin = new MenuItem { Header = GetText("start_menu_ten_unpin") };
            unpin.Click += (_, _) =>
            {
                StartMenuStore.TileGroups?.ForEach(group => group.Tiles.Remove(item.Tile));
                StartMenuStore.SaveTiles();
                PopulateLater();
            };

            menu.Items.Add(CreateTileSizeMenuItem(item));
            menu.Items.Add(unpin);
            menu.IsOpen = true;
        }

        private MenuItem CreateTileSizeMenuItem(StartMenuItem item)
        {
            MenuItem resize = new MenuItem { Header = GetText("start_menu_ten_resize") };

            foreach ((StartMenuTileSize size, string textKey) in new[]
            {
                (StartMenuTileSize.Small, "start_menu_ten_small"),
                (StartMenuTileSize.Medium, "start_menu_ten_medium"),
                (StartMenuTileSize.Wide, "start_menu_ten_wide"),
                (StartMenuTileSize.Large, "start_menu_ten_large")
            })
            {
                MenuItem option = new MenuItem { Header = GetText(textKey), IsChecked = item.Tile.Size == size };
                option.Click += (_, _) => ResizeTile(item.Tile, size);
                resize.Items.Add(option);
            }

            return resize;
        }
        #endregion

        #region Keyboard
        private bool HandleTenKey(KeyEventArgs e)
        {
            MenuLevel level = _levels[0];

            if (_levels.Count > 1)
            {
                return false;
            }

            switch (e.Key)
            {
                case Key.Back when _tenSearch.Length > 0:
                    SearchTen(_tenSearch.Substring(0, _tenSearch.Length - 1));
                    break;
                case Key.Escape when _tenSearch.Length > 0:
                    SearchTen(string.Empty);
                    break;
                case Key.Escape when TenAlphabetScroller.Visibility == Visibility.Visible:
                    HideTenAlphabet();
                    break;
                case Key.Up or Key.Down or Key.Left or Key.Right when level.Current != null:
                    if (!MoveInTen(level, e.Key))
                    {
                        return false;
                    }
                    break;
                default:
                    return false;
            }

            e.Handled = true;
            return true;
        }

        private bool MoveInTen(MenuLevel level, Key key)
        {
            StartMenuItem current = level.Current;
            bool isSideways = key is Key.Left or Key.Right;
            bool isForward = key == Key.Right != (FlowDirection == FlowDirection.RightToLeft);
            Panel list = TenAlphabetScroller.Visibility == Visibility.Visible ? TenAlphabetPanel : TenListPanel;

            if (IsInPanel(current, TenTilesPanel) || IsInPanel(current, TenAlphabetPanel))
            {
                StartMenuItem next = FindNextTo(current, (Panel)current.Parent, key);

                if (next != null)
                {
                    SetCurrent(level, next);
                }
                else if (isSideways && !isForward && IsInPanel(current, TenTilesPanel))
                {
                    MoveToPanel(level, list);
                }
                else if (isSideways)
                {
                    MoveToPanel(level, isForward ? TenTilesPanel : TenRailBottom);
                }

                return true;
            }

            if (!isSideways || current.HasSubmenu && isForward)
            {
                return false;
            }

            if (IsInPanel(current, list))
            {
                MoveToPanel(level, isForward ? TenTilesPanel : TenRailBottom);
            }
            else if (isForward)
            {
                MoveToPanel(level, list);
            }

            return true;
        }

        /// <summary>
        /// Finds the closest item in the direction of an arrow key.
        /// </summary>
        private static StartMenuItem FindNextTo(StartMenuItem current, Panel panel, Key key)
        {
            Point GetCenter(StartMenuItem item) => item.TranslatePoint(new Point(item.ActualWidth / 2, item.ActualHeight / 2), panel);

            Point from = GetCenter(current);

            return panel.Children.OfType<StartMenuItem>()
                .Where(item => item != current && item.IsEnabled)
                .Select(item =>
                {
                    Vector distance = GetCenter(item) - from;
                    double along = key switch { Key.Left => -distance.X, Key.Right => distance.X, Key.Up => -distance.Y, _ => distance.Y };
                    double across = Math.Abs(key is Key.Left or Key.Right ? distance.Y : distance.X);
                    return (Item: item, Along: along, Across: across);
                })
                .Where(candidate => candidate.Along > 4 && candidate.Across <= candidate.Along * 1.5)
                .OrderBy(candidate => candidate.Along + (candidate.Across * 2))
                .Select(candidate => candidate.Item)
                .FirstOrDefault();
        }
        #endregion
    }
}
