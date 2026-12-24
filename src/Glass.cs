using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace QuickLook
{
    /// <summary>
    /// Grabs the screen under the preview window and turns it into a blurred backdrop,
    /// which approximates the macOS quick-look frosted glass without Acrylic/DWM tricks.
    /// </summary>
    internal static class Glass
    {
        [DllImport("user32.dll")]
        static extern uint GetDpiForSystem();

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        /// <summary>
        /// Warm up GDI+ / WIC paths used by the backdrop blur so the first preview is not slow.
        /// </summary>
        public static void Prewarm()
        {
            try
            {
                CaptureBlurred(new Rect(0, 0, 120, 120));
            }
            catch
            {
            }
        }

        public static BitmapSource CaptureBlurred(Rect dipRect)
        {
            try
            {
                double scale = GetScale();
                int x = (int)Math.Round(dipRect.Left * scale);
                int y = (int)Math.Round(dipRect.Top * scale);
                int w = Math.Max(4, (int)Math.Round(dipRect.Width * scale));
                int h = Math.Max(4, (int)Math.Round(dipRect.Height * scale));

                using (Bitmap src = new Bitmap(w, h))
                {
                    using (Graphics g = Graphics.FromImage(src))
                    {
                        g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h));
                    }
                    int sw = Math.Max(2, w / 4);
                    int sh = Math.Max(2, h / 4);
                    using (Bitmap small = new Bitmap(sw, sh))
                    {
                        using (Graphics g = Graphics.FromImage(small))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                            g.DrawImage(src, 0, 0, sw, sh);
                        }
                        BoxBlur(small, 3);
                        return ToBitmapSource(small);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("glass capture failed: " + ex);
                return null;
            }
        }

        static double GetScale()
        {
            try
            {
                uint dpi = GetDpiForSystem();
                if (dpi > 0) return dpi / 96.0;
            }
            catch
            {
            }
            return 1.0;
        }

        static BitmapSource ToBitmapSource(Bitmap bmp)
        {
            IntPtr hbmp = bmp.GetHbitmap();
            try
            {
                BitmapSource bs = Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                bs.Freeze();
                return bs;
            }
            finally
            {
                DeleteObject(hbmp);
            }
        }

        static void BoxBlur(Bitmap bmp, int passes)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            int bytes = stride * h;
            byte[] buf = new byte[bytes];
            byte[] tmp = new byte[bytes];
            Marshal.Copy(data.Scan0, buf, 0, bytes);

            for (int pass = 0; pass < passes; pass++)
            {
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int sb = 0, sg = 0, sr = 0, n = 0;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx;
                            if (xx < 0 || xx >= w) continue;
                            int i = row + xx * 4;
                            sb += buf[i]; sg += buf[i + 1]; sr += buf[i + 2];
                            n++;
                        }
                        int o = row + x * 4;
                        tmp[o] = (byte)(sb / n);
                        tmp[o + 1] = (byte)(sg / n);
                        tmp[o + 2] = (byte)(sr / n);
                        tmp[o + 3] = 255;
                    }
                }

                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int sb = 0, sg = 0, sr = 0, n = 0;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int yy = y + dy;
                            if (yy < 0 || yy >= h) continue;
                            int i = yy * stride + x * 4;
                            sb += tmp[i]; sg += tmp[i + 1]; sr += tmp[i + 2];
                            n++;
                        }
                        int o = row + x * 4;
                        buf[o] = (byte)(sb / n);
                        buf[o + 1] = (byte)(sg / n);
                        buf[o + 2] = (byte)(sr / n);
                        buf[o + 3] = 255;
                    }
                }
            }

            Marshal.Copy(buf, 0, data.Scan0, bytes);
            bmp.UnlockBits(data);
        }
    }
}
