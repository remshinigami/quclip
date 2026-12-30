using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Pipes;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Quclip.Recording
{
    /// <summary>
    /// Captures system audio (WASAPI loopback) and/or the default microphone, mixes them in real time
    /// into 48 kHz stereo float PCM and feeds that stream to ffmpeg through a named pipe. ffmpeg muxes
    /// the audio into the MP4 while recording, so saving a clip is only a file move.
    /// </summary>
    public sealed class AudioRecorder : IDisposable
    {
        private const int MixRate = 48000;
        private const int MixChannels = 2;
        private const int MaxChunkFrames = 480; // 10 ms per write

        // Once ffmpeg connects to the pipe it starts capturing video ~50 ms later.
        // The first PCM sample is taken a little later than that so audio lines up with video frame 0.
        private const double AlignOffsetSeconds = 0.09;
        // Audio kept in reserve before feeding starts so capture jitter never starves the mixer.
        private const double FeedMarginSeconds = 0.10;

        private static readonly Guid SubTypePcm = new Guid("00000001-0000-0010-8000-00aa00389b71");
        private static readonly Guid SubTypeIeeeFloat = new Guid("00000003-0000-0010-8000-00aa00389b71");

        private readonly List<Source> _sources = new List<Source>();
        private readonly object _gate = new object();
        private long _acceptAtTicks = long.MaxValue;
        private PumpState _pump;
        private string _pipeName;
        private bool _started;
        private volatile bool _disposed;

        public bool SystemRequestedFailed { get; private set; }
        public bool MicRequestedFailed { get; private set; }

        public bool HasAnySource
        {
            get { lock (_gate) return _sources.Count > 0; }
        }

        /// <summary>Named pipe ffmpeg has to read the PCM stream from (null until Start).</summary>
        public string PipeName { get { return _pipeName; } }

        /// <summary>
        /// Starts the requested captures and a pipe server waiting for ffmpeg. Call <see cref="PipeName"/>
        /// afterwards to know where ffmpeg should read the audio from (only valid if <see cref="HasAnySource"/>).
        /// </summary>
        public void Start(bool system, bool mic)
        {
            if (_started) return;
            _started = true;
            Interlocked.Exchange(ref _acceptAtTicks, long.MaxValue);

            if (system)
            {
                bool ok = TryAddSource(CreateLowLatencyLoopback) || TryAddSource(CreateStandardLoopback);
                if (!ok) SystemRequestedFailed = true;
            }

            if (mic)
            {
                bool ok = TryAddSource(CreateLowLatencyMic) || TryAddSource(CreateStandardMic);
                if (!ok) MicRequestedFailed = true;
            }

            if (HasAnySource)
                StartPump(NewPipeName());
        }

        /// <summary>
        /// Replaces the pipe with a fresh one. Used when ffmpeg has to be restarted (ddagrab -> gdigrab fallback).
        /// </summary>
        public string RenewPipe()
        {
            StopFeeding();
            Interlocked.Exchange(ref _acceptAtTicks, long.MaxValue);
            lock (_gate)
            {
                foreach (var s in _sources)
                {
                    try { s.Buffered.ClearBuffer(); } catch { }
                }
            }
            StartPump(NewPipeName());
            return _pipeName;
        }

        /// <summary>Stops feeding PCM and closes the pipe (ffmpeg sees EOF), without stopping the captures.</summary>
        public void StopFeeding()
        {
            Interlocked.Exchange(ref _acceptAtTicks, long.MaxValue);

            PumpState state;
            lock (_gate)
            {
                state = _pump;
                _pump = null;
            }
            if (state == null) return;

            state.Stopped = true;
            state.ClosePipe();

            var t = state.Thread;
            if (t != null && t != Thread.CurrentThread)
            {
                try { t.Join(500); } catch { }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            StopFeeding();

            List<Source> copy;
            lock (_gate)
            {
                copy = new List<Source>(_sources);
                _sources.Clear();
            }
            foreach (var s in copy)
            {
                try { s.Dispose(); } catch { }
            }
        }

        // ---------------------------------------------------------------- pump

        private static string NewPipeName()
        {
            return "quclip_" + Guid.NewGuid().ToString("N").Substring(0, 12);
        }

        private void StartPump(string pipeName)
        {
            PumpState previous;
            lock (_gate)
            {
                previous = _pump;
                _pump = null;
            }
            if (previous != null)
            {
                previous.Stopped = true;
                previous.ClosePipe();
                try { previous.Thread?.Join(300); } catch { }
            }

            Source[] sources;
            lock (_gate) sources = _sources.ToArray();
            if (sources.Length == 0) return;

            var pipe = new NamedPipeServerStream(
                pipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 262144);

            var state = new PumpState { Pipe = pipe };
            _pipeName = pipeName;
            state.Thread = new Thread(() => PumpLoop(state, pipe, sources))
            {
                IsBackground = true,
                Name = "quclip-audio-pump",
            };
            lock (_gate) _pump = state;
            state.Thread.Start();
        }

        private void PumpLoop(PumpState state, NamedPipeServerStream pipe, Source[] sources)
        {
            try
            {
                // Wait for ffmpeg to open the audio input.
                var connect = pipe.WaitForConnectionAsync();
                if (!connect.Wait(TimeSpan.FromSeconds(20))) return;
                if (state.Stopped || _disposed) return;

                // Drop everything captured until slightly after ffmpeg started the video stream,
                // then start buffering so that frame 0 of the PCM stream matches video frame 0.
                DateTime acceptAt = DateTime.UtcNow.AddSeconds(AlignOffsetSeconds);
                lock (_gate)
                {
                    if (state.Stopped || _disposed) return;
                    foreach (var s in sources)
                    {
                        try { s.Buffered.ClearBuffer(); } catch { }
                    }
                    Interlocked.Exchange(ref _acceptAtTicks, acceptAt.Ticks);
                }

                DateTime feedAt = acceptAt.AddSeconds(FeedMarginSeconds);
                while (!state.Stopped)
                {
                    double remaining = (feedAt - DateTime.UtcNow).TotalMilliseconds;
                    if (remaining <= 0) break;
                    Thread.Sleep((int)Math.Min(5, Math.Max(1, remaining)));
                }
                if (state.Stopped) return;

                int sourceCount = sources.Length;
                var scratch = new float[sourceCount][];
                for (int i = 0; i < sourceCount; i++) scratch[i] = new float[MaxChunkFrames * MixChannels];
                var mix = new float[MaxChunkFrames * MixChannels];
                var bytes = new byte[MaxChunkFrames * MixChannels * 4];

                var sw = Stopwatch.StartNew();
                long framesSent = 0;

                while (!state.Stopped && !_disposed)
                {
                    if (!pipe.IsConnected) return;

                    long target = (long)(sw.Elapsed.TotalSeconds * MixRate);
                    long delta = target - framesSent;
                    if (delta <= 0)
                    {
                        Thread.Sleep(4);
                        continue;
                    }

                    while (delta > 0 && !state.Stopped)
                    {
                        int n = (int)Math.Min(delta, MaxChunkFrames);
                        int samples = n * MixChannels;
                        Array.Clear(mix, 0, samples);

                        for (int si = 0; si < sourceCount; si++)
                        {
                            var src = sources[si];
                            if (!src.Active) continue;
                            int got = 0;
                            try
                            {
                                while (got < samples)
                                {
                                    int r = src.Provider.Read(scratch[si], got, samples - got);
                                    if (r <= 0) break;
                                    got += r;
                                }
                            }
                            catch
                            {
                                src.Active = false;
                                got = 0;
                            }
                            for (int i = 0; i < got; i++) mix[i] += scratch[si][i];
                        }

                        for (int i = 0; i < samples; i++)
                        {
                            float v = mix[i];
                            if (v > 1f) v = 1f;
                            else if (v < -1f) v = -1f;
                            mix[i] = v;
                        }

                        Buffer.BlockCopy(mix, 0, bytes, 0, samples * 4);
                        try
                        {
                            pipe.Write(bytes, 0, samples * 4);
                        }
                        catch
                        {
                            return;
                        }

                        framesSent += n;
                        delta -= n;
                    }

                    Thread.Sleep(4);
                }
            }
            catch
            {
                // pipe closed, ffmpeg exited, or the app is shutting down: nothing left to feed
            }
            finally
            {
                state.ClosePipe();
            }
        }

        private void OnSourceData(Source source, WaveInEventArgs e)
        {
            if (_disposed || e.BytesRecorded <= 0) return;
            if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _acceptAtTicks)) return;
            try { source.Buffered.AddSamples(e.Buffer, 0, e.BytesRecorded); } catch { }
        }

        // ---------------------------------------------------------------- sources

        private bool TryAddSource(Func<WasapiCapture> factory)
        {
            WasapiCapture capture = null;
            Source source = null;
            try
            {
                capture = factory();
                if (capture == null) return false;
                source = new Source(capture);
                source.DataHandler = (s, e) => OnSourceData(source, e);
                capture.DataAvailable += source.DataHandler;
                capture.StartRecording();
                lock (_gate) _sources.Add(source);
                return true;
            }
            catch
            {
                if (source != null)
                {
                    if (capture != null) { try { capture.DataAvailable -= source.DataHandler; } catch { } }
                    try { source.Dispose(); } catch { }
                }
                else if (capture != null)
                {
                    try { capture.Dispose(); } catch { }
                }
                return false;
            }
        }

        private static MMDevice GetRenderDevice()
        {
            using (var en = new MMDeviceEnumerator())
            {
                var device = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                if (device == null) throw new InvalidOperationException("No audio output device found.");
                return device;
            }
        }

        private static MMDevice GetCaptureDevice()
        {
            using (var en = new MMDeviceEnumerator())
            {
                var device = en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
                if (device == null) throw new InvalidOperationException("No microphone found.");
                return device;
            }
        }

        private static WasapiCapture CreateLowLatencyLoopback()
        {
            return new LowLatencyLoopbackCapture(GetRenderDevice());
        }

        private static WasapiCapture CreateStandardLoopback()
        {
            return new WasapiLoopbackCapture(GetRenderDevice());
        }

        private static WasapiCapture CreateLowLatencyMic()
        {
            return new WasapiCapture(GetCaptureDevice(), true, 20);
        }

        private static WasapiCapture CreateStandardMic()
        {
            return new WasapiCapture(GetCaptureDevice());
        }

        /// <summary>Loopback capture with a short event-driven buffer (~10 ms packets instead of ~60 ms).</summary>
        private sealed class LowLatencyLoopbackCapture : WasapiCapture
        {
            public LowLatencyLoopbackCapture(MMDevice device) : base(device, true, 20) { }

            protected override AudioClientStreamFlags GetAudioClientStreamFlags()
            {
                return base.GetAudioClientStreamFlags() | AudioClientStreamFlags.Loopback;
            }
        }

        private sealed class PumpState
        {
            public volatile bool Stopped;
            public NamedPipeServerStream Pipe;
            public Thread Thread;

            public void ClosePipe()
            {
                var p = Interlocked.Exchange(ref Pipe, null);
                if (p != null)
                {
                    try { p.Dispose(); } catch { }
                }
            }
        }

        /// <summary>One capture device converted to 48 kHz stereo float samples with silence on underrun.</summary>
        private sealed class Source : IDisposable
        {
            private bool _disposed;

            public WasapiCapture Capture { get; private set; }
            public BufferedWaveProvider Buffered { get; private set; }
            public ISampleProvider Provider { get; private set; }
            public EventHandler<WaveInEventArgs> DataHandler;
            public volatile bool Active = true;

            public Source(WasapiCapture capture)
            {
                Capture = capture;
                WaveFormat format = capture.WaveFormat;
                if (format == null) throw new InvalidOperationException("Unknown capture format.");

                Buffered = new BufferedWaveProvider(format)
                {
                    BufferDuration = TimeSpan.FromSeconds(3),
                    DiscardOnBufferOverflow = true,
                    ReadFully = true,
                };

                ISampleProvider sp = CreateFloatProvider(Buffered, format);
                if (sp.WaveFormat.Channels == 1)
                    sp = new MonoToStereoSampleProvider(sp);
                else if (sp.WaveFormat.Channels > 2)
                    sp = new FirstTwoChannelsSampleProvider(sp);
                else if (sp.WaveFormat.Channels != 2)
                    throw new InvalidOperationException("Unsupported channel count.");

                if (sp.WaveFormat.SampleRate != MixRate)
                    sp = new WdlResamplingSampleProvider(sp, MixRate);

                Provider = sp;
            }

            private static ISampleProvider CreateFloatProvider(IWaveProvider waveProvider, WaveFormat format)
            {
                WaveFormatEncoding encoding = format.Encoding;
                if (encoding == WaveFormatEncoding.Extensible)
                {
                    var ext = format as WaveFormatExtensible;
                    Guid sub = ext != null ? ext.SubFormat : Guid.Empty;
                    if (sub == SubTypeIeeeFloat) encoding = WaveFormatEncoding.IeeeFloat;
                    else if (sub == SubTypePcm) encoding = WaveFormatEncoding.Pcm;
                }

                if (encoding == WaveFormatEncoding.IeeeFloat)
                {
                    return new WaveToSampleProvider(waveProvider);
                }
                if (encoding == WaveFormatEncoding.Pcm)
                {
                    switch (format.BitsPerSample)
                    {
                        case 8: return new Pcm8BitToSampleProvider(waveProvider);
                        case 16: return new Pcm16BitToSampleProvider(waveProvider);
                        case 24: return new Pcm24BitToSampleProvider(waveProvider);
                        case 32: return new Pcm32BitToSampleProvider(waveProvider);
                    }
                }
                throw new InvalidOperationException("Unsupported audio format.");
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;

                if (DataHandler != null)
                {
                    try { Capture.DataAvailable -= DataHandler; } catch { }
                }

                bool stopped = false;
                try
                {
                    var stopper = new Thread(() =>
                    {
                        try { Capture.StopRecording(); } catch { }
                    }) { IsBackground = true };
                    stopper.Start();
                    stopped = stopper.Join(1500);
                }
                catch { }

                if (stopped)
                {
                    try { Capture.Dispose(); } catch { }
                }
            }
        }

        /// <summary>Keeps the first two channels of a multichannel source (front left / front right).</summary>
        private sealed class FirstTwoChannelsSampleProvider : ISampleProvider
        {
            private readonly ISampleProvider _source;
            private readonly int _channels;
            private float[] _tmp = new float[0];

            public FirstTwoChannelsSampleProvider(ISampleProvider source)
            {
                if (source.WaveFormat.Channels < 2)
                    throw new ArgumentException("At least two channels are required.");
                _source = source;
                _channels = source.WaveFormat.Channels;
                WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
            }

            public WaveFormat WaveFormat { get; private set; }

            public int Read(float[] buffer, int offset, int count)
            {
                int frames = count / 2;
                if (frames <= 0) return 0;

                int needed = frames * _channels;
                if (_tmp.Length < needed) _tmp = new float[needed];

                int got = 0;
                while (got < needed)
                {
                    int n = _source.Read(_tmp, got, needed - got);
                    if (n <= 0) break;
                    got += n;
                }

                int gotFrames = got / _channels;
                for (int f = 0; f < gotFrames; f++)
                {
                    int si = f * _channels;
                    int di = offset + f * 2;
                    buffer[di] = _tmp[si];
                    buffer[di + 1] = _tmp[si + 1];
                }
                return gotFrames * 2;
            }
        }
    }
}
