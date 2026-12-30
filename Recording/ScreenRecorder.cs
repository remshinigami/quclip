using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Quclip.Recording
{
    /// <summary>
    /// Records the primary screen through a single ffmpeg child process (ddagrab, with gdigrab fallback).
    /// Frames are scaled to the chosen max height (720/1080, never upscaled), encoded to H.264 and muxed
    /// live with the PCM audio arriving on a named pipe into an MP4 file. When recording stops, ffmpeg
    /// writes the MP4 index and exits, leaving a finished file that only needs to be moved.
    /// </summary>
    public sealed class ScreenRecorder : IDisposable
    {
        private readonly int _fps;
        private readonly int _targetHeight;
        private readonly bool _segmented;
        private readonly int _segmentSeconds;
        private readonly string _segmentDirectory;
        private readonly string _segmentListPath;
        private readonly string _segmentPattern;

        private Process _proc;
        private readonly StringBuilder _stderr = new StringBuilder();

        public ScreenRecorder(int fps, int targetHeight)
        {
            _fps = (fps == 60) ? 60 : 30;
            _targetHeight = (targetHeight == 720) ? 720 : 1080;
        }

        /// <summary>
        /// Segment mode: writes short MPEG-TS files (and a CSV list) instead of one MP4, for the
        /// always-on rolling buffer. Keyframes are forced every <paramref name="segmentSeconds"/>.
        /// </summary>
        public ScreenRecorder(int fps, int targetHeight, string segmentDirectory, int segmentSeconds = 2)
            : this(fps, targetHeight)
        {
            if (string.IsNullOrEmpty(segmentDirectory))
                throw new ArgumentException("segmentDirectory is required.");
            _segmented = true;
            _segmentSeconds = segmentSeconds < 1 ? 1 : segmentSeconds;
            _segmentDirectory = segmentDirectory;
            _segmentListPath = Path.Combine(segmentDirectory, "segments.csv");
            _segmentPattern = Path.Combine(segmentDirectory, "seg_%05d.ts");
        }

        public string Mode { get; private set; }
        public bool HasExited { get { var p = _proc; return p == null || SafeHasExited(p); } }
        public string LastError { get { lock (_stderr) return _stderr.ToString().Trim(); } }

        /// <summary>
        /// Starts recording into <paramref name="outputPath"/>. When <paramref name="audioPipeName"/> is set,
        /// ffmpeg reads 48 kHz stereo float PCM from \\.\pipe\&lt;audioPipeName&gt; as its second input.
        /// If ddagrab fails to start, <paramref name="renewAudioPipe"/> (when provided) supplies a fresh
        /// pipe name for the gdigrab attempt.
        /// </summary>
        public void Start(string outputPath, string audioPipeName = null, Func<string> renewAudioPipe = null)
        {
            if (!Ffmpeg.Exists)
                throw new FileNotFoundException("ffmpeg.exe was not found next to quclip.exe.");

            if (_segmented)
            {
                Directory.CreateDirectory(_segmentDirectory);
                outputPath = _segmentPattern;
            }

            string scale = "scale=-2:'min(ih," + _targetHeight + ")':flags=bicubic";

            string ddaInput = "-f lavfi -i \"ddagrab=output_idx=0:framerate=" + _fps +
                              ",hwdownload,format=bgra," + scale + "\"";
            if (TryStart(BuildArgs(outputPath, ddaInput, null, audioPipeName), "ddagrab")) return;

            if (_segmented) ClearSegmentFiles();

            string gdiPipe = audioPipeName;
            if (gdiPipe != null && renewAudioPipe != null)
            {
                try { gdiPipe = renewAudioPipe(); }
                catch { gdiPipe = null; }
            }

            string gdiInput = "-f gdigrab -framerate " + _fps + " -draw_mouse 1 -i desktop";
            if (TryStart(BuildArgs(outputPath, gdiInput, scale, gdiPipe), "gdigrab")) return;

            throw new InvalidOperationException("Could not start screen capture. " + LastError);
        }

        private void ClearSegmentFiles()
        {
            try
            {
                if (!Directory.Exists(_segmentDirectory)) return;
                foreach (var f in Directory.GetFiles(_segmentDirectory, "seg_*.ts")) { try { File.Delete(f); } catch { } }
                if (File.Exists(_segmentListPath)) { try { File.Delete(_segmentListPath); } catch { } }
            }
            catch { }
        }

        private string BuildArgs(string outputPath, string videoInput, string videoFilter, string audioPipeName)
        {
            var sb = new StringBuilder();
            sb.Append("-hide_banner -loglevel error -y -nostats ");
            sb.Append(videoInput).Append(" ");

            bool audio = !string.IsNullOrEmpty(audioPipeName);
            if (audio)
            {
                // analyzeduration 0 + probesize 32: otherwise ffmpeg probes the live pipe for 5 s
                // before muxing anything.
                sb.Append("-analyzeduration 0 -probesize 32 -f f32le -ar 48000 -ac 2 -i \\\\.\\pipe\\")
                  .Append(audioPipeName).Append(" ");
            }

            if (!string.IsNullOrEmpty(videoFilter))
                sb.Append("-vf ").Append(Ffmpeg.Quote(videoFilter)).Append(" ");

            if (audio)
                sb.Append("-map 0:v:0 -map 1:a:0 ");
            else
                sb.Append("-an ");

            sb.Append("-c:v libx264 -preset ultrafast -crf 20 -pix_fmt yuv420p -g ").Append(_fps * 2).Append(" ");
            if (_segmented)
            {
                sb.Append("-keyint_min ").Append(_fps * 2)
                  .Append(" -sc_threshold 0 -force_key_frames ")
                  .Append(Ffmpeg.Quote("expr:gte(t,n_forced*" + _segmentSeconds + ")")).Append(" ");
            }
            if (audio)
                sb.Append("-c:a aac -b:a 160k -ar 48000 ");

            if (_segmented)
            {
                sb.Append("-f segment -segment_time ").Append(_segmentSeconds)
                  .Append(" -segment_format mpegts -segment_list ")
                  .Append(Ffmpeg.Quote(_segmentListPath))
                  .Append(" -segment_list_type csv ")
                  .Append(Ffmpeg.Quote(outputPath));
            }
            else
            {
                // Plain (non-fragmented) MP4: ffmpeg writes the index when it exits on 'q', so the file
                // has full metadata and works everywhere; no faststart rewrite is needed.
                sb.Append("-f mp4 ").Append(Ffmpeg.Quote(outputPath));
            }
            return sb.ToString();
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
            proc.BeginErrorReadLine();
            proc.BeginOutputReadLine();

            // ddagrab/gdigrab either fail almost immediately or keep running.
            if (proc.WaitForExit(450))
            {
                proc.WaitForExit(); // flush asynchronous stderr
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
                try { exited = p.WaitForExit(8000); } catch { }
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
            try { p.WaitForExit(1500); } catch { }
            try { p.Dispose(); } catch { }
        }

        private static bool SafeHasExited(Process p)
        {
            try { return p.HasExited; } catch { return true; }
        }
    }
}
