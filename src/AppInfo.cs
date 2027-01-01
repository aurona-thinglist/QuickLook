using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace QuickLook
{
    /// <summary>
    /// Default-app lookup, sharing and shell helpers.
    /// </summary>
    internal static class AppInfo
    {
        [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int AssocQueryString(int flags, int str, string pszAssoc, string pszExtra, System.Text.StringBuilder pszOut, ref uint pcchOut);

        const int ASSOCSTR_FRIENDLYAPPNAME = 4;

        public static string GetDefaultAppName(string path)
        {
            string ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext)) return "默认应用";

            try
            {
                uint size = 1024;
                System.Text.StringBuilder sb = new System.Text.StringBuilder((int)size);
                int hr = AssocQueryString(0, ASSOCSTR_FRIENDLYAPPNAME, ext, null, sb, ref size);
                if (hr == 0 && sb.Length > 0)
                {
                    string friendlyName = sb.ToString().Trim();
                    if (friendlyName.Length > 0) return friendlyName;
                }
            }
            catch (Exception ex)
            {
                Log.Write("AssocQueryString failed: " + ex.Message);
            }

            return GetDefaultAppNameFromRegistry(ext);
        }

        static string GetDefaultAppNameFromRegistry(string ext)
        {
            ext = ext.ToLowerInvariant();
            string progId = null;
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + ext + @"\UserChoice"))
                {
                    if (k != null) progId = k.GetValue("ProgId") as string;
                }
            }
            catch
            {
            }
            if (string.IsNullOrEmpty(progId))
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(ext))
                    {
                        if (k != null) progId = k.GetValue(null) as string;
                    }
                }
                catch
                {
                }
            }
            if (string.IsNullOrEmpty(progId)) return "默认应用";

            string friendly = null;
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(progId))
                {
                    if (k != null) friendly = k.GetValue(null) as string;
                }
            }
            catch
            {
            }
            if (!string.IsNullOrEmpty(friendly) && !friendly.StartsWith("@", StringComparison.Ordinal))
            {
                return friendly.Trim();
            }

            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(progId + @"\shell\open\command"))
                {
                    string cmd = k == null ? null : k.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(cmd))
                    {
                        string exe = ExtractExe(cmd);
                        if (!string.IsNullOrEmpty(exe)) return Path.GetFileNameWithoutExtension(exe);
                    }
                }
            }
            catch
            {
            }
            return progId;
        }

        static string ExtractExe(string command)
        {
            command = command.Trim();
            if (command.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = command.IndexOf('"', 1);
                if (end > 1) return command.Substring(1, end - 1);
            }
            int space = command.IndexOf(' ');
            return space > 0 ? command.Substring(0, space) : command;
        }

        public static void OpenWithDefault(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Log.Write("OpenWithDefault failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Tries the Windows 10/11 shell "share" verb; falls back to copying the path.
        /// </summary>
        public static string Share(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                psi.Verb = "share";
                Process.Start(psi);
                return "share";
            }
            catch (Exception ex)
            {
                Log.Write("share verb failed: " + ex.Message);
            }

            try
            {
                Clipboard.SetText(path);
                return "copied";
            }
            catch (Exception ex)
            {
                Log.Write("clipboard failed: " + ex.Message);
            }
            return "failed";
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.#") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.#") + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.##") + " GB";
        }

        public static bool IsOffice(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            switch (ext)
            {
                case ".docx":
                case ".xlsx":
                case ".pptx":
                case ".pdf":
                case ".doc":
                case ".xls":
                case ".ppt":
                    return true;
            }
            return false;
        }

        public static bool IsText(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            switch (ext)
            {
                case ".txt":
                case ".text":
                case ".log":
                case ".md":
                case ".markdown":
                case ".csv":
                case ".tsv":
                case ".json":
                case ".xml":
                case ".ini":
                case ".cfg":
                case ".conf":
                case ".yaml":
                case ".yml":
                case ".toml":
                case ".srt":
                case ".vtt":
                case ".properties":
                case ".nfo":
                    return true;
            }
            return false;
        }

        public static bool IsAudio(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            switch (ext)
            {
                case ".mp3":
                case ".wav":
                case ".wma":
                case ".m4a":
                case ".m4b":
                case ".aac":
                case ".flac":
                case ".ogg":
                case ".oga":
                case ".opus":
                case ".ape":
                case ".aiff":
                case ".aif":
                    return true;
            }
            return false;
        }

        public static bool IsImage(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            switch (ext)
            {
                case ".jpg":
                case ".jpeg":
                case ".png":
                case ".bmp":
                case ".gif":
                case ".tif":
                case ".tiff":
                case ".ico":
                case ".webp":
                case ".cr2":
                case ".cr3":
                case ".nef":
                case ".nrw":
                case ".arw":
                case ".srf":
                case ".sr2":
                case ".dng":
                case ".orf":
                case ".rw2":
                case ".raf":
                case ".pef":
                case ".srw":
                case ".3fr":
                case ".fff":
                case ".iiq":
                    return true;
            }
            return false;
        }
    }
}
