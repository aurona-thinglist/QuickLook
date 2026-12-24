using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickLookSetup
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            SetupOptions options = SetupCore.ParseOptions(args);
            try
            {
                string selfName = Path.GetFileName(Assembly.GetExecutingAssembly().Location);
                if (string.Equals(selfName, SetupCore.UninstallerName, StringComparison.OrdinalIgnoreCase))
                    options.Uninstall = true;

                if (options.Uninstall)
                    return DoUninstall(options);

                if (options.Silent)
                    return DoSilentInstall(options);

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                InstallerWindow window = new InstallerWindow(options);
                ImageSource icon = LoadAppIcon();
                if (icon != null) window.Icon = icon;
                app.Run(window);
                return 0;
            }
            catch (Exception ex)
            {
                if (options.Silent)
                    WriteErrorLog(ex.Message);
                else
                    MessageBox.Show(ex.Message, "快览 安装程序", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        static int DoSilentInstall(SetupOptions options)
        {
            SetupResult result = SetupCore.Install(options);
            if (!result.Success)
            {
                WriteErrorLog(result.Error ?? "安装失败");
                return 2;
            }
            if (options.LaunchAfterInstall)
            {
                try { SetupCore.LaunchApp(result.ExePath); } catch { }
            }
            if (options.OpenReadme)
            {
                try
                {
                    string readme = Path.Combine(result.InstallDir, "使用说明.html");
                    if (File.Exists(readme)) SetupCore.OpenFile(readme);
                }
                catch { }
            }
            return 0;
        }

        static int DoUninstall(SetupOptions options)
        {
            string dir;
            try
            {
                dir = SetupCore.ResolveInstallDir(options.InstallDir, true);
            }
            catch (Exception ex)
            {
                if (options.Silent) WriteErrorLog(ex.Message);
                else MessageBox.Show(ex.Message, "卸载快览", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            if (!options.Silent)
            {
                MessageBoxResult answer = MessageBox.Show(
                    "确定卸载 快览吗？\n\n会删除安装目录和快捷方式，但不会删除你的个人文件。",
                    "卸载快览", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes) return 0;
            }
            try
            {
                SetupCore.Uninstall(dir);
                if (!options.Silent)
                    MessageBox.Show("快览 已卸载。", "卸载快览", MessageBoxButton.OK, MessageBoxImage.Information);
                return 0;
            }
            catch (Exception ex)
            {
                if (options.Silent) WriteErrorLog(ex.Message);
                else MessageBox.Show(ex.Message, "卸载快览", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        static void WriteErrorLog(string message)
        {
            try
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "quicklook_setup_error.txt"), message ?? "");
            }
            catch { }
        }

        static ImageSource LoadAppIcon()
        {
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                using (Stream stream = assembly.GetManifestResourceStream("app.ico"))
                {
                    if (stream == null) return null;
                    IconBitmapDecoder decoder = new IconBitmapDecoder(stream,
                        BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    BitmapFrame best = null;
                    foreach (BitmapFrame frame in decoder.Frames)
                    {
                        if (best == null || frame.PixelWidth > best.PixelWidth) best = frame;
                    }
                    return best;
                }
            }
            catch { return null; }
        }
    }
}
