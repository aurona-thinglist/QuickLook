using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace QuickLook
{
    /// <summary>
    /// "Save changes?" dialog with three choices: new clip / replace / cancel.
    /// </summary>
    public sealed class TrimSaveDialog : Window
    {
        public int Mode { get; private set; }

        public TrimSaveDialog(string fileName)
        {
            Mode = 2;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF7));
            Width = 430;
            Height = 320;

            BuildUi(fileName);

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int pref = Native.DWMWCP_ROUND;
                try { Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)); } catch { }
            };
        }

        void BuildUi(string fileName)
        {
            Grid root = new Grid();
            root.Margin = new Thickness(24, 18, 24, 18);

            StackPanel panel = new StackPanel();
            panel.VerticalAlignment = VerticalAlignment.Center;

            System.Windows.Controls.Image icon = new System.Windows.Controls.Image();
            icon.Width = 62;
            icon.Height = 62;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            try
            {
                string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scissors.png");
                if (System.IO.File.Exists(p))
                {
                    System.Windows.Media.Imaging.BitmapImage bi =
                        new System.Windows.Media.Imaging.BitmapImage(new Uri(p, UriKind.Absolute));
                    bi.Freeze();
                    icon.Source = bi;
                }
            }
            catch
            {
            }
            panel.Children.Add(icon);

            TextBlock title = new TextBlock();
            title.Text = "你要存储对文稿\u201c" + fileName + "\u201d所做的更改吗？";
            title.TextWrapping = TextWrapping.Wrap;
            title.TextAlignment = TextAlignment.Center;
            title.Foreground = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E));
            title.FontFamily = new FontFamily("Microsoft YaHei UI");
            title.FontSize = 13;
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(0, 14, 0, 6);
            panel.Children.Add(title);

            TextBlock body = new TextBlock();
            body.Text = "你可以选择存储更改，或者存储为新片段。此操作无法撤销。";
            body.TextWrapping = TextWrapping.Wrap;
            body.TextAlignment = TextAlignment.Center;
            body.Foreground = new SolidColorBrush(Color.FromRgb(0x73, 0x73, 0x7A));
            body.FontFamily = new FontFamily("Microsoft YaHei UI");
            body.FontSize = 11.5;
            body.Margin = new Thickness(0, 0, 0, 16);
            panel.Children.Add(body);

            Button newClip = MakeButton("新片段", true);
            newClip.Margin = new Thickness(40, 0, 40, 8);
            newClip.Click += delegate { Mode = 0; DialogResult = true; };
            panel.Children.Add(newClip);

            Button replace = MakeButton("替换", false);
            replace.Margin = new Thickness(40, 0, 40, 8);
            replace.Click += delegate { Mode = 1; DialogResult = true; };
            panel.Children.Add(replace);

            Button cancel = MakeButton("取消", false);
            cancel.Margin = new Thickness(40, 0, 40, 0);
            cancel.Click += delegate { Mode = 2; DialogResult = false; };
            panel.Children.Add(cancel);

            root.Children.Add(panel);
            Content = root;

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    Mode = 2;
                    DialogResult = false;
                }
            };
        }

        static Button MakeButton(string text, bool primary)
        {
            Button b = new Button();
            b.Content = text;
            b.Height = 32;
            b.FontFamily = new FontFamily("Microsoft YaHei UI");
            b.FontSize = 12.5;
            b.Cursor = Cursors.Hand;
            b.Foreground = new SolidColorBrush(primary ? Colors.White : Color.FromRgb(0x1C, 0x1C, 0x1E));
            b.Background = new SolidColorBrush(primary ? Color.FromRgb(0x0A, 0x84, 0xFF) : Color.FromRgb(0xFF, 0xFF, 0xFF));
            b.BorderThickness = new Thickness(0);

            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            b.Template = template;

            b.MouseEnter += delegate
            {
                b.Background = new SolidColorBrush(primary ? Color.FromRgb(0x0A, 0x74, 0xE0) : Color.FromRgb(0xEC, 0xEC, 0xF1));
            };
            b.MouseLeave += delegate
            {
                b.Background = new SolidColorBrush(primary ? Color.FromRgb(0x0A, 0x84, 0xFF) : Color.FromRgb(0xFF, 0xFF, 0xFF));
            };
            return b;
        }
    }
}
