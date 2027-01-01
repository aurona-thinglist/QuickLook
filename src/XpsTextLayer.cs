using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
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
        readonly List<PageState> states = new List<PageState>();
        PageState active;
        readonly Brush selectionBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x7A, 0xFF));

        public bool HasPages { get { return pageEntries.Count > 0; } }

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
            while (states.Count <= pageIndex) states.Add(null);
            if (states[pageIndex] != null) return states[pageIndex].Overlay;

            Canvas overlay = new Canvas();
            overlay.Width = pageW;
            overlay.Height = pageH;
            overlay.Background = Brushes.Transparent;
            overlay.ClipToBounds = true;
            overlay.Focusable = true;
            overlay.FocusVisualStyle = null;
            overlay.Cursor = Cursors.IBeam;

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
                int idx = HitTest(st, p);
                if (idx < 0) { st.Anchor = -1; st.Current = -1; Redraw(st); return; }
                ClearOthers(st);
                active = st;
                st.Anchor = idx;
                st.Current = idx;
                Redraw(st);
                overlay.Focus();
                overlay.CaptureMouse();
                e.Handled = true;
            };
            overlay.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!overlay.IsMouseCaptured || st.Anchor < 0) return;
                if (e.LeftButton != MouseButtonState.Pressed) return;
                Point p = e.GetPosition(overlay);
                int idx = HitTest(st, p);
                if (idx >= 0 && idx != st.Current)
                {
                    st.Current = idx;
                    Redraw(st);
                }
                e.Handled = true;
            };
            overlay.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (overlay.IsMouseCaptured) overlay.ReleaseMouseCapture();
                if (st.Anchor >= 0) e.Handled = true;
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
                sb.Append(gc.Ch);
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
    }
}