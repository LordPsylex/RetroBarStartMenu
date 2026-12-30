using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RetroBar.Firefox
{
    /// <summary>
    /// Puts themes on Firefox, with a userChrome.css in the "chrome" folder of a profile. Every change makes a backup first.
    /// The separate program "RetroBar Firefox Themes" does the same, and can use the same backups. Keep their format the same.
    /// </summary>
    internal static class FirefoxThemes
    {
        private const string ChromeName = "chrome";
        private const string UserFileName = "user.js";
        private const string ThemesName = "themes";
        private const string CommonFileName = "retrobar.css";
        private const string BackupsName = "RetroBar backups";
        private const string InfoFileName = "backup info.txt";

        // The names of folders during a change
        private const string NewChromeName = "chrome.retrobar-new";
        private const string OldChromeName = "chrome.retrobar-old";

        // Firefox only looks at a userChrome.css with this
        private const string SettingLine = "user_pref(\"toolkit.legacyUserProfileCustomizations.stylesheets\", true);";

        private static readonly Regex SettingPattern = new Regex(@"^[ \t]*user_pref\([ \t]*[""']toolkit\.legacyUserProfileCustomizations\.stylesheets[""'][^\r\n]*", RegexOptions.Multiline);
        private static readonly Regex OursPattern = new Regex(@"^[ \t]*@import[ \t]+[""']retrobar\.css[""']", RegexOptions.Multiline);
        private static readonly Regex ThemePattern = new Regex(@"^[ \t]*@import[ \t]+(?:url\()?[""']themes/([^""'\r\n]+)\.css[""']", RegexOptions.Multiline);

        // One character for each byte, so that text in any encoding stays as it is
        private static readonly Encoding ByteEncoding = Encoding.Latin1;

        private static string SourceFolder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FirefoxThemes");

        #region Themes
        public static List<string> GetThemes()
        {
            string folder = Path.Combine(SourceFolder, ThemesName);

            return Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*.css").Select(file => Path.GetFileNameWithoutExtension(file)).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList()
                : new List<string>();
        }

        /// <summary>
        /// Gets the file with a picture of a theme, or null if there is none.
        /// </summary>
        public static string GetPreview(string theme)
        {
            string file = Path.Combine(SourceFolder, "previews", $"{theme}.png");
            return File.Exists(file) ? file : null;
        }

        /// <summary>
        /// Gets the theme that goes with one of the taskbar, or null if there is none.
        /// </summary>
        public static string FindMatch(IEnumerable<string> themes, string taskbarTheme)
        {
            const string largeSuffix = " Large";
            string name = taskbarTheme.EndsWith(largeSuffix) ? taskbarTheme[..^largeSuffix.Length] : taskbarTheme;
            return themes.FirstOrDefault(theme => theme == name);
        }
        #endregion

        #region Profiles
        /// <summary>
        /// Gets the profiles that have been used, the last used one first.
        /// </summary>
        public static List<FirefoxProfile> GetProfiles()
        {
            List<FirefoxProfile> profiles = new List<FirefoxProfile>();

            foreach (string folder in GetFirefoxFolders())
            {
                foreach ((string sectionName, Dictionary<string, string> section) in ReadIni(Path.Combine(folder, "profiles.ini")))
                {
                    if (!sectionName.StartsWith("Profile") || !section.TryGetValue("path", out string path) || path == "")
                    {
                        continue;
                    }

                    path = path.Replace('/', Path.DirectorySeparatorChar);

                    if (!section.TryGetValue("isrelative", out string isRelative) || isRelative != "0")
                    {
                        path = Path.Combine(folder, path);
                    }

                    string settings = Path.Combine(path, "prefs.js");

                    if (!File.Exists(settings) || profiles.Any(profile => string.Equals(profile.Folder, path, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    profiles.Add(new FirefoxProfile
                    {
                        Name = section.TryGetValue("name", out string name) ? name : Path.GetFileName(path),
                        Folder = path,
                        Version = GetVersion(path),
                        LastUsed = File.GetLastWriteTimeUtc(settings)
                    });
                }
            }

            return profiles.OrderByDescending(profile => profile.LastUsed).ToList();
        }

        private static IEnumerable<string> GetFirefoxFolders()
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mozilla", "Firefox");

            // Firefox from the Microsoft Store
            string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");

            if (Directory.Exists(packages))
            {
                foreach (string package in Directory.GetDirectories(packages, "Mozilla.*"))
                {
                    yield return Path.Combine(package, "LocalCache", "Roaming", "Mozilla", "Firefox");
                }
            }
        }

        private static string GetVersion(string profile)
        {
            foreach ((string _, Dictionary<string, string> section) in ReadIni(Path.Combine(profile, "compatibility.ini")))
            {
                // Such as 164.0a1_20261226091500/20261226091500
                if (section.TryGetValue("lastversion", out string version))
                {
                    return version.Split('_')[0];
                }
            }

            return null;
        }

        /// <summary>
        /// Reads the sections of an ini file. The names of the values are in lower case.
        /// </summary>
        private static List<(string Name, Dictionary<string, string> Values)> ReadIni(string file)
        {
            List<(string Name, Dictionary<string, string> Values)> sections = new List<(string Name, Dictionary<string, string> Values)>();

            if (!File.Exists(file))
            {
                return sections;
            }

            foreach (string line in File.ReadAllLines(file).Select(text => text.Trim()))
            {
                int equals = line.IndexOf('=');

                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    sections.Add((line[1..^1], new Dictionary<string, string>()));
                }
                else if (equals > 0 && sections.Count > 0)
                {
                    sections[^1].Values[line[..equals].Trim().ToLowerInvariant()] = line[(equals + 1)..].Trim();
                }
            }

            return sections;
        }

        public static bool IsRunning(FirefoxProfile profile)
        {
            try
            {
                // Firefox keeps this open for itself
                using FileStream stream = new FileStream(Path.Combine(profile.Folder, "parent.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                return false;
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }
        #endregion

        #region State
        /// <summary>
        /// Gets the theme in a profile, or in a backup of one, or null if there is none.
        /// </summary>
        /// <param name="isOwnFile">There is a userChrome.css from somewhere else.</param>
        public static string GetCurrentTheme(string folder, out bool isOwnFile)
        {
            isOwnFile = false;
            string file = Path.Combine(folder, ChromeName, "userChrome.css");

            if (!File.Exists(file))
            {
                return null;
            }

            string text = File.ReadAllText(file);

            if (!OursPattern.IsMatch(text))
            {
                isOwnFile = !string.IsNullOrWhiteSpace(text);
                return null;
            }

            Match match = ThemePattern.Match(text);
            return match.Success ? match.Groups[1].Value : null;
        }

        /// <summary>
        /// Gets a text that is the same for two folders with the same "chrome" folder and user.js.
        /// </summary>
        private static string GetHash(string folder)
        {
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            string chrome = Path.Combine(folder, ChromeName);
            string userFile = Path.Combine(folder, UserFileName);

            if (Directory.Exists(chrome))
            {
                AddFolder(hash, chrome, ".");
            }

            if (File.Exists(userFile))
            {
                AddLine(hash, $"{UserFileName} {GetFileHash(userFile)}");
            }

            return ToHex(hash.GetHashAndReset());
        }

        private static void AddFolder(IncrementalHash hash, string folder, string relativePath)
        {
            ThrowIfLink(folder);
            AddLine(hash, $"folder {Quote(relativePath)}");

            foreach (string path in Directory.GetFileSystemEntries(folder).OrderBy(entry => Path.GetFileName(entry), StringComparer.Ordinal))
            {
                string name = Path.GetFileName(path);
                string relativeName = relativePath == "." ? name : $"{relativePath}/{name}";

                if (Directory.Exists(path))
                {
                    AddFolder(hash, path, relativeName);
                }
                else
                {
                    ThrowIfLink(path);
                    AddLine(hash, $"file {Quote(relativeName)} {GetFileHash(path)}");
                }
            }
        }

        private static void ThrowIfLink(string path)
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                throw new IOException($"{path} is a link and not a normal file or folder, so there can be no safe backup of it.");
            }
        }

        private static string GetFileHash(string file)
        {
            return ToHex(SHA256.HashData(File.ReadAllBytes(file)));
        }

        private static void AddLine(IncrementalHash hash, string line)
        {
            hash.AppendData(Encoding.UTF8.GetBytes($"{line}\n"));
        }

        private static string Quote(string text)
        {
            string escaped = text.Replace("\\", "\\\\").Replace("\"", "\\\"");
            return "\"" + escaped + "\"";
        }

        private static string ToHex(byte[] bytes)
        {
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
        #endregion

        #region Backups
        /// <summary>
        /// Gets the finished backups of a profile, the newest first.
        /// </summary>
        public static List<FirefoxBackup> GetBackups(FirefoxProfile profile)
        {
            List<FirefoxBackup> backups = new List<FirefoxBackup>();
            string root = Path.Combine(profile.Folder, BackupsName);

            if (!Directory.Exists(root))
            {
                return backups;
            }

            foreach (string folder in Directory.GetDirectories(root))
            {
                Dictionary<string, string> info = ReadIni(Path.Combine(folder, InfoFileName)).FirstOrDefault().Values;

                if (info != null && info.TryGetValue("hash", out string hash) && info.TryGetValue("time", out string timeText) &&
                    DateTimeOffset.TryParse(timeText, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset time))
                {
                    backups.Add(new FirefoxBackup { Folder = folder, Time = time, Description = info.TryGetValue("what", out string description) ? description : "", Hash = hash });
                }
            }

            return backups.OrderByDescending(backup => backup.Time).ToList();
        }

        /// <summary>
        /// Copies the "chrome" folder and user.js, and checks the copy. Files that have a backup already do not get another one.
        /// </summary>
        private static void MakeBackup(FirefoxProfile profile)
        {
            string hash = GetHash(profile.Folder);

            if (GetBackups(profile).Any(backup => backup.Hash == hash && GetHash(backup.Folder) == hash))
            {
                return;
            }

            string chrome = Path.Combine(profile.Folder, ChromeName);
            string userFile = Path.Combine(profile.Folder, UserFileName);
            string description = GetCurrentTheme(profile.Folder, out bool isOwnFile);

            // These are the same in the separate program, so they are not in the language files
            description ??= isOwnFile ? "your own files" : Directory.Exists(chrome) ? "files without a RetroBar theme" : "Firefox without a theme";

            DateTimeOffset now = DateTimeOffset.Now;
            string name = Path.Combine(profile.Folder, BackupsName, now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture));
            string folder = name;

            for (int i = 2; Directory.Exists(folder); i++)
            {
                folder = $"{name} ({i})";
            }

            Directory.CreateDirectory(folder);

            try
            {
                if (Directory.Exists(chrome))
                {
                    CopyFolder(chrome, Path.Combine(folder, ChromeName));
                }

                if (File.Exists(userFile))
                {
                    CopyFile(userFile, Path.Combine(folder, UserFileName));
                }

                if (GetHash(folder) != hash)
                {
                    throw new IOException("The backup is not the same as the files.");
                }

                // This comes last: a folder without it is not a finished backup
                string time = now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
                WriteFile(Path.Combine(folder, InfoFileName), Encoding.UTF8.GetBytes($"[Backup]\r\ntime={time}\r\nwhat={description}\r\nhash={hash}\r\n"));
            }
            catch
            {
                DeleteFolder(folder);
                throw;
            }
        }
        #endregion

        #region Changes
        /// <summary>
        /// Makes a backup, copies a theme into the profile and has Firefox use it. Other files in the "chrome" folder stay.
        /// </summary>
        public static void Apply(FirefoxProfile profile, string theme)
        {
            FinishLastChange(profile);
            MakeBackup(profile);

            string chrome = Path.Combine(profile.Folder, ChromeName);
            string newChrome = Path.Combine(profile.Folder, NewChromeName);
            string userFile = Path.Combine(profile.Folder, UserFileName);
            byte[] userData = AddSetting(File.Exists(userFile) ? File.ReadAllBytes(userFile) : Array.Empty<byte>());

            try
            {
                Directory.CreateDirectory(newChrome);

                if (Directory.Exists(chrome))
                {
                    CopyFolder(chrome, newChrome);
                }

                CopyFolder(Path.Combine(SourceFolder, ThemesName), Path.Combine(newChrome, ThemesName));
                CopyFile(Path.Combine(SourceFolder, CommonFileName), Path.Combine(newChrome, CommonFileName));
                File.WriteAllText(Path.Combine(newChrome, "userChrome.css"),
                    "/* RetroBar look for Firefox.\r\n   To use another theme, change the name in the last line to the name of a file in the \"themes\" folder, save, and restart Firefox. */\r\n\r\n" +
                    $"@import \"{CommonFileName}\";\r\n@import \"{ThemesName}/{theme}.css\";\r\n");

                Change(profile, true, userData);
            }
            finally
            {
                DeleteFolder(newChrome);
            }
        }

        /// <summary>
        /// Puts a backup back. The files that are there now get a backup first.
        /// </summary>
        public static void Restore(FirefoxProfile profile, FirefoxBackup backup)
        {
            FinishLastChange(profile);

            if (GetHash(backup.Folder) != backup.Hash)
            {
                throw new IOException("The files of this backup have been changed or are damaged.");
            }

            MakeBackup(profile);

            string chrome = Path.Combine(backup.Folder, ChromeName);
            string newChrome = Path.Combine(profile.Folder, NewChromeName);
            string userFile = Path.Combine(backup.Folder, UserFileName);
            bool hasChrome = Directory.Exists(chrome);

            try
            {
                if (hasChrome)
                {
                    CopyFolder(chrome, newChrome);
                }

                Change(profile, hasChrome, File.Exists(userFile) ? File.ReadAllBytes(userFile) : null);
            }
            finally
            {
                DeleteFolder(newChrome);
            }
        }

        private static byte[] AddSetting(byte[] userData)
        {
            string text = ByteEncoding.GetString(userData);

            if (SettingPattern.IsMatch(text))
            {
                text = SettingPattern.Replace(text, SettingLine);
            }
            else
            {
                string separator = text == "" || text.EndsWith('\n') ? "" : "\r\n";
                text = $"{text}{separator}{SettingLine}\r\n";
            }

            return ByteEncoding.GetBytes(text);
        }

        /// <summary>
        /// Puts the prepared folder in the place of "chrome" and writes user.js, or takes them away.
        /// When something fails, everything goes back to how it was.
        /// </summary>
        private static void Change(FirefoxProfile profile, bool hasNewChrome, byte[] userData)
        {
            string chrome = Path.Combine(profile.Folder, ChromeName);
            string oldChrome = Path.Combine(profile.Folder, OldChromeName);
            string userFile = Path.Combine(profile.Folder, UserFileName);
            bool hadChrome = Directory.Exists(chrome);
            bool hasMoved = false;

            if (hadChrome)
            {
                Directory.Move(chrome, oldChrome);
            }

            try
            {
                if (hasNewChrome)
                {
                    Directory.Move(Path.Combine(profile.Folder, NewChromeName), chrome);
                    hasMoved = true;
                }

                if (userData != null)
                {
                    WriteFile(userFile, userData);
                }
                else
                {
                    // Does nothing if there is none
                    File.Delete(userFile);
                }
            }
            catch
            {
                if (hasMoved)
                {
                    DeleteFolder(chrome);
                }

                if (hadChrome)
                {
                    Directory.Move(oldChrome, chrome);
                }

                throw;
            }

            try
            {
                DeleteFolder(oldChrome);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The change is done. The next one tries this again.
            }
        }

        /// <summary>
        /// Puts things right after a change that was cut off, such as by a power cut.
        /// </summary>
        private static void FinishLastChange(FirefoxProfile profile)
        {
            string chrome = Path.Combine(profile.Folder, ChromeName);
            string oldChrome = Path.Combine(profile.Folder, OldChromeName);

            if (Directory.Exists(oldChrome) && !Directory.Exists(chrome))
            {
                Directory.Move(oldChrome, chrome);
            }

            DeleteFolder(oldChrome);
            DeleteFolder(Path.Combine(profile.Folder, NewChromeName));
        }
        #endregion

        #region Files
        private static void CopyFolder(string source, string target)
        {
            Directory.CreateDirectory(target);

            foreach (string file in Directory.GetFiles(source))
            {
                CopyFile(file, Path.Combine(target, Path.GetFileName(file)));
            }

            foreach (string folder in Directory.GetDirectories(source))
            {
                CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
            }
        }

        private static void CopyFile(string source, string target)
        {
            // Not File.Copy, because a copy of a read-only file would be in the way later
            File.WriteAllBytes(target, File.ReadAllBytes(source));
        }

        /// <summary>
        /// Writes a file at once, so that there is never half of one.
        /// </summary>
        private static void WriteFile(string file, byte[] data)
        {
            string temporaryFile = $"{file}.retrobar-tmp";

            try
            {
                File.WriteAllBytes(temporaryFile, data);
                File.Move(temporaryFile, file, true);
            }
            catch
            {
                File.Delete(temporaryFile);
                throw;
            }
        }

        private static void DeleteFolder(string folder)
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(folder, true);
        }
        #endregion
    }
}
