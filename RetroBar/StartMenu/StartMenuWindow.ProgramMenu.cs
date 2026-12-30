using ManagedShell.Common.Enums;
using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using RetroBar.Utilities;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static RetroBar.Utilities.ThemeResources;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// The right-click menu of a program, in the order of the one in Windows 7.
    /// </summary>
    public partial class StartMenuWindow
    {
        private void ShowProgramContextMenu(StartMenuItem item)
        {
            StartMenuProgram program = item.Program;

            if (program == null)
            {
                return;
            }

            ContextMenu menu = CreateContextMenu(item);
            SetTextRendering(menu);

            MenuItem AddCommand(string textKey, Action action)
            {
                MenuItem command = new MenuItem { Header = GetText(textKey) };
                command.Click += (sender, args) => action();
                menu.Items.Add(command);
                return command;
            }

            // For things that take the user somewhere else
            MenuItem AddLeavingCommand(string textKey, Action action)
            {
                return AddCommand(textKey, () =>
                {
                    Opacity = 0;
                    CloseLevelsAfter(0);
                    action();
                    HideMenu();
                });
            }

            // For things that show a window, so that the right-click menu is gone before that
            MenuItem AddDialogCommand(string textKey, Action action)
            {
                return AddCommand(textKey, () => Dispatcher.BeginInvoke(DispatcherPriority.Background, action));
            }

            void AddSeparator()
            {
                if (menu.Items.Count > 0 && menu.Items[menu.Items.Count - 1] is not Separator)
                {
                    menu.Items.Add(new Separator());
                }
            }

            bool isFile = !program.IsStoreApp && File.Exists(program.Path);

            AddCommand("start_menu_open", () => Invoke(item)).FontWeight = FontWeights.Bold;

            if (CanRunAsAdministrator(program))
            {
                AddLeavingCommand("start_menu_troubleshoot", () => StartMenuShell.TroubleshootCompatibility(program));
                AddCommand("start_menu_run_as_admin", () => RunAsAdministrator(program)).Icon = CreateShieldIcon();
                AddLeavingCommand("start_menu_run_as_user", () => StartMenuShell.RunAsDifferentUser(program));
            }

            AddSeparator();

            string taskbarPin = StartMenuShell.FindTaskbarPin(program);

            if (taskbarPin != null)
            {
                AddCommand("start_menu_unpin_taskbar", () => ShellHelper.SendToRecycleBin(taskbarPin));
            }
            else if (isFile || program.IsStoreApp)
            {
                AddCommand("start_menu_pin_taskbar", () => StartMenuShell.PinToTaskbar(program));
            }

            if (!item.IsDefaultApp)
            {
                bool isPinned = _ten ? StartMenuStore.HasTile(program.Path) : StartMenuStore.IsPinned(program.Path);
                MenuItem pin = AddCommand(isPinned ? "start_menu_unpin" : "start_menu_pin", () =>
                {
                    if (_ten && isPinned)
                    {
                        StartMenuStore.RemoveTiles(program.Path);
                    }
                    else if (_ten)
                    {
                        StartMenuStore.AddTile(program.Path, GetText("start_menu_ten_pinned"));
                    }
                    else if (isPinned)
                    {
                        StartMenuStore.Unpin(program.Path);
                    }
                    else
                    {
                        StartMenuStore.Pin(program.Path);
                    }
                    PopulateLater();
                });
                pin.IsEnabled = isPinned || _ten || StartMenuStore.Pinned.Count(path => StartMenuPrograms.Find(path) != null) < Settings.Instance.StartMenuPinnedLimit;

                if (item.Tile != null)
                {
                    menu.Items.Add(CreateTileSizeMenuItem(item));
                }
            }

            AddSeparator();

            if (isFile)
            {
                AddCommand("start_menu_copy_path", () => StartMenuShell.CopyPath(program.Path));
                AddLeavingCommand("start_menu_previous_versions", () => StartMenuShell.ShowPreviousVersions(program.Path));
                AddSeparator();
                menu.Items.Add(CreateSendToMenuItem(program));
                AddSeparator();
                AddCommand("start_menu_copy", () => StartMenuShell.CopyFile(program.Path));
                AddSeparator();
            }

            if (item.IsRecentItem || item.IsDefaultApp)
            {
                AddCommand("start_menu_remove", () =>
                {
                    StartMenuStore.Hide(program.Path);
                    PopulateLater();
                });
            }

            if (isFile && !item.IsDefaultApp)
            {
                AddDialogCommand("start_menu_delete", () => DeleteShortcut(program));
                AddDialogCommand("start_menu_rename", () => RenameProgram(program));
            }

            AddDialogCommand("start_menu_uninstall", () => Uninstall(program));
            AddSeparator();

            if (isFile)
            {
                AddLeavingCommand("start_menu_open_location", () => ShellHelper.StartProcess("explorer.exe", $"/select,\"{program.Path}\""));
                AddSeparator();
            }

            if (IsInProgramsList(item))
            {
                menu.Items.Add(CreateOrganizeMenuItem());
                AddSeparator();
            }

            if (isFile)
            {
                AddLeavingCommand("start_menu_properties", () => ShellHelper.ShowFileProperties(program.Path));
            }

            if (menu.Items[menu.Items.Count - 1] is Separator last)
            {
                menu.Items.Remove(last);
            }

            menu.IsOpen = true;
        }

        private MenuItem CreateSendToMenuItem(StartMenuProgram program)
        {
            MenuItem sendTo = new MenuItem { Header = GetText("start_menu_send_to") };
            // Without anything in it, there would be no arrow
            sendTo.Items.Add(new MenuItem { Header = GetText("start_menu_empty"), IsEnabled = false });

            bool isFilled = false;
            sendTo.SubmenuOpened += (sender, args) =>
            {
                if (isFilled)
                {
                    return;
                }

                isFilled = true;
                var targets = StartMenuShell.GetSendToTargets();

                if (targets.Count == 0)
                {
                    return;
                }

                sendTo.Items.Clear();

                foreach ((string name, string path) in targets)
                {
                    // A text block, because an underscore in a name is not a shortcut key
                    MenuItem target = new MenuItem { Header = new TextBlock { Text = name } };
                    LoadMenuIcon(target, path);
                    target.Click += (clicked, clickArgs) =>
                    {
                        HideMenu();
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => StartMenuShell.SendTo(program.Path, path)));
                    };
                    sendTo.Items.Add(target);
                }
            };

            return sendTo;
        }

        private static async void LoadMenuIcon(MenuItem item, string path)
        {
            try
            {
                item.Icon = CreateMenuIcon(await StartMenuIcons.GetAsync(path, IconSize.Small));
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuWindow: Unable to load the icon of {path}: {e.Message}");
            }
        }

        private static Image CreateMenuIcon(ImageSource source)
        {
            Image image = new Image { Source = source, Width = 16, Height = 16 };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        private static Image CreateShieldIcon()
        {
            return CreateMenuIcon(Imaging.CreateBitmapSourceFromHIcon(System.Drawing.SystemIcons.Shield.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()));
        }

        private void RenameProgram(StartMenuProgram program)
        {
            HideMenu();

            string name = Path.GetFileNameWithoutExtension(program.Path);
            string newName = RenameDialog.Ask(name);

            if (newName == null)
            {
                return;
            }

            string newPath = Path.Combine(Path.GetDirectoryName(program.Path), newName + Path.GetExtension(program.Path));

            if (StartMenuShell.Rename(program.Path, newPath))
            {
                // Keeps it pinned, and in its place in the recent programs
                StartMenuStore.Rename(program.Path, newPath);
                _ = StartMenuPrograms.RefreshAsync();
            }
        }
    }
}
