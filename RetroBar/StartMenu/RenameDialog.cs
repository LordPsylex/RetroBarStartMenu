using RetroBar.Utilities;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Asks for the new name of a program.
    /// </summary>
    internal sealed class RenameDialog : Window
    {
        private readonly TextBox _name;

        private RenameDialog(string name)
        {
            StartMenuTheme.Apply(this);
            ThemedControls.Attach(this, StartMenuTheme.Current);
            SetResourceReference(StyleProperty, "PropertiesWindow");
            SetResourceReference(TitleProperty, "start_menu_rename");
            SetResourceReference(FlowDirectionProperty, "flow_direction");
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _name = new TextBox { Text = name, Width = 300, Padding = new Thickness(2) };
            Button ok = CreateButton("start_menu_ok");
            ok.IsDefault = true;
            ok.Click += (sender, e) => DialogResult = true;
            Button cancel = CreateButton("start_menu_cancel");
            cancel.IsCancel = true;

            _name.TextChanged += (sender, e) => ok.IsEnabled = IsValid(_name.Text);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);

            StackPanel panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(_name);
            panel.Children.Add(buttons);
            Content = panel;

            Loaded += (sender, e) =>
            {
                Activate();
                _name.Focus();
                _name.SelectAll();
            };
        }

        /// <summary>
        /// Gets the new name, or null if it was canceled or stays the same.
        /// </summary>
        public static string Ask(string name)
        {
            RenameDialog dialog = new RenameDialog(name);

            if (dialog.ShowDialog() != true || !IsValid(dialog._name.Text))
            {
                return null;
            }

            string newName = dialog._name.Text.Trim();
            return newName == name ? null : newName;
        }

        private static bool IsValid(string name)
        {
            string trimmed = name.Trim();
            return trimmed.Length > 0 && !trimmed.EndsWith('.') && trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private static Button CreateButton(string textKey)
        {
            Button button = new Button { MinWidth = 75, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(6, 2, 6, 2) };
            button.SetResourceReference(ContentProperty, textKey);
            return button;
        }
    }
}
