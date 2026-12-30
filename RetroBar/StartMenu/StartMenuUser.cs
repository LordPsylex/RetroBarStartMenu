using ManagedShell.Common.Logging;
using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static RetroBar.Utilities.ThemeResources;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Gets the name and picture of the signed-in user.
    /// </summary>
    internal static class StartMenuUser
    {
        private const int NameDisplay = 3;

        [DllImport("secur32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool GetUserNameExW(int nameFormat, StringBuilder userName, ref uint userNameSize);

        public static string GetDisplayName()
        {
            try
            {
                uint size = 256;
                StringBuilder name = new StringBuilder((int)size);

                if (GetUserNameExW(NameDisplay, name, ref size) && name.Length > 0)
                {
                    return name.ToString();
                }
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuUser: Unable to get display name: {e.Message}");
            }

            // Local accounts often have no display name
            return Environment.UserName;
        }

        #region Custom picture
        private static readonly string[] _pictureExtensions = [".gif", ".png", ".jpg", ".jpeg", ".bmp"];

        /// <summary>
        /// Windows only keeps still pictures, so a picture chosen in RetroBar is a file next to the RetroBar settings.
        /// </summary>
        private static string CustomPicturePath => _pictureExtensions.Select(GetCustomPicturePath).FirstOrDefault(File.Exists);

        public static bool HasCustomPicture => CustomPicturePath != null;

        public static StartMenuPicture GetCustomPicture()
        {
            string path = CustomPicturePath;
            return path == null ? null : StartMenuPicture.Load(path);
        }

        /// <summary>
        /// Copies the picture, so that it stays when the original is moved or deleted.
        /// </summary>
        private static bool SetCustomPicture(string path)
        {
            try
            {
                string newPath = GetCustomPicturePath(Path.GetExtension(path).ToLowerInvariant());

                if (string.Equals(path, newPath, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(newPath));
                string temporaryPath = newPath + ".new";
                File.Copy(path, temporaryPath, true);
                File.SetAttributes(temporaryPath, FileAttributes.Normal);
                RemoveCustomPicture();
                File.Move(temporaryPath, newPath, true);
                return true;
            }
            catch (Exception e)
            {
                ShellLogger.Error($"StartMenuUser: Unable to save the picture: {e.Message}");
                return false;
            }
        }

        private static void RemoveCustomPicture()
        {
            foreach (string extension in _pictureExtensions)
            {
                try
                {
                    File.Delete(GetCustomPicturePath(extension));
                }
                catch (Exception e)
                {
                    ShellLogger.Warning($"StartMenuUser: Unable to remove the picture: {e.Message}");
                }
            }
        }

        /// <summary>
        /// Raised on the UI thread after the user chose another picture.
        /// </summary>
        public static event EventHandler PictureChanged;

        /// <summary>
        /// Asks for a picture, and uses it. Call from the UI thread only.
        /// </summary>
        public static async Task ChoosePicture(Window owner)
        {
            string title = GetText("start_menu_change_picture");
            Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = title,
                Filter = $"{GetText("start_menu_pictures_filter")}|*.gif;*.png;*.jpg;*.jpeg;*.bmp"
            };

            if ((owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) != true)
            {
                return;
            }

            string path = dialog.FileName;

            // Make sure that it works before replacing the current one
            if (await Task.Run(() => StartMenuPicture.Load(path) != null && SetCustomPicture(path)))
            {
                PictureChanged?.Invoke(null, EventArgs.Empty);
            }
            else
            {
                MessageBox.Show(GetText("start_menu_picture_error"), title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// Goes back to the picture from Windows.
        /// </summary>
        public static void ResetPicture()
        {
            RemoveCustomPicture();
            PictureChanged?.Invoke(null, EventArgs.Empty);
        }

        private static string GetCustomPicturePath(string extension)
        {
            return ("UserPicture" + extension).InLocalAppData();
        }
        #endregion

        public static ImageSource GetPicture()
        {
            try
            {
                string path = GetPicturePath();

                if (path == null)
                {
                    return null;
                }

                BitmapImage picture = new BitmapImage();
                picture.BeginInit();
                picture.UriSource = new Uri(path, UriKind.Absolute);
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                picture.DecodePixelWidth = 96;
                picture.EndInit();
                picture.Freeze();
                return picture;
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuUser: Unable to load account picture: {e.Message}");
                return null;
            }
        }

        private static string GetPicturePath()
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            string sid = identity.User?.Value;

            using (RegistryKey key = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\{sid}", false))
            {
                foreach (string valueName in new[] { "Image96", "Image192", "Image64", "Image48" })
                {
                    if (key?.GetValue(valueName) is string path && File.Exists(path))
                    {
                        return path;
                    }
                }
            }

            string defaultPicture = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\User Account Pictures\user.png");
            return File.Exists(defaultPicture) ? defaultPicture : null;
        }
    }
}
