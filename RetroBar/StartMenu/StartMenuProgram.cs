using System;
using System.Collections.Generic;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// A program, or a folder of programs, that can be shown in the Start menu.
    /// </summary>
    internal class StartMenuProgram
    {
        /// <summary>
        /// Prefix understood by ShellHelper.StartProcess for launching Store apps.
        /// </summary>
        public const string StoreAppPrefix = "appx:";

        public string Name { get; init; }

        /// <summary>
        /// The file to open, or the app user model ID prefixed with "appx:". For folders, the folder path.
        /// </summary>
        public string Path { get; init; }

        /// <summary>
        /// The folder contents, or null if this is not a folder.
        /// </summary>
        public List<StartMenuProgram> Children { get; init; }

        /// <summary>
        /// When the shortcut was made, or when the Store app was first installed for this user.
        /// </summary>
        public DateTime Installed { get; init; }

        public bool IsFolder => Children != null;

        public bool IsStoreApp => Path.StartsWith(StoreAppPrefix);

        public string IconPath => IsStoreApp ? "shell:AppsFolder\\" + Path.Substring(StoreAppPrefix.Length) : Path;
    }
}
