using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ScriptRecorder.Core;

namespace ScriptRecorder.UI
{
    public sealed class SettingsWindow : Window
    {
        public SettingsWindow(AppSettings s, Action saved)
        {
            Title = "Settings";
            Width = 460; SizeToContent = SizeToContent.Height;
            Background = Ui.Ink;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Ui.Borderless(this, 44);

            var root = new StackPanel { Margin = new Thickness(20, 0, 20, 20) };
            var head = new DockPanel { Height = 44 };
            var close = Ui.Button("", (_, _) => Close(), "IconButton", "Close");
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            head.Children.Add(new TextBlock { Text = "Settings", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            root.Children.Add(head);

            root.Children.Add(Section("VIDEO"));
            var fps = new ComboBox { ItemsSource = new[] { "60 fps (smoothest)", "30 fps (smaller files)" }, SelectedIndex = s.Fps == 30 ? 1 : 0 };
            fps.SelectionChanged += (_, _) => { s.Fps = fps.SelectedIndex == 1 ? 30 : 60; saved(); };
            root.Children.Add(Row("Frame rate", fps));
            root.Children.Add(Switch("Limit to 1080p (smaller files)", s.Limit1080p, v => { s.Limit1080p = v; saved(); }));
            root.Children.Add(Switch("Use HEVC / H.265 (smaller, needs a newer PC)", s.Hevc, v => { s.Hevc = v; saved(); }));

            root.Children.Add(Section("CAMERA & SOUND"));
            var cams = RecorderService.Cameras();
            var camBox = new ComboBox { ItemsSource = cams.Count > 0 ? cams : new System.Collections.Generic.List<DeviceInfo> { new DeviceInfo(null, "No camera found") } };
            camBox.SelectedItem = cams.FirstOrDefault(c => c.DeviceName == s.CameraDevice) ?? (camBox.ItemsSource as System.Collections.IList)?[0];
            camBox.SelectionChanged += (_, _) => { s.CameraDevice = (camBox.SelectedItem as DeviceInfo)?.DeviceName; saved(); };
            root.Children.Add(Row("Camera", camBox));
            var mics = RecorderService.Microphones();
            var micBox = new ComboBox { ItemsSource = mics };
            micBox.SelectedItem = mics.FirstOrDefault(m => m.DeviceName == s.MicrophoneDevice) ?? mics[0];
            micBox.SelectionChanged += (_, _) => { s.MicrophoneDevice = (micBox.SelectedItem as DeviceInfo)?.DeviceName; saved(); };
            root.Children.Add(Row("Microphone", micBox));
            var size = new ComboBox { ItemsSource = new[] { "Small", "Medium", "Large" }, SelectedIndex = s.BubbleSize < 190 ? 0 : s.BubbleSize < 260 ? 1 : 2 };
            size.SelectionChanged += (_, _) => { s.BubbleSize = new[] { 160, 220, 300 }[Math.Max(0, size.SelectedIndex)]; saved(); };
            root.Children.Add(Row("Camera bubble size", size));

            root.Children.Add(Section("SCRIPT"));
            root.Children.Add(Switch("Start scrolling when recording starts", s.AutoScrollOnRecord, v => { s.AutoScrollOnRecord = v; saved(); }));

            root.Children.Add(Section("SAVING"));
            var folder = new TextBlock { Text = s.SaveFolder, Foreground = Ui.Muted, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var choose = Ui.Button("Choose…", (_, _) =>
            {
                using var dlg = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = s.SaveFolder, Description = "Where should recordings be saved?", UseDescriptionForTitle = true };
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) { s.SaveFolder = dlg.SelectedPath; folder.Text = s.SaveFolder; saved(); }
            });
            var folderRow = new DockPanel();
            DockPanel.SetDock(choose, Dock.Right);
            folderRow.Children.Add(choose);
            folderRow.Children.Add(folder);
            root.Children.Add(folderRow);

            root.Children.Add(new TextBlock
            {
                Text = "Script, notes and the control windows are hidden from every screen capture on this PC, including Teams, Zoom and OBS.",
                Foreground = Ui.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 18, 0, 0),
            });

            Content = new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Child = root };
            SourceInitialized += (_, _) => { Native.ExcludeFromCapture(this); Native.RoundCorners(this); };
        }

        private static TextBlock Section(string t) => new()
        {
            Text = t, Foreground = Ui.Muted, FontSize = 11, Margin = new Thickness(0, 16, 0, 6),
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
        };

        private static UIElement Row(string label, FrameworkElement control)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            return g;
        }

        private static CheckBox Switch(string label, bool value, Action<bool> changed)
        {
            var c = new CheckBox { Content = label, IsChecked = value, Style = (Style)Application.Current.FindResource("Switch") };
            c.Click += (_, _) => changed(c.IsChecked == true);
            return c;
        }
    }
}
