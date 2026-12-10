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
using FlashCap;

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
        private Image _image;
        private TextBlock _message;
        private CaptureDevice _device;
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

            _image = new Image { Stretch = Stretch.UniformToFill, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(-1, 1) }; // mirrored, like a mirror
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

        // MARK: - Camera

        private async Task StartCameraAsync()
        {
            await _lock.WaitAsync();
            try
            {
                if (_device != null) await StopDeviceAsync();
                var devices = new CaptureDevices();
                var all = devices.EnumerateDescriptors().Where(d => d.Characteristics.Length > 0).ToList();
                var descriptor = all.FirstOrDefault(d => d.Name == S.CameraName) ?? all.FirstOrDefault();
                if (descriptor == null)
                {
                    ShowMessage("No camera found.\nRight-click → Hide Camera");
                    return;
                }
                var format = Pick(descriptor.Characteristics);
                if (format == null)
                {
                    ShowMessage("This camera's format isn't supported.");
                    return;
                }
                _device = await descriptor.OpenAsync(format, new PixelBufferArrivedDelegate(OnFrame));
                await _device.StartAsync();
                ShowMessage(null);
            }
            catch (Exception ex)
            {
                ShowMessage("Camera unavailable.\nIs another app using it, or is camera access off in Windows Settings › Privacy › Camera?");
                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                _lock.Release();
            }
        }

        private static VideoCharacteristics Pick(VideoCharacteristics[] options)
        {
            // Prefer about 720p at 24–30 fps; JPEG and raw formats are both fine.
            return options
                .Where(c => c.PixelFormat != FlashCap.PixelFormats.Unknown)
                .OrderBy(c => (double)c.FramesPerSecond < 20 ? 1 : 0)
                .ThenBy(c => Math.Abs(c.Width - 1280))
                .ThenByDescending(c => (double)c.FramesPerSecond)
                .FirstOrDefault();
        }

        private void OnFrame(PixelBufferScope scope)
        {
            // Skip frames while the previous one is still being drawn (keeps CPU low).
            if (Interlocked.Exchange(ref _frameBusy, 1) == 1) return;
            try
            {
                var bytes = scope.Buffer.ExtractImage(); // BMP or JPEG
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 480;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit();
                bmp.Freeze();
                _w?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    _image.Source = bmp;
                    Interlocked.Exchange(ref _frameBusy, 0);
                }));
            }
            catch
            {
                Interlocked.Exchange(ref _frameBusy, 0);
            }
        }

        private void ShowMessage(string text)
        {
            if (_w == null) return;
            _message.Text = text ?? "";
            _image.Visibility = text == null ? Visibility.Visible : Visibility.Collapsed;
        }

        private async Task StopCameraAsync()
        {
            await _lock.WaitAsync();
            try { await StopDeviceAsync(); }
            finally { _lock.Release(); }
        }

        private async Task StopDeviceAsync()
        {
            var d = _device;
            _device = null;
            if (d == null) return;
            try
            {
                await d.StopAsync();
                d.Dispose();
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
