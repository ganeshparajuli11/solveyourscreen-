using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Collections.Generic;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace ScriptRecorder
{
    /// <summary>
    /// Round camera bubble (like Loom). It's a normal window, so it IS in the recording.
    /// Drag it anywhere; right-click for size or to hide it.
    /// </summary>
    internal sealed class CameraBubble
    {
        public static CameraBubble Shared { get; } = new CameraBubble();

        private Window _w;
        private Rectangle _image;
        private ImageBrush _brush;
        private TextBlock _message;
        private int _frameBusy;
        private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
        private Settings S => Settings.Current;

        public bool IsShowing => _w != null && _w.IsVisible;
        public IntPtr Handle => _w == null ? IntPtr.Zero : new WindowInteropHelper(_w).Handle;
        public double PixelSize => _w == null ? 0 : DipSize * VisualTreeHelper.GetDpi(_w).DpiScaleX;

        private double DipSize => S.Bubble == BubbleSize.Small ? 150 : S.Bubble == BubbleSize.Large ? 290 : 210;

        /// <summary>Show or hide with the Camera setting.</summary>
        public void Follow()
        {
            S.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(Settings.Camera) || e.PropertyName == nameof(Settings.CameraName)) _ = UpdateAsync();
                if (e.PropertyName == nameof(Settings.Bubble)) Resize();
            };
            _ = UpdateAsync();
        }

        private async Task UpdateAsync()
        {
            if (S.Camera)
            {
                EnsureWindow();
                _w.Show();
                await StartCameraAsync();
            }
            else
            {
                _w?.Hide();
                await StopCameraAsync();
            }
        }

        private void EnsureWindow()
        {
            if (_w != null) return;
            _w = WindowPixels.Bare();
            _w.Width = _w.Height = DipSize;

            // The picture is painted with a brush: it fills the circle, stays centred and is mirrored
            // around the middle. (An Image wider than the circle was clipped to its left part first
            // and then mirrored away, leaving only a thin sliver at the right edge.)
            _brush = new ImageBrush { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center, RelativeTransform = new ScaleTransform(-1, 1, 0.5, 0.5) };
            _image = new Rectangle { Fill = _brush };
            _message = new TextBlock
            {
                Foreground = Brushes.White, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18),
                Text = "Starting camera…",
            };
            var grid = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E)) };
            grid.Children.Add(_message);
            grid.Children.Add(_image);
            var circle = new Border
            {
                Child = grid,
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(2),
            };
            // Clip to a circle that follows the window size.
            circle.SizeChanged += (s, e) =>
            {
                circle.CornerRadius = new CornerRadius(e.NewSize.Width / 2);
                grid.Clip = new EllipseGeometry(new Point(e.NewSize.Width / 2 - 2, e.NewSize.Height / 2 - 2), e.NewSize.Width / 2 - 2, e.NewSize.Height / 2 - 2);
            };
            _w.Content = circle;
            _w.Cursor = Cursors.SizeAll;
            _w.ToolTip = "Drag to move · Right-click for size";
            _w.MouseLeftButtonDown += (s, e) => { _w.DragMove(); SavePosition(); };
            _w.ContextMenu = MakeMenu();
            _w.SourceInitialized += (s, e) => { WindowPixels.ToolWindow(_w); RestorePosition(); };
        }

        private ContextMenu MakeMenu()
        {
            var menu = new ContextMenu();
            foreach (BubbleSize size in Enum.GetValues(typeof(BubbleSize)))
            {
                var item = new MenuItem { Header = size.ToString(), IsCheckable = true };
                item.Click += (s, e) => S.Bubble = size;
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var hide = new MenuItem { Header = "Hide Camera" };
            hide.Click += (s, e) => S.Camera = false;
            menu.Items.Add(hide);
            menu.Opened += (s, e) =>
            {
                foreach (var item in menu.Items.OfType<MenuItem>().Where(i => i.IsCheckable))
                    item.IsChecked = (string)item.Header == S.Bubble.ToString();
            };
            return menu;
        }

        private void Resize()
        {
            if (_w == null) return;
            _w.Width = _w.Height = DipSize;
            SavePosition();
        }

        private void RestorePosition()
        {
            var work = SystemParameters.WorkArea;
            double x = double.IsNaN(S.BubbleX) ? work.Left + 24 : S.BubbleX;
            double y = double.IsNaN(S.BubbleY) ? work.Bottom - DipSize - 24 : S.BubbleY;
            // Keep it on a screen if monitors changed.
            var virt = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (!virt.IntersectsWith(new Rect(x, y, DipSize, DipSize))) { x = work.Left + 24; y = work.Bottom - DipSize - 24; }
            _w.Left = x; _w.Top = y;
        }

        private void SavePosition()
        {
            if (_w == null) return;
            S.BubbleX = _w.Left;
            S.BubbleY = _w.Top;
        }

        /// <summary>Moves the bubble inside the recorded area (bottom-left) if it's outside.</summary>
        public void SnapInto(Rect targetPx)
        {
            if (!IsShowing) return;
            var hwnd = Handle;
            var b = Native.WindowBounds(hwnd);
            if (targetPx.Contains(b)) return;
            var margin = 24 * VisualTreeHelper.GetDpi(_w).DpiScaleX;
            var x = targetPx.Left + margin;
            var y = targetPx.Bottom - b.Height - margin;
            Native.SetWindowPos(hwnd, IntPtr.Zero, (int)x, (int)y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            SavePosition();
        }

        // MARK: - Camera (Windows MediaCapture, colour cameras only)

        private MediaCapture _capture;
        private MediaFrameReader _reader;
        private WriteableBitmap _bitmap;

        /// <summary>
        /// Finds a normal colour camera. Laptops often also have an infrared (Windows Hello)
        /// camera; that one gives a dark 8-bit picture and must never be used for the bubble.
        /// </summary>
        public static async Task<List<(MediaFrameSourceGroup group, MediaFrameSourceInfo info)>> ColorCamerasAsync()
        {
            var result = new List<(MediaFrameSourceGroup, MediaFrameSourceInfo)>();
            foreach (var g in await MediaFrameSourceGroup.FindAllAsync())
            {
                var info = g.SourceInfos.FirstOrDefault(i => i.SourceKind == MediaFrameSourceKind.Color && i.MediaStreamType == MediaStreamType.VideoPreview)
                        ?? g.SourceInfos.FirstOrDefault(i => i.SourceKind == MediaFrameSourceKind.Color && i.MediaStreamType == MediaStreamType.VideoRecord)
                        ?? g.SourceInfos.FirstOrDefault(i => i.SourceKind == MediaFrameSourceKind.Color);
                if (info == null) continue;
                if (LooksInfrared(g.DisplayName)) continue;
                result.Add((g, info));
            }
            return result;
        }

        private static bool LooksInfrared(string name)
        {
            var n = " " + (name ?? "").ToLowerInvariant() + " ";
            return n.Contains(" ir ") || n.Contains("infrared") || n.Contains(" ir camera") || n.Contains("hello");
        }

        private async Task StartCameraAsync()
        {
            await _lock.WaitAsync();
            try
            {
                await StopDeviceAsync();
                var cams = await ColorCamerasAsync();
                var pick = cams.FirstOrDefault(c => c.group.DisplayName == S.CameraName);
                if (pick.group == null) pick = cams.FirstOrDefault(c => c.info.DeviceInformation?.EnclosureLocation?.Panel == Windows.Devices.Enumeration.Panel.Front);
                if (pick.group == null) pick = cams.FirstOrDefault();
                if (pick.group == null)
                {
                    ShowMessage("No camera found.\nRight-click → Hide Camera");
                    return;
                }

                _capture = new MediaCapture();
                try
                {
                    await _capture.InitializeAsync(Init(pick.group, MediaCaptureSharingMode.ExclusiveControl));
                }
                catch
                {
                    // Another app has the camera: we can still watch, just not change its format.
                    _capture.Dispose();
                    _capture = new MediaCapture();
                    await _capture.InitializeAsync(Init(pick.group, MediaCaptureSharingMode.SharedReadOnly));
                }

                var source = _capture.FrameSources[pick.info.Id];
                var format = source.SupportedFormats
                    .Where(f => f.VideoFormat.Width >= 480 && f.VideoFormat.Width <= 1280)
                    .OrderByDescending(f => f.FrameRate.Denominator == 0 ? 0 : (double)f.FrameRate.Numerator / f.FrameRate.Denominator >= 24 ? 1 : 0)
                    .ThenByDescending(f => f.VideoFormat.Width)
                    .FirstOrDefault();
                if (format != null)
                {
                    try { await source.SetFormatAsync(format); } catch { /* shared mode: keep the current format */ }
                }

                // Ask Windows to convert every frame to BGRA, whatever the camera sends (NV12, YUY2, MJPEG…).
                _reader = await _capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8);
                _reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
                _reader.FrameArrived += OnFrameArrived;
                var status = await _reader.StartAsync();
                if (status != MediaFrameReaderStartStatus.Success)
                {
                    ShowMessage("Camera unavailable (" + status + ").");
                    return;
                }
                ShowMessage(null);
            }
            catch (UnauthorizedAccessException)
            {
                ShowMessage("Camera access is off.\nTurn on Settings › Privacy › Camera › Let desktop apps access your camera.");
            }
            catch (Exception ex)
            {
                ShowMessage("Camera unavailable.\nIs another app using it?");
                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                _lock.Release();
            }
        }

        private static MediaCaptureInitializationSettings Init(MediaFrameSourceGroup group, MediaCaptureSharingMode mode) =>
            new MediaCaptureInitializationSettings
            {
                SourceGroup = group,
                SharingMode = mode,
                MemoryPreference = MediaCaptureMemoryPreference.Cpu,
                StreamingCaptureMode = StreamingCaptureMode.Video,
            };

        private void OnFrameArrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
        {
            // Skip frames while the previous one is still being drawn (keeps CPU low).
            if (Interlocked.Exchange(ref _frameBusy, 1) == 1) return;
            try
            {
                using (var frame = sender.TryAcquireLatestFrame())
                {
                    var bmp = frame?.VideoMediaFrame?.SoftwareBitmap;
                    if (bmp == null) { Interlocked.Exchange(ref _frameBusy, 0); return; }
                    using (var bgra = bmp.BitmapPixelFormat == BitmapPixelFormat.Bgra8 ? SoftwareBitmap.Copy(bmp) : SoftwareBitmap.Convert(bmp, BitmapPixelFormat.Bgra8))
                    {
                        int w = bgra.PixelWidth, h = bgra.PixelHeight;
                        var buffer = new Windows.Storage.Streams.Buffer((uint)(w * h * 4));
                        bgra.CopyToBuffer(buffer);
                        var pixels = buffer.ToArray();
                        _w?.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            ShowFrame(pixels, w, h, w * 4);
                            Interlocked.Exchange(ref _frameBusy, 0);
                        }));
                    }
                }
            }
            catch
            {
                Interlocked.Exchange(ref _frameBusy, 0);
            }
        }

        /// <summary>Draws one BGRA frame into the bubble (also used by the automated test).</summary>
        public void ShowFrame(byte[] bgra, int width, int height, int stride)
        {
            if (_w == null) return;
            if (_bitmap == null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height)
            {
                _bitmap = new WriteableBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null);
                _brush.ImageSource = _bitmap;
            }
            _bitmap.WritePixels(new Int32Rect(0, 0, width, height), bgra, stride, 0);
            if (_image.Visibility != Visibility.Visible) { _message.Text = ""; _image.Visibility = Visibility.Visible; }
        }

        /// <summary>For the automated build: shows the bubble with a synthetic test picture.</summary>
        public void ShowTestPattern()
        {
            _testPattern = true;
            EnsureWindow();
            _w.Show();
            const int w = 640, h = 360;
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    px[i] = (byte)(x * 255 / w);       // blue rises left→right
                    px[i + 1] = 180;                    // green
                    px[i + 2] = (byte)(y * 255 / h);   // red rises top→bottom
                    px[i + 3] = 255;
                }
            ShowFrame(px, w, h, w * 4);
        }

        private bool _testPattern;

        /// <summary>
        /// For the automated build: draws the bubble off-screen and checks its pixels.
        /// The centre must show the picture (not black) and the picture must be mirrored.
        /// </summary>
        public string CheckTestPattern()
        {
            var root = (FrameworkElement)_w.Content;
            int size = (int)Math.Round(root.ActualWidth);
            if (size <= 0) return "FAIL bubble has no size";
            var rtb = new RenderTargetBitmap(size, size, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            rtb.Render(root);
            var px = new byte[size * size * 4];
            rtb.CopyPixels(px, size * 4, 0);
            (int b, int g, int r) At(int x, int y) { int i = (y * size + x) * 4; return (px[i], px[i + 1], px[i + 2]); }
            var c = At(size / 2, size / 2);
            var left = At(size / 4, size / 2);
            var right = At(size * 3 / 4, size / 2);
            var src = _brush.ImageSource as BitmapSource;
            var report = $"size {size}; centre BGR {c.b},{c.g},{c.r}; left blue {left.b}; right blue {right.b}; image {_image.ActualWidth:0}x{_image.ActualHeight:0} {_image.Visibility}; source {(src == null ? "none" : src.PixelWidth + "x" + src.PixelHeight)}; message '{_message.Text}'";
            try
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                using (var f = File.Create(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ScriptRecorder-camera-test.png"))) enc.Save(f);
            }
            catch { }
            if (c.g < 100) return "FAIL centre is dark: " + report;
            if (left.b <= right.b) return "FAIL picture is not mirrored: " + report;
            return "PASS " + report;
        }

        private void ShowMessage(string text)
        {
            if (_w == null || _testPattern) return;
            _w.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_testPattern) return;
                _message.Text = text ?? "";
                _image.Visibility = text == null ? Visibility.Visible : Visibility.Collapsed;
            }));
        }

        private async Task StopCameraAsync()
        {
            await _lock.WaitAsync();
            try { await StopDeviceAsync(); }
            finally { _lock.Release(); }
        }

        private async Task StopDeviceAsync()
        {
            var reader = _reader;
            var capture = _capture;
            _reader = null;
            _capture = null;
            try
            {
                if (reader != null)
                {
                    reader.FrameArrived -= OnFrameArrived;
                    await reader.StopAsync();
                    reader.Dispose();
                }
                capture?.Dispose();
            }
            catch
            {
                // Releasing the camera must never block quitting.
            }
        }

        /// <summary>Used when quitting: releases the camera, but never waits more than 2 seconds.</summary>
        public Task ShutdownAsync() => Task.WhenAny(StopCameraAsync(), Task.Delay(2000));
    }
}
