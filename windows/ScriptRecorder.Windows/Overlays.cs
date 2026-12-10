using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ScriptRecorder
{
    internal static class WindowPixels
    {
        /// <summary>Places a window at a rectangle given in real screen pixels.</summary>
        public static void Place(Window w, Rect px)
        {
            var hwnd = new WindowInteropHelper(w).EnsureHandle();
            Native.SetWindowPos(hwnd, IntPtr.Zero, (int)px.X, (int)px.Y, (int)px.Width, (int)px.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        private const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

        /// <summary>Mouse clicks pass straight through the window.</summary>
        public static void ClickThrough(Window w)
        {
            var hwnd = new WindowInteropHelper(w).EnsureHandle();
            SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        }

        /// <summary>Not shown in Alt+Tab and doesn't steal focus when clicked.</summary>
        public static void ToolWindow(Window w, bool noActivate = true)
        {
            var hwnd = new WindowInteropHelper(w).EnsureHandle();
            int style = GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW;
            if (noActivate) style |= WS_EX_NOACTIVATE;
            SetWindowLong(hwnd, GWL_EXSTYLE, style);
        }

        public static Window Bare(bool topmost = true) => new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = topmost,
            ShowActivated = false,
        };
    }

    /// <summary>Full-screen overlay on the monitor under the mouse: drag to choose an area. Esc cancels.</summary>
    internal sealed class AreaSelector
    {
        public event Action<Rect> Selected;

        public void Begin()
        {
            Native.GetCursorPos(out var pt);
            var (_, monitor, _) = Native.MonitorAt(pt.X, pt.Y);

            var w = WindowPixels.Bare();
            w.ShowActivated = true;
            w.Cursor = Cursors.Cross;
            var canvas = new Canvas { Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)) };
            var box = new Rectangle
            {
                Stroke = Brushes.White, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 },
                Fill = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), Visibility = Visibility.Collapsed,
            };
            var size = new TextBlock { Foreground = Brushes.White, FontSize = 12, Background = new SolidColorBrush(Color.FromArgb(0xAA, 0, 0, 0)), Padding = new Thickness(6, 2, 6, 2), Visibility = Visibility.Collapsed };
            var hint = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xDD, 0x1C, 0x1C, 0x1E)), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 8, 14, 8),
                Child = new TextBlock { Text = "Drag to choose the area to record  ·  Esc to cancel", Foreground = Brushes.White, FontSize = 14 },
            };
            canvas.Children.Add(box);
            canvas.Children.Add(size);
            canvas.Children.Add(hint);
            w.Content = canvas;
            Native.HideFromRecordings(w);

            Point? start = null;
            w.Loaded += (s, e) =>
            {
                hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(hint, (w.ActualWidth - hint.DesiredSize.Width) / 2);
                Canvas.SetTop(hint, 40);
                w.Activate();
                w.Focus();
            };
            w.KeyDown += (s, e) => { if (e.Key == Key.Escape) w.Close(); };
            w.MouseLeftButtonDown += (s, e) =>
            {
                start = e.GetPosition(canvas);
                box.Visibility = Visibility.Visible;
                hint.Visibility = Visibility.Collapsed;
                w.CaptureMouse();
            };
            w.MouseMove += (s, e) =>
            {
                if (start == null) return;
                var p = e.GetPosition(canvas);
                var r = new Rect(start.Value, p);
                Canvas.SetLeft(box, r.X); Canvas.SetTop(box, r.Y);
                box.Width = r.Width; box.Height = r.Height;
                var px = ToPixels(w, r);
                size.Text = $"{(int)px.Width} × {(int)px.Height}";
                size.Visibility = Visibility.Visible;
                Canvas.SetLeft(size, r.X); Canvas.SetTop(size, Math.Max(0, r.Y - 24));
            };
            w.MouseLeftButtonUp += (s, e) =>
            {
                if (start == null) return;
                w.ReleaseMouseCapture();
                var r = new Rect(start.Value, e.GetPosition(canvas));
                var px = ToPixels(w, r);
                w.Close();
                if (px.Width >= 40 && px.Height >= 40) Selected?.Invoke(px);
            };

            w.SourceInitialized += (s, e) => WindowPixels.Place(w, monitor);
            w.Show();
            WindowPixels.Place(w, monitor);
        }

        private static Rect ToPixels(Visual v, Rect dip)
        {
            var a = v.PointToScreen(dip.TopLeft);
            var b = v.PointToScreen(dip.BottomRight);
            return new Rect(a, b);
        }
    }

    /// <summary>Dashed red outline around the chosen area. Click-through and never recorded.</summary>
    internal sealed class AreaBorder
    {
        public static AreaBorder Shared { get; } = new AreaBorder();
        private Window _w;

        public void Show(Rect px)
        {
            if (_w == null)
            {
                _w = WindowPixels.Bare();
                _w.Content = new Rectangle
                {
                    Stroke = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A)), StrokeThickness = 2,
                    StrokeDashArray = new DoubleCollection { 4, 3 },
                };
                Native.HideFromRecordings(_w);
                _w.SourceInitialized += (s, e) => WindowPixels.ClickThrough(_w);
            }
            _w.Show();
            WindowPixels.Place(_w, new Rect(px.X - 3, px.Y - 3, px.Width + 6, px.Height + 6));
        }

        public void Hide() => _w?.Hide();
    }

    /// <summary>Big 3-2-1 over the area being recorded. Esc or a click cancels. Never recorded.</summary>
    internal sealed class CountdownWindow
    {
        private readonly Rect _target;
        private TaskCompletionSource<bool> _tcs;
        private Window _w;

        public CountdownWindow(Rect targetPx) { _target = targetPx; }

        public Task<bool> RunAsync()
        {
            _tcs = new TaskCompletionSource<bool>();
            const double size = 180;
            var (_, monitor, _) = Native.MonitorAt((int)(_target.X + _target.Width / 2), (int)(_target.Y + _target.Height / 2));

            _w = WindowPixels.Bare();
            _w.ShowActivated = true;
            var number = new TextBlock { FontSize = 96, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var caption = new TextBlock { Text = "Esc to cancel", FontSize = 12, Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 26) };
            var g = new Grid();
            g.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(0xD0, 0x1C, 0x1C, 0x1E)) });
            g.Children.Add(number);
            g.Children.Add(caption);
            _w.Content = g;
            _w.Width = size; _w.Height = size;
            Native.HideFromRecordings(_w);
            _w.KeyDown += (s, e) => { if (e.Key == Key.Escape) Cancel(); };
            _w.MouseLeftButtonDown += (s, e) => Cancel();
            _w.Show();
            // Center on the recorded area (pixels); size follows the monitor's scale.
            var hwnd = new WindowInteropHelper(_w).Handle;
            var scale = VisualTreeHelper.GetDpi(_w).DpiScaleX;
            var px = size * scale;
            var cx = Math.Max(monitor.Left, Math.Min(monitor.Right - px, _target.X + (_target.Width - px) / 2));
            var cy = Math.Max(monitor.Top, Math.Min(monitor.Bottom - px, _target.Y + (_target.Height - px) / 2));
            Native.SetWindowPos(hwnd, IntPtr.Zero, (int)cx, (int)cy, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER);
            _w.Activate();

            int n = 3;
            number.Text = n.ToString();
            Pop(number);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) =>
            {
                n--;
                if (_tcs.Task.IsCompleted) { timer.Stop(); return; }
                if (n == 0)
                {
                    timer.Stop();
                    _w.Close();
                    // Give Windows a moment to remove the countdown from the screen.
                    _ = Task.Delay(120).ContinueWith(_ => _tcs.TrySetResult(true), TaskScheduler.FromCurrentSynchronizationContext());
                    return;
                }
                number.Text = n.ToString();
                Pop(number);
            };
            timer.Start();
            return _tcs.Task;
        }

        public void Cancel()
        {
            _w?.Close();
            _tcs?.TrySetResult(false);
        }

        private static void Pop(UIElement e)
        {
            var st = new ScaleTransform(1.25, 1.25);
            e.RenderTransformOrigin = new Point(0.5, 0.5);
            e.RenderTransform = st;
            var anim = new DoubleAnimation(1.25, 1, TimeSpan.FromMilliseconds(350)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(250)));
        }
    }
}
