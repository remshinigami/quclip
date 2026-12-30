using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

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

        /// <summary>Runs ffmpeg to completion and returns exit code + stderr.</summary>
        public static async Task<(int ExitCode, string StdErr)> RunAsync(string args, int timeoutMs = 120000)
        {
            var psi = new ProcessStartInfo(ExePath, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
            };

            var sb = new StringBuilder();
            using (var p = new Process { StartInfo = psi })
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.OutputDataReceived += (s, e) => { };
                p.Start();
                p.BeginErrorReadLine();
                p.BeginOutputReadLine();
                try { p.StandardInput.Close(); } catch { }

                var exited = await Task.Run(() => p.WaitForExit(timeoutMs));
                if (!exited)
                {
                    try { p.Kill(); } catch { }
                    throw new TimeoutException("ffmpeg did not respond in time.");
                }
                p.WaitForExit(); // flush async readers
                lock (sb) return (p.ExitCode, sb.ToString());
            }
        }
    }
}
