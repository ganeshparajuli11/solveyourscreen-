using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ScreenRecorderLib;
using ScriptRecorder.Core;

namespace ScriptRecorder.UI
{
    /// <summary>What to record, worked out by the main window just before recording starts.</summary>
    public sealed class RecordingRequest
    {
        public SourceKind Kind { get; init; }
        public string? DisplayDeviceName { get; init; }      // Screen and Area
        public PixelRect DisplayBounds { get; init; }         // Screen and Area (physical pixels)
        public IntPtr WindowHandle { get; init; }             // Window
        public PixelRect AreaOnScreen { get; init; }          // Area (physical pixels)
        public PixelRect RecordedOnScreen { get; init; }      // what ends up in the video, on screen
        public bool Microphone { get; init; }
        public string? MicrophoneDevice { get; init; }
        public bool ComputerAudio { get; init; }
        public bool Camera { get; init; }
        public string? CameraDevice { get; init; }
        public PixelRect BubbleOnScreen { get; init; }
        public int Fps { get; init; } = 60;
        public bool Limit1080p { get; init; }
        public bool Hevc { get; init; }
        public string OutputPath { get; init; } = "";
    }

    public sealed record DisplayInfo(string DeviceName, string Name, PixelRect Bounds, PixelRect WorkArea, bool Primary)
    {
        public override string ToString() => $"{Name}  ({Bounds.Width}×{Bounds.Height}){(Primary ? "  · main" : "")}";
    }

    public sealed record WindowInfo(IntPtr Handle, string Title, string AppName)
    {
        public override string ToString() => string.IsNullOrEmpty(AppName) ? Title : $"{AppName} — {Title}";
    }

    public sealed record DeviceInfo(string? DeviceName, string Name)
    {
        public override string ToString() => Name;
    }

    /// <summary>Thin wrapper around ScreenRecorderLib (Windows Graphics Capture + Media Foundation).</summary>
    public sealed class RecorderService : IDisposable
    {
        private Recorder? _rec;
        private string? _path;

        public event Action<string>? Completed;
        public event Action<string>? Failed;
        public event Action<RecorderStatus>? StatusChanged;

        public bool IsActive => _rec != null;
        public RecorderStatus Status { get; private set; } = RecorderStatus.Idle;

        public static List<DisplayInfo> Displays()
        {
            var list = new List<DisplayInfo>();
            var screens = System.Windows.Forms.Screen.AllScreens;
            int n = 1;
            foreach (var s in screens.OrderByDescending(s => s.Primary).ThenBy(s => s.Bounds.X))
            {
                string name = s.Primary ? "Main display" : $"Display {++n}";
                list.Add(new DisplayInfo(s.DeviceName, name, Native.ToPixelRect(s.Bounds), Native.ToPixelRect(s.WorkingArea), s.Primary));
            }
            return list;
        }

        public static List<WindowInfo> Windows()
        {
            int me = Environment.ProcessId;
            var result = new List<WindowInfo>();
            foreach (var w in Recorder.GetWindows())
            {
                try
                {
                    if (w.Pid == me || string.IsNullOrWhiteSpace(w.Title) || !w.IsValidWindow() || w.IsMinmimized()) continue;
                    string app = "";
                    try { app = System.Diagnostics.Process.GetProcessById(w.Pid).ProcessName; } catch { }
                    result.Add(new WindowInfo(w.Handle, w.Title, Pretty(app)));
                }
                catch { /* windows can vanish while we look at them */ }
            }
            return result;
        }

        private static string Pretty(string process) =>
            string.IsNullOrEmpty(process) ? "" : char.ToUpperInvariant(process[0]) + process.Substring(1);

        public static List<DeviceInfo> Cameras()
        {
            var list = new List<DeviceInfo>();
            try { foreach (var c in Recorder.GetSystemVideoCaptureDevices()) list.Add(new DeviceInfo(c.DeviceName, c.FriendlyName)); } catch { }
            return list;
        }

        public static List<DeviceInfo> Microphones()
        {
            var list = new List<DeviceInfo> { new DeviceInfo(null, "Default microphone") };
            try { foreach (var m in Recorder.GetSystemAudioCaptureDevices()) list.Add(new DeviceInfo(m.DeviceName, m.FriendlyName)); } catch { }
            return list;
        }

        /// <summary>Output size: the recorded size, or scaled to fit 1920×1080. Always even.</summary>
        public static (int W, int H) OutputSize(PixelRect recorded, bool limit1080p)
        {
            double w = recorded.Width, h = recorded.Height;
            if (limit1080p && (w > 1920 || h > 1080))
            {
                double s = Math.Min(1920 / w, 1080 / h);
                w *= s; h *= s;
            }
            return (Math.Max(2, (int)w & ~1), Math.Max(2, (int)h & ~1));
        }

        public void Start(RecordingRequest req)
        {
            if (_rec != null) throw new InvalidOperationException("Already recording.");
            Directory.CreateDirectory(Path.GetDirectoryName(req.OutputPath)!);

            RecordingSourceBase source = req.Kind switch
            {
                SourceKind.Window => new WindowRecordingSource(req.WindowHandle)
                {
                    IsCursorCaptureEnabled = true,
                    IsBorderRequired = false,
                },
                SourceKind.Area => new DisplayRecordingSource(req.DisplayDeviceName)
                {
                    RecorderApi = RecorderApi.WindowsGraphicsCapture,
                    IsCursorCaptureEnabled = true,
                    IsBorderRequired = false,
                    SourceRect = ToScreenRect(Geometry.ToDisplayLocal(req.AreaOnScreen, req.DisplayBounds)),
                },
                _ => new DisplayRecordingSource(req.DisplayDeviceName)
                {
                    RecorderApi = RecorderApi.WindowsGraphicsCapture,
                    IsCursorCaptureEnabled = true,
                    IsBorderRequired = false,
                },
            };

            var (outW, outH) = OutputSize(req.RecordedOnScreen, req.Limit1080p);

            var overlays = new List<RecordingOverlayBase>();
            if (req.Camera && !req.BubbleOnScreen.IsEmpty)
            {
                var (x, y, size) = Geometry.CameraPlacement(req.BubbleOnScreen, req.RecordedOnScreen, outW, outH);
                if (size > 0)
                {
                    overlays.Add(new VideoCaptureOverlay(req.CameraDevice)
                    {
                        AnchorPoint = Anchor.TopLeft,
                        Offset = new ScreenSize(x, y),
                        Size = new ScreenSize(size, size),
                        Stretch = StretchMode.UniformToFill,
                    });
                }
            }

            var audioSources = new List<AudioSourceBase>();
            if (req.Microphone)
            {
                var mic = string.IsNullOrEmpty(req.MicrophoneDevice) ? new CaptureAudioSource() : new CaptureAudioSource(req.MicrophoneDevice);
                mic.IsAudioCaptureEnabled = true;
                audioSources.Add(mic);
            }
            if (req.ComputerAudio)
            {
                var loop = new LoopbackAudioSource();
                loop.IsAudioCaptureEnabled = true;
                audioSources.Add(loop);
            }

            var options = new RecorderOptions
            {
                SourceOptions = new SourceOptions { RecordingSources = new List<RecordingSourceBase> { source } },
                OutputOptions = new OutputOptions
                {
                    RecorderMode = RecorderMode.Video,
                    OutputFrameSize = new ScreenSize(outW, outH),
                    Stretch = StretchMode.Uniform,
                },
                AudioOptions = new AudioOptions
                {
                    IsAudioEnabled = audioSources.Count > 0,
                    Bitrate = AudioBitrate.bitrate_192kbps,
                    Channels = AudioChannels.Stereo,
                    AudioSources = audioSources,
                },
                VideoEncoderOptions = new VideoEncoderOptions
                {
                    Framerate = req.Fps,
                    IsFixedFramerate = false,
                    IsHardwareEncodingEnabled = true,
                    IsMp4FastStartEnabled = true,
                    IsLowLatencyEnabled = false,
                    Quality = 75,
                    Bitrate = 12_000 * 1000,
                    Encoder = req.Hevc
                        ? new H265VideoEncoder { BitrateMode = H265BitrateControlMode.Quality, EncoderProfile = H265Profile.Main }
                        : new H264VideoEncoder { BitrateMode = H264BitrateControlMode.Quality, EncoderProfile = H264Profile.High },
                },
                MouseOptions = new MouseOptions { IsMousePointerEnabled = true, IsMouseClicksDetected = false },
                OverlayOptions = new OverLayOptions { Overlays = overlays },
            };

            _path = req.OutputPath;
            var rec = Recorder.CreateRecorder(options);
            rec.OnRecordingComplete += (_, e) => Finish(() => Completed?.Invoke(e.FilePath ?? _path ?? ""));
            rec.OnRecordingFailed += (_, e) => Finish(() => Failed?.Invoke(e.Error ?? "Unknown error"));
            rec.OnStatusChanged += (_, e) =>
            {
                Status = e.Status;
                StatusChanged?.Invoke(e.Status);
            };
            _rec = rec;
            rec.Record(req.OutputPath);
        }

        private void Finish(Action notify)
        {
            var rec = _rec;
            _rec = null;
            Status = RecorderStatus.Idle;
            notify();
            try { rec?.Dispose(); } catch { }
        }

        public void Stop() => _rec?.Stop();
        public void Pause() => _rec?.Pause();
        public void Resume() => _rec?.Resume();

        private static ScreenRect ToScreenRect(PixelRect r) => new ScreenRect(r.X, r.Y, r.Width, r.Height);

        public void Dispose()
        {
            try { _rec?.Stop(); } catch { }
            try { _rec?.Dispose(); } catch { }
            _rec = null;
        }
    }
}
