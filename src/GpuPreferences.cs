using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace QuickLook
{
    /// <summary>
    /// Persistent GPU acceleration preference plus runtime encoder probing.
    /// </summary>
    internal static class GpuAcceleration
    {
        const string KeyPath = @"Software\QuickLook";
        const string EnabledValue = "GpuAcceleration";
        const string EncoderValue = "GpuEncoder";
        public const string Auto = "auto";
        public static readonly string[] Encoders = { "h264_nvenc", "h264_qsv", "h264_amf" };

        public static bool Enabled = true;
        public static string Preferred = Auto;

        static bool loaded;
        static volatile bool probed;
        static readonly object ProbeLock = new object();
        static volatile Dictionary<string, bool> Support = new Dictionary<string, bool>();

        public static bool HasResults { get { return probed; } }

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    if (k == null) return;
                    object v = k.GetValue(EnabledValue);
                    if (v is int) Enabled = (int)v != 0;
                    string e = k.GetValue(EncoderValue) as string;
                    if (!string.IsNullOrEmpty(e)) Preferred = e;
                }
            }
            catch { }
            if (Preferred != Auto && Array.IndexOf(Encoders, Preferred) < 0) Preferred = Auto;
        }

        public static void Save()
        {
            Load();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(KeyPath))
                {
                    k.SetValue(EnabledValue, Enabled ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue(EncoderValue, Preferred ?? Auto, RegistryValueKind.String);
                }
            }
            catch { }
        }

        public static string Label(string encoder)
        {
            switch (encoder)
            {
                case "h264_nvenc": return "NVIDIA NVENC";
                case "h264_qsv": return "Intel Quick Sync (QSV)";
                case "h264_amf": return "AMD AMF";
                default: return "自动";
            }
        }

        public static string EncoderOptions(string encoder)
        {
            switch (encoder)
            {
                case "h264_nvenc": return "-c:v h264_nvenc -preset p4 -cq 23 -b:v 0";
                case "h264_qsv": return "-c:v h264_qsv -preset fast -global_quality 23";
                case "h264_amf": return "-c:v h264_amf -quality speed -rc cqp -qp_i 23 -qp_p 23";
                default: return null;
            }
        }

        static bool ProbeEncoder(string ffmpeg, string args, int timeoutMs)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(ffmpeg, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        return false;
                    }
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        public static void Probe(string ffmpeg, bool force)
        {
            Load();
            if (probed && !force) return;
            Dictionary<string, bool> results = new Dictionary<string, bool>();
            if (string.IsNullOrEmpty(ffmpeg) || !File.Exists(ffmpeg))
            {
                Log.Write("gpu probe: ffmpeg not found");
            }
            else
            {
                foreach (string encoder in Encoders)
                {
                    string opts = EncoderOptions(encoder);
                    if (opts == null) continue;
                    string probe = "-hide_banner -loglevel error -nostdin -f lavfi -i color=c=black:s=320x180:r=10:d=1 -vf format=yuv420p -an " +
                                   opts + " -f null -";
                    bool ok = ProbeEncoder(ffmpeg, probe, 5000);
                    results[encoder] = ok;
                    Log.Write("gpu probe: " + encoder + "=" + ok);
                }
            }
            lock (ProbeLock)
            {
                Support = results;
                probed = true;
            }
        }

        public static void ProbeAsync(string ffmpeg, bool force, Action done)
        {
            Load();
            if (!force && probed)
            {
                if (done != null) done();
                return;
            }
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                try { Probe(ffmpeg, true); }
                catch (Exception ex) { Log.Write("gpu probe async failed: " + ex.Message); }
                if (done != null)
                {
                    try { done(); } catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        public static bool IsSupported(string encoder)
        {
            if (encoder == Auto) return true;
            Dictionary<string, bool> support = Support;
            bool ok;
            return support.TryGetValue(encoder, out ok) && ok;
        }

        public static string ResolveEncoder(string ffmpeg)
        {
            Load();
            if (!Enabled) return null;
            Probe(ffmpeg, false);
            string preferred = Preferred ?? Auto;
            if (preferred != Auto) return IsSupported(preferred) ? preferred : null;
            foreach (string encoder in Encoders)
            {
                if (IsSupported(encoder)) return encoder;
            }
            return null;
        }

        public static string CurrentDescription(string ffmpeg)
        {
            Load();
            Probe(ffmpeg, false);
            if (!Enabled) return "已关闭（使用 CPU）";
            string encoder = ResolveEncoder(ffmpeg);
            if (Preferred != Auto)
            {
                if (encoder != null) return Label(Preferred);
                return Label(Preferred) + "（不可用，使用 CPU）";
            }
            return encoder == null ? "自动（无可用显卡，使用 CPU）" : "自动 → " + Label(encoder);
        }
    }

    /// <summary>
    /// Preferences window: choose GPU acceleration on/off and encoder type.
    /// Probing is refreshed every time the window opens.
    /// </summary>
    public sealed class GpuPreferencesDialog : Window
    {
        sealed class OptionRow
        {
            public Border Row;
            public TextBlock Radio;
            public TextBlock Status;
            public string Encoder;
        }

        readonly string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
        readonly List<OptionRow> options = new List<OptionRow>();
        bool probingUi;
        bool probeInFlight;
        TextBlock enableMark;
        TextBlock currentText;
        TextBlock probeStatus;

        public GpuPreferencesDialog()
        {
            GpuAcceleration.Load();
            probingUi = !GpuAcceleration.HasResults;
            Title = "首选项";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = 480;
            SizeToContent = SizeToContent.Height;
            FontFamily = Theme.UiFont;
            bool dark = Theme.IsDark;
            Background = new SolidColorBrush(dark ? Color.FromRgb(0x2C, 0x2C, 0x2E) : Color.FromRgb(0xF4, 0xF4, 0xF8));
            BuildUi(dark);
            DialogChrome.EnableDrag(this);
            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int pref = Native.DWMWCP_ROUND;
                try { Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)); } catch { }
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) Close();
            };
            Loaded += delegate { StartProbe(); };
            RefreshUi();
        }

        void StartProbe()
        {
            if (probeInFlight) return;
            probeInFlight = true;
            if (!GpuAcceleration.HasResults) probingUi = true;
            RefreshUi();
            GpuAcceleration.ProbeAsync(ffmpeg, true, delegate
            {
                try
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        probeInFlight = false;
                        probingUi = false;
                        if (IsLoaded) RefreshUi();
                    }));
                }
                catch { }
            });
        }

        void BuildUi(bool dark)
        {
            Color fg = dark ? Color.FromRgb(0xF4, 0xF4, 0xF8) : Color.FromRgb(0x1C, 0x1C, 0x1E);
            Color sub = dark ? Color.FromRgb(0x9C, 0x9C, 0xA6) : Color.FromRgb(0x73, 0x73, 0x7A);
            Color card = dark ? Color.FromRgb(0x35, 0x35, 0x3D) : Color.FromRgb(0xFF, 0xFF, 0xFF);

            StackPanel panel = new StackPanel();
            panel.Margin = new Thickness(26, 46, 26, 20);

            TextBlock title = new TextBlock();
            title.Text = "首选项";
            title.FontFamily = Theme.UiFont;
            title.FontSize = 17;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = new SolidColorBrush(fg);
            panel.Children.Add(title);

            TextBlock subtitle = new TextBlock();
            subtitle.Text = "视频 · 显卡加速";
            subtitle.FontFamily = Theme.UiFont;
            subtitle.FontSize = 12;
            subtitle.Foreground = new SolidColorBrush(sub);
            subtitle.Margin = new Thickness(0, 4, 0, 16);
            panel.Children.Add(subtitle);

            Border cardBorder = new Border();
            cardBorder.CornerRadius = new CornerRadius(10);
            cardBorder.Background = new SolidColorBrush(card);
            cardBorder.Padding = new Thickness(4);
            StackPanel cardPanel = new StackPanel();

            Border enableRow = MakeChoiceRow(dark, true);
            Grid enableGrid = new Grid();
            enableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            enableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock enableLabel = new TextBlock();
            enableLabel.Text = "启用显卡加速";
            enableLabel.FontFamily = Theme.UiFont;
            enableLabel.FontSize = 12.5;
            enableLabel.Foreground = new SolidColorBrush(fg);
            enableLabel.VerticalAlignment = VerticalAlignment.Center;
            enableMark = new TextBlock();
            enableMark.Text = "✓";
            enableMark.FontFamily = Theme.UiFont;
            enableMark.FontSize = 12;
            enableMark.Foreground = new SolidColorBrush(dark ? Color.FromRgb(0x6F, 0xA8, 0xFF) : Color.FromRgb(0x0A, 0x74, 0xE0));
            enableMark.Margin = new Thickness(0, 0, 12, 0);
            enableMark.VerticalAlignment = VerticalAlignment.Center;
            enableGrid.Children.Add(enableMark);
            Grid.SetColumn(enableLabel, 1);
            enableGrid.Children.Add(enableLabel);
            enableRow.Child = enableGrid;
            enableRow.Tag = "interactive";
            enableRow.MouseLeftButtonUp += delegate
            {
                GpuAcceleration.Enabled = !GpuAcceleration.Enabled;
                GpuAcceleration.Save();
                RefreshUi();
            };
            cardPanel.Children.Add(enableRow);

            currentText = new TextBlock();
            currentText.FontFamily = Theme.UiFont;
            currentText.FontSize = 11.5;
            currentText.Foreground = new SolidColorBrush(sub);
            currentText.Margin = new Thickness(12, 2, 12, 10);
            cardPanel.Children.Add(currentText);

            AddOption(cardPanel, "auto", "自动选择", "优先 NVIDIA → Intel → AMD", dark, fg, sub);
            AddOption(cardPanel, "h264_nvenc", "NVIDIA NVENC", "", dark, fg, sub);
            AddOption(cardPanel, "h264_qsv", "Intel Quick Sync (QSV)", "", dark, fg, sub);
            AddOption(cardPanel, "h264_amf", "AMD AMF", "", dark, fg, sub);

            Border probeRow = MakeChoiceRow(dark, false);
            probeStatus = new TextBlock();
            probeStatus.Text = "重新检测显卡支持";
            probeStatus.FontFamily = Theme.UiFont;
            probeStatus.FontSize = 12;
            probeStatus.Foreground = new SolidColorBrush(dark ? Color.FromRgb(0x6F, 0xA8, 0xFF) : Color.FromRgb(0x0A, 0x74, 0xE0));
            probeRow.Child = probeStatus;
            probeRow.Tag = "interactive";
            probeRow.MouseLeftButtonUp += delegate
            {
                StartProbe();
            };
            cardPanel.Children.Add(probeRow);

            cardBorder.Child = cardPanel;
            panel.Children.Add(cardBorder);

            TextBlock hint = new TextBlock();
            hint.Text = "显卡加速用于视频旋转、视频转码 / 裁剪重编码和 mpv 视频硬解；所选类型不可用或编码失败时会回退 CPU。普通 WPF 视频播放与 Word / PDF 页面渲染由系统、Office 和 WPF 处理，没有应用内 GPU 开关。";
            hint.FontFamily = Theme.UiFont;
            hint.FontSize = 11.5;
            hint.Foreground = new SolidColorBrush(sub);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(2, 12, 2, 16);
            panel.Children.Add(hint);

            Grid root = new Grid();
            root.Children.Add(panel);
            Button close = DialogChrome.MakeCloseButton(this, dark);
            root.Children.Add(close);
            Content = root;
        }

        void AddOption(StackPanel parent, string encoder, string name, string description, bool dark, Color fg, Color sub)
        {
            OptionRow option = new OptionRow();
            option.Encoder = encoder;
            option.Row = MakeChoiceRow(dark, false);
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            option.Radio = new TextBlock();
            option.Radio.FontFamily = Theme.UiFont;
            option.Radio.FontSize = 13;
            option.Radio.VerticalAlignment = VerticalAlignment.Center;
            option.Radio.Margin = new Thickness(0, 0, 10, 0);
            g.Children.Add(option.Radio);
            TextBlock label = new TextBlock();
            label.Text = string.IsNullOrEmpty(description) ? name : name + "   " + description;
            label.FontFamily = Theme.UiFont;
            label.FontSize = 12.5;
            label.Foreground = new SolidColorBrush(fg);
            label.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(label, 1);
            g.Children.Add(label);
            option.Status = new TextBlock();
            option.Status.FontFamily = Theme.UiFont;
            option.Status.FontSize = 11;
            option.Status.Foreground = new SolidColorBrush(sub);
            option.Status.VerticalAlignment = VerticalAlignment.Center;
            option.Status.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(option.Status, 2);
            g.Children.Add(option.Status);
            option.Row.Child = g;
            option.Row.Tag = "interactive";
            option.Row.MouseLeftButtonUp += delegate
            {
                if (encoder != GpuAcceleration.Auto && !GpuAcceleration.IsSupported(encoder)) return;
                GpuAcceleration.Preferred = encoder;
                GpuAcceleration.Save();
                RefreshUi();
            };
            options.Add(option);
            parent.Children.Add(option.Row);
        }

        void RefreshUi()
        {
            bool dark = Theme.IsDark;
            Color fg = dark ? Color.FromRgb(0xF4, 0xF4, 0xF8) : Color.FromRgb(0x1C, 0x1C, 0x1E);
            Color sub = dark ? Color.FromRgb(0x9C, 0x9C, 0xA6) : Color.FromRgb(0x73, 0x73, 0x7A);
            Color accent = dark ? Color.FromRgb(0x6F, 0xA8, 0xFF) : Color.FromRgb(0x0A, 0x74, 0xE0);
            Color ok = Color.FromRgb(0x3C, 0xB4, 0x71);
            if (probeStatus != null)
                probeStatus.Text = probeInFlight ? "正在检测…" : "重新检测显卡支持";
            enableMark.Visibility = GpuAcceleration.Enabled ? Visibility.Visible : Visibility.Collapsed;
            if (probingUi)
            {
                currentText.Text = "当前：正在检测显卡支持…";
                foreach (OptionRow option in options)
                {
                    bool selected = (GpuAcceleration.Preferred ?? GpuAcceleration.Auto) == option.Encoder;
                    option.Radio.Text = selected ? "●" : "○";
                    option.Radio.Foreground = new SolidColorBrush(selected ? accent : sub);
                    option.Status.Text = "检测中…";
                    option.Status.Foreground = new SolidColorBrush(sub);
                    option.Row.Opacity = 0.55;
                    option.Row.Cursor = Cursors.Arrow;
                }
                return;
            }
            currentText.Text = "当前：" + GpuAcceleration.CurrentDescription(ffmpeg);
            foreach (OptionRow option in options)
            {
                bool selected = (GpuAcceleration.Preferred ?? GpuAcceleration.Auto) == option.Encoder;
                bool supported = option.Encoder == GpuAcceleration.Auto || GpuAcceleration.IsSupported(option.Encoder);
                option.Radio.Text = selected ? "●" : "○";
                option.Radio.Foreground = new SolidColorBrush(selected ? accent : sub);
                if (option.Encoder == GpuAcceleration.Auto)
                {
                    string effective = GpuAcceleration.ResolveEncoder(ffmpeg);
                    option.Status.Text = effective == null ? "CPU" : GpuAcceleration.Label(effective);
                    option.Status.Foreground = new SolidColorBrush(effective == null ? sub : ok);
                }
                else
                {
                    option.Status.Text = supported ? "可用" : "不可用";
                    option.Status.Foreground = new SolidColorBrush(supported ? ok : sub);
                }
                option.Row.Opacity = supported ? 1.0 : 0.55;
                option.Row.Cursor = supported ? Cursors.Hand : Cursors.Arrow;
            }
            if (GpuAcceleration.Preferred != GpuAcceleration.Auto && !GpuAcceleration.IsSupported(GpuAcceleration.Preferred))
            {
                currentText.Text = "当前：" + GpuAcceleration.CurrentDescription(ffmpeg);
            }
        }

        static Border MakeChoiceRow(bool dark, bool checkRow)
        {
            Border row = new Border();
            row.CornerRadius = new CornerRadius(7);
            row.Background = Brushes.Transparent;
            row.Padding = new Thickness(12, 7, 12, 7);
            row.Cursor = Cursors.Hand;
            row.MouseEnter += delegate { row.Background = new SolidColorBrush(dark ? Color.FromRgb(0x3C, 0x3C, 0x47) : Color.FromRgb(0xE5, 0xE5, 0xEA)); };
            row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
            return row;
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
            b.MouseEnter += delegate { b.Background = new SolidColorBrush(primary ? Color.FromRgb(0x0A, 0x74, 0xE0) : (dark ? Color.FromRgb(0x4A, 0x4A, 0x56) : Color.FromRgb(0xEC, 0xEC, 0xF1))); };
            b.MouseLeave += delegate { b.Background = new SolidColorBrush(primary ? Color.FromRgb(0x0A, 0x84, 0xFF) : (dark ? Color.FromRgb(0x3A, 0x3A, 0x44) : Color.FromRgb(0xFF, 0xFF, 0xFF))); };
            return b;
        }
    }

    /// <summary>
    /// Shared chrome for the small borderless dialogs (About / Preferences):
    /// top-right close button and drag-anywhere except controls.
    /// </summary>
    internal static class DialogChrome
    {
        public static Button MakeCloseButton(Window owner, bool dark)
        {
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
            close.Foreground = new SolidColorBrush(dark ? Color.FromRgb(0xF4, 0xF4, 0xF8) : Color.FromRgb(0x1C, 0x1C, 0x1E));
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
                fade.Completed += delegate { owner.Close(); };
                owner.BeginAnimation(UIElement.OpacityProperty, fade);
            };
            return close;
        }

        public static void EnableDrag(Window window)
        {
            window.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton != MouseButtonState.Pressed) return;
                DependencyObject d = e.OriginalSource as DependencyObject;
                while (d != null && d != window)
                {
                    if (d is Button) return;
                    FrameworkElement fe = d as FrameworkElement;
                    if (fe != null && string.Equals(fe.Tag as string, "interactive", StringComparison.Ordinal)) return;
                    DependencyObject parent = null;
                    try { parent = VisualTreeHelper.GetParent(d); } catch { }
                    if (parent == null)
                    {
                        try { parent = LogicalTreeHelper.GetParent(d); } catch { }
                    }
                    d = parent;
                }
                try { window.DragMove(); } catch { }
            };
        }
    }
}
