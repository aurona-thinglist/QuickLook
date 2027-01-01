using System;
using Microsoft.Win32;

namespace QuickLook
{
    /// <summary>
    /// Light/dark theme for the preview window, persisted per user in the registry.
    /// The window XAML is written with the light palette; switching to dark rewrites those colors.
    /// </summary>
    internal static class Theme
    {
        const string KeyPath = @"Software\QuickLook";
        const string ValueName = "Theme";

        public static bool IsDark;

        public static void Load()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    if (k != null) IsDark = string.Equals(k.GetValue(ValueName) as string, "dark", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
            }
        }

        public static void Save()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(KeyPath))
                {
                    k.SetValue(ValueName, IsDark ? "dark" : "light");
                }
            }
            catch
            {
            }
        }

        /// <summary>UI font (PingFang when bundled, otherwise Microsoft YaHei UI).</summary>
        public static string UiFontString
        {
            get { return GetPreviewFont(); }
        }

        static System.Windows.Media.FontFamily uiFont;
        public static System.Windows.Media.FontFamily UiFont
        {
            get
            {
                if (uiFont == null)
                {
                    try { uiFont = new System.Windows.Media.FontFamily(GetPreviewFont()); }
                    catch { uiFont = new System.Windows.Media.FontFamily("Microsoft YaHei UI"); }
                }
                return uiFont;
            }
        }

        public static string ApplyFont(string xaml)
        {
            return xaml.Replace("__FONT__", GetPreviewFont());
        }

        static string GetPreviewFont()
        {
            try
            {
                string path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fonts", "pingfang.ttf");
                if (System.IO.File.Exists(path))
                {
                    return "file:///" + path.Replace("\\", "/") + "#.萍方-简, Microsoft YaHei UI, Segoe UI";
                }
            }
            catch
            {
            }
            return "Microsoft YaHei UI, Segoe UI";
        }

        public static string Apply(string xaml)
        {
            if (!IsDark) return xaml;
            return xaml
                .Replace("#33000000", "#40FFFFFF")
                .Replace("#B0FFFFFF", "#C2171719")
                .Replace("#33FFFFFF", "#26000000")
                .Replace("#1A000000", "#22FFFFFF")
                .Replace("#1C1C1E", "#F4F4F8")
                .Replace("#73737A", "#9C9CA6")
                .Replace("#DCDCE2", "#3A3A46")
                .Replace("#C8C8CE", "#4A4A58")
                .Replace("#EBEBF0", "#3A3A42")
                .Replace("#DDDDE3", "#4A4A54")
                .Replace("#CFCFD5", "#565662")
                .Replace("#3A3A3C", "#E4E4EA")
                .Replace("#C7C7CC", "#4A4A52")
                .Replace("#2C2C2E", "#F0F0F4")
                .Replace("#636366", "#C4C4CC")
                .Replace("#F5F5F9", "#2C2C2E")
                .Replace("#EDEDF2", "#26262A")
                .Replace("#D9FFFFFF", "#33FFFFFF")
                .Replace("#66000000", "#66FFFFFF")
                .Replace("#C8C8CE", "#4A4A52")
                .Replace("#FF453A", "#E0443E")
                .Replace("#000000", "#TMP000")
                .Replace("#FFFFFF", "#000000")
                .Replace("#TMP000", "#FFFFFF");
        }
    }
}
