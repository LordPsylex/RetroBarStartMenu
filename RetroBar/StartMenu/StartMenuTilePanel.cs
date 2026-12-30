using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Lays out the groups of tiles in the Windows 10 menu, each with its heading. StartMenuTileGroup decides where the tiles go.
    /// </summary>
    public class StartMenuTilePanel : Panel
    {
        public const double HeadingHeight = 34;
        private const double CellSize = 48;
        private const double Gap = 4;
        private const double GroupGap = 20;
        private const double GroupBottom = 10;

        public static readonly DependencyProperty TileSizeProperty = Register("TileSize", StartMenuTileSize.Medium);
        public static readonly DependencyProperty GroupProperty = Register("Group", 0);
        public static readonly DependencyProperty ColumnProperty = Register("Column", 0);
        public static readonly DependencyProperty RowProperty = Register("Row", 0);
        public static readonly DependencyProperty IsHeadingProperty = Register("IsHeading", false);

        private int _columnCount = 6;
        private int _groupColumnCount = 1;

        public static StartMenuTileSize GetTileSize(DependencyObject element) => (StartMenuTileSize)element.GetValue(TileSizeProperty);

        public static void SetTileSize(DependencyObject element, StartMenuTileSize value) => element.SetValue(TileSizeProperty, value);

        public static int GetGroup(DependencyObject element) => (int)element.GetValue(GroupProperty);

        public static void SetGroup(DependencyObject element, int value) => element.SetValue(GroupProperty, value);

        public static int GetColumn(DependencyObject element) => (int)element.GetValue(ColumnProperty);

        public static void SetColumn(DependencyObject element, int value) => element.SetValue(ColumnProperty, value);

        public static int GetRow(DependencyObject element) => (int)element.GetValue(RowProperty);

        public static void SetRow(DependencyObject element, int value) => element.SetValue(RowProperty, value);

        public static bool GetIsHeading(DependencyObject element) => (bool)element.GetValue(IsHeadingProperty);

        public static void SetIsHeading(DependencyObject element, bool value) => element.SetValue(IsHeadingProperty, value);

        private static DependencyProperty Register<T>(string name, T defaultValue)
        {
            return DependencyProperty.RegisterAttached(name, typeof(T), typeof(StartMenuTilePanel), new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsParentMeasure));
        }

        /// <summary>
        /// Sets how many small tiles fit next to each other in a group, and how many groups there are next to each other.
        /// </summary>
        public void SetColumns(int columnCount, int groupColumnCount)
        {
            _columnCount = columnCount;
            _groupColumnCount = Math.Max(1, groupColumnCount);
            InvalidateMeasure();
        }

        public static double GetWidth(int columnCount, int groupColumnCount)
        {
            return (GetLength(columnCount) * groupColumnCount) + (GroupGap * (groupColumnCount - 1));
        }

        /// <summary>
        /// Gets the height of the tallest column, for groups with the given numbers of rows.
        /// </summary>
        public static double GetHeight(IReadOnlyList<int> rowCounts, int groupColumnCount)
        {
            double[] heights = new double[groupColumnCount];

            for (int i = 0; i < rowCounts.Count; i++)
            {
                heights[i % groupColumnCount] += HeadingHeight + GetLength(rowCounts[i]) + GroupBottom;
            }

            return heights.Max();
        }

        /// <summary>
        /// The tiles, from top to bottom.
        /// </summary>
        public List<UIElement> GetTiles()
        {
            return InternalChildren.Cast<UIElement>().Where(child => !GetIsHeading(child)).OrderBy(GetGroup).ThenBy(GetRow).ThenBy(GetColumn).ToList();
        }

        /// <summary>
        /// Finds the group and place for a tile with its top left corner at a point. A group that doesn't exist yet comes after the others.
        /// </summary>
        /// <param name="rowCounts">The number of rows in each group without that tile. With it, a group would grow along as the tile moves down.</param>
        public (int Group, int Column, int Row) GetPlaceAt(Point point, IReadOnlyList<int> rowCounts)
        {
            int groupCount = rowCounts.Count;
            Point[] origins = GetOrigins(rowCounts, out double[] bottoms);
            double groupWidth = GetLength(_columnCount) + GroupGap;
            int groupColumn = Math.Clamp((int)Math.Floor((point.X + (CellSize / 2)) / groupWidth), 0, _groupColumnCount - 1);
            int group = groupCount;

            for (int i = groupColumn; i < groupCount; i += _groupColumnCount)
            {
                if (point.Y < bottoms[i] + (HeadingHeight / 2))
                {
                    group = i;
                    break;
                }
            }

            if (group == groupCount)
            {
                return (group, 0, 0);
            }

            return (group,
                (int)Math.Round((point.X - origins[group].X) / (CellSize + Gap)),
                Math.Clamp((int)Math.Round((point.Y - origins[group].Y) / (CellSize + Gap)), 0, rowCounts[group]));
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(GetIsHeading(child) ? new Size(GetLength(_columnCount), HeadingHeight) : GetTileLength(child));
            }

            GetOrigins(GetRowCounts(), out double[] bottoms);
            return new Size(GetWidth(_columnCount, _groupColumnCount), bottoms.DefaultIfEmpty().Max());
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Point[] origins = GetOrigins(GetRowCounts(), out _);

            foreach (UIElement child in InternalChildren)
            {
                Point origin = origins[GetGroup(child)];

                if (GetIsHeading(child))
                {
                    child.Arrange(new Rect(origin.X, origin.Y - HeadingHeight, GetLength(_columnCount), HeadingHeight));
                }
                else
                {
                    child.Arrange(new Rect(new Point(origin.X + (GetColumn(child) * (CellSize + Gap)), origin.Y + (GetRow(child) * (CellSize + Gap))), GetTileLength(child)));
                }
            }

            return finalSize;
        }

        private int[] GetRowCounts()
        {
            int[] rowCounts = new int[InternalChildren.Cast<UIElement>().Select(GetGroup).DefaultIfEmpty(-1).Max() + 1];

            foreach (UIElement child in InternalChildren)
            {
                if (!GetIsHeading(child))
                {
                    int group = GetGroup(child);
                    rowCounts[group] = Math.Max(rowCounts[group], GetRow(child) + GetCells(GetTileSize(child)).Height);
                }
            }

            return rowCounts;
        }

        /// <summary>
        /// Gets where the tiles of each group start, below its heading.
        /// </summary>
        private Point[] GetOrigins(IReadOnlyList<int> rowCounts, out double[] bottoms)
        {
            int groupCount = rowCounts.Count;
            Point[] origins = new Point[groupCount];
            bottoms = new double[groupCount];

            for (int group = 0; group < groupCount; group++)
            {
                double top = group >= _groupColumnCount ? bottoms[group - _groupColumnCount] : 0;

                origins[group] = new Point(group % _groupColumnCount * (GetLength(_columnCount) + GroupGap), top + HeadingHeight);
                bottoms[group] = top + HeadingHeight + GetLength(rowCounts[group]) + GroupBottom;
            }

            return origins;
        }

        private static (int Width, int Height) GetCells(StartMenuTileSize size)
        {
            StartMenuTile tile = new StartMenuTile { Size = size };
            return (tile.Width, tile.Height);
        }

        private static Size GetTileLength(UIElement tile)
        {
            (int width, int height) = GetCells(GetTileSize(tile));
            return new Size(GetLength(width), GetLength(height));
        }

        private static double GetLength(int cells)
        {
            return Math.Max(0, (cells * (CellSize + Gap)) - Gap);
        }
    }
}
