using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ScriptRecorder
{
    public partial class App : Application
    {
        public const string Website = "https://ganeshparajuli11.github.io/solveyourscreen-/";
        public const string Repo = "https://github.com/ganeshparajuli11/solveyourscreen-";

        private Mutex _single;
        private Forms.NotifyIcon _tray;
        private HwndSource _hotkeyWindow;
        private bool _quitting;

        public static new App Current => (App)Application.Current;
        public MainWindow MainWin { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            // Automated check used by the Windows build: record a few seconds and exit.
            var args = e.Args;
            int i = Array.IndexOf(args, "--selftest");
            if (i >= 0)
            {
                var path = i + 1 < args.Length ? args[i + 1] : Path.Combine(Path.GetTempPath(), "ScriptRecorder-selftest.mp4");
                int code;
                try { code = RecorderService.SelfTest(path); }
                catch (Exception ex) { File.WriteAllText(path + ".log", ex.ToString()); code = 1; }
                Shutdown(code);
                return;
            }

            // Only one copy: a second launch just brings the first one forward.
            _single = new Mutex(true, "ScriptRecorder.SingleInstance.v1", out bool first);
            if (!first)
            {
                SignalFirstInstance();
                Shutdown(0);
                return;
            }

            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandled;
            Settings.Load();

            MainWin = new MainWindow();
            MainWin.Show();

            SetUpTray();
            SetUpHotkey();
            if (!Settings.Current.CameraOffByDefault13)
            {
                // The camera starts off; turn it on when you want the bubble.
                Settings.Current.Camera = false;
                Settings.Current.CameraOffByDefault13 = true;
            }
            CameraBubble.Shared.Follow();
            RecorderService.Shared.Saved += path => SavedToast.Show(path);

            // For screenshots of the app (used by the automated build): show every panel.
            if (args.Contains("--demo"))
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (args.Contains("--camera-test"))
                    {
                        CameraBubble.Shared.ShowTestPattern();
                        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                        t.Tick += (s2, e2) =>
                        {
                            t.Stop();
                            File.WriteAllText(Path.Combine(Path.GetTempPath(), "ScriptRecorder-camera-test.txt"), CameraBubble.Shared.CheckTestPattern());
                        };
                        t.Start();
                        return;
                    }
                    if (args.Contains("--editor")) { EditorWindow.ShowShared(); return; }
                    ScriptWindow.ShowShared();
                    if (args.Contains("--welcome")) new WelcomeWindow().Show();
                    else RecordingPill.Shared.ShowPill();
                }), DispatcherPriority.ApplicationIdle);
                return;
            }

            if (!Settings.Current.WelcomeShown)
            {
                Dispatcher.BeginInvoke(new Action(() => new WelcomeWindow { Owner = MainWin }.Show()), DispatcherPriority.ApplicationIdle);
            }
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // Keep running; show what went wrong in the main window.
            RecorderService.Shared.Error = e.Exception.Message;
            e.Handled = true;
        }

        // MARK: - Showing the main window

        public void ShowMain()
        {
            if (MainWin == null) return;
            MainWin.Show();
            if (MainWin.WindowState == WindowState.Minimized) MainWin.WindowState = WindowState.Normal;
            MainWin.Activate();
        }

        private const string ShowMessageName = "ScriptRecorder.ShowMain.v1";

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string name);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xffff);

        private static void SignalFirstInstance() =>
            PostMessage(HWND_BROADCAST, RegisterWindowMessage(ShowMessageName), IntPtr.Zero, IntPtr.Zero);

        // MARK: - Tray icon

        private void SetUpTray()
        {
            var iconStream = GetResourceStream(new Uri("pack://application:,,,/Assets/AppIcon.ico"))?.Stream;
            _tray = new Forms.NotifyIcon
            {
                Icon = iconStream != null ? new System.Drawing.Icon(iconStream) : System.Drawing.SystemIcons.Application,
                Text = "Script Recorder",
                Visible = true,
            };
            _tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) ShowMain(); };

            var menu = new Forms.ContextMenuStrip();
            var toggle = new Forms.ToolStripMenuItem("Start Recording\tCtrl+Shift+R", null, async (s, e) => await RecorderService.Shared.ToggleAsync());
            menu.Items.Add(toggle);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Show Script Recorder", null, (s, e) => ShowMain());
            menu.Items.Add("Show Script", null, (s, e) => ScriptWindow.ShowShared());
            menu.Items.Add("Show Notes", null, (s, e) => NotesWindow.ShowShared());
            menu.Items.Add("Open Recordings Folder", null, (s, e) => OpenFolder());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit Script Recorder", null, async (s, e) => await QuitAsync());
            menu.Opening += (s, e) => toggle.Text = (RecorderService.Shared.IsRecording ? "Stop Recording" : "Start Recording") + "\tCtrl+Shift+R";
            _tray.ContextMenuStrip = menu;
        }

        public static void OpenFolder()
        {
            var folder = Settings.Current.SaveFolder;
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }

        // MARK: - Ctrl+Shift+R from anywhere

        private const int HotkeyId = 0x5352;
        private const int PauseHotkeyId = 0x5253;

        private void SetUpHotkey()
        {
            var p = new HwndSourceParameters("ScriptRecorderHotkey") { Width = 0, Height = 0, WindowStyle = 0 };
            _hotkeyWindow = new HwndSource(p);
            uint showMsg = RegisterWindowMessage(ShowMessageName);
            _hotkeyWindow.AddHook((IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == Native.WM_HOTKEY && w.ToInt32() == HotkeyId)
                {
                    _ = RecorderService.Shared.ToggleAsync();
                    handled = true;
                }
                else if (msg == Native.WM_HOTKEY && w.ToInt32() == PauseHotkeyId)
                {
                    RecorderService.Shared.TogglePause();
                    handled = true;
                }
                else if ((uint)msg == showMsg)
                {
                    ShowMain();
                    handled = true;
                }
                return IntPtr.Zero;
            });
            if (!Native.RegisterHotKey(_hotkeyWindow.Handle, HotkeyId, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, 0x52 /* R */))
            {
                Debug.WriteLine("Ctrl+Shift+R is used by another app.");
            }
            if (!Native.RegisterHotKey(_hotkeyWindow.Handle, PauseHotkeyId, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, 0x50 /* P */))
            {
                Debug.WriteLine("Ctrl+Shift+P is used by another app.");
            }
        }

        // MARK: - Quitting (always works)

        /// <summary>
        /// Stops and saves a running recording (with a time limit), releases the camera,
        /// then exits. If anything hangs, the process exits anyway after 10 seconds.
        /// </summary>
        public async Task QuitAsync()
        {
            if (_quitting) return;
            _quitting = true;

            var watchdog = new Thread(() => { Thread.Sleep(10000); Environment.Exit(0); }) { IsBackground = true };
            watchdog.Start();

            try
            {
                if (RecorderService.Shared.IsRecording) await RecorderService.Shared.StopAsync(timeoutSeconds: 8);
                await CameraBubble.Shared.ShutdownAsync();
                Settings.Current.Save();
            }
            catch
            {
                // Quitting must not fail.
            }
            finally
            {
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
                if (_hotkeyWindow != null) { Native.UnregisterHotKey(_hotkeyWindow.Handle, HotkeyId); Native.UnregisterHotKey(_hotkeyWindow.Handle, PauseHotkeyId); _hotkeyWindow.Dispose(); }
                Shutdown(0);
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _tray?.Dispose();
            try { _single?.ReleaseMutex(); } catch { }
            base.OnExit(e);
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            // Windows is shutting down or signing out: save what we can.
            RecorderService.Shared.StopBlocking(5);
            Settings.Current.Save();
            base.OnSessionEnding(e);
        }
    }
}
