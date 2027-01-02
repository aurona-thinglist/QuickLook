using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Xps.Packaging;
using Microsoft.Win32;

namespace QuickLook
{
    internal static class WordXps
    {
        static readonly object Gate = new object();
        static Process worker;
        static StreamWriter workerIn;
        static StreamReader workerOut;
        static bool workerReady;

        static readonly string ScriptText =
            "$ErrorActionPreference='Stop'\r\n" +
            "$word=$null; $doc=$null\r\n" +
            "try {\r\n" +
            "  $word=New-Object -ComObject Word.Application\r\n" +
            "  $word.Visible=$false\r\n" +
            "  $word.DisplayAlerts=0\r\n" +
            "  $doc=$word.Documents.Open($env:QL_XPS_IN,$false,$true)\r\n" +
            "  $doc.ExportAsFixedFormat($env:QL_XPS_OUT,18,$false)\r\n" +
            "  $doc.Close($false); $doc=$null\r\n" +
            "  $word.Quit(); $word=$null\r\n" +
            "  exit 0\r\n" +
            "} catch {\r\n" +
            "  try { if($doc -ne $null){ $doc.Close($false) } } catch {}\r\n" +
            "  try { if($word -ne $null){ $word.Quit() } } catch {}\r\n" +
            "  exit 1\r\n" +
            "}\r\n";

        static readonly string WorkerScript =
            "$ErrorActionPreference='Stop'\r\n" +
            "$word=$null\r\n" +
            "try {\r\n" +
            "  $word=New-Object -ComObject Word.Application\r\n" +
            "  $word.Visible=$false\r\n" +
            "  $word.DisplayAlerts=0\r\n" +
            "  [Console]::Out.WriteLine('READY'); [Console]::Out.Flush()\r\n" +
            "} catch { [Console]::Out.WriteLine('FATAL'); [Console]::Out.Flush(); exit 1 }\r\n" +
            "while($true) {\r\n" +
            "  $line=[Console]::In.ReadLine()\r\n" +
            "  if($line -eq $null -or $line -eq 'QUIT'){ break }\r\n" +
            "  $doc=$null\r\n" +
            "  try {\r\n" +
            "    $parts=$line.Split('|')\r\n" +
            "    $in=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($parts[0]))\r\n" +
            "    $out=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($parts[1]))\r\n" +
            "    $doc=$word.Documents.Open($in,$false,$true)\r\n" +
            "    $doc.ExportAsFixedFormat($out,18,$false)\r\n" +
            "    [Console]::Out.WriteLine('OK')\r\n" +
            "  } catch {\r\n" +
            "    [Console]::Out.WriteLine('ERR ' + $_.Exception.Message.Replace(\"`r\",' ').Replace(\"`n\",' '))\r\n" +
            "  } finally {\r\n" +
            "    if($doc -ne $null){ try { $doc.Close($false) } catch {} }\r\n" +
            "  }\r\n" +
            "  [Console]::Out.Flush()\r\n" +
            "}\r\n" +
            "if($word -ne $null){ try { $word.Quit() } catch {} }\r\n";

        public static bool IsAvailable()
        {
            try
            {
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey("Word.Application\\CLSID"))
                {
                    return k != null;
                }
            }
            catch { return false; }
        }

        public static string CacheDir()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickLook", "xpscache");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        public static string GetCachePath(string source)
        {
            try
            {
                FileInfo fi = new FileInfo(source);
                string key = source.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
                using (SHA1 sha = SHA1.Create())
                {
                    byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                    return Path.Combine(CacheDir(), "word_" + BitConverter.ToString(h).Replace("-", "").Substring(0, 20) + ".xps");
                }
            }
            catch { return null; }
        }

        static string FailMarker(string cachePath)
        {
            return cachePath + ".fail";
        }

        static bool FailureFresh(string source, string cachePath)
        {
            try
            {
                string fail = FailMarker(cachePath);
                return File.Exists(fail)
                    && File.GetLastWriteTimeUtc(fail) >= File.GetLastWriteTimeUtc(source)
                    && (DateTime.UtcNow - File.GetLastWriteTimeUtc(fail)).TotalMinutes < 10;
            }
            catch { return false; }
        }

        public static bool TryGetCached(string source, out string xpsPath)
        {
            xpsPath = GetCachePath(source);
            try
            {
                if (!string.IsNullOrEmpty(xpsPath) && File.Exists(xpsPath) && new FileInfo(xpsPath).Length > 0) return true;
                if (!string.IsNullOrEmpty(xpsPath) && FailureFresh(source, xpsPath))
                {
                    xpsPath = null;
                    return true;
                }
            }
            catch { }
            xpsPath = null;
            return false;
        }

        public static bool IsFailureCached(string source)
        {
            string p = GetCachePath(source);
            return !string.IsNullOrEmpty(p) && FailureFresh(source, p);
        }

        static string ReadLineWithTimeout(StreamReader r, int timeoutMs)
        {
            if (r == null) return null;
            Task<string> task = Task.Factory.StartNew<string>(delegate
            {
                try { return r.ReadLine(); }
                catch { return null; }
            });
            if (!task.Wait(timeoutMs)) return null;
            return task.Result;
        }

        static bool EnsureWorker()
        {
            try
            {
                if (worker != null && workerReady && !worker.HasExited) return true;
                KillWorker();
                string dir = CacheDir();
                Directory.CreateDirectory(dir);
                string script = Path.Combine(dir, "worker.ps1");
                if (!File.Exists(script)) File.WriteAllText(script, WorkerScript, Encoding.ASCII);
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardInput = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                Process p = Process.Start(psi);
                string ready = ReadLineWithTimeout(p.StandardOutput, 30000);
                if (ready != "READY")
                {
                    Log.Write("word worker: startup failed (" + (ready == null ? "timeout" : ready) + ")");
                    try { if (!p.HasExited) p.Kill(); } catch { }
                    return false;
                }
                worker = p;
                workerIn = p.StandardInput;
                workerOut = p.StandardOutput;
                workerReady = true;
                Log.Write("word worker: ready");
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("word worker: " + ex.Message);
                KillWorker();
                return false;
            }
        }

        static void KillWorker()
        {
            Process p = worker;
            worker = null;
            workerIn = null;
            workerOut = null;
            workerReady = false;
            try
            {
                if (p != null && !p.HasExited)
                {
                    try { p.StandardInput.WriteLine("QUIT"); p.StandardInput.Flush(); } catch { }
                    if (!p.WaitForExit(1500)) p.Kill();
                }
            }
            catch { }
        }

        static bool ConvertViaWorker(string source, string tmp)
        {
            if (!EnsureWorker()) return false;
            try
            {
                string req = Convert.ToBase64String(Encoding.UTF8.GetBytes(source)) + "|" +
                             Convert.ToBase64String(Encoding.UTF8.GetBytes(tmp));
                workerIn.WriteLine(req);
                workerIn.Flush();
                string resp = ReadLineWithTimeout(workerOut, 180000);
                if (resp == "OK" && File.Exists(tmp) && new FileInfo(tmp).Length > 0) return true;
                Log.Write("word worker: converter returned " + (resp == null ? "timeout" : resp));
                KillWorker();
                return false;
            }
            catch (Exception ex)
            {
                Log.Write("word worker: " + ex.Message);
                KillWorker();
                return false;
            }
        }

        static bool ConvertDirect(string source, string tmp)
        {
            try
            {
                string dir = Path.GetDirectoryName(tmp);
                string script = Path.Combine(dir, "convert.ps1");
                if (!File.Exists(script)) File.WriteAllText(script, ScriptText, Encoding.ASCII);
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.EnvironmentVariables["QL_XPS_IN"] = source;
                psi.EnvironmentVariables["QL_XPS_OUT"] = tmp;
                Process p = Process.Start(psi);
                bool exited = p.WaitForExit(180000);
                if (!exited)
                {
                    try { p.Kill(); } catch { }
                    Log.Write("word xps: timeout converting " + source);
                    return false;
                }
                if (p.ExitCode == 0 && File.Exists(tmp) && new FileInfo(tmp).Length > 0) return true;
                Log.Write("word xps: conversion failed for " + Path.GetFileName(source) + " exit=" + p.ExitCode);
                return false;
            }
            catch (Exception ex)
            {
                Log.Write("word xps: " + ex.Message);
                return false;
            }
        }

        public static void Prewarm()
        {
            try
            {
                if (!IsAvailable()) return;
                string dir = CacheDir();
                bool any = false;
                try
                {
                    foreach (string f in Directory.GetFiles(dir, "word_*.xps")) { any = true; break; }
                }
                catch { }
                if (!any) return;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { lock (Gate) { if (!workerReady) EnsureWorker(); } }
                    catch { }
                });
            }
            catch { }
        }

        public static void Shutdown()
        {
            try { lock (Gate) { KillWorker(); } } catch { }
        }

        public static string GetOrConvert(string source)
        {
            string cached;
            if (TryGetCachedInternal(source, out cached)) return cached;
            lock (Gate)
            {
                if (TryGetCachedInternal(source, out cached)) return cached;
                string cachePath = GetCachePath(source);
                if (string.IsNullOrEmpty(cachePath)) return null;
                Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
                string tmp = cachePath + ".tmp";
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                int t0 = Environment.TickCount;
                bool ok = ConvertViaWorker(source, tmp);
                if (!ok && File.Exists(tmp)) { try { File.Delete(tmp); } catch { } }
                if (!ok) ok = ConvertDirect(source, tmp);
                if (ok && File.Exists(tmp) && new FileInfo(tmp).Length > 0)
                {
                    try { if (File.Exists(cachePath)) File.Delete(cachePath); } catch { }
                    File.Move(tmp, cachePath);
                    try { File.Delete(FailMarker(cachePath)); } catch { }
                    Log.Write("word xps: converted " + Path.GetFileName(source) + " in " + (Environment.TickCount - t0) + "ms");
                    return cachePath;
                }
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                try { File.WriteAllText(FailMarker(cachePath), "failed"); } catch { }
                return null;
            }
        }

        static bool TryGetCachedInternal(string source, out string xpsPath)
        {
            xpsPath = null;
            string p = GetCachePath(source);
            try
            {
                if (!string.IsNullOrEmpty(p) && File.Exists(p) && new FileInfo(p).Length > 0)
                {
                    xpsPath = p;
                    return true;
                }
                if (!string.IsNullOrEmpty(p) && FailureFresh(source, p)) return true;
            }
            catch { }
            return false;
        }
    }
    /// <summary>
    /// Shows a Word-exported XPS with WPF's DocumentViewer: fixed Word layout (pages, fonts,
    /// floating images) and Select + Ctrl+C for text.
    /// </summary>
    public sealed class OfficeXpsViewer : Grid
    {
        readonly DocumentViewer viewer;
        readonly XpsDocument xpsDoc;
        OfficePageViewer imageViewer;
        XpsTextLayer textLayer;
        Button modeButton;
        bool imageMode;
        double pageW, pageH;
        bool chromeDone;
        ScrollViewer innerScroll;
        AutoHideScrollBars overlayBars;
        System.Windows.Threading.DispatcherTimer zoomTimer;
        double zoomTargetH, zoomTargetV;
        int zoomTicks;
        static readonly FieldInfo DocumentViewerZoomLevelsField = typeof(DocumentViewer).GetField("_zoomLevelCollection", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo DocumentViewerZoomIndexValidField = typeof(DocumentViewer).GetField("_zoomLevelIndexValid", BindingFlags.Instance | BindingFlags.NonPublic);

        public double PageWidthValue { get { return pageW; } }
        public double PageHeightValue { get { return pageH; } }
        public int PageCount { get { return imageMode && imageViewer != null ? imageViewer.PageCount : viewer.PageCount; } }

        public OfficeXpsViewer(string path)
        {
            Background = Brushes.White;
            viewer = new DocumentViewer();
            xpsDoc = new XpsDocument(path, FileAccess.Read);
            FixedDocumentSequence seq = xpsDoc.GetFixedDocumentSequence();
            viewer.Document = seq;
            viewer.ShowPageBorders = false;
            viewer.VerticalPageSpacing = 26;
            viewer.HorizontalPageSpacing = 26;
            viewer.Background = new SolidColorBrush(Color.FromRgb(0xEA, 0xEA, 0xF0));
            viewer.MaxPagesAcross = 1;
            Children.Add(viewer);

            zoomTimer = new System.Windows.Threading.DispatcherTimer();
            zoomTimer.Interval = TimeSpan.FromMilliseconds(16);
            zoomTimer.Tick += delegate
            {
                try
                {
                    if (innerScroll == null) return;
                    bool atTarget = Math.Abs(innerScroll.HorizontalOffset - zoomTargetH) <= 0.5
                        && Math.Abs(innerScroll.VerticalOffset - zoomTargetV) <= 0.5;
                    if (!atTarget)
                    {
                        innerScroll.ScrollToHorizontalOffset(zoomTargetH);
                        innerScroll.ScrollToVerticalOffset(zoomTargetV);
                    }
                    if (overlayBars != null) overlayBars.UpdateBars();
                    if (atTarget)
                    {
                        zoomTimer.Stop();
                        return;
                    }
                }
                catch { }
                zoomTicks--;
                if (zoomTicks <= 0) zoomTimer.Stop();
            };
            try
            {
                DocumentPage page = seq.DocumentPaginator.GetPage(0);
                pageW = page.Size.Width;
                pageH = page.Size.Height;
                page.Dispose();
            }
            catch { }
            if (pageW <= 0 || pageH <= 0) { pageW = 794; pageH = 1123; }
            try
            {
                textLayer = new XpsTextLayer(path, pageW, pageH);
                if (textLayer.HasPages)
                    imageViewer = new OfficePageViewer(seq.DocumentPaginator, pageW, pageH, delegate(int pageIndex) { return textLayer.CreateOverlay(pageIndex); });
                else
                {
                    textLayer = null;
                    imageViewer = new OfficePageViewer(seq.DocumentPaginator, pageW, pageH);
                }
                imageViewer.HorizontalAlignment = HorizontalAlignment.Stretch;
                imageViewer.VerticalAlignment = VerticalAlignment.Stretch;
                Panel.SetZIndex(imageViewer, 1);
                Children.Add(imageViewer);
                imageMode = true;
                viewer.Visibility = Visibility.Collapsed;
            }
            catch { imageViewer = null; imageMode = false; }
            modeButton = new Button();
            modeButton.Content = "选择文字";
            modeButton.ToolTip = "切换到可拖选文字的视图（Ctrl+C 可复制）";
            modeButton.HorizontalAlignment = HorizontalAlignment.Right;
            modeButton.VerticalAlignment = VerticalAlignment.Top;
            modeButton.Margin = new Thickness(0, 10, 10, 0);
            modeButton.Padding = new Thickness(10, 4, 10, 4);
            modeButton.Background = new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
            modeButton.Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x5C));
            modeButton.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD7));
            modeButton.BorderThickness = new Thickness(1);
            modeButton.FontFamily = Theme.UiFont;
            modeButton.FontSize = 12;
            modeButton.Focusable = false;
            modeButton.Visibility = textLayer != null ? Visibility.Collapsed : Visibility.Visible;
            modeButton.Click += delegate { ToggleViewMode(); };
            Panel.SetZIndex(modeButton, 100);
            Children.Add(modeButton);
            Log.Write("xps viewer: " + PageCount + " pages, page=" + pageW.ToString("F0") + "x" + pageH.ToString("F0"));
            viewer.Loaded += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    HideChrome();
                    FitWidth();
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            };
            viewer.SizeChanged += delegate { if (IsLoaded) FitWidth(); };
            viewer.LayoutUpdated += delegate
            {
                if (!chromeDone) HideChrome();
                else { try { RemoveViewerShadows(viewer, false); } catch { } }
            };
            PreviewMouseWheel += OnPreviewWheel;
            PreviewKeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e)
            {
                if (imageMode && textLayer != null && e.Key == System.Windows.Input.Key.C &&
                    (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
                {
                    if (textLayer.CopySelection()) e.Handled = true;
                }
            };
        }

        static void CollapseToolBars(DependencyObject root)
        {
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is ToolBar)
                {
                    // Hide the toolbar's ContentControl as well; hiding only the ToolBar
                    // leaves its layout slot (33px top / 25px bottom) as dead white space.
                    DependencyObject p = VisualTreeHelper.GetParent(child);
                    while (p != null && !(p is DocumentViewer))
                    {
                        ContentControl cc = p as ContentControl;
                        if (cc != null) { cc.Visibility = Visibility.Collapsed; break; }
                        p = VisualTreeHelper.GetParent(p);
                    }
                    ((ToolBar)child).Visibility = Visibility.Collapsed;
                    continue;
                }
                CollapseToolBars(child);
            }
        }

        static ScrollViewer FindScrollViewer(DependencyObject root)
        {
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                ScrollViewer sv = child as ScrollViewer;
                if (sv != null) return sv;
                sv = FindScrollViewer(child);
                if (sv != null) return sv;
            }
            return null;
        }

        static void RemoveViewerShadows(DependencyObject root, bool inPage)
        {
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                bool nextInPage = inPage || child.GetType().Name == "DocumentPageView";
                // WPF's DocumentViewer template draws the top scroll shadow, the page drop
                // shadows and the scrollbar pieces with Rectangles outside the page view.
                // Hide those; keep every Rectangle inside the actual document page.
                if (!nextInPage && child is System.Windows.Shapes.Rectangle)
                {
                    ((System.Windows.Shapes.Rectangle)child).Visibility = Visibility.Collapsed;
                    continue;
                }
                if (child.GetType().Name == "DocumentGridPage")
                {
                    // The template reserves a 5px left and 13px top border/shadow margin
                    // around each page. Shift the page itself to align it to the viewport;
                    // the native page spacing then shows as a fixed gray gap and the outer
                    // background never appears at the top-left.
                    UIElement pageEl = child as UIElement;
                    if (pageEl != null)
                    {
                        TranslateTransform tt = pageEl.RenderTransform as TranslateTransform;
                        if (tt == null || Math.Abs(tt.X + 5) > 0.01 || Math.Abs(tt.Y + 13) > 0.01)
                            pageEl.RenderTransform = new TranslateTransform(-5, -13);
                    }
                }
                RemoveViewerShadows(child, nextInPage);
            }
        }

        void HideChrome()
        {
            if (chromeDone) return;
            try { CollapseToolBars(viewer); } catch { }
            if (innerScroll == null) innerScroll = FindScrollViewer(viewer);
            if (innerScroll == null) return;
            chromeDone = true;
            try
            {
                innerScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
                innerScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            }
            catch { }
            try
            {
                if (overlayBars == null)
                {
                    overlayBars = new AutoHideScrollBars(innerScroll);
                    overlayBars.HorizontalAlignment = HorizontalAlignment.Stretch;
                    overlayBars.VerticalAlignment = VerticalAlignment.Stretch;
                    Panel.SetZIndex(overlayBars, 10);
                    Children.Add(overlayBars);
                }
                overlayBars.UpdateBars();
                overlayBars.Visibility = imageMode ? Visibility.Collapsed : Visibility.Visible;
            }
            catch { }
            try { RemoveViewerShadows(viewer, false); } catch { }
        }

        void FitWidth()
        {
            try
            {
                if (pageW <= 0) return;
                double avail = viewer.ViewportWidth > 4 ? viewer.ViewportWidth : viewer.ActualWidth;
                if (avail <= 4) return;
                double target = 100.0 * avail / pageW;
                if (target < 20) target = 20;
                if (target > 400) target = 400;
                if (Math.Abs(viewer.Zoom - target) > 0.2) viewer.Zoom = target;
                viewer.VerticalPageSpacing = 26.0 * viewer.Zoom / 100.0;
            }
            catch { }
        }

        void OnPreviewWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (imageMode) return;
            if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == 0) return;
            double oldZoom = viewer.Zoom;
            bool zoomIn = e.Delta > 0;
            double z = oldZoom * (zoomIn ? 1.1 : 1.0 / 1.1);
            if (z < 20) z = 20;
            if (z > 400) z = 400;
            if (Math.Abs(z - oldZoom) < 0.01) { e.Handled = true; return; }
            if (innerScroll == null)
            {
                if (zoomIn) viewer.IncreaseZoom(); else viewer.DecreaseZoom();
                e.Handled = true;
                return;
            }
            double cx = (innerScroll.HorizontalOffset + innerScroll.ViewportWidth / 2.0) * 100.0 / oldZoom;
            double cy = (innerScroll.VerticalOffset + innerScroll.ViewportHeight / 2.0) * 100.0 / oldZoom;
            zoomTargetH = cx * z / 100.0 - innerScroll.ViewportWidth / 2.0;
            zoomTargetV = cy * z / 100.0 - innerScroll.ViewportHeight / 2.0;
            if (zoomTargetH < 0) zoomTargetH = 0;
            if (zoomTargetV < 0) zoomTargetV = 0;
            try
            {
                // Built-in commands preserve page views/offset state better than assigning
                // Zoom directly. Give the viewer a private level table around the current
                // zoom so one wheel step is exactly 1.1x.
                if (DocumentViewerZoomLevelsField != null)
                {
                    double[] levels = new double[31];
                    for (int i = 0; i < levels.Length; i++) levels[i] = oldZoom * Math.Pow(1.1, 15 - i);
                    DocumentViewerZoomLevelsField.SetValue(null, levels);
                }
                if (DocumentViewerZoomIndexValidField != null) DocumentViewerZoomIndexValidField.SetValue(viewer, false);
                innerScroll.ScrollToHorizontalOffset(zoomTargetH);
                innerScroll.ScrollToVerticalOffset(zoomTargetV);
                viewer.UpdateLayout();
                if (zoomIn) viewer.IncreaseZoom(); else viewer.DecreaseZoom();
            }
            catch { }
            zoomTicks = 8;
            zoomTimer.Stop();
            zoomTimer.Start();
            e.Handled = true;
        }
        void ToggleViewMode()
        {
            if (imageViewer == null) return;
            if (imageMode)
            {
                int page = 0;
                try { page = imageViewer.CurrentPageIndex; } catch { }
                imageMode = false;
                imageViewer.Visibility = Visibility.Collapsed;
                viewer.Visibility = Visibility.Visible;
                if (overlayBars != null) overlayBars.Visibility = Visibility.Visible;
                modeButton.Content = "流畅缩放";
                modeButton.ToolTip = "切换到整页图像的流畅缩放";
                chromeDone = false;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    try
                    {
                        viewer.UpdateLayout();
                        HideChrome();
                        FitWidth();
                        viewer.UpdateLayout();
                        if (innerScroll != null)
                        {
                            double ph = pageH * viewer.Zoom / 100.0 + viewer.VerticalPageSpacing;
                            if (ph > 0) innerScroll.ScrollToVerticalOffset(page * ph);
                        }
                    }
                    catch { }
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            else
            {
                int page = 0;
                try
                {
                    double ph = pageH * viewer.Zoom / 100.0 + viewer.VerticalPageSpacing;
                    if (ph > 0 && innerScroll != null) page = (int)(innerScroll.VerticalOffset / ph);
                }
                catch { }
                imageMode = true;
                viewer.Visibility = Visibility.Collapsed;
                if (overlayBars != null) overlayBars.Visibility = Visibility.Collapsed;
                imageViewer.Visibility = Visibility.Visible;
                modeButton.Content = "选择文字";
                modeButton.ToolTip = "切换到可拖选文字的视图（Ctrl+C 可复制）";
                try { imageViewer.GoToPage(page); } catch { }
            }
        }

        public void ScrollHorizontalByWheel(double amount)
        {
            try
            {
                if (imageMode && imageViewer != null)
                {
                    imageViewer.ScrollHorizontalByWheel(amount);
                    return;
                }
                if (innerScroll != null && innerScroll.ScrollableWidth > 0.5)
                {
                    double target = innerScroll.HorizontalOffset + amount;
                    if (target < 0) target = 0;
                    if (target > innerScroll.ScrollableWidth) target = innerScroll.ScrollableWidth;
                    innerScroll.ScrollToHorizontalOffset(target);
                }
            }
            catch { }
        }

        public void NextPage()
        {
            try
            {
                if (imageMode && imageViewer != null) imageViewer.NextPage();
                else if (viewer.CanGoToNextPage) viewer.NextPage();
            }
            catch { }
        }

        public void PreviousPage()
        {
            try
            {
                if (imageMode && imageViewer != null) imageViewer.PreviousPage();
                else if (viewer.CanGoToPreviousPage) viewer.PreviousPage();
            }
            catch { }
        }
    }
}