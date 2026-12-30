using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Quclip.Recording
{
    /// <summary>
    /// Records the primary screen through an ffmpeg child process (ddagrab, with gdigrab fallback).
    /// Frames are scaled to the chosen max height (720/1080, never upscaled) and encoded to H.264
    /// inside a temporary Matroska file.
    /// </summary>
    public sealed class ScreenRecorder : IDisposable
    {
        private readonly int _fps;
        private readonly int _targetHeight;

        private Process _proc;
        private readonly StringBuilder _stderr = new StringBuilder();

        public ScreenRecorder(int fps, int targetHeight)
        {
            _fps = (fps == 60) ? 60 : 30;
            _targetHeight = (targetHeight == 720) ? 720 : 1080;
        }

        public string Mode { get; private set; }
        public DateTime StartedAt { get; private set; }
        public bool HasExited { get { var p = _proc; return p == null || SafeHasExited(p); } }
        public string LastError { get { lock (_stderr) return _stderr.ToString().Trim(); } }

        public void Start(string outputPath)
        {
            if (!Ffmpeg.Exists)
                throw new FileNotFoundException("ffmpeg.exe was not found next to quclip.exe.");

            string scale = "scale=-2:'min(ih," + _targetHeight + ")':flags=bicubic";
            string gop = " -g " + (_fps * 2) + " ";

            string dda = "-hide_banner -loglevel error -y -nostats " +
                         "-f lavfi -i \"ddagrab=output_idx=0:framerate=" + _fps + ",hwdownload,format=bgra," + scale + "\" " +
                         "-an -c:v libx264 -preset ultrafast -crf 20 -pix_fmt yuv420p" + gop +
                         "-f matroska " + Ffmpeg.Quote(outputPath);

            if (TryStart(dda, "ddagrab")) return;

            string gdi = "-hide_banner -loglevel error -y -nostats " +
                         "-f gdigrab -framerate " + _fps + " -draw_mouse 1 -i desktop " +
                         "-an -vf \"" + scale + "\" -c:v libx264 -preset ultrafast -crf 20 -pix_fmt yuv420p" + gop +
                         "-f matroska " + Ffmpeg.Quote(outputPath);

            if (TryStart(gdi, "gdigrab")) return;

            throw new InvalidOperationException("Could not start screen capture. " + LastError);
        }

        private bool TryStart(string args, string mode)
        {
            var proc = new Process
            {
                StartInfo = new ProcessStartInfo(Ffmpeg.ExePath, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    StandardErrorEncoding = Encoding.UTF8,
                }
            };

            lock (_stderr) _stderr.Clear();
            proc.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (_stderr) _stderr.AppendLine(e.Data); };
            proc.OutputDataReceived += (s, e) => { };

            proc.Start();
            StartedAt = DateTime.Now;
            proc.BeginErrorReadLine();
            proc.BeginOutputReadLine();

            // ddagrab/gdigrab either fail almost immediately or keep running.
            if (proc.WaitForExit(450))
            {
                string err = LastError;
                proc.Dispose();
                lock (_stderr) { _stderr.Clear(); _stderr.Append(err); }
                return false;
            }

            _proc = proc;
            Mode = mode;
            return true;
        }

        /// <summary>Gracefully stops ffmpeg ('q' on stdin), killing it if it does not exit in time.</summary>
        public async Task StopAsync()
        {
            var p = _proc;
            if (p == null) return;
            _proc = null;

            await Task.Run(() =>
            {
                try
                {
                    if (!SafeHasExited(p))
                    {
                        p.StandardInput.Write("q");
                        p.StandardInput.Flush();
                        p.StandardInput.Close();
                    }
                }
                catch { }

                bool exited = false;
                try { exited = p.WaitForExit(10000); } catch { }
                if (!exited)
                {
                    try { p.Kill(); } catch { }
                    try { p.WaitForExit(2000); } catch { }
                }
                try { p.Dispose(); } catch { }
            });
        }

        public void Dispose()
        {
            var p = _proc;
            _proc = null;
            if (p == null) return;
            try { if (!SafeHasExited(p)) p.Kill(); } catch { }
            try { p.Dispose(); } catch { }
        }

        private static bool SafeHasExited(Process p)
        {
            try { return p.HasExited; } catch { return true; }
        }
    }
}
