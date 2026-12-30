using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static RetroBar.Utilities.ThemeResources;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// The user picture, which can be an animated GIF.
    /// </summary>
    public partial class StartMenuWindow
    {
        private StartMenuPicture _picture;
        private DispatcherTimer _pictureTimer;
        private int _pictureFrame;

        private async Task LoadPicture()
        {
            StartMenuPicture custom = await Task.Run(() => StartMenuUser.GetCustomPicture());
            ImageSource windows = custom == null ? await Task.Run(() => StartMenuUser.GetPicture()) : null;

            StopPicture();
            _picture = custom;
            SetPictureSource(custom?.Frames[0] ?? windows);

            if (IsOpen && Opacity > 0)
            {
                StartPicture();
            }
        }

        private void SetPictureSource(ImageSource source)
        {
            UserPicture.Source = source;
            VistaUserPicture.Source = source;
            UserPictureFrame.Visibility = source == null ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// Plays the picture if it is animated. Only needed while the menu is open.
        /// </summary>
        private void StartPicture()
        {
            if (_picture == null || _picture.Frames.Count < 2 || _pictureTimer != null)
            {
                return;
            }

            _pictureFrame = 0;
            _pictureTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(_picture.Delays[0]) };
            _pictureTimer.Tick += PictureTimer_Tick;
            _pictureTimer.Start();
        }

        private void StopPicture()
        {
            if (_pictureTimer == null)
            {
                return;
            }

            _pictureTimer.Stop();
            _pictureTimer.Tick -= PictureTimer_Tick;
            _pictureTimer = null;
            // The menu slides out with the first frame
            SetPictureSource(_picture.Frames[0]);
        }

        private void PictureTimer_Tick(object sender, EventArgs e)
        {
            _pictureFrame = (_pictureFrame + 1) % _picture.Frames.Count;
            _pictureTimer.Interval = TimeSpan.FromMilliseconds(_picture.Delays[_pictureFrame]);
            SetPictureSource(_picture.Frames[_pictureFrame]);
        }

        private void UserPicture_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            CloseLevelsAfter(0);

            ContextMenu menu = CreateContextMenu((UIElement)sender);
            SetTextRendering(menu);

            MenuItem change = new MenuItem { Header = GetText("start_menu_change_picture") };
            change.Click += (clicked, args) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ChangePicture));
            menu.Items.Add(change);

            MenuItem reset = new MenuItem { Header = GetText("start_menu_reset_picture"), IsEnabled = StartMenuUser.HasCustomPicture };
            reset.Click += (clicked, args) => StartMenuUser.ResetPicture();
            menu.Items.Add(reset);

            menu.IsOpen = true;
        }

        private async void ChangePicture()
        {
            HideMenu();
            await StartMenuUser.ChoosePicture(null);
        }

        private async void StartMenuUser_PictureChanged(object sender, EventArgs e)
        {
            await LoadPicture();
        }
    }
}
