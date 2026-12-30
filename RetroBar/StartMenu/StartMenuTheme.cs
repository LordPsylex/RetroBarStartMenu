using RetroBar.Utilities;
using System.Windows;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// The theme of the Start menu, for when it is not the same as that of the taskbar.
    /// Everything that belongs to the menu but has a window of its own, such as submenus, needs to have it applied.
    /// Call from the UI thread only.
    /// </summary>
    internal static class StartMenuTheme
    {
        // What a submenu style can change. Themes have these with the name of the style in front.
        private static readonly string[] SubmenuStyleKeys =
        {
            "StartMenuLeftBackground",
            "StartMenuPopupForeground",
            "StartMenuPopupBorder",
            "StartMenuSubTextForeground",
            "StartMenuSeparator",
            "StartMenuHighlight",
            "StartMenuHighlightForeground"
        };

        private static string _name;
        private static bool _isOutdated;

        /// <summary>
        /// The theme, or null to use that of the taskbar.
        /// </summary>
        public static ResourceDictionary Current { get; private set; }

        /// <summary>
        /// Loads the theme from the settings, if it is not loaded yet.
        /// </summary>
        public static void Update()
        {
            string name = Settings.Instance.StartMenuTheme;

            if (string.IsNullOrEmpty(name) || name == Settings.Instance.Theme)
            {
                name = null;
            }

            if (name == _name && !_isOutdated)
            {
                return;
            }

            _name = name;
            _isOutdated = false;
            Current = name == null ? null : DictionaryManager.LoadSeparateTheme(name);
        }

        /// <summary>
        /// Call when colors or fonts of Windows may have changed, which some themes use.
        /// </summary>
        public static void MarkOutdated()
        {
            if (_name?.StartsWith(DictionaryManager.THEME_DEFAULT) == true)
            {
                _isOutdated = true;
            }
        }

        public static void Apply(FrameworkElement element)
        {
            if (Current != null)
            {
                element.Resources.MergedDictionaries.Add(Current);
            }
        }

        /// <summary>
        /// Gives a submenu the style that the user has chosen, if the theme has any.
        /// </summary>
        public static void ApplySubmenuStyle(FrameworkElement submenu)
        {
            if (Settings.Instance.StartMenuSubmenuStyle == StartMenuSubmenuStyle.Black || !GetFlag("StartMenuHasSubmenuStyles"))
            {
                return;
            }

            ResourceDictionary theme = Current ?? Application.Current.Resources;

            foreach (string key in SubmenuStyleKeys)
            {
                if (theme[$"{Settings.Instance.StartMenuSubmenuStyle}{key}"] is object value)
                {
                    submenu.Resources[key] = value;
                }
            }
        }

        /// <summary>
        /// Gets the moving background of the theme, or null if it has none.
        /// </summary>
        public static StartMenuScene GetScene()
        {
            return (Current ?? Application.Current.Resources)["StartMenuScene"] is StartMenuScene { Picture: not null } scene ? scene : null;
        }

        /// <summary>
        /// Gets whether the menu has the Windows 10 layout, which the user can choose if the theme has more than one.
        /// </summary>
        public static bool UsesTenLayout()
        {
            StartMenuLayout layout = GetFlag("StartMenuHasLayouts") ? Settings.Instance.StartMenuLayout : StartMenuLayout.Theme;
            return layout == StartMenuLayout.Theme ? GetFlag("StartMenuTenLayout") : layout == StartMenuLayout.Windows10;
        }

        /// <summary>
        /// Gets whether the theme of the menu turns something on. Themes that don't mention it have it off.
        /// </summary>
        public static bool GetFlag(string key)
        {
            return Current == null ? ThemeResources.GetFlag(key) : Current[key] as bool? ?? false;
        }
    }
}
