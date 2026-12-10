using System;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ScriptRecorder.Core;
using global::Windows.Graphics.Imaging;
using global::Windows.Media.Capture;
using global::Windows.Media.Capture.Frames;

namespace ScriptRecorder.UI
{
    /// <summary>
    /// Live camera preview so you can place yourself. While recording, the camera is drawn straight into the video
    /// at this exact spot (the preview hides so the camera is free and it isn't captured twice).
    /// </summary>
    public sealed class CameraBubbleWindow : Window
    {
        private readonly Image _image = new() { Stretch = Stretch.UniformToFill };
        private readonly TextBlock _status = new() { Foreground = Brushes.White, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(18), VerticalAlignment = VerticalAlignment.Center };
        private readonly AppSettings _s;
        private readonly Action _save;
        private MediaCapture? _capture;
        private MediaFrameReader? _reader;
        private WriteableBitmap? _bitmap;
        private byte[]? _buffer;
        private int _busy;
        private bool _closing;

        public event Action? Moved;

        public CameraBubbleWindow(AppSettings s, Action save)
        {
            _s = s; _save = save;
            Title = "Camera";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false;
            Width = Height = 200;

            var grid = new Grid { Background = new SolidColorBrush(Color.FromRgb(30, 29, 36)) };
            grid.Children.Add(_status);
            grid.Children.Add(_image);
            _image.RenderTransformOrigin = new Point(0.5, 0.5);
            _image.RenderTransform = new ScaleTransform(-1, 1); // mirror like a selfie camera
            var ring = new Ellipse { Stroke = Brushes.White, StrokeThickness = 3 };
            var outer = new Grid();
            outer.Children.Add(new Border { Child = grid });
            outer.Children.Add(ring);
            outer.Clip = new EllipseGeometry(new Point(100, 100), 100, 100);
            Content = outer;
            SizeChanged += (_, _) => outer.Clip = new EllipseGeometry(new Point(ActualWidth / 2, ActualHeight / 2), ActualWidth / 2, ActualHeight / 2);

            MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            MouseLeftButtonUp += (_, _) => Remember();
            LocationChanged += (_, _) => Moved?.Invoke();

            var menu = new ContextMenu();
            foreach (var (label, px) in new[] { ("Small", 160), ("Medium", 220), ("Large", 300) })
            {
                var item = new MenuItem { Header = label };
                item.Click += (_, _) => { _s.BubbleSize = px; ApplySize(); Remember(); };
                menu.Items.Add(item);
            }
            ContextMenu = menu;
            ToolTip = "Drag to move. Right-click for size.";
        }

        public void ApplySize()
        {
            // BubbleSize is in physical pixels; convert to WPF units for this monitor.
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Width = Height = _s.BubbleSize / scale;
        }

        public void PlaceAt(PixelRect r) => Native.PlaceWindow(this, r);

        public PixelRect ScreenRect => Native.WindowRect(this);

        private void Remember()
        {
            var r = ScreenRect;
            _s.BubbleX = r.X; _s.BubbleY = r.Y;
            _save();
        }

        public async Task StartPreviewAsync(string? deviceId)
        {
            await StopPreviewAsync();
            _status.Text = "Starting camera…";
            try
            {
                var capture = new MediaCapture();
                var settings = new MediaCaptureInitializationSettings
                {
                    StreamingCaptureMode = StreamingCaptureMode.Video,
                    MemoryPreference = MediaCaptureMemoryPreference.Cpu,
                    SharingMode = MediaCaptureSharingMode.SharedReadOnly,
                };
                if (!string.IsNullOrEmpty(deviceId)) settings.VideoDeviceId = deviceId;
                await capture.InitializeAsync(settings);
                var source = capture.FrameSources.Values.FirstOrDefault(f => f.Info.SourceKind == MediaFrameSourceKind.Color)
                             ?? capture.FrameSources.Values.FirstOrDefault();
                if (source == null) { _status.Text = "No camera found"; capture.Dispose(); return; }
                var reader = await capture.CreateFrameReaderAsync(source);
                reader.FrameArrived += OnFrame;
                await reader.StartAsync();
                _capture = capture;
                _reader = reader;
                _status.Text = "";
            }
            catch (UnauthorizedAccessException)
            {
                _status.Text = "Camera is blocked. Turn on Settings › Privacy › Camera › Let desktop apps access your camera.";
            }
            catch (Exception ex)
            {
                _status.Text = "Camera unavailable: " + ex.Message;
            }
        }

        public async Task StopPreviewAsync()
        {
            var reader = _reader; var capture = _capture;
            _reader = null; _capture = null;
            try
            {
                if (reader != null) { reader.FrameArrived -= OnFrame; await reader.StopAsync(); reader.Dispose(); }
            }
            catch { }
            try { capture?.Dispose(); } catch { }
        }

        private void OnFrame(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
        {
            if (System.Threading.Interlocked.Exchange(ref _busy, 1) == 1) return; // drop frames while busy
            try
            {
                using var frame = sender.TryAcquireLatestFrame();
                var src = frame?.VideoMediaFrame?.SoftwareBitmap;
                if (src == null) { _busy = 0; return; }
                var bmp = SoftwareBitmap.Convert(src, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                int w = bmp.PixelWidth, h = bmp.PixelHeight;
                int needed = w * h * 4;
                if (_buffer == null || _buffer.Length != needed) _buffer = new byte[needed];
                bmp.CopyToBuffer(_buffer.AsBuffer());
                bmp.Dispose();
                Dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        if (_bitmap == null || _bitmap.PixelWidth != w || _bitmap.PixelHeight != h)
                        {
                            _bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
                            _image.Source = _bitmap;
                        }
                        _bitmap.WritePixels(new Int32Rect(0, 0, w, h), _buffer!, w * 4, 0);
                    }
                    finally { _busy = 0; }
                });
            }
            catch { _busy = 0; }
        }

        public void ForceClose() { _closing = true; Close(); }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_closing) { e.Cancel = true; Hide(); }
            base.OnClosing(e);
        }
    }
}
