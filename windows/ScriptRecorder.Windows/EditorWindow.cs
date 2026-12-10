using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace ScriptRecorder
{
    /// <summary>
    /// "Script &amp; Notes": write, paste or import your script and notes before recording.
    /// Saves automatically. Hidden from every recording.
    /// </summary>
    internal sealed class EditorWindow : Window
    {
        private static EditorWindow _shared;

        public static void ShowShared(bool notes = false)
        {
            if (_shared == null)
            {
                _shared = new EditorWindow();
                _shared.Closed += (s, e) => _shared = null;
            }
            _shared.Select(notes);
            _shared.Show();
            if (_shared.WindowState == WindowState.Minimized) _shared.WindowState = WindowState.Normal;
            _shared.Activate();
        }

        private readonly RadioButton _scriptTab, _notesTab;
        private readonly TextBox _script, _notes;
        private readonly TextBlock _stats;
        private readonly Button _preview;
        private Settings S => Settings.Current;

        public EditorWindow()
        {
            Title = "Script & Notes — Script Recorder";
            Width = 760; Height = 600; MinWidth = 520; MinHeight = 380;
            Topmost = true; // above the main window, which also stays on top
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = (Brush)Application.Current.FindResource("Bg");
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/AppIcon.ico"));
            Native.UseDarkTitleBar(this);
            Native.HideFromRecordings(this);

            // Tabs
            _scriptTab = Tab("Script");
            _notesTab = Tab("Notes");
            _scriptTab.Checked += (s, e) => Select(false);
            _notesTab.Checked += (s, e) => Select(true);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal };
            tabs.Children.Add(_scriptTab);
            tabs.Children.Add(_notesTab);

            var open = SmallButton("", "Open .txt…", OpenFile);
            var paste = SmallButton("", "Paste", PasteText);
            var clear = SmallButton("", "Clear", ClearText);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            tools.Children.Add(open); tools.Children.Add(paste); tools.Children.Add(clear);
            var top = new Grid { Margin = new Thickness(20, 16, 20, 10) };
            top.Children.Add(tabs);
            top.Children.Add(tools);

            // Editors
            _script = Editor(nameof(Settings.ScriptText), 18);
            _notes = Editor(nameof(Settings.NotesText), 15);
            _script.TextChanged += (s, e) => UpdateStats();
            _notes.TextChanged += (s, e) => UpdateStats();
            var editors = new Grid { Margin = new Thickness(20, 0, 20, 0) };
            editors.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = (Brush)Application.Current.FindResource("Surface"), Child = _script });
            editors.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = (Brush)Application.Current.FindResource("Surface"), Child = _notes });

            // Footer
            _stats = new TextBlock { Style = (Style)Application.Current.FindResource("Dim"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            _preview = new Button { Style = (Style)Application.Current.FindResource("Primary"), Margin = new Thickness(8, 0, 0, 0) };
            _preview.Click += (s, e) =>
            {
                if (_notesTab.IsChecked == true) NotesWindow.ShowShared();
                else { ScriptWindow.ShowShared(); ScriptWindow.Shared.PlaceUnderCamera(); }
            };
            var saved = new TextBlock { Text = "Saved automatically · never in the video", Style = (Style)Application.Current.FindResource("Dim"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(saved);
            right.Children.Add(_preview);
            var footer = new Grid { Margin = new Thickness(20, 12, 20, 16) };
            footer.Children.Add(_stats);
            footer.Children.Add(right);

            var root = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(top);
            root.Children.Add(footer);
            root.Children.Add(editors);
            Content = root;

            Select(false);
        }

        private void Select(bool notes)
        {
            if (_scriptTab == null) return;
            _scriptTab.IsChecked = !notes;
            _notesTab.IsChecked = notes;
            ((Border)_script.Parent).Visibility = notes ? Visibility.Collapsed : Visibility.Visible;
            ((Border)_notes.Parent).Visibility = notes ? Visibility.Visible : Visibility.Collapsed;
            _preview.Content = new TextBlock { Text = notes ? "Show Notes Panel" : "Preview Script", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold };
            (notes ? _notes : _script).Focus();
            UpdateStats();
        }

        private TextBox Current => _notesTab.IsChecked == true ? _notes : _script;

        private void UpdateStats()
        {
            if (_stats == null || _script == null) return;
            int words = Regex.Matches(Current.Text ?? "", @"\S+").Count;
            if (_notesTab.IsChecked == true)
            {
                _stats.Text = $"{words:N0} words";
                return;
            }
            // About 140 words a minute is a calm presenting pace.
            var minutes = words / 140.0;
            var time = TimeSpan.FromMinutes(minutes);
            _stats.Text = words == 0 ? "Write or paste what you want to say." : $"{words:N0} words · about {(int)time.TotalMinutes}:{time.Seconds:00} to say at a calm pace";
        }

        private void OpenFile()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Text files (*.txt;*.md)|*.txt;*.md|All files (*.*)|*.*", Title = "Open a script or notes file" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var text = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                Current.Text = text.Trim();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't open the file: " + ex.Message, "Script Recorder");
            }
        }

        private void PasteText()
        {
            if (!Clipboard.ContainsText()) return;
            var box = Current;
            box.Focus();
            box.SelectedText = Clipboard.GetText();
        }

        private void ClearText()
        {
            if (string.IsNullOrEmpty(Current.Text)) return;
            if (MessageBox.Show(this, "Clear all of this text?", "Script Recorder", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
                Current.Clear();
        }

        private TextBox Editor(string property, double fontSize)
        {
            var box = new TextBox
            {
                Background = Brushes.Transparent, Foreground = Brushes.White, CaretBrush = Brushes.White, BorderThickness = new Thickness(0),
                AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontSize = fontSize, Padding = new Thickness(18, 16, 18, 16), FontFamily = new FontFamily("Segoe UI"),
                SpellCheck = { IsEnabled = true },
            };
            box.SetBinding(TextBox.TextProperty, new Binding(property) { Source = S, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            return box;
        }

        private static RadioButton Tab(string text) => new RadioButton
        {
            Style = (Style)Application.Current.FindResource("Tile"),
            Content = new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(18, -4, 18, -4) },
            GroupName = "EditorTabs",
            Margin = new Thickness(0, 0, 8, 0),
        };

        private static Button SmallButton(string glyph, string text, Action action)
        {
            var b = new Button
            {
                Style = (Style)Application.Current.FindResource("Secondary"), Margin = new Thickness(6, 0, 0, 0),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = glyph, Style = (Style)Application.Current.FindResource("Icon"), FontSize = 12 },
                        new TextBlock { Text = text, FontSize = 12, Margin = new Thickness(6, 0, 0, 0) },
                    },
                },
            };
            b.Click += (s, e) => action();
            return b;
        }
    }
}
