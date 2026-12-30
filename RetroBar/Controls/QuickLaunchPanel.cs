using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace RetroBar.Controls
{
    /// <summary>
    /// Places the icons of the Quick Launch in a grid, and hides those that do not fit.
    /// </summary>
    public sealed class QuickLaunchPanel : Panel
    {
        private const FrameworkPropertyMetadataOptions AffectsLayout = FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange;

        /// <summary>
        /// Horizontal to fill row by row, and vertical to fill column by column. Dragging icons looks at this too, by its name.
        /// </summary>
        public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(nameof(Orientation), typeof(Orientation), typeof(QuickLaunchPanel), new FrameworkPropertyMetadata(Orientation.Horizontal, AffectsLayout));

        public Orientation Orientation
        {
            get => (Orientation)GetValue(OrientationProperty);
            set => SetValue(OrientationProperty, value);
        }

        /// <summary>
        /// The most rows to use, or 0 for a taskbar on the left or right, where the width decides.
        /// </summary>
        public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(nameof(Rows), typeof(int), typeof(QuickLaunchPanel), new FrameworkPropertyMetadata(1, AffectsLayout));

        public int Rows
        {
            get => (int)GetValue(RowsProperty);
            set => SetValue(RowsProperty, value);
        }

        /// <summary>
        /// The most icons to show, or 0 for all that fit.
        /// </summary>
        public static readonly DependencyProperty LimitProperty = DependencyProperty.Register(nameof(Limit), typeof(int), typeof(QuickLaunchPanel), new FrameworkPropertyMetadata(0, AffectsLayout));

        public int Limit
        {
            get => (int)GetValue(LimitProperty);
            set => SetValue(LimitProperty, value);
        }

        private Size _cell;
        private int _rows = 1;
        private int _columns = 1;
        private int _visible;

        /// <summary>
        /// The data of the icons that are hidden.
        /// </summary>
        public IReadOnlyList<object> HiddenItems { get; private set; } = [];

        /// <summary>
        /// Raised during layout, so do not change anything right away.
        /// </summary>
        public event EventHandler HiddenItemsChanged;

        /// <summary>
        /// Gets how many icons to show for a size in the direction of the taskbar.
        /// </summary>
        public int GetLimit(double size)
        {
            double step = Rows > 0 ? _cell.Width : _cell.Height;
            int lines = step > 0 ? Math.Max(1, (int)Math.Round(size / step)) : 1;
            int limit = lines * (Rows > 0 ? _rows : _columns);
            return limit >= InternalChildren.Count ? 0 : limit;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            _cell = new Size(0, 0);

            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                _cell = new Size(Math.Max(_cell.Width, child.DesiredSize.Width), Math.Max(_cell.Height, child.DesiredSize.Height));
            }

            int count = InternalChildren.Count;
            int wanted = Limit > 0 ? Math.Min(Limit, count) : count;
            // How many there is room for
            int columns = GetRoom(availableSize.Width, _cell.Width, count);
            int rows = GetRoom(availableSize.Height, _cell.Height, count);

            if (Rows > 0)
            {
                _rows = Math.Min(rows, Rows);
                _visible = Math.Min(wanted, _rows * columns);
                _columns = Divide(_visible, _rows);
            }
            else
            {
                _columns = columns;
                _visible = Math.Min(wanted, rows * _columns);
                _rows = Divide(_visible, _columns);
            }

            UpdateHiddenItems();
            return new Size(_columns * _cell.Width, _rows * _cell.Height);
        }

        private static int GetRoom(double available, double size, int count)
        {
            // With some tolerance, because sizes are not exact on a scaled taskbar
            return double.IsInfinity(available) || size <= 0 ? Math.Max(1, count) : Math.Clamp((int)Math.Floor((available / size) + 0.01), 1, Math.Max(1, count));
        }

        private static int Divide(int count, int by)
        {
            return Math.Max(1, (count + by - 1) / by);
        }

        private void UpdateHiddenItems()
        {
            List<object> hidden = InternalChildren.OfType<FrameworkElement>().Skip(_visible).Select(child => child.DataContext).ToList();

            if (!hidden.SequenceEqual(HiddenItems))
            {
                HiddenItems = hidden;
                HiddenItemsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            // Column by column is only possible with a fixed number of rows
            bool isByColumn = Orientation == Orientation.Vertical && Rows > 0;

            for (int i = 0; i < InternalChildren.Count; i++)
            {
                int column = isByColumn ? i / _rows : i % _columns;
                int row = isByColumn ? i % _rows : i / _columns;
                InternalChildren[i].Arrange(i < _visible ? new Rect(column * _cell.Width, row * _cell.Height, _cell.Width, _cell.Height) : new Rect(0, 0, 0, 0));
            }

            return finalSize;
        }
    }
}
