using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace QuickLookSetup
{
    public sealed class SetupOptions
    {
        public string InstallDir;
        public bool CreateDesktopShortcut;
        public bool CreateStartMenuShortcut;
        public bool LaunchAfterInstall;
        public bool WriteRegistry;
        public bool Silent;
        public bool Uninstall;
        public bool OpenReadme;

        public SetupOptions()
        {
            InstallDir = null;
            CreateDesktopShortcut = true;
            CreateStartMenuShortcut = true;
            LaunchAfterInstall = true;
            WriteRegistry = true;
            Silent = false;
            Uninstall = false;
            OpenReadme = false;
        }
    }

    public sealed class SetupResult
    {
        public bool Success;
        public string Error;
        public string InstallDir;
        public string ExePath;
    }

    public static class SetupCore
    {
        public const string AppExeName = "QuickLook.exe";
        public const string UninstallerName = "Uninstall.exe";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\QuickLook";
        // Old Inno Setup uninstall key and files, cleaned up on install.
        public const string LegacyInnoKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8F2C1A3B-4D5E-6F70-8A9B-0C1D2E3F4A5B}_is1";

        public static string DefaultInstallDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickLook");
            }
        }

        public static string DesktopShortcutPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "快览.lnk");
            }
        }

        public static string StartMenuFolder
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "快览");
            }
        }

        public static SetupOptions ParseOptions(string[] args)
        {
            SetupOptions options = new SetupOptions();
            if (args == null) return options;
            foreach (string arg in args)
            {
                if (string.IsNullOrEmpty(arg)) continue;
                if (arg.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase))
                    options.InstallDir = arg.Substring(5).Trim().Trim('"');
                else if (string.Equals(arg, "/silent", StringComparison.OrdinalIgnoreCase))
                    options.Silent = true;
                else if (string.Equals(arg, "/uninstall", StringComparison.OrdinalIgnoreCase))
                    options.Uninstall = true;
                else if (string.Equals(arg, "/nodesktop", StringComparison.OrdinalIgnoreCase))
                    options.CreateDesktopShortcut = false;
                else if (string.Equals(arg, "/noshortcuts", StringComparison.OrdinalIgnoreCase))
                {
                    options.CreateDesktopShortcut = false;
                    options.CreateStartMenuShortcut = false;
                }
                else if (string.Equals(arg, "/noregistry", StringComparison.OrdinalIgnoreCase))
                    options.WriteRegistry = false;
                else if (string.Equals(arg, "/nolaunch", StringComparison.OrdinalIgnoreCase))
                    options.LaunchAfterInstall = false;
                else if (string.Equals(arg, "/readme", StringComparison.OrdinalIgnoreCase))
                    options.OpenReadme = true;
            }
            return options;
        }

        public static SetupResult Install(SetupOptions options)
        {
            return Install(options, null);
        }

        public static SetupResult Install(SetupOptions options, Action<int> progress)
        {
            SetupResult result = new SetupResult();
            try
            {
                Report(progress, 0);
                string dir = ResolveInstallDir(options.InstallDir, false);
                Directory.CreateDirectory(dir);
                result.InstallDir = dir;
                StopRunningApp();
                Thread.Sleep(200);

                string exePath = Path.Combine(dir, AppExeName);
                // Remove leftovers from older builds / old Inno Setup installs.
                TryDeleteFile(Path.Combine(dir, "QuickLookWin.exe"));
                TryDeleteFile(Path.Combine(dir, "QuickLookWin.tmp.exe"));
                TryDeleteFile(Path.Combine(dir, "quicklook.log"));
                TryDeleteFile(Path.Combine(dir, "unins000.exe"));
                TryDeleteFile(Path.Combine(dir, "unins000.dat"));
                try { Registry.CurrentUser.DeleteSubKeyTree(LegacyInnoKey, false); } catch { }

                ExtractPayload(dir, progress);
                Report(progress, 90);

                string uninstallerPath = Path.Combine(dir, UninstallerName);
                WriteUninstaller(uninstallerPath);
                Report(progress, 94);

                if (options.CreateDesktopShortcut)
                    CreateShortcut(DesktopShortcutPath, exePath, dir, exePath);
                if (options.CreateStartMenuShortcut)
                {
                    Directory.CreateDirectory(StartMenuFolder);
                    CreateShortcut(Path.Combine(StartMenuFolder, "快览.lnk"), exePath, dir, exePath);
                    string readme = Path.Combine(dir, "使用说明.html");
                    if (File.Exists(readme))
                        CreateShortcut(Path.Combine(StartMenuFolder, "使用说明.lnk"), readme, dir, exePath);
                    CreateShortcut(Path.Combine(StartMenuFolder, "卸载快览.lnk"), uninstallerPath, dir, uninstallerPath);
                }
                if (options.WriteRegistry)
                    WriteRegistry(dir, exePath, uninstallerPath);

                result.ExePath = exePath;
                result.Success = true;
                Report(progress, 100);
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error = ex.Message;
            }
            return result;
        }

        public static string ResolveInstallDir(string overrideDir, bool forUninstall)
        {
            if (!string.IsNullOrEmpty(overrideDir))
                return Path.GetFullPath(overrideDir);
            string self = Assembly.GetExecutingAssembly().Location;
            if (forUninstall || string.Equals(Path.GetFileName(self), UninstallerName, StringComparison.OrdinalIgnoreCase))
                return Path.GetDirectoryName(self);
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    if (key != null)
                    {
                        string location = key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(location)) return location;
                    }
                }
            }
            catch { }
            return DefaultInstallDir;
        }

        public static void Uninstall(string overrideDir)
        {
            string fullDir = Path.GetFullPath(ResolveInstallDir(overrideDir, true));
            string exePath = Path.Combine(fullDir, AppExeName);
            string uninstallerPath = Path.Combine(fullDir, UninstallerName);
            if (!File.Exists(exePath) && !File.Exists(uninstallerPath))
                throw new Exception("没有在这个目录找到快览：" + fullDir);

            StopRunningApp();
            Thread.Sleep(200);

            // Only remove shortcuts/registry if this directory is the registered installation,
            // so a manual/test uninstall cannot delete the shortcuts of a real install elsewhere.
            if (IsRegisteredLocation(fullDir))
            {
                TryDeleteFile(DesktopShortcutPath);
                TryDeleteDirectory(StartMenuFolder);
                try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
            }

            string self = Assembly.GetExecutingAssembly().Location;
            try
            {
                foreach (string file in Directory.GetFiles(fullDir, "*", SearchOption.AllDirectories))
                {
                    if (string.Equals(Path.GetFullPath(file), Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase)) continue;
                    TryDeleteFile(file);
                }
            }
            catch { }
            ScheduleDirectoryCleanup(fullDir);
        }

        public static void LaunchApp(string exePath)
        {
            ProcessStartInfo info = new ProcessStartInfo(exePath);
            info.WorkingDirectory = Path.GetDirectoryName(exePath);
            info.UseShellExecute = false;
            Process.Start(info);
        }

        static bool IsRegisteredLocation(string fullDir)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    if (key == null) return false;
                    string location = key.GetValue("InstallLocation") as string;
                    if (string.IsNullOrEmpty(location)) return false;
                    return string.Equals(Path.GetFullPath(location).TrimEnd('\\'), fullDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        static void StopRunningApp()
        {
            foreach (string name in new string[] { "QuickLook", "QuickLookWin" })
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(name))
                    {
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                    }
                }
                catch { }
            }
        }

        static void Report(Action<int> progress, int percent)
        {
            if (progress == null) return;
            try { progress(percent); } catch { }
        }

        static void ExtractPayload(string dir, Action<int> progress)
        {
            string root = Path.GetFullPath(dir);
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            {
                if (s == null) throw new Exception("安装包缺少 payload.zip 资源。");
                using (ZipArchive za = new ZipArchive(s, ZipArchiveMode.Read))
                {
                    int total = 0;
                    foreach (ZipArchiveEntry e in za.Entries) if (!e.FullName.EndsWith("/")) total++;
                    int done = 0;
                    foreach (ZipArchiveEntry e in za.Entries)
                    {
                        if (e.FullName.EndsWith("/")) continue;
                        string rel = e.FullName.Replace('/', '\\');
                        string target = Path.GetFullPath(Path.Combine(root, rel));
                        if (!target.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                        string parent = Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        using (Stream input = e.Open())
                        using (FileStream output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                            input.CopyTo(output);
                        done++;
                        if (total > 0) Report(progress, 5 + (int)(83.0 * done / total));
                    }
                }
            }
        }

        public static void OpenFile(string path)
        {
            ProcessStartInfo info = new ProcessStartInfo(path);
            info.UseShellExecute = true;
            Process.Start(info);
        }

        static void WriteUninstaller(string targetPath)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("uninstall.exe"))
            {
                if (s != null)
                {
                    try { if (File.Exists(targetPath)) File.Delete(targetPath); } catch { }
                    using (FileStream fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        s.CopyTo(fs);
                    return;
                }
            }
            CopySelf(targetPath);
        }

        static void CopySelf(string targetPath)
        {
            string self = Assembly.GetExecutingAssembly().Location;
            if (string.Equals(Path.GetFullPath(self), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase)) return;
            try { if (File.Exists(targetPath)) File.Delete(targetPath); } catch { }
            File.Copy(self, targetPath, true);
        }

        static void CreateShortcut(string shortcutPath, string targetPath, string workingDir, string iconTarget)
        {
            string directory = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new Exception("系统缺少 WScript.Shell，无法创建快捷方式。");
            dynamic shell = Activator.CreateInstance(shellType);
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = targetPath;
            shortcut.WorkingDirectory = workingDir;
            shortcut.IconLocation = iconTarget + ",0";
            shortcut.Description = SetupInfo.DisplayName;
            shortcut.Save();
        }

        static void WriteRegistry(string dir, string exePath, string uninstallerPath)
        {
            long sizeKb = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    sizeKb += new FileInfo(f).Length;
                sizeKb = sizeKb / 1024;
            }
            catch { }
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", SetupInfo.DisplayName);
                k.SetValue("DisplayVersion", SetupInfo.Version);
                k.SetValue("Publisher", SetupInfo.Publisher);
                k.SetValue("DisplayIcon", exePath + ",0");
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", "\"" + uninstallerPath + "\"");
                k.SetValue("QuietUninstallString", "\"" + uninstallerPath + "\" /silent");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, sizeKb), RegistryValueKind.DWord);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            }
        }

        static void ScheduleDirectoryCleanup(string fullDir)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe",
                    "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + fullDir.TrimEnd('\\') + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch { }
        }

        static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
        }
    }
}
