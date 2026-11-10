using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickAudioSwitcher.Core.Services;

namespace QuickAudioSwitcher.Services
{
    /// <summary>
    /// The icon of the application behind an audio session (Chrome, Discord, Spotify...), so the mixer rows can be
    /// recognised at a glance. Icons are small, frozen images cached by file; anything that cannot be read just
    /// gives no icon and the row keeps working.
    /// </summary>
    public static class AppIconProvider
    {
        private const uint ProcessQueryLimitedInformation = 0x1000;
        private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern nint OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(nint handle);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageNameW(nint process, int flags, StringBuilder exeName, ref int size);

        /// <summary>The executable of a running process, or null (gone, or not allowed to look).</summary>
        public static string? GetExecutablePath(int processId)
        {
            if (processId <= 0) return null;
            nint handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
            if (handle == nint.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageNameW(handle, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        /// <summary>The icon for a session: the icon file the app declared, else the icon of its executable.</summary>
        public static ImageSource? GetIcon(string? declaredIconPath, int processId)
        {
            try
            {
                string? path = ResolveDeclaredPath(declaredIconPath);
                path ??= GetExecutablePath(processId);
                if (path == null) return null;
                return Cache.GetOrAdd(path, Load);
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
                return null;
            }
        }

        /// <summary>Audio sessions often declare "C:\path\app.exe,-123" or "@{package?ms-resource:...}"; keep only plain files.</summary>
        private static string? ResolveDeclaredPath(string? declared)
        {
            if (string.IsNullOrWhiteSpace(declared)) return null;
            string p = declared.Trim().Trim('"');
            if (p.StartsWith("@")) return null;
            int comma = p.LastIndexOf(',');
            if (comma > 2) p = p[..comma];
            return File.Exists(p) ? p : null;
        }

        private static ImageSource? Load(string path)
        {
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext is ".png" or ".jpg" or ".jpeg" or ".ico")
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 48;
                    bmp.UriSource = new Uri(path);
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }

                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon == null) return null;
                var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty,
                    BitmapSizeOptions.FromWidthAndHeight(48, 48));
                source.Freeze();
                return source;
            }
            catch
            {
                return null; // protected package folders, missing files...: no icon is fine
            }
        }
    }
}
