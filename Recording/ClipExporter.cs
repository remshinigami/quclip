using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Quclip.Recording
{
    /// <summary>
    /// Muxes a list of MPEG-TS segments (already encoded, keyframe aligned) into a plain MP4 by
    /// streaming them into ffmpeg's stdin with stream copy: no re-encoding, and no intermediate
    /// joined file on disk.
    /// </summary>
    public static class ClipExporter
    {
        public static void ExportToMp4(IList<string> tsFiles, string outputPath)
        {
            if (tsFiles == null || tsFiles.Count == 0)
                throw new InvalidOperationException("No buffered video was captured.");
            if (!Ffmpeg.Exists)
                throw new FileNotFoundException("ffmpeg.exe was not found next to quclip.exe.");

            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(outputPath)) File.Delete(outputPath);

            string args = "-hide_banner -loglevel error -y -nostats -f mpegts -i pipe:0 -c copy -f mp4 " +
                          Ffmpeg.Quote(outputPath);

            var psi = new ProcessStartInfo(Ffmpeg.ExePath, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };

            var stderr = new StringBuilder();
            using (var proc = new Process())
            {
                proc.StartInfo = psi;
                proc.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data != null) { lock (stderr) stderr.AppendLine(e.Data); }
                };
                proc.Start();
                proc.BeginErrorReadLine();
                proc.BeginOutputReadLine();

                try
                {
                    Stream stdin = proc.StandardInput.BaseStream;
                    var buffer = new byte[1024 * 1024];
                    foreach (string file in tsFiles)
                    {
                        using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read,
                                   FileShare.ReadWrite | FileShare.Delete, 1024 * 1024, FileOptions.SequentialScan))
                        {
                            int n;
                            while ((n = fs.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                stdin.Write(buffer, 0, n);
                            }
                        }
                    }
                    stdin.Flush();
                    try { proc.StandardInput.Close(); } catch { }
                }
                catch (IOException)
                {
                    // ffmpeg closed the pipe early (usually an input error); WaitForExit below reports it.
                }
                catch (ObjectDisposedException)
                {
                }
                finally
                {
                    try
                    {
                        if (!proc.HasExited && proc.StandardInput.BaseStream.CanWrite)
                            proc.StandardInput.Close();
                    }
                    catch { }
                }

                bool exited;
                try { exited = proc.WaitForExit(120000); }
                catch { exited = false; }
                if (!exited)
                {
                    try { proc.Kill(); } catch { }
                    try { proc.WaitForExit(2000); } catch { }
                    throw new InvalidOperationException("Timed out while building the clip.");
                }
                proc.WaitForExit(); // flush asynchronous stderr

                if (proc.ExitCode != 0)
                {
                    string err;
                    lock (stderr) err = stderr.ToString().Trim();
                    throw new InvalidOperationException("Could not build the clip." +
                        (err.Length > 0 ? " " + err : " ffmpeg exit code " + proc.ExitCode));
                }
            }

            var fi = new FileInfo(outputPath);
            if (!fi.Exists || fi.Length == 0)
                throw new InvalidOperationException("The clip file was not created correctly.");
        }
    }
}
