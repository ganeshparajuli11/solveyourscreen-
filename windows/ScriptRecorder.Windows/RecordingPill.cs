using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ScriptRecorder
{
    /// <summary>Small floating pill while recording: timer, script, pause/resume, stop. Never recorded.</summary>
    internal sealed class RecordingPill
    {
        public static RecordingPill Shared { get; } = new RecordingPill();

        private Window _w;
        private TextBlock _time, _pauseGlyph, _pauseText, _pausedLabel;
        private Border _card;
        private Ellipse _dot;
        private Button _pause, _stop;
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        private RecorderService R => RecorderService.Shared;

        private RecordingPill()
        {
            _timer.Tick += (s, e) => Update();
        }

        public void ShowPill()
        {
            if (_w == null) Build();
            Update();
            _w.Show();
            var work = SystemParameters.WorkArea;
            _w.Left = work.Right - _w.Width - 20;
            _w.Top = work.Top + 14;
            _timer.Start();
        }

        public void HidePill()
        {
            _timer.Stop();
            _w?.Hide();
        }

        private void Build()
        {
            _w = WindowPixels.Bare();
            _w.Width = 400; _w.Height = 52;
            Native.HideFromRecordings(_w);
            _w.SourceInitialized += (s, e) => WindowPixels.ToolWindow(_w);

            _dot = new Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A)), VerticalAlignment = VerticalAlignment.Center };
            _dot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromSeconds(0.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            _time = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Width = 70, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") };
            System.Windows.Documents.Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);

            var script = Round("", "Show the script", (s, e) => ScriptWindow.ShowShared());
            _pauseGlyph = new TextBlock { Style = (Style)Application.Current.FindResource("Icon"), FontSize = 10, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            _pauseText = new TextBlock { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _pause = new Button
            {
                Style = (Style)Application.Current.FindResource("Plain"), Padding = new Thickness(14, 0, 14, 0), Height = 32, Margin = new Thickness(8, 0, 0, 0),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { _pauseGlyph, _pauseText } },
            };
            _pause.Click += (s, e) => { R.TogglePause(); Update(); };
            _pausedLabel = new TextBlock { Text = "Paused", Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x0A)), FontWeight = FontWeights.Bold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            _stop = new Button
            {
                Style = (Style)Application.Current.FindResource("Plain"), Background = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A)),
                Padding = new Thickness(14, 0, 14, 0), Height = 32, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Stop and save (Ctrl+Shift+R from any app)",
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = "", Style = (Style)Application.Current.FindResource("Icon"), FontSize = 10, Foreground = Brushes.White },
                        new TextBlock { Text = "Stop", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            };
            _stop.Click += async (s, e) => await R.StopAsync();

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(_dot);
            row.Children.Add(_time);
            row.Children.Add(_pausedLabel);
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(script);
            right.Children.Add(_pause);
            right.Children.Add(_stop);
            var grid = new Grid();
            grid.Children.Add(row);
            grid.Children.Add(right);

            _w.Content = _card = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x1C, 0x1C, 0x1E)), CornerRadius = new CornerRadius(26),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 0, 10, 0), Child = grid,
            };
            _w.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) _w.DragMove(); };
        }

        private static Button Round(string glyph, string tip, RoutedEventHandler click)
        {
            var b = new Button
            {
                Style = (Style)Application.Current.FindResource("Round"), Margin = new Thickness(6, 0, 0, 0), ToolTip = tip,
                Content = new TextBlock { Text = glyph, Style = (Style)Application.Current.FindResource("Icon"), FontSize = 12, Foreground = Brushes.White },
            };
            b.Click += click;
            return b;
        }

        private void Update()
        {
            if (_w == null) return;
            var t = R.Elapsed;
            _time.Text = t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
            _pauseGlyph.Text = R.IsPaused ? "" : "";
            _pauseText.Text = R.IsPaused ? "Resume" : "Pause";
            _pause.ToolTip = (R.IsPaused ? "Resume" : "Pause") + " recording (Ctrl+Shift+P from any app)";
            _pause.Background = R.IsPaused ? new SolidColorBrush(Color.FromRgb(0x30, 0xD1, 0x58)) : new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
            _pausedLabel.Visibility = R.IsPaused ? Visibility.Visible : Visibility.Collapsed;
            _card.BorderBrush = R.IsPaused ? new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x0A)) : new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
            _card.BorderThickness = new Thickness(R.IsPaused ? 2 : 1);
            _dot.Fill = R.IsPaused ? new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x0A)) : new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A));
            _pause.IsEnabled = _stop.IsEnabled = !R.IsBusy;
        }
    }

    /// <summary>"Saved" card after a recording, with Show in folder and Open.</summary>
    internal static class SavedToast
    {
        private static Window _w;
        private static DispatcherTimer _hideTimer;

        public static void Show(string path)
        {
            _w?.Close();
            _w = WindowPixels.Bare();
            _w.Width = 360; _w.SizeToContent = SizeToContent.Height;
            Native.HideFromRecordings(_w);

            var title = new TextBlock { Text = "Recording saved", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
            var name = new TextBlock { Text = System.IO.Path.GetFileName(path), Style = (Style)Application.Current.FindResource("Dim"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 10) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(Btn("Show in folder", () => Process.Start("explorer.exe", $"/select,\"{path}\"")));
            buttons.Children.Add(Btn("Open", () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })));
            var close = new Button { Style = (Style)Application.Current.FindResource("Plain"), Content = new TextBlock { Text = "", Style = (Style)Application.Current.FindResource("Icon"), FontSize = 10, Foreground = Brushes.Gray }, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(4) };
            close.Click += (s, e) => _w?.Close();

            var stack = new StackPanel();
            stack.Children.Add(title);
            stack.Children.Add(name);
            stack.Children.Add(buttons);
            var grid = new Grid();
            grid.Children.Add(stack);
            grid.Children.Add(close);
            _w.Content = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xF5, 0x1C, 0x1C, 0x1E)), CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 14, 12, 14),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), Child = grid, Margin = new Thickness(0),
            };
            _w.Show();
            var work = SystemParameters.WorkArea;
            _w.Left = work.Right - _w.Width - 20;
            _w.Top = work.Bottom - _w.ActualHeight - 20;

            _hideTimer?.Stop();
            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
            _hideTimer.Tick += (s, e) => { _hideTimer.Stop(); _w?.Close(); };
            _hideTimer.Start();
        }

        private static Button Btn(string text, Action action)
        {
            var b = new Button { Style = (Style)Application.Current.FindResource("Secondary"), Content = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 12 }, Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (s, e) => { try { action(); } catch { } _w?.Close(); };
            return b;
        }
    }
}
