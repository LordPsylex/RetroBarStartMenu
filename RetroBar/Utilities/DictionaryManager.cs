using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;

namespace RetroBar.Utilities
{
    public class DictionaryManager : IDisposable
    {
        private const string DICT_DEFAULT = "System";
        private const string DICT_EXT = "xaml";

        private const string LANG_DEFAULT = DICT_DEFAULT;
        private const string LANG_FALLBACK = "English";
        private const string LANG_FOLDER = "Languages";
        private const string LANG_EXT = DICT_EXT;

        public const string THEME_DEFAULT = DICT_DEFAULT;
        private const string THEME_FOLDER = "Themes";
        private const string THEME_EXT = DICT_EXT;
        private const string RESOURCE_FOLDER = "Resources";

        // The dictionaries in use for each folder, so that they can be taken out again
        private readonly Dictionary<string, List<ResourceDictionary>> _loadedDictionaries = new Dictionary<string, List<ResourceDictionary>>();
        private bool _isRefreshQueued;

        // The last theme from LoadSeparateTheme, with its name and the time of its file. It stays only while something uses it.
        private static readonly WeakReference<ResourceDictionary> _separateTheme = new WeakReference<ResourceDictionary>(null);
        private static (string, DateTime) _separateThemeVersion;

        public DictionaryManager()
        {
            Settings.Instance.PropertyChanged += Settings_PropertyChanged;
        }

        public void SetThemeFromSettings()
        {
            ResetToDefault(THEME_FOLDER, THEME_DEFAULT, THEME_EXT);

            if (Settings.Instance.Theme.StartsWith(THEME_DEFAULT))
            {
                SetSystemThemeParams();
            }
            else
            {
                ClearSystemThemeParams();
            }

            if (Settings.Instance.Theme != THEME_DEFAULT)
            {
                SetTheme(Settings.Instance.Theme);
            }

            ThemedControls.Update();
            Borders.WindowBorderService.UpdateTheme();
        }

        /// <summary>
        /// Loads the current theme again to pick up new system colors.
        /// Windows announces such a change several times, and to each taskbar, so this waits to do it only once.
        /// </summary>
        public void QueueThemeRefresh()
        {
            if (_isRefreshQueued)
            {
                return;
            }

            _isRefreshQueued = true;
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                _isRefreshQueued = false;
                _separateThemeVersion = default;
                SetThemeFromSettings();
            }));
        }

        private void SetSystemThemeParams()
        {
            Application.Current.Resources["GlobalFontFamily"] = SystemFonts.CaptionFontFamily;
        }

        private void ClearSystemThemeParams()
        {
            Application.Current.Resources.Remove("GlobalFontFamily");
        }

        private void SetTheme(string theme)
        {
            SetDictionary(theme, THEME_FOLDER, THEME_EXT);
        }

        private static Collection<ResourceDictionary> GetMergedDictionaries()
        {
            return Application.Current.Resources.MergedDictionaries;
        }

        /// <summary>
        /// Leaves only the default dictionary of a folder, which the others add to.
        /// </summary>
        private void ResetToDefault(string dictFolder, string dictDefault, string dictExtension)
        {
            Collection<ResourceDictionary> merged = GetMergedDictionaries();
            string defaultPath = $"{dictFolder}/{dictDefault}.{dictExtension}";

            if (!_loadedDictionaries.TryGetValue(dictFolder, out List<ResourceDictionary> previous))
            {
                ResourceDictionary initial = merged.FirstOrDefault(rd => rd.Source?.ToString().EndsWith(defaultPath, StringComparison.OrdinalIgnoreCase) == true);

                if (initial != null)
                {
                    // We're starting, and App.xaml has just loaded it
                    _loadedDictionaries[dictFolder] = new List<ResourceDictionary> { initial };
                    return;
                }

                previous = new List<ResourceDictionary>();
            }

            // Add the new one before removing the others, so that no resource is ever missing
            _loadedDictionaries[dictFolder] = new List<ResourceDictionary>();

            if (!AddDictionary(dictFolder, new Uri(defaultPath, UriKind.Relative)))
            {
                _loadedDictionaries[dictFolder] = previous;
                return;
            }

            foreach (ResourceDictionary rd in previous)
            {
                merged.Remove(rd);
            }
        }

        private bool AddDictionary(string dictFolder, Uri source)
        {
            try
            {
                ResourceDictionary dictionary = new ResourceDictionary { Source = source };
                GetMergedDictionaries().Add(dictionary);
                _loadedDictionaries[dictFolder].Add(dictionary);
                return true;
            }
            catch (Exception e)
            {
                ManagedShell.Common.Logging.ShellLogger.Error($"Error loading dictionaries: {e.Message} {e.InnerException?.Message}");
                return false;
            }
        }

        public void SetLanguageFromSettings()
        {
            ResetToDefault(LANG_FOLDER, LANG_FALLBACK, LANG_EXT);

            if (Settings.Instance.Language == LANG_DEFAULT)
            {
                var currentUICulture = System.Globalization.CultureInfo.CurrentUICulture;
                string systemLanguageParent = currentUICulture.Parent.NativeName;
                string systemLanguage = currentUICulture.NativeName;
                ManagedShell.Common.Logging.ShellLogger.Info
                    ($"Loading system language (if available): {systemLanguageParent}, {systemLanguage}");
                SetLanguage(systemLanguageParent);
                SetLanguage(systemLanguage);
            }
            else
            {
                SetLanguage(Settings.Instance.Language);
            }
        }

        private void SetLanguage(string language)
        {
            if (language != LANG_FALLBACK)
            {
                SetDictionary(language, LANG_FOLDER, LANG_EXT);
            }
        }

        private void SetDictionary(string dictionary, string dictFolder, string dictExtension)
        {
            string dictFilePath = FindDictionary(dictionary, dictFolder, dictExtension);

            if (dictFilePath != null)
            {
                AddDictionary(dictFolder, new Uri(dictFilePath, UriKind.Absolute));
            }
        }

        /// <summary>
        /// Loads a theme to use for something other than the taskbar, such as the Start menu, or null if that is not possible.
        /// It has everything that such a part needs, so that nothing of the theme of the taskbar shows through.
        /// </summary>
        internal static ResourceDictionary LoadSeparateTheme(string theme)
        {
            try
            {
                string path = theme == THEME_DEFAULT ? null : FindDictionary(theme, THEME_FOLDER, THEME_EXT);

                if (theme != THEME_DEFAULT && path == null)
                {
                    return null;
                }

                // The Start menu, the title bars and the preview of them often use the same theme. Large themes take a while to load.
                (string, DateTime) version = (theme, path == null ? default : File.GetLastWriteTimeUtc(path));

                if (version == _separateThemeVersion && _separateTheme.TryGetTarget(out ResourceDictionary loaded))
                {
                    return loaded;
                }

                List<Uri> sources = new List<Uri>
                {
                    new Uri("StartMenu/StartMenuResources.xaml", UriKind.Relative),
                    new Uri($"{THEME_FOLDER}/{THEME_DEFAULT}.{THEME_EXT}", UriKind.Relative)
                };

                if (path != null)
                {
                    sources.Add(new Uri(path, UriKind.Absolute));
                }

                ResourceDictionary dictionary = new ResourceDictionary();

                foreach (Uri source in sources)
                {
                    dictionary.MergedDictionaries.Add(new ResourceDictionary { Source = source });
                }

                if (theme.StartsWith(THEME_DEFAULT))
                {
                    dictionary["GlobalFontFamily"] = SystemFonts.CaptionFontFamily;
                }

                ThemedControls.AddMissingColors(dictionary);
                ThemedControls.AddMenuStyle(dictionary);

                // Themes that look like the version of Windows in use can change along with it
                if (!theme.StartsWith(THEME_DEFAULT))
                {
                    _separateTheme.SetTarget(dictionary);
                    _separateThemeVersion = version;
                }

                return dictionary;
            }
            catch (Exception e)
            {
                ManagedShell.Common.Logging.ShellLogger.Error($"Error loading separate theme {theme}: {e.Message} {e.InnerException?.Message}");
                return null;
            }
        }

        private static string FindDictionary(string dictionary, string dictFolder, string dictExtension)
        {
            // Not Path.ChangeExtension, because that breaks names with a dot in them
            string fileName = $"{dictionary}.{dictExtension}";
            string[] candidates =
            {
                // Built-in dictionary
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dictFolder, fileName),
                // Installed dictionary in AppData directory
                dictFolder.InLocalAppData(fileName),
                // Custom dictionary in app directory
                Path.Combine(Path.GetDirectoryName(ExePath.GetExecutablePath()), dictFolder, fileName)
            };

            string dictFilePath = candidates.FirstOrDefault(File.Exists);

            if (dictFilePath != null && dictFolder == THEME_FOLDER && dictFilePath != candidates[0])
            {
                AddMissingResources(dictFilePath);
            }

            return dictFilePath;
        }

        /// <summary>
        /// Many custom themes are based on a built-in one, and use its pictures from the Resources folder next to the Themes folder.
        /// Only the built-in themes have those there, and a single missing picture keeps a theme from loading.
        /// </summary>
        private static void AddMissingResources(string themePath)
        {
            try
            {
                string targetFolder = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(themePath)), RESOURCE_FOLDER);
                string[] sourceFolders =
                {
                    Path.Combine(Path.GetDirectoryName(ExePath.GetExecutablePath()), RESOURCE_FOLDER),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, RESOURCE_FOLDER)
                };

                foreach (Match match in Regex.Matches(File.ReadAllText(themePath), @"\.\.[/\\]Resources[/\\]([^""'<>|:*?/\\]+\.\w+)", RegexOptions.IgnoreCase))
                {
                    string target = Path.Combine(targetFolder, match.Groups[1].Value);

                    if (File.Exists(target))
                    {
                        continue;
                    }

                    string source = sourceFolders.Select(folder => Path.Combine(folder, match.Groups[1].Value)).FirstOrDefault(File.Exists);

                    if (source != null)
                    {
                        Directory.CreateDirectory(targetFolder);
                        File.Copy(source, target);
                    }
                }
            }
            catch (Exception e)
            {
                ManagedShell.Common.Logging.ShellLogger.Warning($"Unable to add missing pictures for {themePath}: {e.Message}");
            }
        }

        public string GetThemeInstallDir()
        {
            return THEME_FOLDER.InLocalAppData();
        }

        public List<string> GetThemes()
        {
            return GetDictionaries(THEME_DEFAULT, THEME_FOLDER, THEME_EXT);
        }

        public List<string> GetLanguages()
        {
            List<string> languages = new List<string> { LANG_DEFAULT };
            languages.AddRange(GetDictionaries(LANG_FALLBACK, LANG_FOLDER, LANG_EXT));
            return languages;
        }

        private List<string> GetDictionaries(string dictDefault, string dictFolder, string dictExtension)
        {
            List<string> dictionaries = new List<string> { dictDefault };

            // Built-in dictionaries
            dictionaries.AddFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dictFolder), dictExtension);

            // Installed AppData dictionaries
            dictionaries.AddFrom(dictFolder.InLocalAppData(), dictExtension);

            // Same-folder dictionaries
            // Because RetroBar is published as a single-file app, it gets extracted to a temp directory, so custom dictionaries won't be there.
            // Get the executable path to find the custom dictionaries directory when not a debug build.
            dictionaries.AddFrom(Path.Combine(Path.GetDirectoryName(ExePath.GetExecutablePath()), dictFolder), dictExtension, true);

            return dictionaries;
        }

        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.Language))
            {
                SetLanguageFromSettings();
            }
            else if (e.PropertyName == nameof(Settings.Theme))
            {
                SetThemeFromSettings();
            }
        }

        public void Dispose()
        {
            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
        }
    }
}