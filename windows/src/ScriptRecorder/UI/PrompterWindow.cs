using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using ScriptRecorder.Core;

namespace ScriptRecorder.UI
{
    /// <summary>
    /// Teleprompter panel. Sits under the webcam, scrolls on its own, and is excluded from every capture.
    /// Space or click = play/pause, mouse wheel or drag = move by hand.
    /// </summary>
    public sealed class PrompterWindow : Window
    {
        private readonly AppSettings _s;
        private readonly Action _save;
        private readonly TextBlock _text = new();
        private readonly TextBox _editor = new();
        private readonly Canvas _canvas = new() { ClipToBounds = true, Background = Brushes.Transparent };
        private readonly Border _band = new() { IsHitTestVisible = false };
        private readonly TranslateTransform _shift = new();
        private readonly Button _playButton;
        private readonly ToggleButton _editButton;
        private double _offset;
        private TimeSpan _lastTick = TimeSpan.Zero;
        private Point? _dragStart;
        private double _dragOffset;

        private const double ReadingLine = 0.18;

        public bool IsScrolling { get; private set; }
        public event Action? PlaceUnderCameraRequested;

        public PrompterWindow(AppSettings settings, Action save)
        {
            _s = settings;
            _save = save;
            Title = "Script (not recorded)";
            Width = 640; Height = 260;
            MinWidth = 380; MinHeight = 160;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            Topmost = true;
            ShowInTaskbar = false;
            Background = new SolidColorBrush(Color.FromRgb(10, 10, 11));
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Toolbar
            var bar = new DockPanel { Margin = new Thickness(8, 0, 6, 0), LastChildFill = false };
            _playButton = IconButton("", "Start / pause scrolling (Space)", (_, _) => Toggle());
            bar.Children.Add(_playButton);
            bar.Children.Add(IconButton("", "Back to the start", (_, _) => { Pause(); _offset = 0; Apply(); }));
            bar.Children.Add(Label("Speed"));
            bar.Children.Add(MakeSlider(5, 200, _s.ScriptSpeed, v => { _s.ScriptSpeed = v; }));
            bar.Children.Add(Label("Size"));
            bar.Children.Add(MakeSlider(14, 72, _s.ScriptFontSize, v => { _s.ScriptFontSize = v; ApplyFont(); }));

            var close = IconButton("", "Hide the script", (_, _) => Hide());
            DockPanel.SetDock(close, Dock.Right);
            bar.Children.Add(close);
            _editButton = new ToggleButton
            {
                Content = "Edit", Margin = new Thickness(4, 0, 4, 0), Padding = new Thickness(10, 3, 10, 3),
                Background = new SolidColorBrush(Color.FromRgb(38, 36, 33)), Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(60, 242, 237, 228)), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Edit the script text",
            };
            WindowChrome.SetIsHitTestVisibleInChrome(_editButton, true);
            _editButton.Checked += (_, _) => SetEditing(true);
            _editButton.Unchecked += (_, _) => SetEditing(false);
            DockPanel.SetDock(_editButton, Dock.Right);
            bar.Children.Add(_editButton);
            var cam = IconButton("", "Move under the camera", (_, _) => PlaceUnderCameraRequested?.Invoke());
            DockPanel.SetDock(cam, Dock.Right);
            bar.Children.Add(cam);
            root.Children.Add(bar);

            // Teleprompter body
            _text.Foreground = Brushes.White;
            _text.FontWeight = FontWeights.SemiBold;
            _text.TextWrapping = TextWrapping.Wrap;
            _text.TextAlignment = TextAlignment.Center;
            _text.RenderTransform = _shift;
            _band.Background = new SolidColorBrush(Color.FromArgb(40, 255, 176, 32));
            _canvas.Children.Add(_band);
            _canvas.Children.Add(_text);
            _canvas.SizeChanged += (_, _) => Layout();
            _canvas.MouseLeftButtonDown += (_, e) => { _dragStart = e.GetPosition(_canvas); _dragOffset = _offset; _canvas.CaptureMouse(); };
            _canvas.MouseMove += (_, e) =>
            {
                if (_dragStart is Point p && e.LeftButton == MouseButtonState.Pressed)
                {
                    _offset = Math.Max(0, _dragOffset - (e.GetPosition(_canvas).Y - p.Y));
                    Apply();
                }
            };
            _canvas.MouseLeftButtonUp += (_, e) =>
            {
                if (_dragStart is Point p && Math.Abs(e.GetPosition(_canvas).Y - p.Y) < 4) Toggle();
                _dragStart = null;
                _canvas.ReleaseMouseCapture();
            };
            _canvas.MouseWheel += (_, e) => { _offset = Math.Max(0, _offset - e.Delta / 3.0); Apply(); };
            Grid.SetRow(_canvas, 1);
            root.Children.Add(_canvas);

            _editor.AcceptsReturn = true;
            _editor.TextWrapping = TextWrapping.Wrap;
            _editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _editor.FontSize = 15;
            _editor.Visibility = Visibility.Collapsed;
            _editor.Margin = new Thickness(8);
            Grid.SetRow(_editor, 1);
            root.Children.Add(_editor);

            Content = root;
            _text.Text = _s.Script;
            ApplyFont();

            SourceInitialized += (_, _) => { Native.ExcludeFromCapture(this); Native.RoundCorners(this); };
            KeyDown += (_, e) => { if (e.Key == Key.Space && !_editButton.IsChecked.GetValueOrDefault()) { Toggle(); e.Handled = true; } };
            CompositionTarget.Rendering += OnRendering;
        }

        private bool _closing;

        /// <summary>Really closes the window (used when the app quits). Otherwise closing only hides it.</summary>
        public void ForceClose()
        {
            if (_editButton.IsChecked == true) SetEditing(false);
            CompositionTarget.Rendering -= OnRendering;
            _closing = true;
            Close();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_closing) { e.Cancel = true; Hide(); }
            base.OnClosing(e);
        }

        public void SetEditing(bool editing)
        {
            if (_editButton.IsChecked != editing) _editButton.IsChecked = editing;
            if (editing)
            {
                Pause();
                _editor.Text = _s.Script;
                _editor.Visibility = Visibility.Visible;
                _canvas.Visibility = Visibility.Collapsed;
                _editor.Focus();
            }
            else
            {
                _s.Script = _editor.Text;
                _text.Text = _s.Script.Length == 0 ? "Your script is empty. Click Edit to write it." : _s.Script;
                _editor.Visibility = Visibility.Collapsed;
                _canvas.Visibility = Visibility.Visible;
                _save();
                Layout();
            }
        }

        public void Play() { if (_editButton.IsChecked == true) return; IsScrolling = true; _lastTick = TimeSpan.Zero; _playButton.Content = ""; }
        public void Pause() { IsScrolling = false; _playButton.Content = ""; }
        public void Toggle() { if (IsScrolling) Pause(); else Play(); }

        private void OnRendering(object? sender, EventArgs e)
        {
            if (!IsScrolling || !IsVisible) { _lastTick = TimeSpan.Zero; return; }
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (_lastTick != TimeSpan.Zero)
            {
                double dt = (now - _lastTick).TotalSeconds;
                if (dt > 0 && dt < 0.25) { _offset += _s.ScriptSpeed * dt; Apply(); }
            }
            _lastTick = now;
        }

        private void ApplyFont()
        {
            _text.FontSize = _s.ScriptFontSize;
            _text.LineHeight = _s.ScriptFontSize * 1.35;
            Layout();
        }

        private void Layout()
        {
            double w = Math.Max(50, _canvas.ActualWidth - 40);
            _text.Width = w;
            Canvas.SetLeft(_text, 20);
            double line = _canvas.ActualHeight * ReadingLine;
            Canvas.SetTop(_text, line);
            _band.Width = _canvas.ActualWidth;
            _band.Height = _s.ScriptFontSize * 1.4;
            Canvas.SetTop(_band, line - _s.ScriptFontSize * 0.05);
            Apply();
        }

        private void Apply() => _shift.Y = -_offset;

        private static TextBlock Label(string text) => new()
        {
            Text = text, Foreground = new SolidColorBrush(Color.FromRgb(164, 157, 146)), FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0),
        };

        private static Slider MakeSlider(double min, double max, double value, Action<double> changed)
        {
            var sl = new Slider { Minimum = min, Maximum = max, Value = value, Width = 80, VerticalAlignment = VerticalAlignment.Center };
            sl.ValueChanged += (_, e) => changed(e.NewValue);
            WindowChrome.SetIsHitTestVisibleInChrome(sl, true);
            return sl;
        }

        private static Button IconButton(string glyph, string tip, RoutedEventHandler click)
        {
            var b = new Button
            {
                Content = glyph, ToolTip = tip,
                Style = (Style)Application.Current.FindResource("IconButton"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            b.Click += click;
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            return b;
        }
    }
}
