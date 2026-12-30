using ManagedShell.WindowsTasks;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace RetroBar.Utilities
{
    /// <summary>
    /// Keeps task buttons in their place.
    /// While a program does not respond, Windows replaces its windows with copies, and puts the real ones back once it responds again.
    /// Those look like windows that close and new ones that open, which would move the buttons to the end.
    /// Everything here runs on the UI thread.
    /// </summary>
    public sealed class TaskOrderKeeper : IDisposable
    {
        [DllImport("user32.dll")]
        private static extern bool IsHungAppWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr HungWindowFromGhostWindow(IntPtr window);

        private readonly ObservableCollection<ApplicationWindow> _windows;

        // The order of the buttons, including the windows that Windows has replaced for now
        private List<IntPtr> _order = new List<IntPtr>();
        private readonly HashSet<IntPtr> _replaced = new HashSet<IntPtr>();
        private bool _isReloading;
        private bool _isRestoring;
        private bool _isRestoreQueued;

        public TaskOrderKeeper(Tasks tasks)
        {
            _windows = tasks.GroupedWindows?.SourceCollection as ObservableCollection<ApplicationWindow>;

            if (_windows != null)
            {
                _order.AddRange(_windows.Select(window => window.Handle));
                _windows.CollectionChanged += Windows_CollectionChanged;
            }
        }

        /// <summary>
        /// Runs something that lists all windows again, which would put them in the order in which they are on top of each other.
        /// </summary>
        public void KeepOrderDuring(Action reload)
        {
            _isReloading = true;

            try
            {
                reload();
            }
            finally
            {
                _isReloading = false;

                if (_windows != null)
                {
                    HashSet<IntPtr> open = _windows.Select(window => window.Handle).ToHashSet();
                    _replaced.Clear();
                    _order = _order.Where(open.Contains).Union(_windows.Select(window => window.Handle)).ToList();
                    Restore();
                }
            }
        }

        private void Windows_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (_isReloading)
            {
                return;
            }

            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    foreach (ApplicationWindow window in e.NewItems)
                    {
                        Add(window.Handle);
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    foreach (ApplicationWindow window in e.OldItems)
                    {
                        Remove(window.Handle);
                    }
                    break;
                case NotifyCollectionChangedAction.Move:
                    // The user moved a button
                    if (!_isRestoring)
                    {
                        _order = _windows.Select(window => window.Handle).Concat(_replaced).ToList();
                    }
                    break;
                case NotifyCollectionChangedAction.Reset:
                    _replaced.Clear();
                    _order = _windows.Select(window => window.Handle).ToList();
                    break;
            }
        }

        private void Add(IntPtr handle)
        {
            if (_order.Contains(handle))
            {
                // The program responds again
                _replaced.Remove(handle);
                QueueRestore();
                return;
            }

            int original = _order.IndexOf(GetOriginal(handle));

            if (original >= 0)
            {
                _order.Insert(original + 1, handle);
                QueueRestore();
            }
            else
            {
                _order.Add(handle);
            }
        }

        private void Remove(IntPtr handle)
        {
            if (IsHungAppWindow(handle))
            {
                _replaced.Add(handle);
            }
            else
            {
                _order.Remove(handle);
            }
        }

        /// <summary>
        /// Gets the window that Windows shows a copy of, if the given window is such a copy.
        /// </summary>
        private static IntPtr GetOriginal(IntPtr handle)
        {
            try
            {
                return HungWindowFromGhostWindow(handle);
            }
            catch (EntryPointNotFoundException)
            {
                return IntPtr.Zero;
            }
        }

        private void QueueRestore()
        {
            if (_isRestoreQueued)
            {
                return;
            }

            // The list can't be changed while it is telling about a change
            _isRestoreQueued = true;
            Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                _isRestoreQueued = false;
                Restore();
            }));
        }

        private void Restore()
        {
            foreach (IntPtr handle in _replaced.Where(handle => !IsWindow(handle)).ToList())
            {
                // It never responded again, and was closed
                _replaced.Remove(handle);
                _order.Remove(handle);
            }

            int position = 0;
            _isRestoring = true;

            foreach (IntPtr handle in _order)
            {
                for (int i = position; i < _windows.Count; i++)
                {
                    if (_windows[i].Handle != handle)
                    {
                        continue;
                    }

                    if (i != position)
                    {
                        _windows.Move(i, position);
                    }

                    position++;
                    break;
                }
            }

            _isRestoring = false;
        }

        public void Dispose()
        {
            if (_windows != null)
            {
                _windows.CollectionChanged -= Windows_CollectionChanged;
            }
        }
    }
}
