using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace InzoneDeck.Win
{
    /// <summary>
    /// Closes and starts INZONE Hub. Closing goes through the Restart Manager, the part of Windows that
    /// installers use to close a program: it asks the way Windows does at sign-out, so the program can
    /// tidy up or refuse.
    /// </summary>
    static class HubProcess
    {
        public const string Name = "INZONEHub";
        const int ExitTimeoutMs = 10000;

        public static void Restart()
        {
            string path = null;
            foreach (var process in Process.GetProcessesByName(Name))
                using (process)
                {
                    path = process.MainModule.FileName;
                    bool hasWindow = process.MainWindowHandle != IntPtr.Zero;
                    if (AskToClose(process) || process.WaitForExit(0)) continue;
                    // With its window open it may be in the middle of something, such as a firmware update.
                    if (hasWindow) throw new InvalidOperationException("INZONE Hub did not agree to close.");
                    Log.Info("INZONE Hub did not close from the notification area, ending it");
                    process.Kill();
                    if (!process.WaitForExit(ExitTimeoutMs)) throw new InvalidOperationException("INZONE Hub is still running.");
                }

            path = path ?? InstalledPath() ?? throw new FileNotFoundException("INZONE Hub was not found.");
            // Through Explorer, so that it does not become part of Stream Deck and end together with it.
            using (Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false })) { }
        }

        static string InstalledPath() =>
            new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
                .Select(f => Path.Combine(Environment.GetFolderPath(f), "Sony", "INZONE Hub", Name + ".exe")).FirstOrDefault(File.Exists);

        static bool AskToClose(Process process)
        {
            Check(RmStartSession(out uint session, 0, new StringBuilder(SessionKeyLength + 1)));
            try
            {
                long started = process.StartTime.ToFileTimeUtc();
                var target = new UniqueProcess
                {
                    Id = process.Id,
                    Started = new System.Runtime.InteropServices.ComTypes.FILETIME { dwLowDateTime = (int)started, dwHighDateTime = (int)(started >> 32) },
                };
                Check(RmRegisterResources(session, 0, null, 1, new[] { target }, 0, null));
                int result = RmShutdown(session, 0, IntPtr.Zero);
                if (result != 0) Log.Info($"INZONE Hub was asked to close, Windows answered {result}");
                return result == 0 && process.WaitForExit(ExitTimeoutMs);
            }
            finally { RmEndSession(session); }
        }

        static void Check(int error)
        {
            if (error != 0) throw new Win32Exception(error);
        }

        const int SessionKeyLength = 32;

        [StructLayout(LayoutKind.Sequential)]
        struct UniqueProcess
        {
            public int Id;
            public System.Runtime.InteropServices.ComTypes.FILETIME Started;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmStartSession(out uint session, int flags, StringBuilder key);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmRegisterResources(uint session, uint fileCount, string[] files, uint processCount, [In] UniqueProcess[] processes, uint serviceCount, string[] services);

        [DllImport("rstrtmgr.dll")]
        static extern int RmShutdown(uint session, uint flags, IntPtr progress);

        [DllImport("rstrtmgr.dll")]
        static extern int RmEndSession(uint session);
    }
}
