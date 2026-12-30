using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using RetroBar.Controls;
using RetroBar.Utilities;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace RetroBar.Calendar
{
    /// <summary>
    /// Shows a month and a clock with hands, in the look of the theme.
    /// </summary>
    public partial class CalendarWindow : TaskbarPopup
    {
        private const int DaysInWeek = 7;
        private const int ShownDays = 6 * DaysInWeek;

        private readonly DispatcherTimer _timer = new DispatcherTimer();
        private readonly CultureInfo _culture = Clock.GetUserCulture();
        private DateTime _today;
        // Any day in the month that is shown
        private DateTime _month;

        private CalendarWindow(Taskbar taskbar, FrameworkElement clock) : base(taskbar, clock)
        {
            InitializeComponent();
            ApplyTheme();
            SetLook();
            AddMarks();
            AddDays();
            ShowTime();
            _timer.Tick += (sender, e) => ShowTime();
        }

        /// <summary>
        /// Opens the calendar next to the clock, or closes it if it is open.
        /// </summary>
        public static void Toggle(Taskbar taskbar, FrameworkElement clock)
        {
            if (!CloseIfOpen(typeof(CalendarWindow)))
            {
                new CalendarWindow(taskbar, clock).Open();
            }
        }

        #region Look
        private void SetLook()
        {
            if (IsAero)
            {
                SetFrame("PopupGlassFrame");
                Gap = 6;
                SetResourceReference(BackgroundProperty, SystemColors.WindowBrushKey);
                txtDate.FontSize = 13;
                txtDate.FontWeight = FontWeights.Normal;
                Footer.Margin = new Thickness(0);
                Footer.Background = GetBrush("#f1f5fb");
                SetColors("#003399", "#1e3c78", "#ccd9ea", "#0066cc", "#fdfeff", "#9fb4c8", "#3c5a78", "#1b2a3a", "#3c78c8");
                Rim.StrokeThickness = 5;
                return;
            }

            SetFrame("PopupRaisedFrame");
            bool isXp = ControlStyle.StartsWith("Luna") || ControlStyle.StartsWith("Royale");
            CalendarBox.Template = TimeBox.Template = (ControlTemplate)FindResource(isXp ? "LineBox" : "SunkenBox");

            if (isXp)
            {
                SetColors(SystemColors.ControlTextBrushKey, SystemColors.HighlightBrushKey, SystemColors.ControlDarkBrushKey, "#0046d5",
                    "#fbfbf6", SystemColors.ControlDarkBrushKey, "#008080", "#0a4a8a", "#7f7f7f");
                return;
            }

            // Lines have to be lighter than a dark background, and darker than a light one
            object line = ThemedControls.IsDark(FindResource(SystemColors.ControlBrushKey)) ? SystemColors.ControlLightLightBrushKey : SystemColors.ControlDarkBrushKey;
            SetColors(SystemColors.ControlTextBrushKey, SystemColors.WindowTextBrushKey, line, SystemColors.HotTrackBrushKey,
                SystemColors.WindowBrushKey, line, SystemColors.GrayTextBrushKey, SystemColors.WindowTextBrushKey,
                HasOwnColors ? SystemColors.HotTrackBrushKey : "#c02a1a");
        }

        /// <summary>
        /// Sets the colors, each as text or the key of a system color.
        /// </summary>
        private void SetColors(object date, object weekDay, object line, object link, object face, object rim, object mark, object hand, object secondHand)
        {
            Resources["CalendarDate"] = GetBrush(date);
            Resources["CalendarWeekDay"] = GetBrush(weekDay);
            Resources["CalendarLine"] = GetBrush(line);
            Resources["CalendarLink"] = GetBrush(link);
            Resources["CalendarFace"] = GetBrush(face);
            Resources["CalendarRim"] = GetBrush(rim);
            Resources["CalendarMark"] = GetBrush(mark);
            Resources["CalendarHand"] = GetBrush(hand);
            Resources["CalendarSecondHand"] = GetBrush(secondHand);
        }

        private Brush GetBrush(object color)
        {
            return color is string text ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(text)) : (Brush)FindResource(color);
        }

        /// <summary>
        /// Adds a dot for each hour.
        /// </summary>
        private void AddMarks()
        {
            const double distance = 48;
            double middle = Face.Width / 2;

            for (int hour = 0; hour < 12; hour++)
            {
                double size = hour % 3 == 0 ? 4 : 2.8;
                double angle = hour * Math.PI / 6;
                Ellipse mark = new Ellipse { Width = size, Height = size };
                mark.SetResourceReference(Shape.FillProperty, "CalendarMark");
                Canvas.SetLeft(mark, middle + (distance * Math.Sin(angle)) - (size / 2));
                Canvas.SetTop(mark, middle - (distance * Math.Cos(angle)) - (size / 2));
                Marks.Children.Add(mark);
            }
        }

        private void AddDays()
        {
            DateTimeFormatInfo format = _culture.DateTimeFormat;

            for (int i = 0; i < DaysInWeek; i++)
            {
                TextBlock name = CreateText(format.ShortestDayNames[((int)format.FirstDayOfWeek + i) % DaysInWeek]);
                name.SetResourceReference(TextBlock.ForegroundProperty, "CalendarWeekDay");
                WeekDays.Children.Add(name);
            }

            for (int i = 0; i < ShownDays; i++)
            {
                Days.Children.Add(new Border { Child = CreateText(string.Empty) });
            }
        }

        private static TextBlock CreateText(string text)
        {
            return new TextBlock { Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
        #endregion

        #region Time
        private void ShowTime()
        {
            DateTime now = DateTime.Now;

            if (now.Date != _today)
            {
                _today = now.Date;
                txtDate.Text = now.ToString("D", _culture);
                Title = txtDate.Text;
                ShowMonth(_today);
            }

            txtTime.Text = now.ToString("T", _culture);
            HourHand.Angle = (now.Hour % 12 * 30) + (now.Minute / 2.0);
            MinuteHand.Angle = (now.Minute * 6) + (now.Second / 10.0);
            SecondHand.Angle = now.Second * 6;

            // Next update is right after the next second begins
            _timer.Interval = TimeSpan.FromMilliseconds(1005 - now.Millisecond);
        }

        private void ShowMonth(DateTime month)
        {
            // Not all languages use the same calendar
            DateTimeFormatInfo format = _culture.DateTimeFormat;
            System.Globalization.Calendar calendar = format.Calendar;
            DateTime first = calendar.AddDays(month, 1 - calendar.GetDayOfMonth(month));
            int daysBefore = ((int)calendar.GetDayOfWeek(first) - (int)format.FirstDayOfWeek + DaysInWeek) % DaysInWeek;
            int shownMonth = calendar.GetMonth(first);

            _month = month;
            txtMonth.Text = first.ToString("Y", _culture);

            for (int i = 0; i < ShownDays; i++)
            {
                DateTime day = first.AddDays(i - daysBefore);
                Border cell = (Border)Days.Children[i];
                TextBlock text = (TextBlock)cell.Child;
                bool isToday = day == _today;

                text.Text = calendar.GetDayOfMonth(day).ToString(_culture);
                text.SetResourceReference(TextBlock.ForegroundProperty,
                    isToday && !IsAero ? SystemColors.HighlightTextBrushKey : calendar.GetMonth(day) == shownMonth ? SystemColors.WindowTextBrushKey : SystemColors.GrayTextBrushKey);

                if (!isToday)
                {
                    cell.Background = null;
                    cell.BorderThickness = new Thickness(0);
                }
                else if (IsAero)
                {
                    cell.Background = GetBrush("#d6ebfc");
                    cell.BorderBrush = GetBrush("#66a7e8");
                    cell.BorderThickness = new Thickness(1);
                    cell.CornerRadius = new CornerRadius(2);
                }
                else
                {
                    cell.SetResourceReference(Border.BackgroundProperty, SystemColors.HighlightBrushKey);
                }
            }
        }

        private void MoveMonth(int months)
        {
            try
            {
                ShowMonth(_culture.DateTimeFormat.Calendar.AddMonths(_month, months));
            }
            catch (ArgumentException e)
            {
                // The calendar has no more months
                ShellLogger.Debug($"CalendarWindow: Unable to change the month: {e.Message}");
            }
        }
        #endregion

        #region Events
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _timer.Start();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            _timer.Stop();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);

            switch (e.Key)
            {
                case Key.PageUp:
                    MoveMonth(-1);
                    break;
                case Key.PageDown:
                    MoveMonth(1);
                    break;
                case Key.Home:
                    ShowMonth(_today);
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }

        private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            MoveMonth(e.Delta > 0 ? -1 : 1);
            e.Handled = true;
        }

        private void PreviousMonth_OnClick(object sender, RoutedEventArgs e)
        {
            MoveMonth(-1);
        }

        private void NextMonth_OnClick(object sender, RoutedEventArgs e)
        {
            MoveMonth(1);
        }

        private void Month_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            ShowMonth(_today);
        }

        private void Settings_OnClick(object sender, RoutedEventArgs e)
        {
            CloseOnce();
            ShellHelper.StartProcess("timedate.cpl");
        }
        #endregion
    }
}
