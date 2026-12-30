using ManagedShell.WindowsTasks;
using System;
using System.Collections;
using System.Collections.Generic;

namespace RetroBar.Utilities
{
    /// <summary>
    /// Puts task buttons in the order of the names of their programs. Those of the same program keep the order in which they opened.
    /// </summary>
    internal sealed class TaskProgramSorter : IComparer
    {
        private readonly IList<ApplicationWindow> _windows;

        /// <param name="windows">All windows, in the order in which they opened.</param>
        public TaskProgramSorter(IList<ApplicationWindow> windows)
        {
            _windows = windows;
        }

        public int Compare(object x, object y)
        {
            if (x is not ApplicationWindow first || y is not ApplicationWindow second || first == second)
            {
                return 0;
            }

            // Names can be the same for different programs, which should not get mixed
            int result = string.Compare(GetName(first), GetName(second), StringComparison.CurrentCultureIgnoreCase);
            result = result != 0 ? result : string.CompareOrdinal(TaskGroup.GetProgramId(first), TaskGroup.GetProgramId(second));
            return result != 0 ? result : _windows.IndexOf(first).CompareTo(_windows.IndexOf(second));
        }

        private static string GetName(ApplicationWindow window)
        {
            // Not the title of store apps, because that can change
            return window.IsUWP ? TaskGroup.GetProgramId(window) : TaskGroup.GetProgramName(window);
        }
    }
}
