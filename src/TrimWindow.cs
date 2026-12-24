using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickLook
{
    /// <summary>
    /// Small dark dialog to pick a start/end range before trimming a video.
    /// </summary>
    public sealed class TrimWindow : Window
    {
        public double StartSeconds { get; private set; }
        public double EndSeconds { get; private set; }

        readonly double total;
        Slider startSlider;
        Slider endSlider;
        TextBlock rangeText;
        TextBlock startLabel;
        TextBlock endLabel;

        public TrimWindow(TimeSpan duration, TimeSpan current)
        {
            total = Math.Max(1, duration.TotalSeconds);
            StartSeconds = 0;
            EndSeconds = total;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1E));
            Width = 560;
            Height = 250;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            BuildUi(current);
        }

        void BuildUi(TimeSpan current)
        {
            Grid root = new Grid();
            root.Margin = new Thickness(22, 16, 22, 16);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            TextBlock title = new TextBlock();
            title.Text = "调整视频长度";
            title.Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF8));
            title.FontFamily = new FontFamily("Microsoft YaHei UI");
            title.FontSize = 15;
            title.Margin = new Thickness(0, 0, 0, 4);
            root.Children.Add(title);
            Grid.SetRow(title, 0);

            rangeText = new TextBlock();
            rangeText.Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0x9C, 0xA6));
            rangeText.FontFamily = new FontFamily("Microsoft YaHei UI");
            rangeText.FontSize = 11.5;
            rangeText.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(rangeText);
            Grid.SetRow(rangeText, 1);

            StackPanel startPanel = BuildSliderRow("起点", out startSlider, out startLabel, 0);
            root.Children.Add(startPanel);
            Grid.SetRow(startPanel, 2);

            StackPanel endPanel = BuildSliderRow("终点", out endSlider, out endLabel, total);
            root.Children.Add(endPanel);
            Grid.SetRow(endPanel, 3);

            // buttons
            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.VerticalAlignment = VerticalAlignment.Bottom;
            buttons.Margin = new Thickness(0, 8, 0, 0);

            Button cancel = new Button();
            cancel.Content = "取消";
            cancel.Style = BuildButtonStyle(false);
            cancel.Click += delegate { DialogResult = false; };
            buttons.Children.Add(cancel);

            Button ok = new Button();
            ok.Content = "确定";
            ok.Style = BuildButtonStyle(true);
            ok.Click += delegate
            {
                if (EndSeconds - StartSeconds < 0.5)
                {
                    MessageBox.Show(this, "终点要比起点晚至少 0.5 秒。", "调整视频长度", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                DialogResult = true;
            };
            buttons.Children.Add(ok);
            root.Children.Add(buttons);
            Grid.SetRow(buttons, 4);

            Content = root;

            startSlider.Value = Math.Max(0, Math.Min(total - 1, current.TotalSeconds));
            endSlider.Value = total;
            startSlider.ValueChanged += delegate { UpdateRange(); };
            endSlider.ValueChanged += delegate { UpdateRange(); };
            UpdateRange();
        }

        StackPanel BuildSliderRow(string name, out Slider slider, out TextBlock valueLabel, double initial)
        {
            StackPanel panel = new StackPanel();
            panel.Margin = new Thickness(0, 0, 0, 6);

            DockPanel line = new DockPanel();
            TextBlock label = new TextBlock();
            label.Text = name;
            label.Foreground = new SolidColorBrush(Color.FromRgb(0xC4, 0xC4, 0xCC));
            label.FontFamily = new FontFamily("Microsoft YaHei UI");
            label.FontSize = 12;
            label.Width = 40;
            DockPanel.SetDock(label, Dock.Left);
            line.Children.Add(label);

            valueLabel = new TextBlock();
            valueLabel.Foreground = new SolidColorBrush(Color.FromRgb(0xEC, 0xEC, 0xF1));
            valueLabel.FontFamily = new FontFamily("Segoe UI");
            valueLabel.FontSize = 12;
            valueLabel.HorizontalAlignment = HorizontalAlignment.Right;
            valueLabel.TextAlignment = TextAlignment.Right;
            valueLabel.Width = 70;
            DockPanel.SetDock(valueLabel, Dock.Right);
            line.Children.Add(valueLabel);

            panel.Children.Add(line);

            slider = new Slider();
            slider.Minimum = 0;
            slider.Maximum = total;
            slider.Value = initial;
            slider.Height = 22;
            slider.IsMoveToPointEnabled = true;
            panel.Children.Add(slider);

            return panel;
        }

        void UpdateRange()
        {
            double s = startSlider.Value;
            double e = endSlider.Value;
            if (s > e - 0.5)
            {
                if (startSlider.IsMouseCaptureWithin) e = Math.Min(total, s + 0.5);
                else s = Math.Max(0, e - 0.5);
            }
            StartSeconds = s;
            EndSeconds = e;
            startLabel.Text = Format(s);
            endLabel.Text = Format(e);
            rangeText.Text = "总长 " + Format(total) + "　·　选中 " + Format(e - s);
        }

        static string Format(double seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds(seconds);
            if (t.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
            return string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }

        static Style BuildButtonStyle(bool primary)
        {
            Style s = new Style(typeof(Button));
            s.Setters.Add(new Setter(Button.HeightProperty, 30.0));
            s.Setters.Add(new Setter(Button.MarginProperty, new Thickness(8, 0, 0, 0)));
            s.Setters.Add(new Setter(Button.PaddingProperty, new Thickness(16, 0, 16, 0)));
            s.Setters.Add(new Setter(Button.BorderThicknessProperty, new Thickness(0)));
            s.Setters.Add(new Setter(Button.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF7))));
            s.Setters.Add(new Setter(Button.FontFamilyProperty, new FontFamily("Microsoft YaHei UI")));
            s.Setters.Add(new Setter(Button.FontSizeProperty, 12.5));
            s.Setters.Add(new Setter(Button.CursorProperty, Cursors.Hand));
            s.Setters.Add(new Setter(Button.BackgroundProperty, new SolidColorBrush(primary
                ? Color.FromRgb(0x0A, 0x84, 0xFF)
                : Color.FromRgb(0x3A, 0x3A, 0x42))));

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            ControlTemplate template = new ControlTemplate(typeof(Button));
            template.VisualTree = border;
            s.Setters.Add(new Setter(Button.TemplateProperty, template));
            return s;
        }
    }
}
