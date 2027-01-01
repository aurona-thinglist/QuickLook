using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickLook
{
    /// <summary>
    /// Builds a horizontal filmstrip of frames with ffmpeg (reliable, unlike MediaPlayer DrawVideo).
    /// </summary>
    internal static class Filmstrip
    {
        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        public static BitmapSource Build(string path, int count, int height)
        {
            try
            {
                string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
                if (!File.Exists(ffmpeg)) return null;

                double totalSeconds = GetDuration(path);
                if (totalSeconds < 1) return null;

                string temp = Path.Combine(Path.GetTempPath(), "qlfilm_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temp);
                try
                {
                    int tw = Math.Max(64, height * 16 / 9);
                    List<string> frames = new List<string>();
                    // Extract frames in parallel so the filmstrip appears much sooner.
                    System.Threading.Tasks.Parallel.For(0, count, delegate(int i)
                    {
                        double sec = totalSeconds * (i + 0.5) / count;
                        string outFile = Path.Combine(temp, "f" + i + ".jpg");
                        string args = string.Format(
                            "-y -hide_banner -loglevel error -ss {0:0.###} -i \"{1}\" -frames:v 1 -vf \"scale=-1:{2}\" \"{3}\"",
                            sec, path, height, outFile);
                        RunQuick(ffmpeg, args);
                    });
                    for (int i = 0; i < count; i++)
                    {
                        string outFile = Path.Combine(temp, "f" + i + ".jpg");
                        if (File.Exists(outFile)) frames.Add(outFile);
                    }
                    if (frames.Count == 0) return null;

                    using (Bitmap strip = new Bitmap(frames.Count * tw, height))
                    {
                        using (Graphics g = Graphics.FromImage(strip))
                        {
                            g.Clear(System.Drawing.Color.Black);
                            for (int i = 0; i < frames.Count; i++)
                            {
                                using (Image img = Image.FromFile(frames[i]))
                                {
                                    g.DrawImage(img, i * tw, 0, tw, height);
                                }
                            }
                        }
                        IntPtr hbmp = strip.GetHbitmap();
                        try
                        {
                            BitmapSource bs = Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            bs.Freeze();
                            return bs;
                        }
                        finally
                        {
                            DeleteObject(hbmp);
                        }
                    }
                }
                finally
                {
                    try { Directory.Delete(temp, true); } catch { }
                }
            }
            catch
            {
                return null;
            }
        }

        public static double GetDuration(string path)
        {
            try
            {
                string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
                if (!File.Exists(ffmpeg)) return 0;

                ProcessStartInfo psi = new ProcessStartInfo(ffmpeg, "-hide_banner -i \"" + path + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardError = true;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    string err = p.StandardError.ReadToEnd();
                    p.WaitForExit(8000);
                    System.Text.RegularExpressions.Match m =
                        System.Text.RegularExpressions.Regex.Match(err, @"Duration:\s*(\d+):(\d+):(\d+)\.(\d+)");
                    if (m.Success)
                    {
                        return int.Parse(m.Groups[1].Value) * 3600
                            + int.Parse(m.Groups[2].Value) * 60
                            + int.Parse(m.Groups[3].Value)
                            + int.Parse(m.Groups[4].Value) / 100.0;
                    }
                }
            }
            catch
            {
            }
            return 0;
        }

        static void RunQuick(string exe, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardError = true;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(8000);
                    if (!p.HasExited)
                    {
                        try { p.Kill(); } catch { }
                    }
                }
            }
            catch
            {
            }
        }
    }
}
