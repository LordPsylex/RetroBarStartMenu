using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using ManagedShell.ShellFolders;
using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Finds and starts the uninstaller of a program.
    /// </summary>
    internal static class StartMenuUninstaller
    {
        private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        private const int MinimumScore = 40;

        internal class InstalledProgram
        {
            public string Name { get; init; }
            public string UninstallCommand { get; init; }
        }

        /// <summary>
        /// Finds the installed program that a shortcut belongs to, or null if that is not clear.
        /// Shortcuts have no direct link to their uninstaller, so this compares names and locations.
        /// </summary>
        public static InstalledProgram Find(StartMenuProgram program)
        {
            string target = GetTarget(program.Path);
            InstalledProgram best = null;
            int bestScore = MinimumScore - 1;

            foreach ((RegistryHive hive, RegistryView view) in new[]
            {
                (RegistryHive.CurrentUser, RegistryView.Default),
                (RegistryHive.LocalMachine, RegistryView.Registry64),
                (RegistryHive.LocalMachine, RegistryView.Registry32)
            })
            {
                try
                {
                    using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
                    using RegistryKey uninstall = root.OpenSubKey(UninstallKey, false);

                    foreach (string id in uninstall?.GetSubKeyNames() ?? [])
                    {
                        using RegistryKey key = uninstall.OpenSubKey(id, false);
                        string name = key?.GetValue("DisplayName") as string;
                        string command = key?.GetValue("UninstallString") as string;

                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(command) || key.GetValue("SystemComponent") is 1)
                        {
                            continue;
                        }

                        int score = GetNameScore(program.Name, name) +
                            GetLocationScore(target, key.GetValue("InstallLocation") as string) +
                            GetIconScore(target, key.GetValue("DisplayIcon") as string);

                        if (score > bestScore)
                        {
                            bestScore = score;
                            best = new InstalledProgram { Name = name, UninstallCommand = command };
                        }
                    }
                }
                catch (Exception e)
                {
                    ShellLogger.Warning($"StartMenuUninstaller: Unable to read installed programs: {e.Message}");
                }
            }

            return best;
        }

        public static void Start(InstalledProgram program)
        {
            (string file, string arguments) = SplitCommand(Environment.ExpandEnvironmentVariables(program.UninstallCommand.Trim()));

            if (Path.GetFileNameWithoutExtension(file).Equals("msiexec", StringComparison.OrdinalIgnoreCase))
            {
                // Some programs list the command to change the installation instead of the one to remove it
                arguments = arguments.Replace("/I{", "/X{", StringComparison.OrdinalIgnoreCase);
            }

            ShellHelper.StartProcess(file, arguments);
        }

        /// <summary>
        /// Opens the page for a Store app in Windows Settings, which has its uninstall button.
        /// </summary>
        public static void ShowStoreApp(StartMenuProgram program)
        {
            string packageFamily = program.Path.Substring(StartMenuProgram.StoreAppPrefix.Length).Split('!')[0];
            ShellHelper.StartProcess("ms-settings:appsfeatures-app?" + packageFamily);
        }

        public static void ShowInstalledPrograms()
        {
            ShellHelper.StartProcess("appwiz.cpl");
        }

        private static string GetTarget(string path)
        {
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }

            try
            {
                return ShellLinkHelper.GetLinkTarget(IntPtr.Zero, path) ?? string.Empty;
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuUninstaller: Unable to read {path}: {e.Message}");
                return string.Empty;
            }
        }

        private static int GetNameScore(string shortcutName, string installedName)
        {
            if (installedName.Equals(shortcutName, StringComparison.CurrentCultureIgnoreCase))
            {
                return 100;
            }

            // Many names end with a version, such as "Notepad++ (64-bit x64)"
            return installedName.StartsWith(shortcutName + " ", StringComparison.CurrentCultureIgnoreCase) ? 40 : 0;
        }

        private static int GetLocationScore(string target, string location)
        {
            if (string.IsNullOrWhiteSpace(location) || string.IsNullOrEmpty(target))
            {
                return 0;
            }

            location = location.Trim().Trim('"').TrimEnd('\\');

            // Ignore locations that are shared between programs
            bool isShared = location.Length <= 3 || new[]
            {
                Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.Windows,
                Environment.SpecialFolder.System,
                Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.UserProfile
            }.Any(folder => location.Equals(Environment.GetFolderPath(folder), StringComparison.OrdinalIgnoreCase));

            return !isShared && target.StartsWith(location + "\\", StringComparison.OrdinalIgnoreCase) ? 50 : 0;
        }

        private static int GetIconScore(string target, string icon)
        {
            if (string.IsNullOrWhiteSpace(icon) || string.IsNullOrEmpty(target))
            {
                return 0;
            }

            // The path can be followed by the number of an icon in the file
            int comma = icon.LastIndexOf(',');
            string path = (comma > 0 ? icon.Substring(0, comma) : icon).Trim().Trim('"');
            return path.Equals(target, StringComparison.OrdinalIgnoreCase) ? 60 : 0;
        }

        private static (string, string) SplitCommand(string command)
        {
            if (command.StartsWith('"'))
            {
                int end = command.IndexOf('"', 1);

                if (end > 0)
                {
                    return (command.Substring(1, end - 1), command.Substring(end + 1).Trim());
                }
            }

            // Without quotes, the path can still have spaces in it
            int extension = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);

            if (extension > 0)
            {
                return (command.Substring(0, extension + 4), command.Substring(extension + 4).Trim());
            }

            int space = command.IndexOf(' ');
            return space > 0 ? (command.Substring(0, space), command.Substring(space + 1).Trim()) : (command, string.Empty);
        }
    }
}
