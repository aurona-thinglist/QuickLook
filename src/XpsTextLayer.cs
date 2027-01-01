using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Xml.Linq;

namespace QuickLook
{
    /// <summary>
    /// Transparent, selectable text layer built from the Glyphs runs in an XPS page.
    /// The page itself is displayed as an image (smooth zoom); this layer only draws
    /// selection highlights and supplies plain text to the clipboard.
    /// </summary>
    internal sealed class XpsTextLayer
    {
        struct GlyphChar
        {
            public char Ch;
            public string Text;
            public Rect Box;
            public double Baseline;
            public double Em;
        }

        sealed class PageState
        {
            public int PageIndex;
            public Canvas Overlay;
            public Canvas Highlight;
            public List<GlyphChar> Chars;
            public bool Loaded;
            public int Anchor = -1;
            public int Current = -1;
        }

        readonly string path;
        readonly double pageW, pageH;
        readonly List<string> pageEntries = new List<string>();
        readonly List<List<GlyphChar>> pdfPages;
        readonly List<PageState> states = new List<PageState>();
        PageState active;
        static readonly object PdfGate = new object();
        static bool pdfLibraryReady;
        readonly Brush selectionBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x7A, 0xFF));

        public bool HasPages { get { return (pdfPages != null ? pdfPages.Count : 0) > 0 || pageEntries.Count > 0; } }

        public XpsTextLayer(string xpsPath, double pageWidth, double pageHeight)
        {
            path = xpsPath;
            pageW = pageWidth;
            pageH = pageHeight;
            try
            {
                using (FileStream fs = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string n = e.FullName;
                        if (n.StartsWith("Documents/", StringComparison.OrdinalIgnoreCase) &&
                            n.EndsWith(".fpage", StringComparison.OrdinalIgnoreCase))
                            pageEntries.Add(n);
                    }
                }
                pageEntries.Sort(delegate(string a, string b) { return PageNumber(a).CompareTo(PageNumber(b)); });
            }
            catch { }
        }

        XpsTextLayer(double displayWidth, double displayHeight, List<List<GlyphChar>> pages)
        {
            pageW = displayWidth;
            pageH = displayHeight;
            pdfPages = pages;
        }

        public static XpsTextLayer LoadPdf(string pdfPath, double displayWidth, double displayHeight, int maxPages)
        {
            if (string.IsNullOrEmpty(pdfPath) || displayWidth <= 0 || displayHeight <= 0 || maxPages <= 0) return null;
            try
            {
                string tools = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools");
                if (!File.Exists(System.IO.Path.Combine(tools, "pdfium.dll"))) return null;
                List<List<GlyphChar>> pages;
                lock (PdfGate)
                {
                    if (!pdfLibraryReady)
                    {
                        Pdfium.SetDllDirectory(tools);
                        Pdfium.FPDF_InitLibrary();
                        pdfLibraryReady = true;
                    }
                    pages = Pdfium.Extract(pdfPath, displayWidth, displayHeight, maxPages);
                }
                if (pages == null || pages.Count == 0) return null;
                bool any = false;
                foreach (List<GlyphChar> p in pages)
                {
                    if (p != null && p.Count > 0) { any = true; break; }
                }
                return any ? new XpsTextLayer(displayWidth, displayHeight, pages) : null;
            }
            catch { return null; }
        }

        static int PageNumber(string name)
        {
            int end = name.LastIndexOf(".fpage", StringComparison.OrdinalIgnoreCase);
            if (end < 0) end = name.Length;
            int i = end - 1;
            while (i >= 0 && !char.IsDigit(name[i])) i--;
            int j = i;
            while (j >= 0 && char.IsDigit(name[j])) j--;
            int n;
            if (i > j && int.TryParse(name.Substring(j + 1, i - j), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                return n;
            return 0;
        }

        public Canvas CreateOverlay(int pageIndex)
        {
            if (pageIndex < 0) return null;
            if (pdfPages != null && (pageIndex >= pdfPages.Count || pdfPages[pageIndex] == null || pdfPages[pageIndex].Count == 0)) return null;
            while (states.Count <= pageIndex) states.Add(null);
            if (states[pageIndex] != null) return states[pageIndex].Overlay;

            Canvas overlay = new Canvas();
            overlay.Width = pageW;
            overlay.Height = pageH;
            overlay.Background = Brushes.Transparent;
            overlay.ClipToBounds = true;
            overlay.Focusable = true;
            overlay.FocusVisualStyle = null;
            overlay.Cursor = Cursors.Arrow;

            Canvas highlight = new Canvas();
            highlight.IsHitTestVisible = false;
            overlay.Children.Add(highlight);

            PageState st = new PageState();
            st.PageIndex = pageIndex;
            st.Overlay = overlay;
            st.Highlight = highlight;
            st.Chars = new List<GlyphChar>();
            states[pageIndex] = st;

            overlay.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                EnsureChars(st);
                Point p = e.GetPosition(overlay);
                int idx = TextIndexAt(st, p);
                if (idx < 0)
                {
                    ClearOthers(st);
                    st.Anchor = -1;
                    st.Current = -1;
                    active = null;
                    Redraw(st);
                    overlay.Cursor = Cursors.Arrow;
                    e.Handled = true;
                    return;
                }
                ClearOthers(st);
                active = st;
                st.Anchor = idx;
                st.Current = idx;
                Redraw(st);
                overlay.Cursor = Cursors.IBeam;
                overlay.Focus();
                overlay.CaptureMouse();
                e.Handled = true;
            };
            overlay.MouseMove += delegate(object s, MouseEventArgs e)
            {
                EnsureChars(st);
                Point p = e.GetPosition(overlay);
                if (!overlay.IsMouseCaptured || st.Anchor < 0)
                {
                    if (!overlay.IsMouseCaptured)
                        overlay.Cursor = TextIndexAt(st, p) >= 0 ? Cursors.IBeam : Cursors.Arrow;
                    return;
                }
                if (e.LeftButton != MouseButtonState.Pressed) return;
                int idx = HitTest(st, p);
                if (idx >= 0 && idx != st.Current)
                {
                    st.Current = idx;
                    Redraw(st);
                }
                overlay.Cursor = Cursors.IBeam;
                e.Handled = true;
            };
            overlay.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (overlay.IsMouseCaptured) overlay.ReleaseMouseCapture();
                if (st.Anchor >= 0) e.Handled = true;
                Point p = e.GetPosition(overlay);
                overlay.Cursor = TextIndexAt(st, p) >= 0 ? Cursors.IBeam : Cursors.Arrow;
            };
            overlay.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                if (!overlay.IsMouseCaptured) overlay.Cursor = Cursors.Arrow;
            };
            overlay.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && CopySelection(st))
                    e.Handled = true;
            };
            return overlay;
        }

        void ClearOthers(PageState keep)
        {
            foreach (PageState s in states)
            {
                if (s == null || s == keep) continue;
                s.Anchor = -1;
                s.Current = -1;
                Redraw(s);
            }
        }

        void EnsureChars(PageState st)
        {
            if (st.Loaded) return;
            st.Loaded = true;
            if (pdfPages != null)
            {
                if (st.PageIndex >= 0 && st.PageIndex < pdfPages.Count) st.Chars = pdfPages[st.PageIndex];
                return;
            }
            if (st.PageIndex < 0 || st.PageIndex >= pageEntries.Count) return;
            try
            {
                using (FileStream fs = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry e = zip.GetEntry(pageEntries[st.PageIndex]);
                    if (e == null) return;
                    using (Stream stream = e.Open())
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        XDocument doc = XDocument.Parse(reader.ReadToEnd());
                        if (doc.Root != null) Walk(doc.Root, Matrix.Identity, st.Chars);
                    }
                }
            }
            catch { }
        }

        static void Walk(XElement el, Matrix parent, List<GlyphChar> output)
        {
            Matrix local = parent;
            XElement rt = null;
            foreach (XElement c in el.Elements())
            {
                if (c.Name.LocalName.EndsWith(".RenderTransform", StringComparison.Ordinal))
                {
                    rt = c;
                    break;
                }
            }
            if (rt != null)
            {
                foreach (XElement t in rt.Descendants())
                {
                    if (t.Name.LocalName == "MatrixTransform")
                    {
                        Matrix tm;
                        if (TryMatrix((string)t.Attribute("Matrix"), out tm))
                            local = Matrix.Multiply(tm, local);
                    }
                }
            }
            if (el.Name.LocalName == "Glyphs") AddGlyphs(el, local, output);
            foreach (XElement child in el.Elements())
            {
                if (child.Name.LocalName.EndsWith(".RenderTransform", StringComparison.Ordinal)) continue;
                Walk(child, local, output);
            }
        }

        static bool TryMatrix(string text, out Matrix m)
        {
            m = Matrix.Identity;
            if (string.IsNullOrEmpty(text)) return false;
            string[] p = text.Split(',');
            if (p.Length != 6) return false;
            double[] v = new double[6];
            for (int i = 0; i < 6; i++)
                if (!double.TryParse(p[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return false;
            m = new Matrix(v[0], v[1], v[2], v[3], v[4], v[5]);
            return true;
        }

        static double AttrDouble(XElement el, string name, double fallback)
        {
            string s = (string)el.Attribute(name);
            double d;
            return s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : fallback;
        }

        static double DefaultWidth(char c, double em)
        {
            if (char.IsWhiteSpace(c)) return em * 0.30;
            if (c < '\u2E80') return em * 0.55;
            return em;
        }

        static List<double> ParseAdvances(string indices, double em, double scale)
        {
            List<double> list = new List<double>();
            if (string.IsNullOrEmpty(indices)) return list;
            string[] parts = indices.Split(';');
            foreach (string part in parts)
            {
                if (part.Length == 0) continue;
                int comma = part.LastIndexOf(',');
                string val = comma >= 0 ? part.Substring(comma + 1) : part;
                double d;
                if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    list.Add(d * em * scale / 100.0);
                else
                    list.Add(-1);
            }
            return list;
        }

        static void AddGlyphs(XElement el, Matrix m, List<GlyphChar> output)
        {
            string text = (string)el.Attribute("UnicodeString");
            if (string.IsNullOrEmpty(text)) return;
            double ox = AttrDouble(el, "OriginX", 0);
            double oy = AttrDouble(el, "OriginY", 0);
            double em = AttrDouble(el, "FontRenderingEmSize", 12);
            Point origin = m.Transform(new Point(ox, oy));
            double scale = Math.Sqrt(Math.Abs(m.M11 * m.M22 - m.M12 * m.M21));
            if (scale < 0.0001 || double.IsNaN(scale)) scale = 1;
            double emPx = Math.Max(1, em * scale);
            List<double> advances = ParseAdvances((string)el.Attribute("Indices"), em, scale);
            double x = origin.X;
            for (int i = 0; i < text.Length; i++)
            {
                double w = i < advances.Count && advances[i] > 0.05 ? advances[i] : DefaultWidth(text[i], emPx);
                GlyphChar gc = new GlyphChar();
                gc.Ch = text[i];
                gc.Box = new Rect(x, origin.Y - emPx * 0.86, Math.Max(1, w), emPx * 1.12);
                gc.Baseline = origin.Y;
                gc.Em = emPx;
                output.Add(gc);
                x += w;
            }
        }

        static int TextIndexAt(PageState st, Point p)
        {
            if (st.Chars == null || st.Chars.Count == 0) return -1;
            for (int i = 0; i < st.Chars.Count; i++)
            {
                Rect r = st.Chars[i].Box;
                r.Inflate(3, 3);
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        static int HitTest(PageState st, Point p)
        {
            if (st.Chars == null || st.Chars.Count == 0) return -1;
            double best = double.MaxValue;
            int bi = -1;
            for (int i = 0; i < st.Chars.Count; i++)
            {
                Rect r = st.Chars[i].Box;
                double dx = 0, dy = 0;
                if (p.X < r.Left) dx = r.Left - p.X;
                else if (p.X > r.Right) dx = p.X - r.Right;
                if (p.Y < r.Top) dy = r.Top - p.Y;
                else if (p.Y > r.Bottom) dy = p.Y - r.Bottom;
                double d = dx * dx + dy * dy;
                if (d < best) { best = d; bi = i; }
            }
            return bi;
        }

        void Redraw(PageState st)
        {
            if (st == null || st.Highlight == null) return;
            st.Highlight.Children.Clear();
            if (st.Anchor < 0 || st.Current < 0 || st.Chars == null) return;
            int lo = Math.Min(st.Anchor, st.Current);
            int hi = Math.Max(st.Anchor, st.Current);
            if (hi >= st.Chars.Count) hi = st.Chars.Count - 1;
            for (int i = lo; i <= hi; i++)
            {
                GlyphChar gc = st.Chars[i];
                Rectangle r = new Rectangle();
                r.Width = gc.Box.Width;
                r.Height = gc.Box.Height;
                r.Fill = selectionBrush;
                r.IsHitTestVisible = false;
                Canvas.SetLeft(r, gc.Box.Left);
                Canvas.SetTop(r, gc.Box.Top);
                st.Highlight.Children.Add(r);
            }
        }

        string SelectedText(PageState st)
        {
            if (st == null || st.Anchor < 0 || st.Current < 0 || st.Chars == null) return "";
            int lo = Math.Min(st.Anchor, st.Current);
            int hi = Math.Max(st.Anchor, st.Current);
            if (hi >= st.Chars.Count) hi = st.Chars.Count - 1;
            StringBuilder sb = new StringBuilder();
            double prevY = double.NaN;
            double prevEm = 0;
            for (int i = lo; i <= hi; i++)
            {
                GlyphChar gc = st.Chars[i];
                if (!double.IsNaN(prevY))
                {
                    double dy = Math.Abs(gc.Baseline - prevY);
                    if (dy > Math.Max(2.0, Math.Min(gc.Em, prevEm) * 0.45)) sb.Append(Environment.NewLine);
                }
                sb.Append(string.IsNullOrEmpty(gc.Text) ? gc.Ch.ToString() : gc.Text);
                prevY = gc.Baseline;
                prevEm = gc.Em;
            }
            return sb.ToString();
        }

        public bool CopySelection()
        {
            return active != null && CopySelection(active);
        }

        bool CopySelection(PageState st)
        {
            try
            {
                string text = SelectedText(st);
                if (text.Length == 0) return false;
                Clipboard.SetText(text);
                return true;
            }
            catch { return false; }
        }

        static class Pdfium
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern bool SetDllDirectory(string path);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern void FPDF_InitLibrary();
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr FPDF_LoadMemDocument(IntPtr data, int size, IntPtr password);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern void FPDF_CloseDocument(IntPtr doc);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern int FPDF_GetPageCount(IntPtr doc);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr FPDF_LoadPage(IntPtr doc, int pageIndex);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern void FPDF_ClosePage(IntPtr page);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern float FPDF_GetPageWidthF(IntPtr page);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern float FPDF_GetPageHeightF(IntPtr page);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr FPDFText_LoadPage(IntPtr page);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern void FPDFText_ClosePage(IntPtr textPage);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern int FPDFText_CountChars(IntPtr textPage);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern uint FPDFText_GetUnicode(IntPtr textPage, int index);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern int FPDFText_GetCharBox(IntPtr textPage, int index, out double left, out double right, out double bottom, out double top);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern int FPDFText_GetCharOrigin(IntPtr textPage, int index, out double x, out double y);
            [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl)]
            public static extern double FPDFText_GetFontSize(IntPtr textPage, int index);

            public static List<List<GlyphChar>> Extract(string pdfPath, double displayW, double displayH, int maxPages)
            {
                List<List<GlyphChar>> pages = new List<List<GlyphChar>>();
                byte[] data = File.ReadAllBytes(pdfPath);
                GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
                IntPtr doc = IntPtr.Zero;
                try
                {
                    doc = FPDF_LoadMemDocument(pin.AddrOfPinnedObject(), data.Length, IntPtr.Zero);
                    if (doc == IntPtr.Zero) return pages;
                    int count = FPDF_GetPageCount(doc);
                    int nPages = Math.Min(count, maxPages);
                    for (int pi = 0; pi < nPages; pi++)
                    {
                        List<GlyphChar> chars = new List<GlyphChar>();
                        IntPtr page = IntPtr.Zero;
                        IntPtr textPage = IntPtr.Zero;
                        try
                        {
                            page = FPDF_LoadPage(doc, pi);
                            if (page == IntPtr.Zero) { pages.Add(chars); continue; }
                            float pw = FPDF_GetPageWidthF(page);
                            float ph = FPDF_GetPageHeightF(page);
                            if (pw <= 0 || ph <= 0) { pages.Add(chars); continue; }
                            textPage = FPDFText_LoadPage(page);
                            if (textPage == IntPtr.Zero) { pages.Add(chars); continue; }
                            int n = FPDFText_CountChars(textPage);
                            double sx = displayW / pw;
                            double sy = displayH / ph;
                            for (int i = 0; i < n; i++)
                            {
                                uint u = FPDFText_GetUnicode(textPage, i);
                                if (u == 0 || u == 10 || u == 13) continue;
                                double left, right, bottom, top;
                                if (FPDFText_GetCharBox(textPage, i, out left, out right, out bottom, out top) == 0) continue;
                                if (right < left) { double t = left; left = right; right = t; }
                                if (top < bottom) { double t = top; top = bottom; bottom = t; }
                                double w = (right - left) * sx;
                                double h = (top - bottom) * sy;
                                bool space = u == 32 || u == 9 || u == 0xA0;
                                if (w <= 0.05)
                                {
                                    if (!space) continue;
                                    w = Math.Max(1.0, displayW * 0.006);
                                }
                                if (h <= 0.05)
                                {
                                    if (!space) continue;
                                    h = Math.Max(1.0, displayH * 0.012);
                                }
                                GlyphChar gc = new GlyphChar();
                                if (u <= 0xFFFF)
                                {
                                    gc.Ch = (char)u;
                                    gc.Text = gc.Ch.ToString();
                                }
                                else
                                {
                                    gc.Ch = '\0';
                                    gc.Text = char.ConvertFromUtf32((int)u);
                                }
                                double originX, originY;
                                if (FPDFText_GetCharOrigin(textPage, i, out originX, out originY) == 0)
                                {
                                    originX = left;
                                    originY = bottom;
                                }
                                double fontSize = FPDFText_GetFontSize(textPage, i);
                                gc.Box = new Rect(left * sx, (ph - top) * sy, w, h);
                                gc.Baseline = (ph - originY) * sy;
                                gc.Em = Math.Max(1.0, fontSize > 0 ? fontSize * sy : h);
                                chars.Add(gc);
                            }
                        }
                        finally
                        {
                            if (textPage != IntPtr.Zero) FPDFText_ClosePage(textPage);
                            if (page != IntPtr.Zero) FPDF_ClosePage(page);
                        }
                        pages.Add(chars);
                    }
                }
                finally
                {
                    if (doc != IntPtr.Zero) FPDF_CloseDocument(doc);
                    pin.Free();
                }
                return pages;
            }
        }
    }
}