using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using static RetroBar.Utilities.ThemeResources;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// The "Organize by" menu, which sets the order of the list of all programs.
    /// </summary>
    public partial class StartMenuWindow
    {
        private bool IsProgramsFlyoutOpen => _levels.Count > 1 && _levels[1].Owner.SubmenuFactory == (Func<List<UIElement>>)CreateAllProgramsItems;

        private bool IsVistaProgramsListShown => _vista && _isVistaListShown && SearchBox.Text.Length == 0;

        /// <summary>
        /// Whether this is in the list of all programs, rather than a pinned or recent program.
        /// </summary>
        private bool IsInProgramsList(StartMenuItem item)
        {
            return IsProgramsFlyoutOpen && GetLevelIndex(item) > 0 || IsVistaProgramsListShown && IsInPanel(item, VistaListPanel);
        }

        private MenuItem CreateOrganizeMenuItem()
        {
            MenuItem organize = new MenuItem { Header = GetText("start_menu_organize_by") };

            void AddOrder(StartMenuProgramOrder order, string textKey)
            {
                MenuItem choice = new MenuItem
                {
                    Header = GetText(textKey),
                    IsCheckable = true,
                    IsChecked = Settings.Instance.StartMenuProgramOrder == order
                };
                choice.Click += (sender, args) =>
                {
                    Settings.Instance.StartMenuProgramOrder = order;
                    // Let the right-click menu close first
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(RefreshProgramsList));
                };
                organize.Items.Add(choice);
            }

            AddOrder(StartMenuProgramOrder.Folder, "start_menu_organize_folder");
            AddOrder(StartMenuProgramOrder.Name, "start_menu_organize_name");
            AddOrder(StartMenuProgramOrder.MostUsed, "start_menu_organize_most_used");
            AddOrder(StartMenuProgramOrder.DateInstalled, "start_menu_organize_date");

            return organize;
        }

        /// <summary>
        /// Shows the list in its new order right away, if it is open.
        /// </summary>
        private void RefreshProgramsList()
        {
            if (!IsOpen)
            {
                return;
            }

            if (IsVistaProgramsListShown)
            {
                ShowVistaList(CreateVistaPrograms());
                VistaListScroller.ScrollToTop();
            }
            else if (IsProgramsFlyoutOpen)
            {
                StartMenuItem owner = _levels[1].Owner;
                CloseLevelsAfter(0);
                OpenSubmenu(owner, false);
            }
        }

        /// <summary>
        /// Right-clicks on folders and empty space in the submenus with programs. Programs have their own menu.
        /// </summary>
        private void ProgramsFrame_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            _hoverTimer.Stop();
            e.Handled = true;

            ContextMenu menu = CreateContextMenu((UIElement)sender);
            SetTextRendering(menu);
            menu.Items.Add(CreateOrganizeMenuItem());
            menu.IsOpen = true;
        }
    }
}
