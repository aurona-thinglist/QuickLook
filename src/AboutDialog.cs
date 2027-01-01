using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace QuickLook
{
    /// <summary>
    /// About dialog styled after the app (rounded, follows the light/dark theme).
    /// </summary>
    public sealed class AboutDialog : Window
    {
        public AboutDialog()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Width = 360;
            Height = 250;

            bool dark = Theme.IsDark;
            Color bg = dark ? Color.FromRgb(0x2C, 0x2C, 0x2E) : Color.FromRgb(0xF4, 0xF4, 0xF8);
            Color fg = dark ? Color.FromRgb(0xF4, 0xF4, 0xF8) : Color.FromRgb(0x1C, 0x1C, 0x1E);
            Color sub = dark ? Color.FromRgb(0x9C, 0x9C, 0xA6) : Color.FromRgb(0x73, 0x73, 0x7A);
            Background = new SolidColorBrush(bg);

            BuildUi(fg, sub, dark);

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int pref = Native.DWMWCP_ROUND;
                try { Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)); } catch { }
            };


        }

        void BuildUi(Color fg, Color sub, bool dark)
        {
            StackPanel panel = new StackPanel();
            panel.VerticalAlignment = VerticalAlignment.Center;
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Margin = new Thickness(28, 0, 28, 0);

            Border iconFrame = new Border();
            iconFrame.Width = 78;
            iconFrame.Height = 78;
            iconFrame.CornerRadius = new CornerRadius(18);
            iconFrame.Background = Brushes.Transparent;
            iconFrame.HorizontalAlignment = HorizontalAlignment.Center;
            iconFrame.RenderTransformOrigin = new Point(0.5, 0.5);
            iconFrame.RenderTransform = new ScaleTransform(0.8, 0.8);
            Image icon = new Image();
            icon.Width = 56;
            icon.Height = 56;
            icon.Clip = new RectangleGeometry(new Rect(0, 0, 56, 56), 13, 13);
            try
            {
                System.Drawing.Icon appIcon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
                if (appIcon != null)
                {
                    System.Windows.Media.Imaging.BitmapSource src =
                        System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(appIcon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    icon.Source = src;
                    appIcon.Dispose();
                }
            }
            catch
            {
            }
            iconFrame.Child = icon;
            panel.Children.Add(iconFrame);

            Loaded += delegate
            {
                DoubleAnimation grow = new DoubleAnimation(0.8, 1.0, TimeSpan.FromMilliseconds(220));
                grow.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                iconFrame.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                iconFrame.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                DoubleAnimation fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180));
                panel.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            };

            TextBlock name = new TextBlock();
            name.Text = "快览";
            name.FontFamily = new FontFamily("Microsoft YaHei UI");
            name.FontSize = 17;
            name.FontWeight = FontWeights.SemiBold;
            name.Foreground = new SolidColorBrush(fg);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.Margin = new Thickness(0, 14, 0, 0);
            panel.Children.Add(name);

            TextBlock version = new TextBlock();
            version.Text = "版本 1.5.6";
            version.FontFamily = new FontFamily("Segoe UI");
            version.FontSize = 12.5;
            version.Foreground = new SolidColorBrush(sub);
            version.HorizontalAlignment = HorizontalAlignment.Center;
            version.Margin = new Thickness(0, 6, 0, 0);
            panel.Children.Add(version);

            TextBlock author = new TextBlock();
            author.Text = "作者：极光";
            author.FontFamily = new FontFamily("Microsoft YaHei UI");
            author.FontSize = 12;
            author.Foreground = new SolidColorBrush(sub);
            author.HorizontalAlignment = HorizontalAlignment.Center;
            author.Margin = new Thickness(0, 2, 0, 0);
            panel.Children.Add(author);

            Grid root = new Grid();
            root.Children.Add(panel);

            Button close = new Button();
            close.Content = "\uE711";
            close.FontFamily = new FontFamily("Segoe MDL2 Assets");
            close.FontSize = 10;
            close.Width = 24;
            close.Height = 24;
            close.HorizontalAlignment = HorizontalAlignment.Left;
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Margin = new Thickness(10, 10, 0, 0);
            close.Cursor = Cursors.Hand;
            close.Foreground = new SolidColorBrush(fg);
            close.Background = new SolidColorBrush(dark ? Color.FromRgb(0x3A, 0x3A, 0x44) : Color.FromRgb(0xE3, 0xE3, 0xEA));
            close.BorderThickness = new Thickness(0);
            ControlTemplate ct = new ControlTemplate(typeof(Button));
            FrameworkElementFactory cb = new FrameworkElementFactory(typeof(Border));
            cb.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            cb.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            FrameworkElementFactory cc = new FrameworkElementFactory(typeof(ContentPresenter));
            cc.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cc.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            cb.AppendChild(cc);
            ct.VisualTree = cb;
            close.Template = ct;
            close.Click += delegate
            {
                DoubleAnimation fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(150));
                fade.Completed += delegate { Close(); };
                BeginAnimation(UIElement.OpacityProperty, fade);
            };
            root.Children.Add(close);

            Border shell = new Border();
            shell.CornerRadius = new CornerRadius(14);
            shell.Background = new SolidColorBrush(dark ? Color.FromRgb(0x2C, 0x2C, 0x2E) : Color.FromRgb(0xF4, 0xF4, 0xF8));
            shell.ClipToBounds = true;
            shell.Child = root;
            Content = shell;
        }
    }
}
