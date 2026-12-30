using ManagedShell.AppBar;
using ManagedShell.Interop;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace RetroBar.Utilities
{
    /// <summary>
    /// Makes menus and windows look like the Windows version of the theme, instead of the one that is running.
    /// WPF comes with the controls of each version. Themes choose one with ControlStyle, and set the system colors that go with it.
    /// </summary>
    internal static class ThemedControls
    {
        private const string ControlStyleKey = "ControlStyle";
        // For themes that want the title bar of another version than their controls
        private const string FrameStyleKey = "WindowFrameStyle";

        // Styles for menu items that themes have under a name of their own
        private static readonly string[] MenuItemStyleKeys = { "TaskManMenuItem", "ShowDesktopItem" };

        private static readonly Dictionary<string, ResourceDictionary> LoadedControls = new Dictionary<string, ResourceDictionary>();
        private static readonly List<ThemedWindow> Windows = new List<ThemedWindow>();

        static ThemedControls()
        {
            Settings.Instance.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(Settings.AllowBlurBehind))
                {
                    UpdateWindows();
                }
            };
        }

        /// <summary>
        /// Call after the theme of the taskbar has been loaded.
        /// </summary>
        public static void Update()
        {
            AddMenuStyle(Application.Current.Resources);
            UpdateWindows();
        }

        private static void UpdateWindows()
        {
            foreach (ThemedWindow window in Windows)
            {
                window.Update();
            }
        }

        /// <summary>
        /// Creates a context menu with the text that the user has chosen for menus.
        /// </summary>
        public static ContextMenu CreateMenu()
        {
            ContextMenu menu = new ContextMenu();
            BindingOperations.SetBinding(menu, TextOptions.TextRenderingModeProperty, new Binding(nameof(Settings.AllowFontSmoothingMenu))
            {
                Source = Settings.Instance,
                Converter = (IValueConverter)Application.Current.FindResource("menuTextRenderingModeConverter")
            });
            return menu;
        }

        /// <summary>
        /// Opens a menu next to something on the taskbar.
        /// </summary>
        public static void OpenMenu(ContextMenu menu, FrameworkElement target, Taskbar taskbar)
        {
            menu.PlacementTarget = target;
            menu.Placement = Settings.Instance.Edge switch
            {
                AppBarEdge.Left => PlacementMode.Right,
                AppBarEdge.Right => PlacementMode.Left,
                AppBarEdge.Top => PlacementMode.Bottom,
                _ => PlacementMode.Top
            };

            if (taskbar != null)
            {
                // Keeps the taskbar from hiding
                taskbar.AddOpenMenu();
                menu.Closed += (sender, e) => taskbar.RemoveOpenMenu();
            }

            menu.IsOpen = true;
        }

        /// <summary>
        /// Creates a menu item with a small icon.
        /// </summary>
        /// <param name="source">What has the text and icon.</param>
        public static MenuItem CreateMenuItem(object source, string textPath, string iconPath)
        {
            Image icon = new Image { Width = 16, Height = 16 };
            icon.SetBinding(Image.SourceProperty, new Binding(iconPath) { Source = source, Mode = BindingMode.OneWay });
            // Not the text itself, because an underscore in it would be taken for an access key
            TextBlock text = new TextBlock { MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis };
            text.SetBinding(TextBlock.TextProperty, new Binding(textPath) { Source = source, Mode = BindingMode.OneWay });
            return new MenuItem { Header = text, Icon = icon };
        }

        /// <summary>
        /// Gives all context menus the look of a theme.
        /// </summary>
        public static void AddMenuStyle(ResourceDictionary theme)
        {
            ResourceDictionary controls = GetControls(theme);

            if (controls == null)
            {
                theme.Remove(typeof(ContextMenu));
                return;
            }

            // The items look for their parts by name, so all of the controls need to be there
            ResourceDictionary resources = new ResourceDictionary();
            resources.MergedDictionaries.Add(controls);

            // Separators in menus differ from others. Menus look for their style by this key, and not by type.
            object separatorStyle = GetSeparatorStyle(theme) ?? controls[MenuItem.SeparatorStyleKey];
            resources[MenuItem.SeparatorStyleKey] = separatorStyle;
            resources[typeof(Separator)] = separatorStyle;

            Style itemStyle = Rebase(FindInMerged(theme, typeof(MenuItem)), controls[typeof(MenuItem)] as Style);
            resources[typeof(MenuItem)] = itemStyle;

            foreach (string key in MenuItemStyleKeys)
            {
                resources[key] = Rebase(FindInMerged(theme, key), itemStyle);
            }

            Style menuStyle = new Style(typeof(ContextMenu), controls[typeof(ContextMenu)] as Style) { Resources = resources };
            CopySetters(FindInMerged(theme, typeof(ContextMenu)), menuStyle);
            theme[typeof(ContextMenu)] = menuStyle;
        }

        /// <summary>
        /// Gets the line between menu items in the colors of the theme, or null if it looks like a version of Windows.
        /// </summary>
        private static Style GetSeparatorStyle(ResourceDictionary theme)
        {
            if (theme[FrameStyleKey] == null || (theme[ControlStyleKey] as string)?.StartsWith("Classic") != true)
            {
                return null;
            }

            // A line has to be lighter than a dark menu, and darker than a light one
            bool isDark = IsDark(theme[SystemColors.MenuBrushKey]);
            Style style = new Style(typeof(Separator), (Style)Application.Current.FindResource("ThemedMenuSeparator"));
            style.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension(isDark ? SystemColors.ControlLightLightBrushKey : SystemColors.ControlDarkBrushKey)));
            return style;
        }

        public static bool IsDark(object brush)
        {
            return brush is SolidColorBrush { Color: Color color } && color.R + color.G + color.B < 384;
        }

        /// <summary>
        /// Gives a window and the controls in it the look of the theme, now and when another one is chosen.
        /// Call from its constructor, because it is too late to change the frame once there is a window handle.
        /// </summary>
        /// <param name="theme">The theme if it is not the one of the taskbar.</param>
        public static void Attach(Window window, ResourceDictionary theme = null)
        {
            ThemedWindow themedWindow = new ThemedWindow(window, theme);
            Windows.Add(themedWindow);
            window.Closed += (sender, e) => Windows.Remove(themedWindow);
            themedWindow.Update();
        }

        /// <summary>
        /// Sets the system colors that a theme doesn't, so that those of the theme of the taskbar are not used instead.
        /// </summary>
        public static void AddMissingColors(ResourceDictionary theme)
        {
            (ResourceKey Key, Brush Brush)[] colors =
            {
                (SystemColors.ControlBrushKey, SystemColors.ControlBrush),
                (SystemColors.ControlLightBrushKey, SystemColors.ControlLightBrush),
                (SystemColors.ControlLightLightBrushKey, SystemColors.ControlLightLightBrush),
                (SystemColors.ControlDarkBrushKey, SystemColors.ControlDarkBrush),
                (SystemColors.ControlDarkDarkBrushKey, SystemColors.ControlDarkDarkBrush),
                (SystemColors.GrayTextBrushKey, SystemColors.GrayTextBrush),
                (SystemColors.HighlightBrushKey, SystemColors.HighlightBrush),
                (SystemColors.HighlightTextBrushKey, SystemColors.HighlightTextBrush),
                (SystemColors.MenuBrushKey, SystemColors.MenuBrush),
                (SystemColors.ControlTextBrushKey, SystemColors.ControlTextBrush),
                (SystemColors.MenuTextBrushKey, SystemColors.MenuTextBrush),
                (SystemColors.WindowBrushKey, SystemColors.WindowBrush),
                (SystemColors.WindowTextBrushKey, SystemColors.WindowTextBrush),
                (SystemColors.HotTrackBrushKey, SystemColors.HotTrackBrush)
            };

            foreach ((ResourceKey key, Brush brush) in colors)
            {
                if (!theme.Contains(key))
                {
                    theme[key] = brush;
                }
            }
        }

        /// <summary>
        /// Gets the controls that a theme wants, or null to have those of the version of Windows that is running.
        /// </summary>
        private static ResourceDictionary GetControls(ResourceDictionary theme)
        {
            // Such as Classic or Luna.NormalColor. The first part is also in the name of the assembly.
            string name = theme[ControlStyleKey] as string;

            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (!LoadedControls.TryGetValue(name, out ResourceDictionary controls))
            {
                try
                {
                    controls = new ResourceDictionary { Source = new Uri($"/PresentationFramework.{name.Split('.')[0]};component/themes/{name.ToLowerInvariant()}.xaml", UriKind.Relative) };
                }
                catch (Exception e)
                {
                    ManagedShell.Common.Logging.ShellLogger.Error($"Error loading controls {name}: {e.Message} {e.InnerException?.Message}");
                }

                LoadedControls[name] = controls;
            }

            return controls;
        }

        /// <summary>
        /// Finds a style of the theme itself, and not the one that was made from it here.
        /// </summary>
        private static Style FindInMerged(ResourceDictionary theme, object key)
        {
            return theme.MergedDictionaries.LastOrDefault(dictionary => dictionary.Contains(key))?[key] as Style;
        }

        /// <summary>
        /// Copies a style to have it change another one, instead of the one for the version of Windows that is running.
        /// </summary>
        private static Style Rebase(Style style, Style basedOn)
        {
            if (style == null || basedOn == null)
            {
                return style ?? basedOn;
            }

            Style rebased = new Style(basedOn.TargetType, basedOn);
            CopySetters(style, rebased);
            return rebased;
        }

        private static void CopySetters(Style source, Style target)
        {
            if (source == null)
            {
                return;
            }

            // What comes later overrides what comes first
            CopySetters(source.BasedOn, target);

            foreach (SetterBase setter in source.Setters)
            {
                target.Setters.Add(setter);
            }

            foreach (TriggerBase trigger in source.Triggers)
            {
                target.Triggers.Add(trigger);
            }

            if (source.Resources.Count > 0)
            {
                target.Resources.MergedDictionaries.Add(source.Resources);
            }
        }

        private sealed class ThemedWindow
        {
            private readonly Window _window;
            private readonly ResourceDictionary _theme;
            // The styles that the window has for its controls, such as for margins
            private readonly Dictionary<Type, Style> _ownStyles = new Dictionary<Type, Style>();
            private ResourceDictionary _applied;
            private bool _hasGlass;

            public ThemedWindow(Window window, ResourceDictionary theme)
            {
                _window = window;
                _theme = theme;

                foreach (Type type in window.Resources.Keys.OfType<Type>().ToList())
                {
                    if (window.Resources[type] is Style style)
                    {
                        _ownStyles[type] = style;
                        window.Resources.Remove(type);
                    }
                }

                // We draw the title bar and borders. This is transparent for the round corners and glass.
                window.WindowStyle = WindowStyle.None;
                window.AllowsTransparency = true;
                window.CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (sender, e) => window.Close()));
                window.MouseLeftButtonDown += Window_MouseLeftButtonDown;
                window.SourceInitialized += (sender, e) => UpdateGlass();
                window.SizeChanged += (sender, e) => UpdateCorners();
                // On a display with another scale only the size in pixels changes
                window.DpiChanged += (sender, e) => window.Dispatcher.BeginInvoke(new Action(UpdateCorners));
            }

            private ResourceDictionary Theme => _theme ?? Application.Current.Resources;

            private string FrameStyle => ((Theme[FrameStyleKey] ?? Theme[ControlStyleKey]) as string)?.Split('.')[0];

            private bool WantsGlass => FrameStyle == "Aero" && Settings.Instance.AllowBlurBehind && Theme["AllowsTransparency"] as bool? == true;

            public void Update()
            {
                ResourceDictionary controls = GetControls(Theme);
                ResourceDictionary resources = new ResourceDictionary();

                if (controls != null)
                {
                    resources.MergedDictionaries.Add(controls);

                    // Our lists have columns, which WPF has other styles for
                    resources[typeof(ListView)] = controls[GridView.GridViewStyleKey];
                    resources[typeof(ListViewItem)] = controls[GridView.GridViewItemContainerStyleKey];

                    // These have their style in the theme already
                    foreach (Type type in new[] { typeof(ContextMenu), typeof(ToolTip) })
                    {
                        if (Theme[type] is Style style)
                        {
                            resources[type] = style;
                        }
                    }
                }

                foreach (KeyValuePair<Type, Style> own in _ownStyles)
                {
                    resources[own.Key] = Rebase(own.Value, controls?[own.Key] as Style);
                }

                if (WantsGlass)
                {
                    // Otherwise the theme has a color for behind the glass
                    resources["WindowFrameBacking"] = Brushes.Transparent;
                }

                _window.Resources.MergedDictionaries.Add(resources);

                if (_applied != null)
                {
                    _window.Resources.MergedDictionaries.Remove(_applied);
                }

                _applied = resources;

                // The Royale controls have the same kind of frame as the Luna ones
                string frame = FrameStyle switch
                {
                    "Aero" => "WindowFrameAero",
                    "Luna" or "Royale" => "WindowFrameLuna",
                    _ => "WindowFrameClassic"
                };
                _window.Template = (ControlTemplate)Application.Current.FindResource(frame);
                UpdateGlass();
            }

            private void UpdateGlass()
            {
                IntPtr handle = new WindowInteropHelper(_window).Handle;

                // Nothing to do until there is a handle, and then only if there was or will be glass
                if (handle == IntPtr.Zero || (!WantsGlass && !_hasGlass))
                {
                    return;
                }

                _hasGlass = WantsGlass;
                GlassHelper.SetBlur(handle, _hasGlass, Theme["UseClearGlass"] as bool? ?? false);

                if (_hasGlass)
                {
                    UpdateCorners();
                }
                else
                {
                    NativeMethods.SetWindowRgn(handle, IntPtr.Zero, true);
                }
            }

            private void UpdateCorners()
            {
                if (_hasGlass && _window.ActualWidth > 0)
                {
                    DpiScale scale = VisualTreeHelper.GetDpi(_window);
                    // Twice the radius that the frame has
                    GlassHelper.SetRoundCorners(new WindowInteropHelper(_window).Handle,
                        (int)Math.Round(_window.ActualWidth * scale.DpiScaleX),
                        (int)Math.Round(_window.ActualHeight * scale.DpiScaleY),
                        (int)Math.Round(16 * scale.DpiScaleX));
                }
            }

            private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
            {
                if (_window.Template?.FindName("TitleBar", _window) is FrameworkElement { IsMouseOver: true } && e.ButtonState == MouseButtonState.Pressed)
                {
                    _window.DragMove();
                }
            }
        }
    }
}
