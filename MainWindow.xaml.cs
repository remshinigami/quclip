using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Quclip.Recording;

namespace Quclip
{
    public partial class MainWindow : Window
    {
        private enum UiState { Idle, Starting, Recording, Saving }
        private enum StatusKind { Normal, Error, Good }

        private sealed class PendingReverse
        {
            public ClipSnapshot Snapshot;
            public RollingBuffer Buffer;
            public string Label;
            public int Seconds;
        }

        private UiState _state = UiState.Idle;
        private bool _savingIsDiscard;
        private bool _settingsOpen;
        private bool _optionsDirty;
        private readonly RecordingOptions _options;

        private ScreenRecorder _screen;
        private AudioRecorder _audio;
        private string _sessionDir;
        private string _videoPath;

        private readonly Stopwatch _watch = new Stopwatch();
        private readonly DispatcherTimer _uiTimer;
        private Storyboard _pulse;

        private string _lastSavedPath;
        private bool _videoInterrupted;
        private string _recordNote = "";
        private int _hintToken;

        // always-on rolling buffer
        private RollingBuffer _rolling;
        private readonly List<RollingBuffer> _retiredBuffers = new List<RollingBuffer>();
        private bool _bufferStarting;
        private int _bufferToken;
        private int _bufferRetryCount;
        private DateTime _bufferRetryAt = DateTime.MinValue;
        private string _lastBufferError;
        private DateTime _lastCleanup = DateTime.MinValue;

        // reverse (last 2 / 5 min) flow
        private PendingReverse _pendingReverse;
        private PendingReverse _extractingClip;
        private RollingBuffer _snapshotTarget;
        private bool _snapshotting;
        private bool _extracting;
        private bool _closeRequested;

        // dev preview (--render)
        private readonly bool _previewMode;
        private bool _previewReady;

        // Red-only blood palette for dynamic state brushes (vertical 3D faces)
        private static readonly Brush RecordBrush = MakeVerticalGradient("#FF4E5C", "#E52633", "#991B1B");
        private static readonly Brush SaveBrush = MakeVerticalGradient("#FF4351", "#D81E2C", "#7F1D1D");
        private static readonly Brush StatusNormalBrush = MakeSolid("#A1A1AA");
        private static readonly Brush StatusErrorBrush = MakeSolid("#F87171");
        private static readonly Brush StatusGoodBrush = MakeSolid("#FCA5A5");

        public MainWindow() : this(false) { }

        public MainWindow(bool previewMode)
        {
            _previewMode = previewMode;
            InitializeComponent();

            _options = RecordingOptions.Load();
            Res720Btn.IsChecked = _options.Height == 720;
            Res1080Btn.IsChecked = _options.Height != 720;
            Fps30Btn.IsChecked = _options.Fps == 30;
            Fps60Btn.IsChecked = _options.Fps == 60;

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _uiTimer.Tick += UiTimer_Tick;

            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
        }

        // ---------------------------------------------------------------- helpers

        private static Brush MakeSolid(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private static Brush MakeVerticalGradient(string top, string mid, string bottom)
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new Point(0.5, 0),
                EndPoint = new Point(0.5, 1),
            };
            b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(top), 0));
            b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(mid), 0.42));
            b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(bottom), 1));
            b.Freeze();
            return b;
        }

        private void StartLogoSpin()
        {
            var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(6))
            {
                RepeatBehavior = RepeatBehavior.Forever,
            };
            LogoRotate.BeginAnimation(RotateTransform.AngleProperty, spin);
        }

        private static string FormatElapsed(TimeSpan t)
        {
            if (t.TotalHours >= 1)
                return string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
            return string.Format("{0:00}:{1:00}", t.Minutes, t.Seconds);
        }

        private string OptionsSummary()
        {
            return _options.Height + "p · " + _options.Fps + " fps";
        }

        private void SetStatus(string text, StatusKind kind)
        {
            StatusText.Text = text;
            StatusText.ToolTip = text;
            StatusText.Foreground = kind == StatusKind.Error ? StatusErrorBrush
                                 : kind == StatusKind.Good ? StatusGoodBrush
                                 : StatusNormalBrush;
        }

        private void StartPulse()
        {
            StopPulse();
            var anim = new DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(650))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _pulse = new Storyboard();
            Storyboard.SetTarget(anim, RecDot);
            Storyboard.SetTargetProperty(anim, new PropertyPath(OpacityProperty));
            _pulse.Children.Add(anim);
            _pulse.Begin();
        }

        private void StopPulse()
        {
            if (_pulse != null)
            {
                try { _pulse.Stop(); } catch { }
                _pulse = null;
            }
            RecDot.Opacity = 1;
        }

        private bool IsReverseBusy
        {
            get { return _snapshotting || _extracting || _pendingReverse != null; }
        }

        private void UpdateUi()
        {
            bool recording = _state == UiState.Recording;
            bool idle = _state == UiState.Idle;
            bool reverseBusy = _snapshotting || _extracting;
            bool bufferReady = _previewMode ? _previewReady : (_rolling != null && !_bufferStarting);
            bool canClip = bufferReady && (idle || recording) && !reverseBusy && _pendingReverse == null;

            bool idleControls = idle && !_bufferStarting && !reverseBusy && _pendingReverse == null;
            MicToggle.IsEnabled = idleControls && !_settingsOpen;
            SysToggle.IsEnabled = idleControls && !_settingsOpen;
            SettingsToggle.IsEnabled = idleControls;

            DiscardBtn.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;

            RecDot.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
            TimeText.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
            StatusText.Margin = recording ? new Thickness(8, 0, 0, 0) : new Thickness(0);

            OpenFolderBtn.Visibility = (idle && _lastSavedPath != null)
                ? Visibility.Visible : Visibility.Collapsed;

            Clip2Btn.IsEnabled = canClip;
            Clip5Btn.IsEnabled = canClip;
            string clipTip = canClip
                ? "Save the last {0} to Desktop\\quclip.clips\\reverse"
                : (bufferReady ? "Reverse clip is busy or unavailable right now" : "Background buffer is starting…");
            Clip2Btn.ToolTip = canClip ? string.Format(clipTip, "2 minutes") : clipTip;
            Clip5Btn.ToolTip = canClip ? string.Format(clipTip, "5 minutes") : clipTip;

            RecordIcon.Visibility = Visibility.Visible;
            SaveIcon.Visibility = Visibility.Collapsed;

            switch (_state)
            {
                case UiState.Idle:
                    PrimaryBtn.IsEnabled = !_bufferStarting && !reverseBusy;
                    PrimaryBtn.Background = RecordBrush;
                    PrimaryLabel.Text = _bufferStarting ? "Starting…" : (_extracting ? "Saving clip…" : "Record");
                    DiscardBtn.IsEnabled = true;
                    StopPulse();
                    break;

                case UiState.Starting:
                    PrimaryBtn.IsEnabled = false;
                    PrimaryBtn.Background = RecordBrush;
                    PrimaryLabel.Text = "Starting…";
                    StopPulse();
                    break;

                case UiState.Recording:
                    PrimaryBtn.IsEnabled = true;
                    PrimaryBtn.Background = SaveBrush;
                    RecordIcon.Visibility = Visibility.Collapsed;
                    SaveIcon.Visibility = Visibility.Visible;
                    PrimaryLabel.Text = "Save clip";
                    DiscardBtn.IsEnabled = true;
                    StartPulse();
                    break;

                case UiState.Saving:
                    PrimaryBtn.IsEnabled = false;
                    PrimaryBtn.Background = SaveBrush;
                    RecordIcon.Visibility = Visibility.Collapsed;
                    SaveIcon.Visibility = _savingIsDiscard ? Visibility.Collapsed : Visibility.Visible;
                    PrimaryLabel.Text = _savingIsDiscard ? "Discarding…" : "Saving…";
                    DiscardBtn.IsEnabled = false;
                    StopPulse();
                    break;
            }
        }

        // ---------------------------------------------------------------- settings panel

        private void SetSettingsOpen(bool open)
        {
            if (_settingsOpen == open) return;
            _settingsOpen = open;
            SettingsToggle.IsChecked = open;

            if (open)
            {
                SettingsPanel.Visibility = Visibility.Visible;
                var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                var slide = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(190))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                SettingsPanel.BeginAnimation(OpacityProperty, fade);
                SettingsSlide.BeginAnimation(TranslateTransform.YProperty, slide);
            }
            else
            {
                var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(120));
                fade.Completed += (s, e) =>
                {
                    if (!_settingsOpen) SettingsPanel.Visibility = Visibility.Collapsed;
                };
                SettingsPanel.BeginAnimation(OpacityProperty, fade);
                SettingsSlide.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(0, 10, TimeSpan.FromMilliseconds(120)));
            }
        }

        private void CloseSettingsImmediate()
        {
            _settingsOpen = false;
            SettingsToggle.IsChecked = false;
            SettingsPanel.BeginAnimation(OpacityProperty, null);
            SettingsSlide.BeginAnimation(TranslateTransform.YProperty, null);
            SettingsPanel.Opacity = 0;
            SettingsSlide.Y = 10;
            SettingsPanel.Visibility = Visibility.Collapsed;
        }

        private void SettingsToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_state != UiState.Idle || _bufferStarting || _snapshotting || _extracting || _pendingReverse != null)
            {
                SettingsToggle.IsChecked = _settingsOpen;
                return;
            }
            bool open = SettingsToggle.IsChecked == true;
            SetSettingsOpen(open);
            if (!open) ApplyOptionsAfterSettings();
        }

        private void SettingsDoneBtn_Click(object sender, RoutedEventArgs e)
        {
            SetSettingsOpen(false);
            ApplyOptionsAfterSettings();
        }

        private void ApplyOptionsAfterSettings()
        {
            if (!_optionsDirty) return;
            _optionsDirty = false;
            if (_previewMode) return;
            if (_state == UiState.Idle && !_bufferStarting && !IsReverseBusy)
                _ = RestartRollingBufferAsync(false, true);
        }

        private void OptionBtn_Click(object sender, RoutedEventArgs e)
        {
            int height = Res720Btn.IsChecked == true ? 720 : 1080;
            int fps = Fps60Btn.IsChecked == true ? 60 : 30;
            if (height != _options.Height || fps != _options.Fps)
            {
                _options.Height = height;
                _options.Fps = fps;
                _options.Save();
                if (!_previewMode && _state == UiState.Idle)
                    _optionsDirty = true;
            }
            if (_state == UiState.Idle && !_settingsOpen)
                SetStatus("Settings: " + OptionsSummary(), StatusKind.Normal);
        }

        private void ClickSoundToggle()
        {
            // placeholder to keep the event wired even if the app is in preview mode
        }

        private async void AudioToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_previewMode) return;
            if (_state != UiState.Idle || _settingsOpen || _bufferStarting || IsReverseBusy) return;
            await RestartRollingBufferAsync(false, true);
        }

        private void CleanupSessionDir()
        {
            string dir = _sessionDir;
            _sessionDir = null;
            if (dir != null)
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        private static void CleanupStaleTemp()
        {
            try
            {
                string root = Path.Combine(Path.GetTempPath(), "quclip");
                if (!Directory.Exists(root)) return;
                foreach (var d in Directory.GetDirectories(root))
                {
                    try { Directory.Delete(d, true); } catch { }
                }
            }
            catch { }
        }

        // ---------------------------------------------------------------- rolling buffer lifecycle

        private async Task RestartRollingBufferAsync(bool initial, bool userInitiated)
        {
            if (_previewMode) return;
            if (IsReverseBusy) return;

            int token = ++_bufferToken;
            if (userInitiated)
            {
                _bufferRetryCount = 0;
                _bufferRetryAt = DateTime.MinValue;
            }

            var old = _rolling;
            _rolling = null;
            _bufferStarting = true;

            bool useMic = MicToggle.IsChecked == true;
            bool useSys = SysToggle.IsChecked == true;
            int fps = _options.Fps;
            int height = _options.Height;

            UpdateUi();
            if (_state == UiState.Idle && _pendingReverse == null)
                SetStatus("Starting background buffer…", StatusKind.Normal);

            RollingBuffer created = null;
            Exception failure = null;
            await Task.Run(() =>
            {
                try
                {
                    if (old != null) { try { old.Dispose(); } catch { } }
                    var b = new RollingBuffer(height, fps, useSys, useMic);
                    b.Start();
                    created = b;
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });

            if (token != _bufferToken)
            {
                if (created != null) { try { created.Dispose(); } catch { } }
                return;
            }

            _bufferStarting = false;

            if (failure != null)
            {
                _rolling = null;
                _lastBufferError = failure.Message;
                _bufferRetryCount = initial ? 1 : _bufferRetryCount + 1;
                if (_bufferRetryCount <= 3)
                {
                    _bufferRetryAt = DateTime.UtcNow.AddSeconds(3);
                    UpdateUi();
                    if (_state == UiState.Idle)
                    {
                        SetStatus("Background buffer unavailable — retrying…", StatusKind.Error);
                        StatusText.ToolTip = _lastBufferError;
                    }
                }
                else
                {
                    _bufferRetryAt = DateTime.MinValue;
                    UpdateUi();
                    if (_state == UiState.Idle)
                    {
                        SetStatus("Background buffer unavailable", StatusKind.Error);
                        StatusText.ToolTip = _lastBufferError;
                    }
                }
            }
            else
            {
                _rolling = created;
                _lastBufferError = null;
                _bufferRetryCount = 0;
                _bufferRetryAt = DateTime.MinValue;
                UpdateUi();
                if (_state == UiState.Idle && _pendingReverse == null)
                    SetStatus("Ready · buffer active", StatusKind.Normal);
                else if (_state == UiState.Recording && _pendingReverse == null)
                    RestoreStateStatus();
            }

            if (_closeRequested) TryCloseAfterPending();
        }

        private bool IsBufferInUse(RollingBuffer b)
        {
            return (_pendingReverse != null && ReferenceEquals(_pendingReverse.Buffer, b))
                || (_extractingClip != null && ReferenceEquals(_extractingClip.Buffer, b))
                || ReferenceEquals(_snapshotTarget, b);
        }

        private void DisposeRetiredBuffers()
        {
            if (_retiredBuffers.Count == 0) return;
            var keep = new List<RollingBuffer>();
            foreach (var b in _retiredBuffers)
            {
                if (IsBufferInUse(b)) { keep.Add(b); continue; }
                var dead = b;
                Task.Run(() => { try { dead.Dispose(); } catch { } });
            }
            _retiredBuffers.Clear();
            _retiredBuffers.AddRange(keep);
        }

        private void HandleRollingExited()
        {
            var dead = _rolling;
            if (dead == null) return;
            _rolling = null;

            string err = "";
            try { err = dead.LastError; } catch { }
            _lastBufferError = "The background buffer stopped unexpectedly." +
                               (string.IsNullOrEmpty(err) ? "" : " " + err);

            if (IsBufferInUse(dead)) _retiredBuffers.Add(dead);
            else Task.Run(() => { try { dead.Dispose(); } catch { } });

            _bufferRetryCount = 1;
            _bufferRetryAt = DateTime.UtcNow.AddSeconds(2);
            UpdateUi();

            if (_state == UiState.Idle)
            {
                SetStatus("Background buffer stopped — restarting…", StatusKind.Error);
                StatusText.ToolTip = _lastBufferError;
            }
            else if (_state == UiState.Recording)
            {
                SetStatus("Background buffer stopped · recording continues", StatusKind.Error);
                StatusText.ToolTip = _lastBufferError;
            }
        }

        private void TickRollingBuffer()
        {
            if (_previewMode) return;

            if (_rolling != null && !_bufferStarting && _rolling.HasExited)
                HandleRollingExited();

            if (_rolling == null && !_bufferStarting && !IsReverseBusy &&
                (_state == UiState.Idle || _state == UiState.Recording) && !_closeRequested &&
                _bufferRetryAt != DateTime.MinValue && DateTime.UtcNow >= _bufferRetryAt)
            {
                _bufferRetryAt = DateTime.MinValue;
                _ = RestartRollingBufferAsync(false, false);
            }

            if (_rolling != null && !_bufferStarting &&
                (DateTime.UtcNow - _lastCleanup).TotalSeconds >= 2)
            {
                _lastCleanup = DateTime.UtcNow;
                var b = _rolling;
                Task.Run(() => { try { b.CleanupOld(); } catch { } });
            }
        }

        private void RestoreStateStatus()
        {
            if (_state == UiState.Recording)
            {
                if (_videoInterrupted)
                    SetStatus("Video interrupted: you can save or discard", StatusKind.Error);
                else
                    SetStatus(OptionsSummary() + _recordNote, StatusKind.Normal);
            }
            else if (_state == UiState.Idle)
            {
                if (_bufferStarting)
                    SetStatus("Starting background buffer…", StatusKind.Normal);
                else if (_rolling != null)
                    SetStatus("Ready · buffer active", StatusKind.Normal);
                else if (!string.IsNullOrEmpty(_lastBufferError))
                {
                    SetStatus("Background buffer unavailable", StatusKind.Error);
                    StatusText.ToolTip = _lastBufferError;
                }
            }
        }

        // ---------------------------------------------------------------- dev preview hooks (used by --render)

        public void PreviewOpenSettings(bool open)
        {
            CloseSettingsImmediate();
            if (!open) return;
            _settingsOpen = true;
            SettingsToggle.IsChecked = true;
            SettingsPanel.BeginAnimation(OpacityProperty, null);
            SettingsSlide.BeginAnimation(TranslateTransform.YProperty, null);
            SettingsPanel.Opacity = 1;
            SettingsSlide.Y = 0;
            SettingsPanel.Visibility = Visibility.Visible;
        }

        public void PreviewRecording()
        {
            HideClipNameOverlayVisual();
            _previewReady = true;
            _state = UiState.Recording;
            UpdateUi();
            TimeText.Text = "00:12";
            SetStatus(OptionsSummary(), StatusKind.Normal);
        }

        public void PreviewClipNaming()
        {
            HideClipNameOverlayVisual();
            _previewReady = true;
            _state = UiState.Idle;
            UpdateUi();
            SetStatus("Ready · buffer active", StatusKind.Normal);
            ShowClipNameOverlayVisual("2 min", "clutch 1v1");
        }

        public void PreviewIdle()
        {
            HideClipNameOverlayVisual();
            _previewReady = true;
            _state = UiState.Idle;
            UpdateUi();
            TimeText.Text = "00:00";
            SetStatus("Ready · buffer active", StatusKind.Normal);
        }

        // ---------------------------------------------------------------- start

        private async Task StartRecordingAsync()
        {
            if (_state != UiState.Idle || _bufferStarting) return;

            if (!Ffmpeg.Exists)
            {
                MessageBox.Show(this, "ffmpeg.exe was not found next to quclip.exe.", "quclip",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            CloseSettingsImmediate();
            _optionsDirty = false;

            _state = UiState.Starting;
            _videoInterrupted = false;
            _hintToken++;
            UpdateUi();
            SetStatus("Starting recording…", StatusKind.Normal);

            bool useMic = MicToggle.IsChecked == true;
            bool useSys = SysToggle.IsChecked == true;
            int fps = _options.Fps;
            int height = _options.Height;

            string sessionDir = Path.Combine(Path.GetTempPath(), "quclip", "rec_" + Guid.NewGuid().ToString("N"));
            string videoPath = Path.Combine(sessionDir, "capture.mp4");

            ScreenRecorder screen = null;
            AudioRecorder audio = null;
            Exception failure = null;

            await Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(sessionDir);

                    // Audio captures start first and wait on a named pipe; ffmpeg muxes that audio
                    // straight into the MP4 while recording, so saving later is only a file move.
                    audio = new AudioRecorder();
                    audio.Start(useSys, useMic);
                    string pipeName = audio.HasAnySource ? audio.PipeName : null;

                    screen = new ScreenRecorder(fps, height);
                    screen.Start(videoPath, pipeName, pipeName != null ? (Func<string>)audio.RenewPipe : null);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });

            if (failure != null)
            {
                try { audio?.Dispose(); } catch { }
                try { screen?.Dispose(); } catch { }
                try { if (Directory.Exists(sessionDir)) Directory.Delete(sessionDir, true); } catch { }

                _state = UiState.Idle;
                UpdateUi();
                SetStatus(_rolling != null ? "Ready · buffer active" : "Ready to record", StatusKind.Normal);
                if (_closeRequested)
                {
                    TryCloseAfterPending();
                    return;
                }
                MessageBox.Show(this, "Could not start recording.\n" + failure.Message, "quclip",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _screen = screen;
            _audio = audio;
            _sessionDir = sessionDir;
            _videoPath = videoPath;

            _recordNote = "";
            if (useMic && audio.MicRequestedFailed) _recordNote += " · mic unavailable";
            if (useSys && audio.SystemRequestedFailed) _recordNote += " · system audio unavailable";

            _watch.Restart();
            _state = UiState.Recording;
            UpdateUi();
            TimeText.Text = "00:00";
            SetStatus(height + "p · " + fps + " fps" + _recordNote, StatusKind.Normal);
            if (_closeRequested)
            {
                await DiscardAsync();
                return;
            }
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_previewMode)
            {
                _previewReady = true;
                UpdateUi();
                SetStatus("Ready · buffer active", StatusKind.Normal);
                return;
            }

            CleanupStaleTemp();
            StartLogoSpin();
            _bufferStarting = true;
            UpdateUi();
            SetStatus("Starting background buffer…", StatusKind.Normal);
            _uiTimer.Start();
            _ = RestartRollingBufferAsync(true, true);
        }

        private void UiTimer_Tick(object sender, EventArgs e)
        {
            if (_state == UiState.Recording)
            {
                if (!_videoInterrupted && _screen != null && _screen.HasExited)
                {
                    _videoInterrupted = true;
                    _watch.Stop();
                    SetStatus("Video interrupted: you can save or discard", StatusKind.Error);
                }
                else if (!_videoInterrupted)
                {
                    TimeText.Text = FormatElapsed(_watch.Elapsed);
                }
            }

            TickRollingBuffer();
        }

        // ---------------------------------------------------------------- reverse clips (last 2 / 5 min)

        private async void Clip2Btn_Click(object sender, RoutedEventArgs e)
        {
            await BeginReverseClipAsync(120, "2 min");
        }

        private async void Clip5Btn_Click(object sender, RoutedEventArgs e)
        {
            await BeginReverseClipAsync(300, "5 min");
        }

        private async Task BeginReverseClipAsync(int seconds, string label)
        {
            if (_previewMode) return;
            if (_state != UiState.Idle && _state != UiState.Recording) return;
            if (_bufferStarting || _snapshotting || _extracting || _pendingReverse != null) return;

            var buffer = _rolling;
            if (buffer == null || buffer.HasExited)
            {
                SetStatus("Background buffer is not ready yet", StatusKind.Error);
                return;
            }

            _snapshotTarget = buffer;
            _snapshotting = true;
            UpdateUi();
            SetStatus("Capturing last " + label + "…", StatusKind.Normal);

            ClipSnapshot snapshot = null;
            Exception failure = null;
            try
            {
                snapshot = await Task.Run(() => buffer.TakeSnapshot(seconds));
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            _snapshotting = false;
            _snapshotTarget = null;

            if (failure != null || snapshot == null)
            {
                UpdateUi();
                RestoreStateStatus();
                SetStatus("Could not capture the clip", StatusKind.Error);
                StatusText.ToolTip = failure != null ? failure.Message : "Unknown error.";
                DisposeRetiredBuffers();
                if (_closeRequested) TryCloseAfterPending();
                return;
            }

            if (_closeRequested)
            {
                try { buffer.ReleaseSnapshot(snapshot); } catch { }
                UpdateUi();
                DisposeRetiredBuffers();
                TryCloseAfterPending();
                return;
            }

            _pendingReverse = new PendingReverse
            {
                Snapshot = snapshot,
                Buffer = buffer,
                Label = label,
                Seconds = seconds,
            };
            UpdateUi();
            RestoreStateStatus();
            ShowClipNameOverlayVisual(label, "");
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_pendingReverse != null)
                {
                    ClipNameBox.Focus();
                    Keyboard.Focus(ClipNameBox);
                    ClipNameBox.SelectAll();
                }
            }), DispatcherPriority.Input);
        }

        private void ShowClipNameOverlayVisual(string label, string sampleText)
        {
            ClipNameTitle.Text = "Name your clip";
            ClipNameSub.Text = "Last " + label + " · saved to Desktop\\quclip.clips\\reverse.";
            ClipNameBox.Text = sampleText ?? "";
            ClipNameError.Visibility = Visibility.Collapsed;
            ClipNameOverlay.Visibility = Visibility.Visible;
            MainPanel.IsEnabled = false;
        }

        private void HideClipNameOverlayVisual()
        {
            ClipNameOverlay.Visibility = Visibility.Collapsed;
            ClipNameBox.Text = "";
            ClipNameError.Visibility = Visibility.Collapsed;
            MainPanel.IsEnabled = true;
        }

        private void ClipNameBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (ClipNameError.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(ClipNameBox.Text))
                ClipNameError.Visibility = Visibility.Collapsed;
        }

        private void SaveClipNameBtn_Click(object sender, RoutedEventArgs e)
        {
            ConfirmPendingReverse();
        }

        private void CancelClipNameBtn_Click(object sender, RoutedEventArgs e)
        {
            CancelPendingReverse();
        }

        private void ConfirmPendingReverse()
        {
            var p = _pendingReverse;
            if (p == null) return;

            string title = (ClipNameBox.Text ?? "").Trim();
            if (title.Length == 0)
            {
                Shake(ClipNameBox);
                ClipNameError.Visibility = Visibility.Visible;
                ClipNameBox.Focus();
                return;
            }

            _pendingReverse = null;
            _extractingClip = p;
            _extracting = true;
            HideClipNameOverlayVisual();
            UpdateUi();
            SetStatus("Saving last " + p.Label + " clip…", StatusKind.Normal);
            _ = FinishExtractingAsync(p, title);
        }

        private void CancelPendingReverse()
        {
            var p = _pendingReverse;
            if (p == null) return;
            _pendingReverse = null;
            HideClipNameOverlayVisual();
            try { p.Buffer.ReleaseSnapshot(p.Snapshot); } catch { }
            UpdateUi();
            RestoreStateStatus();
            DisposeRetiredBuffers();
            if (_closeRequested) TryCloseAfterPending();
        }

        private async Task FinishExtractingAsync(PendingReverse pending, string title)
        {
            string savedPath = null;
            Exception failure = null;

            try
            {
                savedPath = await Task.Run(() =>
                {
                    try
                    {
                        string outMp4 = Path.Combine(pending.Snapshot.TempDirectory, "clip.mp4");
                        ClipExporter.ExportToMp4(pending.Snapshot.Files, outMp4);
                        return ClipSaver.SaveInstant(outMp4, title, ClipSaver.ReverseDirectory);
                    }
                    finally
                    {
                        try { pending.Buffer.ReleaseSnapshot(pending.Snapshot); } catch { }
                    }
                });
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            _extracting = false;
            _extractingClip = null;
            DisposeRetiredBuffers();

            if (savedPath != null)
            {
                _lastSavedPath = savedPath;
                if (_state != UiState.Saving)
                {
                    SetStatus("Saved: " + Path.GetFileName(savedPath) + " · reverse", StatusKind.Good);
                    StatusText.ToolTip = savedPath;
                }
            }
            else if (_state != UiState.Saving)
            {
                SetStatus("Reverse clip save failed", StatusKind.Error);
                StatusText.ToolTip = failure != null ? failure.Message : "Unknown error.";
                if (!_closeRequested)
                {
                    MessageBox.Show(this,
                        "Could not save the reverse clip.\n" + (failure != null ? failure.Message : "Unknown error."),
                        "quclip", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            UpdateUi();
            if (_closeRequested) TryCloseAfterPending();
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_pendingReverse == null) return;
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CancelPendingReverse();
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                ConfirmPendingReverse();
            }
        }

        private void ClipNameOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
        }

        private void TryCloseAfterPending()
        {
            if (!_closeRequested) return;
            if (_extracting || _snapshotting || _bufferStarting || _state == UiState.Saving || _state == UiState.Starting) return;
            _closeRequested = false;
            Close();
        }

        // ---------------------------------------------------------------- save / discard

        private void Shake(UIElement element)
        {
            var tt = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
            element.RenderTransform = tt;

            var anim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(380) };
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(-7, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(7, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(-5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(-2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(280))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(340))));
            tt.BeginAnimation(TranslateTransform.XProperty, anim);
        }

        private void ShakeTitle()
        {
            Shake(TitleBox);
        }

        private async void FlashTitleHint()
        {
            int token = ++_hintToken;
            SetStatus("A title is required to save · recording continues", StatusKind.Error);
            TitleBox.Focus();
            TitleBox.SelectAll();

            await Task.Delay(2600);

            if (token == _hintToken && _state == UiState.Recording && !_videoInterrupted)
            {
                if (StatusText.Text.StartsWith("A title is required"))
                    SetStatus("Recording" + _recordNote, StatusKind.Normal);
            }
        }

        private async Task TrySaveAsync()
        {
            if (_state != UiState.Recording || _pendingReverse != null) return;

            string title = (TitleBox.Text ?? "").Trim();
            if (title.Length == 0)
            {
                ShakeTitle();
                FlashTitleHint();
                return;
            }

            _hintToken++;
            _state = UiState.Saving;
            _savingIsDiscard = false;
            UpdateUi();
            SetStatus("Saving…", StatusKind.Normal);

            var screen = _screen;
            var audio = _audio;
            _screen = null;
            _audio = null;

            string videoPath = _videoPath;
            string sessionDir = _sessionDir;

            Exception failure = null;
            string savedPath = null;

            try
            {
                savedPath = await Task.Run(async () =>
                {
                    // Close the audio pipe first, then ask ffmpeg to stop: it finalizes the MP4 in a
                    // fraction of a second and the finished file is moved into the clips folder.
                    try { audio?.StopFeeding(); } catch { }
                    Task audioStop = Task.Run(() => { try { audio?.Dispose(); } catch { } });
                    try
                    {
                        if (screen != null) await screen.StopAsync();
                        return ClipSaver.SaveInstant(videoPath, title, ClipSaver.NormalDirectory);
                    }
                    finally
                    {
                        try { await audioStop; } catch { }
                    }
                });
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            _watch.Reset();
            _sessionDir = null;

            if (savedPath != null)
            {
                _lastSavedPath = savedPath;
                try { if (sessionDir != null && Directory.Exists(sessionDir)) Directory.Delete(sessionDir, true); } catch { }

                _state = UiState.Idle;
                UpdateUi();
                TitleBox.Text = "";
                SetStatus("Saved: " + Path.GetFileName(savedPath), StatusKind.Good);
                StatusText.ToolTip = savedPath;
            }
            else
            {
                _state = UiState.Idle;
                UpdateUi();
                SetStatus("Save failed", StatusKind.Error);
                string msg = _videoInterrupted
                    ? "The recording was interrupted before the end, so it cannot be saved."
                    : (failure != null ? failure.Message : "Unknown error.");
                MessageBox.Show(this,
                    "Could not save the clip.\n" + msg +
                    (sessionDir != null ? "\n\nThe partial recording is kept in:\n" + sessionDir : ""),
                    "quclip", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            if (_closeRequested) TryCloseAfterPending();
        }

        private async Task DiscardAsync()
        {
            if (_state != UiState.Recording || _pendingReverse != null) return;

            _hintToken++;
            _state = UiState.Saving;
            _savingIsDiscard = true;
            UpdateUi();
            SetStatus("Discarding…", StatusKind.Normal);

            var screen = _screen;
            var audio = _audio;
            _screen = null;
            _audio = null;

            await Task.Run(async () =>
            {
                try { audio?.StopFeeding(); } catch { }
                Task audioStop = Task.Run(() => { try { audio?.Dispose(); } catch { } });
                if (screen != null) await screen.StopAsync();
                try { await audioStop; } catch { }
            });

            _watch.Reset();
            CleanupSessionDir();

            _state = UiState.Idle;
            UpdateUi();
            SetStatus("Recording discarded", StatusKind.Normal);
            if (_closeRequested) TryCloseAfterPending();
        }

        // ---------------------------------------------------------------- events

        private async void PrimaryBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_pendingReverse != null) return;
            if (_state == UiState.Idle) await StartRecordingAsync();
            else if (_state == UiState.Recording) await TrySaveAsync();
        }

        private async void DiscardBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_pendingReverse != null) return;
            await DiscardAsync();
        }

        private void TitleBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (_pendingReverse != null || _settingsOpen) return;
            if (_state == UiState.Idle)
            {
                if (!_bufferStarting) PrimaryBtn_Click(PrimaryBtn, null);
            }
            else if (_state == UiState.Recording) _ = TrySaveAsync();
        }

        private void Shell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_pendingReverse != null) return;
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private void MinimizeBtn_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OpenFolderBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_lastSavedPath != null && File.Exists(_lastSavedPath))
                    Process.Start("explorer.exe", "/select,\"" + _lastSavedPath + "\"");
                else
                    Process.Start("explorer.exe", "\"" + ClipSaver.ClipsDirectory + "\"");
            }
            catch { }
        }

        private void MainWindow_Closing(object sender, CancelEventArgs e)
        {
            if (_previewMode) return;

            if (_extracting || _snapshotting || _bufferStarting)
            {
                e.Cancel = true;
                _closeRequested = true;
                if (!_extracting && _pendingReverse != null) CancelPendingReverse();
                SetStatus("Finishing up before closing…", StatusKind.Normal);
                return;
            }

            if (_pendingReverse != null)
            {
                var p = _pendingReverse;
                _pendingReverse = null;
                HideClipNameOverlayVisual();
                try { p.Buffer.ReleaseSnapshot(p.Snapshot); } catch { }
                DisposeRetiredBuffers();
                UpdateUi();
            }

            if (_state == UiState.Saving || _state == UiState.Starting)
            {
                e.Cancel = true;
                _closeRequested = true;
                SetStatus("Finishing up before closing…", StatusKind.Normal);
                return;
            }

            if (_state == UiState.Recording)
            {
                var r = MessageBox.Show(this, "Recording in progress: quit without saving?", "quclip",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                try { _audio?.Dispose(); } catch { }
                try { _screen?.Dispose(); } catch { }
                _audio = null;
                _screen = null;
                CleanupSessionDir();
            }

            var rolling = _rolling;
            _rolling = null;
            if (rolling != null) { try { rolling.Dispose(); } catch { } }
            foreach (var b in _retiredBuffers) { try { b.Dispose(); } catch { } }
            _retiredBuffers.Clear();
            _uiTimer.Stop();
        }
    }
}
