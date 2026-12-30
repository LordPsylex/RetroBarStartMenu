using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using RetroBar.Utilities;
using WinForms = System.Windows.Forms;

namespace RetroBar.Controls
{
    public partial class InputLanguage : UserControl
    {
        public static DependencyProperty LocaleIdentifierProperty = DependencyProperty.Register(nameof(LocaleIdentifier), typeof(CultureInfo), typeof(InputLanguage));

        public CultureInfo LocaleIdentifier
        {
            get { return (CultureInfo)GetValue(LocaleIdentifierProperty); }
            set { SetValue(LocaleIdentifierProperty, value); }
        }

        public static DependencyProperty HostProperty = DependencyProperty.Register(nameof(Host), typeof(Taskbar), typeof(InputLanguage));

        public Taskbar Host
        {
            get { return (Taskbar)GetValue(HostProperty); }
            set { SetValue(HostProperty, value); }
        }

        private readonly DispatcherTimer layoutWatch = new DispatcherTimer(DispatcherPriority.Background);

        private bool _isLoaded;
        private bool? _isJapanese;

        public InputLanguage()
        {
            InitializeComponent();
            DataContext = this;

            layoutWatch.Interval = TimeSpan.FromMilliseconds(200);
            layoutWatch.Tick += LayoutWatchTick;
        }

        private void Initialize()
        {
            if (Settings.Instance.ShowInputLanguage)
            {
                StartWatch();
            }
            else
            {
                Visibility = Visibility.Collapsed;
            }

            Settings.Instance.PropertyChanged += Settings_PropertyChanged;
            TextScaler.Update(this);
        }

        private void SetLocaleIdentifier()
        {
            try
            {
                var managedShellLayout = KeyboardLayoutHelper.GetKeyboardLayout(false);
                LocaleIdentifier = CultureInfo.GetCultureInfo((short)managedShellLayout.HKL);
            }
            catch (Exception ex)
            {
                ShellLogger.Error($"Error getting locale identifier: {ex.Message}");
            }
        }

        private void StartWatch()
        {
            SetLocaleIdentifier();
            
            layoutWatch.Start();

            Visibility = Visibility.Visible;
        }

        private void JapaneseImeAdd()
        {
            if (!InputLanguageDockPanel.Children.OfType<JapaneseIme>().Any())
            {
                InputLanguageDockPanel.Children.Add(new JapaneseIme());
            }
        }

        private void JapaneseImeRemove()
        {
            if (InputLanguageDockPanel.Children.OfType<JapaneseIme>().FirstOrDefault() is JapaneseIme control)
            {
                InputLanguageDockPanel.Children.Remove(control);
            }
        }

        private void LayoutWatchTick(object sender, EventArgs args)
        {
            SetLocaleIdentifier();

            bool isJapanese = LocaleIdentifier?.TwoLetterISOLanguageName == "ja";

            if (!isJapanese && _isJapanese == false)
            {
                // Nothing to change. This runs several times a second.
                return;
            }

            _isJapanese = isJapanese;

            if (isJapanese)
            {
                JapaneseImeAdd();
                InputLanguageText.Visibility = WinForms.InputLanguage.InstalledInputLanguages.Count == 1 ? Visibility.Collapsed : Visibility.Visible;
            }
            else
            {
                JapaneseImeRemove();
                InputLanguageText.Visibility = Visibility.Visible;
            }
        }

        private void StopWatch()
        {
            layoutWatch.Stop();

            Visibility = Visibility.Collapsed;
        }

        private void Settings_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.ShowInputLanguage))
            {
                if (Settings.Instance.ShowInputLanguage)
                {
                    StartWatch();
                }
                else
                {
                    StopWatch();
                }
            }
            else if (e.PropertyName is nameof(Settings.TaskbarScale) or nameof(Settings.Theme))
            {
                // A new theme is not in use yet
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => TextScaler.Update(this)));
            }
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (!_isLoaded)
            {
                Initialize();

                _isLoaded = true;
            }
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e)
        {
            StopWatch();
            
            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;

            _isLoaded = false;
        }

        private void ShowLanguageMenu()
        {
            var menu = new ContextMenu();

            foreach (WinForms.InputLanguage lang in WinForms.InputLanguage.InstalledInputLanguages)
            {
                string code = lang.Culture.TwoLetterISOLanguageName.ToUpperInvariant();
                string displayName = lang.Culture.DisplayName;
                bool multiLayout = false;

                foreach (WinForms.InputLanguage nestedLang in WinForms.InputLanguage.InstalledInputLanguages)
                {
                    if (nestedLang.Culture.DisplayName == lang.Culture.DisplayName && nestedLang.LayoutName != lang.LayoutName)
                    {
                        multiLayout = true;
                        break;
                    }
                }

                if (multiLayout)
                {
                    displayName = string.Format((string)FindResource("input_switcher_item_format"), lang.Culture.DisplayName, lang.LayoutName);
                }

                var item = new MenuItem
                {
                    Header = new InputLanguageMenuItem(code, displayName),
                    Tag = lang,
                    IsCheckable = true,
                    IsChecked = lang.Equals(WinForms.InputLanguage.CurrentInputLanguage)
                };

                item.Click += (s, e) =>
                {
                    WinForms.InputLanguage.CurrentInputLanguage = (WinForms.InputLanguage)((MenuItem)s).Tag;
                };

                menu.Items.Add(item);
            }

            menu.Closed += (sender, e) =>
            {
                Host?.RemoveOpenMenu();
            };

            menu.PlacementTarget = InputLanguageButton;
            Host?.AddOpenMenu();
            menu.IsOpen = true;
        }

        private void InputLanguageButton_Click(object sender, RoutedEventArgs e)
        {
            ShowLanguageMenu();
        }
    }
}