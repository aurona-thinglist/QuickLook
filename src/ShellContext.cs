using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace QuickLook
{
    public enum ShellWindowKind
    {
        None = 0,
        Explorer = 1,
        Desktop = 2
    }

    public sealed class VideoItem
    {
        public string Path;
        public string Name;

        public VideoItem(string path)
        {
            Path = path;
            Name = System.IO.Path.GetFileName(path);
        }
    }

    /// <summary>
    /// Reads the current selection from the foreground Explorer / desktop window.
    /// </summary>
    internal static class ShellContext
    {
        static readonly HashSet<string> VideoExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".flv",
            ".ts", ".m2ts", ".mts", ".mpg", ".mpeg", ".3gp", ".3g2", ".ogv",
            ".rmvb", ".rm", ".asf", ".vob", ".f4v", ".divx",
            // still images are previewed in the same window
            ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".ico", ".webp",
            ".cr2", ".cr3", ".nef", ".nrw", ".arw", ".srf", ".sr2", ".dng", ".orf",
            ".rw2", ".raf", ".pef", ".srw", ".3fr", ".fff", ".iiq",
            ".docx", ".doc", ".xlsx", ".xls", ".pptx", ".ppt", ".pdf",
            ".mp3", ".wav", ".wma", ".m4a", ".m4b", ".aac", ".flac", ".ogg", ".oga", ".opus", ".ape", ".aiff", ".aif",
            ".txt", ".text", ".log", ".md", ".markdown", ".csv", ".tsv", ".json", ".xml", ".ini", ".cfg",
            ".conf", ".yaml", ".yml", ".toml", ".srt", ".vtt", ".properties", ".nfo"
        };

        static readonly HashSet<string> ShellTopLevelClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CabinetWClass", "ExplorerWClass"
        };

        static readonly HashSet<string> DesktopTopLevelClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Progman", "WorkerW"
        };

        // The control that has keyboard focus when the file list itself is focused.
        static readonly HashSet<string> FileListFocusClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DirectUIHWND", "SysListView32", "DUIViewWndClassName", "UIItemsView", "ShellTabWindowClass"
        };

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(COVSIZE size, int flags, out IntPtr phbm);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct COVSIZE
        {
            public int cx;
            public int cy;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, out IShellItemImageFactory ppv);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        /// <summary>
        /// Embedded album art via the Windows thumbnail handler (works for mp3 / flac / m4a ...).
        /// SIIGBF_THUMBNAILONLY makes the shell fail instead of returning the generic file icon,
        /// so a null result means "no cover art".
        /// </summary>
        public static System.Windows.Media.Imaging.BitmapSource GetCoverArt(string path, int size)
        {
            try
            {
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                IShellItemImageFactory factory;
                int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);
                if (hr != 0 || factory == null) return null;
                IntPtr hbmp;
                COVSIZE sz;
                sz.cx = size;
                sz.cy = size;
                hr = factory.GetImage(sz, 0x8 | 0x1, out hbmp);
                if (hr != 0 || hbmp == IntPtr.Zero) return null;
                try
                {
                    System.Windows.Media.Imaging.BitmapSource bs = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                        hbmp, IntPtr.Zero, System.Windows.Int32Rect.Empty,
                        System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    bs.Freeze();
                    return bs;
                }
                finally
                {
                    DeleteObject(hbmp);
                }
            }
            catch (Exception ex)
            {
                Log.Write("cover art failed: " + ex.Message);
                return null;
            }
        }

        public static bool IsVideoFile(string path)
        {
            return VideoExtensions.Contains(System.IO.Path.GetExtension(path));
        }

        /// <summary>
        /// Checks whether the foreground window is an Explorer file list / desktop icon view.
        /// Returns false when focus is inside an edit box (rename, search) so space is never stolen from typing.
        /// </summary>
        public static ShellWindowKind GetShellWindowKind(IntPtr foreground)
        {
            if (foreground == IntPtr.Zero) return ShellWindowKind.None;
            string topClass = Native.GetClassNameOf(foreground);
            ShellWindowKind kind;
            if (ShellTopLevelClasses.Contains(topClass)) kind = ShellWindowKind.Explorer;
            else if (DesktopTopLevelClasses.Contains(topClass)) kind = ShellWindowKind.Desktop;
            else return ShellWindowKind.None;

            IntPtr focus = Native.GetFocusWindow(foreground);
            if (focus == IntPtr.Zero) return kind; // no focus info: be permissive, selection read decides

            string focusClass = Native.GetClassNameOf(focus);
            if (FileListFocusClasses.Contains(focusClass)) return kind;

            // Some Windows builds put focus on the top level window itself while the file list
            // still owns the selection; only reject known typing controls.
            if (focusClass.StartsWith("Edit", StringComparison.OrdinalIgnoreCase) ||
                focusClass.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
                focusClass.IndexOf("Search", StringComparison.OrdinalIgnoreCase) >= 0 ||
                focusClass.IndexOf("ComboBox", StringComparison.OrdinalIgnoreCase) >= 0 ||
                focusClass.IndexOf("TextInput", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ShellWindowKind.None;
            }
            return kind;
        }

        static Type shellTypeCached;
        static object shellApp;

        static object GetShell()
        {
            try
            {
                if (shellApp == null)
                {
                    if (shellTypeCached == null) shellTypeCached = Type.GetTypeFromProgID("Shell.Application");
                    if (shellTypeCached == null) return null;
                    shellApp = Activator.CreateInstance(shellTypeCached);
                }
                return shellApp;
            }
            catch (Exception ex)
            {
                Log.Write("GetShell failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Cold-start warm-up: the first Shell.Application activation, first UIA call and first
        /// folder/item query each cost hundreds of ms. Do them once at startup so the first Space
        /// preview is as fast as later ones.
        /// </summary>
        public static void Prewarm()
        {
            int t0 = Environment.TickCount;
            try
            {
                object shell = GetShell();
                if (shell != null)
                {
                    dynamic d = shell;
                    try { int w, h; GetMediaSize(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico"), out w, out h); } catch { }
                    try { System.Windows.Automation.AutomationElement fe = System.Windows.Automation.AutomationElement.FocusedElement; } catch { }
                    try
                    {
                        object windows = d.Windows();
                        try
                        {
                            dynamic dw = windows;
                            int count = 0;
                            try { count = dw.Count; } catch { count = 0; }
                            for (int i = 0; i < count && i < 6; i++)
                            {
                                object win = null;
                                try
                                {
                                    win = dw.Item(i);
                                    dynamic dwin = win;
                                    IntPtr hwnd = IntPtr.Zero;
                                    try { hwnd = (IntPtr)dwin.HWND; } catch { }
                                    if (hwnd == IntPtr.Zero) continue;
                                    ShellWindowKind kind = GetShellWindowKind(hwnd);
                                    if (kind == ShellWindowKind.None) continue;
                                    GetSelectedVideos(hwnd, kind);
                                    break;
                                }
                                catch { }
                                finally { Release(win); }
                            }
                        }
                        finally { Release(windows); }
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Log.Write("shell prewarm failed: " + ex.Message); }
            Log.Write("shell prewarmed in " + (Environment.TickCount - t0) + "ms");
        }

        public static List<VideoItem> GetSelectedVideos(IntPtr foreground, ShellWindowKind kind)
        {
            List<VideoItem> result = new List<VideoItem>();
            if (kind == ShellWindowKind.None) return result;

            object shell = null;
            try
            {
                shell = GetShell();
                if (shell == null) return result;

                dynamic dshell = shell;
                object items = null;

                if (kind == ShellWindowKind.Desktop)
                {
                    object folder = null;
                    try { folder = dshell.NameSpace(0); } catch { folder = null; }
                    if (folder != null)
                    {
                        try
                        {
                            dynamic dfolder = folder;
                            items = dfolder.SelectedItems();
                        }
                        catch { }
                        Release(folder);
                    }
                    Log.Write("desktop namespace items=" + CountOf(items));
                    if (CountOf(items) == 0)
                    {
                        Release(items);
                        items = ReadItemsFromShellWindows(dshell, foreground, true);
                        Log.Write("desktop window fallback items=" + CountOf(items));
                    }
                    if (CountOf(items) == 0)
                    {
                        Release(items);
                        items = null;
                        // UIA fallback: on the desktop icon view the selected file is the focused element.
                        try
                        {
                            System.Windows.Automation.AutomationElement focused =
                                System.Windows.Automation.AutomationElement.FocusedElement;
                            if (focused != null)
                            {
                                string name = focused.Current.Name;
                                if (!string.IsNullOrEmpty(name))
                                {
                                    string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                                    string full = System.IO.Path.Combine(desktopDir, name);
                                    Log.Write("desktop uia item=" + full);
                                    if (System.IO.File.Exists(full) && IsVideoFile(full))
                                    {
                                        result.Add(new VideoItem(full));
                                        return result;
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Write("desktop uia failed: " + ex.Message);
                        }
                    }
                }
                else
                {
                    items = ReadItemsFromShellWindows(dshell, foreground, false);
                }

                if (items != null)
                {
                    dynamic ditems = items;
                    int n = 0;
                    try { n = ditems.Count; } catch { n = 0; }
                    for (int i = 0; i < n; i++)
                    {
                        object item = null;
                        try
                        {
                            item = ditems.Item(i);
                            dynamic d = item;
                            string path = null;
                            try { path = (string)d.Path; } catch { path = null; }
                            if (string.IsNullOrEmpty(path)) continue;
                            bool isFolder = false;
                            try { isFolder = (bool)d.IsFolder; } catch { isFolder = false; }
                            if (isFolder) continue;
                            if (!IsVideoFile(path)) continue;
                            try
                            {
                                if (!File.Exists(path)) continue;
                                FileInfo fi = new FileInfo(path);
                                if (fi.Length <= 0) continue;
                            }
                            catch
                            {
                                continue;
                            }
                            result.Add(new VideoItem(path));
                        }
                        catch
                        {
                        }
                        finally
                        {
                            Release(item);
                        }
                    }
                    Release(items);
                }
            }
            catch (Exception ex)
            {
                Log.Write("ShellContext.GetSelectedVideos failed: " + ex);
            }

            result.Sort(delegate(VideoItem a, VideoItem b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return result;
        }

        static object ReadItemsFromShellWindows(dynamic dshell, IntPtr foreground, bool desktop)
        {
            object items = null;
            object windows = null;
            try
            {
                windows = dshell.Windows();
                dynamic dwindows = windows;
                int count = 0;
                try { count = dwindows.Count; } catch { count = 0; }
                for (int i = 0; i < count; i++)
                {
                    object win = null;
                    try
                    {
                        win = dwindows.Item(i);
                        dynamic dwin = win;
                        IntPtr hwnd = IntPtr.Zero;
                        try { hwnd = (IntPtr)dwin.HWND; } catch { }
                        if (desktop)
                        {
                            if (hwnd != Native.GetShellWindow() && hwnd != foreground) continue;
                        }
                        else
                        {
                            if (hwnd != foreground) continue;
                        }

                        object doc = dwin.Document;
                        dynamic ddoc = doc;
                        items = ddoc.SelectedItems();
                        Release(doc);
                        break;
                    }
                    catch
                    {
                    }
                    finally
                    {
                        Release(win);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("ReadItemsFromShellWindows failed: " + ex.Message);
            }
            finally
            {
                Release(windows);
            }
            return items;
        }

        static int CountOf(object items)
        {
            if (items == null) return 0;
            try
            {
                dynamic d = items;
                return (int)d.Count;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Bounding rectangle (physical pixels) of the first selected file in the shell window,
        /// used as the origin of the open animation.
        /// </summary>
        /// <summary>
        /// Keeps Explorer's selection in sync with the image currently shown in the preview.
        /// </summary>
        public static void SelectInExplorer(IntPtr hwnd, string filePath)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return;
                System.Windows.Automation.AutomationElement root =
                    System.Windows.Automation.AutomationElement.FromHandle(hwnd);
                if (root == null) return;
                string name = System.IO.Path.GetFileName(filePath);
                if (string.IsNullOrEmpty(name)) return;
                System.Windows.Automation.PropertyCondition cond =
                    new System.Windows.Automation.PropertyCondition(
                        System.Windows.Automation.AutomationElement.ControlTypeProperty,
                        System.Windows.Automation.ControlType.ListItem);
                System.Windows.Automation.AutomationElementCollection all =
                    root.FindAll(System.Windows.Automation.TreeScope.Descendants, cond);
                if (all == null) return;
                foreach (System.Windows.Automation.AutomationElement e in all)
                {
                    try
                    {
                        if (e.Current.Name != name) continue;
                        object pat;
                        if (e.TryGetCurrentPattern(System.Windows.Automation.SelectionItemPattern.Pattern, out pat))
                        {
                            ((System.Windows.Automation.SelectionItemPattern)pat).Select();
                        }
                        try
                        {
                            object scroll;
                            if (e.TryGetCurrentPattern(System.Windows.Automation.ScrollItemPattern.Pattern, out scroll))
                            {
                                ((System.Windows.Automation.ScrollItemPattern)scroll).ScrollIntoView();
                            }
                        }
                        catch
                        {
                        }
                        break;
                    }
                    catch
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("SelectInExplorer failed: " + ex.Message);
            }
        }

        public class GridItem
        {
            public string Path;
            public double X, Y, W, H;
            public int Row, Col;
        }

        /// <summary>
        /// Reads the icon grid of an Explorer folder through UIA: every file item with its
        /// on-screen rectangle, then assigns row/column indices based on that layout.
        /// </summary>
        public static List<GridItem> GetFolderImages(string folder, IntPtr hwnd)
        {
            List<GridItem> result = new List<GridItem>();
            try
            {
                if (hwnd == IntPtr.Zero) hwnd = Native.GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return result;
                System.Windows.Automation.AutomationElement root =
                    System.Windows.Automation.AutomationElement.FromHandle(hwnd);
                if (root == null) return result;

                System.Windows.Automation.PropertyCondition cond =
                    new System.Windows.Automation.PropertyCondition(
                        System.Windows.Automation.AutomationElement.ControlTypeProperty,
                        System.Windows.Automation.ControlType.ListItem);
                System.Windows.Automation.AutomationElementCollection found =
                    root.FindAll(System.Windows.Automation.TreeScope.Descendants, cond);
                if (found == null || found.Count == 0) return result;

                foreach (System.Windows.Automation.AutomationElement e in found)
                {
                    try
                    {
                        string name = e.Current.Name;
                        if (string.IsNullOrEmpty(name)) continue;
                        string full = System.IO.Path.Combine(folder, name);
                        if (!IsVideoFile(full)) continue;
                        if (!System.IO.File.Exists(full)) continue;
                        System.Windows.Rect r = e.Current.BoundingRectangle;
                        if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) continue;
                        result.Add(new GridItem { Path = full, X = r.X, Y = r.Y, W = r.Width, H = r.Height });
                    }
                    catch
                    {
                    }
                }

                if (result.Count == 0) return result;

                // group into rows by Y (tolerance half an item height), then sort rows by X
                result.Sort(delegate(GridItem a, GridItem b) { return a.Y.CompareTo(b.Y); });
                double avgH = 0;
                foreach (GridItem g in result) avgH += g.H;
                avgH /= result.Count;
                double tol = Math.Max(8, avgH * 0.5);

                List<List<GridItem>> rows = new List<List<GridItem>>();
                foreach (GridItem g in result)
                {
                    List<GridItem> row = null;
                    foreach (List<GridItem> r in rows)
                    {
                        if (Math.Abs(r[0].Y - g.Y) <= tol) { row = r; break; }
                    }
                    if (row == null)
                    {
                        row = new List<GridItem>();
                        rows.Add(row);
                    }
                    row.Add(g);
                }
                for (int i = 0; i < rows.Count; i++)
                {
                    rows[i].Sort(delegate(GridItem a, GridItem b) { return a.X.CompareTo(b.X); });
                    for (int j = 0; j < rows[i].Count; j++)
                    {
                        rows[i][j].Row = i;
                        rows[i][j].Col = j;
                    }
                }
                // flatten row-major so items[index] matches grid order
                result.Clear();
                foreach (List<GridItem> r in rows)
                {
                    foreach (GridItem g in r) result.Add(g);
                }
            }
            catch (Exception ex)
            {
                Log.Write("GetFolderImages failed: " + ex.Message);
            }
            return result;
        }

        public static System.Windows.Rect? GetSelectedItemBounds(IntPtr hwnd)
        {
            // Fast path only: with focus on the file tile, the UIA focused element IS the selected item.
            // (Walking the whole UIA tree takes ~1s on Explorer, which made opening feel laggy.)
            try
            {
                System.Windows.Automation.AutomationElement focused =
                    System.Windows.Automation.AutomationElement.FocusedElement;
                if (focused != null)
                {
                    System.Windows.Rect r = focused.Current.BoundingRectangle;
                    if (!r.IsEmpty && r.Width > 4 && r.Height > 4 && r.Width < 900 && r.Height < 900)
                    {
                        Native.RECT w;
                        if (hwnd != IntPtr.Zero && Native.GetWindowRect(hwnd, out w))
                        {
                            if (r.X >= w.Left - 6 && r.Y >= w.Top - 6 && r.Right <= w.Right + 6 && r.Bottom <= w.Bottom + 6)
                            {
                                return r;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("GetSelectedItemBounds failed: " + ex.Message);
            }
            return null;
        }

        /// <summary>
        /// Reads the media frame size from shell properties (no media pipeline needed).
        /// </summary>
        public static void GetMediaSize(string path, out int width, out int height)
        {
            width = 0;
            height = 0;
            object shell = null;
            object folder = null;
            object item = null;
            try
            {
                shell = GetShell();
                if (shell == null) return;
                dynamic dshell = shell;
                folder = dshell.NameSpace(System.IO.Path.GetDirectoryName(path));
                if (folder == null) return;
                dynamic dfolder = folder;
                item = dfolder.ParseName(System.IO.Path.GetFileName(path));
                if (item == null) return;
                dynamic ditem = item;

                object w = null;
                object h = null;
                try { w = ditem.ExtendedProperty("System.Video.FrameWidth"); } catch { }
                try { h = ditem.ExtendedProperty("System.Video.FrameHeight"); } catch { }
                if (w == null || h == null)
                {
                    try { w = ditem.ExtendedProperty("System.Image.HorizontalSize"); } catch { }
                    try { h = ditem.ExtendedProperty("System.Image.VerticalSize"); } catch { }
                }
                if (w != null) width = Convert.ToInt32(w);
                if (h != null) height = Convert.ToInt32(h);
            }
            catch
            {
            }
            finally
            {
                Release(item);
                Release(folder);
            }
        }

        /// <summary>
        /// Debug helper: describes the foreground window and its focus control.
        /// </summary>
        public static string DescribeForeground()
        {
            IntPtr fg = Native.GetForegroundWindow();
            IntPtr focus = Native.GetFocusWindow(fg);
            StringBuilder sb = new StringBuilder();
            sb.Append("fg=0x").Append(fg.ToInt64().ToString("X")).Append(" class=").Append(Native.GetClassNameOf(fg));
            sb.Append(" focus=0x").Append(focus.ToInt64().ToString("X")).Append(" class=").Append(Native.GetClassNameOf(focus));
            return sb.ToString();
        }

        static void Release(object comObject)
        {
            if (comObject == null) return;
            try
            {
                if (Marshal.IsComObject(comObject))
                {
                    Marshal.ReleaseComObject(comObject);
                }
            }
            catch
            {
            }
        }
    }

    internal static class Log
    {
        static readonly object Sync = new object();
        static bool useFallback;

        public static string FilePath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "QuickLook", "quicklook.log");

        static string FallbackPath
        {
            get { return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "quicklook.log"); }
        }

        public static void Write(string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine;
            lock (Sync)
            {
                if (!useFallback)
                {
                    try
                    {
                        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath));
                        File.AppendAllText(FilePath, line, Encoding.UTF8);
                        return;
                    }
                    catch
                    {
                        useFallback = true;
                    }
                }
                try
                {
                    File.AppendAllText(FallbackPath, line, Encoding.UTF8);
                }
                catch
                {
                }
            }
        }
    }
}
