using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// A single row in the Start menu or one of its submenus.
    /// The look comes from the style; opening, highlighting and keyboard handling are done by StartMenuWindow.
    /// </summary>
    public class StartMenuItem : Control
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(StartMenuItem), new PropertyMetadata(string.Empty, OnTextChanged));
        public static readonly DependencyProperty SubTextProperty = DependencyProperty.Register(nameof(SubText), typeof(string), typeof(StartMenuItem), new PropertyMetadata(string.Empty));
        public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon), typeof(ImageSource), typeof(StartMenuItem));
        public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(StartMenuItem), new PropertyMetadata(16d));
        public static readonly DependencyProperty TextMarginProperty = DependencyProperty.Register(nameof(TextMargin), typeof(Thickness), typeof(StartMenuItem), new PropertyMetadata(new Thickness(4, 0, 0, 0)));
        public static readonly DependencyProperty HasSubmenuProperty = DependencyProperty.Register(nameof(HasSubmenu), typeof(bool), typeof(StartMenuItem), new PropertyMetadata(false));
        public static readonly DependencyProperty IsHighlightedProperty = DependencyProperty.Register(nameof(IsHighlighted), typeof(bool), typeof(StartMenuItem), new PropertyMetadata(false, OnIsHighlightedChanged));
        public static readonly DependencyProperty HighlightBorderProperty = DependencyProperty.Register(nameof(HighlightBorder), typeof(Brush), typeof(StartMenuItem));
        public static readonly DependencyProperty HighlightBackgroundProperty = DependencyProperty.Register(nameof(HighlightBackground), typeof(Brush), typeof(StartMenuItem));
        public static readonly DependencyProperty HighlightForegroundProperty = DependencyProperty.Register(nameof(HighlightForeground), typeof(Brush), typeof(StartMenuItem));

        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        /// <summary>
        /// An optional second line, shown in a lighter color.
        /// </summary>
        public string SubText
        {
            get => (string)GetValue(SubTextProperty);
            set => SetValue(SubTextProperty, value);
        }

        public ImageSource Icon
        {
            get => (ImageSource)GetValue(IconProperty);
            set => SetValue(IconProperty, value);
        }

        public double IconSize
        {
            get => (double)GetValue(IconSizeProperty);
            set => SetValue(IconSizeProperty, value);
        }

        public Thickness TextMargin
        {
            get => (Thickness)GetValue(TextMarginProperty);
            set => SetValue(TextMarginProperty, value);
        }

        public bool HasSubmenu
        {
            get => (bool)GetValue(HasSubmenuProperty);
            set => SetValue(HasSubmenuProperty, value);
        }

        public bool IsHighlighted
        {
            get => (bool)GetValue(IsHighlightedProperty);
            set => SetValue(IsHighlightedProperty, value);
        }

        public Brush HighlightBackground
        {
            get => (Brush)GetValue(HighlightBackgroundProperty);
            set => SetValue(HighlightBackgroundProperty, value);
        }

        public Brush HighlightBorder
        {
            get => (Brush)GetValue(HighlightBorderProperty);
            set => SetValue(HighlightBorderProperty, value);
        }

        public Brush HighlightForeground
        {
            get => (Brush)GetValue(HighlightForegroundProperty);
            set => SetValue(HighlightForegroundProperty, value);
        }

        /// <summary>
        /// Runs when the item is chosen. Not used for items that have a submenu.
        /// </summary>
        public Action Invoked { get; set; }

        /// <summary>
        /// Builds the submenu contents, each time the submenu is opened.
        /// </summary>
        public Func<List<UIElement>> SubmenuFactory { get; set; }

        /// <summary>
        /// The program this item launches, if any. Used for pinning.
        /// </summary>
        internal StartMenuProgram Program { get; set; }

        /// <summary>
        /// The tile this is in the Windows 10 menu, or null if it isn't one.
        /// </summary>
        internal StartMenuTile Tile { get; set; }

        /// <summary>
        /// Whether this is the default web browser or e-mail program, which can be removed but not pinned.
        /// </summary>
        internal bool IsDefaultApp { get; set; }

        /// <summary>
        /// Whether this is in the pinned area, where it can be dragged to another place.
        /// </summary>
        internal bool IsPinnedItem { get; set; }

        /// <summary>
        /// How many folders this is in, for the list of all programs that opens in place.
        /// </summary>
        internal int Depth { get; set; }

        /// <summary>
        /// Whether this is in the list of recent programs, which it can be removed from.
        /// </summary>
        internal bool IsRecentItem { get; set; }

        /// <summary>
        /// Whether the menu stays open when this is chosen.
        /// </summary>
        internal bool StaysOpen { get; set; }

        /// <summary>
        /// Whether the submenu opens only when this is clicked, and not when the mouse is on it.
        /// </summary>
        internal bool OpensOnClick { get; set; }

        internal Action<bool> HighlightChanged { get; set; }

        public StartMenuItem()
        {
            Focusable = false;
        }

        private static void OnIsHighlightedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((StartMenuItem)d).HighlightChanged?.Invoke((bool)e.NewValue);
        }

        private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            AutomationProperties.SetName(d, e.NewValue as string ?? string.Empty);
        }
    }
}
