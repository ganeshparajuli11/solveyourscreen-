using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace ScriptRecorder
{
    public enum CaptureMode { Screen, Window, Area }
    public enum BubbleSize { Small, Medium, Large }

    /// <summary>All preferences, saved as JSON in %AppData%\ScriptRecorder\settings.json.</summary>
    [DataContract]
    public sealed class Settings : INotifyPropertyChanged
    {
        public static Settings Current { get; private set; } = new Settings();

        private static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScriptRecorder");
        private static string FilePath => Path.Combine(Folder, "settings.json");

        [DataMember] public CaptureMode Mode { get => _mode; set => Set(ref _mode, value); }
        [DataMember] public bool Camera { get => _camera; set => Set(ref _camera, value); }
        [DataMember] public string CameraName { get => _cameraName; set => Set(ref _cameraName, value); }
        [DataMember] public BubbleSize Bubble { get => _bubble; set => Set(ref _bubble, value); }
        [DataMember] public double BubbleX { get => _bubbleX; set => Set(ref _bubbleX, value); }
        [DataMember] public double BubbleY { get => _bubbleY; set => Set(ref _bubbleY, value); }
        [DataMember] public bool Microphone { get => _mic; set => Set(ref _mic, value); }
        [DataMember] public bool ComputerAudio { get => _sys; set => Set(ref _sys, value); }
        [DataMember] public bool ShowScript { get => _script; set => Set(ref _script, value); }
        [DataMember] public bool Countdown { get => _countdown; set => Set(ref _countdown, value); }
        [DataMember] public bool ShowCursor { get => _cursor; set => Set(ref _cursor, value); }
        [DataMember] public int FrameRate { get => _fps; set => Set(ref _fps, value == 30 ? 30 : 60); }
        [DataMember] public bool FullResolution { get => _full; set => Set(ref _full, value); }
        [DataMember] public string SaveFolder { get => _folder; set => Set(ref _folder, value); }
        [DataMember] public string ScriptText { get => _scriptText; set => Set(ref _scriptText, value); }
        [DataMember] public string NotesText { get => _notes; set => Set(ref _notes, value); }
        [DataMember] public double ScriptFontSize { get => _font; set => Set(ref _font, Math.Max(16, Math.Min(72, value))); }
        [DataMember] public double ScriptSpeed { get => _speed; set => Set(ref _speed, Math.Max(5, Math.Min(200, value))); }
        [DataMember] public bool ScrollOnRecord { get => _scrollOnRecord; set => Set(ref _scrollOnRecord, value); }
        /// <summary>From 1.3 the camera starts off; older settings are switched off once.</summary>
        [DataMember] public bool CameraOffByDefault13 { get => _camOff13; set => Set(ref _camOff13, value); }
        private bool _camOff13;
        [DataMember] public bool WelcomeShown { get => _welcome; set => Set(ref _welcome, value); }

        private CaptureMode _mode = CaptureMode.Screen;
        private bool _camera = false, _mic = true, _sys = false, _script = true, _countdown = true, _cursor = true;
        private bool _full = false, _scrollOnRecord = true, _welcome = false;
        private string _cameraName = "", _folder = DefaultFolder;
        private BubbleSize _bubble = BubbleSize.Medium;
        private double _bubbleX = double.NaN, _bubbleY = double.NaN;
        private int _fps = 60;
        private string _scriptText = DefaultScript, _notes = "";
        private double _font = 34, _speed = 40;

        public static string DefaultFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Script Recorder");

        private const string DefaultScript =
            "Hi everyone! Today I'm going to show you my project.\n\n" +
            "First, I'll explain the problem it solves.\n\n" +
            "Then I'll walk you through how it works, step by step.\n\n" +
            "Click Edit to write your own script. It scrolls like a teleprompter, " +
            "and it never appears in the video.";

        public event PropertyChangedEventHandler PropertyChanged;

        private void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            SaveSoon();
        }

        // Fill in defaults for fields missing from an older file.
        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            _mode = CaptureMode.Screen; _camera = false; _mic = true; _script = true; _countdown = true; _cursor = true;
            _cameraName = ""; _folder = DefaultFolder; _bubble = BubbleSize.Medium; _bubbleX = double.NaN; _bubbleY = double.NaN;
            _fps = 60; _scriptText = DefaultScript; _notes = ""; _font = 34; _speed = 40; _scrollOnRecord = true;
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    using (var s = File.OpenRead(FilePath))
                    {
                        var loaded = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(s);
                        if (loaded != null)
                        {
                            if (string.IsNullOrWhiteSpace(loaded._folder)) loaded._folder = DefaultFolder;
                            Current = loaded;
                        }
                    }
                }
            }
            catch
            {
                Current = new Settings(); // a broken file shouldn't stop the app
            }
        }

        private System.Windows.Threading.DispatcherTimer _saveTimer;

        private void SaveSoon()
        {
            if (System.Windows.Application.Current == null) return;
            if (_saveTimer == null)
            {
                _saveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); Save(); };
            }
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var tmp = FilePath + ".tmp";
                using (var s = File.Create(tmp))
                {
                    new DataContractJsonSerializer(typeof(Settings)).WriteObject(s, this);
                }
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch
            {
                // Not worth interrupting the user for.
            }
        }
    }
}
