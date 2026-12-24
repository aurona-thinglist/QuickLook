using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace QuickLook
{
    /// <summary>
    /// A custom open-hand ("grab") cursor drawn at runtime as a .cur byte stream, used when
    /// dragging a zoomed image or document around.
    /// </summary>
    internal static class HandCursor
    {
        static Cursor openHand;
        static bool failed;

        public static Cursor Open
        {
            get
            {
                if (openHand == null && !failed)
                {
                    try
                    {
                        openHand = Build();
                    }
                    catch
                    {
                        failed = true;
                    }
                }
                return openHand ?? System.Windows.Input.Cursors.Hand;
            }
        }

        static void Round(Graphics g, Brush fill, Pen pen, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(x, y, r * 2, r * 2, 180, 90);
                path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
                path.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
                path.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
                path.CloseFigure();
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
        }

        static Cursor Build()
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(System.Drawing.Color.Transparent);
                    using (SolidBrush fill = new SolidBrush(System.Drawing.Color.FromArgb(255, 255, 255, 255)))
                    using (Pen pen = new Pen(System.Drawing.Color.FromArgb(255, 42, 42, 48), 1.6f))
                    {
                        Round(g, fill, pen, 9.5f, 14f, 14f, 14f, 5f);   // palm
                        Round(g, fill, pen, 9.5f, 5f, 3.6f, 12f, 1.8f);  // index
                        Round(g, fill, pen, 13.4f, 2.5f, 3.7f, 14f, 1.8f); // middle
                        Round(g, fill, pen, 17.4f, 5f, 3.7f, 12f, 1.8f);  // ring
                        Round(g, fill, pen, 21.2f, 8.5f, 3.4f, 9f, 1.7f); // pinky
                        Round(g, fill, pen, 5.2f, 13.5f, 4.5f, 8.5f, 2.2f); // thumb
                    }
                }
                byte[] cur = ToCur(bmp, 15, 13);
                return new Cursor(new MemoryStream(cur));
            }
        }

        static byte[] ToCur(Bitmap bmp, int hotX, int hotY)
        {
            int w = bmp.Width, h = bmp.Height;
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] pixels = new byte[Math.Abs(data.Stride) * h];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            int stride = data.Stride;
            bmp.UnlockBits(data);

            // XOR DIB rows (bottom-up, BGRA)
            int xorSize = w * h * 4;
            // AND mask: 1 bit per pixel, rows padded to 4 bytes
            int maskStride = ((w + 31) / 32) * 4;
            int maskSize = maskStride * h;

            byte[] image = new byte[40 + xorSize + maskSize]; // BITMAPINFOHEADER + XOR + AND
            using (MemoryStream ms = new MemoryStream(image))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write((uint)40);         // biSize
                bw.Write((int)w);           // biWidth
                bw.Write((int)(h * 2));     // biHeight (XOR + AND)
                bw.Write((ushort)1);        // biPlanes
                bw.Write((ushort)32);       // biBitCount
                bw.Write((uint)0);          // biCompression
                bw.Write((uint)(xorSize + maskSize));
                bw.Write((int)0); bw.Write((int)0); bw.Write((uint)0); bw.Write((uint)0);
                // XOR rows bottom-up
                for (int y = h - 1; y >= 0; y--)
                {
                    bw.Write(pixels, y * stride, w * 4);
                }
                // AND mask: transparent pixels -> 1
                byte[] maskRow = new byte[maskStride];
                for (int y = h - 1; y >= 0; y--)
                {
                    Array.Clear(maskRow, 0, maskSize > 0 ? maskStride : 0);
                    for (int x = 0; x < w; x++)
                    {
                        byte a = pixels[y * stride + x * 4 + 3];
                        if (a == 0)
                        {
                            maskRow[x / 8] |= (byte)(0x80 >> (x % 8));
                        }
                    }
                    bw.Write(maskRow);
                }
            }

            using (MemoryStream outMs = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(outMs))
            {
                // ICONDIR
                bw.Write((ushort)0);  // reserved
                bw.Write((ushort)2);  // type: cursor
                bw.Write((ushort)1);  // count
                // ICONDIRENTRY
                bw.Write((byte)w);
                bw.Write((byte)h);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)hotX);
                bw.Write((ushort)hotY);
                bw.Write((uint)image.Length);
                bw.Write((uint)22); // offset: 6 + 16
                bw.Write(image);
                return outMs.ToArray();
            }
        }
    }
}
