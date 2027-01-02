using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.Win32;
using WpfMedia = System.Windows.Media;
using WF = System.Windows.Forms;

namespace QuickLook
{
    internal static class Program
    {
        const string MutexName = "QuickLook_SingleInstance_v1";
        const string ShowTipEventName = "QuickLook_ShowTip_v1";
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValueName = "QuickLook";

        static Mutex mutex;
        static EventWaitHandle showTipEvent;
        static KeyboardController controller;
        static PreviewWindow prewarmWindow;
        static WF.NotifyIcon tray;
        static Icon trayIcon;
        static Popup trayPopup;
        static IntPtr menuMouseHook;
        static Native.LowLevelMouseProc menuMouseProc;

        [STAThread]
        public static void Main(string[] args)
        {
            Log.Write("===== QuickLook start, args=" + string.Join(" ", args) + " =====");
            Log.Write("station: " + Native.DescribeStation());
            Theme.Load();
            GpuAcceleration.Load();

            // --preferences : open the preferences dialog directly (debug / single-shot).
            if (args.Length >= 1 && args[0] == "--preferences")
            {
                Application appPrefs = new Application();
                appPrefs.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                appPrefs.Startup += delegate
                {
                    try
                    {
                        GpuPreferencesDialog dlg = new GpuPreferencesDialog();
                        dlg.ShowDialog();
                    }
                    catch (Exception ex)
                    {
                        Log.Write("preferences failed: " + ex);
                    }
                    finally
                    {
                        appPrefs.Shutdown();
                    }
                };
                appPrefs.Run();
                return;
            }

            // --preview <file> [--rotate <deg>] [--trim] : open the preview window directly (debug / single-shot).
            if (args.Length >= 2 && args[0] == "--preview")
            {
                int deg = 0;
                bool trim = false;
                if (args.Length >= 4 && args[2] == "--rotate")
                {
                    int.TryParse(args[3], out deg);
                }
                for (int i = 2; i < args.Length; i++)
                {
                    if (args[i] == "--trim") trim = true;
                }
                RunPreviewOnly(args[1], deg, trim);
                return;
            }

            // --describe-foreground : dump foreground + focus class names, then exit.
            if (args.Length >= 1 && args[0] == "--about")
            {
                Application app0 = new Application();
                app0.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Theme.Load();
                try
                {
                    AboutDialog d = new AboutDialog();
                    d.ShowDialog();
                }
                catch (Exception ex)
                {
                    Log.Write("about failed: " + ex);
                }
                return;
            }

            if (args.Length >= 1 && args[0] == "--describe-foreground")
            {
                Log.Write(ShellContext.DescribeForeground());
                return;
            }

            // --read-selection [hwnd] : read the selection of a shell window, log it, exit.
            if (args.Length >= 1 && args[0] == "--read-selection")
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (args.Length >= 2)
                {
                    long h;
                    if (long.TryParse(args[1], out h)) fg = new IntPtr(h);
                }
                ShellWindowKind kind = ShellContext.GetShellWindowKind(fg);
                Log.Write("read-selection hwnd=" + fg + " class=" + Native.GetClassNameOf(fg) + " kind=" + kind);
                List<VideoItem> found = ShellContext.GetSelectedVideos(fg, kind);
                Log.Write("read-selection videos=" + found.Count);
                for (int i = 0; i < found.Count; i++) Log.Write("  [" + i + "] " + found[i].Path);
                return;
            }

            // --self-test : install the hook, inject one space tap, dump the log, exit.
            if (args.Length >= 1 && args[0] == "--self-test")
            {
                Application selfApp = new Application();
                selfApp.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                controller = new KeyboardController();
                controller.Start();
                System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
                t.Interval = TimeSpan.FromSeconds(2);
                t.Tick += delegate
                {
                    t.Stop();
                    Log.Write("self-test: injecting space");
                    Native.keybd_event(0x20, 0, 0, UIntPtr.Zero);
                    System.Threading.Thread.Sleep(100);
                    Native.keybd_event(0x20, 0, 2, UIntPtr.Zero);
                    Log.Write("self-test: injected");
                    selfApp.Shutdown();
                };
                t.Start();
                selfApp.Run();
                controller.Stop();
                return;
            }

            bool createdNew;
            mutex = new Mutex(true, MutexName, out createdNew);
            if (!createdNew)
            {
                Log.Write("Another instance is already running; signaling it to show a hint.");
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ShowTipEventName))
                    {
                        ev.Set();
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("signal tip event failed: " + ex.Message);
                }
                return;
            }

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                Log.Write("DispatcherUnhandledException: " + e.Exception);
                e.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Log.Write("AppDomain unhandled: " + e.ExceptionObject);
            };

            controller = new KeyboardController();
            controller.Start();

            BuildTray();
            StartTipWaiter();
            if (!FirstRunDone())
            {
                ShowStartupTip();
                MarkFirstRunDone();
            }
            Log.Write("QuickLook running. Hold Space over a selected video to preview.");

            // Warm up everything the first preview would otherwise pay for: XAML/window construction,
            // glass capture, Shell.Application COM, UIA and shell item properties. The first Space
            // preview then costs the same as the second one.
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate
            {
                int pw0 = Environment.TickCount;
                try
                {
                    Glass.Prewarm();
                    ShellContext.Prewarm();
                    WordXps.Prewarm();

                    // Warm the real preview window (XAML, layout, first render target) once, then
                    // hide it and keep it alive. It is fully transparent, off-screen and never
                    // activated, so it cannot be seen; prewarmMode skips the open animation.
                    System.Collections.Generic.List<VideoItem> warmItems = new System.Collections.Generic.List<VideoItem>();
                    warmItems.Add(new VideoItem(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico")));
                    PreviewWindow warm = new PreviewWindow(warmItems, 0, true);
                    warm.ShowInTaskbar = false;
                    warm.Topmost = false;
                    warm.ShowActivated = false;
                    warm.WindowStartupLocation = WindowStartupLocation.Manual;
                    warm.Left = -30000;
                    warm.Top = -30000;
                    warm.Opacity = 0;
                    warm.Show();
                    prewarmWindow = warm;
                    // Hide the warm window shortly after; leaving an invisible off-screen window shown
                    // broke window activation (About dialog could open behind the active app).
                    DispatcherTimer hidePrewarm = new DispatcherTimer(DispatcherPriority.Background);
                    hidePrewarm.Interval = TimeSpan.FromMilliseconds(600);
                    hidePrewarm.Tick += delegate
                    {
                        hidePrewarm.Stop();
                        try { warm.Hide(); } catch { }
                    };
                    hidePrewarm.Start();
                    Log.Write("prewarmed in " + (Environment.TickCount - pw0) + "ms");
                }
                catch (Exception ex)
                {
                    Log.Write("prewarm failed: " + ex.Message);
                }
            }));

            app.Run();

            try { WordXps.Shutdown(); } catch { }
            controller.Stop();
            DisposeTray();
            Log.Write("QuickLook exited.");
        }

        static void ShowStartupTip()
        {
            try
            {
                Window w = new Window();
                w.WindowStyle = WindowStyle.None;
                w.AllowsTransparency = false;
                w.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1C, 0x1C, 0x1E));
                w.Topmost = true;
                w.ShowInTaskbar = false;
                w.Width = 430;
                w.Height = 100;
                Rect wa = SystemParameters.WorkArea;
                w.Left = wa.Right - w.Width - 18;
                w.Top = wa.Bottom - w.Height - 18;

                Border b = new Border();
                b.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1C, 0x1C, 0x1E));
                b.CornerRadius = new CornerRadius(10);
                b.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3A, 0x3A, 0x40));
                b.BorderThickness = new Thickness(1);
                TextBlock t = new TextBlock();
                t.Text = "快览已启动\n选中视频后按住空格预览；托盘图标在任务栏右侧「^」隐藏区";
                t.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE8, 0xE8, 0xEC));
                t.FontFamily = Theme.UiFont;
                t.FontSize = 12.5;
                t.Margin = new Thickness(16, 12, 16, 12);
                t.TextWrapping = TextWrapping.Wrap;
                t.LineHeight = 22;
                b.Child = t;
                w.Content = b;
                w.MouseLeftButtonDown += delegate { try { w.Close(); } catch { } };
                w.Loaded += delegate
                {
                    Log.Write("startup tip loaded, visible=" + w.IsVisible + " at " + w.Left + "," + w.Top + " size=" + w.ActualWidth + "x" + w.ActualHeight);
                };
                w.Show();
                Log.Write("startup tip shown");

                DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
                timer.Interval = TimeSpan.FromSeconds(3.5);
                timer.Tick += delegate
                {
                    timer.Stop();
                    try { w.Close(); } catch { }
                };
                timer.Start();
            }
            catch (Exception ex)
            {
                Log.Write("startup tip failed: " + ex);
            }
        }

        static void StartTipWaiter()
        {
            try
            {
                showTipEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowTipEventName);
            }
            catch (Exception ex)
            {
                Log.Write("tip event create failed: " + ex.Message);
                return;
            }
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                while (true)
                {
                    try
                    {
                        showTipEvent.WaitOne();
                    }
                    catch
                    {
                        return;
                    }
                    try
                    {
                        Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                        {                            if (tray != null)
                            {
                                tray.ShowBalloonTip(4000, "快览正在运行",
                                    "在资源管理器或桌面选中视频，按住空格预览。图标在任务栏右侧的「^」隐藏区里。",
                                    WF.ToolTipIcon.Info);
                            }
                        }));
                    }
                    catch
                    {
                    }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        static void RunPreviewOnly(string file, int rotateDegrees, bool trimMode)
        {
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            List<VideoItem> list = new List<VideoItem>();
            list.Add(new VideoItem(file));
            PreviewWindow w = new PreviewWindow(list, 0);
            w.Closed += delegate { app.Shutdown(); };
            w.Show();
            w.Activate();
            if (rotateDegrees != 0)
            {
                w.SetRotation(rotateDegrees);
            }
            if (trimMode)
            {
                System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
                t.Interval = TimeSpan.FromSeconds(3);
                t.Tick += delegate { t.Stop(); w.BeginTrim(); };
                t.Start();
            }
            app.Run();
        }

        static void BuildTray()
        {
            trayIcon = LoadTrayIcon();

            tray = new WF.NotifyIcon();
            tray.Icon = trayIcon;
            tray.Text = "快览";
            tray.MouseUp += delegate(object s, WF.MouseEventArgs e)
            {
                if (e.Button == WF.MouseButtons.Right) ShowTrayMenu();
            };
            tray.DoubleClick += delegate
            {
                tray.ShowBalloonTip(4000, "快览",
                    "在资源管理器或桌面选中视频/图片，按住空格即可预览；点按空格则保持预览（再按空格/Esc 关闭）。",
                    WF.ToolTipIcon.Info);
            };
            tray.Visible = true;
            Log.Write("tray icon created, visible=" + tray.Visible);
        }

        static Style trayMenuStyle;
        static Style trayItemStyle;

        static void InitTrayMenuStyles()
        {
            if (trayMenuStyle != null) return;
            const string menuXaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ContextMenu'>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ContextMenu'>
        <Border Background='#2B2B31' CornerRadius='10' BorderBrush='#3E3E48' BorderThickness='1' Padding='5'>
          <StackPanel IsItemsHost='True'/>
        </Border>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
  <Setter Property='HasDropShadow' Value='True'/>
</Style>";
            const string itemXaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='MenuItem'>
  <Setter Property='Foreground' Value='#ECECF1'/>
  <Setter Property='FontFamily' Value='__FONT__'/>
  <Setter Property='FontSize' Value='12.5'/>
  <Setter Property='Padding' Value='12,7'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='MenuItem'>
        <Border x:Name='bd' Background='Transparent' CornerRadius='7' Padding='{TemplateBinding Padding}'>
          <Grid>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width='*'/>
              <ColumnDefinition Width='Auto'/>
            </Grid.ColumnDefinitions>
            <ContentPresenter Grid.Column='0' ContentSource='Header' RecognizesAccessKey='False' VerticalAlignment='Center'/>
            <TextBlock x:Name='check' Grid.Column='1' Text='✓' Foreground='#6FA8FF' Margin='14,0,0,0' Visibility='Collapsed' VerticalAlignment='Center'/>
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'>
            <Setter TargetName='bd' Property='Background' Value='#3C3C47'/>
          </Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='check' Property='Visibility' Value='Visible'/>
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'>
            <Setter Property='Foreground' Value='#7C7C86'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
            trayMenuStyle = (Style)System.Windows.Markup.XamlReader.Parse(menuXaml);
            trayItemStyle = (Style)System.Windows.Markup.XamlReader.Parse(Theme.ApplyFont(itemXaml));
        }

        static void ShowTrayMenu()
        {
            try
            {                // A plain Popup with StaysOpen=false reliably closes when clicking anywhere outside,
                // unlike ContextMenu without a placement target.
                Popup popup = new Popup();
                popup.StaysOpen = true;
                popup.AllowsTransparency = true;
                popup.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                popup.PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade;

                bool dark = Theme.IsDark;
                Border border = new Border();
                border.Background = new WpfMedia.SolidColorBrush(dark
                    ? WpfMedia.Color.FromRgb(0x2B, 0x2B, 0x31)
                    : WpfMedia.Color.FromRgb(0xF5, 0xF5, 0xF7));
                border.CornerRadius = new CornerRadius(10);
                border.BorderBrush = new WpfMedia.SolidColorBrush(dark
                    ? WpfMedia.Color.FromRgb(0x3E, 0x3E, 0x48)
                    : WpfMedia.Color.FromRgb(0xD0, 0xD0, 0xD5));
                border.BorderThickness = new Thickness(1);
                border.Padding = new Thickness(5);

                StackPanel panel = new StackPanel();
                panel.MinWidth = 180;



                Border themeRow = MakeMenuRow("深色模式", false, Theme.IsDark, dark);
                themeRow.MouseLeftButtonUp += delegate
                {
                    Theme.IsDark = !Theme.IsDark;
                    Theme.Save();
                    popup.IsOpen = false;
                };
                panel.Children.Add(themeRow);

                Border startupRow = MakeMenuRow("开机自动启动", false, StartupEnabled(), dark);
                startupRow.MouseLeftButtonUp += delegate
                {
                    SetStartup(!StartupEnabled());
                    popup.IsOpen = false;
                };
                panel.Children.Add(startupRow);

                Border preferencesRow = MakeMenuRow("首选项…", false, false, dark);
                preferencesRow.MouseLeftButtonUp += delegate
                {
                    popup.IsOpen = false;
                    try { if (prewarmWindow != null) prewarmWindow.Hide(); } catch { }
                    try
                    {
                        GpuPreferencesDialog dlg = new GpuPreferencesDialog();
                        dlg.ShowDialog();
                    }
                    catch (Exception ex)
                    {
                        Log.Write("preferences failed: " + ex.Message);
                    }
                };
                panel.Children.Add(preferencesRow);



                Border aboutRow = MakeMenuRow("关于", false, false, dark);
                aboutRow.MouseLeftButtonUp += delegate
                {
                    popup.IsOpen = false;
                    try { if (prewarmWindow != null) prewarmWindow.Hide(); } catch { }
                    AboutDialog dlg = new AboutDialog();
                    dlg.ShowDialog();
                };
                panel.Children.Add(aboutRow);

                Border exitRow = MakeMenuRow("退出", false, false, dark);
                exitRow.MouseLeftButtonUp += delegate
                {
                    popup.IsOpen = false;
                    try { WordXps.Shutdown(); } catch { }
                    System.Windows.Application.Current.Shutdown();
                };
                panel.Children.Add(exitRow);

                border.Child = panel;
                popup.Child = border;
                trayPopup = popup;
                popup.Closed += delegate
                {
                    trayPopup = null;
                    UninstallMenuDismissHook();
                };
                popup.IsOpen = true;
                InstallMenuDismissHook();
            }
            catch (Exception ex)
            {
                Log.Write("tray menu failed: " + ex);
            }
        }

        static void InstallMenuDismissHook()
        {
            if (menuMouseHook != IntPtr.Zero) return;
            menuMouseProc = MenuMouseProc;
            menuMouseHook = Native.SetWindowsHookExMouse(Native.WH_MOUSE_LL, menuMouseProc, Native.GetModuleHandle(null), 0);
            if (menuMouseHook == IntPtr.Zero)
            {
                Log.Write("menu mouse hook failed: " + Marshal.GetLastWin32Error());
            }
        }

        static void UninstallMenuDismissHook()
        {
            if (menuMouseHook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(menuMouseHook);
                menuMouseHook = IntPtr.Zero;
            }
        }

        static IntPtr MenuMouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_RBUTTONDOWN || msg == Native.WM_MBUTTONDOWN)
                    {
                        Popup popup = trayPopup;
                        if (popup != null && popup.IsOpen)
                        {
                            Native.MSLLHOOKSTRUCT data = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                            bool inside = false;
                            try
                            {
                                Border child = popup.Child as Border;
                                if (child != null && child.IsVisible)
                                {
                                    // PointToScreen returns physical pixels; convert both corners the
                                    // same way (ActualWidth is in DIPs, so it cannot be added directly).
                                    var tl = child.PointToScreen(new System.Windows.Point(0, 0));
                                    var br = child.PointToScreen(new System.Windows.Point(child.ActualWidth, child.ActualHeight));
                                    inside = data.pt.X >= tl.X && data.pt.X <= br.X
                                        && data.pt.Y >= tl.Y && data.pt.Y <= br.Y;
                                }
                            }
                            catch
                            {
                            }

                            if (!inside)
                            {
                                popup.IsOpen = false;
                                UninstallMenuDismissHook();
                                return (IntPtr)1; // swallow the click that dismissed the menu
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("menu hook: " + ex.Message);
            }
            return Native.CallNextHookEx(menuMouseHook, nCode, wParam, lParam);
        }

        static Border MakeMenuRow(string text, bool disabled, bool isChecked, bool dark)
        {
            Border row = new Border();
            row.CornerRadius = new CornerRadius(7);
            row.Background = WpfMedia.Brushes.Transparent;
            row.Padding = new Thickness(12, 7, 12, 7);
            row.Cursor = disabled ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand;

            Grid g = new Grid();
            TextBlock label = new TextBlock();
            label.Text = text;
            label.FontFamily = Theme.UiFont;
            label.FontSize = 12.5;
            label.Foreground = new WpfMedia.SolidColorBrush(disabled
                ? (dark ? WpfMedia.Color.FromRgb(0x7C, 0x7C, 0x86) : WpfMedia.Color.FromRgb(0x9A, 0x9A, 0xA0))
                : (dark ? WpfMedia.Color.FromRgb(0xEC, 0xEC, 0xF1) : WpfMedia.Color.FromRgb(0x1C, 0x1C, 0x1E)));
            g.Children.Add(label);

            if (isChecked)
            {
                TextBlock check = new TextBlock();
                check.Text = "✓";
                check.FontFamily = Theme.UiFont;
                check.FontSize = 12;
                check.Foreground = new WpfMedia.SolidColorBrush(dark ? WpfMedia.Color.FromRgb(0x6F, 0xA8, 0xFF) : WpfMedia.Color.FromRgb(0x0A, 0x74, 0xE0));
                check.HorizontalAlignment = HorizontalAlignment.Right;
                check.Margin = new Thickness(18, 0, 0, 0);
                g.Children.Add(check);
            }

            row.Child = g;

            if (!disabled)
            {
                row.MouseEnter += delegate { row.Background = new WpfMedia.SolidColorBrush(dark ? WpfMedia.Color.FromRgb(0x3C, 0x3C, 0x47) : WpfMedia.Color.FromRgb(0xE5, 0xE5, 0xEA)); };
                row.MouseLeave += delegate { row.Background = WpfMedia.Brushes.Transparent; };
            }
            return row;
        }

        static Icon LoadTrayIcon()
        {
            try
            {
                Icon extracted = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                if (extracted != null) return extracted;
            }
            catch (Exception ex)
            {
                Log.Write("ExtractAssociatedIcon failed: " + ex.Message);
            }
            return CreateTrayIcon();
        }

        static void DisposeTray()
        {
            try
            {
                if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
                if (trayIcon != null) { trayIcon.Dispose(); trayIcon = null; }
            }
            catch { }
        }

        static Icon CreateTrayIcon()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, 28, 28, 30)))
                {
                    g.FillEllipse(bg, 1, 1, 29, 29);
                }
                using (SolidBrush fg = new SolidBrush(Color.FromArgb(255, 245, 245, 250)))
                {
                    System.Drawing.Point[] pts = new System.Drawing.Point[]
                    {
                        new System.Drawing.Point(13, 9), new System.Drawing.Point(13, 23), new System.Drawing.Point(24, 16)
                    };
                    g.FillPolygon(fg, pts);
                }
            }
            IntPtr hIcon = bmp.GetHicon();
            return Icon.FromHandle(hIcon);
        }

        static string ExePath
        {
            get { return Assembly.GetExecutingAssembly().Location; }
        }

        static bool StartupEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath))
                {
                    return k != null && k.GetValue(RunValueName) != null;
                }
            }
            catch { return false; }
        }

        static void SetStartup(bool enabled)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (enabled)
                    {
                        k.SetValue(RunValueName, "\"" + ExePath + "\"");
                    }
                    else
                    {
                        k.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch (Exception ex) { Log.Write("SetStartup failed: " + ex); }
        }

        static string FirstRunFile
        {
            get
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "firstrun.flag");
            }
        }

        static bool FirstRunDone()
        {
            return File.Exists(FirstRunFile);
        }

        static void MarkFirstRunDone()
        {
            try { File.WriteAllText(FirstRunFile, DateTime.Now.ToString("s")); }
            catch { }
        }
    }
}
