using ManagedShell.Common.Helpers;
using ManagedShell.Common.Logging;
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Finds the programs that Windows is set to use for the web and for e-mail.
    /// </summary>
    internal static class StartMenuDefaultApps
    {
        private const uint ASSOCF_NONE = 0;
        private const uint ASSOCF_IS_PROTOCOL = 0x1000;
        private const int ASSOCSTR_EXECUTABLE = 2;
        private const int ASSOCSTR_FRIENDLYAPPNAME = 4;
        private const int ASSOCSTR_APPID = 21;

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryStringW(uint flags, int str, string assoc, string extra, StringBuilder output, ref uint outputSize);

        public static StartMenuProgram GetBrowser() => GetForProtocol("http");

        public static StartMenuProgram GetMail() => GetForProtocol("mailto");

        private static StartMenuProgram GetForProtocol(string protocol)
        {
            try
            {
                string name = Query(ASSOCSTR_FRIENDLYAPPNAME, protocol);

                if (string.IsNullOrEmpty(name))
                {
                    return null;
                }

                string appId = EnvironmentHelper.IsWindows8OrBetter ? Query(ASSOCSTR_APPID, protocol) : null;

                if (appId != null && appId.Contains('!'))
                {
                    return new StartMenuProgram { Name = name, Path = StartMenuProgram.StoreAppPrefix + appId };
                }

                string executable = Query(ASSOCSTR_EXECUTABLE, protocol);

                // OpenWith.exe means that no default has been chosen
                if (string.IsNullOrEmpty(executable) || executable.EndsWith("OpenWith.exe", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                return new StartMenuProgram { Name = name, Path = executable };
            }
            catch (Exception e)
            {
                ShellLogger.Warning($"StartMenuDefaultApps: Unable to get the default app for {protocol}: {e.Message}");
                return null;
            }
        }

        private static string Query(int value, string protocol)
        {
            uint size = 1024;
            StringBuilder output = new StringBuilder((int)size);
            uint flags = EnvironmentHelper.IsWindows8OrBetter ? ASSOCF_IS_PROTOCOL : ASSOCF_NONE;

            return AssocQueryStringW(flags, value, protocol, "open", output, ref size) == 0 ? output.ToString() : null;
        }
    }
}
