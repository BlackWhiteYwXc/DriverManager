using System;
using System.Runtime.CompilerServices;
using HardwareHub;

namespace HardwareHubInstaller
{
    internal static class InstallerStartup
    {
        [STAThread]
        private static void Main()
        {
            StartupCard.Start(forSetup: true);
            try { RunInstaller(); }
            finally { StartupCard.Dismiss(); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunInstaller() => App.Main();
    }
}
