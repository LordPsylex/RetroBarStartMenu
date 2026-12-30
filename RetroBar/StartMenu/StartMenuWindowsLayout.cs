using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using ManagedShell.ShellFolders;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Reads the tiles of the real Start menu of Windows 10, with the PowerShell command that Windows has for this.
    /// </summary>
    internal static class StartMenuWindowsLayout
    {
        private const int Timeout = 20000;

        /// <summary>
        /// Gets the groups of tiles, and how many small tiles fit next to each other in a group. There are no groups if it didn't work.
        /// </summary>
        public static Task<(List<StartMenuTileGroup> Groups, int ColumnCount)> LoadAsync()
        {
            TaskCompletionSource<(List<StartMenuTileGroup> Groups, int ColumnCount)> completion = new();

            // Looking up names needs a single-threaded apartment, so the thread pool is not suitable
            Thread thread = new Thread(() =>
            {
                try
                {
                    completion.TrySetResult(Load());
                }
                catch (Exception e)
                {
                    ShellLogger.Warning($"StartMenuWindowsLayout: Unable to read the Start layout: {e.Message}");
                    completion.TrySetResult(([], 6));
                }
            })
            {
                IsBackground = true,
                Name = "Start layout"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            return completion.Task;
        }

        private static (List<StartMenuTileGroup> Groups, int ColumnCount) Load()
        {
            if (!EnvironmentHelper.IsWindows10OrBetter)
            {
                return ([], 6);
            }

            string path = Path.Combine(Path.GetTempPath(), $"RetroBar-{Guid.NewGuid():N}.xml");

            try
            {
                Export(path);
                return Parse(XDocument.Load(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static void Export(string path)
        {
            ProcessStartInfo start = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                CreateNoWindow = true,
                UseShellExecute = false
            };
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-NonInteractive");
            start.ArgumentList.Add("-Command");
            start.ArgumentList.Add($"Export-StartLayout -LiteralPath '{path.Replace("'", "''")}'");

            using Process process = Process.Start(start);

            if (!process.WaitForExit(Timeout))
            {
                process.Kill();
                throw new TimeoutException("PowerShell took too long");
            }
        }

        internal static (List<StartMenuTileGroup> Groups, int ColumnCount) Parse(XDocument layout)
        {
            XElement start = layout.Descendants().FirstOrDefault(element => element.Name.LocalName == "StartLayout");
            int columnCount = GetNumber(start, "GroupCellWidth", 6);
            List<StartMenuTileGroup> groups = [];

            foreach (XElement group in layout.Descendants().Where(element => element.Name.LocalName == "Group"))
            {
                List<StartMenuTile> tiles = group.Elements().Select(ParseTile).Where(tile => tile != null).ToList();

                if (tiles.Count > 0)
                {
                    groups.Add(new StartMenuTileGroup { Name = (string)group.Attribute("Name") ?? string.Empty, Tiles = tiles });
                }
            }

            return (groups, Math.Clamp(columnCount, 4, 8));
        }

        private static StartMenuTile ParseTile(XElement element)
        {
            StartMenuTile tile = new StartMenuTile
            {
                Size = (string)element.Attribute("Size") switch
                {
                    "1x1" => StartMenuTileSize.Small,
                    "4x2" => StartMenuTileSize.Wide,
                    "4x4" => StartMenuTileSize.Large,
                    _ => StartMenuTileSize.Medium
                },
                Column = GetNumber(element, "Column", -1),
                Row = GetNumber(element, "Row", -1)
            };

            if (element.Name.LocalName == "Folder")
            {
                tile.Name = (string)element.Attribute("Name") ?? string.Empty;
                tile.Children = element.Elements().Select(ParseTile).Where(child => child != null).ToList();
                return tile.Children.Count > 0 ? tile : null;
            }

            string link = (string)element.Attribute("DesktopApplicationLinkPath");
            string appId = (string)element.Attribute("AppUserModelID") ?? (string)element.Attribute("DesktopApplicationID");

            if (!string.IsNullOrEmpty(link))
            {
                tile.Path = FindLink(Environment.ExpandEnvironmentVariables(link));
            }
            else if (!string.IsNullOrEmpty(appId))
            {
                tile.Path = StartMenuProgram.StoreAppPrefix + appId;

                if (!appId.Contains('!'))
                {
                    // A desktop program without a shortcut. Only Windows knows its name.
                    tile.Name = GetAppName(appId);

                    if (tile.Name == null)
                    {
                        return null;
                    }
                }
            }

            // Tiles that programs make themselves, such as for a page in Settings, have their own name
            string displayName = (string)element.Attribute("DisplayName");

            if (!string.IsNullOrEmpty(displayName))
            {
                tile.Name = displayName;
            }

            return tile.Path == null ? null : tile;
        }

        /// <summary>
        /// Finds the shortcut in the list of programs, which has only one of those that are both in the folder of the user and the one for all users.
        /// </summary>
        private static string FindLink(string path)
        {
            if (StartMenuPrograms.Find(path) != null)
            {
                return path;
            }

            return StartMenuPrograms.FindByFileName(Path.GetFileName(path))?.Path ?? (File.Exists(path) ? path : null);
        }

        private static string GetAppName(string appId)
        {
            using ShellItem item = new ShellItem("shell:AppsFolder\\" + appId);
            return string.IsNullOrEmpty(item.DisplayName) ? null : item.DisplayName;
        }

        private static int GetNumber(XElement element, string name, int defaultValue)
        {
            return int.TryParse((string)element?.Attribute(name), out int number) ? number : defaultValue;
        }
    }
}
