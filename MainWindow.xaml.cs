using System;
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

        private UiState _state = UiState.Idle;
        private bool _savingIsDiscard;
        private bool _settingsOpen;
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

        // clay / GitHub blue-grey palette
        private static readonly Brush BlueBrush = MakeGradient("#6CB4FF", "#388BFD");
        private static readonly Brush GreenBrush = MakeGradient("#56D364", "#2DA44E");
        private static readonly Brush StatusNormalBrush = MakeSolid("#8B98AB");
        private static readonly Brush StatusErrorBrush = MakeSolid("#FF8A94");
        private static readonly Brush StatusGoodBrush = MakeSolid("#6FD88F");

        public MainWindow()
        {
            InitializeComponent();

            _options = RecordingOptions.Load();
            Res720Btn.IsChecked = _options.Height == 720;
            Res1080Btn.IsChecked = _options.Height != 720;
            Fps30Btn.IsChecked = _options.Fps == 30;
            Fps60Btn.IsChecked = _options.Fps == 60;

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _uiTimer.Tick += UiTimer_Tick;

            Loaded += (s, e) =>
            {
                CleanupStaleTemp();
                UpdateUi();
                SetStatus("Ready to record", StatusKind.Normal);
            };
            Closing += MainWindow_Closing;
        }

        // ---------------------------------------------------------------- helpers

        private static Brush MakeSolid(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private static Brush MakeGradient(string top, string bottom)
        {
            var b = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(top),
                (Color)ColorConverter.ConvertFromString(bottom),
                new Point(0, 0), new Point(0, 1));
            b.Freeze();
            return b;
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

        private void UpdateUi()
        {
            bool recording = _state == UiState.Recording;

            MicToggle.IsEnabled = _state == UiState.Idle;
            SysToggle.IsEnabled = _state == UiState.Idle;
            SettingsToggle.IsEnabled = _state == UiState.Idle;
            DiscardBtn.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;

            RecDot.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
            TimeText.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
            StatusText.Margin = recording ? new Thickness(8, 0, 0, 0) : new Thickness(0);

            OpenFolderBtn.Visibility = (_state == UiState.Idle && _lastSavedPath != null)
                ? Visibility.Visible : Visibility.Collapsed;

            RecordIcon.Visibility = Visibility.Visible;
            SaveIcon.Visibility = Visibility.Collapsed;

            switch (_state)
            {
                case UiState.Idle:
                    PrimaryBtn.IsEnabled = true;
                    PrimaryBtn.Background = BlueBrush;
                    PrimaryLabel.Text = "Record";
                    DiscardBtn.IsEnabled = true;
                    StopPulse();
                    break;

                case UiState.Starting:
                    PrimaryBtn.IsEnabled = false;
                    PrimaryBtn.Background = BlueBrush;
                    PrimaryLabel.Text = "Starting…";
                    StopPulse();
                    break;

                case UiState.Recording:
                    PrimaryBtn.IsEnabled = true;
                    PrimaryBtn.Background = GreenBrush;
                    RecordIcon.Visibility = Visibility.Collapsed;
                    SaveIcon.Visibility = Visibility.Visible;
                    PrimaryLabel.Text = "Save clip";
                    DiscardBtn.IsEnabled = true;
                    StartPulse();
                    break;

                case UiState.Saving:
                    PrimaryBtn.IsEnabled = false;
                    PrimaryBtn.Background = GreenBrush;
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
            if (_state != UiState.Idle)
            {
                SettingsToggle.IsChecked = false;
                return;
            }
            SetSettingsOpen(SettingsToggle.IsChecked == true);
        }

        private void SettingsDoneBtn_Click(object sender, RoutedEventArgs e)
        {
            SetSettingsOpen(false);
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
            }
            if (_state == UiState.Idle)
                SetStatus("Settings: " + OptionsSummary(), StatusKind.Normal);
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
            _state = UiState.Recording;
            UpdateUi();
            TimeText.Text = "00:12";
            SetStatus(OptionsSummary(), StatusKind.Normal);
        }

        public void PreviewIdle()
        {
            _state = UiState.Idle;
            UpdateUi();
        }

        // ---------------------------------------------------------------- start

        private async Task StartRecordingAsync()
        {
            if (_state != UiState.Idle) return;

            if (!Ffmpeg.Exists)
            {
                MessageBox.Show(this, "ffmpeg.exe was not found next to quclip.exe.", "quclip",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            CloseSettingsImmediate();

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
                SetStatus("Ready to record", StatusKind.Normal);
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
            _uiTimer.Start();
            _state = UiState.Recording;
            UpdateUi();
            TimeText.Text = "00:00";
            SetStatus(height + "p · " + fps + " fps" + _recordNote, StatusKind.Normal);
        }

        private void UiTimer_Tick(object sender, EventArgs e)
        {
            if (_state != UiState.Recording) return;

            if (!_videoInterrupted && _screen != null && _screen.HasExited)
            {
                _videoInterrupted = true;
                _watch.Stop();
                SetStatus("Video interrupted: you can save or discard", StatusKind.Error);
                return;
            }

            if (!_videoInterrupted)
            {
                TimeText.Text = FormatElapsed(_watch.Elapsed);
            }
        }

        // ---------------------------------------------------------------- save / discard

        private void ShakeTitle()
        {
            var tt = TitleBox.RenderTransform as TranslateTransform ?? new TranslateTransform();
            TitleBox.RenderTransform = tt;

            var anim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(380) };
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(-7, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(7, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(-5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(-2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(280))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(340))));
            tt.BeginAnimation(TranslateTransform.XProperty, anim);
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
            if (_state != UiState.Recording) return;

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
                        return ClipSaver.SaveInstant(videoPath, title, ClipSaver.ClipsDirectory);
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

            _uiTimer.Stop();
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
        }

        private async Task DiscardAsync()
        {
            if (_state != UiState.Recording) return;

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

            _uiTimer.Stop();
            _watch.Reset();
            CleanupSessionDir();

            _state = UiState.Idle;
            UpdateUi();
            SetStatus("Recording discarded", StatusKind.Normal);
        }

        // ---------------------------------------------------------------- events

        private async void PrimaryBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_state == UiState.Idle) await StartRecordingAsync();
            else if (_state == UiState.Recording) await TrySaveAsync();
        }

        private async void DiscardBtn_Click(object sender, RoutedEventArgs e)
        {
            await DiscardAsync();
        }

        private void TitleBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (_state == UiState.Idle) PrimaryBtn_Click(PrimaryBtn, null);
            else if (_state == UiState.Recording) _ = TrySaveAsync();
        }

        private void Shell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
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
            if (_state == UiState.Saving || _state == UiState.Starting)
            {
                // let the pending operation finish; the user can close again right after
                e.Cancel = true;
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
                CleanupSessionDir();
            }
        }
    }
}
