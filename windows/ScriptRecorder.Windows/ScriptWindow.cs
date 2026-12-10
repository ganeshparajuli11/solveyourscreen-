using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace ScriptRecorder
{
    /// <summary>
    /// Dark teleprompter panel. Hidden from every recording by Windows itself.
    /// Space or click pauses, mouse wheel scrolls by hand, Edit to change the text.
    /// </summary>
    internal sealed class ScriptWindow : Window
    {
        public static ScriptWindow Shared { get; private set; }

        public static void ShowShared()
        {
            if (Shared == null)
            {
                Shared = new ScriptWindow();
                Shared.Closed += (s, e) => Shared = null;
                Shared.Show();
                Shared.PlaceUnderCamera();
            }
            else
            {
                Shared.Show();
                Shared.Activate();
            }
        }

        private readonly ScrollViewer _scroller;
        private readonly TextBlock _reader;
        private readonly TextBox _editor;
        private readonly Button _playButton;
        private readonly ToggleButton _editButton;
        private bool _scrolling;
        private DateTime _lastTick;
        private Settings S => Settings.Current;

        public ScriptWindow()
        {
            Title = "Script";
            Width = 720; Height = 280;
            MinWidth = 360; MinHeight = 160;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            Topmost = true;
            ShowInTaskbar = false;
            Native.HideFromRecordings(this);

            // Toolbar
            var bar = new DockPanel { Height = 38, LastChildFill = false, Margin = new Thickness(10, 0, 10, 0) };
            _playButton = IconButton("", "Play / pause (Space)", (s, e) => SetScrolling(!_scrolling));
            var restart = IconButton("", "Back to the top", (s, e) => _scroller.ScrollToTop());
            bar.Children.Add(_playButton);
            bar.Children.Add(restart);
            bar.Children.Add(Label("Speed"));
            bar.Children.Add(MakeSlider(nameof(Settings.ScriptSpeed), 5, 200));
            bar.Children.Add(Label("Size"));
            bar.Children.Add(MakeSlider(nameof(Settings.ScriptFontSize), 16, 72));

            var close = IconButton("", "Close", (s, e) => Hide());
            DockPanel.SetDock(close, Dock.Right);
            bar.Children.Add(close);
            _editButton = new ToggleButton
            {
                Content = new TextBlock { Text = "Edit", FontSize = 12, Foreground = Brushes.White, Margin = new Thickness(10, 3, 10, 3) },
                Style = (Style)Application.Current.FindResource("Option"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0),
                ToolTip = "Write or paste your script",
            };
            _editButton.Checked += (s, e) => SetEditing(true);
            _editButton.Unchecked += (s, e) => SetEditing(false);
            DockPanel.SetDock(_editButton, Dock.Right);
            bar.Children.Add(_editButton);
            var notes = IconButton("", "Notes", (s, e) => NotesWindow.ShowShared());
            DockPanel.SetDock(notes, Dock.Right);
            bar.Children.Add(notes);
            bar.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            bar.Background = Brushes.Transparent;

            // Reader
            _reader = new TextBlock
            {
                Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontWeight = FontWeights.SemiBold,
                LineHeight = double.NaN, Margin = new Thickness(40, 0, 40, 0),
            };
            _reader.SetBinding(TextBlock.TextProperty, new Binding(nameof(Settings.ScriptText)) { Source = S });
            _reader.SetBinding(TextBlock.FontSizeProperty, new Binding(nameof(Settings.ScriptFontSize)) { Source = S });

            // Padding so the first and last lines can reach the reading line.
            var padded = new StackPanel();
            var topPad = new Border();
            var bottomPad = new Border();
            padded.Children.Add(topPad);
            padded.Children.Add(_reader);
            padded.Children.Add(bottomPad);

            _scroller = new ScrollViewer { Content = padded, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
            _scroller.SizeChanged += (s, e) => { topPad.Height = e.NewSize.Height * 0.25; bottomPad.Height = e.NewSize.Height * 0.7; };
            _scroller.PreviewMouseWheel += (s, e) => SetScrolling(false);
            _scroller.MouseLeftButtonUp += (s, e) => SetScrolling(!_scrolling);

            // Soft fade top and bottom, and a small marker for the reading line.
            var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 0, 0, 0), 0));
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0.18));
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0.6));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 0, 0, 0), 1));
            _scroller.OpacityMask = fade;

            var marker = new TextBlock { Text = "▶", Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A)), FontSize = 10, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 0, 0, 0) };
            _scroller.SizeChanged += (s, e) => marker.Margin = new Thickness(14, e.NewSize.Height * 0.25 + S.ScriptFontSize * 0.45, 0, 0);

            // Editor
            _editor = new TextBox
            {
                Background = new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x26)), Foreground = Brushes.White, CaretBrush = Brushes.White,
                BorderThickness = new Thickness(0), AcceptsReturn = true, AcceptsTab = false, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 16, Padding = new Thickness(16),
                FontFamily = new FontFamily("Segoe UI"), Visibility = Visibility.Collapsed,
            };
            _editor.SetBinding(TextBox.TextProperty, new Binding(nameof(Settings.ScriptText)) { Source = S, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });

            var body = new Grid();
            body.Children.Add(_scroller);
            body.Children.Add(marker);
            body.Children.Add(_editor);

            var root = new DockPanel();
            DockPanel.SetDock(bar, Dock.Top);
            root.Children.Add(bar);
            root.Children.Add(body);

            Content = new Border
            {
                Background = Brushes.Black, CornerRadius = new CornerRadius(14), Child = root,
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
                Padding = new Thickness(0, 0, 0, 8),
            };

            KeyDown += (s, e) =>
            {
                if (_editButton.IsChecked == true) return;
                if (e.Key == Key.Space) { SetScrolling(!_scrolling); e.Handled = true; }
                if (e.Key == Key.Up) { _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset - 40); }
                if (e.Key == Key.Down) { _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + 40); }
            };
            CompositionTarget.Rendering += OnFrame;
            Closed += (s, e) => CompositionTarget.Rendering -= OnFrame;
        }

        /// <summary>Top-center of the screen, right under a typical laptop webcam, so your eyes stay near the lens.</summary>
        public void PlaceUnderCamera()
        {
            var work = SystemParameters.WorkArea;
            Width = Math.Min(760, work.Width * 0.5);
            Height = 260;
            Left = work.Left + (work.Width - Width) / 2;
            Top = work.Top + 6;
        }

        public void SetScrolling(bool on)
        {
            _scrolling = on && _editButton.IsChecked != true;
            _lastTick = DateTime.UtcNow;
            ((TextBlock)_playButton.Content).Text = _scrolling ? "" : "";
        }

        private void SetEditing(bool editing)
        {
            if (editing) SetScrolling(false);
            _editor.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            _scroller.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
            if (editing) { Activate(); _editor.Focus(); _editor.CaretIndex = _editor.Text.Length; }
        }

        private void OnFrame(object sender, EventArgs e)
        {
            var now = DateTime.UtcNow;
            var dt = (now - _lastTick).TotalSeconds;
            _lastTick = now;
            if (!_scrolling || dt <= 0 || dt > 0.25) return;
            // Speed is in pixels per second, scaled a little with the text size.
            var step = S.ScriptSpeed * (S.ScriptFontSize / 34.0) * dt;
            _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + step);
            if (_scroller.VerticalOffset >= _scroller.ScrollableHeight - 0.5) SetScrolling(false);
        }

        // MARK: - Small builders

        private static Button IconButton(string glyph, string tip, RoutedEventHandler click)
        {
            var b = new Button
            {
                Style = (Style)Application.Current.FindResource("Plain"),
                Content = new TextBlock { Text = glyph, Style = (Style)Application.Current.FindResource("Icon"), FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(0xC7, 0xC7, 0xCC)) },
                Width = 30, Height = 30, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center,
            };
            b.Click += click;
            return b;
        }

        private static TextBlock Label(string text) => new TextBlock
        {
            Text = text, Style = (Style)Application.Current.FindResource("Dim"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0),
        };

        private Slider MakeSlider(string property, double min, double max)
        {
            var slider = new Slider { Minimum = min, Maximum = max, Width = 90, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            slider.SetBinding(RangeBase.ValueProperty, new Binding(property) { Source = S, Mode = BindingMode.TwoWay });
            return slider;
        }
    }

    /// <summary>Free-form notes, saved automatically. Hidden from every recording.</summary>
    internal sealed class NotesWindow : Window
    {
        private static NotesWindow _shared;

        public static bool IsShowing => _shared != null && _shared.IsVisible;
        public static void HideShared() => _shared?.Hide();

        public static void ShowShared()
        {
            if (_shared == null)
            {
                _shared = new NotesWindow();
                _shared.Closed += (s, e) => _shared = null;
            }
            _shared.Show();
            _shared.Activate();
        }

        public NotesWindow()
        {
            Title = "Notes — Script Recorder";
            Width = 360; Height = 420;
            Topmost = true;
            ShowInTaskbar = false;
            Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E));
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/AppIcon.ico"));
            Native.UseDarkTitleBar(this);
            Native.HideFromRecordings(this);
            var work = SystemParameters.WorkArea;
            Left = work.Right - Width - 24;
            Top = work.Top + 80;

            var box = new TextBox
            {
                Background = Brushes.Transparent, Foreground = Brushes.White, CaretBrush = Brushes.White, BorderThickness = new Thickness(0),
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontSize = 14, Padding = new Thickness(14), FontFamily = new FontFamily("Segoe UI"),
            };
            box.SetBinding(TextBox.TextProperty, new Binding(nameof(Settings.NotesText)) { Source = Settings.Current, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            var hint = new TextBlock { Text = "Only you can see these notes. They're never in the video.", Style = (Style)Application.Current.FindResource("Dim"), Margin = new Thickness(14, 8, 14, 10) };
            var root = new DockPanel();
            DockPanel.SetDock(hint, Dock.Bottom);
            root.Children.Add(hint);
            root.Children.Add(box);
            Content = root;
        }
    }
}
