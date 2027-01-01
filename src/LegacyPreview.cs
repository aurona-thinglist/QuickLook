using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using Microsoft.Win32;

namespace QuickLook
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct QLRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [ComImport, Guid("8895b1c6-b41f-4c1c-a562-0d564250836f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPreviewHandler
    {
        [PreserveSig] int SetWindow(IntPtr hwnd, ref QLRect rect);
        [PreserveSig] int SetRect(ref QLRect rect);
        [PreserveSig] int DoPreview();
        [PreserveSig] int Unload();
        [PreserveSig] int SetFocus();
        [PreserveSig] int QueryFocus(out IntPtr phwnd);
        [PreserveSig] int TranslateAccelerator(IntPtr pmsg);
    }

    [ComImport, Guid("b7d14566-0509-4cce-a71f-0a554233bd9b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IInitializeWithFile
    {
        [PreserveSig] int Initialize([MarshalAs(UnmanagedType.LPWStr)] string pszFilePath, uint grfMode);
    }

    [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IInitializeWithStream
    {
        [PreserveSig] int Initialize([MarshalAs(UnmanagedType.Interface)] IStream pstream, uint grfMode);
    }

    [ComImport, Guid("7f73be3f-fb79-493c-a6c7-7ee14e245841"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IInitializeWithItem
    {
        [PreserveSig] int Initialize([MarshalAs(UnmanagedType.IUnknown)] object psiItem, uint grfMode);
    }
    internal static class LegacyPreview
    {
        public static LegacyPreviewHost Current;

        const string PreviewHandlerKey = @"ShellEx\{8895b1c6-b41f-4c1c-a562-0d564250836f}";

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        internal static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        internal static extern int SHCreateStreamOnFileEx(string pszFile, uint grfMode, uint dwAttributes, bool fCreate, IntPtr pstmTemplate, out IStream ppstm);

        public static string GetPreviewHandlerClsid(string ext)
        {
            try
            {
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(ext + @"\" + PreviewHandlerKey))
                {
                    if (k == null) return null;
                    string v = k.GetValue("") as string;
                    if (string.IsNullOrEmpty(v)) return null;
                    Guid g;
                    if (!Guid.TryParse(v, out g)) return null;
                    return v;
                }
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Hosts Microsoft Office's own preview handler (the same renderer Explorer's preview pane
    /// uses) directly inside the preview window, without converting the file to a new format.
    /// </summary>
    internal sealed class LegacyPreviewHost : WindowsFormsHost
    {
        readonly LegacyPanel panel;

        public LegacyPreviewHost(string path)
        {
            panel = new LegacyPanel(path);
            Child = panel;
        }

        public void UnloadPreview()
        {
            try { panel.UnloadPreview(); } catch { }
        }
    }

    internal sealed class LegacyPanel : Panel
    {
        readonly string path;
        object comObj;
        IPreviewHandler handler;
        bool previewStarted;
        bool failed;
        bool unloaded;

        public LegacyPanel(string path)
        {
            this.path = path;
            BackColor = Color.White;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            StartPreview();
        }

        void ShowFailure(string message)
        {
            failed = true;
            try
            {
                Label lbl = new Label();
                lbl.Dock = DockStyle.Fill;
                lbl.TextAlign = ContentAlignment.MiddleCenter;
                lbl.ForeColor = Color.FromArgb(0x8E, 0x8E, 0x93);
                lbl.Font = new Font("Microsoft YaHei UI", 10f);
                lbl.Text = message;
                lbl.BackColor = Color.White;
                Controls.Add(lbl);
            }
            catch { }
        }

        QLRect ClientRect()
        {
            QLRect r = new QLRect();
            r.Left = 0;
            r.Top = 0;
            r.Right = Math.Max(1, ClientSize.Width);
            r.Bottom = Math.Max(1, ClientSize.Height);
            return r;
        }

        void StartPreview()
        {
            if (failed || unloaded) return;
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                string clsid = LegacyPreview.GetPreviewHandlerClsid(ext);
                if (clsid == null)
                {
                    Log.Write("legacy preview: no preview handler registered for " + ext);
                    ShowFailure("无法预览该旧版格式（.doc / .xls / .ppt）。\n需要本机安装 Microsoft Office。");
                    return;
                }
                comObj = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(clsid)));
                handler = comObj as IPreviewHandler;
                if (handler == null)
                {
                    Log.Write("legacy preview: CLSID has no IPreviewHandler: " + clsid);
                    ShowFailure("无法预览该旧版格式（.doc / .xls / .ppt）。\n需要本机安装 Microsoft Office。");
                    return;
                }

                bool inited = false;
                IInitializeWithFile withFile = comObj as IInitializeWithFile;
                if (withFile != null)
                {
                    int hr = withFile.Initialize(path, 0);
                    if (hr == 0) inited = true;
                    else Log.Write("legacy preview: IInitializeWithFile hr=0x" + hr.ToString("X8"));
                }
                if (!inited)
                {
                    IInitializeWithStream withStream = comObj as IInitializeWithStream;
                    if (withStream != null)
                    {
                        IStream stream = null;
                        int hr = LegacyPreview.SHCreateStreamOnFileEx(path, 0x40, 0, false, IntPtr.Zero, out stream);
                        if (hr == 0 && stream != null)
                        {
                            int hr2 = withStream.Initialize(stream, 0);
                            if (hr2 == 0) inited = true;
                            else Log.Write("legacy preview: IInitializeWithStream.Initialize hr=0x" + hr2.ToString("X8"));
                        }
                        else
                        {
                            Log.Write("legacy preview: SHCreateStreamOnFileEx hr=0x" + hr.ToString("X8"));
                        }
                    }
                }
                if (!inited)
                {
                    IInitializeWithItem withItem = comObj as IInitializeWithItem;
                    if (withItem != null)
                    {
                        Guid iid = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
                        object item = null;
                        int hr = LegacyPreview.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item);
                        if (hr == 0 && item != null)
                        {
                            int hr3 = withItem.Initialize(item, 0);
                            if (hr3 == 0) inited = true;
                            else Log.Write("legacy preview: IInitializeWithItem.Initialize hr=0x" + hr3.ToString("X8"));
                        }
                        else
                        {
                            Log.Write("legacy preview: SHCreateItemFromParsingName hr=0x" + hr.ToString("X8"));
                        }
                    }
                    else
                    {
                        Log.Write("legacy preview: no IInitializeWithItem");
                    }
                }
                if (!inited)
                {
                    ShowFailure("无法读取该旧版格式文件。");
                    return;
                }

                QLRect rect = ClientRect();
                int sw = handler.SetWindow(Handle, ref rect);
                int dp = handler.DoPreview();
                previewStarted = true;
                Log.Write("legacy preview: handler " + clsid + " SetWindow=0x" + sw.ToString("X8") + " DoPreview=0x" + dp.ToString("X8"));
            }
            catch (Exception ex)
            {
                Log.Write("legacy preview failed: " + ex.Message);
                ShowFailure("无法预览该旧版格式（.doc / .xls / .ppt）。\n需要本机安装 Microsoft Office。");
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (handler != null && previewStarted)
            {
                try
                {
                    QLRect rect = ClientRect();
                    handler.SetRect(ref rect);
                }
                catch { }
            }
        }

        public void UnloadPreview()
        {
            if (unloaded) return;
            unloaded = true;
            try { if (handler != null && previewStarted) handler.Unload(); } catch { }
            try { if (comObj != null && Marshal.IsComObject(comObj)) Marshal.FinalReleaseComObject(comObj); } catch { }
            handler = null;
            comObj = null;
            previewStarted = false;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            UnloadPreview();
            base.OnHandleDestroyed(e);
        }
    }
}
