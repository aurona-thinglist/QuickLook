using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace QuickLookSetup
{
    public sealed class InstallerWindow : Window
    {
        readonly SetupOptions options;
        TextBox dirBox;
        CheckBox desktopCheck;
        CheckBox startMenuCheck;
        CheckBox launchCheck;
        CheckBox readmeCheck;
        ProgressBar progressBar;
        Button installButton;
        Button cancelButton;
        Button browseButton;
        TextBlock statusText;
        bool busy;
        bool installed;

        public InstallerWindow(SetupOptions options)
        {
            this.options = options;
            Title = "快览 安装程序";
            Width = 540;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = LoadUiFont();
            Background = BuildBackground();
            BuildUi();
        }

        static FontFamily installerFont;
        static bool installerFontTried;

        static FontFamily LoadUiFont()
        {
            if (installerFontTried) return installerFont;
            installerFontTried = true;
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "QuickLookSetup");
                string path = Path.Combine(dir, "pingfang.ttf");
                if (!File.Exists(path) || new FileInfo(path).Length < 1000000)
                {
                    Directory.CreateDirectory(dir);
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                    {
                        if (s != null)
                        {
                            using (ZipArchive za = new ZipArchive(s, ZipArchiveMode.Read))
                            {
                                ZipArchiveEntry e = za.GetEntry("fonts/pingfang.ttf");
                                if (e != null)
                                {
                                    using (Stream es = e.Open())
                                    using (FileStream fs = File.Create(path))
                                    {
                                        es.CopyTo(fs);
                                    }
                                }
                            }
                        }
                    }
                }
                if (File.Exists(path) && new FileInfo(path).Length > 1000000)
                {
                    installerFont = new FontFamily("file:///" + path.Replace("\\", "/") + "#.萍方-简, Microsoft YaHei UI, Segoe UI");
                    return installerFont;
                }
            }
            catch
            {
            }
            installerFont = new FontFamily("Microsoft YaHei UI");
            return installerFont;
        }

        static Brush BuildBackground()
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0, 0);
            brush.EndPoint = new Point(1, 1);
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xE9, 0xF1, 0xFF), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xF4, 0xF7, 0xFC), 0.55));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xF0, 0xEE, 0xFA), 1));
            return brush;
        }

        void BuildUi()
        {
            Border card = new Border();
            card.Background = Brushes.White;
            card.CornerRadius = new CornerRadius(16);
            card.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE7, 0xF2));
            card.BorderThickness = new Thickness(1);
            card.Margin = new Thickness(22, 22, 22, 22);
            card.Padding = new Thickness(26, 24, 26, 22);

            StackPanel root = new StackPanel();
            card.Child = root;

            // Header
            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Image icon = new Image();
            icon.Width = 42;
            icon.Height = 42;
            icon.Source = LoadIcon();
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            header.Children.Add(icon);

            StackPanel titlePanel = new StackPanel();
            titlePanel.Margin = new Thickness(12, 0, 0, 0);
            titlePanel.VerticalAlignment = VerticalAlignment.Center;
            TextBlock title = new TextBlock();
            title.Text = "安装 快览";
            title.FontSize = 22;
            title.FontWeight = FontWeights.Bold;
            title.Foreground = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E));
            titlePanel.Children.Add(title);
            TextBlock subtitle = new TextBlock();
            subtitle.Text = "版本 " + SetupInfo.Version + "　按空格速览文件：视频 / 音频 / 图片 / Office / PDF";
            subtitle.FontSize = 12;
            subtitle.Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x93));
            subtitle.Margin = new Thickness(0, 4, 0, 0);
            titlePanel.Children.Add(subtitle);
            Grid.SetColumn(titlePanel, 1);
            header.Children.Add(titlePanel);
            root.Children.Add(header);

            // Install directory
            TextBlock dirLabel = new TextBlock();
            dirLabel.Text = "安装目录";
            dirLabel.FontSize = 12.5;
            dirLabel.Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x6B, 0x70));
            dirLabel.Margin = new Thickness(0, 20, 0, 6);
            root.Children.Add(dirLabel);

            Grid dirRow = new Grid();
            dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            dirBox = new TextBox();
            dirBox.FontSize = 12.5;
            dirBox.Height = 34;
            dirBox.Padding = new Thickness(8, 6, 8, 6);
            dirBox.VerticalContentAlignment = VerticalAlignment.Center;
            dirBox.Text = string.IsNullOrEmpty(options.InstallDir) ? SetupCore.DefaultInstallDir : options.InstallDir;
            Grid.SetColumn(dirBox, 0);
            dirRow.Children.Add(dirBox);
            browseButton = new Button();
            browseButton.Content = "浏览…";
            browseButton.Width = 76;
            browseButton.Height = 34;
            browseButton.Margin = new Thickness(8, 0, 0, 0);
            browseButton.Click += OnBrowse;
            Grid.SetColumn(browseButton, 1);
            dirRow.Children.Add(browseButton);
            root.Children.Add(dirRow);

            // Options
            desktopCheck = new CheckBox();
            desktopCheck.Content = "创建桌面快捷方式";
            desktopCheck.IsChecked = options.CreateDesktopShortcut;
            desktopCheck.FontSize = 13;
            desktopCheck.Margin = new Thickness(0, 16, 0, 0);
            root.Children.Add(desktopCheck);

            startMenuCheck = new CheckBox();
            startMenuCheck.Content = "添加到开始菜单";
            startMenuCheck.IsChecked = options.CreateStartMenuShortcut;
            startMenuCheck.FontSize = 13;
            startMenuCheck.Margin = new Thickness(0, 9, 0, 0);
            root.Children.Add(startMenuCheck);

            launchCheck = new CheckBox();
            launchCheck.Content = "安装完成后启动快览";
            launchCheck.IsChecked = options.LaunchAfterInstall;
            launchCheck.FontSize = 13;
            launchCheck.Margin = new Thickness(0, 9, 0, 0);
            root.Children.Add(launchCheck);

            readmeCheck = new CheckBox();
            readmeCheck.Content = "安装完成后查看使用说明";
            readmeCheck.IsChecked = true;
            readmeCheck.FontSize = 13;
            readmeCheck.Margin = new Thickness(0, 9, 0, 0);
            root.Children.Add(readmeCheck);

            TextBlock note = new TextBlock();
            note.Text = "安装到当前用户目录，无需管理员权限。";
            note.FontSize = 11.5;
            note.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA0));
            note.Margin = new Thickness(0, 14, 0, 0);
            root.Children.Add(note);

            statusText = new TextBlock();
            statusText.FontSize = 12.5;
            statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF));
            statusText.Margin = new Thickness(0, 10, 0, 0);
            statusText.MinHeight = 18;
            root.Children.Add(statusText);

            progressBar = new ProgressBar();
            progressBar.Height = 6;
            progressBar.Minimum = 0;
            progressBar.Maximum = 100;
            progressBar.Margin = new Thickness(0, 8, 0, 0);
            progressBar.Foreground = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF));
            progressBar.Background = new SolidColorBrush(Color.FromRgb(0xE2, 0xEB, 0xF7));
            progressBar.BorderThickness = new Thickness(0);
            progressBar.Visibility = Visibility.Collapsed;
            root.Children.Add(progressBar);

            // Buttons
            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new Thickness(0, 16, 0, 0);
            cancelButton = new Button();
            cancelButton.Content = "取消";
            cancelButton.Width = 84;
            cancelButton.Height = 34;
            cancelButton.Click += delegate { Close(); };
            buttons.Children.Add(cancelButton);
            installButton = new Button();
            installButton.Content = "安装";
            installButton.Width = 96;
            installButton.Height = 34;
            installButton.Margin = new Thickness(8, 0, 0, 0);
            installButton.Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF));
            installButton.Foreground = Brushes.White;
            installButton.BorderThickness = new Thickness(0);
            installButton.IsDefault = true;
            installButton.Click += OnInstallClick;
            buttons.Children.Add(installButton);
            root.Children.Add(buttons);

            Content = card;
        }

        static ImageSource LoadIcon()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                {
                    if (stream == null) return null;
                    IconBitmapDecoder decoder = new IconBitmapDecoder(stream,
                        BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    BitmapFrame best = null;
                    foreach (BitmapFrame frame in decoder.Frames)
                    {
                        if (best == null || frame.PixelWidth > best.PixelWidth) best = frame;
                    }
                    return best;
                }
            }
            catch { return null; }
        }

        void OnBrowse(object sender, RoutedEventArgs e)
        {
            using (WF.FolderBrowserDialog dialog = new WF.FolderBrowserDialog())
            {
                dialog.Description = "选择快览的安装目录";
                try
                {
                    if (!string.IsNullOrEmpty(dirBox.Text) && Directory.Exists(dirBox.Text))
                        dialog.SelectedPath = dirBox.Text;
                }
                catch { }
                if (dialog.ShowDialog() == WF.DialogResult.OK)
                {
                    string picked = dialog.SelectedPath;
                    try
                    {
                        // Always install into a "QuickLook" subfolder of the folder the user picked
                        // (unless they already picked a folder named QuickLook).
                        string leaf = Path.GetFileName(picked.TrimEnd('\\', '/'));
                        if (!string.Equals(leaf, "QuickLook", StringComparison.OrdinalIgnoreCase))
                            picked = Path.Combine(picked, "QuickLook");
                    }
                    catch { }
                    dirBox.Text = picked;
                }
            }
        }

        void SetBusy(bool value)
        {
            busy = value;
            dirBox.IsEnabled = !value;
            browseButton.IsEnabled = !value;
            desktopCheck.IsEnabled = !value;
            startMenuCheck.IsEnabled = !value;
            launchCheck.IsEnabled = !value;
            readmeCheck.IsEnabled = !value;
        }

        void OnInstallClick(object sender, RoutedEventArgs e)
        {
            if (installed)
            {
                Close();
                return;
            }
            if (busy) return;
            string dir = dirBox.Text == null ? "" : dirBox.Text.Trim().Trim('"');
            if (dir.Length == 0)
            {
                MessageBox.Show("请输入安装目录。", "快览 安装程序", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (!Path.IsPathRooted(dir))
            {
                MessageBox.Show("请输入完整的安装路径（例如 D:\\QuickLook）。", "快览 安装程序", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SetupOptions o = new SetupOptions();
            o.InstallDir = dir;
            o.CreateDesktopShortcut = desktopCheck.IsChecked == true;
            o.CreateStartMenuShortcut = startMenuCheck.IsChecked == true;
            o.LaunchAfterInstall = launchCheck.IsChecked == true;
            o.OpenReadme = readmeCheck.IsChecked == true;
            o.WriteRegistry = true;
            o.Silent = false;

            SetBusy(true);
            statusText.Text = "正在安装…";
            progressBar.Value = 0;
            progressBar.Visibility = Visibility.Visible;
            installButton.Content = "请稍候";
            installButton.IsEnabled = false;
            cancelButton.IsEnabled = false;

            Thread thread = new Thread(delegate()
            {
                SetupResult result = SetupCore.Install(o, delegate(int percent)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try { progressBar.Value = percent; } catch { }
                    }));
                });
                Dispatcher.BeginInvoke(new Action(delegate { OnInstallDone(result, o); }));
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void OnInstallDone(SetupResult result, SetupOptions o)
        {
            SetBusy(false);
            installButton.IsEnabled = true;
            cancelButton.IsEnabled = true;
            if (!result.Success)
            {
                progressBar.Visibility = Visibility.Collapsed;
                statusText.Text = "安装失败。";
                installButton.Content = "安装";
                MessageBox.Show(result.Error ?? "安装失败", "快览 安装程序", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            installed = true;
            progressBar.Value = 100;
            cancelButton.Visibility = Visibility.Collapsed;
            installButton.Content = "完成";
            if (o.OpenReadme)
            {
                try
                {
                    string readme = Path.Combine(result.InstallDir, "使用说明.html");
                    if (File.Exists(readme)) SetupCore.OpenFile(readme);
                }
                catch { }
            }
            if (o.LaunchAfterInstall)
            {
                statusText.Text = "安装完成，正在启动快览…";
                try { SetupCore.LaunchApp(result.ExePath); } catch { }
                DispatcherTimer timer = new DispatcherTimer();
                timer.Interval = TimeSpan.FromMilliseconds(900);
                timer.Tick += delegate { timer.Stop(); Close(); };
                timer.Start();
            }
            else
            {
                statusText.Text = "安装完成。";
            }
        }
    }
}
