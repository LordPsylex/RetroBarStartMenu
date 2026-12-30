using ManagedShell.WindowsTasks;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace RetroBar.Utilities
{
    /// <summary>
    /// The groups of a taskbar. It changes as little as possible with each update, because every new item is a new button.
    /// </summary>
    public sealed class TaskGroupList : ObservableCollection<TaskGroup>
    {
        /// <param name="windows">The windows to show, in the order of their buttons.</param>
        /// <param name="isGrouping">Whether windows of the same program share a button. Otherwise each has its own.</param>
        public void Update(IEnumerable<ApplicationWindow> windows, bool isGrouping)
        {
            List<object> keys = new List<object>();
            Dictionary<object, List<ApplicationWindow>> windowsByKey = new Dictionary<object, List<ApplicationWindow>>();

            foreach (ApplicationWindow window in windows)
            {
                object key = (isGrouping ? TaskGroup.GetProgramId(window) : null) ?? (object)window;

                if (!windowsByKey.TryGetValue(key, out List<ApplicationWindow> group))
                {
                    windowsByKey[key] = group = new List<ApplicationWindow>();
                    keys.Add(key);
                }

                group.Add(window);
            }

            for (int i = Count - 1; i >= 0; i--)
            {
                if (!windowsByKey.ContainsKey(this[i].Key))
                {
                    RemoveAt(i);
                }
            }

            for (int i = 0; i < keys.Count; i++)
            {
                TaskGroup existing = this.FirstOrDefault(group => Equals(group.Key, keys[i]));

                if (existing == null)
                {
                    Insert(i, new TaskGroup(keys[i], windowsByKey[keys[i]]));
                    continue;
                }

                int index = IndexOf(existing);

                if (index != i)
                {
                    Move(index, i);
                }

                existing.SetWindows(windowsByKey[keys[i]]);
            }
        }
    }
}
