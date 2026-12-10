using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using ScriptRecorder.Core;

namespace ScriptRecorder.UI
{
    internal static class Ui
    {
        public static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(18, 17, 16));
        public static readonly Brush Ink2 = new SolidColorBrush(Color.FromRgb(27, 26, 24));
        public static readonly Brush Paper = new SolidColorBrush(Color.FromRgb(242, 237, 228));
        public static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(164, 157, 146));
        public static readonly Brush Red = new SolidColorBrush(Color.FromRgb(255, 59, 48));
        public static readonly Brush Line = new SolidColorBrush(Color.FromArgb(38, 242, 237, 228));

        public static Button Button(string text, RoutedEventHandler click, string style = "BaseButton", string? tip = null)
        {
            var b = new Button { Content = text, Style = (Style)Application.Current.FindResource(style), Margin = new Thickness(4, 0, 4, 0), ToolTip = tip };
            b.Click += click;
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            return b;
        }

        public static void Borderless(Window w, double caption = 36, bool resizable = false)
        {
            w.WindowStyle = WindowStyle.None;
            w.ResizeMode = resizable ? ResizeMode.CanResize : ResizeMode.NoResize;
            WindowChrome.SetWindowChrome(w, new WindowChrome
            {
                CaptionHeight = caption,
                ResizeBorderThickness = new Thickness(resizable ? 6 : 0),
                GlassFrameThickness = new Thickness(0),
                UseAeroCaptionButtons = false,
            });
        }
    }

    /// <summary>Notes panel: saved automatically, never recorded.</summary>
    public sealed class NotesWindow : Window
    {
        private readonly TextBox _box = new();
        private bool _closing;

        public NotesWindow(AppSettings s, Action save)
        {
            Title = "Notes (not recorded)";
            Width = 340; Height = 440; MinWidth = 240; MinHeight = 200;
            Topmost = true; ShowInTaskbar = false;
            Background = Ui.Ink;
            Ui.Borderless(this, 36, resizable: true);

            var root = new DockPanel();
            var head = new DockPanel { Height = 36, Margin = new Thickness(12, 0, 4, 0) };
            var close = Ui.Button("", (_, _) => Hide(), "IconButton", "Hide notes");
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            head.Children.Add(new TextBlock { Text = "Notes · never recorded", Foreground = Ui.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            _box.AcceptsReturn = true;
            _box.TextWrapping = TextWrapping.Wrap;
            _box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _box.FontSize = 15;
            _box.Margin = new Thickness(8, 0, 8, 8);
            _box.Text = s.Notes;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => { timer.Stop(); s.Notes = _box.Text; save(); };
            _box.TextChanged += (_, _) => { timer.Stop(); timer.Start(); };
            root.Children.Add(_box);
            Content = root;

            SourceInitialized += (_, _) => { Native.ExcludeFromCapture(this); Native.RoundCorners(this); };
        }

        public void ForceClose() { _closing = true; Close(); }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_closing) { e.Cancel = true; Hide(); }
            base.OnClosing(e);
        }
    }

    /// <summary>Small floating pill while recording: timer, pause/resume, stop. Never recorded.</summary>
    public sealed class PillWindow : Window
    {
        private readonly TextBlock _time = new() { FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        private readonly Ellipse _dot = new() { Width = 10, Height = 10, Fill = Ui.Red, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _pause;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
        private TimeSpan _elapsed;
        private DateTime _since;
        private bool _paused;

        public event Action? StopRequested;
        public event Action<bool>? PauseToggled;
        public event Action? ScriptRequested;

        public PillWindow()
        {
            Title = "Recording";
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = true; ShowInTaskbar = false;
            Background = Ui.Ink;
            Ui.Borderless(this, 44);

            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 6, 8, 6), Height = 32 };
            row.Children.Add(_dot);
            row.Children.Add(_time);
            _pause = Ui.Button("Pause", (_, _) => TogglePause(), "GhostButton");
            row.Children.Add(_pause);
            row.Children.Add(Ui.Button("Script", (_, _) => ScriptRequested?.Invoke(), "GhostButton", "Show or hide the script"));
            var stop = Ui.Button("Stop", (_, _) => StopRequested?.Invoke(), "RecordButton", "Stop and save (Ctrl+Shift+R)");
            stop.Padding = new Thickness(14, 6, 14, 6);
            row.Children.Add(stop);
            Content = new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Child = row };

            _timer.Tick += (_, _) => Render();
            SourceInitialized += (_, _) => { Native.ExcludeFromCapture(this); Native.RoundCorners(this); };
        }

        public void Begin()
        {
            _elapsed = TimeSpan.Zero; _since = DateTime.UtcNow; _paused = false;
            _pause.Content = "Pause";
            _dot.Opacity = 1;
            Render();
            _timer.Start();
        }

        public void End() => _timer.Stop();

        private void TogglePause()
        {
            _paused = !_paused;
            if (_paused) { _elapsed += DateTime.UtcNow - _since; _pause.Content = "Resume"; _dot.Opacity = 0.35; }
            else { _since = DateTime.UtcNow; _pause.Content = "Pause"; _dot.Opacity = 1; }
            PauseToggled?.Invoke(_paused);
            Render();
        }

        private void Render()
        {
            var t = _paused ? _elapsed : _elapsed + (DateTime.UtcNow - _since);
            _time.Text = TimeText.Clock(t);
        }
    }

    /// <summary>3-2-1 countdown. It finishes before capture starts, so it never appears in the video.</summary>
    public sealed class CountdownWindow : Window
    {
        private readonly TextBlock _num = new() { FontSize = 96, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private int _n = 3;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
        public event Action? Done;

        public CountdownWindow()
        {
            Width = 200; Height = 200;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var circle = new Border { CornerRadius = new CornerRadius(100), Background = new SolidColorBrush(Color.FromArgb(220, 18, 17, 16)), BorderBrush = Ui.Red, BorderThickness = new Thickness(4), Child = _num };
            Content = circle;
            _num.Text = "3";
            _timer.Tick += (_, _) =>
            {
                _n--;
                if (_n <= 0) { _timer.Stop(); Close(); Done?.Invoke(); }
                else _num.Text = _n.ToString();
            };
            KeyDown += (_, e) => { if (e.Key == Key.Escape) { _timer.Stop(); Close(); } };
            Loaded += (_, _) => _timer.Start();
        }

        public void Cancel() { _timer.Stop(); Close(); }
    }

    /// <summary>Full-screen overlay to drag out the area to record (physical pixels). Esc cancels.</summary>
    public sealed class RegionSelectorWindow : Window
    {
        private readonly Canvas _canvas = new() { Background = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), Cursor = Cursors.Cross };
        private readonly Rectangle _sel = new() { Stroke = Ui.Red, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromArgb(25, 255, 255, 255)), Visibility = Visibility.Collapsed };
        private readonly TextBlock _hint = new() { Text = "Drag to choose the area to record. Press Esc to cancel.", Foreground = Brushes.White, FontSize = 18 };
        private Point? _start;
        private bool _done;

        public event Action<PixelRect?>? Finished;

        public RegionSelectorWindow()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false;
            _canvas.Children.Add(_sel);
            _canvas.Children.Add(_hint);
            Content = _canvas;

            SourceInitialized += (_, _) =>
            {
                var v = System.Windows.Forms.SystemInformation.VirtualScreen;
                Native.PlaceWindow(this, new PixelRect(v.X, v.Y, v.Width, v.Height));
            };
            Loaded += (_, _) =>
            {
                Activate(); Focus();
                Canvas.SetLeft(_hint, Math.Max(20, ActualWidth / 2 - 230));
                Canvas.SetTop(_hint, 60);
            };
            MouseLeftButtonDown += (_, e) => { _start = e.GetPosition(_canvas); _sel.Visibility = Visibility.Visible; Update(_start.Value); CaptureMouse(); };
            MouseMove += (_, e) => { if (_start != null) Update(e.GetPosition(_canvas)); };
            MouseLeftButtonUp += (_, e) =>
            {
                ReleaseMouseCapture();
                if (_start is not Point a) return;
                var b = e.GetPosition(_canvas);
                _start = null;
                var pa = PointToScreen(a); var pb = PointToScreen(b); // physical pixels
                var r = PixelRect.FromPoints((int)pa.X, (int)pa.Y, (int)pb.X, (int)pb.Y);
                if (r.Width < 20 || r.Height < 20) { _sel.Visibility = Visibility.Collapsed; return; }
                Finish(r.EvenSized());
            };
            KeyDown += (_, e) => { if (e.Key == Key.Escape) Finish(null); };
            MouseRightButtonUp += (_, _) => Finish(null);
        }

        private void Update(Point p)
        {
            if (_start is not Point s) return;
            Canvas.SetLeft(_sel, Math.Min(s.X, p.X));
            Canvas.SetTop(_sel, Math.Min(s.Y, p.Y));
            _sel.Width = Math.Abs(p.X - s.X);
            _sel.Height = Math.Abs(p.Y - s.Y);
        }

        private void Finish(PixelRect? r)
        {
            if (_done) return;
            _done = true;
            Close();
            Finished?.Invoke(r);
        }
    }

    /// <summary>Red dashed outline drawn just outside the chosen area, so it is never inside the video.</summary>
    public sealed class OutlineWindow : Window
    {
        private const int Pad = 6;

        public OutlineWindow()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            IsHitTestVisible = false; Focusable = false;
            Content = new Rectangle { Stroke = Ui.Red, StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 3 }, Margin = new Thickness(1) };
            SourceInitialized += (_, _) => Native.ExcludeFromCapture(this);
        }

        public void ShowAround(PixelRect area)
        {
            if (!IsVisible) Show();
            Native.PlaceWindow(this, new PixelRect(area.X - Pad, area.Y - Pad, area.Width + Pad * 2, area.Height + Pad * 2));
        }
    }

    /// <summary>"Saved" pop-up in the bottom-right corner.</summary>
    public sealed class ToastWindow : Window
    {
        public ToastWindow(string path, Action open, Action reveal)
        {
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            Background = Ui.Ink;
            Ui.Borderless(this, 0);

            var stack = new StackPanel { Margin = new Thickness(16, 14, 16, 14), MaxWidth = 380 };
            stack.Children.Add(new TextBlock { Text = "Recording saved", FontWeight = FontWeights.SemiBold, FontSize = 14 });
            stack.Children.Add(new TextBlock { Text = System.IO.Path.GetFileName(path), Foreground = Ui.Muted, FontSize = 12, Margin = new Thickness(0, 4, 0, 12), TextTrimming = TextTrimming.CharacterEllipsis });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.Button("Open", (_, _) => { open(); Close(); }, "RecordButton"));
            row.Children.Add(Ui.Button("Show in folder", (_, _) => { reveal(); Close(); }));
            row.Children.Add(Ui.Button("Close", (_, _) => Close(), "GhostButton"));
            stack.Children.Add(row);
            Content = new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Child = stack };

            Loaded += (_, _) =>
            {
                var wa = SystemParameters.WorkArea;
                Left = wa.Right - ActualWidth - 16;
                Top = wa.Bottom - ActualHeight - 16;
            };
            SourceInitialized += (_, _) => { Native.ExcludeFromCapture(this); Native.RoundCorners(this); };
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            t.Tick += (_, _) => { t.Stop(); if (IsVisible) Close(); };
            t.Start();
        }
    }
}
