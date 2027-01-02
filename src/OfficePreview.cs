using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;

namespace QuickLook
{
    /// <summary>
    /// Dependency-free, layout-aware previews for modern Office formats.
    /// docx / xlsx / pptx are Open XML zip packages; we read their XML straight (no Office needed)
    /// and render paragraphs, tables, sheets and slides with transparent backgrounds.
    /// </summary>
    internal static class OfficePreview
    {
        static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        static readonly XNamespace WP = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
        static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        const double TwipPx = 1.0 / 15.0;   // 1 twip = 1/20 pt, 96/72 px per pt
        const double EmuPx = 1.0 / 9525.0;  // 1 px = 9525 EMU
        const double PtPx = 96.0 / 72.0;

        public static UIElement Build(string path, bool dark)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            try
            {
                if (ext == ".docx")
                {
                    if (WordXps.IsAvailable() && NeedsWordLayout(path))
                    {
                        string xps = WordXps.GetOrConvert(path);
                        if (!string.IsNullOrEmpty(xps) && File.Exists(xps)) return new OfficeXpsViewer(xps);
                    }
                    return BuildDocxFlow(path, dark);
                }
                if (ext == ".xlsx") return BuildXlsx(path, dark);
                if (ext == ".pptx") return BuildPptx(path, dark);
                if (ext == ".pdf") return BuildPdf(path, dark);
                if (ext == ".doc" || ext == ".xls" || ext == ".ppt")
                {
                    if (LegacyPreview.Current != null)
                    {
                        try { LegacyPreview.Current.UnloadPreview(); } catch { }
                    }
                    LegacyPreview.Current = new LegacyPreviewHost(path);
                    return LegacyPreview.Current;
                }
            }
            catch (Exception ex)
            {
                Log.Write("office preview failed: " + ex);
                return Notice("无法读取该文档：\n" + ex.Message, dark);
            }
            return Notice("无法预览该文件。", dark);
        }

        public static bool NeedsWordLayout(string path)
        {
            if (!string.Equals(Path.GetExtension(path), ".docx", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                using (ZipArchive zip = OpenZip(path))
                {
                    XDocument doc = LoadEntry(zip, "word/document.xml");
                    if (doc == null || doc.Root == null) return false;
                    if (doc.Descendants(W + "tbl").Any()) return true;
                    if (doc.Descendants(WP + "anchor").Any()) return true;
                    if (doc.Descendants(WP + "inline").Any()) return true;
                    if (doc.Descendants(W + "numPr").Any()) return true;
                    if (doc.Descendants(W + "instrText").Any()) return true;
                    if (doc.Descendants(W + "fldChar").Any()) return true;
                    if (doc.Descendants(W + "pict").Any()) return true;
                    if (doc.Descendants(W + "framePr").Any()) return true;
                    if (doc.Descendants(W + "commentReference").Any()) return true;
                    if (doc.Descendants(W + "object").Any()) return true;
                    if (doc.Descendants(W + "txbxContent").Any()) return true;
                    if (doc.Descendants(W + "sectPr").Count() > 1) return true;
                    if (doc.Descendants(W + "headerReference").Any()) return true;
                    if (doc.Descendants(W + "footerReference").Any()) return true;
                    if (doc.Descendants(W + "footnoteReference").Any()) return true;
                    if (doc.Descendants(W + "endnoteReference").Any()) return true;
                    foreach (XElement cols in doc.Descendants(W + "cols"))
                    {
                        if (Num(Attr(cols, W, "num"), 1) > 1) return true;
                    }
                }
            }
            catch { }
            return false;
        }
        // ------------------------------------------------------------ shared helpers

        static Color Fg(bool dark)
        {
            return dark ? Color.FromRgb(0xF4, 0xF4, 0xF8) : Color.FromRgb(0x1C, 0x1C, 0x1E);
        }

        static double Luma(Color c)
        {
            return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        }

        static Color ParseColor(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return Colors.Transparent;
            string s = hex.Trim().TrimStart('#');
            if (s.Length == 8) s = s.Substring(2);
            if (s.Length != 6) return Colors.Transparent;
            try
            {
                int v = int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return Color.FromRgb((byte)((v >> 16) & 0xFF), (byte)((v >> 8) & 0xFF), (byte)(v & 0xFF));
            }
            catch
            {
                return Colors.Transparent;
            }
        }

        static Color ThemeColor(Color c, bool dark)
        {
            double l = Luma(c);
            if (dark)
            {
                if (l < 0.28) return Fg(dark);
                return c;
            }
            if (l > 0.90) return Fg(dark);
            return c;
        }

        static TextBlock Text(string s, bool dark, double size, bool bold, Thickness margin)
        {
            TextBlock tb = new TextBlock();
            tb.Text = s;
            tb.Foreground = new SolidColorBrush(Fg(dark));
            tb.FontFamily = Theme.UiFont;
            tb.FontSize = size;
            tb.FontWeight = bold ? FontWeights.Bold : FontWeights.Normal;
            tb.Margin = margin;
            tb.TextWrapping = TextWrapping.Wrap;
            return tb;
        }

        static XDocument LoadEntry(ZipArchive zip, string name)
        {
            ZipArchiveEntry e = zip.GetEntry(name);
            if (e == null) return null;
            using (Stream s = e.Open()) return XDocument.Load(s);
        }

        static ZipArchive OpenZip(string path)
        {
            return new ZipArchive(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), ZipArchiveMode.Read);
        }

        static string Attr(XElement el, XNamespace ns, string name)
        {
            if (el == null) return null;
            XAttribute a = el.Attribute(ns + name);
            return a == null ? null : a.Value;
        }

        static string AttrNoNs(XElement el, string name)
        {
            if (el == null) return null;
            XAttribute a = el.Attribute(name);
            return a == null ? null : a.Value;
        }

        static double Num(string s, double fallback)
        {
            double d;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return fallback;
        }

        static double Tw(string s)
        {
            return Num(s, 0) * TwipPx;
        }

        static double Emu(string s)
        {
            return Num(s, 0) * EmuPx;
        }

        static string DirOf(string path)
        {
            int i = path.LastIndexOf('/');
            return i <= 0 ? "" : path.Substring(0, i);
        }

        static string FileOf(string path)
        {
            int i = path.LastIndexOf('/');
            return i < 0 ? path : path.Substring(i + 1);
        }

        static string CombinePath(string baseDir, string target)
        {
            string combined;
            if (target.StartsWith("/")) combined = target.Substring(1);
            else combined = baseDir.Length > 0 ? baseDir + "/" + target : target;
            string[] parts = combined.Replace("\\", "/").Split('/');
            List<string> outp = new List<string>();
            foreach (string part in parts)
            {
                if (part.Length == 0 || part == ".") continue;
                if (part == "..")
                {
                    if (outp.Count > 0) outp.RemoveAt(outp.Count - 1);
                }
                else outp.Add(part);
            }
            return string.Join("/", outp.ToArray());
        }

        static Dictionary<string, string> LoadRels(ZipArchive zip, string partPath)
        {
            Dictionary<string, string> map = new Dictionary<string, string>();
            string dir = DirOf(partPath);
            string relPath = (dir.Length > 0 ? dir + "/" : "") + "_rels/" + FileOf(partPath) + ".rels";
            XDocument doc = LoadEntry(zip, relPath);
            if (doc == null || doc.Root == null) return map;
            foreach (XElement rel in doc.Root.Elements())
            {
                string id = AttrNoNs(rel, "Id");
                string target = AttrNoNs(rel, "Target");
                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(target)) map[id] = target;
            }
            return map;
        }

        static BitmapImage LoadImageFromZip(ZipArchive zip, string entryPath)
        {
            ZipArchiveEntry e = zip.GetEntry(entryPath);
            if (e == null) return null;
            try
            {
                using (Stream s = e.Open())
                {
                    MemoryStream ms = new MemoryStream();
                    s.CopyTo(ms);
                    ms.Position = 0;
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        static UIElement Notice(string text, bool dark)
        {
            StackPanel panel = new StackPanel();
            panel.Margin = new Thickness(40, 36, 40, 36);
            panel.Children.Add(Text(text, dark, 14, false, new Thickness(0)));
            return panel;
        }

        // ============================================================ DOCX

        class RProps
        {
            public string Font;
            public string LatinFont;
            public double? SizePt;
            public bool? Bold;
            public bool? Italic;
            public bool? Underline;
            public string Color;
            public string Highlight;

            public RProps Clone()
            {
                RProps c = new RProps();
                c.Font = Font; c.LatinFont = LatinFont; c.SizePt = SizePt; c.Bold = Bold; c.Italic = Italic;
                c.Underline = Underline; c.Color = Color; c.Highlight = Highlight;
                return c;
            }

            public void Apply(RProps o)
            {
                if (o == null) return;
                if (o.Font != null) Font = o.Font;
                if (o.LatinFont != null) LatinFont = o.LatinFont;
                if (o.SizePt.HasValue) SizePt = o.SizePt;
                if (o.Bold.HasValue) Bold = o.Bold;
                if (o.Italic.HasValue) Italic = o.Italic;
                if (o.Underline.HasValue) Underline = o.Underline;
                if (o.Color != null) Color = o.Color;
                if (o.Highlight != null) Highlight = o.Highlight;
            }
        }

        class PProps
        {
            public string StyleId;
            public TextAlignment? Align;
            public double? BeforePx;
            public double? AfterPx;
            public double? IndentLeftPx;
            public double? FirstLinePx;
            public double? LinePx;
            public bool? LineAuto;

            public PProps Clone()
            {
                PProps c = new PProps();
                c.StyleId = StyleId; c.Align = Align; c.BeforePx = BeforePx; c.AfterPx = AfterPx;
                c.IndentLeftPx = IndentLeftPx; c.FirstLinePx = FirstLinePx; c.LinePx = LinePx; c.LineAuto = LineAuto;
                return c;
            }

            public void Apply(PProps o)
            {
                if (o == null) return;
                if (o.StyleId != null) StyleId = o.StyleId;
                if (o.Align.HasValue) Align = o.Align;
                if (o.BeforePx.HasValue) BeforePx = o.BeforePx;
                if (o.AfterPx.HasValue) AfterPx = o.AfterPx;
                if (o.IndentLeftPx.HasValue) IndentLeftPx = o.IndentLeftPx;
                if (o.FirstLinePx.HasValue) FirstLinePx = o.FirstLinePx;
                if (o.LinePx.HasValue) LinePx = o.LinePx;
                if (o.LineAuto.HasValue) LineAuto = o.LineAuto;
            }
        }

        class StyleDef
        {
            public string Id;
            public string Name;
            public string BasedOn;
            public RProps R = new RProps();
            public PProps P = new PProps();
            public XElement TblPr;
        }

        class DxContext
        {
            public ZipArchive Zip;
            public bool Dark;
            public Dictionary<string, string> Rels = new Dictionary<string, string>();
            public Dictionary<string, StyleDef> Styles = new Dictionary<string, StyleDef>();
            public RProps DefaultR = new RProps();
            public PProps DefaultP = new PProps();
            public string DefaultParaStyle;
            public RProps ResolvedR = new RProps();
            public double GridLinePx;
            public bool UseSavedPageBreaks = true;
            public string ThemeMajorLatin;
            public string ThemeMajorEa;
            public string ThemeMinorLatin;
            public string ThemeMinorEa;
        }

        static bool? OnOff(XElement el)
        {
            if (el == null) return null;
            string v = Attr(el, W, "val");
            if (v == null) return true;
            v = v.ToLowerInvariant();
            if (v == "0" || v == "false" || v == "off") return false;
            return true;
        }

        static string HighlightHex(string v)
        {
            if (v == null) return null;
            switch (v.ToLowerInvariant())
            {
                case "yellow": return "FFFF00";
                case "green": return "00FF00";
                case "cyan": return "00FFFF";
                case "magenta": return "FF00FF";
                case "blue": return "0000FF";
                case "red": return "FF0000";
                case "darkblue": return "000080";
                case "darkcyan": return "008080";
                case "darkgreen": return "008000";
                case "darkmagenta": return "800080";
                case "darkred": return "800000";
                case "darkyellow": return "808000";
                case "gray": return "808080";
                case "lightgray": return "C0C0C0";
                case "black": return "000000";
                case "white": return "FFFFFF";
            }
            return null;
        }

        static HashSet<string> installedFonts;
        static bool IsFontInstalled(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (installedFonts == null)
            {
                installedFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (FontFamily ff in Fonts.SystemFontFamilies)
                    {
                        installedFonts.Add(ff.Source);
                        foreach (string n in ff.FamilyNames.Values) installedFonts.Add(n);
                    }
                }
                catch { }
            }
            return installedFonts.Contains(name);
        }

        static string ResolveFont(DxContext ctx, string name)
        {
            string f = name;
            if (string.IsNullOrEmpty(f))
                f = ctx != null ? (string.IsNullOrEmpty(ctx.ThemeMinorEa) ? ctx.ThemeMinorLatin : ctx.ThemeMinorEa) : null;
            if (string.IsNullOrEmpty(f)) f = "SimSun";
            string low = f.ToLowerInvariant();
            if (low.StartsWith(".") && (low.Contains("萍方") || low.Contains("蘋方") || low.Contains("pingfang")))
            {
                string pf = Theme.UiFontString;
                if (!string.IsNullOrEmpty(pf) && pf.StartsWith("file:")) return pf;
                return "PingFang SC";
            }
            if (low.StartsWith(".") || !IsFontInstalled(f))
            {
                f = "SimSun";
            }
            return f;
        }
        static string ThemeFont(DxContext ctx, string theme, bool eastAsia)
        {
            if (string.IsNullOrEmpty(theme) || ctx == null) return null;
            bool major = theme.StartsWith("major", StringComparison.OrdinalIgnoreCase);
            string ea = major ? ctx.ThemeMajorEa : ctx.ThemeMinorEa;
            string latin = major ? ctx.ThemeMajorLatin : ctx.ThemeMinorLatin;
            return eastAsia ? (string.IsNullOrEmpty(ea) ? latin : ea) : latin;
        }

        static void LoadDocxTheme(DxContext ctx)
        {
            try
            {
                XDocument tx = LoadEntry(ctx.Zip, "word/theme/theme1.xml");
                if (tx == null || tx.Root == null) return;
                foreach (string name in new string[] { "majorFont", "minorFont" })
                {
                    XElement f = tx.Root.Descendants(A + name).FirstOrDefault();
                    if (f == null) continue;
                    string latin = null, ea = null;
                    XElement le = f.Element(A + "latin");
                    if (le != null) latin = Attr(le, "typeface");
                    XElement ee = f.Element(A + "ea");
                    if (ee != null) ea = Attr(ee, "typeface");
                    if (string.IsNullOrEmpty(ea))
                    {
                        XElement hans = f.Elements(A + "font").FirstOrDefault(x => Attr(x, "script") == "Hans");
                        if (hans != null) ea = Attr(hans, "typeface");
                    }
                    if (name == "majorFont")
                    {
                        ctx.ThemeMajorLatin = latin;
                        ctx.ThemeMajorEa = ea;
                    }
                    else
                    {
                        ctx.ThemeMinorLatin = latin;
                        ctx.ThemeMinorEa = ea;
                    }
                }
            }
            catch { }
        }

        static string Attr(XElement el, string name)
        {
            if (el == null) return null;
            XAttribute a = el.Attribute(name);
            return a != null ? a.Value : null;
        }
        static RProps ParseRPr(XElement rPr, DxContext ctx)
        {
            RProps p = new RProps();
            if (rPr == null) return p;
            XElement fonts = rPr.Element(W + "rFonts");
            if (fonts != null)
            {
                string ea = Attr(fonts, W, "eastAsia");
                if (string.IsNullOrEmpty(ea)) ea = ThemeFont(ctx, Attr(fonts, W, "eastAsiaTheme"), true);
                string latin = Attr(fonts, W, "ascii");
                if (string.IsNullOrEmpty(latin)) latin = ThemeFont(ctx, Attr(fonts, W, "asciiTheme"), false);
                if (string.IsNullOrEmpty(latin)) latin = Attr(fonts, W, "hAnsi");
                if (string.IsNullOrEmpty(latin)) latin = ThemeFont(ctx, Attr(fonts, W, "hAnsiTheme"), false);
                if (!string.IsNullOrEmpty(ea) && !ea.StartsWith("+")) p.Font = ea;
                if (!string.IsNullOrEmpty(latin) && !latin.StartsWith("+")) p.LatinFont = latin;
            }
            XElement sz = rPr.Element(W + "sz");
            if (sz != null) p.SizePt = Num(Attr(sz, W, "val"), 0) / 2.0;
            p.Bold = OnOff(rPr.Element(W + "b"));
            p.Italic = OnOff(rPr.Element(W + "i"));
            XElement u = rPr.Element(W + "u");
            if (u != null)
            {
                string v = Attr(u, W, "val");
                p.Underline = v == null || !v.Equals("none", StringComparison.OrdinalIgnoreCase);
            }
            XElement color = rPr.Element(W + "color");
            if (color != null)
            {
                string v = Attr(color, W, "val");
                if (!string.IsNullOrEmpty(v) && v != "auto") p.Color = v;
            }
            XElement hl = rPr.Element(W + "highlight");
            if (hl != null)
            {
                string h = HighlightHex(Attr(hl, W, "val"));
                if (h != null) p.Highlight = h;
            }
            return p;
        }

        static PProps ParsePPr(XElement pPr)
        {
            PProps p = new PProps();
            if (pPr == null) return p;
            XElement ps = pPr.Element(W + "pStyle");
            if (ps != null) p.StyleId = Attr(ps, W, "val");
            XElement jc = pPr.Element(W + "jc");
            if (jc != null)
            {
                string v = Attr(jc, W, "val");
                if (v == "center") p.Align = TextAlignment.Center;
                else if (v == "right" || v == "end") p.Align = TextAlignment.Right;
                else if (v == "both" || v == "distribute") p.Align = TextAlignment.Justify;
                else if (v == "left" || v == "start") p.Align = TextAlignment.Left;
            }
            XElement sp = pPr.Element(W + "spacing");
            if (sp != null)
            {
                string b = Attr(sp, W, "before");
                if (b != null) p.BeforePx = Tw(b);
                string a = Attr(sp, W, "after");
                if (a != null) p.AfterPx = Tw(a);
                string line = Attr(sp, W, "line");
                if (line != null)
                {
                    string rule = Attr(sp, W, "lineRule");
                    if (rule == null || rule == "auto")
                    {
                        p.LinePx = Num(line, 240) / 240.0;
                        p.LineAuto = true;
                    }
                    else
                    {
                        p.LinePx = Tw(line);
                        p.LineAuto = false;
                    }
                }
            }
            XElement ind = pPr.Element(W + "ind");
            if (ind != null)
            {
                string l = Attr(ind, W, "left");
                if (l == null) l = Attr(ind, W, "start");
                if (l != null) p.IndentLeftPx = Tw(l);
                string fl = Attr(ind, W, "firstLine");
                if (fl != null) p.FirstLinePx = Tw(fl);
                string hg = Attr(ind, W, "hanging");
                if (hg != null) p.FirstLinePx = -Tw(hg);
            }
            return p;
        }

        static void LoadDocxStyles(DxContext ctx)
        {
            LoadDocxTheme(ctx);
            XDocument sx = LoadEntry(ctx.Zip, "word/styles.xml");
            if (sx == null || sx.Root == null)
            {
                ctx.DefaultR.Font = "SimSun";
                ctx.DefaultR.SizePt = 10.5;
                return;
            }
            XElement dd = sx.Root.Element(W + "docDefaults");
            if (dd != null)
            {
                XElement rd = dd.Element(W + "rPrDefault");
                if (rd != null) ctx.DefaultR.Apply(ParseRPr(rd.Element(W + "rPr"), ctx));
                XElement pd = dd.Element(W + "pPrDefault");
                if (pd != null) ctx.DefaultP.Apply(ParsePPr(pd.Element(W + "pPr")));
            }
            foreach (XElement st in sx.Root.Elements(W + "style"))
            {
                string id = Attr(st, W, "styleId");
                if (string.IsNullOrEmpty(id)) continue;
                StyleDef d = new StyleDef();
                d.Id = id;
                XElement nm = st.Element(W + "name");
                if (nm != null) d.Name = Attr(nm, W, "val");
                XElement bo = st.Element(W + "basedOn");
                if (bo != null) d.BasedOn = Attr(bo, W, "val");
                d.R = ParseRPr(st.Element(W + "rPr"), ctx);
                d.P = ParsePPr(st.Element(W + "pPr"));
                d.TblPr = st.Element(W + "tblPr");
                ctx.Styles[id] = d;
                string isDefault = Attr(st, W, "default");
                string type = Attr(st, W, "type");
                if (isDefault == "1" || isDefault == "true")
                {
                    if (type == "paragraph" && ctx.DefaultParaStyle == null) ctx.DefaultParaStyle = id;
                }
            }
            if (ctx.DefaultR.Font == null && ctx.DefaultR.LatinFont != null) ctx.DefaultR.Font = ctx.DefaultR.LatinFont;
            if (ctx.DefaultR.Font == null) ctx.DefaultR.Font = "SimSun";
            if (!ctx.DefaultR.SizePt.HasValue) ctx.DefaultR.SizePt = 10.5;
        }

        static void ResolveStyleChain(DxContext ctx, string id, List<StyleDef> chain)
        {
            int guard = 0;
            while (!string.IsNullOrEmpty(id) && guard++ < 20)
            {
                StyleDef d;
                if (!ctx.Styles.TryGetValue(id, out d)) break;
                chain.Insert(0, d);
                id = d.BasedOn;
            }
        }

        static void ApplyParaStyle(DxContext ctx, string styleId, RProps r, PProps p)
        {
            List<StyleDef> chain = new List<StyleDef>();
            ResolveStyleChain(ctx, styleId, chain);
            foreach (StyleDef d in chain)
            {
                r.Apply(d.R);
                p.Apply(d.P);
            }
        }

        static void ApplyTableStyle(DxContext ctx, string styleId, Borders b)
        {
            List<StyleDef> chain = new List<StyleDef>();
            ResolveStyleChain(ctx, styleId, chain);
            foreach (StyleDef d in chain)
            {
                if (d.TblPr != null)
                {
                    Borders s = ParseBorders(d.TblPr.Element(W + "tblBorders"));
                    b.Apply(s);
                }
            }
        }

        class BSpec
        {
            public bool Set;
            public double Thickness;
            public Color Color;
        }

        class Borders
        {
            public BSpec Top = new BSpec(), Left = new BSpec(), Bottom = new BSpec(), Right = new BSpec();
            public BSpec InsideH = new BSpec(), InsideV = new BSpec();
            public BSpec CellTop = new BSpec(), CellLeft = new BSpec(), CellBottom = new BSpec(), CellRight = new BSpec();

            public void Apply(Borders o)
            {
                if (o == null) return;
                if (o.Top.Set) { Top = o.Top; }
                if (o.Left.Set) { Left = o.Left; }
                if (o.Bottom.Set) { Bottom = o.Bottom; }
                if (o.Right.Set) { Right = o.Right; }
                if (o.InsideH.Set) { InsideH = o.InsideH; }
                if (o.InsideV.Set) { InsideV = o.InsideV; }
            }
        }

        static BSpec ParseSide(XElement el)
        {
            BSpec s = new BSpec();
            if (el == null) return s;
            string val = Attr(el, W, "val");
            if (val == "nil" || val == "none")
            {
                s.Set = true; s.Thickness = 0; s.Color = Colors.Gray;
                return s;
            }
            string sz = Attr(el, W, "sz");
            double th = sz == null ? 1.0 : Num(sz, 4) / 8.0 * PtPx;
            if (th <= 0) th = 0.75;
            string col = Attr(el, W, "color");
            Color c = Color.FromRgb(0x80, 0x80, 0x80);
            if (!string.IsNullOrEmpty(col) && col != "auto")
            {
                Color pc = ParseColor(col);
                if (pc.A > 0) c = pc;
            }
            s.Set = true; s.Thickness = th; s.Color = c;
            return s;
        }

        static Borders ParseBorders(XElement el)
        {
            Borders b = new Borders();
            if (el == null) return b;
            XElement e;
            if ((e = el.Element(W + "top")) != null) { b.Top = ParseSide(e); b.Top.Set = true; }
            if ((e = el.Element(W + "left")) != null) { b.Left = ParseSide(e); b.Left.Set = true; }
            if ((e = el.Element(W + "bottom")) != null) { b.Bottom = ParseSide(e); b.Bottom.Set = true; }
            if ((e = el.Element(W + "right")) != null) { b.Right = ParseSide(e); b.Right.Set = true; }
            if ((e = el.Element(W + "insideH")) != null) { b.InsideH = ParseSide(e); b.InsideH.Set = true; }
            if ((e = el.Element(W + "insideV")) != null) { b.InsideV = ParseSide(e); b.InsideV.Set = true; }
            if ((e = el.Element(W + "start")) != null) { b.Left = ParseSide(e); b.Left.Set = true; }
            if ((e = el.Element(W + "end")) != null) { b.Right = ParseSide(e); b.Right.Set = true; }
            return b;
        }

        static UIElement BuildDocx(string path, bool dark)
        {
            using (ZipArchive zip = OpenZip(path))
            {
                XDocument doc = LoadEntry(zip, "word/document.xml");
                if (doc == null || doc.Root == null) return null;
                DxContext ctx = new DxContext();
            ctx.UseSavedPageBreaks = false;
                ctx.Zip = zip;
                ctx.Dark = dark;
                ctx.Rels = LoadRels(zip, "word/document.xml");
                LoadDocxStyles(ctx);

                XElement body = doc.Root.Element(W + "body");
                if (body == null) return null;

                double pw = 11906, ml = 1800, mr = 1800, mt = 1440, mb = 1440;
                XElement sect = null;
                foreach (XElement s in doc.Descendants(W + "sectPr")) sect = s;
                if (sect != null)
                {
                    XElement pgsz = sect.Element(W + "pgSz");
                    if (pgsz != null)
                    {
                        string wv = Attr(pgsz, W, "w");
                        if (wv != null) pw = Num(wv, pw);
                    }
                    XElement dg = sect.Element(W + "docGrid");
                    if (dg != null)
                    {
                        string lp = Attr(dg, W, "linePitch");
                        if (!string.IsNullOrEmpty(lp) && (Attr(dg, W, "type") == null || Attr(dg, W, "type") == "lines")) ctx.GridLinePx = Tw(lp);
                    }
                    XElement pgmar = sect.Element(W + "pgMar");
                    if (pgmar != null)
                    {
                        string t;
                        if ((t = Attr(pgmar, W, "left")) != null) ml = Num(t, ml);
                        if ((t = Attr(pgmar, W, "right")) != null) mr = Num(t, mr);
                        if ((t = Attr(pgmar, W, "top")) != null) mt = Num(t, mt);
                        if ((t = Attr(pgmar, W, "bottom")) != null) mb = Num(t, mb);
                    }
                }

                Border page = new Border();
                page.Width = pw * TwipPx;
                // The content box spans to the right edge of the page: Word lets tables extend
                // into the right margin, while paragraphs are constrained to the text column.
                page.Padding = new Thickness(ml * TwipPx, Math.Max(0, mt * TwipPx - 8), 0, Math.Max(0, mb * TwipPx));
                page.Background = Brushes.Transparent;
                page.HorizontalAlignment = HorizontalAlignment.Center;
                page.Margin = new Thickness(0, 14, 0, 30);
                StackPanel flow = new StackPanel();
                page.Child = flow;

                double textColumn = (pw - ml - mr) * TwipPx;
                AddDocxBlocks(flow, body, ctx, false, textColumn);
                return page;
            }
        }

        static void AddDocxBlocks(StackPanel flow, XElement container, DxContext ctx, bool inCell, double maxWidth)
        {
            foreach (XElement el in container.Elements())
            {
                if (el.Name == W + "p")
                {
                    UIElement u = RenderParagraph(el, ctx, inCell, maxWidth);
                    flow.Children.Add(u);
                }
                else if (el.Name == W + "tbl")
                {
                    flow.Children.Add(RenderTable(el, ctx));
                }
                else if (el.Name == W + "sdt")
                {
                    XElement content = el.Element(W + "sdtContent");
                    if (content != null) AddDocxBlocks(flow, content, ctx, inCell, maxWidth);
                }
            }
        }

        static UIElement RenderParagraph(XElement p, DxContext ctx, bool inCell, double maxWidth)
        {
            PProps pp = ctx.DefaultP.Clone();
            XElement pPr = p.Element(W + "pPr");
            PProps inline = ParsePPr(pPr);

            RProps baseR = ctx.DefaultR.Clone();
            string styleId = null;
            if (ctx.DefaultParaStyle != null)
            {
                styleId = ctx.DefaultParaStyle;
            }
            if (inline.StyleId != null) styleId = inline.StyleId;

            if (styleId != null) ApplyParaStyle(ctx, styleId, baseR, pp);
            pp.Apply(inline);

            TextBlock tb = new TextBlock();
            tb.TextWrapping = TextWrapping.Wrap;
            tb.FontFamily = new FontFamily(baseR.Font != null ? baseR.Font : "Microsoft YaHei UI");
            double sizePx = (baseR.SizePt.HasValue ? baseR.SizePt.Value : 10.5) * PtPx;
            tb.FontSize = sizePx;
            if (baseR.Bold == true) tb.FontWeight = FontWeights.Bold;
            if (baseR.Italic == true) tb.FontStyle = FontStyles.Italic;
            Color fc = Fg(ctx.Dark);
            if (baseR.Color != null) fc = ThemeColor(ParseColor(baseR.Color), ctx.Dark);
            tb.Foreground = new SolidColorBrush(fc);
            if (pp.Align.HasValue) tb.TextAlignment = pp.Align.Value;

            double left = pp.IndentLeftPx.HasValue ? pp.IndentLeftPx.Value : 0;
            double first = pp.FirstLinePx.HasValue ? pp.FirstLinePx.Value : 0;
            double before = pp.BeforePx.HasValue ? pp.BeforePx.Value : 0;
            double after = pp.AfterPx.HasValue ? pp.AfterPx.Value : 0;
            if (inCell)
            {
                before = Math.Min(before, 3);
                after = Math.Min(after, 3);
                if (before == 0) before = 0;
            }
            tb.Margin = new Thickness(left + Math.Max(0, first), before, 0, after);
            if (maxWidth > 0)
            {
                tb.Width = Math.Max(20, maxWidth - left - Math.Max(0, first));
            }

            AddInline(tb, p, ctx, baseR);

            if (tb.Inlines.Count == 0)
            {
                tb.Inlines.Add(new Run(" "));
            }
            tb.MinHeight = sizePx * 1.15;
            return tb;
        }

        static void AddInline(TextBlock tb, XElement container, DxContext ctx, RProps baseR)
        {
            foreach (XElement child in container.Elements())
            {
                XName n = child.Name;
                if (n == W + "r") AddRun(tb, child, ctx, baseR);
                else if (n == W + "hyperlink" || n == W + "ins" || n == W + "smartTag" || n == W + "fldSimple" || n == W + "sdtContent")
                    AddInline(tb, child, ctx, baseR);
                else if (n == W + "sdt")
                {
                    XElement c = child.Element(W + "sdtContent");
                    if (c != null) AddInline(tb, c, ctx, baseR);
                }
            }
        }

        static void AddRun(TextBlock tb, XElement r, DxContext ctx, RProps baseR)
        {
            RProps props = baseR.Clone();
            XElement rPr = r.Element(W + "rPr");
            if (rPr != null)
            {
                XElement rs = rPr.Element(W + "rStyle");
                if (rs != null)
                {
                    string id = Attr(rs, W, "val");
                    if (id != null && ctx.Styles.ContainsKey(id))
                    {
                        List<StyleDef> chain = new List<StyleDef>();
                        ResolveStyleChain(ctx, id, chain);
                        foreach (StyleDef d in chain) props.Apply(d.R);
                    }
                }
                props.Apply(ParseRPr(rPr, ctx));
            }

            foreach (XElement child in r.Elements())
            {
                XName n = child.Name;
                if (n == W + "t")
                {
                    Run run = new Run(child.Value);
                    ApplyRunProps(run, props, ctx);
                    tb.Inlines.Add(run);
                }
                else if (n == W + "tab")
                {
                    Run run = new Run("\t");
                    ApplyRunProps(run, props, ctx);
                    tb.Inlines.Add(run);
                }
                else if (n == W + "br" || n == W + "cr")
                {
                    tb.Inlines.Add(new LineBreak());
                }
                else if (n == W + "drawing")
                {
                    Inline inl = BuildDrawing(child, ctx);
                    if (inl != null) tb.Inlines.Add(inl);
                }
                else if (n == W + "sym")
                {
                    string ch = Attr(child, W, "char");
                    int code;
                    if (!string.IsNullOrEmpty(ch) && int.TryParse(ch, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                    {
                        try
                        {
                            Run run = new Run(((char)code).ToString());
                            ApplyRunProps(run, props, ctx);
                            tb.Inlines.Add(run);
                        }
                        catch { }
                    }
                }
            }
        }

        static void ApplyRunProps(Run run, RProps props, DxContext ctx)
        {
            run.FontFamily = new FontFamily(ResolveFont(ctx, props.Font != null ? props.Font : props.LatinFont));
            if (props.SizePt.HasValue) run.FontSize = props.SizePt.Value * PtPx;
            if (props.Bold == true) run.FontWeight = FontWeights.Bold;
            if (props.Italic == true) run.FontStyle = FontStyles.Italic;
            if (props.Underline == true) run.TextDecorations = TextDecorations.Underline;
            Color fc = Fg(ctx.Dark);
            if (props.Color != null) fc = ThemeColor(ParseColor(props.Color), ctx.Dark);
            run.Foreground = new SolidColorBrush(fc);
            if (!string.IsNullOrEmpty(props.Highlight))
            {
                run.Background = new SolidColorBrush(ParseColor(props.Highlight));
            }
        }

        static Inline BuildDrawing(XElement drawing, DxContext ctx)
        {
            XElement container = drawing.Element(WP + "inline");
            if (container == null) container = drawing.Element(WP + "anchor");
            if (container == null) return null;
            XElement extent = container.Element(WP + "extent");
            double w = 0, h = 0;
            if (extent != null)
            {
                w = Emu(AttrNoNs(extent, "cx"));
                h = Emu(AttrNoNs(extent, "cy"));
            }
            XElement blip = container.Descendants(A + "blip").FirstOrDefault();
            if (blip == null) return null;
            string embed = Attr(blip, R, "embed");
            if (embed == null) return null;
            string target;
            if (!ctx.Rels.TryGetValue(embed, out target)) return null;
            string entry = CombinePath("word", target);
            BitmapImage bmp = LoadImageFromZip(ctx.Zip, entry);
            if (bmp == null) return null;
            Image img = new Image();
            img.Source = bmp;
            if (w <= 0 || h <= 0)
            {
                w = bmp.PixelWidth;
                h = bmp.PixelHeight;
            }
            img.Width = w;
            img.Height = h;
            img.Stretch = Stretch.Uniform;
            InlineUIContainer iu = new InlineUIContainer(img);
            return iu;
        }

        class VStart
        {
            public int Row;
            public int Span = 1;
            public Border Cell;
        }

        static UIElement RenderTable(XElement tbl, DxContext ctx)
        {
            List<double> colWidths = new List<double>();
            XElement gridEl = tbl.Element(W + "tblGrid");
            if (gridEl != null)
            {
                foreach (XElement gc in gridEl.Elements(W + "gridCol"))
                {
                    colWidths.Add(Tw(Attr(gc, W, "w")));
                }
            }

            Borders tblBorders = new Borders();
            bool hasBorders = false;
            XElement tblPr = tbl.Element(W + "tblPr");
            if (tblPr != null)
            {
                XElement ts = tblPr.Element(W + "tblStyle");
                if (ts != null)
                {
                    string sid = Attr(ts, W, "val");
                    if (sid != null) ApplyTableStyle(ctx, sid, tblBorders);
                    if (tblBorders.Top.Set || tblBorders.Left.Set || tblBorders.Bottom.Set || tblBorders.Right.Set) hasBorders = true;
                }
                XElement tb = tblPr.Element(W + "tblBorders");
                if (tb != null)
                {
                    tblBorders.Apply(ParseBorders(tb));
                    hasBorders = true;
                }
            }
            double cellPadL = 0, cellPadR = 0;
            XElement tblCellMar = tblPr != null ? tblPr.Element(W + "tblCellMar") : null;
            if (tblCellMar != null)
            {
                XElement l = tblCellMar.Element(W + "left");
                XElement r = tblCellMar.Element(W + "right");
                XElement t = tblCellMar.Element(W + "top");
                XElement b = tblCellMar.Element(W + "bottom");
                if (l != null && Attr(l, W, "w") != null) cellPadL = Tw(Attr(l, W, "w"));
                if (r != null && Attr(r, W, "w") != null) cellPadR = Tw(Attr(r, W, "w"));
            }
            if (cellPadL <= 0) cellPadL = 7;
            if (cellPadR <= 0) cellPadR = 7;

            List<XElement> rows = new List<XElement>(tbl.Elements(W + "tr"));
            int maxCols = colWidths.Count;
            foreach (XElement tr in rows)
            {
                int cnt = 0;
                foreach (XElement tc in tr.Elements(W + "tc"))
                {
                    int span = 1;
                    XElement tcPr = tc.Element(W + "tcPr");
                    XElement gs = tcPr != null ? tcPr.Element(W + "gridSpan") : null;
                    if (gs != null)
                    {
                        int.TryParse(Attr(gs, W, "val"), out span);
                        if (span < 1) span = 1;
                    }
                    cnt += span;
                }
                if (cnt > maxCols) maxCols = cnt;
            }
            if (maxCols < 1) return new StackPanel();
            while (colWidths.Count < maxCols)
            {
                double w = 120;
                if (colWidths.Count > 0) w = colWidths[0];
                colWidths.Add(w);
            }

            Grid grid = new Grid();
            grid.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Background = Brushes.Transparent;
            for (int c = 0; c < maxCols; c++)
            {
                ColumnDefinition cd = new ColumnDefinition();
                cd.Width = colWidths[c] > 0 ? new GridLength(colWidths[c]) : GridLength.Auto;
                grid.ColumnDefinitions.Add(cd);
            }
            for (int r = 0; r < rows.Count; r++)
            {
                RowDefinition rd = new RowDefinition();
                rd.Height = GridLength.Auto;
                XElement trPr = rows[r].Element(W + "trPr");
                XElement trH = trPr != null ? trPr.Element(W + "trHeight") : null;
                if (trH != null)
                {
                    string hv = Attr(trH, W, "val");
                    if (hv != null && Num(hv, 0) > 0) rd.Height = new GridLength(Tw(hv));
                }
                grid.RowDefinitions.Add(rd);
            }

            Dictionary<int, VStart> vMerge = new Dictionary<int, VStart>();

            for (int r = 0; r < rows.Count; r++)
            {
                XElement tr = rows[r];
                int col = 0;
                foreach (XElement tc in tr.Elements(W + "tc"))
                {
                    XElement tcPr = tc.Element(W + "tcPr");
                    int span = 1;
                    if (tcPr != null)
                    {
                        XElement gs = tcPr.Element(W + "gridSpan");
                        if (gs != null)
                        {
                            int.TryParse(Attr(gs, W, "val"), out span);
                            if (span < 1) span = 1;
                        }
                    }
                    XElement vm = tcPr != null ? tcPr.Element(W + "vMerge") : null;
                    bool vContinue = vm != null && (Attr(vm, W, "val") == null || Attr(vm, W, "val") == "continue");
                    bool vRestart = vm != null && Attr(vm, W, "val") == "restart";

                    if (vContinue)
                    {
                        VStart vs;
                        if (vMerge.TryGetValue(col, out vs))
                        {
                            int rs = r - vs.Row + 1;
                            if (rs > vs.Span)
                            {
                                vs.Span = rs;
                                Grid.SetRowSpan(vs.Cell, rs);
                            }
                        }
                        col += span;
                        continue;
                    }

                    Border cell = new Border();
                    cell.Background = Brushes.Transparent;
                    cell.BorderThickness = new Thickness(0);
                    Borders tcB = null;
                    if (tcPr != null)
                    {
                        XElement tcb = tcPr.Element(W + "tcBorders");
                        if (tcb != null) tcB = ParseBorders(tcb);
                        XElement shd = tcPr.Element(W + "shd");
                        if (shd != null)
                        {
                            string fill = Attr(shd, W, "fill");
                            if (!string.IsNullOrEmpty(fill) && fill != "auto" && !fill.Equals("FFFFFF", StringComparison.OrdinalIgnoreCase))
                            {
                                Color c = ParseColor(fill);
                                if (c.A > 0) cell.Background = new SolidColorBrush(ThemeColor(c, ctx.Dark));
                            }
                        }
                    }
                    BSpec leftSpec = (tcB != null && tcB.Left.Set) ? tcB.Left : (col == 0 ? tblBorders.Left : tblBorders.InsideV);
                    BSpec rightSpec = (tcB != null && tcB.Right.Set) ? tcB.Right : (col + span >= maxCols ? tblBorders.Right : tblBorders.InsideV);
                    BSpec topSpec = (tcB != null && tcB.Top.Set) ? tcB.Top : (r == 0 ? tblBorders.Top : tblBorders.InsideH);
                    BSpec bottomSpec = (tcB != null && tcB.Bottom.Set) ? tcB.Bottom : (r == rows.Count - 1 ? tblBorders.Bottom : tblBorders.InsideH);

                    double lt = leftSpec.Set ? leftSpec.Thickness : 0;
                    double rt = rightSpec.Set ? rightSpec.Thickness : 0;
                    double tt = topSpec.Set ? topSpec.Thickness : 0;
                    double bt = bottomSpec.Set ? bottomSpec.Thickness : 0;
                    cell.BorderThickness = new Thickness(lt, tt, rt, bt);
                    Color bc = Color.FromRgb(0x80, 0x80, 0x80);
                    if (leftSpec.Set && leftSpec.Thickness > 0) bc = leftSpec.Color;
                    else if (topSpec.Set && topSpec.Thickness > 0) bc = topSpec.Color;
                    else if (rightSpec.Set && rightSpec.Thickness > 0) bc = rightSpec.Color;
                    else if (bottomSpec.Set && bottomSpec.Thickness > 0) bc = bottomSpec.Color;
                    cell.BorderBrush = new SolidColorBrush(ThemeColor(bc, ctx.Dark));

                    cell.Padding = new Thickness(cellPadL, 0, cellPadR, 0);
                    string vAlign = tcPr != null ? Attr(tcPr.Element(W + "vAlign"), W, "val") : null;
                    if (vAlign == "center") cell.VerticalAlignment = VerticalAlignment.Center;
                    else if (vAlign == "bottom") cell.VerticalAlignment = VerticalAlignment.Bottom;
                    else cell.VerticalAlignment = VerticalAlignment.Top;

                    StackPanel cellPanel = new StackPanel();
                    foreach (XElement p in tc.Elements(W + "p"))
                    {
                        cellPanel.Children.Add(RenderParagraph(p, ctx, true, 0));
                    }
                    cell.Child = cellPanel;

                    Grid.SetRow(cell, r);
                    Grid.SetColumn(cell, col);
                    if (span > 1) Grid.SetColumnSpan(cell, span);
                    grid.Children.Add(cell);

                    if (vRestart)
                    {
                        VStart vs = new VStart();
                        vs.Row = r;
                        vs.Cell = cell;
                        vMerge[col] = vs;
                    }
                    else
                    {
                        vMerge.Remove(col);
                    }
                    col += span;
                }
            }
            grid.Margin = new Thickness(0, 2, 0, 4);
            return grid;
        }

        // ============================================================ XLSX

        class XlFont
        {
            public string Name;
            public double SizePt = 11;
            public bool Bold;
            public bool Italic;
            public string Color;
        }

        class XlXf
        {
            public int FontId;
            public int FillId;
            public string HAlign;
            public string VAlign;
            public bool Wrap;
            public bool DateFmt;
            public string Format;
        }

        class XlStyles
        {
            public List<XlFont> Fonts = new List<XlFont>();
            public List<XlXf> Xfs = new List<XlXf>();
            public List<string> Fills = new List<string>();
            public Dictionary<int, string> NumFmts = new Dictionary<int, string>();
        }

        static XlStyles LoadXlStyles(ZipArchive zip)
        {
            XlStyles st = new XlStyles();
            XDocument doc = LoadEntry(zip, "xl/styles.xml");
            if (doc == null || doc.Root == null)
            {
                st.Fonts.Add(new XlFont());
                st.Xfs.Add(new XlXf());
                return st;
            }
            XElement numFmts = doc.Root.Element(S + "numFmts");
            if (numFmts != null)
            {
                foreach (XElement nf in numFmts.Elements(S + "numFmt"))
                {
                    int id;
                    if (int.TryParse(AttrNoNs(nf, "numFmtId"), out id))
                    {
                        st.NumFmts[id] = AttrNoNs(nf, "formatCode");
                    }
                }
            }
            XElement fontsEl = doc.Root.Element(S + "fonts");
            if (fontsEl != null)
            {
                foreach (XElement f in fontsEl.Elements(S + "font"))
                {
                    XlFont xf = new XlFont();
                    XElement nm = f.Element(S + "name");
                    if (nm != null) xf.Name = AttrNoNs(nm, "val");
                    XElement sz = f.Element(S + "sz");
                    if (sz != null) xf.SizePt = Num(AttrNoNs(sz, "val"), 11);
                    xf.Bold = f.Element(S + "b") != null;
                    xf.Italic = f.Element(S + "i") != null;
                    XElement col = f.Element(S + "color");
                    if (col != null) xf.Color = AttrNoNs(col, "rgb");
                    st.Fonts.Add(xf);
                }
            }
            if (st.Fonts.Count == 0) st.Fonts.Add(new XlFont());
            XElement fillsEl = doc.Root.Element(S + "fills");
            if (fillsEl != null)
            {
                foreach (XElement f in fillsEl.Elements(S + "fill"))
                {
                    string fillColor = null;
                    XElement pf = f.Element(S + "patternFill");
                    if (pf != null && AttrNoNs(pf, "patternType") == "solid")
                    {
                        XElement fg = pf.Element(S + "fgColor");
                        if (fg != null) fillColor = AttrNoNs(fg, "rgb");
                    }
                    st.Fills.Add(fillColor);
                }
            }
            XElement xfsEl = doc.Root.Element(S + "cellXfs");
            if (xfsEl != null)
            {
                foreach (XElement x in xfsEl.Elements(S + "xf"))
                {
                    XlXf xf = new XlXf();
                    int v;
                    if (int.TryParse(AttrNoNs(x, "fontId"), out v)) xf.FontId = v;
                    if (int.TryParse(AttrNoNs(x, "fillId"), out v)) xf.FillId = v;
                    int numFmtId = 0;
                    if (int.TryParse(AttrNoNs(x, "numFmtId"), out numFmtId))
                    {
                        string code;
                        if (st.NumFmts.TryGetValue(numFmtId, out code))
                        {
                            xf.Format = code;
                            xf.DateFmt = code.IndexOf('y') >= 0 || code.IndexOf('d') >= 0 || code.IndexOf('m') >= 0 && code.IndexOf('h') >= 0;
                        }
                        else if ((numFmtId >= 14 && numFmtId <= 22) || (numFmtId >= 45 && numFmtId <= 47))
                        {
                            xf.DateFmt = true;
                        }
                    }
                    XElement al = x.Element(S + "alignment");
                    if (al != null)
                    {
                        xf.HAlign = AttrNoNs(al, "horizontal");
                        xf.VAlign = AttrNoNs(al, "vertical");
                        string w = AttrNoNs(al, "wrapText");
                        xf.Wrap = w == "1" || w == "true";
                    }
                    st.Xfs.Add(xf);
                }
            }
            if (st.Xfs.Count == 0) st.Xfs.Add(new XlXf());
            return st;
        }

        static string FormatXlValue(string raw, XlXf xf, bool isNumber)
        {
            if (!isNumber || string.IsNullOrEmpty(raw)) return raw;
            double d = Num(raw, double.NaN);
            if (double.IsNaN(d)) return raw;
            if (xf != null && xf.DateFmt)
            {
                try
                {
                    DateTime dt = DateTime.FromOADate(d);
                    return dt.TimeOfDay.TotalSeconds < 1 ? dt.ToString("yyyy-MM-dd") : dt.ToString("yyyy-MM-dd HH:mm");
                }
                catch { }
            }
            if (xf != null && !string.IsNullOrEmpty(xf.Format))
            {
                string fmt = xf.Format;
                if (fmt.IndexOf('%') >= 0)
                {
                    int dec = 0;
                    int dot = fmt.IndexOf('.');
                    if (dot >= 0)
                    {
                        for (int i = dot + 1; i < fmt.Length; i++)
                        {
                            if (fmt[i] == '0') dec++; else break;
                        }
                    }
                    return (d * 100).ToString("F" + dec, CultureInfo.InvariantCulture) + "%";
                }
                if (fmt.IndexOf("0.00") >= 0) return d.ToString("F2", CultureInfo.InvariantCulture);
                if (fmt.IndexOf("0.0") >= 0) return d.ToString("F1", CultureInfo.InvariantCulture);
                if (fmt.IndexOf("#,##0") >= 0) return d.ToString("N0", CultureInfo.InvariantCulture);
            }
            return raw;
        }

        static UIElement BuildXlsx(string path, bool dark)
        {
            using (ZipArchive zip = OpenZip(path))
            {
                XDocument wb = LoadEntry(zip, "xl/workbook.xml");
                if (wb == null || wb.Root == null) return Notice("工作簿内容缺失。", dark);
                XNamespace xns = wb.Root.Name.Namespace;
                Dictionary<string, string> wrels = LoadRels(zip, "xl/workbook.xml");
                string sheetEntry = null;
                XElement sheetsEl = wb.Root.Element(xns + "sheets");
                if (sheetsEl != null)
                {
                    foreach (XElement sh in sheetsEl.Elements(xns + "sheet"))
                    {
                        string rid = Attr(sh, R, "id");
                        string target;
                        if (rid != null && wrels.TryGetValue(rid, out target))
                        {
                            sheetEntry = CombinePath("xl", target);
                            break;
                        }
                    }
                }
                if (sheetEntry == null) sheetEntry = "xl/worksheets/sheet1.xml";
                XDocument sheet = LoadEntry(zip, sheetEntry);
                if (sheet == null || sheet.Root == null) return Notice("工作表内容缺失。", dark);

                XlStyles styles = LoadXlStyles(zip);
                List<string> shared = new List<string>();
                XDocument sharedDoc = LoadEntry(zip, "xl/sharedStrings.xml");
                if (sharedDoc != null && sharedDoc.Root != null)
                {
                    XNamespace ns = sharedDoc.Root.Name.Namespace;
                    foreach (XElement si in sharedDoc.Root.Elements(ns + "si"))
                    {
                        StringBuilder sb = new StringBuilder();
                        foreach (XElement t in si.Descendants(ns + "t")) sb.Append(t.Value);
                        shared.Add(sb.ToString());
                    }
                }

                XNamespace s = sheet.Root.Name.Namespace;
                // column widths
                Dictionary<int, double> colWidths = new Dictionary<int, double>();
                double defaultWidth = 8.43;
                XElement colsEl = sheet.Root.Element(s + "cols");
                if (colsEl != null)
                {
                    foreach (XElement c in colsEl.Elements(s + "col"))
                    {
                        int mn, mx;
                        if (int.TryParse(AttrNoNs(c, "min"), out mn) && int.TryParse(AttrNoNs(c, "max"), out mx))
                        {
                            double w = Num(AttrNoNs(c, "width"), defaultWidth);
                            for (int i = mn; i <= Math.Min(mx, 60); i++) colWidths[i] = w;
                        }
                    }
                }
                Dictionary<int, double> rowHeights = new Dictionary<int, double>();
                Dictionary<long, XElement> cellEls = new Dictionary<long, XElement>();
                int maxRow = 0, maxCol = 0;
                XElement sheetData = sheet.Root.Element(s + "sheetData");
                if (sheetData == null) return Notice("工作表内容缺失。", dark);
                foreach (XElement row in sheetData.Elements(s + "row"))
                {
                    int rowIdx;
                    if (!int.TryParse(AttrNoNs(row, "r"), out rowIdx)) rowIdx = maxRow + 1;
                    if (rowIdx > 500) break;
                    string ht = AttrNoNs(row, "ht");
                    if (ht != null) rowHeights[rowIdx] = Num(ht, 15);
                    foreach (XElement c in row.Elements(s + "c"))
                    {
                        string r = AttrNoNs(c, "r");
                        int col = ColumnIndex(r);
                        if (col < 0) continue;
                        if (col > 26) continue;
                        long key = (long)rowIdx * 1000 + col;
                        cellEls[key] = c;
                        if (rowIdx > maxRow) maxRow = rowIdx;
                        if (col + 1 > maxCol) maxCol = col + 1;
                    }
                }
                if (maxRow == 0 || maxCol == 0) return Notice("（空工作表）", dark);

                // merged cells
                Dictionary<long, XElement> mergeStart = new Dictionary<long, XElement>();
                HashSet<long> mergedHidden = new HashSet<long>();
                XElement merges = sheet.Root.Element(s + "mergeCells");
                if (merges != null)
                {
                    foreach (XElement m in merges.Elements(s + "mergeCell"))
                    {
                        string rng = AttrNoNs(m, "ref");
                        if (string.IsNullOrEmpty(rng)) continue;
                        int colon = rng.IndexOf(':');
                        if (colon <= 0) continue;
                        string a1 = rng.Substring(0, colon);
                        string b1 = rng.Substring(colon + 1);
                        int c1 = ColumnIndex(a1), r1 = RowIndex(a1);
                        int c2 = ColumnIndex(b1), r2 = RowIndex(b1);
                        if (c1 < 0 || r1 <= 0 || c2 < 0 || r2 <= 0) continue;
                        mergeStart[(long)r1 * 1000 + c1] = null;
                        for (int rr = r1; rr <= r2; rr++)
                        {
                            for (int cc = c1; cc <= c2; cc++)
                            {
                                if (rr == r1 && cc == c1) continue;
                                mergedHidden.Add((long)rr * 1000 + cc);
                            }
                        }
                    }
                }

                Grid grid = new Grid();
                grid.HorizontalAlignment = HorizontalAlignment.Left;
                grid.Background = Brushes.Transparent;
                grid.Margin = new Thickness(12);
                double totalW = 24;
                for (int c = 0; c < maxCol; c++)
                {
                    double w;
                    if (!colWidths.TryGetValue(c + 1, out w)) w = defaultWidth;
                    totalW += Math.Round(w * 7.0 + 5);
                }
                grid.Width = totalW;
                for (int c = 0; c < maxCol; c++)
                {
                    ColumnDefinition cd = new ColumnDefinition();
                    double w;
                    if (!colWidths.TryGetValue(c + 1, out w)) w = defaultWidth;
                    cd.Width = new GridLength(Math.Round(w * 7.0 + 5));
                    grid.ColumnDefinitions.Add(cd);
                }
                for (int r = 1; r <= maxRow; r++)
                {
                    RowDefinition rd = new RowDefinition();
                    double h;
                    if (rowHeights.TryGetValue(r, out h)) rd.Height = new GridLength(h * PtPx);
                    else rd.Height = GridLength.Auto;
                    grid.RowDefinitions.Add(rd);
                }

                for (int r = 1; r <= maxRow; r++)
                {
                    for (int c = 0; c < maxCol; c++)
                    {
                        long key = (long)r * 1000 + c;
                        if (mergedHidden.Contains(key)) continue;
                        XElement cel;
                        cellEls.TryGetValue(key, out cel);
                        XlXf xf = null;
                        int styleIdx = 0;
                        if (cel != null)
                        {
                            int.TryParse(AttrNoNs(cel, "s"), out styleIdx);
                        }
                        if (styleIdx >= 0 && styleIdx < styles.Xfs.Count) xf = styles.Xfs[styleIdx];
                        if (xf == null) xf = styles.Xfs[0];

                        string text = "";
                        bool isNum = false;
                        if (cel != null)
                        {
                            string t = AttrNoNs(cel, "t");
                            XElement v = cel.Element(s + "v");
                            if (t == "s")
                            {
                                int idx;
                                if (v != null && int.TryParse(v.Value, out idx) && idx >= 0 && idx < shared.Count) text = shared[idx];
                            }
                            else if (t == "inlineStr")
                            {
                                XElement isEl = cel.Element(s + "is");
                                if (isEl != null)
                                {
                                    StringBuilder sb = new StringBuilder();
                                    foreach (XElement tt in isEl.Descendants(s + "t")) sb.Append(tt.Value);
                                    text = sb.ToString();
                                }
                            }
                            else if (v != null)
                            {
                                text = v.Value;
                                isNum = true;
                            }
                        }
                        text = FormatXlValue(text, xf, isNum);

                        Border cell = new Border();
                        cell.Padding = new Thickness(5, 1, 5, 1);
                        cell.BorderBrush = new SolidColorBrush(ThemeColor(Color.FromArgb(90, 128, 128, 128), dark));
                        cell.BorderThickness = new Thickness(0.5);
                        cell.Background = Brushes.Transparent;
                        if (xf.FillId >= 0 && xf.FillId < styles.Fills.Count && styles.Fills[xf.FillId] != null)
                        {
                            Color fc2 = ParseColor(styles.Fills[xf.FillId]);
                            if (fc2.A > 0 && !(fc2.R == 255 && fc2.G == 255 && fc2.B == 255))
                                cell.Background = new SolidColorBrush(ThemeColor(fc2, dark));
                        }

                        XlFont font = styles.Fonts.Count > 0 ? styles.Fonts[Math.Max(0, Math.Min(styles.Fonts.Count - 1, xf.FontId))] : new XlFont();
                        TextBlock tb = new TextBlock();
                        tb.Text = text;
                        tb.FontFamily = new FontFamily(font.Name != null ? font.Name : "Microsoft YaHei UI");
                        tb.FontSize = font.SizePt * PtPx;
                        if (font.Bold) tb.FontWeight = FontWeights.Bold;
                        if (font.Italic) tb.FontStyle = FontStyles.Italic;
                        Color fc = Fg(dark);
                        if (font.Color != null)
                        {
                            Color pc = ParseColor(font.Color);
                            if (pc.A > 0) fc = ThemeColor(pc, dark);
                        }
                        tb.Foreground = new SolidColorBrush(fc);
                        if (xf.Wrap) tb.TextWrapping = TextWrapping.Wrap;
                        else tb.TextWrapping = TextWrapping.NoWrap;

                        if (xf.HAlign == "center") tb.TextAlignment = TextAlignment.Center;
                        else if (xf.HAlign == "right") tb.TextAlignment = TextAlignment.Right;
                        else if (xf.HAlign == "left") tb.TextAlignment = TextAlignment.Left;
                        else if (isNum) tb.TextAlignment = TextAlignment.Right;
                        else tb.TextAlignment = TextAlignment.Left;

                        if (xf.VAlign == "center") cell.VerticalAlignment = VerticalAlignment.Center;
                        else if (xf.VAlign == "bottom") cell.VerticalAlignment = VerticalAlignment.Bottom;
                        else cell.VerticalAlignment = VerticalAlignment.Top;

                        cell.Child = tb;

                        int colSpan = 1, rowSpan = 1;
                        if (merges != null)
                        {
                            foreach (XElement m in merges.Elements(s + "mergeCell"))
                            {
                                string rng2 = AttrNoNs(m, "ref");
                                if (string.IsNullOrEmpty(rng2)) continue;
                                int colon = rng2.IndexOf(':');
                                if (colon <= 0) continue;
                                int c1 = ColumnIndex(rng2.Substring(0, colon)), r1 = RowIndex(rng2.Substring(0, colon));
                                int c2 = ColumnIndex(rng2.Substring(colon + 1)), r2 = RowIndex(rng2.Substring(colon + 1));
                                if (c1 == c && r1 == r)
                                {
                                    colSpan = c2 - c1 + 1;
                                    rowSpan = r2 - r1 + 1;
                                    break;
                                }
                            }
                        }

                        Grid.SetRow(cell, r - 1);
                        Grid.SetColumn(cell, c);
                        if (colSpan > 1) Grid.SetColumnSpan(cell, colSpan);
                        if (rowSpan > 1) Grid.SetRowSpan(cell, rowSpan);
                        grid.Children.Add(cell);
                    }
                }
                return grid;
            }
        }

        static int ColumnIndex(string cellRef)
        {
            if (string.IsNullOrEmpty(cellRef)) return -1;
            int col = 0;
            foreach (char ch in cellRef)
            {
                if (ch >= 'A' && ch <= 'Z') col = col * 26 + (ch - 'A' + 1);
                else if (ch >= 'a' && ch <= 'z') col = col * 26 + (ch - 'a' + 1);
                else break;
            }
            return col - 1;
        }

        static int RowIndex(string cellRef)
        {
            if (string.IsNullOrEmpty(cellRef)) return 0;
            int i = 0;
            while (i < cellRef.Length && !char.IsDigit(cellRef[i])) i++;
            int n;
            if (i < cellRef.Length && int.TryParse(cellRef.Substring(i), out n)) return n;
            return 0;
        }

        // ============================================================ PPTX

        class PptStyle
        {
            public double? SizePt;
            public string Align;
            public string Bullet;   // null = default, "" = none, other = char
            public void Apply(PptStyle o)
            {
                if (o == null) return;
                if (o.SizePt.HasValue) SizePt = o.SizePt;
                if (o.Align != null) Align = o.Align;
                if (o.Bullet != null) Bullet = o.Bullet;
            }
        }

        class PptPlaceholder
        {
            public string Type;
            public string Idx;
            public XElement Xfrm;
        }

        class PptLayoutInfo
        {
            public List<PptPlaceholder> Placeholders = new List<PptPlaceholder>();
            public Dictionary<string, PptStyle> LvlStyles = new Dictionary<string, PptStyle>();
        }

        static string AlignCode(string code)
        {
            if (code == "ctr") return "ctr";
            if (code == "r") return "r";
            if (code == "just" || code == "dist") return "just";
            if (code == "l") return "l";
            return null;
        }

        static PptStyle ParsePptLvlStyle(XElement lvl)
        {
            PptStyle st = new PptStyle();
            if (lvl == null) return st;
            string al = AlignCode(AttrNoNs(lvl, "algn"));
            if (al != null) st.Align = al;
            if (lvl.Element(A + "buNone") != null) st.Bullet = "";
            else
            {
                XElement buChar = lvl.Element(A + "buChar");
                if (buChar != null) st.Bullet = AttrNoNs(buChar, "char");
            }
            XElement def = lvl.Element(A + "defRPr");
            if (def != null)
            {
                string sz = AttrNoNs(def, "sz");
                if (sz != null) st.SizePt = Num(sz, 0) / 100.0;
            }
            return st;
        }

        static PptStyle ParsePlaceholderStyle(XElement sp)
        {
            // best-effort: defRPr / lstStyle lvl1 → pPr algn / buNone (inherited up the chain)
            PptStyle st = new PptStyle();
            if (sp == null) return st;
            XElement txBody = sp.Element(P + "txBody");
            if (txBody == null) txBody = sp.Element(A + "txBody");
            if (txBody == null) return st;
            XElement lst = txBody.Element(A + "lstStyle");
            if (lst != null)
            {
                XElement lvl = lst.Element(A + "lvl1pPr");
                if (lvl != null) st.Apply(ParsePptLvlStyle(lvl));
            }
            XElement bodyPr = txBody.Element(A + "bodyPr");
            return st;
        }

        static void LoadPptPlaceholders(ZipArchive zip, string partPath, PptLayoutInfo info)
        {
            if (string.IsNullOrEmpty(partPath)) return;
            XDocument doc = LoadEntry(zip, partPath);
            if (doc == null || doc.Root == null) return;
            XElement tree = doc.Root.Element(P + "cSld");
            if (tree == null) return;
            XElement spTree = tree.Element(P + "spTree");
            if (spTree == null) return;
            foreach (XElement sp in spTree.Elements(P + "sp"))
            {
                XElement nv = sp.Element(P + "nvSpPr");
                if (nv == null) continue;
                XElement nvPr = nv.Element(P + "nvPr");
                if (nvPr == null) continue;
                XElement ph = nvPr.Element(P + "ph");
                if (ph == null) continue;
                PptPlaceholder p = new PptPlaceholder();
                p.Type = AttrNoNs(ph, "type");
                p.Idx = AttrNoNs(ph, "idx");
                if (p.Idx == null) p.Idx = "0";
                XElement spPr = sp.Element(P + "spPr");
                p.Xfrm = spPr != null ? spPr.Element(A + "xfrm") : null;
                info.Placeholders.Add(p);
                PptStyle st = ParsePlaceholderStyle(sp);
                if (st.SizePt.HasValue || st.Align != null || st.Bullet != null)
                {
                    string key = (p.Idx != null ? p.Idx : "0") + "|" + (p.Type != null ? p.Type : "");
                    info.LvlStyles[key] = st;
                }
            }
        }

        static string ResolvePptRel(ZipArchive zip, string slidePath, string typeSuffix)
        {
            Dictionary<string, string> rels = LoadRels(zip, slidePath);
            return null;
        }

        static XElement SlidePlaceholderXfrm(ZipArchive zip, string entry, PptPlaceholder ph)
        {
            XElement layoutXfrm = null;
            // slide rels → layout
            string dir = DirOf(entry);
            string relsPath = (dir.Length > 0 ? dir + "/" : "") + "_rels/" + FileOf(entry) + ".rels";
            XDocument rels = LoadEntry(zip, relsPath);
            string layoutPath = null;
            if (rels != null && rels.Root != null)
            {
                foreach (XElement rel in rels.Root.Elements())
                {
                    string type = AttrNoNs(rel, "Type");
                    string target = AttrNoNs(rel, "Target");
                    if (type != null && type.EndsWith("/slideLayout") && target != null)
                    {
                        layoutPath = CombinePath(dir, target);
                        break;
                    }
                }
            }
            PptPlaceholder matched = null;
            PptLayoutInfo info = new PptLayoutInfo();
            if (layoutPath != null)
            {
                LoadPptPlaceholders(zip, layoutPath, info);
                foreach (PptPlaceholder lp in info.Placeholders)
                {
                    if ((lp.Idx == ph.Idx && ph.Idx != null) || (lp.Type == ph.Type && lp.Type != null))
                    {
                        matched = lp;
                        break;
                    }
                }
                if (matched != null) layoutXfrm = matched.Xfrm;
            }
            if (layoutXfrm != null) return layoutXfrm;
            // fall back to master
            PptLayoutInfo master = new PptLayoutInfo();
            if (layoutPath != null)
            {
                string ldir = DirOf(layoutPath);
                string lrels = (ldir.Length > 0 ? ldir + "/" : "") + "_rels/" + FileOf(layoutPath) + ".rels";
                XDocument lr = LoadEntry(zip, lrels);
                string masterPath = null;
                if (lr != null && lr.Root != null)
                {
                    foreach (XElement rel in lr.Root.Elements())
                    {
                        string type = AttrNoNs(rel, "Type");
                        string target = AttrNoNs(rel, "Target");
                        if (type != null && type.EndsWith("/slideMaster") && target != null)
                        {
                            masterPath = CombinePath(ldir, target);
                            break;
                        }
                    }
                }
                if (masterPath != null)
                {
                    LoadPptPlaceholders(zip, masterPath, master);
                    foreach (PptPlaceholder mp in master.Placeholders)
                    {
                        if ((mp.Type == ph.Type && ph.Type != null))
                        {
                            if (mp.Xfrm != null) return mp.Xfrm;
                            break;
                        }
                    }
                }
            }
            return null;
        }

        static PptStyle PlaceholderBaseStyle(ZipArchive zip, string slidePath, string type, string idx,
            bool dark, Dictionary<string, string> slideRels)
        {
            PptStyle st = new PptStyle();
            st.SizePt = 18;
            st.Align = "l";
            // master txStyles
            string layoutPath = null;
            foreach (string v in slideRels.Values)
            {
                if (!string.IsNullOrEmpty(v) && v.EndsWith(".xml") && v.IndexOf("slideLayout", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    layoutPath = v;
                    break;
                }
            }
            string masterPath = FindSlideMaster(zip, layoutPath);
            if (masterPath != null)
            {
                XDocument m = LoadEntry(zip, masterPath);
                if (m != null && m.Root != null)
                {
                    XElement txStyles = m.Root.Element(P + "txStyles");
                    if (txStyles != null)
                    {
                        string styleName = "otherStyle";
                        if (type == "title" || type == "ctrTitle") styleName = "titleStyle";
                        else if (type == "body" || type == "subTitle" || type == "obj" || type == "tbl" || type == "chart" || type == "pic" || type == "media" || type == "clipArt" || type == "dgm") styleName = "bodyStyle";
                        XElement styleEl = txStyles.Element(P + styleName);
                        if (styleEl != null)
                        {
                            XElement lvl = styleEl.Element(A + "lvl1pPr");
                            if (lvl != null) st.Apply(ParsePptLvlStyle(lvl));
                        }
                    }
                }
            }
            if (type == "title" || type == "ctrTitle")
            {
                if (st.Align == null) st.Align = "ctr";
            }
            return st;
        }

        static string FindSlideMaster(ZipArchive zip, string layoutPath)
        {
            if (layoutPath == null) return null;
            string d = DirOf(layoutPath);
            XDocument rels = LoadEntry(zip, (d.Length > 0 ? d + "/" : "") + "_rels/" + FileOf(layoutPath) + ".rels");
            if (rels == null || rels.Root == null) return null;
            foreach (XElement rel in rels.Root.Elements())
            {
                string type = AttrNoNs(rel, "Type");
                string target = AttrNoNs(rel, "Target");
                if (type != null && type.EndsWith("/slideMaster") && target != null)
                    return CombinePath(d, target);
            }
            return null;
        }

        class PptCtx
        {
            public ZipArchive Zip;
            public bool Dark;
            public double Scale;
            public double FontScale;
            public Dictionary<string, string> SlideRels;
            public PptLayoutInfo Layout = new PptLayoutInfo();
            public PptStyle TitleStyle = new PptStyle();
            public PptStyle BodyStyle = new PptStyle();
            public PptStyle OtherStyle = new PptStyle();
        }

    internal sealed class SlidePaginator : DocumentPaginator
    {
        readonly List<Canvas> slides;
        Size pageSize;

        public SlidePaginator(List<Canvas> slides, Size pageSize)
        {
            this.slides = slides ?? new List<Canvas>();
            this.pageSize = pageSize;
        }

        public override bool IsPageCountValid { get { return true; } }
        public override int PageCount { get { return slides.Count; } }
        public override Size PageSize
        {
            get { return pageSize; }
            set { pageSize = value; }
        }
        public override IDocumentPaginatorSource Source { get { return null; } }

        public override DocumentPage GetPage(int pageNumber)
        {
            if (pageNumber < 0 || pageNumber >= slides.Count) return null;
            Canvas c = slides[pageNumber];
            c.Measure(pageSize);
            c.Arrange(new Rect(new Point(0, 0), pageSize));
            c.UpdateLayout();
            return new DocumentPage(c, pageSize, new Rect(new Point(0, 0), pageSize), new Rect(new Point(0, 0), pageSize));
        }
    }
        static UIElement BuildPptx(string path, bool dark)
        {
            using (ZipArchive zip = OpenZip(path))
            {
                XDocument pres = LoadEntry(zip, "ppt/presentation.xml");
                if (pres == null || pres.Root == null) return Notice("演示文稿内容缺失。", dark);
                double cx = 9144000, cy = 6858000;
                XElement sldSz = pres.Root.Element(P + "sldSz");
                if (sldSz != null)
                {
                    cx = Num(AttrNoNs(sldSz, "cx"), cx);
                    cy = Num(AttrNoNs(sldSz, "cy"), cy);
                }
                double slideWpx = 800;
                double scale = slideWpx / cx;
                double slideHpx = cy * scale;

                Dictionary<string, string> prels = LoadRels(zip, "ppt/presentation.xml");
                List<string> slideEntries = new List<string>();
                XElement sldIdLst = pres.Root.Element(P + "sldIdLst");
                if (sldIdLst != null)
                {
                    foreach (XElement si in sldIdLst.Elements(P + "sldId"))
                    {
                        string rid = Attr(si, R, "id");
                        string target;
                        if (rid != null && prels.TryGetValue(rid, out target))
                        {
                            slideEntries.Add(CombinePath("ppt", target));
                        }
                    }
                }
                if (slideEntries.Count == 0)
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string n = e.FullName;
                        if (n.StartsWith("ppt/slides/slide") && n.EndsWith(".xml")) slideEntries.Add(n);
                    }
                    slideEntries.Sort(delegate(string a, string b) { return SlideNumber(a).CompareTo(SlideNumber(b)); });
                }
                if (slideEntries.Count == 0) return Notice("幻灯片内容缺失。", dark);

                List<Canvas> slides = new List<Canvas>();
                for (int i = 0; i < slideEntries.Count; i++)
                {
                    PptCtx pc = new PptCtx();
                    pc.Zip = zip;
                    pc.Dark = dark;
                    pc.Scale = scale;
                    pc.FontScale = scale / EmuPx;
                    pc.SlideRels = LoadRels(zip, slideEntries[i]);
                    LoadSlideRelLayout(zip, slideEntries[i], pc);
                    Canvas canvas = new Canvas();
                    canvas.Width = slideWpx;
                    canvas.Height = slideHpx;
                    canvas.Background = Brushes.Transparent;
                    canvas.ClipToBounds = true;
                    RenderSlide(zip, slideEntries[i], canvas, pc);

                    slides.Add(canvas);
                }
                return new OfficePageViewer(new SlidePaginator(slides, new Size(slideWpx, slideHpx)), slideWpx, slideHpx);
            }
        }

        static void LoadSlideRelLayout(ZipArchive zip, string slidePath, PptCtx pc)
        {
            string dir = DirOf(slidePath);
            string relsPath = (dir.Length > 0 ? dir + "/" : "") + "_rels/" + FileOf(slidePath) + ".rels";
            XDocument rels = LoadEntry(zip, relsPath);
            string layoutPath = null;
            if (rels != null && rels.Root != null)
            {
                foreach (XElement rel in rels.Root.Elements())
                {
                    string type = AttrNoNs(rel, "Type");
                    string target = AttrNoNs(rel, "Target");
                    if (type != null && type.EndsWith("/slideLayout") && target != null)
                    {
                        layoutPath = CombinePath(dir, target);
                        break;
                    }
                }
            }
            string masterPath = null;
            if (layoutPath != null)
            {
                LoadPptPlaceholders(zip, layoutPath, pc.Layout);
                masterPath = FindSlideMaster(zip, layoutPath);
            }
            if (masterPath != null)
            {
                XDocument m = LoadEntry(zip, masterPath);
                if (m != null && m.Root != null)
                {
                    XElement txStyles = m.Root.Element(P + "txStyles");
                    if (txStyles != null)
                    {
                        XElement ts = txStyles.Element(P + "titleStyle");
                        if (ts != null)
                        {
                            XElement lvl = ts.Element(A + "lvl1pPr");
                            if (lvl != null) pc.TitleStyle.Apply(ParsePptLvlStyle(lvl));
                        }
                        XElement bs = txStyles.Element(P + "bodyStyle");
                        if (bs != null)
                        {
                            XElement lvl = bs.Element(A + "lvl1pPr");
                            if (lvl != null) pc.BodyStyle.Apply(ParsePptLvlStyle(lvl));
                        }
                        XElement os = txStyles.Element(P + "otherStyle");
                        if (os != null)
                        {
                            XElement lvl = os.Element(A + "lvl1pPr");
                            if (lvl != null) pc.OtherStyle.Apply(ParsePptLvlStyle(lvl));
                        }
                    }
                }
            }
        }

        static void RenderSlide(ZipArchive zip, string slidePath, Canvas canvas, PptCtx pc)
        {
            XDocument doc = LoadEntry(zip, slidePath);
            if (doc == null || doc.Root == null) return;
            XElement cSld = doc.Root.Element(P + "cSld");
            if (cSld == null) return;
            XElement spTree = cSld.Element(P + "spTree");
            if (spTree == null) return;

            foreach (XElement el in spTree.Elements())
            {
                if (el.Name == P + "sp") RenderSp(el, canvas, pc, null);
                else if (el.Name == P + "pic") RenderPic(el, canvas, pc);
                else if (el.Name == P + "graphicFrame") RenderGraphicFrame(el, canvas, pc);
            }
        }

        static XElement ShapeXfrm(XElement el)
        {
            XElement spPr = el.Element(P + "spPr");
            if (spPr != null)
            {
                XElement xf = spPr.Element(A + "xfrm");
                if (xf != null) return xf;
            }
            spPr = el.Element(P + "grpSpPr");
            if (spPr != null)
            {
                XElement xf = spPr.Element(A + "xfrm");
                if (xf != null) return xf;
            }
            return null;
        }

        static XElement FindPlaceholderXfrm(ZipArchive zip, PptCtx pc, PptPlaceholder ph)
        {
            XElement found = null;
            foreach (PptPlaceholder lp in pc.Layout.Placeholders)
            {
                if (lp.Xfrm == null) continue;
                if ((ph.Idx != null && lp.Idx == ph.Idx) || (ph.Type != null && lp.Type == ph.Type))
                {
                    found = lp.Xfrm;
                    if (ph.Idx != null && lp.Idx == ph.Idx) break;
                }
            }
            return found;
        }

        static void RenderSp(XElement sp, Canvas canvas, PptCtx pc, string forcedType)
        {
            XElement nvSpPr = sp.Element(P + "nvSpPr");
            XElement nvPr = nvSpPr != null ? nvSpPr.Element(P + "nvPr") : null;
            XElement phEl = nvPr != null ? nvPr.Element(P + "ph") : null;
            PptPlaceholder ph = null;
            if (phEl != null)
            {
                ph = new PptPlaceholder();
                ph.Type = AttrNoNs(phEl, "type");
                if (ph.Type == null) ph.Type = "obj";
                ph.Idx = AttrNoNs(phEl, "idx");
                if (ph.Idx == null) ph.Idx = "0";
            }
            string type = forcedType != null ? forcedType : (ph != null ? ph.Type : "other");

            XElement xfrm = ShapeXfrm(sp);
            if (xfrm == null && ph != null)
            {
                xfrm = FindPlaceholderXfrm(pc.Zip, pc, ph);
                if (xfrm == null)
                {
                    // try layout placeholders of same type
                }
            }
            double x = 0, y = 0, w = 0, h = 0;
            if (xfrm != null)
            {
                XElement off = xfrm.Element(A + "off");
                XElement ext = xfrm.Element(A + "ext");
                if (off != null)
                {
                    x = Num(AttrNoNs(off, "x"), 0);
                    y = Num(AttrNoNs(off, "y"), 0);
                }
                if (ext != null)
                {
                    w = Num(AttrNoNs(ext, "cx"), 0);
                    h = Num(AttrNoNs(ext, "cy"), 0);
                }
            }
            if (w <= 0) w = 6000000;
            if (h <= 0) h = 1000000;

            XElement txBody = sp.Element(P + "txBody");
            if (txBody == null) return;

            PptStyle baseStyle = new PptStyle();
            if (type == "title" || type == "ctrTitle")
            {
                baseStyle.SizePt = 44;
                baseStyle.Align = "ctr";
                baseStyle.Apply(pc.TitleStyle);
            }
            else if (type == "body" || type == "subTitle" || type == "obj" || type == "tbl" || type == "chart" || type == "pic")
            {
                baseStyle.SizePt = 32;
                baseStyle.Align = "l";
                baseStyle.Apply(pc.BodyStyle);
            }
            else
            {
                baseStyle.SizePt = 18;
                baseStyle.Align = "l";
                baseStyle.Apply(pc.OtherStyle);
            }
            // layout placeholder style overrides
            if (ph != null)
            {
                string key = (ph.Idx ?? "0") + "|" + (ph.Type ?? "");
                PptStyle ls;
                if (pc.Layout.LvlStyles.TryGetValue(key, out ls)) baseStyle.Apply(ls);
            }

            StackPanel sp2 = new StackPanel();
            sp2.Background = Brushes.Transparent;

            foreach (XElement para in txBody.Elements(A + "p"))
            {
                AddPptParagraph(sp2, para, pc, baseStyle);
            }

            Grid host = new Grid();
            host.Width = Math.Max(1, w * pc.Scale);
            host.Height = Math.Max(1, h * pc.Scale * 1.1);
            host.Background = Brushes.Transparent;
            Grid.SetRow(new StackPanel(), 0);
            host.Children.Add(sp2);
            Canvas.SetLeft(host, x * pc.Scale);
            Canvas.SetTop(host, y * pc.Scale);
            canvas.Children.Add(host);
        }

        static void AddPptParagraph(StackPanel panel, XElement para, PptCtx pc, PptStyle baseStyle)
        {
            PptStyle st = new PptStyle();
            st.Apply(baseStyle);
            XElement pPr = para.Element(A + "pPr");
            string lvl = "1";
            if (pPr != null)
            {
                string al = AttrNoNs(pPr, "algn");
                string ac = AlignCode(al);
                if (ac != null) st.Align = ac;
                string lv = AttrNoNs(pPr, "lvl");
                if (lv != null) lvl = lv;
            }

            TextBlock tb = new TextBlock();
            tb.TextWrapping = TextWrapping.Wrap;
            tb.FontFamily = Theme.UiFont;
            double szpt = st.SizePt.HasValue ? st.SizePt.Value : 18;
            tb.FontSize = Math.Max(6, szpt * PtPx * pc.FontScale);
            tb.Foreground = new SolidColorBrush(Fg(pc.Dark));
            tb.Margin = new Thickness(0, 0, 0, Math.Max(2, tb.FontSize * 0.25));
            if (st.Align == "ctr") tb.TextAlignment = TextAlignment.Center;
            else if (st.Align == "r") tb.TextAlignment = TextAlignment.Right;
            else if (st.Align == "just") tb.TextAlignment = TextAlignment.Justify;
            else tb.TextAlignment = TextAlignment.Left;

            if (st.Bullet != null && st.Bullet.Length > 0)
            {
                bool first = true;
                foreach (XElement child in para.Elements())
                {
                    if (child.Name == A + "r")
                    {
                        string txt = "";
                        XElement t = child.Element(A + "t");
                        if (t != null) txt = t.Value;
                        if (first && txt.Length > 0)
                        {
                            Run prefix = new Run(st.Bullet + " ");
                            prefix.FontSize = tb.FontSize;
                            prefix.Foreground = tb.Foreground;
                            tb.Inlines.Add(prefix);
                            first = false;
                        }
                        AddPptRun(tb, child, pc, st);
                    }
                    else if (child.Name == A + "br")
                    {
                        tb.Inlines.Add(new LineBreak());
                    }
                }
            }
            else
            {
                foreach (XElement child in para.Elements())
                {
                    if (child.Name == A + "r") AddPptRun(tb, child, pc, st);
                    else if (child.Name == A + "br") tb.Inlines.Add(new LineBreak());
                    else if (child.Name == A + "fld") { }
                }
            }
            if (tb.Inlines.Count == 0) tb.Inlines.Add(new Run(" "));
            panel.Children.Add(tb);
        }

        static void AddPptRun(TextBlock tb, XElement r, PptCtx pc, PptStyle baseStyle)
        {
            XElement t = r.Element(A + "t");
            string txt = t != null ? t.Value : "";
            if (txt.Length == 0) return;
            Run run = new Run(txt);
            run.FontFamily = Theme.UiFont;
            run.FontSize = tb.FontSize;
            run.Foreground = tb.Foreground;
            XElement rPr = r.Element(A + "rPr");
            if (rPr != null)
            {
                string sz = AttrNoNs(rPr, "sz");
                if (sz != null) run.FontSize = Math.Max(6, Num(sz, 1800) / 100.0 * PtPx * pc.FontScale);
                string b = AttrNoNs(rPr, "b");
                if (b == "1" || b == "true") run.FontWeight = FontWeights.Bold;
                string i = AttrNoNs(rPr, "i");
                if (i == "1" || i == "true") run.FontStyle = FontStyles.Italic;
                XElement fill = rPr.Element(A + "solidFill");
                if (fill != null)
                {
                    string v = null;
                    XElement srgb = fill.Element(A + "srgbClr");
                    if (srgb != null) v = AttrNoNs(srgb, "val");
                    if (v != null)
                    {
                        Color c = ParseColor(v);
                        if (c.A > 0) run.Foreground = new SolidColorBrush(ThemeColor(c, pc.Dark));
                    }
                }
            }
            tb.Inlines.Add(run);
        }

        static void RenderPic(XElement pic, Canvas canvas, PptCtx pc)
        {
            XElement xfrm = ShapeXfrm(pic);
            if (xfrm == null) return;
            XElement off = xfrm.Element(A + "off");
            XElement ext = xfrm.Element(A + "ext");
            if (off == null || ext == null) return;
            double x = Num(AttrNoNs(off, "x"), 0);
            double y = Num(AttrNoNs(off, "y"), 0);
            double w = Num(AttrNoNs(ext, "cx"), 0);
            double h = Num(AttrNoNs(ext, "cy"), 0);
            XElement blip = pic.Descendants(A + "blip").FirstOrDefault();
            if (blip == null) return;
            string embed = Attr(blip, R, "embed");
            if (embed == null) return;
            string target;
            if (!pc.SlideRels.TryGetValue(embed, out target)) return;
            // slide rel targets are relative to ppt/slides
            string slideDir = DirOf(pic.Document == null ? "" : "");
            string entry = null;
            // find based on rels target relative to slide dir; we passed slide rels but not path;
            // resolve from "ppt/slides"
            entry = CombinePath("ppt/slides", target);
            BitmapImage bmp = LoadImageFromZip(pc.Zip, entry);
            if (bmp == null)
            {
                entry = CombinePath("ppt", target);
                bmp = LoadImageFromZip(pc.Zip, entry);
            }
            if (bmp == null) return;
            Image img = new Image();
            img.Source = bmp;
            img.Width = w * pc.Scale;
            img.Height = h * pc.Scale;
            img.Stretch = Stretch.Uniform;
            Canvas.SetLeft(img, x * pc.Scale);
            Canvas.SetTop(img, y * pc.Scale);
            canvas.Children.Add(img);
        }

        static void RenderGraphicFrame(XElement frame, Canvas canvas, PptCtx pc)
        {
            // tables/charts: render text inside cells if simple table
            XElement xfrm = frame.Element(P + "xfrm");
            if (xfrm == null) return;
            XElement off = xfrm.Element(A + "off");
            XElement ext = xfrm.Element(A + "ext");
            if (off == null || ext == null) return;
            double x = Num(AttrNoNs(off, "x"), 0);
            double y = Num(AttrNoNs(off, "y"), 0);
            double w = Num(AttrNoNs(ext, "cx"), 0);
            double h = Num(AttrNoNs(ext, "cy"), 0);
            XElement tbl = frame.Descendants(A + "tbl").FirstOrDefault();
            if (tbl == null) return;
            StackPanel panel = new StackPanel();
            foreach (XElement tr in tbl.Elements(A + "tr"))
            {
                TextBlock rowTb = new TextBlock();
                rowTb.TextWrapping = TextWrapping.Wrap;
                rowTb.FontFamily = Theme.UiFont;
                rowTb.FontSize = Math.Max(6, 12 * PtPx * pc.FontScale);
                rowTb.Foreground = new SolidColorBrush(Fg(pc.Dark));
                rowTb.Margin = new Thickness(0, 0, 0, 3);
                StringBuilder sb = new StringBuilder();
                foreach (XElement tc in tr.Elements(A + "tc"))
                {
                    if (sb.Length > 0) sb.Append("   |   ");
                    foreach (XElement t in tc.Descendants(A + "t")) sb.Append(t.Value);
                }
                rowTb.Text = sb.ToString();
                panel.Children.Add(rowTb);
            }
            Grid host = new Grid();
            host.Width = Math.Max(1, w * pc.Scale);
            host.Children.Add(panel);
            Canvas.SetLeft(host, x * pc.Scale);
            Canvas.SetTop(host, y * pc.Scale);
            canvas.Children.Add(host);
        }


        // ============================================================ DOCX (paginated FlowDocument)

        class VStartCell
        {
            public int Row;
            public int Span = 1;
            public TableCell Cell;
        }

        static FlowDocument BuildDocxFlowDocument(string path, bool dark, out double pageW, out double pageH)
        {
            pageW = 0;
            pageH = 0;
            using (ZipArchive zip = OpenZip(path))
            {
                XDocument doc = LoadEntry(zip, "word/document.xml");
                if (doc == null || doc.Root == null) return null;
                DxContext ctx = new DxContext();
            ctx.UseSavedPageBreaks = false;
                ctx.Zip = zip;
                ctx.Dark = dark;
                ctx.Rels = LoadRels(zip, "word/document.xml");
                LoadDocxStyles(ctx);
                XElement body = doc.Root.Element(W + "body");
                if (body == null) return null;

                double pw = 11906, ph = 16838, ml = 1800, mr = 1800, mt = 1440, mb = 1440;
                XElement sect = null;
                foreach (XElement s in doc.Descendants(W + "sectPr")) sect = s;
                if (sect != null)
                {
                    XElement pgsz = sect.Element(W + "pgSz");
                    if (pgsz != null)
                    {
                        string wv = Attr(pgsz, W, "w");
                        if (wv != null) pw = Num(wv, pw);
                        string hv = Attr(pgsz, W, "h");
                        if (hv != null) ph = Num(hv, ph);
                    }
                    XElement dg = sect.Element(W + "docGrid");
                    if (dg != null)
                    {
                        string lp = Attr(dg, W, "linePitch");
                        if (!string.IsNullOrEmpty(lp) && (Attr(dg, W, "type") == null || Attr(dg, W, "type") == "lines")) ctx.GridLinePx = Tw(lp);
                    }
                    XElement pgmar = sect.Element(W + "pgMar");
                    if (pgmar != null)
                    {
                        string t;
                        if ((t = Attr(pgmar, W, "left")) != null) ml = Num(t, ml);
                        if ((t = Attr(pgmar, W, "right")) != null) mr = Num(t, mr);
                        if ((t = Attr(pgmar, W, "top")) != null) mt = Num(t, mt);
                        if ((t = Attr(pgmar, W, "bottom")) != null) mb = Num(t, mb);
                    }
                }

                pageW = pw * TwipPx;
                pageH = ph * TwipPx;
                // Slightly narrower side margins than the document's (keeps tables in place,
                // uses more of the page width for reading).
                double mL = ml * TwipPx, mR = mr * TwipPx;
                double mT = mt * TwipPx, mB = mb * TwipPx;
                FlowDocument fd = new FlowDocument();
                fd.PageWidth = pageW;
                fd.PageHeight = pageH;
                // Keep the real page margins inside the page; the right margin is expressed as the
                // paragraph right margin so tables can still extend into it like in Word.
                fd.PagePadding = new Thickness(mL, mT, 0, Math.Max(0, mB));
                fd.ColumnWidth = double.PositiveInfinity;
                fd.Background = Brushes.White;
                AddFlowBlocks(fd.Blocks, body, ctx, mR);

                return fd;
            }
        }

        static UIElement BuildDocxFlow(string path, bool dark)
        {
            double pageW, pageH;
            FlowDocument live = BuildDocxFlowDocument(path, dark, out pageW, out pageH);
            if (live == null) return Notice("文档内容缺失。", dark);
            FlowDocument images = BuildDocxFlowDocument(path, dark, out pageW, out pageH);
            if (images == null) images = live;
            OfficeFlowViewer flow = new OfficeFlowViewer(live, images, pageW, pageH);
            Log.Write("docx flow pages: " + flow.PageCount);
            return flow;
        }

        class FlowWriter
        {
            public List<Paragraph> Result = new List<Paragraph>();
            public Paragraph Cur;
            public Func<Paragraph> Make;
            public bool AllowBreak = true;

            public void Break()
            {
                if (!AllowBreak) return;
                Paragraph np = Make();
                np.BreakPageBefore = true;
                Cur = np;
                Result.Add(np);
            }
        }

        static Dictionary<string, double> naturalLineCache = new Dictionary<string, double>();
        static double NaturalLineHeightPx(string font, double sizePx)
        {
            string key = font + "|" + sizePx.ToString("R");
            double v;
            if (naturalLineCache.TryGetValue(key, out v)) return v;
            double factor = 1.35;
            try
            {
                FontFamily ff = new FontFamily(font);
                if (ff.LineSpacing > 0.1 && ff.LineSpacing < 4.0) factor = ff.LineSpacing;
            }
            catch { }
            v = factor * sizePx;
            naturalLineCache[key] = v;
            return v;
        }
        static Paragraph MakeFlowParagraph(string font, double sizePx, FontWeight fw, FontStyle fs, Color fc, TextAlignment ta, Thickness margin, double textIndent, double lineHeight)
        {
            Paragraph para = new Paragraph();
            para.FontFamily = new FontFamily(font);
            para.FontSize = sizePx;
            para.FontWeight = fw;
            para.FontStyle = fs;
            para.Foreground = new SolidColorBrush(fc);
            para.TextAlignment = ta;
            para.Margin = margin;
            if (textIndent != 0) para.TextIndent = textIndent;
            if (lineHeight > 0)
            {
                para.LineHeight = lineHeight;
                para.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            }
            return para;
        }

        static void AddFlowBlocks(BlockCollection blocks, XElement container, DxContext ctx, double rightMargin)
        {
            foreach (XElement el in container.Elements())
            {
                if (el.Name == W + "p")
                {
                    List<Paragraph> paras = RenderFlowParagraphs(el, ctx, rightMargin, false);
                    foreach (Paragraph pa in paras)
                    {
                        if (pa.Inlines.Count == 0) pa.Inlines.Add(new Run(" "));
                        blocks.Add(pa);
                    }
                }
                else if (el.Name == W + "tbl")
                {
                    // A break hint anywhere in a table starts the table on a fresh page.
                    if (blocks.Count > 0 && el.Descendants(W + "lastRenderedPageBreak").Any())
                    {
                        Paragraph brk = new Paragraph();
                        brk.BreakPageBefore = true;
                        brk.Margin = new Thickness(0);
                        brk.FontSize = 1;
                        brk.Inlines.Add(new Run(" "));
                        blocks.Add(brk);
                    }
                    blocks.Add(RenderFlowTable(el, ctx));
                }
                else if (el.Name == W + "sdt")
                {
                    XElement c = el.Element(W + "sdtContent");
                    if (c != null) AddFlowBlocks(blocks, c, ctx, rightMargin);
                }
            }
        }

        static double ParagraphNaturalLineHeightPx(XElement p, DxContext ctx, RProps baseR)
        {
            double max = NaturalLineHeightPx(ResolveFont(ctx, baseR.Font != null ? baseR.Font : baseR.LatinFont), (baseR.SizePt.HasValue ? baseR.SizePt.Value : 10.5) * PtPx);
            foreach (XElement r in p.Descendants(W + "r"))
            {
                if (r.Ancestors(W + "p").FirstOrDefault() != p) continue;
                RProps props = baseR.Clone();
                XElement rPr = r.Element(W + "rPr");
                if (rPr != null)
                {
                    XElement rs = rPr.Element(W + "rStyle");
                    if (rs != null)
                    {
                        string id = Attr(rs, W, "val");
                        if (id != null && ctx.Styles.ContainsKey(id))
                        {
                            List<StyleDef> chain = new List<StyleDef>();
                            ResolveStyleChain(ctx, id, chain);
                            foreach (StyleDef d in chain) props.Apply(d.R);
                        }
                    }
                    props.Apply(ParseRPr(rPr, ctx));
                }
                double sz = (props.SizePt.HasValue ? props.SizePt.Value : 10.5) * PtPx;
                double h = NaturalLineHeightPx(ResolveFont(ctx, props.Font != null ? props.Font : props.LatinFont), sz);
                if (h > max) max = h;
            }
            return max;
        }
        static List<Paragraph> RenderFlowParagraphs(XElement p, DxContext ctx, double rightMargin, bool inCell)
        {
            PProps pp = ctx.DefaultP.Clone();
            XElement pPr = p.Element(W + "pPr");
            PProps inline = ParsePPr(pPr);
            RProps baseR = ctx.DefaultR.Clone();
            string styleId = null;
            if (ctx.DefaultParaStyle != null) styleId = ctx.DefaultParaStyle;
            if (inline.StyleId != null) styleId = inline.StyleId;
            if (styleId != null) ApplyParaStyle(ctx, styleId, baseR, pp);
            pp.Apply(inline);

            string font = ResolveFont(ctx, baseR.Font != null ? baseR.Font : baseR.LatinFont);
            double sizePx = (baseR.SizePt.HasValue ? baseR.SizePt.Value : 10.5) * PtPx;
            FontWeight fw = baseR.Bold == true ? FontWeights.Bold : FontWeights.Normal;
            FontStyle fs = baseR.Italic == true ? FontStyles.Italic : FontStyles.Normal;
            Color fc = Fg(ctx.Dark);
            if (baseR.Color != null) fc = ThemeColor(ParseColor(baseR.Color), ctx.Dark);
            TextAlignment ta = pp.Align.HasValue ? pp.Align.Value : TextAlignment.Left;

            double left = pp.IndentLeftPx.HasValue ? pp.IndentLeftPx.Value : 0;
            double first = pp.FirstLinePx.HasValue ? pp.FirstLinePx.Value : 0;
            double before = pp.BeforePx.HasValue ? pp.BeforePx.Value : 0;
            double after = pp.AfterPx.HasValue ? pp.AfterPx.Value : 0;
            if (inCell)
            {
                before = Math.Min(before, 3);
                after = Math.Min(after, 3);
            }
            double right = inCell ? 0 : Math.Max(0, rightMargin);
            Thickness margin = new Thickness(left, before, right, after);
            double lineHeight = 0;
            if (pp.LinePx.HasValue)
            {
                if (pp.LineAuto == true)
                {
                    if (ctx.GridLinePx > 0) lineHeight = Math.Max(1.0, pp.LinePx.Value) * ctx.GridLinePx;
                    else lineHeight = sizePx * 1.35 * Math.Max(1.0, pp.LinePx.Value);
                }
                else lineHeight = pp.LinePx.Value;
            }
            else if (ctx.GridLinePx > 0)
            {
                if (inCell)
                {
                    lineHeight = ctx.GridLinePx * 1.15;
                }
                else
                {
                    // Word snaps a single-spaced line to the document grid: PingFang lands on two grid lines, DengXian/SimSun on one.
                    double natural = ParagraphNaturalLineHeightPx(p, ctx, baseR) * 1.03;
                    lineHeight = Math.Ceiling(natural / ctx.GridLinePx - 0.001) * ctx.GridLinePx;
                    if (lineHeight < ctx.GridLinePx) lineHeight = ctx.GridLinePx;
                }
            }

            FlowWriter w = new FlowWriter();
            w.AllowBreak = !inCell;
            w.Make = delegate
            {
                return MakeFlowParagraph(font, sizePx, fw, fs, fc, ta, margin, first, lineHeight);
            };
            w.Cur = w.Make();
            w.Result.Add(w.Cur);
            WriteFlowInlines(w, p, ctx, baseR);

            // A break hint at the very start leaves an empty first paragraph: drop it.
            if (w.Result.Count > 1 && w.Result[0].Inlines.Count == 0)
            {
                w.Result.RemoveAt(0);
            }
            return w.Result;
        }

        static void WriteFlowInlines(FlowWriter w, XElement container, DxContext ctx, RProps baseR)
        {
            foreach (XElement child in container.Elements())
            {
                XName n = child.Name;
                if (n == W + "r") WriteFlowRun(w, child, ctx, baseR);
                else if (n == W + "hyperlink" || n == W + "ins" || n == W + "smartTag" || n == W + "fldSimple" || n == W + "sdtContent")
                    WriteFlowInlines(w, child, ctx, baseR);
                else if (n == W + "sdt")
                {
                    XElement c = child.Element(W + "sdtContent");
                    if (c != null) WriteFlowInlines(w, c, ctx, baseR);
                }
            }
        }

        static void WriteFlowRun(FlowWriter w, XElement r, DxContext ctx, RProps baseR)
        {
            RProps props = baseR.Clone();
            XElement rPr = r.Element(W + "rPr");
            if (rPr != null)
            {
                XElement rs = rPr.Element(W + "rStyle");
                if (rs != null)
                {
                    string id = Attr(rs, W, "val");
                    if (id != null && ctx.Styles.ContainsKey(id))
                    {
                        List<StyleDef> chain = new List<StyleDef>();
                        ResolveStyleChain(ctx, id, chain);
                        foreach (StyleDef d in chain) props.Apply(d.R);
                    }
                }
                props.Apply(ParseRPr(rPr, ctx));
            }
            foreach (XElement child in r.Elements())
            {
                XName n = child.Name;
                if (n == W + "lastRenderedPageBreak")
                {
                    if (ctx.UseSavedPageBreaks) w.Break();
                }
                else if (n == W + "t") AddFlowText(w.Cur.Inlines, child.Value, props, ctx);
                else if (n == W + "tab") AddFlowText(w.Cur.Inlines, "\t", props, ctx);
                else if (n == W + "br")
                {
                    string bt = Attr(child, W, "type");
                    if (bt == "page") w.Break();
                    else w.Cur.Inlines.Add(new LineBreak());
                }
                else if (n == W + "cr") w.Cur.Inlines.Add(new LineBreak());
                else if (n == W + "drawing")
                {
                    Inline inl = BuildDrawing(child, ctx);
                    if (inl != null) w.Cur.Inlines.Add(inl);
                }
                else if (n == W + "sym")
                {
                    string ch = Attr(child, W, "char");
                    int code;
                    if (!string.IsNullOrEmpty(ch) && int.TryParse(ch, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                    {
                        try { AddFlowText(w.Cur.Inlines, ((char)code).ToString(), props, ctx); } catch { }
                    }
                }
            }
        }
        static void AddFlowInlines(InlineCollection inlines, XElement container, DxContext ctx, RProps baseR)
        {
            foreach (XElement child in container.Elements())
            {
                XName n = child.Name;
                if (n == W + "r") AddFlowRun(inlines, child, ctx, baseR);
                else if (n == W + "hyperlink" || n == W + "ins" || n == W + "smartTag" || n == W + "fldSimple" || n == W + "sdtContent")
                    AddFlowInlines(inlines, child, ctx, baseR);
                else if (n == W + "sdt")
                {
                    XElement c = child.Element(W + "sdtContent");
                    if (c != null) AddFlowInlines(inlines, c, ctx, baseR);
                }
            }
        }

        static void AddFlowRun(InlineCollection inlines, XElement r, DxContext ctx, RProps baseR)
        {
            RProps props = baseR.Clone();
            XElement rPr = r.Element(W + "rPr");
            if (rPr != null)
            {
                XElement rs = rPr.Element(W + "rStyle");
                if (rs != null)
                {
                    string id = Attr(rs, W, "val");
                    if (id != null && ctx.Styles.ContainsKey(id))
                    {
                        List<StyleDef> chain = new List<StyleDef>();
                        ResolveStyleChain(ctx, id, chain);
                        foreach (StyleDef d in chain) props.Apply(d.R);
                    }
                }
                props.Apply(ParseRPr(rPr, ctx));
            }
            foreach (XElement child in r.Elements())
            {
                XName n = child.Name;
                if (n == W + "t") AddFlowText(inlines, child.Value, props, ctx);
                else if (n == W + "tab") AddFlowText(inlines, "\t", props, ctx);
                else if (n == W + "br" || n == W + "cr") inlines.Add(new LineBreak());
                else if (n == W + "drawing")
                {
                    Inline inl = BuildDrawing(child, ctx);
                    if (inl != null) inlines.Add(inl);
                }
                else if (n == W + "sym")
                {
                    string ch = Attr(child, W, "char");
                    int code;
                    if (!string.IsNullOrEmpty(ch) && int.TryParse(ch, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                    {
                        try { AddFlowText(inlines, ((char)code).ToString(), props, ctx); } catch { }
                    }
                }
            }
        }

        static void AddFlowText(InlineCollection inlines, string text, RProps props, DxContext ctx)
        {
            if (text == null) return;
            Run run = new Run(text);
            run.FontFamily = new FontFamily(ResolveFont(ctx, props.Font != null ? props.Font : props.LatinFont));
            if (props.SizePt.HasValue) run.FontSize = props.SizePt.Value * PtPx;
            if (props.Bold == true) run.FontWeight = FontWeights.Bold;
            if (props.Italic == true) run.FontStyle = FontStyles.Italic;
            if (props.Underline == true) run.TextDecorations = TextDecorations.Underline;
            Color fc = Fg(ctx.Dark);
            if (props.Color != null) fc = ThemeColor(ParseColor(props.Color), ctx.Dark);
            run.Foreground = new SolidColorBrush(fc);
            if (!string.IsNullOrEmpty(props.Highlight))
            {
                run.Background = new SolidColorBrush(ParseColor(props.Highlight));
            }
            inlines.Add(run);
        }

        static Table RenderFlowTable(XElement tbl, DxContext ctx)
        {
            List<double> colWidths = new List<double>();
            XElement gridEl = tbl.Element(W + "tblGrid");
            if (gridEl != null)
            {
                foreach (XElement gc in gridEl.Elements(W + "gridCol")) colWidths.Add(Tw(Attr(gc, W, "w")));
            }

            Borders tblBorders = new Borders();
            XElement tblPr = tbl.Element(W + "tblPr");
            if (tblPr != null)
            {
                XElement ts = tblPr.Element(W + "tblStyle");
                if (ts != null)
                {
                    string sid = Attr(ts, W, "val");
                    if (sid != null) ApplyTableStyle(ctx, sid, tblBorders);
                }
                XElement tb = tblPr.Element(W + "tblBorders");
                if (tb != null) tblBorders.Apply(ParseBorders(tb));
            }
            double cellPadL = 7, cellPadR = 7;
            XElement tblCellMar = tblPr != null ? tblPr.Element(W + "tblCellMar") : null;
            if (tblCellMar != null)
            {
                XElement l = tblCellMar.Element(W + "left");
                XElement r = tblCellMar.Element(W + "right");
                if (l != null && Attr(l, W, "w") != null) cellPadL = Tw(Attr(l, W, "w"));
                if (r != null && Attr(r, W, "w") != null) cellPadR = Tw(Attr(r, W, "w"));
            }
            if (cellPadL <= 0) cellPadL = 7;
            if (cellPadR <= 0) cellPadR = 7;

            List<XElement> rows = new List<XElement>(tbl.Elements(W + "tr"));
            int maxCols = colWidths.Count;
            foreach (XElement tr in rows)
            {
                int cnt = 0;
                foreach (XElement tc in tr.Elements(W + "tc"))
                {
                    int span = 1;
                    XElement tcPr = tc.Element(W + "tcPr");
                    XElement gs = tcPr != null ? tcPr.Element(W + "gridSpan") : null;
                    if (gs != null)
                    {
                        int.TryParse(Attr(gs, W, "val"), out span);
                        if (span < 1) span = 1;
                    }
                    cnt += span;
                }
                if (cnt > maxCols) maxCols = cnt;
            }
            if (maxCols < 1) return new Table();
            while (colWidths.Count < maxCols)
            {
                double w0 = colWidths.Count > 0 ? colWidths[0] : 120;
                colWidths.Add(w0);
            }

            Table table = new Table();
            table.CellSpacing = 0;
            table.BorderThickness = new Thickness(0);
            table.Margin = new Thickness(0, 2, 0, 4);
            table.Background = Brushes.Transparent;
            for (int c = 0; c < maxCols; c++)
            {
                TableColumn col = new TableColumn();
                col.Width = colWidths[c] > 0 ? new GridLength(colWidths[c]) : GridLength.Auto;
                table.Columns.Add(col);
            }
            TableRowGroup group = new TableRowGroup();
            table.RowGroups.Add(group);

            Dictionary<int, VStartCell> vMerge = new Dictionary<int, VStartCell>();
            for (int r = 0; r < rows.Count; r++)
            {
                XElement tr = rows[r];
                TableRow row = new TableRow();
                int col = 0;
                foreach (XElement tc in tr.Elements(W + "tc"))
                {
                    XElement tcPr = tc.Element(W + "tcPr");
                    int span = 1;
                    if (tcPr != null)
                    {
                        XElement gs = tcPr.Element(W + "gridSpan");
                        if (gs != null)
                        {
                            int.TryParse(Attr(gs, W, "val"), out span);
                            if (span < 1) span = 1;
                        }
                    }
                    XElement vm = tcPr != null ? tcPr.Element(W + "vMerge") : null;
                    bool vContinue = vm != null && (Attr(vm, W, "val") == null || Attr(vm, W, "val") == "continue");
                    bool vRestart = vm != null && Attr(vm, W, "val") == "restart";
                    if (vContinue)
                    {
                        VStartCell vs;
                        if (vMerge.TryGetValue(col, out vs))
                        {
                            int rs = r - vs.Row + 1;
                            if (rs > vs.Span)
                            {
                                vs.Span = rs;
                                vs.Cell.RowSpan = rs;
                            }
                        }
                        col += span;
                        continue;
                    }

                    TableCell cell = new TableCell();
                    cell.ColumnSpan = span;
                    cell.Padding = new Thickness(cellPadL, 0, cellPadR, 0);
                    cell.BorderThickness = new Thickness(0);
                    Borders tcB = null;
                    if (tcPr != null)
                    {
                        XElement tcb = tcPr.Element(W + "tcBorders");
                        if (tcb != null) tcB = ParseBorders(tcb);
                        XElement shd = tcPr.Element(W + "shd");
                        if (shd != null)
                        {
                            string fill = Attr(shd, W, "fill");
                            if (!string.IsNullOrEmpty(fill) && fill != "auto" && !fill.Equals("FFFFFF", StringComparison.OrdinalIgnoreCase))
                            {
                                Color c = ParseColor(fill);
                                if (c.A > 0) cell.Background = new SolidColorBrush(ThemeColor(c, ctx.Dark));
                            }
                        }
                    }
                    BSpec leftSpec = (tcB != null && tcB.Left.Set) ? tcB.Left : (col == 0 ? tblBorders.Left : tblBorders.InsideV);
                    BSpec rightSpec = (tcB != null && tcB.Right.Set) ? tcB.Right : (col + span >= maxCols ? tblBorders.Right : tblBorders.InsideV);
                    BSpec topSpec = (tcB != null && tcB.Top.Set) ? tcB.Top : (r == 0 ? tblBorders.Top : tblBorders.InsideH);
                    BSpec bottomSpec = (tcB != null && tcB.Bottom.Set) ? tcB.Bottom : (r == rows.Count - 1 ? tblBorders.Bottom : tblBorders.InsideH);
                    double lt = leftSpec.Set ? leftSpec.Thickness : 0;
                    double rt = rightSpec.Set ? rightSpec.Thickness : 0;
                    double tt = topSpec.Set ? topSpec.Thickness : 0;
                    double bt = bottomSpec.Set ? bottomSpec.Thickness : 0;
                    cell.BorderThickness = new Thickness(lt, tt, rt, bt);
                    Color bc = Color.FromRgb(0x80, 0x80, 0x80);
                    if (leftSpec.Set && leftSpec.Thickness > 0) bc = leftSpec.Color;
                    else if (topSpec.Set && topSpec.Thickness > 0) bc = topSpec.Color;
                    else if (rightSpec.Set && rightSpec.Thickness > 0) bc = rightSpec.Color;
                    else if (bottomSpec.Set && bottomSpec.Thickness > 0) bc = bottomSpec.Color;
                    cell.BorderBrush = new SolidColorBrush(ThemeColor(bc, ctx.Dark));

                    foreach (XElement ch in tc.Elements())
                    {
                        if (ch.Name == W + "p")
                        {
                            List<Paragraph> cps = RenderFlowParagraphs(ch, ctx, 0, true);
                            foreach (Paragraph cp in cps) cell.Blocks.Add(cp);
                        }
                        else if (ch.Name == W + "tbl") cell.Blocks.Add(RenderFlowTable(ch, ctx));
                    }
                    row.Cells.Add(cell);
                    if (vRestart)
                    {
                        VStartCell vs = new VStartCell();
                        vs.Row = r;
                        vs.Cell = cell;
                        vs.Span = 1;
                        vMerge[col] = vs;
                    }
                    else
                    {
                        vMerge.Remove(col);
                    }
                    col += span;
                }
                group.Rows.Add(row);
            }
            return table;
        }
        // ============================================================ PDF (Windows.Data.Pdf via reflection)

        static object AwaitOp(object op, Type resultType)
        {
            MethodInfo m = null;
            foreach (MethodInfo mi in typeof(WindowsRuntimeSystemExtensions).GetMethods())
            {
                if (mi.Name != "AsTask") continue;
                ParameterInfo[] ps = mi.GetParameters();
                if (ps.Length == 1 && ps[0].ParameterType.Name == "IAsyncOperation`1") { m = mi; break; }
            }
            MethodInfo gm = m.MakeGenericMethod(resultType);
            Task task = (Task)gm.Invoke(null, new object[] { op });
            task.Wait();
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }

        static void AwaitAction(object op)
        {
            MethodInfo m = null;
            foreach (MethodInfo mi in typeof(WindowsRuntimeSystemExtensions).GetMethods())
            {
                if (mi.Name != "AsTask") continue;
                ParameterInfo[] ps = mi.GetParameters();
                if (ps.Length == 1 && ps[0].ParameterType.Name == "IAsyncAction") { m = mi; break; }
            }
            Task task = (Task)m.Invoke(null, new object[] { op });
            task.Wait();
        }

        static UIElement BuildPdf(string path, bool dark)
        {
            Type pdfType = Type.GetType("Windows.Data.Pdf.PdfDocument, Windows.Data, ContentType=WindowsRuntime");
            Type pageType = Type.GetType("Windows.Data.Pdf.PdfPage, Windows.Data, ContentType=WindowsRuntime");
            Type optType = Type.GetType("Windows.Data.Pdf.PdfPageRenderOptions, Windows.Data, ContentType=WindowsRuntime");
            Type memType = Type.GetType("Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage, ContentType=WindowsRuntime");
            if (pdfType == null || pageType == null || optType == null || memType == null)
                return Notice("当前系统不支持 PDF 预览。", dark);

            // Load through a plain file stream (the StorageFile route is restricted for desktop apps).
            FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            try
            {
                MethodInfo toWin = null;
                foreach (MethodInfo m in typeof(System.IO.WindowsRuntimeStreamExtensions).GetMethods())
                {
                    if (m.Name != "AsRandomAccessStream") continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length == 1 && ps[0].ParameterType == typeof(Stream)) { toWin = m; break; }
                }
                if (toWin == null) return Notice("无法读取 PDF 文件。", dark);
                object winStream = toWin.Invoke(null, new object[] { fileStream });

                MethodInfo load = null;
                foreach (MethodInfo m in pdfType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (m.Name != "LoadFromStreamAsync") continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length == 1) { load = m; break; }
                }
                if (load == null) return Notice("无法读取 PDF 文件。", dark);
                object pdf = AwaitOp(load.Invoke(null, new object[] { winStream }), pdfType);
                UIElement result = BuildPdfPages(pdf, pdfType, pageType, optType, memType, dark, path);
                return result;
            }
            finally
            {
                try { fileStream.Dispose(); } catch { }
            }
        }

        static UIElement BuildPdfPages(object pdf, Type pdfType, Type pageType, Type optType, Type memType, bool dark, string path)
        {
            uint count = Convert.ToUInt32(pdfType.GetProperty("PageCount").GetValue(pdf, null));
            MethodInfo getPage = pdfType.GetMethod("GetPage", new Type[] { typeof(uint) });
            if (getPage == null) return Notice("无法读取 PDF 页面。", dark);

            MethodInfo render = null;
            foreach (MethodInfo m in pageType.GetMethods())
            {
                if (m.Name != "RenderToStreamAsync") continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length == 2) { render = m; break; }
            }
            if (render == null) return Notice("无法渲染 PDF 页面。", dark);

            Type genExt = typeof(System.IO.WindowsRuntimeStreamExtensions);
            MethodInfo toNet = null;
            foreach (MethodInfo m in genExt.GetMethods())
            {
                if (m.Name != "AsStreamForRead") continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length == 1 && ps[0].ParameterType.Name == "IInputStream") { toNet = m; break; }
            }
            if (toNet == null) return Notice("无法读取 PDF 页面数据。", dark);

            List<Image> pages = new List<Image>();
            double maxH = 0;
            int maxPages = (int)Math.Min(count, 60);
            MethodInfo seek = memType.GetMethod("Seek", new Type[] { typeof(ulong) });
            for (int i = 0; i < maxPages; i++)
            {
                object page = getPage.Invoke(pdf, new object[] { (uint)i });
                object stream = Activator.CreateInstance(memType);
                object opts = Activator.CreateInstance(optType);
                try
                {
                    PropertyInfo dw = optType.GetProperty("DestinationWidth");
                    if (dw != null) dw.SetValue(opts, (uint)1600, null);
                }
                catch { }
                object action = render.Invoke(page, new object[] { stream, opts });
                AwaitAction(action);
                try { if (seek != null) seek.Invoke(stream, new object[] { (ulong)0 }); } catch { }
                Stream net = (Stream)toNet.Invoke(null, new object[] { stream });
                MemoryStream ms = new MemoryStream();
                net.CopyTo(ms);
                ms.Position = 0;
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                double w = 800;
                double h = bmp.PixelWidth > 0 ? w * bmp.PixelHeight / bmp.PixelWidth : 1100;
                Image img = new Image();
                img.Source = bmp;
                img.Stretch = Stretch.Uniform;
                img.Width = w;
                img.Height = h;
                pages.Add(img);
                if (h > maxH) maxH = h;
            }
            if (pages.Count == 0) return Notice("PDF 没有可预览页面。", dark);

            List<BitmapSource> bitmaps = new List<BitmapSource>();
            foreach (Image im in pages)
            {
                BitmapImage bi = im.Source as BitmapImage;
                if (bi != null) bitmaps.Add(bi);
            }
            double pageH = maxH > 0 ? maxH : 1100;
            XpsTextLayer pdfText = null;
            try { pdfText = XpsTextLayer.LoadPdf(path, 800, pageH, maxPages); }
            catch { pdfText = null; }
            if (pdfText != null && pdfText.HasPages)
                return new OfficePageViewer(bitmaps, 800, pageH, delegate(int pageIndex) { return pdfText.CreateOverlay(pageIndex); });
            return new OfficePageViewer(bitmaps, 800, pageH);
        }

        static double MaxTableWidth(XElement container)
        {
            double max = 0;
            foreach (XElement tbl in container.Descendants(W + "tbl"))
            {
                double sum = 0;
                XElement grid = tbl.Element(W + "tblGrid");
                if (grid != null)
                {
                    foreach (XElement gc in grid.Elements(W + "gridCol")) sum += Tw(Attr(gc, W, "w"));
                }
                if (sum > max) max = sum;
            }
            return max;
        }

        static int SlideNumber(string entryName)
        {
            int start = entryName.LastIndexOf("slide", StringComparison.OrdinalIgnoreCase);
            if (start < 0) return 0;
            start += 5;
            int end = start;
            while (end < entryName.Length && char.IsDigit(entryName[end])) end++;
            int n;
            if (int.TryParse(entryName.Substring(start, end - start), out n)) return n;
            return 0;
        }
    }

    /// <summary>
    /// Continuous, page-stacked viewer for Word and PDF: pages scroll vertically with a visible
    /// divider between them, right scrollbar hidden, mouse wheel scrolls smoothly, pinch zooms.
    /// </summary>
    /// <summary>
    /// Paginated Word viewer. Pages are rendered as bitmaps for speed, while the page under the
    /// viewport centre is replaced by a live FlowDocumentPageViewer so its text can be selected and
    /// copied. Page size, page gaps and zoom match the original paginated rendering.
    /// </summary>
    public sealed class OfficeFlowViewer : Grid
    {
        ScrollViewer scroll;
        StackPanel stack;
        FlowDocument liveDoc;
        DocumentPaginator paginator;
        readonly Dictionary<int, BitmapSource> cache = new Dictionary<int, BitmapSource>();
        readonly List<Image> pageImages = new List<Image>();
        readonly List<Grid> pageCells = new List<Grid>();
        FlowDocumentPageViewer liveViewer;
        int livePage = -1;
        readonly int count;
        double zoomLevel = 1;
        double lastScale = -1;
        bool initialScrollDone;
        double PageWidth;
        double PageHeight;

        public double PageWidthValue { get { return PageWidth; } }
        public double PageHeightValue { get { return PageHeight; } }
        public int PageCount { get { return count; } }

        public int CurrentPageIndex
        {
            get
            {
                try
                {
                    double ph = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
                    if (ph <= 0 || count <= 0) return 0;
                    int i = (int)(scroll.VerticalOffset / ph);
                    if (i < 0) i = 0;
                    if (i >= count) i = count - 1;
                    return i;
                }
                catch { return 0; }
            }
        }

        public void GoToPage(int index)
        {
            try
            {
                if (count <= 0) return;
                double ph = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
                if (ph <= 0) return;
                if (index < 0) index = 0;
                if (index >= count) index = count - 1;
                scroll.ScrollToVerticalOffset(index * ph);
            }
            catch { }
        }

        public void ScrollHorizontalByWheel(double amount)
        {
            try
            {
                if (scroll == null || scroll.ScrollableWidth <= 0.5) return;
                double target = scroll.HorizontalOffset + amount;
                if (target < 0) target = 0;
                if (target > scroll.ScrollableWidth) target = scroll.ScrollableWidth;
                scroll.ScrollToHorizontalOffset(target);
            }
            catch { }
        }

        public OfficeFlowViewer(FlowDocument live, FlowDocument images, double pageWidth, double pageHeight)
        {
            liveDoc = live;
            paginator = ((IDocumentPaginatorSource)images).DocumentPaginator;
            paginator.PageSize = new Size(pageWidth, pageHeight);
            int c = 0;
            try
            {
                paginator.ComputePageCount();
                c = paginator.PageCount;
            }
            catch { c = 0; }
            count = c;
            PageWidth = pageWidth > 0 ? pageWidth : 674;
            PageHeight = pageHeight > 0 ? pageHeight : 1028;
            Init();
            BuildPages();
        }

        void Init()
        {
            Background = Brushes.White;
            ClipToBounds = true;
            scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroll.Focusable = false;
            stack = new StackPanel();
            stack.Background = Brushes.White;
            stack.HorizontalAlignment = HorizontalAlignment.Center;
            scroll.Content = stack;
            Children.Add(scroll);
            Children.Add(new AutoHideScrollBars(scroll));
            SizeChanged += delegate { ApplySizes(); };
            Loaded += delegate
            {
                ApplySizes();
                ApplyVisibility();
                if (!initialScrollDone)
                {
                    initialScrollDone = true;
                    // The live page viewer may bring its page into view on first layout;
                    // force the document back to the very top once the template is ready.
                    DispatcherTimer rt = new DispatcherTimer();
                    rt.Interval = TimeSpan.FromMilliseconds(260);
                    rt.Tick += delegate
                    {
                        rt.Stop();
                        scroll.ScrollToVerticalOffset(0);
                        ApplyVisibility();
                    };
                    rt.Start();
                }
            };
            scroll.ScrollChanged += delegate { ApplyVisibility(); };
            IsManipulationEnabled = true;
            ManipulationDelta += OnManipulation;
            PreviewMouseWheel += OnPreviewWheel;

            liveViewer = new FlowDocumentPageViewer();
            liveViewer.Document = liveDoc;
            liveViewer.Background = Brushes.White;
            liveViewer.BorderThickness = new Thickness(0);
            liveViewer.Padding = new Thickness(0);
            liveViewer.Focusable = true;
            liveViewer.Cursor = Cursors.IBeam;
            liveViewer.IsInactiveSelectionHighlightEnabled = true;
            liveViewer.SelectionBrush = new SolidColorBrush(Color.FromArgb(0x80, 0x00, 0x78, 0xD4));
            liveViewer.Visibility = Visibility.Collapsed;
            liveViewer.HorizontalAlignment = HorizontalAlignment.Left;
            liveViewer.VerticalAlignment = VerticalAlignment.Top;
            liveViewer.Loaded += delegate { Dispatcher.BeginInvoke(new Action(delegate { CollapseViewerChrome(); }), DispatcherPriority.Loaded); };
            liveViewer.RequestBringIntoView += delegate(object s, RequestBringIntoViewEventArgs e) { e.Handled = true; };
        }

        void BuildPages()
        {
            for (int i = 0; i < count; i++)
            {
                Border page = new Border();
                page.Background = Brushes.White;
                page.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xDE));
                page.BorderThickness = new Thickness(0, 1, 0, 1);
                page.SnapsToDevicePixels = true;
                Grid cell = new Grid();
                cell.Background = Brushes.White;
                cell.ClipToBounds = true;
                Image img = new Image();
                img.Stretch = Stretch.Fill;
                cell.Children.Add(img);
                page.Child = cell;
                pageImages.Add(img);
                pageCells.Add(cell);
                stack.Children.Add(page);

                if (i < count - 1)
                {
                    Border gap = new Border();
                    gap.Background = new SolidColorBrush(Color.FromRgb(0xEA, 0xEA, 0xF0));
                    gap.Height = 26;
                    stack.Children.Add(gap);
                }
            }
        }

        double GapHeight { get { return count > 1 ? 26 : 0; } }

        void ApplySizes()
        {
            if (ActualWidth <= 0) return;
            double baseScale = ActualWidth / PageWidth;
            double s = baseScale * zoomLevel;
            double pageW = PageWidth * s;
            double pageH = PageHeight * s;
            bool scaleChanged = lastScale > 0 && Math.Abs(s - lastScale) > 1e-9;
            double r = lastScale > 0 ? s / lastScale : 1;
            double vw = scroll.ViewportWidth > 1 ? scroll.ViewportWidth : ActualWidth;
            double vh = scroll.ViewportHeight > 1 ? scroll.ViewportHeight : ActualHeight;
            double centerContentX = scroll.HorizontalOffset + vw / 2;
            double centerContentY = scroll.VerticalOffset + vh / 2;
            lastScale = s;
            stack.Width = pageW;
            foreach (Image img in pageImages)
            {
                img.Width = pageW;
                img.Height = pageH;
            }

            foreach (UIElement child in stack.Children)
            {
                Border gap = child as Border;
                if (gap != null && gap.Height == 26) gap.Width = pageW;
            }
            if (liveViewer != null)
            {
                liveViewer.Width = PageWidth;
                liveViewer.Height = PageHeight;
                liveViewer.LayoutTransform = new ScaleTransform(s, s);
            }
            if (scaleChanged && vw > 1 && vh > 1)
            {
                scroll.ScrollToHorizontalOffset(Math.Max(0, centerContentX * r - vw / 2));
                scroll.ScrollToVerticalOffset(Math.Max(0, centerContentY * r - vh / 2));
            }
            ApplyVisibility();
        }

        void ApplyVisibility()
        {
            if (count == 0) return;
            double pageH = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
            if (pageH <= 0) return;
            double top = scroll.VerticalOffset;
            double bottom = top + Math.Max(scroll.ViewportHeight, ActualHeight);
            int first = Math.Max(0, (int)(top / pageH) - 1);
            int last = Math.Min(count - 1, (int)(bottom / pageH) + 1);
            for (int i = first; i <= last; i++)
            {
                if (pageImages[i].Source != null) continue;
                BitmapSource bmp = GetPageBitmap(i);
                if (bmp != null) pageImages[i].Source = bmp;
            }
            int live = (int)((top + Math.Max(scroll.ViewportHeight, ActualHeight) / 2.0) / pageH);
            if (live < 0) live = 0;
            if (live >= count) live = count - 1;
            ShowLivePage(live);
        }

        void ShowLivePage(int page)
        {
            if (liveViewer == null || count == 0) return;
            if (page < 0) page = 0;
            if (page >= count) page = count - 1;
            if (page == livePage && liveViewer.Parent != null)
            {
                GoLive(page);
                return;
            }
            Grid old = liveViewer.Parent as Grid;
            if (old != null) old.Children.Remove(liveViewer);
            livePage = page;
            Grid cell = pageCells[page];
            cell.Children.Add(liveViewer);
            liveViewer.Visibility = Visibility.Visible;
            GoLive(page);
        }

        void GoLive(int page)
        {
            if (liveViewer == null) return;
            try
            {
                int target = page + 1;
                if (liveViewer.PageCount >= target)
                {
                    liveViewer.GoToPage(target);
                }
                else
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            if (liveViewer.PageCount >= target) liveViewer.GoToPage(target);
                        }
                        catch { }
                    }), DispatcherPriority.Loaded);
                }
            }
            catch { }
        }

        void CollapseViewerChrome()
        {
            try
            {
                DockPanel dp = FindDockPanel(liveViewer);
                if (dp == null) return;
                UIElement keeper = null;
                foreach (UIElement child in dp.Children)
                {
                    if (ContainsDocumentPageView(child)) { keeper = child; break; }
                }
                if (keeper == null) return;
                foreach (UIElement child in dp.Children)
                {
                    if (child != keeper) child.Visibility = Visibility.Collapsed;
                }
            }
            catch { }
        }

        static DockPanel FindDockPanel(DependencyObject d)
        {
            if (d == null) return null;
            DockPanel dp = d as DockPanel;
            if (dp != null) return dp;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                DockPanel r = FindDockPanel(VisualTreeHelper.GetChild(d, i));
                if (r != null) return r;
            }
            return null;
        }

        static bool ContainsDocumentPageView(DependencyObject d)
        {
            if (d == null) return false;
            if (d is System.Windows.Controls.Primitives.DocumentPageView) return true;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                if (ContainsDocumentPageView(VisualTreeHelper.GetChild(d, i))) return true;
            }
            return false;
        }
        public void NextPage()
        {
            double pageH = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
            if (pageH <= 0) return;
            int cur = (int)(scroll.VerticalOffset / pageH);
            double target = (cur + 1) * pageH;
            if (target + pageH > scroll.ExtentHeight) target = Math.Max(0, scroll.ExtentHeight - scroll.ViewportHeight);
            scroll.ScrollToVerticalOffset(target);
        }

        public void PreviousPage()
        {
            double pageH = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
            if (pageH <= 0) return;
            int cur = (int)((scroll.VerticalOffset + 1) / pageH);
            double target = Math.Max(0, (cur - 1) * pageH);
            scroll.ScrollToVerticalOffset(target);
        }

        BitmapSource GetPageBitmap(int i)
        {
            BitmapSource bmp;
            if (cache.TryGetValue(i, out bmp)) return bmp;
            try
            {
                DocumentPage dp = paginator.GetPage(i);
                if (dp == null || dp.Visual == null) return null;
                double sc = 2.0;
                RenderTargetBitmap rtb = new RenderTargetBitmap(
                    Math.Max(1, (int)Math.Ceiling(PageWidth * sc)),
                    Math.Max(1, (int)Math.Ceiling(PageHeight * sc)),
                    96 * sc, 96 * sc, PixelFormats.Pbgra32);
                rtb.Render(dp.Visual);
                rtb.Freeze();
                cache[i] = rtb;
                return rtb;
            }
            catch
            {
                return null;
            }
        }

        void OnPreviewWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                zoomLevel *= e.Delta > 0 ? 1.1 : 1.0 / 1.1;
                if (zoomLevel < 0.5) zoomLevel = 0.5;
                if (zoomLevel > 4.0) zoomLevel = 4.0;
                ApplySizes();
                e.Handled = true;
                return;
            }
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            {
                scroll.ScrollToHorizontalOffset(Math.Max(0, Math.Min(scroll.ScrollableWidth, scroll.HorizontalOffset - e.Delta * 0.4)));
            }
            else
            {
                scroll.ScrollToVerticalOffset(Math.Max(0, Math.Min(scroll.ScrollableHeight, scroll.VerticalOffset - e.Delta * 0.4)));
            }
            e.Handled = true;
        }

        void OnManipulation(object sender, ManipulationDeltaEventArgs e)
        {
            double sx = e.DeltaManipulation.Scale.X;
            if (sx > 0 && Math.Abs(sx - 1.0) > 0.0005)
            {
                zoomLevel *= sx;
                if (zoomLevel < 0.5) zoomLevel = 0.5;
                if (zoomLevel > 4.0) zoomLevel = 4.0;
                ApplySizes();
            }
            e.Handled = true;
        }
    }
    public sealed class OfficePageViewer : Grid
    {
        ScrollViewer scroll;
        StackPanel stack;
        readonly DocumentPaginator paginator;
        readonly List<BitmapSource> images;
        readonly Dictionary<int, BitmapSource> cache = new Dictionary<int, BitmapSource>();
        readonly List<Image> pageImages = new List<Image>();
        readonly List<Canvas> pageOverlays = new List<Canvas>();
        Func<int, Canvas> pageOverlayFactory;
        readonly int count;
        double zoomLevel = 1;
        double lastScale = -1;
        bool initialScrollDone;
        double PageWidth;
        double PageHeight;
        bool dragging;
        Point dragStart;

        public double PageWidthValue { get { return PageWidth; } }
        public double PageHeightValue { get { return PageHeight; } }
        public int PageCount { get { return count; } }

        public int CurrentPageIndex
        {
            get
            {
                try
                {
                    double ph = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
                    if (ph <= 0 || count <= 0) return 0;
                    int i = (int)(scroll.VerticalOffset / ph);
                    if (i < 0) i = 0;
                    if (i >= count) i = count - 1;
                    return i;
                }
                catch { return 0; }
            }
        }

        public void GoToPage(int index)
        {
            try
            {
                if (count <= 0) return;
                double ph = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
                if (ph <= 0) return;
                if (index < 0) index = 0;
                if (index >= count) index = count - 1;
                scroll.ScrollToVerticalOffset(index * ph);
            }
            catch { }
        }
        public double PageWidthPublic { get { return PageWidth; } }
        public double PageHeightPublic { get { return PageHeight; } }

        public void ScrollHorizontalByWheel(double amount)
        {
            try
            {
                if (scroll == null || scroll.ScrollableWidth <= 0.5) return;
                double target = scroll.HorizontalOffset + amount;
                if (target < 0) target = 0;
                if (target > scroll.ScrollableWidth) target = scroll.ScrollableWidth;
                scroll.ScrollToHorizontalOffset(target);
            }
            catch { }
        }

        public OfficePageViewer(DocumentPaginator pag, double pageWidth, double pageHeight)
            : this(pag, pageWidth, pageHeight, null)
        {
        }

        public OfficePageViewer(DocumentPaginator pag, double pageWidth, double pageHeight, Func<int, Canvas> overlayFactory)
        {
            paginator = pag;
            pageOverlayFactory = overlayFactory;
            int c = 0;
            try { c = pag.PageCount; } catch { c = 0; }
            count = c;
            Init(pageWidth, pageHeight);
            BuildPages();
        }

        public OfficePageViewer(List<BitmapSource> pages, double pageWidth, double pageHeight)
            : this(pages, pageWidth, pageHeight, null)
        {
        }

        public OfficePageViewer(List<BitmapSource> pages, double pageWidth, double pageHeight, Func<int, Canvas> overlayFactory)
        {
            images = pages != null ? pages : new List<BitmapSource>();
            pageOverlayFactory = overlayFactory;
            count = images.Count;
            Init(pageWidth, pageHeight);
            BuildPages();
        }

        void Init(double pageWidth, double pageHeight)
        {
            PageWidth = pageWidth > 0 ? pageWidth : 674;
            PageHeight = pageHeight > 0 ? pageHeight : 1028;
            Background = Brushes.White;
            ClipToBounds = true;
            scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroll.Focusable = false;
            stack = new StackPanel();
            stack.Background = Brushes.White;
            stack.HorizontalAlignment = HorizontalAlignment.Center;
            scroll.Content = stack;
            Children.Add(scroll);
            Children.Add(new AutoHideScrollBars(scroll));

            SizeChanged += delegate { ApplySizes(); };
            Loaded += delegate
            {
                ApplySizes();
                ApplyVisibility();
                if (!initialScrollDone)
                {
                    initialScrollDone = true;
                    // The live page viewer may bring its page into view on first layout;
                    // force the document back to the very top once the template is ready.
                    DispatcherTimer rt = new DispatcherTimer();
                    rt.Interval = TimeSpan.FromMilliseconds(260);
                    rt.Tick += delegate
                    {
                        rt.Stop();
                        scroll.ScrollToVerticalOffset(0);
                        ApplyVisibility();
                    };
                    rt.Start();
                }
            };
            scroll.ScrollChanged += delegate { ApplyVisibility(); };
            IsManipulationEnabled = true;
            ManipulationDelta += OnManipulation;
            PreviewMouseWheel += OnPreviewWheel;
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (scroll.ActualWidth <= 0) return;
                // Clicks on the overlay scrollbar thumbs must not start page panning (keeps the
                // normal arrow cursor and the thumb's own mouse capture).
                for (DependencyObject d = e.OriginalSource as DependencyObject; d != null && d != this; d = VisualTreeHelper.GetParent(d))
                {
                    if (d is AutoHideScrollBars) return;
                }
                dragging = true;
                dragStart = e.GetPosition(this);
                Cursor = HandCursor.Open;
                CaptureMouse();
                e.Handled = true;
            };
            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!dragging) return;
                Point p = e.GetPosition(this);
                double dx = p.X - dragStart.X, dy = p.Y - dragStart.Y;
                dragStart = p;
                scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - dx);
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset - dy);
            };
            MouseLeftButtonUp += delegate
            {
                dragging = false;
                Cursor = null;
                ReleaseMouseCapture();
            };
        }

        void BuildPages()
        {
            for (int i = 0; i < count; i++)
            {
                Border page = new Border();
                page.Background = Brushes.White;
                page.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xDE));
                page.BorderThickness = new Thickness(0, 1, 0, 1);
                page.SnapsToDevicePixels = true;
                Image img = new Image();
                img.Stretch = Stretch.Fill;
                img.Source = images != null && i < images.Count ? images[i] : null;
                Grid pageRoot = new Grid();
                pageRoot.Background = Brushes.White;
                pageRoot.ClipToBounds = true;
                pageRoot.Children.Add(img);
                if (pageOverlayFactory != null)
                {
                    try
                    {
                        Canvas overlay = pageOverlayFactory(i);
                        if (overlay != null)
                        {
                            overlay.Width = PageWidth;
                            overlay.Height = PageHeight;
                            overlay.HorizontalAlignment = HorizontalAlignment.Left;
                            overlay.VerticalAlignment = VerticalAlignment.Top;
                            pageRoot.Children.Add(overlay);
                            pageOverlays.Add(overlay);
                        }
                    }
                    catch { }
                }
                page.Child = pageRoot;
                pageImages.Add(img);
                stack.Children.Add(page);

                if (i < count - 1)
                {
                    Border gap = new Border();
                    gap.Background = new SolidColorBrush(Color.FromRgb(0xEA, 0xEA, 0xF0));
                    gap.Height = 26;
                    stack.Children.Add(gap);
                }
            }
        }

        double GapHeight { get { return count > 1 ? 26 : 0; } }

        void ApplySizes()
        {
            if (ActualWidth <= 0) return;
            double baseScale = ActualWidth / PageWidth;
            double s = baseScale * zoomLevel;
            double pageW = PageWidth * s;
            double pageH = PageHeight * s;
            bool scaleChanged = lastScale > 0 && Math.Abs(s - lastScale) > 1e-9;
            double r = lastScale > 0 ? s / lastScale : 1;
            double vw = scroll.ViewportWidth > 1 ? scroll.ViewportWidth : ActualWidth;
            double vh = scroll.ViewportHeight > 1 ? scroll.ViewportHeight : ActualHeight;
            double centerContentX = scroll.HorizontalOffset + vw / 2;
            double centerContentY = scroll.VerticalOffset + vh / 2;
            lastScale = s;
            stack.Width = pageW;
            foreach (Image img in pageImages)
            {
                img.Width = pageW;
                img.Height = pageH;
            }
            foreach (Canvas ov in pageOverlays)
            {
                ov.LayoutTransform = new ScaleTransform(s, s);
            }
            foreach (UIElement child in stack.Children)
            {
                Border gap = child as Border;
                if (gap != null && gap.Height == 26)
                {
                    gap.Width = pageW;
                }
            }
            if (scaleChanged && vw > 1 && vh > 1)
            {
                // Keep the document point at the viewport centre fixed while zooming.
                scroll.ScrollToHorizontalOffset(Math.Max(0, centerContentX * r - vw / 2));
                scroll.ScrollToVerticalOffset(Math.Max(0, centerContentY * r - vh / 2));
            }
            ApplyVisibility();
        }

        void ApplyVisibility()
        {
            if (paginator == null || count == 0) return;
            double pageH = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
            if (pageH <= 0) return;
            double top = scroll.VerticalOffset;
            double bottom = top + Math.Max(scroll.ViewportHeight, ActualHeight);
            int first = Math.Max(0, (int)(top / pageH) - 1);
            int last = Math.Min(count - 1, (int)(bottom / pageH) + 1);
            for (int i = first; i <= last; i++)
            {
                if (pageImages[i].Source != null) continue;
                BitmapSource bmp = GetPageBitmap(i);
                if (bmp != null) pageImages[i].Source = bmp;
            }
        }

        public void NextPage()
        {
            double pageH = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
            if (pageH <= 0) return;
            int cur = (int)(scroll.VerticalOffset / pageH);
            double target = (cur + 1) * pageH;
            if (target + pageH > scroll.ExtentHeight) target = Math.Max(0, scroll.ExtentHeight - scroll.ViewportHeight);
            scroll.ScrollToVerticalOffset(target);
        }

        public void PreviousPage()
        {
            double pageH = PageHeight * (ActualWidth / PageWidth * zoomLevel) + GapHeight;
            if (pageH <= 0) return;
            int cur = (int)((scroll.VerticalOffset + 1) / pageH);
            double target = Math.Max(0, (cur - 1) * pageH);
            scroll.ScrollToVerticalOffset(target);
        }

        BitmapSource GetPageBitmap(int i)
        {
            if (paginator == null)
            {
                return images != null && i >= 0 && i < images.Count ? images[i] : null;
            }
            BitmapSource bmp;
            if (cache.TryGetValue(i, out bmp)) return bmp;
            try
            {
                DocumentPage dp = paginator.GetPage(i);
                if (dp == null || dp.Visual == null) return null;
                double sc = 2.0;
                RenderTargetBitmap rtb = new RenderTargetBitmap(
                    Math.Max(1, (int)Math.Ceiling(PageWidth * sc)),
                    Math.Max(1, (int)Math.Ceiling(PageHeight * sc)),
                    96 * sc, 96 * sc, PixelFormats.Pbgra32);
                rtb.Render(dp.Visual);
                rtb.Freeze();
                cache[i] = rtb;
                return rtb;
            }
            catch
            {
                return null;
            }
        }

        void OnPreviewWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            {
                if (e.Delta == 0) { e.Handled = true; return; }
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                    ScrollHorizontalByWheel(-e.Delta * 0.4);
                else
                    scroll.ScrollToVerticalOffset(Math.Max(0, Math.Min(scroll.ScrollableHeight, scroll.VerticalOffset - e.Delta * 0.4)));
                e.Handled = true;
                return;
            }
            zoomLevel *= e.Delta > 0 ? 1.1 : 1.0 / 1.1;
            if (zoomLevel < 0.5) zoomLevel = 0.5;
            if (zoomLevel > 4.0) zoomLevel = 4.0;
            ApplySizes();
            e.Handled = true;
        }

        void OnManipulation(object sender, ManipulationDeltaEventArgs e)
        {
            double sx = e.DeltaManipulation.Scale.X;
            if (sx > 0 && Math.Abs(sx - 1.0) > 0.0005)
            {
                zoomLevel *= sx;
                if (zoomLevel < 0.5) zoomLevel = 0.5;
                if (zoomLevel > 4.0) zoomLevel = 4.0;
                ApplySizes();
            }
            e.Handled = true;
        }
    }

}
