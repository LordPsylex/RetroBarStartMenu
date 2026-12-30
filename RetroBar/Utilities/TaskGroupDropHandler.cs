using GongSolutions.Wpf.DragDrop;
using ManagedShell.WindowsTasks;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace RetroBar.Utilities
{
    /// <summary>
    /// Moves task buttons that can stand for several windows. The windows themselves have to move, because the groups follow from them.
    /// </summary>
    internal sealed class TaskGroupDropHandler : IDropTarget
    {
        private readonly TaskGroupList _groups;
        private readonly Func<ObservableCollection<ApplicationWindow>> _getWindows;

        public TaskGroupDropHandler(TaskGroupList groups, Func<ObservableCollection<ApplicationWindow>> getWindows)
        {
            _groups = groups;
            _getWindows = getWindows;
        }

        void IDropTarget.DragOver(IDropInfo dropInfo)
        {
            if (dropInfo.Data is TaskGroup group && _groups.Contains(group))
            {
                dropInfo.DropTargetAdorner = DropTargetAdorners.Insert;
                dropInfo.Effects = DragDropEffects.Move;
            }
        }

        void IDropTarget.Drop(IDropInfo dropInfo)
        {
            if (dropInfo.Data is not TaskGroup dropped || _getWindows() is not ObservableCollection<ApplicationWindow> windows)
            {
                return;
            }

            List<TaskGroup> groups = _groups.ToList();
            int oldIndex = groups.IndexOf(dropped);

            if (oldIndex < 0)
            {
                return;
            }

            int newIndex = Math.Clamp(dropInfo.InsertIndex, 0, groups.Count);
            groups.RemoveAt(oldIndex);
            groups.Insert(newIndex > oldIndex ? newIndex - 1 : newIndex, dropped);

            // The groups update along with this. Windows that do not show here end up last.
            int position = 0;

            foreach (ApplicationWindow window in groups.SelectMany(group => group.Windows).ToList())
            {
                int index = windows.IndexOf(window);

                if (index < 0)
                {
                    continue;
                }

                if (index != position)
                {
                    windows.Move(index, position);
                }

                position++;
            }
        }
    }
}
