using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using ManagedShell.Interop;
using RetroBar.Utilities;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// The things Windows can do with a program from its right-click menu.
    /// </summary>
    internal static class StartMenuShell
    {
        private const uint SHOP_FILEPATH = 0x2;
        private const int MK_LBUTTON = 0x1;
        private const int DROPEFFECT_COPY = 0x1;
        private const int DROPEFFECT_LINK = 0x4;

        private static readonly Guid ShellItemId = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
        private static readonly Guid DropTargetId = new Guid("00000122-0000-0000-C000-000000000046");
        private static readonly Guid DataObjectId = new Guid("0000010e-0000-0000-C000-000000000046");
        private static readonly Guid UIObjectHandler = new Guid("3981e225-f559-11d3-8e3a-00c04f6837d5");
        private static readonly Guid DataObjectHandler = new Guid("b8c0bd9f-ed24-455c-83e6-d5390c4fe8c4");

        [StructLayout(LayoutKind.Sequential)]
        private struct DropPoint
        {
            public int X;
            public int Y;
        }

        [ComImport]
        [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemHandlers
        {
            [PreserveSig]
            int BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [ComImport]
        [Guid("00000122-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellDropTarget
        {
            [PreserveSig]
            int DragEnter(System.Runtime.InteropServices.ComTypes.IDataObject data, int keyState, DropPoint point, ref int effect);

            [PreserveSig]
            int DragOver(int keyState, DropPoint point, ref int effect);

            [PreserveSig]
            int DragLeave();

            [PreserveSig]
            int Drop(System.Runtime.InteropServices.ComTypes.IDataObject data, int keyState, DropPoint point, ref int effect);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object item);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SHObjectProperties(IntPtr owner, uint objectType, string objectName, string propertyPage);

        #region Run
        public static void TroubleshootCompatibility(StartMenuProgram program)
        {
            (string target, _, _) = GetTarget(program.Path);
            ShellHelper.StartProcess(Path.Combine(Environment.SystemDirectory, "pcwrun.exe"), $"\"{target}\" ContextMenu");
        }

        public static void RunAsDifferentUser(StartMenuProgram program)
        {
            (string target, string arguments, string folder) = GetTarget(program.Path);
            ShellHelper.StartProcess(target, arguments, "runasuser", folder);
        }

        /// <summary>
        /// Gets the program that a shortcut starts. If that is not possible, gives back the shortcut itself.
        /// </summary>
        private static (string, string, string) GetTarget(string path)
        {
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return (path, "", "");
            }

            try
            {
                string target = "";
                string arguments = "";
                string folder = "";

                WithShortcut(path, shortcut =>
                {
                    target = GetValue(shortcut, "TargetPath");
                    arguments = GetValue(shortcut, "Arguments");
                    folder = GetValue(shortcut, "WorkingDirectory");
                });

                if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
                {
                    return (target, arguments, Environment.ExpandEnvironmentVariables(folder));
                }
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuShell: Unable to read {path}: {e.Message}");
            }

            return (path, "", "");
        }

        private static void WithShortcut(string path, Action<object> action)
        {
            object shell = null;
            object shortcut = null;

            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell", true);
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                action(shortcut);
            }
            finally
            {
                if (shortcut != null)
                {
                    Marshal.FinalReleaseComObject(shortcut);
                }
                if (shell != null)
                {
                    Marshal.FinalReleaseComObject(shell);
                }
            }
        }

        private static string GetValue(object shortcut, string name)
        {
            return shortcut.GetType().InvokeMember(name, BindingFlags.GetProperty, null, shortcut, null) as string ?? "";
        }
        #endregion

        #region Taskbar pins
        private static string TaskbarFolder => Environment.ExpandEnvironmentVariables(Settings.Instance.QuickLaunchPath);

        /// <summary>
        /// Gets the shortcut on the taskbar for this program, or null if it is not pinned there.
        /// </summary>
        public static string FindTaskbarPin(StartMenuProgram program)
        {
            try
            {
                string name = GetPinName(program);

                return Directory.Exists(TaskbarFolder)
                    ? Directory.EnumerateFiles(TaskbarFolder).FirstOrDefault(file => string.Equals(Path.GetFileNameWithoutExtension(file), name, StringComparison.OrdinalIgnoreCase))
                    : null;
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuShell: Unable to list the taskbar pins: {e.Message}");
                return null;
            }
        }

        public static void PinToTaskbar(StartMenuProgram program)
        {
            try
            {
                Directory.CreateDirectory(TaskbarFolder);
                string extension = program.IsStoreApp ? "" : Path.GetExtension(program.Path).ToLowerInvariant();
                string name = GetPinName(program);

                if (extension is ".lnk" or ".url" or ".appref-ms")
                {
                    File.Copy(program.Path, Path.Combine(TaskbarFolder, name + extension), true);
                }
                else
                {
                    string target = program.IsStoreApp ? program.IconPath : program.Path;

                    WithShortcut(Path.Combine(TaskbarFolder, name + ".lnk"), shortcut =>
                    {
                        Type type = shortcut.GetType();
                        type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
                        type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                    });
                }

                // Otherwise the pin would not show
                Settings.Instance.ShowQuickLaunch = true;
            }
            catch (Exception e)
            {
                ShellLogger.Error($"StartMenuShell: Unable to pin {program.Name} to the taskbar: {e.Message}");
            }
        }

        private static string GetPinName(StartMenuProgram program)
        {
            return program.IsStoreApp
                ? string.Concat(program.Name.Split(Path.GetInvalidFileNameChars()))
                : Path.GetFileNameWithoutExtension(program.Path);
        }
        #endregion

        #region Files
        public static void CopyPath(string path)
        {
            SetClipboard(new DataObject(DataFormats.UnicodeText, $"\"{path}\""));
        }

        public static void CopyFile(string path)
        {
            DataObject data = new DataObject();
            data.SetFileDropList(new StringCollection { path });
            SetClipboard(data);
        }

        private static void SetClipboard(DataObject data)
        {
            try
            {
                Clipboard.SetDataObject(data, true);
            }
            catch (Exception e)
            {
                // Another program can be using it
                ShellLogger.Warning($"StartMenuShell: Unable to use the clipboard: {e.Message}");
            }
        }

        public static void ShowPreviousVersions(string path)
        {
            SHObjectProperties(IntPtr.Zero, SHOP_FILEPATH, path, "Previous Versions");
        }

        /// <summary>
        /// Renames a file, and returns whether that worked. Windows asks for permission if the shortcut is for all users.
        /// </summary>
        public static bool Rename(string path, string newPath)
        {
            NativeMethods.SHFILEOPSTRUCT operation = new NativeMethods.SHFILEOPSTRUCT
            {
                wFunc = NativeMethods.FileOperationType.FO_RENAME,
                pFrom = path + '\0' + '\0',
                pTo = newPath + '\0' + '\0',
                fFlags = NativeMethods.FileOperationFlags.FOF_ALLOWUNDO
            };

            return NativeMethods.SHFileOperation(ref operation) == 0 && !operation.fAnyOperationsAborted && File.Exists(newPath);
        }
        #endregion

        #region Send To
        /// <summary>
        /// Gets the places in the Send To menu of Windows, and removable drives.
        /// </summary>
        public static List<(string Name, string Path)> GetSendToTargets()
        {
            List<(string Name, string Path)> targets = [];

            try
            {
                string folder = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);

                foreach (FileSystemInfo info in new DirectoryInfo(folder).EnumerateFileSystemInfos().Where(info => (info.Attributes & FileAttributes.Hidden) == 0))
                {
                    targets.Add((StartMenuPrograms.GetDisplayName(info.FullName, info is DirectoryInfo), info.FullName));
                }

                targets = targets.OrderBy(target => target.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

                foreach (DriveInfo drive in DriveInfo.GetDrives().Where(drive => drive.DriveType == DriveType.Removable))
                {
                    targets.Add((StartMenuPrograms.GetDisplayName(drive.Name, true), drive.Name));
                }
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuShell: Unable to list the Send To menu: {e.Message}");
            }

            return targets;
        }

        /// <summary>
        /// Drops the file on the target, which is what the Send To menu of Windows does too.
        /// </summary>
        public static void SendTo(string path, string target)
        {
            try
            {
                IShellDropTarget dropTarget = (IShellDropTarget)GetHandler(target, UIObjectHandler, DropTargetId);
                System.Runtime.InteropServices.ComTypes.IDataObject data = (System.Runtime.InteropServices.ComTypes.IDataObject)GetHandler(path, DataObjectHandler, DataObjectId);

                // Moving is left out, because that would take the program out of the Start menu
                const int allowed = DROPEFFECT_COPY | DROPEFFECT_LINK;
                int effect = allowed;
                Marshal.ThrowExceptionForHR(dropTarget.DragEnter(data, MK_LBUTTON, default, ref effect));

                if (effect == 0)
                {
                    dropTarget.DragLeave();
                    return;
                }

                effect = allowed;
                Marshal.ThrowExceptionForHR(dropTarget.Drop(data, MK_LBUTTON, default, ref effect));
            }
            catch (Exception e)
            {
                ShellLogger.Error($"StartMenuShell: Unable to send {path} to {target}: {e.Message}");
            }
        }

        private static object GetHandler(string path, Guid handler, Guid interfaceId)
        {
            Guid shellItemId = ShellItemId;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref shellItemId, out object item);
            Marshal.ThrowExceptionForHR(((IShellItemHandlers)item).BindToHandler(IntPtr.Zero, ref handler, ref interfaceId, out object result));
            return result;
        }
        #endregion
    }
}
