using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ScriptRecorder.Core;
using ScriptRecorder.UI;

namespace ScriptRecorder
{
    /// <summary>The app's brain: owns the windows, the recorder and the tray icon.</summary>
    public partial class App : Application
    {
        private static Mutex? _single;
        private MainWindow? _main;
        private PrompterWindow? _prompter;
        private NotesWindow? _notes;
        private PillWindow? _pill;
        private CameraBubbleWindow? _bubble;
        private OutlineWindow? _outline;
        private CountdownWindow? _countdown;
        private System.Windows.Forms.NotifyIcon? _tray;
        private readonly RecorderService _recorder = new();
        private bool _busy;
        private string? _pendingPath;

        public AppSettings Settings { get; private set; } = new();
        public bool IsQuitting { get; private set; }
        public bool IsRecording => _recorder.IsActive;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            if (e.Args.Length >= 2 && e.Args[0] == "--selftest") { RunSelfTest(e.Args[1]); return; }
            _single = new Mutex(true, "ScriptRecorder.SingleInstance", out bool first);
            if (!first)
            {
                MessageBox.Show("Script Recorder is already running. Look for its icon near the clock.", "Script Recorder");
                Shutdown();
                return;
            }

            DispatcherUnhandledException += (_, ex) =>
            {
                ex.Handled = true;
                _main?.ShowError("Something went wrong: " + ex.Exception.Message);
            };

            Settings = AppSettings.Load();
            _recorder.Completed += path => Dispatcher.BeginInvoke(() => OnRecordingFinished(path, null));
            _recorder.Failed += err => Dispatcher.BeginInvoke(() => OnRecordingFinished(null, err));

            _main = new MainWindow(this);
            _main.Show();
            CreateTray();
            if (Settings.ShowScript) ShowScript();
            UpdateCameraBubble();
        }

        /// <summary>CI check: records the main screen for 4 seconds with no UI, then exits 0 if a video was written.</summary>
        private async void RunSelfTest(string path)
        {
            int code = 1;
            try
            {
                var d = RecorderService.Displays().Find(x => x.Primary) ?? RecorderService.Displays()[0];
                var done = new TaskCompletionSource<string?>();
                _recorder.Completed += p => done.TrySetResult(p);
                _recorder.Failed += err => { Console.Error.WriteLine("Recording failed: " + err); done.TrySetResult(null); };
                _recorder.Start(new RecordingRequest
                {
                    Kind = SourceKind.Screen, DisplayDeviceName = d.DeviceName, DisplayBounds = d.Bounds,
                    RecordedOnScreen = d.Bounds, Fps = 30, Limit1080p = true, OutputPath = path,
                });
                await Task.Delay(4000);
                _recorder.Stop();
                var result = await Task.WhenAny(done.Task, Task.Delay(20000)) == done.Task ? done.Task.Result : null;
                if (result != null && File.Exists(path) && new FileInfo(path).Length > 1000) code = 0;
                File.WriteAllText(path + ".log", $"result={result} exists={File.Exists(path)} size={(File.Exists(path) ? new FileInfo(path).Length : 0)}");
            }
            catch (Exception ex) { File.WriteAllText(path + ".log", ex.ToString()); }
            Shutdown(code);
        }

        // ---------------------------------------------------------------- settings

        public void SaveSettings() => Settings.Save();

        // ---------------------------------------------------------------- windows

        public void ShowMainWindow()
        {
            if (_main == null) return;
            _main.Show();
            if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
            _main.Activate();
        }

        public void HideMainWindow() => _main?.Hide();

        public void ShowScript(bool edit = false)
        {
            if (_prompter == null)
            {
                _prompter = new PrompterWindow(Settings, SaveSettings);
                _prompter.PlaceUnderCameraRequested += PlaceScriptUnderCamera;
                _prompter.Show();
                PlaceScriptUnderCamera();
            }
            else _prompter.Show();
            if (edit) { _prompter.Activate(); _prompter.SetEditing(true); }
        }

        public void HideScript() => _prompter?.Hide();

        private void PlaceScriptUnderCamera()
        {
            if (_prompter == null) return;
            var primary = System.Windows.Forms.Screen.PrimaryScreen ?? System.Windows.Forms.Screen.AllScreens[0];
            Native.PlaceWindow(_prompter, Geometry.PrompterUnderCamera(Native.ToPixelRect(primary.WorkingArea)));
        }

        public void ShowNotes()
        {
            _notes ??= new NotesWindow(Settings, SaveSettings);
            if (!_notes.IsVisible)
            {
                _notes.Show();
                var wa = SystemParameters.WorkArea;
                _notes.Left = wa.Right - _notes.Width - 24;
                _notes.Top = wa.Top + (wa.Height - _notes.Height) / 2;
            }
            _notes.Activate();
        }

        public void ShowSettings()
        {
            var w = new SettingsWindow(Settings, () => { SaveSettings(); _main?.UpdateSaveFolder(); _bubble?.ApplySize(); });
            if (_main != null && _main.IsVisible) w.Owner = _main;
            w.ShowDialog();
            UpdateCameraBubble();
        }

        public void OpenSaveFolder()
        {
            Directory.CreateDirectory(Settings.SaveFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Settings.SaveFolder}\"") { UseShellExecute = true });
        }

        // ---------------------------------------------------------------- camera bubble & area outline

        public async void UpdateCameraBubble()
        {
            bool want = Settings.Camera && !IsRecording;
            if (!want)
            {
                if (_bubble != null) { await _bubble.StopPreviewAsync(); _bubble.Hide(); }
                return;
            }
            if (_bubble == null)
            {
                _bubble = new CameraBubbleWindow(Settings, SaveSettings);
                _bubble.Show();
                _bubble.ApplySize();
                if (Settings.BubbleX is int x && Settings.BubbleY is int y && OnAnyScreen(x, y))
                    _bubble.PlaceAt(new PixelRect(x, y, Settings.BubbleSize, Settings.BubbleSize));
                else UpdateBubbleDefault(force: true);
            }
            else if (!_bubble.IsVisible) _bubble.Show();
            await _bubble.StartPreviewAsync(Settings.CameraDevice);
        }

        private static bool OnAnyScreen(int x, int y)
        {
            foreach (var s in System.Windows.Forms.Screen.AllScreens)
                if (s.Bounds.Contains(x + 20, y + 20)) return true;
            return false;
        }

        /// <summary>Puts the bubble bottom-left of what will be recorded, unless the user already placed it there.</summary>
        public void UpdateBubbleDefault(bool force = false)
        {
            if (_bubble == null || !_bubble.IsVisible || _main == null) return;
            var target = PlannedRecordedRect();
            if (target is not PixelRect t) return;
            var b = _bubble.ScreenRect;
            bool inside = t.Contains(b.X, b.Y) && t.Contains(b.Right - 1, b.Bottom - 1);
            if (force || !inside) _bubble.PlaceAt(Geometry.DefaultBubble(t, Settings.BubbleSize, 32));
        }

        public void UpdateAreaOutline()
        {
            if (_main != null && _main.CurrentSource == SourceKind.Area && _main.SelectedArea is PixelRect r)
            {
                _outline ??= new OutlineWindow();
                _outline.ShowAround(r);
            }
            else _outline?.Hide();
        }

        private PixelRect? PlannedRecordedRect()
        {
            if (_main == null) return null;
            return _main.CurrentSource switch
            {
                SourceKind.Window => _main.SelectedWindow is WindowInfo w ? Native.WindowRect(w.Handle) : null,
                SourceKind.Area => _main.SelectedArea,
                _ => _main.SelectedDisplay?.Bounds,
            };
        }

        // ---------------------------------------------------------------- recording

        public void ToggleRecording()
        {
            if (_busy) return;
            if (_countdown != null) { _countdown.Cancel(); _countdown = null; return; }
            if (IsRecording) StopRecording();
            else BeginRecording();
        }

        private void BeginRecording()
        {
            if (_main == null) return;
            _main.ShowError(null);
            if (BuildRequest() is not RecordingRequest) return; // validates and shows a message

            if (Settings.Countdown)
            {
                _countdown = new CountdownWindow();
                _countdown.Done += () => { _countdown = null; StartNow(); };
                _countdown.Closed += (_, _) => { if (_countdown != null) _countdown = null; };
                _countdown.Show();
            }
            else StartNow();
        }

        private RecordingRequest? BuildRequest()
        {
            if (_main == null) return null;
            var kind = _main.CurrentSource;
            DisplayInfo? display = _main.SelectedDisplay;
            var displays = RecorderService.Displays();
            PixelRect recorded;
            PixelRect area = default;
            IntPtr hwnd = IntPtr.Zero;

            switch (kind)
            {
                case SourceKind.Window:
                    if (_main.SelectedWindow is not WindowInfo w) { _main.ShowError("Choose a window from the list first."); return null; }
                    hwnd = w.Handle;
                    recorded = Native.WindowRect(hwnd);
                    if (recorded.IsEmpty) { _main.ShowError("That window has closed. Refresh the list and pick another."); return null; }
                    break;
                case SourceKind.Area:
                    if (_main.SelectedArea is not PixelRect a) { _main.ShowError("Click \"Select area…\" and drag over the part you want to record."); return null; }
                    var bounds = displays.ConvertAll(d => d.Bounds).ToArray();
                    int idx = Geometry.DisplayIndexFor(a, bounds);
                    if (idx < 0) { _main.ShowError("The selected area isn't on any screen. Select it again."); return null; }
                    display = displays[idx];
                    area = a.Intersect(display.Bounds).EvenSized();
                    recorded = area;
                    break;
                default:
                    if (display == null) { _main.ShowError("No screen found to record."); return null; }
                    recorded = display.Bounds;
                    break;
            }

            var now = DateTime.Now;
            return new RecordingRequest
            {
                Kind = kind,
                DisplayDeviceName = display?.DeviceName,
                DisplayBounds = display?.Bounds ?? default,
                WindowHandle = hwnd,
                AreaOnScreen = area,
                RecordedOnScreen = recorded,
                Microphone = Settings.Microphone,
                MicrophoneDevice = Settings.MicrophoneDevice,
                ComputerAudio = Settings.ComputerAudio,
                Camera = Settings.Camera,
                CameraDevice = Settings.CameraDevice,
                BubbleOnScreen = _bubble != null && _bubble.IsVisible ? _bubble.ScreenRect : Geometry.DefaultBubble(recorded, Settings.BubbleSize, 32),
                Fps = Settings.Fps,
                Limit1080p = Settings.Limit1080p,
                Hevc = Settings.Hevc,
                OutputPath = Path.Combine(Settings.SaveFolder, TimeText.FileName(now)),
            };
        }

        private async void StartNow()
        {
            if (_main == null) return;
            _busy = true;
            try
            {
                // Make sure the bubble sits inside what's recorded, then hand the camera to the recorder.
                UpdateBubbleDefault();
                var req = BuildRequest();
                if (req == null) return;
                if (_bubble != null) { await _bubble.StopPreviewAsync(); _bubble.Hide(); }

                _recorder.Start(req);
                _pendingPath = req.OutputPath;

                _main.SetRecordingState(recording: true, busy: false);
                _main.WindowState = WindowState.Minimized;
                _pill ??= CreatePill();
                _pill.Show();
                _pill.Begin();
                PlacePill();
                if (Settings.ShowScript) ShowScript();
                if (Settings.AutoScrollOnRecord) _prompter?.Play();
                UpdateTray();
            }
            catch (Exception ex)
            {
                _main.ShowError("Couldn't start recording: " + ex.Message);
                ShowMainWindow();
                UpdateCameraBubble();
            }
            finally { _busy = false; }
        }

        private PillWindow CreatePill()
        {
            var p = new PillWindow();
            p.StopRequested += StopRecording;
            p.PauseToggled += paused =>
            {
                if (paused) { _recorder.Pause(); _prompter?.Pause(); }
                else { _recorder.Resume(); if (Settings.AutoScrollOnRecord) _prompter?.Play(); }
            };
            p.ScriptRequested += () => { if (_prompter?.IsVisible == true) HideScript(); else ShowScript(); };
            return p;
        }

        private void PlacePill()
        {
            if (_pill == null) return;
            _pill.UpdateLayout();
            var wa = SystemParameters.WorkArea;
            _pill.Left = wa.Right - _pill.ActualWidth - 20;
            _pill.Top = wa.Top + 20;
        }

        public void StopRecording()
        {
            if (!IsRecording) return;
            _busy = true;
            _main?.SetRecordingState(recording: true, busy: true);
            _prompter?.Pause();
            try { _recorder.Stop(); } catch (Exception ex) { OnRecordingFinished(null, ex.Message); }
        }

        private void OnRecordingFinished(string? path, string? error)
        {
            _busy = false;
            _pill?.End();
            _pill?.Hide();
            _prompter?.Pause();
            _main?.SetRecordingState(recording: false, busy: false);
            UpdateTray();
            _finished?.TrySetResult(true);
            if (IsQuitting) return;

            ShowMainWindow();
            UpdateCameraBubble();
            if (error != null)
            {
                _main?.ShowError("Recording failed: " + error + "  Tip: check Windows Settings › Privacy for camera and microphone access.");
                return;
            }
            path ??= _pendingPath;
            if (path != null && File.Exists(path))
            {
                new ToastWindow(path,
                    open: () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }),
                    reveal: () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true })
                ).Show();
            }
        }

        // ---------------------------------------------------------------- tray

        private void CreateTray()
        {
            var icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? "") ?? System.Drawing.SystemIcons.Application;
            _tray = new System.Windows.Forms.NotifyIcon { Icon = icon, Text = "Script Recorder", Visible = true };
            _tray.DoubleClick += (_, _) => ShowMainWindow();
            UpdateTray();
        }

        private void UpdateTray()
        {
            if (_tray == null) return;
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Open Script Recorder", null, (_, _) => ShowMainWindow());
            menu.Items.Add(IsRecording ? "Stop recording" : "Start recording", null, (_, _) => ToggleRecording());
            menu.Items.Add("Show script", null, (_, _) => ShowScript());
            menu.Items.Add("Show notes", null, (_, _) => ShowNotes());
            menu.Items.Add("Open recordings folder", null, (_, _) => OpenSaveFolder());
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Quit Script Recorder", null, (_, _) => Quit());
            var old = _tray.ContextMenuStrip;
            _tray.ContextMenuStrip = menu;
            old?.Dispose();
            _tray.Text = IsRecording ? "Script Recorder — recording" : "Script Recorder";
        }

        // ---------------------------------------------------------------- quit

        private TaskCompletionSource<bool>? _finished;

        /// <summary>Always exits. If a recording is running it is stopped and saved first (max ~8 s).</summary>
        public async void Quit()
        {
            if (IsQuitting) return;
            IsQuitting = true;
            try
            {
                _countdown?.Cancel();
                if (IsRecording)
                {
                    _finished = new TaskCompletionSource<bool>();
                    try { _recorder.Stop(); } catch { }
                    await Task.WhenAny(_finished.Task, Task.Delay(TimeSpan.FromSeconds(8)));
                }
                if (_bubble != null) { try { await _bubble.StopPreviewAsync(); } catch { } }
                Settings.Save();
            }
            finally
            {
                try { _main?.UnregisterHotkey(); } catch { }
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
                _prompter?.ForceClose();
                _notes?.ForceClose();
                _bubble?.ForceClose();
                _recorder.Dispose();
                Shutdown();
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            try { _single?.ReleaseMutex(); } catch { }
            base.OnExit(e);
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            // Windows is shutting down / signing out: save what we can.
            try { if (IsRecording) _recorder.Stop(); } catch { }
            Settings.Save();
            base.OnSessionEnding(e);
        }
    }
}
