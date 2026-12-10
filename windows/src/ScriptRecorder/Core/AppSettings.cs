using System;
using System.IO;
using System.Text.Json;

namespace ScriptRecorder.Core
{
    public enum SourceKind { Screen, Window, Area }

    /// <summary>Everything the user can set. Saved as JSON in %APPDATA%\ScriptRecorder.</summary>
    public sealed class AppSettings
    {
        public SourceKind Source { get; set; } = SourceKind.Screen;
        public bool Camera { get; set; } = true;
        public bool Microphone { get; set; } = true;
        public bool ComputerAudio { get; set; } = false;
        public bool ShowScript { get; set; } = true;
        public bool Countdown { get; set; } = true;
        public bool AutoScrollOnRecord { get; set; } = true;
        public int Fps { get; set; } = 60;
        public bool Limit1080p { get; set; } = false;
        public bool Hevc { get; set; } = false;
        public string? CameraDevice { get; set; }
        public string? MicrophoneDevice { get; set; }
        public int BubbleSize { get; set; } = 220;
        public int? BubbleX { get; set; }
        public int? BubbleY { get; set; }
        public string SaveFolder { get; set; } = DefaultSaveFolder();

        public string Script { get; set; } =
            "Hi everyone! Today I'm going to show you my project.\n\n" +
            "First, I'll explain the problem it solves.\n\n" +
            "Then I'll walk through the main screen and the key features.\n\n" +
            "Finally, I'll share what I'm working on next.\n\n" +
            "(Click Edit to replace this with your own script.)";
        public string Notes { get; set; } = "";
        public double ScriptFontSize { get; set; } = 30;
        public double ScriptSpeed { get; set; } = 40; // pixels per second
        public bool SeenWelcome { get; set; }

        public static string DefaultSaveFolder() =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Script Recorder");

        public static string SettingsPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScriptRecorder", "settings.json");

        private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

        public static AppSettings Load(string? path = null)
        {
            path ??= SettingsPath;
            try
            {
                if (File.Exists(path))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json);
                    if (s != null) return s.Sanitized();
                }
            }
            catch { /* a broken settings file should never stop the app */ }
            return new AppSettings();
        }

        public void Save(string? path = null)
        {
            path ??= SettingsPath;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
            }
            catch { }
        }

        public AppSettings Sanitized()
        {
            Fps = Fps is 30 or 60 ? Fps : 60;
            BubbleSize = Math.Clamp(BubbleSize, 120, 420);
            ScriptFontSize = Math.Clamp(ScriptFontSize, 14, 80);
            ScriptSpeed = Math.Clamp(ScriptSpeed, 5, 250);
            if (string.IsNullOrWhiteSpace(SaveFolder)) SaveFolder = DefaultSaveFolder();
            Script ??= "";
            Notes ??= "";
            return this;
        }
    }
}
