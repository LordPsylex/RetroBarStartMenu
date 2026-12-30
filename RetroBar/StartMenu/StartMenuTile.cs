using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace RetroBar.StartMenu
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum StartMenuTileSize
    {
        Small,
        Medium,
        Wide,
        Large
    }

    /// <summary>
    /// A tile of the Windows 10 menu. Public with settable properties for JsonSerializer.
    /// </summary>
    public class StartMenuTile
    {
        /// <summary>
        /// The program, in the format of StartMenuProgram.Path, or null for a folder.
        /// </summary>
        public string Path { get; set; }

        /// <summary>
        /// The name to show, or null for the name of the program.
        /// </summary>
        public string Name { get; set; }

        public StartMenuTileSize Size { get; set; } = StartMenuTileSize.Medium;

        /// <summary>
        /// The place in the group, where a small tile takes one column and one row. New tiles have no place yet, which is -1.
        /// </summary>
        public int Column { get; set; } = -1;

        public int Row { get; set; } = -1;

        /// <summary>
        /// The tiles in a folder, or null if this is not a folder.
        /// </summary>
        public List<StartMenuTile> Children { get; set; }

        [JsonIgnore]
        public int Width => Size switch { StartMenuTileSize.Small => 1, StartMenuTileSize.Medium => 2, _ => 4 };

        [JsonIgnore]
        public int Height => Size switch { StartMenuTileSize.Small => 1, StartMenuTileSize.Large => 4, _ => 2 };
    }

    public class StartMenuTileGroup
    {
        public string Name { get; set; }

        public List<StartMenuTile> Tiles { get; set; } = [];

        /// <summary>
        /// Decides where each tile goes. Tiles stay where they are, unless they would be on top of another one. Then they move down.
        /// </summary>
        /// <param name="moved">A tile that goes to the given place no matter what, or null.</param>
        public Dictionary<StartMenuTile, (int Column, int Row)> Arrange(int columnCount, StartMenuTile moved = null, int movedColumn = 0, int movedRow = 0)
        {
            Dictionary<StartMenuTile, (int Column, int Row)> places = new Dictionary<StartMenuTile, (int Column, int Row)>();
            HashSet<(int, int)> taken = new HashSet<(int, int)>();

            bool IsFree(StartMenuTile tile, int column, int row)
            {
                for (int y = row; y < row + tile.Height; y++)
                {
                    for (int x = column; x < column + tile.Width; x++)
                    {
                        if (taken.Contains((x, y)))
                        {
                            return false;
                        }
                    }
                }

                return true;
            }

            void Take(StartMenuTile tile, int column, int row)
            {
                for (int y = row; y < row + tile.Height; y++)
                {
                    for (int x = column; x < column + tile.Width; x++)
                    {
                        taken.Add((x, y));
                    }
                }

                places[tile] = (column, row);
            }

            int Fit(StartMenuTile tile, int column) => Math.Clamp(column, 0, Math.Max(0, columnCount - tile.Width));

            if (moved != null)
            {
                Take(moved, Fit(moved, movedColumn), Math.Max(0, movedRow));
            }

            foreach (StartMenuTile tile in Tiles.Where(tile => tile != moved && tile.Row >= 0).OrderBy(tile => tile.Row).ThenBy(tile => tile.Column))
            {
                int column = Fit(tile, tile.Column);
                int row = tile.Row;

                while (!IsFree(tile, column, row))
                {
                    row++;
                }

                Take(tile, column, row);
            }

            foreach (StartMenuTile tile in Tiles.Where(tile => tile != moved && tile.Row < 0))
            {
                // Four small tiles take the place of a medium one, so all others start at an even place
                int step = tile.Width == 1 ? 1 : 2;
                int index = 0;
                int perRow = Math.Max(1, ((columnCount - tile.Width) / step) + 1);

                while (!IsFree(tile, index % perRow * step, index / perRow * step))
                {
                    index++;
                }

                Take(tile, index % perRow * step, index / perRow * step);
            }

            return places;
        }

        /// <summary>
        /// Saves places in the tiles, without the rows that are empty.
        /// </summary>
        public void Apply(Dictionary<StartMenuTile, (int Column, int Row)> places)
        {
            HashSet<int> usedRows = places.SelectMany(place => Enumerable.Range(place.Value.Row, place.Key.Height)).ToHashSet();

            foreach ((StartMenuTile tile, (int column, int row)) in places)
            {
                tile.Column = column;
                tile.Row = Enumerable.Range(0, row).Count(usedRows.Contains);
            }
        }
    }
}
