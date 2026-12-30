using System;
using System.IO;

namespace Quclip.Recording
{
    internal static class Ffmpeg
    {
        private static string ResolveExePath()
        {
            string nextToApp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            if (File.Exists(nextToApp)) return nextToApp;

            // Fallback: next to the assembly (e.g. when the library is hosted elsewhere).
            try
            {
                string assemblyDir = Path.GetDirectoryName(typeof(Ffmpeg).Assembly.Location);
                if (!string.IsNullOrEmpty(assemblyDir))
                {
                    string nextToAssembly = Path.Combine(assemblyDir, "ffmpeg.exe");
                    if (File.Exists(nextToAssembly)) return nextToAssembly;
                }
            }
            catch { }

            return nextToApp;
        }

        public static string ExePath
        {
            get { return ResolveExePath(); }
        }

        public static bool Exists
        {
            get { return File.Exists(ExePath); }
        }

        public static string Quote(string arg)
        {
            return "\"" + arg + "\"";
        }
    }
}
