using ManagedShell.WindowsTasks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RetroBar.Utilities
{
    /// <summary>
    /// The windows that share a task button. This can also be a single one.
    /// </summary>
    public sealed class TaskGroup
    {
        public TaskGroup(object key, List<ApplicationWindow> windows)
        {
            Key = key;
            Windows = windows;
        }

        /// <summary>
        /// What the windows have in common. It is the window itself if it is not in a group.
        /// </summary>
        public object Key { get; }

        public IReadOnlyList<ApplicationWindow> Windows { get; private set; }

        public event EventHandler WindowsChanged;

        public void SetWindows(List<ApplicationWindow> windows)
        {
            if (!Windows.SequenceEqual(windows))
            {
                Windows = windows;
                WindowsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Gets something that is the same for all windows of a program, or null if that is not known.
        /// </summary>
        public static string GetProgramId(ApplicationWindow window)
        {
            // Some programs have several apps, such as the web apps of a browser. Windows also uses this to tell them apart.
            string id = window.AppUserModelID;
            string program = string.IsNullOrEmpty(id) ? window.WinFileName : id;
            return string.IsNullOrEmpty(program) ? null : program.ToLowerInvariant();
        }

        /// <summary>
        /// Gets the name to show for all windows of the program that a window belongs to.
        /// </summary>
        public static string GetProgramName(ApplicationWindow window)
        {
            // Store apps all run in the same program, which is not what they are called
            string name = window.IsUWP ? window.Title : window.WinFileDescription;

            if (string.IsNullOrWhiteSpace(name))
            {
                name = Path.GetFileNameWithoutExtension(window.WinFileName);
            }

            return string.IsNullOrWhiteSpace(name) ? window.Title : name;
        }
    }
}
