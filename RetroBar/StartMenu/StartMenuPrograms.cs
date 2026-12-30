using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using ManagedShell.ShellFolders;
using RetroBar.Utilities;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Keeps the list of installed programs, so that the menu can open without waiting for the disk.
    /// </summary>
    internal static class StartMenuPrograms
    {
        private const string UserAssistKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist";
        private const string UserAssistShortcuts = "{F4E57C4B-2036-45F0-A9AB-443BCFE33D9F}";
        private const string UserAssistApps = "{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}";
        private const string UserProgramsGuid = "{A77F5D77-2E2B-44C3-A6A2-ABA601054A51}";
        private const string CommonProgramsGuid = "{0139D44E-6AFE-49F2-8690-3DAFCAE6FFB8}";
        private const int MaxFolderDepth = 8;

        private static Task _refreshTask;
        private static Dictionary<string, StartMenuProgram> _programsByPath = new(StringComparer.OrdinalIgnoreCase);

        // These are only for the refresh thread, of which there is one at a time
        private static readonly Dictionary<(string, bool), (DateTime Written, string Name)> _names = new();
        private static DateTime _storeAppsLoaded;
        private static DateTime _packagesWritten;

        /// <summary>
        /// The merged contents of the user and all-users Programs folders. Replaced as a whole when refreshed.
        /// </summary>
        public static List<StartMenuProgram> Programs { get; private set; } = [];

        /// <summary>
        /// Installed Store apps. Many built-in Windows apps are only available here.
        /// </summary>
        public static List<StartMenuProgram> StoreApps { get; private set; } = [];

        public static bool IsLoaded { get; private set; }

        /// <summary>
        /// Reloads the lists on a background thread. Call from the UI thread only.
        /// </summary>
        public static Task RefreshAsync()
        {
            if (_refreshTask != null && !_refreshTask.IsCompleted)
            {
                return _refreshTask;
            }

            TaskCompletionSource<bool> completion = new TaskCompletionSource<bool>();
            _refreshTask = completion.Task;

            // The shell APIs used here need a single-threaded apartment, so the thread pool is not suitable.
            Thread thread = new Thread(() =>
            {
                try
                {
                    Programs = LoadPrograms();
                    StoreApps = GetStoreApps();

                    Dictionary<string, StartMenuProgram> programsByPath = new(StringComparer.OrdinalIgnoreCase);
                    foreach (StartMenuProgram program in All())
                    {
                        programsByPath.TryAdd(program.Path, program);
                    }
                    _programsByPath = programsByPath;

                    IsLoaded = true;
                }
                catch (Exception e)
                {
                    ShellLogger.Error($"StartMenuPrograms: Unable to load programs: {e.Message}");
                }

                completion.TrySetResult(true);
            })
            {
                IsBackground = true,
                Name = "Start menu programs"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            return _refreshTask;
        }

        public static StartMenuProgram Find(string path)
        {
            return path == null ? null : _programsByPath.GetValueOrDefault(path);
        }

        public static StartMenuProgram FindByFileName(string fileName)
        {
            return All().FirstOrDefault(program => !program.IsStoreApp && string.Equals(Path.GetFileName(program.Path), fileName, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Finds programs by name. Names that start with the text come first, then names with a word that starts with it.
        /// </summary>
        public static List<StartMenuProgram> Search(string text, int count)
        {
            return All()
                .Where(program => program.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                .GroupBy(program => program.Path, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(program => program.Name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase) ? 0 :
                    program.Name.Contains(" " + text, StringComparison.CurrentCultureIgnoreCase) ? 1 : 2)
                .ThenBy(IsUninstaller)
                .ThenBy(program => program.Name, StringComparer.CurrentCultureIgnoreCase)
                .Take(count)
                .ToList();
        }

        /// <summary>
        /// Gets the programs used most, based on the usage counts Windows keeps plus launches made from this menu.
        /// </summary>
        public static List<StartMenuProgram> GetFrequent(int count, List<string> excludedNames)
        {
            if (count <= 0)
            {
                return [];
            }

            Dictionary<string, double> scores = GetUsageScores();

            List<StartMenuProgram> candidates = All()
                .Where(program => !StartMenuStore.IsPinned(program.Path) && !StartMenuStore.IsHidden(program.Path) && !IsUninstaller(program) && !excludedNames.Any(name => IsSameProgram(name, program.Name)))
                .GroupBy(program => program.Path, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();

            List<StartMenuProgram> frequent = candidates
                .Where(program => scores.ContainsKey(program.Path))
                .OrderByDescending(program => scores[program.Path])
                .GroupBy(program => program.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(group => group.First())
                .Take(count)
                .ToList();

            if (frequent.Count == 0)
            {
                // Windows may be set to not track usage. Show something useful rather than an empty menu.
                frequent = candidates.Where(program => !program.IsStoreApp).Take(count).ToList();
            }

            return frequent;
        }

        /// <summary>
        /// Puts programs and folders in the given order, and the contents of the folders too.
        /// A folder counts as much as the most used, or the newest, program in it.
        /// </summary>
        public static List<StartMenuProgram> Organize(List<StartMenuProgram> programs, StartMenuProgramOrder order)
        {
            if (order == StartMenuProgramOrder.Folder)
            {
                // This is how they are loaded
                return programs;
            }

            Dictionary<string, double> scores = order == StartMenuProgramOrder.MostUsed ? GetUsageScores() : null;
            return Organize(programs, order, scores);
        }

        private static List<StartMenuProgram> Organize(List<StartMenuProgram> programs, StartMenuProgramOrder order, Dictionary<string, double> scores)
        {
            IEnumerable<StartMenuProgram> organized = programs
                .Select(program => program.IsFolder
                    ? new StartMenuProgram { Name = program.Name, Path = program.Path, Children = Organize(program.Children, order, scores) }
                    : program)
                .OrderBy(program => program.Name, StringComparer.CurrentCultureIgnoreCase);

            // Sorting keeps the order by name for programs that are otherwise equal
            if (order == StartMenuProgramOrder.MostUsed)
            {
                organized = organized.OrderByDescending(program => GetPrograms(program).Select(child => scores.GetValueOrDefault(child.Path)).DefaultIfEmpty().Max());
            }
            else if (order == StartMenuProgramOrder.DateInstalled)
            {
                // By day, since an installer can take a while to make all of its shortcuts
                organized = organized.OrderByDescending(program => GetPrograms(program).Select(child => child.Installed.ToLocalTime().Date).DefaultIfEmpty().Max());
            }

            return organized.ToList();
        }

        /// <summary>
        /// Gets everything in one list by name, like Windows 10. Folders with a single program are replaced by that program.
        /// </summary>
        public static List<StartMenuProgram> GetByName()
        {
            return Programs
                .Select(program =>
                {
                    List<StartMenuProgram> children = program.IsFolder ? Flatten(program.Children).Where(child => !IsUninstaller(child)).Take(2).ToList() : [];
                    return children.Count == 1 ? children[0] : program;
                })
                .Concat(StoreApps)
                .GroupBy(program => program.Path, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(program => program.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Gets the newest programs of the past week.
        /// </summary>
        public static List<StartMenuProgram> GetRecentlyAdded(int count)
        {
            DateTime lastWeek = DateTime.UtcNow.AddDays(-7);

            return All()
                .Where(program => program.Installed.ToUniversalTime() > lastWeek && !IsUninstaller(program) && !StartMenuStore.IsHidden(program.Path))
                .GroupBy(program => program.Path, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderByDescending(program => program.Installed)
                .Take(count)
                .ToList();
        }

        internal static IEnumerable<StartMenuProgram> GetPrograms(StartMenuProgram program)
        {
            return program.IsFolder ? Flatten(program.Children) : new[] { program };
        }

        private static IEnumerable<StartMenuProgram> All()
        {
            return Flatten(Programs).Concat(StoreApps);
        }

        private static IEnumerable<StartMenuProgram> Flatten(List<StartMenuProgram> programs)
        {
            foreach (StartMenuProgram program in programs)
            {
                if (!program.IsFolder)
                {
                    yield return program;
                    continue;
                }

                foreach (StartMenuProgram child in Flatten(program.Children))
                {
                    yield return child;
                }
            }
        }

        private static bool IsSameProgram(string name1, string name2)
        {
            // The names can differ slightly, such as "Firefox" and "Firefox Nightly"
            return name1.StartsWith(name2, StringComparison.CurrentCultureIgnoreCase) || name2.StartsWith(name1, StringComparison.CurrentCultureIgnoreCase);
        }

        private static bool IsUninstaller(StartMenuProgram program)
        {
            return program.Name.Contains("uninstall", StringComparison.OrdinalIgnoreCase);
        }

        #region Programs folders
        private static List<StartMenuProgram> LoadPrograms()
        {
            string[] roots =
            [
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
            ];

            return LoadFolders(roots.Where(Directory.Exists).ToList(), 0);
        }

        /// <summary>
        /// Lists the given folders as if they were one, which is how the user and all-users Start menus are combined.
        /// </summary>
        private static List<StartMenuProgram> LoadFolders(List<string> paths, int depth)
        {
            Dictionary<string, List<string>> folders = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, StartMenuProgram> files = new Dictionary<string, StartMenuProgram>(StringComparer.OrdinalIgnoreCase);

            foreach (string path in paths)
            {
                try
                {
                    foreach (FileSystemInfo info in new DirectoryInfo(path).EnumerateFileSystemInfos())
                    {
                        if ((info.Attributes & FileAttributes.Hidden) != 0)
                        {
                            continue;
                        }

                        if ((info.Attributes & FileAttributes.Directory) != 0)
                        {
                            if (!folders.TryGetValue(info.Name, out List<string> matches))
                            {
                                matches = [];
                                folders[info.Name] = matches;
                            }
                            matches.Add(info.FullName);
                        }
                        else if (!files.ContainsKey(info.Name))
                        {
                            files[info.Name] = new StartMenuProgram { Name = GetCachedName(info.FullName, false, info.LastWriteTimeUtc), Path = info.FullName, Installed = info.CreationTimeUtc };
                        }
                    }
                }
                catch (Exception e)
                {
                    ShellLogger.Warning($"StartMenuPrograms: Unable to list {path}: {e.Message}");
                }
            }

            List<StartMenuProgram> result = [];

            if (depth < MaxFolderDepth)
            {
                foreach (List<string> matches in folders.Values)
                {
                    List<StartMenuProgram> children = LoadFolders(matches, depth + 1);

                    if (children.Count > 0)
                    {
                        result.Add(new StartMenuProgram { Name = GetCachedName(matches[0], true, Directory.GetLastWriteTimeUtc(matches[0])), Path = matches[0], Children = children });
                    }
                }
            }

            return result.OrderBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase)
                .Concat(files.Values.OrderBy(file => file.Name, StringComparer.CurrentCultureIgnoreCase))
                .ToList();
        }

        /// <summary>
        /// Asking the shell for a name is the slow part of listing the programs, so only do that for what is new or changed.
        /// </summary>
        private static string GetCachedName(string path, bool isFolder, DateTime written)
        {
            if (_names.TryGetValue((path, isFolder), out (DateTime Written, string Name) known) && known.Written == written)
            {
                return known.Name;
            }

            string name = GetDisplayName(path, isFolder);
            _names[(path, isFolder)] = (written, name);
            return name;
        }

        internal static string GetDisplayName(string path, bool isFolder)
        {
            // The shell provides the translated name when there is one.
            string name = ShellHelper.GetDisplayName(path);

            if (string.IsNullOrEmpty(name))
            {
                return isFolder ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
            }

            foreach (string extension in new[] { ".lnk", ".url" })
            {
                if (!isFolder && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                {
                    return name.Substring(0, name.Length - extension.Length);
                }
            }

            return name;
        }
        #endregion

        #region Store apps
        /// <summary>
        /// Listing the Store apps takes a while, so for a few minutes this only does it again if one was installed or removed.
        /// </summary>
        private static List<StartMenuProgram> GetStoreApps()
        {
            DateTime now = DateTime.UtcNow;
            // Windows has a folder in here for each app. If there is no such folder, this is a date long ago.
            DateTime written = Directory.GetLastWriteTimeUtc(PackagesFolder);
            // An app gets its folder a bit before it appears in the list
            bool wasSettled = _storeAppsLoaded - written > TimeSpan.FromMinutes(2);

            if (StoreApps.Count > 0 && wasSettled && written == _packagesWritten && now - _storeAppsLoaded < TimeSpan.FromMinutes(5))
            {
                return StoreApps;
            }

            List<StartMenuProgram> apps = LoadStoreApps();
            _storeAppsLoaded = now;
            _packagesWritten = written;
            return apps;
        }

        private static string PackagesFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");

        private static List<StartMenuProgram> LoadStoreApps()
        {
            List<StartMenuProgram> apps = [];

            if (!EnvironmentHelper.IsWindows8OrBetter)
            {
                return apps;
            }

            ShellFolder appsFolder = new ShellFolder("shell:AppsFolder", IntPtr.Zero, false, false);

            try
            {
                foreach (ShellFile file in appsFolder.Files)
                {
                    string appId = file.FileName;

                    // This folder also lists desktop programs, which are already in the Programs folders.
                    // Store apps are the ones with an ID in the format of "PackageFamily!App".
                    if (string.IsNullOrEmpty(appId) || !appId.Contains('!') || string.IsNullOrEmpty(file.DisplayName))
                    {
                        continue;
                    }

                    apps.Add(new StartMenuProgram { Name = file.DisplayName, Path = StartMenuProgram.StoreAppPrefix + appId, Installed = GetStoreAppInstalled(appId) });
                }
            }
            finally
            {
                appsFolder.Dispose();
            }

            return apps.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>
        /// Windows makes a data folder for each Store app when it is installed, and keeps it when the app is updated.
        /// </summary>
        private static DateTime GetStoreAppInstalled(string appId)
        {
            try
            {
                string folder = Path.Combine(PackagesFolder, appId.Substring(0, appId.IndexOf('!')));
                return Directory.Exists(folder) ? Directory.GetCreationTimeUtc(folder) : default;
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuPrograms: Unable to get the install date of {appId}: {e.Message}");
                return default;
            }
        }
        #endregion

        #region Usage
        private static Dictionary<string, double> GetUsageScores()
        {
            Dictionary<string, double> scores = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            AddWindowsUsage(scores, UserAssistShortcuts);
            AddWindowsUsage(scores, UserAssistApps);

            foreach (KeyValuePair<string, int> launch in StartMenuStore.Launches)
            {
                scores[launch.Key] = scores.GetValueOrDefault(launch.Key) + launch.Value;
            }

            return scores;
        }

        /// <summary>
        /// Reads the per-user launch counts that Explorer keeps for its own Start menu.
        /// Value names are ROT13 encoded. The run count is at offset 4, and the time of the last run is at offset 60.
        /// </summary>
        private static void AddWindowsUsage(Dictionary<string, double> scores, string category)
        {
            try
            {
                using RegistryKey key = Registry.CurrentUser.OpenSubKey($@"{UserAssistKey}\{category}\Count", false);

                if (key == null)
                {
                    return;
                }

                long recently = DateTime.UtcNow.AddDays(-30).ToFileTimeUtc();

                foreach (string valueName in key.GetValueNames())
                {
                    if (key.GetValue(valueName) is not byte[] data || data.Length < 68)
                    {
                        continue;
                    }

                    int runs = BitConverter.ToInt32(data, 4);
                    string path = UsageNameToPath(Rot13(valueName));

                    if (runs <= 0 || path == null)
                    {
                        continue;
                    }

                    long lastRun = BitConverter.ToInt64(data, 60);
                    bool isRecent = lastRun > recently;

                    scores[path] = scores.GetValueOrDefault(path) + (isRecent ? runs : runs / 4d);
                }
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuPrograms: Unable to read program usage: {e.Message}");
            }
        }

        private static string UsageNameToPath(string name)
        {
            if (name.StartsWith(UserProgramsGuid, StringComparison.OrdinalIgnoreCase))
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.Programs) + name.Substring(UserProgramsGuid.Length);
            }

            if (name.StartsWith(CommonProgramsGuid, StringComparison.OrdinalIgnoreCase))
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) + name.Substring(CommonProgramsGuid.Length);
            }

            if (name.Contains('!') && !name.Contains('\\'))
            {
                return StartMenuProgram.StoreAppPrefix + name;
            }

            return null;
        }

        private static string Rot13(string text)
        {
            return new string(text.Select(c =>
            {
                if (c >= 'a' && c <= 'z') return (char)('a' + (c - 'a' + 13) % 26);
                if (c >= 'A' && c <= 'Z') return (char)('A' + (c - 'A' + 13) % 26);
                return c;
            }).ToArray());
        }
        #endregion
    }
}
