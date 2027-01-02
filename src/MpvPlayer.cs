using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace QuickLook
{
    /// <summary>
    /// Tiny libmpv wrapper used as a direct-playback fallback for codecs the WPF
    /// MediaElement (legacy WMP pipeline) cannot play, e.g. AV1 1080p.
    /// Video is rendered by mpv into the HWND passed as "wid".
    /// </summary>
    internal sealed class MpvPlayer : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetDllDirectory(string lpPathName);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr mpv_create();
        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int mpv_initialize(IntPtr ctx);
        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int mpv_set_option_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string data);
        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int mpv_command_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string args);
        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int mpv_get_property(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format, out double data);
        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int mpv_get_property(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format, out long data);
        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int mpv_get_property(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format, out int data);
        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void mpv_terminate_destroy(IntPtr ctx);

        static readonly object dllLock = new object();
        static bool dllDirSet;

        static MpvPlayer()
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools");
                if (Directory.Exists(dir))
                {
                    lock (dllLock)
                    {
                        if (!dllDirSet)
                        {
                            SetDllDirectory(dir);
                            dllDirSet = true;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        public static bool IsAvailable
        {
            get
            {
                try
                {
                    return File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "libmpv-2.dll"));
                }
                catch
                {
                    return false;
                }
            }
        }

        IntPtr ctx;

        public MpvPlayer(IntPtr wid, string path)
        {
            ctx = mpv_create();
            if (ctx == IntPtr.Zero) throw new InvalidOperationException("mpv_create failed");
            SetOption("wid", wid.ToInt64().ToString(CultureInfo.InvariantCulture));
            SetOption("vo", "gpu");
            GpuAcceleration.Load();
            SetOption("hwdec", GpuAcceleration.Enabled ? "auto-safe" : "no");
            Log.Write("mpv hwdec=" + (GpuAcceleration.Enabled ? "auto-safe" : "no"));
            SetOption("config", "no");
            SetOption("terminal", "no");
            SetOption("msg-level", "all=no");
            SetOption("osc", "no");
            SetOption("osd-level", "0");
            SetOption("osd-on-seek", "no");
            SetOption("input-default-bindings", "no");
            SetOption("input-vo-keyboard", "no");
            SetOption("load-scripts", "no");
            SetOption("audio-display", "no");
            SetOption("force-window", "yes");
            SetOption("keep-open", "no");
            SetOption("sub-auto", "no");
            SetOption("sid", "no");
            SetOption("cursor-autohide", "no");
            int hr = mpv_initialize(ctx);
            if (hr < 0)
            {
                Dispose();
                throw new InvalidOperationException("mpv_initialize failed: " + hr);
            }
            string q = "\"" + path.Replace("\\", "/").Replace("\"", "\\\"") + "\"";
            Command("loadfile " + q + " replace");
            Command("set pause no");
        }

        void SetOption(string name, string value)
        {
            try { mpv_set_option_string(ctx, name, value); } catch { }
        }

        void Command(string args)
        {
            try
            {
                if (ctx != IntPtr.Zero) mpv_command_string(ctx, args);
            }
            catch
            {
            }
        }

        public double GetDuration()
        {
            if (ctx == IntPtr.Zero) return 0;
            try
            {
                double v;
                if (mpv_get_property(ctx, "duration", 5, out v) < 0) return 0;
                if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) return 0;
                return v;
            }
            catch
            {
                return 0;
            }
        }

        public double GetPosition()
        {
            if (ctx == IntPtr.Zero) return 0;
            try
            {
                double v;
                if (mpv_get_property(ctx, "time-pos", 5, out v) < 0) return 0;
                if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) return 0;
                return v;
            }
            catch
            {
                return 0;
            }
        }

        public void GetVideoSize(out int w, out int h)
        {
            w = 0;
            h = 0;
            if (ctx == IntPtr.Zero) return;
            try
            {
                long lw, lh;
                if (mpv_get_property(ctx, "dwidth", 4, out lw) >= 0 && lw > 0 && lw < 100000) w = (int)lw;
                if (mpv_get_property(ctx, "dheight", 4, out lh) >= 0 && lh > 0 && lh < 100000) h = (int)lh;
            }
            catch
            {
            }
        }

        public bool IsEof()
        {
            if (ctx == IntPtr.Zero) return false;
            try
            {
                int v;
                return mpv_get_property(ctx, "eof-reached", 3, out v) >= 0 && v != 0;
            }
            catch
            {
                return false;
            }
        }

        public void Play() { Command("set pause no"); }
        public void Pause() { Command("set pause yes"); }
        public void SeekRelative(double seconds) { Command("seek " + seconds.ToString("0.###", CultureInfo.InvariantCulture)); }
        public void SeekAbsolute(double seconds) { Command("seek " + seconds.ToString("0.###", CultureInfo.InvariantCulture) + " absolute"); }
        public void SetVolume(double volume01) { Command("set volume " + (Math.Max(0, Math.Min(1, volume01)) * 100).ToString("0.#", CultureInfo.InvariantCulture)); }
        public void SetMuted(bool mute) { Command("set mute " + (mute ? "yes" : "no")); }

        public void Dispose()
        {
            IntPtr c = ctx;
            ctx = IntPtr.Zero;
            if (c != IntPtr.Zero)
            {
                try { mpv_terminate_destroy(c); } catch { }
            }
        }
    }
}