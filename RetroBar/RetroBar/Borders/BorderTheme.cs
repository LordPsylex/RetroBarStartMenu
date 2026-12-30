using System.Windows;
using System.Windows.Media;

namespace RetroBar.Borders
{
    internal enum BorderStyle
    {
        Classic,
        Luna,
        Aero
    }

    /// <summary>
    /// What a theme has for title bars and borders. It is a copy that doesn't change, so that the thread of the borders can use it.
    /// </summary>
    internal sealed class BorderTheme
    {
        public BorderStyle Style { get; private init; }

        public double CornerRadius { get; private init; }

        public (Brush Active, Brush Inactive) Title { get; private init; }

        public (Brush Active, Brush Inactive) Text { get; private init; }

        public Brush TextShadow { get; private init; }

        public (Brush Active, Brush Inactive) Left { get; private init; }

        public (Brush Active, Brush Inactive) Right { get; private init; }

        public (Brush Active, Brush Inactive) Bottom { get; private init; }

        public Brush Backing { get; private init; }

        public (Brush Active, Brush Inactive) Glass { get; private init; }

        public Brush CloseBorder { get; private init; }

        public Brush CloseBackground { get; private init; }

        public Brush CloseForeground { get; private init; }

        public Brush Control { get; private init; }

        public Brush ControlText { get; private init; }

        public Brush ControlLight { get; private init; }

        public Brush ControlLightLight { get; private init; }

        public Brush ControlDark { get; private init; }

        public Brush ControlDarkDark { get; private init; }

        /// <summary>
        /// Call from the UI thread.
        /// </summary>
        /// <param name="theme">The theme if it is not the one of the taskbar.</param>
        public static BorderTheme Create(ResourceDictionary theme)
        {
            object Find(object key) => theme == null ? Application.Current.TryFindResource(key) : theme[key];
            Brush GetBrush(object key) => Freeze(Find(key) as Brush);
            (Brush, Brush) GetPair(string activeKey, string inactiveKey) => (GetBrush(activeKey), GetBrush(inactiveKey));

            string style = (Find("WindowFrameStyle") as string ?? Find("ControlStyle") as string)?.Split('.')[0];

            return new BorderTheme
            {
                // The same choice as for our own windows, in ThemedControls
                Style = style switch
                {
                    "Aero" => BorderStyle.Aero,
                    "Luna" or "Royale" => BorderStyle.Luna,
                    _ => BorderStyle.Classic
                },
                CornerRadius = Find("TitleBarCornerRadius") is CornerRadius radius ? radius.TopLeft : 0,
                Title = GetPair("TitleBarBackground", "TitleBarInactiveBackground"),
                Text = GetPair("TitleBarForeground", "TitleBarInactiveForeground"),
                TextShadow = GetBrush("TitleBarShadow"),
                Left = GetPair("WindowFrameLeft", "WindowFrameInactiveLeft"),
                Right = GetPair("WindowFrameRight", "WindowFrameInactiveRight"),
                Bottom = GetPair("WindowFrameBottom", "WindowFrameInactiveBottom"),
                Backing = GetBrush("WindowFrameBacking"),
                Glass = GetPair("WindowFrameGlass", "WindowFrameInactiveGlass"),
                CloseBorder = GetBrush("TitleBarCloseBorder"),
                CloseBackground = GetBrush("TitleBarCloseBackground"),
                CloseForeground = GetBrush("TitleBarCloseForeground"),
                Control = GetBrush(SystemColors.ControlBrushKey),
                ControlText = GetBrush(SystemColors.ControlTextBrushKey),
                ControlLight = GetBrush(SystemColors.ControlLightBrushKey),
                ControlLightLight = GetBrush(SystemColors.ControlLightLightBrushKey),
                ControlDark = GetBrush(SystemColors.ControlDarkBrushKey),
                ControlDarkDark = GetBrush(SystemColors.ControlDarkDarkBrushKey)
            };
        }

        private static Brush Freeze(Brush brush)
        {
            if (brush == null)
            {
                return Brushes.Transparent;
            }

            if (brush.IsFrozen)
            {
                return brush;
            }

            Brush copy = brush.CloneCurrentValue();

            // Something that can't be frozen belongs to the UI thread, and can't be used here
            if (!copy.CanFreeze)
            {
                return Brushes.Transparent;
            }

            copy.Freeze();
            return copy;
        }
    }
}
