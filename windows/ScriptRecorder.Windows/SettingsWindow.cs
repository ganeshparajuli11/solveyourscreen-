using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace ScriptRecorder
{
    /// <summary>Settings: quality, save folder, camera, script.</summary>
    internal sealed class SettingsWindow : Window
    {
        private static SettingsWindow _shared;
        private Settings S => Settings.Current;

        public static void ShowShared()
        {
            if (_shared == null)
            {
                _shared = new SettingsWindow();
                _shared.Closed += (s, e) => _shared = null;
            }
            _shared.Show();
            _shared.Activate();
        }

        public SettingsWindow()
        {
            Title = "Script Recorder Settings";
            Width = 480; SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = (Brush)Application.Current.FindResource("Bg");
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/AppIcon.ico"));
            Native.UseDarkTitleBar(this);
            Native.HideFromRecordings(this);

            var root = new StackPanel { Margin = new Thickness(20) };

            root.Children.Add(Header("Video"));
            root.Children.Add(Row("Frame rate", Choice(new[] { "60 fps (smooth)", "30 fps (smaller files)" }, S.FrameRate == 60 ? 0 : 1, i => S.FrameRate = i == 0 ? 60 : 30)));
            root.Children.Add(Row("Size", Choice(new[] { "1080p (smaller files)", "Full resolution (sharpest)" }, S.FullResolution ? 1 : 0, i => S.FullResolution = i == 1)));
            root.Children.Add(Check("Show the mouse pointer", nameof(Settings.ShowCursor)));
            root.Children.Add(Check("3-2-1 countdown before recording", nameof(Settings.Countdown)));

            root.Children.Add(Header("Save videos to"));
            var folder = new TextBlock { Style = (Style)Application.Current.FindResource("Dim"), FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            folder.SetBinding(TextBlock.TextProperty, new Binding(nameof(Settings.SaveFolder)) { Source = S });
            var choose = Button("Choose…", () =>
            {
                using (var dlg = new Forms.FolderBrowserDialog { SelectedPath = S.SaveFolder, Description = "Where should recordings be saved?" })
                {
                    if (dlg.ShowDialog() == Forms.DialogResult.OK) S.SaveFolder = dlg.SelectedPath;
                }
            });
            var open = Button("Open", App.OpenFolder);
            var folderRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            DockPanel.SetDock(open, Dock.Right); DockPanel.SetDock(choose, Dock.Right);
            folderRow.Children.Add(open); folderRow.Children.Add(choose); folderRow.Children.Add(folder);
            root.Children.Add(folderRow);

            root.Children.Add(Header("Camera"));
            var cams = RecorderService.Cameras();
            if (cams.Count == 0) cams.Add("(no camera found)");
            int current = Math.Max(0, cams.IndexOf(S.CameraName));
            root.Children.Add(Row("Camera", Choice(cams.ToArray(), current, i => S.CameraName = cams[i])));
            root.Children.Add(Row("Bubble size", Choice(new[] { "Small", "Medium", "Large" }, (int)S.Bubble, i => S.Bubble = (BubbleSize)i)));

            root.Children.Add(Header("Script"));
            root.Children.Add(Check("Open the script when recording starts", nameof(Settings.ShowScript)));
            root.Children.Add(Check("Start scrolling when recording starts", nameof(Settings.ScrollOnRecord)));

            var about = new TextBlock { Style = (Style)Application.Current.FindResource("Dim"), Margin = new Thickness(0, 18, 0, 0), TextWrapping = TextWrapping.Wrap };
            about.Inlines.Add($"Script Recorder for Windows {typeof(App).Assembly.GetName().Version.ToString(3)} · free and open source (MIT) · ");
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Website")) { Foreground = (Brush)Application.Current.FindResource("Accent") };
            link.Click += (s, e) => Process.Start(new ProcessStartInfo(App.Website) { UseShellExecute = true });
            about.Inlines.Add(link);
            root.Children.Add(about);

            Content = root;
        }

        private static TextBlock Header(string text) => new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 14, 0, 6) };

        private static FrameworkElement Row(string label, FrameworkElement control)
        {
            var g = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var l = new TextBlock { Text = label, FontSize = 13, Width = 120, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(l);
            g.Children.Add(control);
            return g;
        }

        /// <summary>A segmented choice (pill buttons) — easier to read than a dropdown.</summary>
        private static FrameworkElement Choice(string[] options, int selected, Action<int> onPick)
        {
            var panel = new WrapPanel();
            var buttons = options.Select((text, i) => new RadioButton
            {
                Content = new TextBlock { Text = text, FontSize = 12, Margin = new Thickness(10, 0, 10, 0), Foreground = (Brush)Application.Current.FindResource("Text") },
                Style = (Style)Application.Current.FindResource("Tile"),
                GroupName = Guid.NewGuid().ToString(),
                IsChecked = i == selected,
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(0),
            }).ToList();
            var group = Guid.NewGuid().ToString();
            for (int i = 0; i < buttons.Count; i++)
            {
                int index = i;
                buttons[i].GroupName = group;
                buttons[i].Checked += (s, e) => onPick(index);
                panel.Children.Add(buttons[i]);
            }
            return panel;
        }

        private CheckBox Check(string text, string property)
        {
            var c = new CheckBox
            {
                Content = new TextBlock { Text = text, FontSize = 13 },
                Margin = new Thickness(0, 5, 0, 5), Foreground = (Brush)Application.Current.FindResource("Text"),
            };
            c.SetBinding(ToggleButton.IsCheckedProperty, new Binding(property) { Source = S, Mode = BindingMode.TwoWay });
            return c;
        }

        private static Button Button(string text, Action action)
        {
            var b = new Button { Style = (Style)Application.Current.FindResource("Secondary"), Content = new TextBlock { Text = text, FontSize = 12 }, Margin = new Thickness(6, 0, 0, 0) };
            b.Click += (s, e) => action();
            return b;
        }
    }

    /// <summary>First-run guide: 1. how recording stays private, 2. script, 3. record.</summary>
    internal sealed class WelcomeWindow : Window
    {
        private int _step;
        private readonly ContentControl _body = new ContentControl();
        private readonly StackPanel _dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 26, 0, 0) };
        private readonly Button _next, _back;

        public WelcomeWindow()
        {
            Title = "Welcome to Script Recorder";
            Width = 540; Height = 440;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = (Brush)Application.Current.FindResource("Bg");
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/AppIcon.ico"));
            Native.UseDarkTitleBar(this);
            Native.HideFromRecordings(this);

            var skip = new Button { Style = (Style)Application.Current.FindResource("Plain"), Content = new TextBlock { Text = "Skip", Style = (Style)Application.Current.FindResource("Dim"), FontSize = 13 }, Padding = new Thickness(6, 4, 6, 4) };
            skip.Click += (s, e) => Done();
            _back = new Button { Style = (Style)Application.Current.FindResource("Secondary"), Content = new TextBlock { Text = "Back" }, Margin = new Thickness(0, 0, 8, 0) };
            _back.Click += (s, e) => Go(_step - 1);
            _next = new Button { Style = (Style)Application.Current.FindResource("Primary"), IsDefault = true };
            _next.Click += (s, e) => { if (_step == 2) Done(); else Go(_step + 1); };

            var footer = new DockPanel { Margin = new Thickness(24, 0, 24, 20) };
            DockPanel.SetDock(skip, Dock.Left);
            footer.Children.Add(skip);
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(_back); right.Children.Add(_next);
            footer.Children.Add(right);

            var root = new DockPanel();
            DockPanel.SetDock(_dots, Dock.Top);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(_dots);
            root.Children.Add(footer);
            _body.Margin = new Thickness(36, 20, 36, 0);
            root.Children.Add(_body);
            Content = root;
            Go(0);
        }

        private void Done()
        {
            Settings.Current.WelcomeShown = true;
            Close();
        }

        private void Go(int step)
        {
            _step = Math.Max(0, Math.Min(2, step));
            _dots.Children.Clear();
            for (int i = 0; i < 3; i++)
            {
                _dots.Children.Add(new Border
                {
                    Width = i == _step ? 26 : 12, Height = 5, CornerRadius = new CornerRadius(2.5), Margin = new Thickness(3, 0, 3, 0),
                    Background = i <= _step ? (Brush)Application.Current.FindResource("Red") : new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
                });
            }
            _back.Visibility = _step == 0 ? Visibility.Collapsed : Visibility.Visible;
            _next.Content = new TextBlock { Text = _step == 2 ? "Start Using Script Recorder" : "Next", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold };

            switch (_step)
            {
                case 0:
                    _body.Content = Page(1, "Only you see your script",
                        "Script Recorder records your screen, but its own windows (the script, notes and controls) are hidden from the video by Windows itself. Your viewers only see your screen and your camera.",
                        ("", "No setup needed: Windows 10 (version 2004 or newer) and Windows 11 support this."),
                        ("", "If Windows asks for camera or microphone access, click Allow. You can change it later in Settings › Privacy."));
                    break;
                case 1:
                    var page = Page(2, "Write your script and notes",
                        "Write, paste or open a .txt of what you want to say, and add notes like the steps to show. During recording the script scrolls like a teleprompter right under your webcam.",
                        ("", "Click Edit Script & Notes on the main window. It saves automatically."),
                        ("", "Space pauses; the mouse wheel scrolls by hand."));
                    var open = new Button { Style = (Style)Application.Current.FindResource("Secondary"), Content = new TextBlock { Text = "Edit Script & Notes" }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0) };
                    open.Click += (s, e) => EditorWindow.ShowShared();
                    page.Children.Add(open);
                    _body.Content = page;
                    break;
                default:
                    _body.Content = Page(3, "Record",
                        "Choose Entire screen, Window or Area, then press the red button (or Ctrl+Shift+R from anywhere). After a 3-2-1 countdown you're live.",
                        ("", "Forgot the next step? Ctrl+Shift+P pauses from any app and shows your notes."),
                        ("", "Videos are saved to Videos › Script Recorder."));
                    break;
            }
        }

        private static StackPanel Page(int n, string title, string text, params (string glyph, string tip)[] tips)
        {
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = $"STEP {n} OF 3", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = (Brush)Application.Current.FindResource("Red") });
            p.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 6) });
            p.Children.Add(new TextBlock { Text = text, Style = (Style)Application.Current.FindResource("Dim"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
            foreach (var (glyph, tip) in tips)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var icon = new TextBlock { Text = glyph, Style = (Style)Application.Current.FindResource("Icon"), Foreground = (Brush)Application.Current.FindResource("Red"), FontSize = 15, Width = 26, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 8, 0) };
                row.Children.Add(icon);
                row.Children.Add(new TextBlock { Text = tip, FontSize = 13, TextWrapping = TextWrapping.Wrap });
                p.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 8), Child = row });
            }
            return p;
        }
    }
}
