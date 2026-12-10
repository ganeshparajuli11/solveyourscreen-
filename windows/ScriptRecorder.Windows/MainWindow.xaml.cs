using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ScriptRecorder
{
    public partial class MainWindow : Window
    {
        private Settings S => Settings.Current;
        private RecorderService R => RecorderService.Shared;
        private bool _closingForReal;

        public MainWindow()
        {
            InitializeComponent();
            // Never in a recording (Windows hides it from all screen capture).
            Native.HideFromRecordings(this);

            BuildOption(CameraOpt, nameof(Settings.Camera));
            BuildOption(MicOpt, nameof(Settings.Microphone));
            BuildOption(AudioOpt, nameof(Settings.ComputerAudio));
            BuildOption(ScriptOpt, nameof(Settings.ShowScript));
            BuildOption(CountdownOpt, nameof(Settings.Countdown));
            BuildOption(CursorOpt, nameof(Settings.ShowCursor));

            UpdateScriptSummary();
            Settings.Current.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(Settings.ScriptText)) UpdateScriptSummary(); };

            switch (S.Mode)
            {
                case CaptureMode.Window: WindowTile.IsChecked = true; break;
                case CaptureMode.Area: AreaTile.IsChecked = true; break;
                default: ScreenTile.IsChecked = true; break;
            }

            R.PropertyChanged += OnRecorderChanged;
            Loaded += (s, e) => PlaceAtTop();
            UpdateScreenText();
            UpdateRecordButton();
        }

        private void PlaceAtTop()
        {
            // Right side, so it doesn't cover the script under the camera (top center).
            var work = SystemParameters.WorkArea;
            Left = work.Right - ActualWidth - 16;
            Top = work.Top + Math.Max(16, (work.Height - ActualHeight) / 3);
        }

        /// <summary>Turns a ToggleButton into an icon + title + detail chip bound to a setting.</summary>
        private void BuildOption(ToggleButton button, string property)
        {
            var parts = ((string)button.Tag).Split('|');
            button.SetBinding(ToggleButton.IsCheckedProperty, new Binding(property) { Source = S, Mode = BindingMode.TwoWay });

            var circle = new Ellipse { Width = 30, Height = 30 };
            var glyph = new TextBlock { Text = parts[0], Style = (Style)FindResource("Icon"), FontSize = 13 };
            var icon = new Grid { Width = 30, Height = 30 };
            icon.Children.Add(circle);
            icon.Children.Add(glyph);

            var title = new TextBlock { Text = parts[1], FontSize = 13, FontWeight = FontWeights.SemiBold };
            var detail = new TextBlock { Text = parts[2], Style = (Style)FindResource("Dim"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            var text = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(title);
            text.Children.Add(detail);

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(icon);
            row.Children.Add(text);
            button.Content = row;
            AutomationProperties_SetName(button, parts[1]);

            void Refresh()
            {
                bool on = button.IsChecked == true;
                circle.Fill = on ? (Brush)FindResource("Accent") : new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
                glyph.Foreground = on ? Brushes.White : (Brush)FindResource("TextDim");
                glyph.Opacity = on ? 1 : 0.8;
                button.ToolTip = $"{parts[1]}: {(on ? "on" : "off")}";
            }
            button.Checked += (s, e) => Refresh();
            button.Unchecked += (s, e) => Refresh();
            Refresh();
        }

        private static void AutomationProperties_SetName(DependencyObject o, string name) =>
            System.Windows.Automation.AutomationProperties.SetName(o, name);

        // MARK: - Source

        private void OnModeChanged(object sender, RoutedEventArgs e)
        {
            var mode = (CaptureMode)Enum.Parse(typeof(CaptureMode), (string)((FrameworkElement)sender).Tag);
            S.Mode = mode;
            ScreenDetail.Visibility = mode == CaptureMode.Screen ? Visibility.Visible : Visibility.Collapsed;
            WindowDetail.Visibility = mode == CaptureMode.Window ? Visibility.Visible : Visibility.Collapsed;
            AreaDetail.Visibility = mode == CaptureMode.Area ? Visibility.Visible : Visibility.Collapsed;
            if (mode == CaptureMode.Window) RefreshWindows();
            UpdateAreaText();
        }

        private void OnAreaClicked(object sender, RoutedEventArgs e)
        {
            // Clicking the Area tile opens the selector straight away.
            if (IsLoaded) ChooseArea();
        }

        private void OnChooseArea(object sender, RoutedEventArgs e) => ChooseArea();

        private void ChooseArea()
        {
            var selector = new AreaSelector();
            selector.Selected += rect =>
            {
                R.Area = rect;
                UpdateAreaText();
                AreaBorder.Shared.Show(rect);
            };
            selector.Begin();
        }

        private void UpdateAreaText()
        {
            if (R.Area is Rect a)
            {
                AreaIcon.Visibility = Visibility.Visible;
                AreaText.Text = $"Area {(int)a.Width} × {(int)a.Height} (red dashed outline)";
                AreaButton.Content = "Change";
            }
            else
            {
                AreaIcon.Visibility = Visibility.Collapsed;
                AreaText.Text = "Drag over the part of the screen to record";
                AreaButton.Content = "Choose Area";
            }
            if (S.Mode == CaptureMode.Area && R.Area is Rect r) AreaBorder.Shared.Show(r);
            else AreaBorder.Shared.Hide();
        }

        private void UpdateScreenText()
        {
            int count = System.Windows.Forms.Screen.AllScreens.Length;
            ScreenText.Text = count > 1
                ? $"The screen your mouse is on ({count} screens)"
                : $"Your screen ({System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width}×{System.Windows.Forms.Screen.PrimaryScreen.Bounds.Height})";
        }

        private void OnRefreshWindows(object sender, RoutedEventArgs e) => RefreshWindows();

        private void RefreshWindows()
        {
            var previous = R.SelectedWindow?.Handle;
            var windows = R.ListWindows();
            WindowList.ItemsSource = windows;
            var match = windows.FirstOrDefault(w => w.Handle == previous);
            WindowList.SelectedItem = match;
            WindowHint.Text = windows.Count == 0 ? "No windows found. Open the app you want to record, then Refresh."
                            : match == null ? "Pick a window" : "Only this window is recorded";
        }

        private void OnWindowSelected(object sender, SelectionChangedEventArgs e)
        {
            R.SelectedWindow = WindowList.SelectedItem as WindowChoice;
            if (R.SelectedWindow != null) WindowHint.Text = "Only this window is recorded";
        }

        // MARK: - Record

        private async void OnRecord(object sender, RoutedEventArgs e) => await R.ToggleAsync();

        private void OnRecorderChanged(object sender, PropertyChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateRecordButton();
                if (R.IsRecording && IsVisible)
                {
                    _hiddenForRecording = true;
                    Hide(); // the pill takes over
                }
                else if (!R.IsRecording && _hiddenForRecording)
                {
                    _hiddenForRecording = false;
                    Show();
                }
                if (R.Error != null)
                {
                    ProblemText.Text = R.Error;
                    ProblemBox.Visibility = Visibility.Visible;
                    if (!IsVisible) App.Current.ShowMain();
                }
                else
                {
                    ProblemBox.Visibility = Visibility.Collapsed;
                }
            }));
        }

        private bool _hiddenForRecording;

        private void UpdateRecordButton()
        {
            RecordText.Text = R.IsCountingDown ? "Cancel" : R.IsRecording ? "Stop Recording" : "Start Recording";
            RecordButton.IsEnabled = !R.IsBusy;
        }

        private void OnDismissProblem(object sender, RoutedEventArgs e) => R.Error = null;

        // MARK: - Menu

        private void OnMore(object sender, RoutedEventArgs e)
        {
            MoreMenu.PlacementTarget = (UIElement)sender;
            MoreMenu.Placement = PlacementMode.Bottom;
            MoreMenu.IsOpen = true;
        }

        private void OnShowScript(object sender, RoutedEventArgs e) => ScriptWindow.ShowShared();
        private void OnPlaceScript(object sender, RoutedEventArgs e) { ScriptWindow.ShowShared(); ScriptWindow.Shared.PlaceUnderCamera(); }
        private void OnShowNotes(object sender, RoutedEventArgs e) => NotesWindow.ShowShared();
        private void OnEditText(object sender, RoutedEventArgs e) => EditorWindow.ShowShared();

        private void UpdateScriptSummary()
        {
            int words = System.Text.RegularExpressions.Regex.Matches(Settings.Current.ScriptText ?? "", @"\S+").Count;
            ScriptSummary.Text = words == 0 ? "Empty" : $"{words:N0} words";
        }
        private void OnOpenFolder(object sender, RoutedEventArgs e) => App.OpenFolder();
        private void OnSettings(object sender, RoutedEventArgs e) => SettingsWindow.ShowShared();
        private void OnWelcome(object sender, RoutedEventArgs e) => new WelcomeWindow { Owner = this }.Show();
        private void OnWebsite(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo(App.Website) { UseShellExecute = true });
        private void OnHide(object sender, RoutedEventArgs e) => Hide();
        private async void OnQuit(object sender, RoutedEventArgs e) => await App.Current.QuitAsync();

        private void OnDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        protected override async void OnClosing(CancelEventArgs e)
        {
            // Alt+F4 or closing from the taskbar quits the app properly (saving a running recording).
            if (_closingForReal) return;
            e.Cancel = true;
            _closingForReal = true;
            await App.Current.QuitAsync();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape && R.IsCountingDown) _ = R.ToggleAsync();
            base.OnKeyDown(e);
        }
    }
}
