using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using ScriptRecorder.Core;
using ScriptRecorder.UI;

namespace ScriptRecorder
{
    public partial class MainWindow : Window
    {
        private readonly App _app;
        private bool _loading = true;
        private const int HotkeyId = 0x5352;

        public PixelRect? SelectedArea { get; private set; }

        public MainWindow(App app)
        {
            _app = app;
            InitializeComponent();
            SourceInitialized += OnSourceInitialized;
            Loaded += (_, _) => LoadFromSettings();
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            Native.ExcludeFromCapture(this);
            Native.RoundCorners(this);
            var hwnd = Native.Handle(this);
            HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
            if (!Native.RegisterHotKey(hwnd, HotkeyId, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, 0x52 /* R */))
                ShowError("Ctrl+Shift+R is already used by another app, so the shortcut is off. The buttons still work.");
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                handled = true;
                _app.ToggleRecording();
            }
            return IntPtr.Zero;
        }

        public void UnregisterHotkey() => Native.UnregisterHotKey(Native.Handle(this), HotkeyId);

        private void LoadFromSettings()
        {
            var s = _app.Settings;
            _loading = true;
            CameraSwitch.IsChecked = s.Camera;
            MicSwitch.IsChecked = s.Microphone;
            AudioSwitch.IsChecked = s.ComputerAudio;
            ScriptSwitch.IsChecked = s.ShowScript;
            CountdownSwitch.IsChecked = s.Countdown;
            Welcome.Visibility = s.SeenWelcome ? Visibility.Collapsed : Visibility.Visible;
            RefreshDisplays();
            (s.Source switch { SourceKind.Window => WindowTile, SourceKind.Area => AreaTile, _ => ScreenTile }).IsChecked = true;
            UpdateSourcePanels();
            UpdateSaveFolder();
            _loading = false;
        }

        public void UpdateSaveFolder() => SaveFolderText.Text = "Saved to  " + _app.Settings.SaveFolder;

        public void RefreshDisplays()
        {
            var displays = RecorderService.Displays();
            DisplayPicker.ItemsSource = displays;
            DisplayPicker.SelectedIndex = displays.Count > 0 ? 0 : -1;
        }

        private void RefreshWindowList()
        {
            var keep = (WindowList.SelectedItem as WindowInfo)?.Handle;
            var windows = RecorderService.Windows();
            WindowList.ItemsSource = windows;
            WindowList.SelectedItem = windows.FirstOrDefault(w => w.Handle == keep);
        }

        public SourceKind CurrentSource =>
            WindowTile.IsChecked == true ? SourceKind.Window : AreaTile.IsChecked == true ? SourceKind.Area : SourceKind.Screen;

        public DisplayInfo? SelectedDisplay => DisplayPicker.SelectedItem as DisplayInfo;
        public WindowInfo? SelectedWindow => WindowList.SelectedItem as WindowInfo;

        private void UpdateSourcePanels()
        {
            var k = CurrentSource;
            DisplayPicker.Visibility = k == SourceKind.Screen ? Visibility.Visible : Visibility.Collapsed;
            WindowPanel.Visibility = k == SourceKind.Window ? Visibility.Visible : Visibility.Collapsed;
            AreaPanel.Visibility = k == SourceKind.Area ? Visibility.Visible : Visibility.Collapsed;
            if (k == SourceKind.Window) RefreshWindowList();
            _app.UpdateAreaOutline();
        }

        private void Source_Checked(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            UpdateSourcePanels();
            _app.Settings.Source = CurrentSource;
            _app.SaveSettings();
            if (!_loading && CurrentSource == SourceKind.Area && SelectedArea == null) SelectArea();
        }

        private void DisplayPicker_SelectionChanged(object sender, SelectionChangedEventArgs e) => _app.UpdateBubbleDefault();

        private void RefreshWindows_Click(object sender, RoutedEventArgs e) => RefreshWindowList();

        private void SelectArea_Click(object sender, RoutedEventArgs e) => SelectArea();

        private void SelectArea()
        {
            Hide();
            var selector = new RegionSelectorWindow();
            selector.Finished += area =>
            {
                Show();
                Activate();
                if (area is PixelRect r)
                {
                    SelectedArea = r;
                    AreaLabel.Text = $"{r.Width} × {r.Height} px  (red dashed box)";
                    _app.UpdateAreaOutline();
                    _app.UpdateBubbleDefault();
                }
            };
            selector.Show();
        }

        private void Switch_Click(object sender, RoutedEventArgs e)
        {
            var s = _app.Settings;
            s.Camera = CameraSwitch.IsChecked == true;
            s.Microphone = MicSwitch.IsChecked == true;
            s.ComputerAudio = AudioSwitch.IsChecked == true;
            s.ShowScript = ScriptSwitch.IsChecked == true;
            s.Countdown = CountdownSwitch.IsChecked == true;
            _app.SaveSettings();
            if (sender == CameraSwitch) _app.UpdateCameraBubble();
            if (sender == ScriptSwitch) { if (s.ShowScript) _app.ShowScript(); else _app.HideScript(); }
        }

        public void SetRecordingState(bool recording, bool busy)
        {
            RecordLabel.Text = recording ? "Stop Recording" : "Start Recording";
            RecordButton.IsEnabled = !busy;
            ScreenTile.IsEnabled = WindowTile.IsEnabled = AreaTile.IsEnabled = !recording;
            CameraSwitch.IsEnabled = MicSwitch.IsEnabled = AudioSwitch.IsEnabled = !recording;
        }

        public void ShowError(string? message)
        {
            ErrorText.Text = message ?? "";
            ErrorText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Record_Click(object sender, RoutedEventArgs e) => _app.ToggleRecording();
        private void Script_Click(object sender, RoutedEventArgs e) => _app.ShowScript(edit: true);
        private void Notes_Click(object sender, RoutedEventArgs e) => _app.ShowNotes();
        private void Settings_Click(object sender, RoutedEventArgs e) => _app.ShowSettings();
        private void Help_Click(object sender, RoutedEventArgs e) => Welcome.Visibility = Visibility.Visible;
        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void Close_Click(object sender, RoutedEventArgs e) => _app.Quit();
        private void Quit_Click(object sender, RoutedEventArgs e) => _app.Quit();
        private void OpenFolder_Click(object sender, RoutedEventArgs e) => _app.OpenSaveFolder();

        private void DismissWelcome_Click(object sender, RoutedEventArgs e)
        {
            Welcome.Visibility = Visibility.Collapsed;
            _app.Settings.SeenWelcome = true;
            _app.SaveSettings();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // ×, Alt+F4 and taskbar "Close window" all quit the app properly
            // (a recording in progress is stopped and saved first).
            if (!_app.IsQuitting)
            {
                e.Cancel = true;
                _app.Quit();
            }
            base.OnClosing(e);
        }
    }
}
