using System;
using System.IO;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Quclip.Recording
{
    /// <summary>
    /// Captures system audio (WASAPI loopback) and/or the default microphone to separate WAV files.
    /// Mixing/resampling is left to ffmpeg at save time.
    /// </summary>
    public sealed class AudioRecorder : IDisposable
    {
        private CaptureSession _system;
        private CaptureSession _mic;

        public bool SystemRequestedFailed { get; private set; }
        public bool MicRequestedFailed { get; private set; }
        public string SystemPath { get; private set; }
        public string MicPath { get; private set; }

        /// <summary>Moment the first audio source started capturing (for A/V alignment).</summary>
        public DateTime? StartedAt
        {
            get
            {
                if (_system != null) return _system.StartedAt;
                if (_mic != null) return _mic.StartedAt;
                return null;
            }
        }

        public void Start(bool system, bool mic, string systemWavPath, string micWavPath)
        {
            SystemPath = systemWavPath;
            MicPath = micWavPath;

            if (system)
            {
                try { _system = CaptureSession.StartLoopback(systemWavPath); }
                catch { _system = null; SystemRequestedFailed = true; }
            }
            if (mic)
            {
                try { _mic = CaptureSession.StartMic(micWavPath); }
                catch { _mic = null; MicRequestedFailed = true; }
            }
        }

        public void Stop()
        {
            if (_system != null) { try { _system.Stop(); } catch { } _system = null; }
            if (_mic != null) { try { _mic.Stop(); } catch { } _mic = null; }
        }

        public void Dispose()
        {
            Stop();
        }

        private sealed class CaptureSession
        {
            private readonly WasapiCapture _capture;
            private readonly object _gate = new object();
            private WaveFileWriter _writer;
            private Timer _timer;
            private readonly int _bytesPerTick;
            private readonly byte[] _silence;
            private volatile bool _dataSinceTick;
            private volatile bool _stopping;
            private readonly ManualResetEventSlim _stopped = new ManualResetEventSlim(false);
            private bool _closed;

            public DateTime StartedAt { get; private set; }

            private CaptureSession(WasapiCapture capture, string path)
            {
                _capture = capture;
                var fmt = capture.WaveFormat;
                int perTick = fmt.AverageBytesPerSecond / 10;
                int align = Math.Max(1, fmt.BlockAlign);
                _bytesPerTick = Math.Max(align, (perTick / align) * align);
                _silence = new byte[_bytesPerTick];
                _writer = new WaveFileWriter(path, fmt);
            }

            public static CaptureSession StartLoopback(string path)
            {
                var session = new CaptureSession(new WasapiLoopbackCapture(), path);
                session.Begin();
                return session;
            }

            public static CaptureSession StartMic(string path)
            {
                MMDevice device;
                using (var enumerator = new MMDeviceEnumerator())
                {
                    device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
                }
                if (device == null) throw new InvalidOperationException("No microphone found.");
                var session = new CaptureSession(new WasapiCapture(device), path);
                session.Begin();
                return session;
            }

            private void Begin()
            {
                try
                {
                    _capture.DataAvailable += OnData;
                    _capture.RecordingStopped += OnStopped;
                    StartedAt = DateTime.Now;
                    _capture.StartRecording();
                    _timer = new Timer(OnTick, null, 100, 100);
                }
                catch
                {
                    lock (_gate)
                    {
                        if (_writer != null) { try { _writer.Dispose(); } catch { } _writer = null; }
                    }
                    try { _capture.Dispose(); } catch { }
                    throw;
                }
            }

            private void OnData(object sender, WaveInEventArgs e)
            {
                if (e.BytesRecorded <= 0) return;
                lock (_gate)
                {
                    if (_writer == null) return;
                    try { _writer.Write(e.Buffer, 0, e.BytesRecorded); } catch { }
                    _dataSinceTick = true;
                }
            }

            private void OnTick(object state)
            {
                if (_stopping) return;
                lock (_gate)
                {
                    if (_writer == null) return;
                    // Some devices (notably loopback) deliver no data while silent:
                    // fill the gap with silence so the WAV timeline matches real time.
                    if (!_dataSinceTick)
                    {
                        try { _writer.Write(_silence, 0, _silence.Length); } catch { }
                    }
                    _dataSinceTick = false;
                }
            }

            private void OnStopped(object sender, StoppedEventArgs e)
            {
                _stopped.Set();
            }

            public void Stop()
            {
                if (_closed) return;
                _closed = true;
                _stopping = true;

                var timer = _timer;
                _timer = null;
                if (timer != null)
                {
                    try
                    {
                        using (var wait = new ManualResetEvent(false))
                        {
                            timer.Dispose(wait);
                            wait.WaitOne(600);
                        }
                    }
                    catch { }
                }

                bool threadDone = false;
                try
                {
                    var stopper = new Thread(() =>
                    {
                        try { _capture.StopRecording(); } catch { }
                    }) { IsBackground = true };
                    stopper.Start();
                    threadDone = stopper.Join(2500);
                }
                catch { }

                _stopped.Wait(500);

                lock (_gate)
                {
                    if (_writer != null)
                    {
                        try { _writer.Dispose(); } catch { }
                        _writer = null;
                    }
                }

                if (threadDone)
                {
                    try { _capture.Dispose(); } catch { }
                }
            }
        }
    }
}
