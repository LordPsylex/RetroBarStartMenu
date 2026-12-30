using ManagedShell.Common.Logging;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Remembers pinned programs, and programs launched from this menu, in startmenu.json next to the RetroBar settings.
    /// </summary>
    internal static class StartMenuStore
    {
        // Public with settable properties for JsonSerializer.
        public class StoreData
        {
            public List<string> Pinned { get; set; } = [];
            public List<string> Hidden { get; set; } = [];
            public Dictionary<string, int> Launches { get; set; } = new();
            /// <summary>
            /// The tiles of the Windows 10 menu, or null if it was never used.
            /// </summary>
            public List<StartMenuTileGroup> TileGroups { get; set; }
            public int TileColumns { get; set; } = 6;
        }

        private static readonly string _path = "startmenu.json".InLocalAppData();
        private static readonly JsonSerializerOptions _options = new JsonSerializerOptions { WriteIndented = true };
        private static readonly StoreData _data = Load();
        private static Task _saving = Task.CompletedTask;

        public static IReadOnlyList<string> Pinned => _data.Pinned;

        public static IReadOnlyDictionary<string, int> Launches => _data.Launches;

        public static bool HasHidden => _data.Hidden.Count > 0;

        public static bool IsPinned(string path)
        {
            return _data.Pinned.Contains(path, StringComparer.OrdinalIgnoreCase);
        }

        public static bool IsHidden(string path)
        {
            return _data.Hidden.Contains(path, StringComparer.OrdinalIgnoreCase);
        }

        public static void Pin(string path)
        {
            if (!IsPinned(path))
            {
                _data.Pinned.Add(path);
                Save();
            }
        }

        public static void Unpin(string path)
        {
            _data.Pinned.RemoveAll(pinned => string.Equals(pinned, path, StringComparison.OrdinalIgnoreCase));
            Save();
        }

        /// <summary>
        /// Changes the order of the given pinned programs. Pinned programs that are not given keep their place.
        /// </summary>
        public static void SetPinnedOrder(List<string> paths)
        {
            Queue<string> ordered = new Queue<string>(paths);
            _data.Pinned = _data.Pinned
                .Select(path => paths.Contains(path, StringComparer.OrdinalIgnoreCase) && ordered.Count > 0 ? ordered.Dequeue() : path)
                .ToList();
            Save();
        }

        /// <summary>
        /// The groups of tiles, or null if there never were any. Call SaveTiles after changing them.
        /// </summary>
        public static List<StartMenuTileGroup> TileGroups => _data.TileGroups;

        /// <summary>
        /// How many small tiles fit next to each other in a group.
        /// </summary>
        public static int TileColumns => _data.TileColumns;

        public static void SetTiles(List<StartMenuTileGroup> groups, int columnCount)
        {
            _data.TileGroups = groups;
            _data.TileColumns = columnCount;
            Save();
        }

        public static void SaveTiles()
        {
            _data.TileGroups?.RemoveAll(group => group.Tiles.Count == 0);
            Save();
        }

        private static IEnumerable<StartMenuTile> GetTiles()
        {
            return (_data.TileGroups ?? []).SelectMany(group => group.Tiles).SelectMany(tile => tile.Children ?? [tile]);
        }

        public static bool HasTile(string path)
        {
            return GetTiles().Any(tile => string.Equals(tile.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        public static void AddTile(string path, string groupName)
        {
            _data.TileGroups ??= [];

            if (_data.TileGroups.Count == 0)
            {
                _data.TileGroups.Add(new StartMenuTileGroup { Name = groupName });
            }

            // Like Windows, in the last group
            _data.TileGroups[_data.TileGroups.Count - 1].Tiles.Add(new StartMenuTile { Path = path });
            SaveTiles();
        }

        public static void RemoveTiles(string path)
        {
            bool IsRemoved(StartMenuTile tile) => string.Equals(tile.Path, path, StringComparison.OrdinalIgnoreCase);

            foreach (StartMenuTileGroup group in _data.TileGroups ?? [])
            {
                foreach (StartMenuTile folder in group.Tiles.Where(tile => tile.Children != null))
                {
                    folder.Children.RemoveAll(IsRemoved);
                }

                group.Tiles.RemoveAll(tile => IsRemoved(tile) || tile.Children?.Count == 0);
            }

            SaveTiles();
        }

        /// <summary>
        /// Keeps a program out of the most-used list until it is launched from this menu again.
        /// </summary>
        public static void Hide(string path)
        {
            if (!IsHidden(path))
            {
                _data.Hidden.Add(path);
                Save();
            }
        }

        /// <summary>
        /// Moves everything that is remembered about a program to its new path.
        /// </summary>
        public static void Rename(string path, string newPath)
        {
            string Replace(string existing) => string.Equals(existing, path, StringComparison.OrdinalIgnoreCase) ? newPath : existing;

            _data.Pinned = _data.Pinned.Select(Replace).ToList();
            _data.Hidden = _data.Hidden.Select(Replace).ToList();

            if (_data.Launches.Remove(path, out int count))
            {
                _data.Launches[newPath] = count;
            }

            foreach (StartMenuTile tile in GetTiles())
            {
                tile.Path = Replace(tile.Path);
            }

            Save();
        }

        public static void ClearHidden()
        {
            _data.Hidden.Clear();
            Save();
        }

        public static void AddLaunch(string path)
        {
            _data.Launches[path] = _data.Launches.TryGetValue(path, out int count) ? count + 1 : 1;
            _data.Hidden.RemoveAll(hidden => string.Equals(hidden, path, StringComparison.OrdinalIgnoreCase));
            Save();
        }

        private static StoreData Load()
        {
            try
            {
                if (File.Exists(_path))
                {
                    StoreData data = JsonSerializer.Deserialize<StoreData>(File.ReadAllText(_path)) ?? new StoreData();
                    data.Pinned ??= [];
                    data.Hidden ??= [];
                    data.Launches ??= new();
                    data.TileGroups?.RemoveAll(group => group?.Tiles == null);
                    return data;
                }
            }
            catch (Exception e)
            {
                ShellLogger.Error($"StartMenuStore: Unable to load {_path}: {e.Message}");
            }

            return new StoreData();
        }

        /// <summary>
        /// Saves in the background, one after the other, so that the menu never waits for the disk. Call from the UI thread only.
        /// </summary>
        private static void Save()
        {
            string contents = JsonSerializer.Serialize(_data, _options);

            _saving = _saving.ContinueWith(previous =>
            {
                try
                {
                    SafeFile.Write(_path, contents);
                }
                catch (Exception e)
                {
                    ShellLogger.Error($"StartMenuStore: Unable to save {_path}: {e.Message}");
                }
            }, TaskScheduler.Default);
        }

        /// <summary>
        /// Waits until everything is saved. For when RetroBar is about to close.
        /// </summary>
        public static void FinishSaving()
        {
            _saving.Wait(2000);
        }
    }
}
