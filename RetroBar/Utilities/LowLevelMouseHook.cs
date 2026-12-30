using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using static ManagedShell.Interop.NativeMethods;

namespace RetroBar.Utilities
{
    // TODO: This should move to ManagedShell
    public class LowLevelMouseHook : IDisposable
    {
        [DllImport("user32.dll")]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProcDelegate callback, IntPtr hInstance, uint threadId);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr idHook, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        public delegate IntPtr LowLevelMouseProcDelegate(int code, IntPtr wParam, IntPtr lParam);

        const int WH_MOUSE_LL = 14;

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public int mouseData;
            public int flags;
            public int time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        public class LowLevelMouseEventArgs : HandledEventArgs
        {
            public WM Message;
            public MSLLHOOKSTRUCT HookStruct;
        }

        public event EventHandler<LowLevelMouseEventArgs> LowLevelMouseEvent;

        private IntPtr _hook = IntPtr.Zero;
        private readonly LowLevelMouseProcDelegate _hookDelegate;

        public LowLevelMouseHook() {
            _hookDelegate = MouseHookProc;
        }

        public bool Initialize()
        {
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _hookDelegate, GetModuleHandle(null), 0);

            return _hook != IntPtr.Zero;
        }

        private IntPtr MouseHookProc(int code, IntPtr wParam, IntPtr lParam)
        {
            // Every movement on the whole computer goes through here, and nothing needs that
            if (code >= 0 && LowLevelMouseEvent != null && (int)wParam != (int)WM.MOUSEMOVE)
            {
                LowLevelMouseEventArgs args = new LowLevelMouseEventArgs
                {
                    Message = (WM)(int)wParam,
                    HookStruct = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam)
                };

                LowLevelMouseEvent.Invoke(this, args);

                if (args.Handled)
                {
                    return (IntPtr)1;
                }
            }

            return CallNextHookEx(_hook, code, wParam, lParam);
        }

        public void Dispose()
        {
            if (_hook == IntPtr.Zero)
            {
                return;
            }

            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
