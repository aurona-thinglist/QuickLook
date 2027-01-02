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
            title.FontFamily = Theme.UiFont;
            title.FontSize = 13;
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(0, 14, 0, 6);
            panel.Children.Add(title);

            TextBlock body = new TextBlock();
            body.Text = "你可以选择存储更改，或者存储为新片段。此操作无法撤销。";
            body.TextWrapping = TextWrapping.Wrap;
            body.TextAlignment = TextAlignment.Center;
            body.Foreground = new SolidColorBrush(Color.FromRgb(0x73, 0x73, 0x7A));
            body.FontFamily = Theme.UiFont;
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
            b.FontFamily = Theme.UiFont;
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

    /// <summary>
    /// App-styled confirmation / message dialog. Borderless and rounded like AboutDialog,
    /// using the same PingFang font and light/dark palette as QuickLook.
    /// </summary>
    public sealed class QuickDialog : Window
    {
        Button primaryButton;

        public QuickDialog(string title, string message, string primaryText, string secondaryText)
        {
            Title = title;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Width = 408;
            SizeToContent = SizeToContent.Height;
            FontFamily = Theme.UiFont;
            bool dark = Theme.IsDark;
            Color bg = dark ? Color.FromRgb(0x2C, 0x2C, 0x2E) : Color.FromRgb(0xF4, 0xF4, 0xF8);
            Background = new SolidColorBrush(bg);
            BuildUi(title, message, primaryText, secondaryText, dark);
            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int pref = Native.DWMWCP_ROUND;
                try { Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)); } catch { }
            };
            Loaded += delegate
            {
                try { if (primaryButton != null) primaryButton.Focus(); } catch { }
            };
        }

        void BuildUi(string titleText, string message, string primaryText, string secondaryText, bool dark)
        {
            Color fg = dark ? Color.FromRgb(0xF4, 0xF4, 0xF8) : Color.FromRgb(0x1C, 0x1C, 0x1E);
            Color sub = dark ? Color.FromRgb(0x9C, 0x9C, 0xA6) : Color.FromRgb(0x73, 0x73, 0x7A);
            Grid root = new Grid();
            root.Margin = new Thickness(28, 20, 28, 20);
            StackPanel panel = new StackPanel();
            panel.VerticalAlignment = VerticalAlignment.Center;
            panel.HorizontalAlignment = HorizontalAlignment.Center;

            Image icon = new Image();
            icon.Width = 56;
            icon.Height = 56;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            try
            {
                string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app-icon.png");
                if (System.IO.File.Exists(p))
                {
                    System.Windows.Media.Imaging.BitmapImage bi = new System.Windows.Media.Imaging.BitmapImage(new Uri(p, UriKind.Absolute));
                    bi.Freeze();
                    icon.Source = bi;
                }
            }
            catch { }
            panel.Children.Add(icon);

            TextBlock title = new TextBlock();
            title.Text = titleText;
            title.FontFamily = Theme.UiFont;
            title.FontSize = 15;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = new SolidColorBrush(fg);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.TextAlignment = TextAlignment.Center;
            title.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(title);

            TextBlock body = new TextBlock();
            body.Text = message;
            body.FontFamily = Theme.UiFont;
            body.FontSize = 12.5;
            body.Foreground = new SolidColorBrush(sub);
            body.TextWrapping = TextWrapping.Wrap;
            body.TextAlignment = TextAlignment.Center;
            body.HorizontalAlignment = HorizontalAlignment.Center;
            body.MaxWidth = 350;
            body.Margin = new Thickness(0, 8, 0, 18);
            panel.Children.Add(body);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Center;
            if (!string.IsNullOrEmpty(secondaryText))
            {
                Button cancel = MakeButton(secondaryText, false, dark);
                cancel.Width = 96;
                cancel.Margin = new Thickness(0, 0, 10, 0);
                cancel.Click += delegate { DialogResult = false; };
                buttons.Children.Add(cancel);
            }
            primaryButton = MakeButton(primaryText, true, dark);
            primaryButton.Width = 96;
            primaryButton.Click += delegate { DialogResult = true; };
            buttons.Children.Add(primaryButton);
            panel.Children.Add(buttons);
            root.Children.Add(panel);
            Content = root;

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { DialogResult = false; e.Handled = true; }
                else if (e.Key == Key.Enter) { DialogResult = true; e.Handled = true; }
            };
        }

        static Button MakeButton(string text, bool primary, bool dark)
        {
            Button b = new Button();
            b.Content = text;
            b.Height = 32;
            b.FontFamily = Theme.UiFont;
            b.FontSize = 12.5;
            b.Cursor = Cursors.Hand;
            b.Foreground = new SolidColorBrush(primary ? Colors.White : (dark ? Color.FromRgb(0xE4, 0xE4, 0xEA) : Color.FromRgb(0x1C, 0x1C, 0x1E)));
            b.Background = new SolidColorBrush(primary ? Color.FromRgb(0x0A, 0x84, 0xFF) : (dark ? Color.FromRgb(0x3A, 0x3A, 0x44) : Color.FromRgb(0xFF, 0xFF, 0xFF)));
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
                b.Background = new SolidColorBrush(primary ? Color.FromRgb(0x0A, 0x74, 0xE0) : (dark ? Color.FromRgb(0x4A, 0x4A, 0x56) : Color.FromRgb(0xEC, 0xEC, 0xF1)));
            };
            b.MouseLeave += delegate
            {
                b.Background = new SolidColorBrush(primary ? Color.FromRgb(0x0A, 0x84, 0xFF) : (dark ? Color.FromRgb(0x3A, 0x3A, 0x44) : Color.FromRgb(0xFF, 0xFF, 0xFF)));
            };
            return b;
        }

        public static bool Confirm(Window owner, string title, string message, string primaryText, string cancelText)
        {
            QuickDialog dialog = new QuickDialog(title, message, primaryText, cancelText);
            dialog.Owner = owner;
            return dialog.ShowDialog() == true;
        }

        public static void Message(Window owner, string title, string message)
        {
            QuickDialog dialog = new QuickDialog(title, message, "好", null);
            dialog.Owner = owner;
            dialog.ShowDialog();
        }
    }
}
