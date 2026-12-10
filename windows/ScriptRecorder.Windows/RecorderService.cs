using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using ScreenRecorderLib;

namespace ScriptRecorder
{
    /// <summary>A window you can record, for the list in the main window.</summary>
    public sealed class WindowChoice
    {
        public IntPtr Handle { get; set; }
        public string Title { get; set; }
        public string AppName { get; set; }
        public System.Windows.Media.ImageSource Icon { get; set; }
        public RecordableWindow Source { get; set; }
    }

    /// <summary>
    /// Wraps ScreenRecorderLib (Windows Graphics Capture / Desktop Duplication + Media Foundation,
    /// hardware H.264). Our own windows (script, notes, pill...) are hidden from capture by
    /// Windows itself, so they never show up in the video. The camera bubble is a normal window,
    /// so it does.
    /// </summary>
    public sealed class RecorderService : INotifyPropertyChanged
    {
        public static RecorderService Shared { get; } = new RecorderService();

        private Recorder _recorder;
        private TaskCompletionSource<string> _finished;
        private DateTime? _segmentStart;
        private TimeSpan _elapsedBeforePause;

        public bool IsRecording { get => _isRecording; private set => Set(ref _isRecording, value); }
        public bool IsPaused { get => _isPaused; private set => Set(ref _isPaused, value); }
        public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }
        public bool IsCountingDown { get => _isCountingDown; private set => Set(ref _isCountingDown, value); }
        public string Error { get => _error; set => Set(ref _error, value); }

        /// <summary>Selected area in screen pixels (Area mode).</summary>
        public Rect? Area { get => _area; set => Set(ref _area, value); }
        public WindowChoice SelectedWindow { get => _window; set => Set(ref _window, value); }

        private bool _isRecording, _isPaused, _isBusy, _isCountingDown;
        private string _error;
        private Rect? _area;
        private WindowChoice _window;
        private CountdownWindow _countdown;

        public event Action<string> Saved;

        public TimeSpan Elapsed =>
            _elapsedBeforePause + (_segmentStart.HasValue ? DateTime.UtcNow - _segmentStart.Value : TimeSpan.Zero);

        // MARK: - Lists

        public List<WindowChoice> ListWindows()
        {
            var myPid = Process.GetCurrentProcess().Id;
            var result = new List<WindowChoice>();
            foreach (var w in Recorder.GetWindows())
            {
                try
                {
                    if (!w.IsValidWindow() || w.IsMinmimized()) continue;
                    if (w.Pid == myPid) continue;
                    if (string.IsNullOrWhiteSpace(w.Title)) continue;
                    var b = Native.WindowBounds(w.Handle);
                    if (b.Width < 120 || b.Height < 80) continue;

                    string appName = w.Title;
                    System.Windows.Media.ImageSource icon = null;
                    try
                    {
                        if (w.Pid.HasValue)
                        {
                            var p = Process.GetProcessById(w.Pid.Value);
                            var path = p.MainModule?.FileName;
                            appName = !string.IsNullOrEmpty(p.MainModule?.FileVersionInfo.FileDescription)
                                ? p.MainModule.FileVersionInfo.FileDescription
                                : p.ProcessName;
                            if (path != null) icon = Icons.ForFile(path);
                        }
                    }
                    catch
                    {
                        // Some system processes can't be inspected; the title is enough.
                    }
                    result.Add(new WindowChoice { Handle = w.Handle, Title = w.Title, AppName = appName, Icon = icon, Source = w });
                }
                catch
                {
                    // Window closed while listing.
                }
            }
            return result.OrderBy(x => x.AppName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static List<string> Cameras()
        {
            // Colour cameras only: an infrared (Windows Hello) camera would show a black bubble.
            try { return Task.Run(() => CameraBubble.ColorCamerasAsync()).Result.Select(c => c.group.DisplayName).Distinct().ToList(); }
            catch { return new List<string>(); }
        }

        // MARK: - Start / stop

        public async Task ToggleAsync()
        {
            if (IsRecording) await StopAsync();
            else if (IsCountingDown) _countdown?.Cancel();
            else await StartAsync();
        }

        public async Task StartAsync()
        {
            if (IsRecording || IsBusy || IsCountingDown) return;
            var s = Settings.Current;
            Error = null;

            // 1. What to record.
            RecordingSourceBase source;
            Rect target; // screen pixels, for the countdown and the bubble
            try
            {
                (source, target) = MakeSource(s);
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                return;
            }

            if (s.Camera) CameraBubble.Shared.SnapInto(target);
            if (s.ShowScript) ScriptWindow.ShowShared();

            // 2. Countdown (hidden from the recording).
            if (s.Countdown)
            {
                IsCountingDown = true;
                _countdown = new CountdownWindow(target);
                bool go = await _countdown.RunAsync();
                _countdown = null;
                IsCountingDown = false;
                if (!go) return;
            }

            // 3. Start.
            IsBusy = true;
            try
            {
                Directory.CreateDirectory(s.SaveFolder);
                var path = Path.Combine(s.SaveFolder, $"Recording {DateTime.Now:yyyy-MM-dd 'at' HH.mm.ss}.mp4");

                var audio = AudioSources(s);
                var options = new RecorderOptions
                {
                    SourceOptions = new SourceOptions { RecordingSources = new List<RecordingSourceBase> { source } },
                    OutputOptions = new OutputOptions
                    {
                        RecorderMode = RecorderMode.Video,
                        Stretch = StretchMode.Uniform,
                        OutputFrameSize = OutputSize(target, s.FullResolution),
                    },
                    AudioOptions = new AudioOptions
                    {
                        IsAudioEnabled = audio.Count > 0,
                        Bitrate = AudioBitrate.bitrate_192kbps,
                        Channels = AudioChannels.Stereo,
                        AudioSources = audio,
                    },
                    VideoEncoderOptions = new VideoEncoderOptions
                    {
                        Encoder = new H264VideoEncoder { BitrateMode = H264BitrateControlMode.Quality, EncoderProfile = H264Profile.High },
                        Framerate = s.FrameRate,
                        Quality = 70,
                        IsFixedFramerate = false,
                        IsHardwareEncodingEnabled = true,
                        IsMp4FastStartEnabled = true,
                        IsFragmentedMp4Enabled = true, // a crash still leaves a playable file
                        IsLowLatencyEnabled = false,
                    },
                    MouseOptions = new MouseOptions { IsMousePointerEnabled = s.ShowCursor },
                    OverlayOptions = new OverLayOptions { Overlays = Overlays(s, target) },
                };

                _recorder = Recorder.CreateRecorder(options);
                _finished = new TaskCompletionSource<string>();
                _recorder.OnRecordingComplete += (o, e) => _finished.TrySetResult(e.FilePath);
                _recorder.OnRecordingFailed += (o, e) => _finished.TrySetException(new Exception(e.Error));
                _recorder.OnStatusChanged += (o, e) => Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    IsPaused = e.Status == RecorderStatus.Paused;
                }));
                _recorder.Record(path);

                _elapsedBeforePause = TimeSpan.Zero;
                _segmentStart = DateTime.UtcNow;
                IsRecording = true;
                IsPaused = false;
                RecordingPill.Shared.ShowPill();
                if (s.ScrollOnRecord) ScriptWindow.Shared?.SetScrolling(true);

                // If the recorder fails mid-way, stop cleanly and tell the user.
                _ = _finished.Task.ContinueWith(t =>
                {
                    if (t.IsFaulted)
                    {
                        Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            Error = "Recording stopped: " + t.Exception?.InnerException?.Message;
                            Log("Recording failed", t.Exception);
                            Cleanup();
                        }));
                    }
                });
            }
            catch (Exception ex)
            {
                Error = "Couldn't start recording: " + ex.Message;
                Log("Start failed", ex);
                Cleanup();
            }
            finally
            {
                IsBusy = false;
            }
        }

        public void Pause()
        {
            if (!IsRecording || IsPaused || _recorder == null) return;
            _recorder.Pause();
            if (_segmentStart.HasValue) _elapsedBeforePause += DateTime.UtcNow - _segmentStart.Value;
            _segmentStart = null;
            IsPaused = true;
            ScriptWindow.Shared?.SetScrolling(false);
            // Time to check your notes: show them while nothing is being recorded.
            _notesOpenedForPause = !NotesWindow.IsShowing;
            if (_notesOpenedForPause) NotesWindow.ShowShared();
        }

        private bool _notesOpenedForPause;

        /// <summary>Ctrl+Shift+P from any app.</summary>
        public void TogglePause()
        {
            if (!IsRecording || IsBusy) return;
            if (IsPaused) Resume(); else Pause();
        }

        public void Resume()
        {
            if (!IsRecording || !IsPaused || _recorder == null) return;
            _recorder.Resume();
            _segmentStart = DateTime.UtcNow;
            IsPaused = false;
            if (_notesOpenedForPause) { _notesOpenedForPause = false; NotesWindow.HideShared(); }
            if (Settings.Current.ScrollOnRecord) ScriptWindow.Shared?.SetScrolling(true);
        }

        /// <summary>Stops and waits (up to <paramref name="timeoutSeconds"/>) for the file to be finished.</summary>
        public async Task StopAsync(double timeoutSeconds = 15)
        {
            if (!IsRecording || _recorder == null || IsBusy) return;
            IsBusy = true;
            var finished = _finished;
            try
            {
                _recorder.Stop();
                var done = await Task.WhenAny(finished.Task, Task.Delay(TimeSpan.FromSeconds(timeoutSeconds)));
                if (done == finished.Task && finished.Task.Status == TaskStatus.RanToCompletion)
                {
                    Saved?.Invoke(finished.Task.Result);
                }
                else if (finished.Task.IsFaulted)
                {
                    Error = "Saving the video failed: " + finished.Task.Exception?.InnerException?.Message;
                }
            }
            catch (Exception ex)
            {
                Error = "Problem while stopping: " + ex.Message;
                Log("Stop failed", ex);
            }
            finally
            {
                Cleanup();
                IsBusy = false;
            }
        }

        /// <summary>For Windows shutdown: stop and wait on this thread (no awaits).</summary>
        public void StopBlocking(double timeoutSeconds)
        {
            if (!IsRecording || _recorder == null) return;
            try
            {
                _recorder.Stop();
                _finished?.Task.Wait(TimeSpan.FromSeconds(timeoutSeconds));
            }
            catch { }
            Cleanup();
        }

        private void Cleanup()
        {
            try { _recorder?.Dispose(); } catch { }
            _recorder = null;
            IsRecording = false;
            IsPaused = false;
            _segmentStart = null;
            ScriptWindow.Shared?.SetScrolling(false);
            RecordingPill.Shared.HidePill();
        }

        // MARK: - Building blocks

        private (RecordingSourceBase, Rect) MakeSource(Settings s)
        {
            switch (s.Mode)
            {
                case CaptureMode.Window:
                {
                    var w = SelectedWindow;
                    if (w == null || !w.Source.IsValidWindow())
                        throw new InvalidOperationException("Pick a window to record first.");
                    if (w.Source.IsMinmimized()) Native.ShowWindow(w.Handle, 9 /* SW_RESTORE */);
                    var bounds = Native.WindowBounds(w.Handle);
                    var source = new WindowRecordingSource(w.Handle) { IsCursorCaptureEnabled = s.ShowCursor, IsBorderRequired = false };
                    return (source, bounds);
                }
                case CaptureMode.Area:
                {
                    if (Area == null) throw new InvalidOperationException("Choose an area to record first.");
                    var a = Area.Value;
                    var (device, monitor, _) = Native.MonitorAt((int)(a.X + a.Width / 2), (int)(a.Y + a.Height / 2));
                    // Keep the area on that monitor; the size must be even for the encoder.
                    var x = Math.Max(monitor.Left, a.X);
                    var y = Math.Max(monitor.Top, a.Y);
                    var w = Even(Math.Min(a.Right, monitor.Right) - x);
                    var h = Even(Math.Min(a.Bottom, monitor.Bottom) - y);
                    var source = Display(device);
                    source.IsCursorCaptureEnabled = s.ShowCursor;
                    source.IsBorderRequired = false;
                    source.SourceRect = new ScreenRect(x - monitor.Left, y - monitor.Top, w, h);
                    return (source, new Rect(x, y, w, h));
                }
                default:
                {
                    Native.GetCursorPos(out var pt);
                    var (device, monitor, _) = Native.MonitorAt(pt.X, pt.Y);
                    var source = Display(device);
                    source.IsCursorCaptureEnabled = s.ShowCursor;
                    source.IsBorderRequired = false;
                    return (source, monitor);
                }
            }
        }

        /// <summary>A screen by its device name, or the main screen if Windows gave no name.</summary>
        private static DisplayRecordingSource Display(string device) =>
            string.IsNullOrEmpty(device) ? DisplayRecordingSource.MainMonitor : new DisplayRecordingSource(device);

        /// <summary>Writes problems to %LOCALAPPDATA%\ScriptRecorder\log.txt for bug reports.</summary>
        internal static void Log(string what, Exception ex = null)
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScriptRecorder");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "log.txt"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {what}{(ex == null ? "" : Environment.NewLine + ex)}{Environment.NewLine}");
            }
            catch { }
        }

        private static double Even(double v) => Math.Max(2, Math.Floor(v / 2) * 2);

        private static ScreenSize OutputSize(Rect target, bool full)
        {
            double w = target.Width, h = target.Height;
            if (!full)
            {
                // Fit within 1920×1080 (or 1080×1920 for tall areas): smaller files, easy to share.
                double maxLong = 1920, maxShort = 1080;
                double factor = Math.Min(1, Math.Min(maxLong / Math.Max(w, h), maxShort / Math.Min(w, h)));
                w *= factor; h *= factor;
            }
            return new ScreenSize(Even(w), Even(h));
        }

        /// <summary>
        /// The default microphone and speakers. An audio source must name a real device:
        /// one without a device name makes the recorder fail with "NULLPTR is not supported".
        /// A device that isn't there is left out, so the video still records.
        /// </summary>
        internal static List<AudioSourceBase> AudioSources(bool microphone, bool computerAudio)
        {
            var list = new List<AudioSourceBase>();
            if (microphone)
            {
                var mic = SafeDefault(() => CaptureAudioSource.Default);
                if (mic != null && !string.IsNullOrEmpty(mic.DeviceName)) { mic.IsAudioCaptureEnabled = true; list.Add(mic); }
            }
            if (computerAudio)
            {
                var speakers = SafeDefault(() => LoopbackAudioSource.Default);
                if (speakers != null && !string.IsNullOrEmpty(speakers.DeviceName)) { speakers.IsAudioCaptureEnabled = true; list.Add(speakers); }
            }
            return list;
        }

        private static List<AudioSourceBase> AudioSources(Settings s) => AudioSources(s.Microphone, s.ComputerAudio);

        private static T SafeDefault<T>(Func<T> get) where T : class
        {
            try { return get(); } catch { return null; }
        }

        /// <summary>
        /// In Window mode only that window is captured, so the camera bubble is added
        /// on top of the video (bottom-left), like it looks on screen.
        /// </summary>
        private static List<RecordingOverlayBase> Overlays(Settings s, Rect target)
        {
            var list = new List<RecordingOverlayBase>();
            if (s.Mode == CaptureMode.Window && s.Camera && CameraBubble.Shared.IsShowing)
            {
                var size = CameraBubble.Shared.PixelSize;
                list.Add(new WindowOverlay
                {
                    Handle = CameraBubble.Shared.Handle,
                    AnchorPoint = Anchor.BottomLeft,
                    Offset = new ScreenSize(24, 24),
                    Size = new ScreenSize(size, size),
                    Stretch = StretchMode.Uniform,
                });
            }
            return list;
        }

        // MARK: - Self-test (used by the automated Windows build)

        /// <summary>Records a few seconds of the main screen to <paramref name="path"/>. Returns 0 when a video was written.</summary>
        public static int SelfTest(string path, int seconds = 3)
        {
            var done = new System.Threading.ManualResetEventSlim();
            string error = null;
            var selfAudio = AudioSources(true, true);
            Console.WriteLine($"Self-test audio sources: {selfAudio.Count}");
            var options = new RecorderOptions
            {
                SourceOptions = new SourceOptions { RecordingSources = new List<RecordingSourceBase> { DisplayRecordingSource.MainMonitor } },
                OutputOptions = new OutputOptions { RecorderMode = RecorderMode.Video },
                // Same audio code as a real recording (devices that aren't there are left out).
                AudioOptions = new AudioOptions { IsAudioEnabled = selfAudio.Count > 0, AudioSources = selfAudio },
                VideoEncoderOptions = new VideoEncoderOptions
                {
                    Encoder = new H264VideoEncoder { BitrateMode = H264BitrateControlMode.Quality, EncoderProfile = H264Profile.High },
                    Framerate = 30,
                    IsHardwareEncodingEnabled = true,
                    IsMp4FastStartEnabled = true,
                },
            };
            using (var rec = Recorder.CreateRecorder(options))
            {
                rec.OnRecordingComplete += (o, e) => done.Set();
                rec.OnRecordingFailed += (o, e) => { error = e.Error; done.Set(); };
                rec.Record(path);
                System.Threading.Thread.Sleep(seconds * 1000);
                rec.Pause();
                System.Threading.Thread.Sleep(500);
                rec.Resume();
                System.Threading.Thread.Sleep(1000);
                rec.Stop();
                done.Wait(TimeSpan.FromSeconds(30));
            }
            if (error != null) { Console.Error.WriteLine("Recording failed: " + error); return 2; }
            var info = new FileInfo(path);
            if (!info.Exists || info.Length < 1000) { Console.Error.WriteLine("No video written."); return 3; }
            Console.WriteLine($"OK {info.Length} bytes");
            return 0;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
