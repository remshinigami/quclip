using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Quclip.Recording
{
    /// <summary>
    /// Always-on rolling capture: one live ffmpeg process writes 2-second MPEG-TS segments (H.264 + AAC)
    /// into a temp session folder and keeps the last ~5.5 minutes there. A clip request freezes the
    /// newest N segments plus a copy of the in-progress segment, so the clip ends at click time even if
    /// the user takes a while to type its name. Capture never stops for a clip request.
    /// </summary>
    public sealed class RollingBuffer : IDisposable
    {
        public const int KeepSegments = 165; // 5 min = 150 segments; keep ~5.5 min for safety

        private readonly int _height;
        private readonly int _fps;
        private readonly bool _useSys;
        private readonly bool _useMic;
        private readonly string _sessionDir;
        private readonly string _listPath;

        private readonly object _gate = new object();
        private readonly Dictionary<string, int> _pins = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private ScreenRecorder _screen;
        private AudioRecorder _audio;
        private string _lastError;
        private bool _disposed;

        public bool MicRequestedFailed { get; private set; }
        public bool SystemRequestedFailed { get; private set; }

        public string SessionDir { get { return _sessionDir; } }

        public bool HasExited
        {
            get
            {
                var s = _screen;
                return s == null || s.HasExited;
            }
        }

        public string LastError
        {
            get
            {
                var s = _screen;
                string e = s != null ? s.LastError : null;
                return !string.IsNullOrEmpty(e) ? e : (_lastError ?? "");
            }
        }

        public RollingBuffer(int height, int fps, bool useSys, bool useMic)
        {
            _height = height == 720 ? 720 : 1080;
            _fps = fps == 60 ? 60 : 30;
            _useSys = useSys;
            _useMic = useMic;
            _sessionDir = Path.Combine(Path.GetTempPath(), "quclip", "buf_" + Guid.NewGuid().ToString("N"));
            _listPath = Path.Combine(_sessionDir, "segments.csv");
        }

        /// <summary>Starts audio capture, ffmpeg segment capture and waits for the pipe handshake.</summary>
        public void Start()
        {
            lock (_gate)
            {
                if (_disposed) throw new ObjectDisposedException("RollingBuffer");
            }

            Directory.CreateDirectory(_sessionDir);
            AudioRecorder audio = null;
            ScreenRecorder screen = null;
            try
            {
                audio = new AudioRecorder();
                audio.Start(_useSys, _useMic);
                MicRequestedFailed = _useMic && audio.MicRequestedFailed;
                SystemRequestedFailed = _useSys && audio.SystemRequestedFailed;

                string pipeName = audio.HasAnySource ? audio.PipeName : null;
                screen = new ScreenRecorder(_fps, _height, _sessionDir);
                screen.Start(null, pipeName, pipeName != null ? (Func<string>)audio.RenewPipe : null);
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                try { screen?.Dispose(); } catch { }
                try { audio?.Dispose(); } catch { }
                try { if (Directory.Exists(_sessionDir)) Directory.Delete(_sessionDir, true); } catch { }
                throw;
            }

            lock (_gate)
            {
                if (_disposed)
                {
                    try { screen.Dispose(); } catch { }
                    try { audio.Dispose(); } catch { }
                    try { if (Directory.Exists(_sessionDir)) Directory.Delete(_sessionDir, true); } catch { }
                    throw new ObjectDisposedException("RollingBuffer");
                }
                _screen = screen;
                _audio = audio;
            }
        }

        /// <summary>
        /// Freezes the newest <paramref name="requestedSeconds"/> of buffered video. The returned
        /// snapshot stays valid (its segments are pinned) until <see cref="ReleaseSnapshot"/>.
        /// </summary>
        public ClipSnapshot TakeSnapshot(int requestedSeconds)
        {
            lock (_gate)
            {
                if (_disposed) throw new ObjectDisposedException("RollingBuffer");

                var screen = _screen;
                if (screen == null || screen.HasExited)
                    throw new InvalidOperationException("The background buffer is not running.");

                int finalizedCount;
                List<SegmentEntry> entries = ReadEntriesLocked(out finalizedCount);

                int need = (int)Math.Ceiling(Math.Max(1, requestedSeconds) / 2.0);
                bool isShort = entries.Count < need;
                int skip = Math.Max(0, entries.Count - need);

                double completeSeconds = 0;
                var selected = new List<SegmentEntry>();
                for (int i = skip; i < entries.Count; i++)
                {
                    selected.Add(entries[i]);
                    completeSeconds += Math.Max(0, entries[i].End - entries[i].Start);
                }

                string tempDir = Path.Combine(Path.GetTempPath(), "quclip", "snap_" + Guid.NewGuid().ToString("N"));
                var files = new List<string>();
                var pinnedNow = new List<string>();

                try
                {
                    Directory.CreateDirectory(tempDir);

                    foreach (var e in selected)
                    {
                        string path = Path.Combine(_sessionDir, e.Name);
                        PinLocked(path);
                        pinnedNow.Add(path);
                        files.Add(path);
                    }

                    // Include the segment currently being written, copied at click time so the clip
                    // ends right now and does not keep growing while the name popup is open.
                    string active = Path.Combine(_sessionDir,
                        "seg_" + finalizedCount.ToString("D5", CultureInfo.InvariantCulture) + ".ts");
                    string partialDest = Path.Combine(tempDir, "partial.ts");
                    if (TryCopyPartialLocked(active, partialDest))
                        files.Add(partialDest);

                    if (files.Count == 0)
                        throw new InvalidOperationException("The buffer is still warming up.");

                    return new ClipSnapshot(this, files, tempDir, requestedSeconds, completeSeconds, isShort);
                }
                catch
                {
                    foreach (string p in pinnedNow) UnpinLocked(p);
                    try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
                    throw;
                }
            }
        }

        /// <summary>Unpins the snapshot's segments and deletes its temp copies/output.</summary>
        public void ReleaseSnapshot(ClipSnapshot snapshot)
        {
            if (snapshot == null) return;
            lock (_gate)
            {
                if (snapshot.Released) return;
                snapshot.Released = true;
                foreach (string f in snapshot.Files)
                {
                    if (!f.StartsWith(snapshot.TempDirectory, StringComparison.OrdinalIgnoreCase))
                        UnpinLocked(f);
                }
            }
            try
            {
                if (!string.IsNullOrEmpty(snapshot.TempDirectory) && Directory.Exists(snapshot.TempDirectory))
                    Directory.Delete(snapshot.TempDirectory, true);
            }
            catch { }
        }

        /// <summary>Deletes old unpinned segments, keeping enough for the 5 minute clip.</summary>
        public void CleanupOld()
        {
            lock (_gate)
            {
                if (_disposed) return;
                string[] files;
                try
                {
                    if (!Directory.Exists(_sessionDir)) return;
                    files = Directory.GetFiles(_sessionDir, "seg_*.ts");
                }
                catch { return; }

                int maxIndex = -1;
                var indexed = new List<KeyValuePair<int, string>>();
                foreach (string path in files)
                {
                    int idx;
                    if (!TryParseSegmentIndex(path, out idx)) continue;
                    if (idx > maxIndex) maxIndex = idx;
                    indexed.Add(new KeyValuePair<int, string>(idx, path));
                }
                if (maxIndex < 0) return;

                int cutoff = maxIndex - KeepSegments;
                if (cutoff < 0) return;

                foreach (var kv in indexed)
                {
                    if (kv.Key > cutoff) continue;
                    if (_pins.ContainsKey(kv.Value)) continue;
                    try { File.Delete(kv.Value); } catch { }
                }
            }
        }

        public void Dispose()
        {
            ScreenRecorder screen;
            AudioRecorder audio;
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                screen = _screen;
                audio = _audio;
                _screen = null;
                _audio = null;
                _pins.Clear();
            }

            try { if (audio != null) audio.StopFeeding(); } catch { }
            try { screen?.Dispose(); } catch { }
            try { audio?.Dispose(); } catch { }
            try { if (Directory.Exists(_sessionDir)) Directory.Delete(_sessionDir, true); } catch { }
        }

        // ---------------------------------------------------------------- internals

        private void PinLocked(string path)
        {
            int count;
            _pins.TryGetValue(path, out count);
            _pins[path] = count + 1;
        }

        private void UnpinLocked(string path)
        {
            int count;
            if (!_pins.TryGetValue(path, out count)) return;
            if (count <= 1) _pins.Remove(path);
            else _pins[path] = count - 1;
        }

        private List<SegmentEntry> ReadEntriesLocked(out int finalizedCount)
        {
            finalizedCount = 0;
            var entries = new List<SegmentEntry>();
            if (!File.Exists(_listPath)) return entries;

            string text = null;
            try
            {
                using (var fs = new FileStream(_listPath, FileMode.Open, FileAccess.Read,
                           FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                {
                    text = sr.ReadToEnd();
                }
            }
            catch
            {
                return entries;
            }

            var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string[] parts = raw.Split(',');
                if (parts.Length != 3) continue;
                double start, end;
                if (!double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out start)) continue;
                if (!double.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out end)) continue;

                finalizedCount++;
                string name = Path.GetFileName(parts[0].Trim());
                if (name.Length == 0) continue;
                string path = Path.Combine(_sessionDir, name);
                try
                {
                    var fi = new FileInfo(path);
                    if (!fi.Exists || fi.Length == 0) continue;
                }
                catch { continue; }

                entries.Add(new SegmentEntry { Name = name, Start = start, End = end });
            }
            return entries;
        }

        private static bool TryCopyPartialLocked(string source, string dest)
        {
            bool ok = false;
            long total = 0;
            long lastVideoPes = -1;
            const int packetSize = 188;
            const int packetCount = 512;
            const int chunkSize = packetSize * packetCount;
            try
            {
                if (!File.Exists(source)) return false;
                using (var input = new FileStream(source, FileMode.Open, FileAccess.Read,
                           FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan))
                using (var output = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                {
                    long length = input.Length;
                    long limit = (length / packetSize) * packetSize;
                    if (limit < packetSize) return false;

                    var buffer = new byte[chunkSize];
                    long remaining = limit;
                    bool first = true;
                    while (remaining > 0)
                    {
                        int want = (int)Math.Min(buffer.Length, remaining);
                        int r = ReadFully(input, buffer, want);
                        if (r < packetSize) break;
                        int packets = r / packetSize;
                        if (first)
                        {
                            if (buffer[0] != 0x47) return false;
                            first = false;
                        }
                        // Only keep complete MPEG-TS packets, and remember where the newest video
                        // frame starts: the trailing partial frame is dropped so the clip decodes cleanly.
                        for (int i = 0; i < packets; i++)
                        {
                            int off = i * packetSize;
                            if (buffer[off] != 0x47) return false;
                            if ((buffer[off + 1] & 0x40) != 0 && StartsVideoPes(buffer, off))
                                lastVideoPes = total + off;
                        }
                        int valid = packets * packetSize;
                        output.Write(buffer, 0, valid);
                        total += valid;
                        remaining -= r;
                    }

                    if (lastVideoPes <= 0 || lastVideoPes >= total)
                    {
                        ok = false;
                    }
                    else
                    {
                        output.SetLength(lastVideoPes);
                        ok = true;
                    }
                }
            }
            catch
            {
                ok = false;
            }

            if (!ok)
            {
                try { if (File.Exists(dest)) File.Delete(dest); } catch { }
            }
            return ok;
        }

        private static int ReadFully(FileStream input, byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = input.Read(buffer, read, count - read);
                if (n <= 0) break;
                read += n;
            }
            return read;
        }

        private static bool StartsVideoPes(byte[] data, int off)
        {
            int afc = (data[off + 3] >> 4) & 0x03;
            int p = off + 4;
            if (afc == 3) p += 1 + data[off + 4];
            else if (afc != 1) return false;
            if (p + 4 > off + 188) return false;
            if (data[p] != 0 || data[p + 1] != 0 || data[p + 2] != 1) return false;
            int streamId = data[p + 3];
            return streamId >= 0xE0 && streamId <= 0xEF;
        }

        private static bool TryParseSegmentIndex(string path, out int index)
        {
            index = -1;
            string name = Path.GetFileNameWithoutExtension(path);
            if (name == null || !name.StartsWith("seg_", StringComparison.OrdinalIgnoreCase)) return false;
            return int.TryParse(name.Substring(4), NumberStyles.Integer, CultureInfo.InvariantCulture, out index);
        }

        private sealed class SegmentEntry
        {
            public string Name;
            public double Start;
            public double End;
        }
    }
}
