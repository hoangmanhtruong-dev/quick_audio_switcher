using System;
using System.Runtime.InteropServices;
using QuickAudioSwitcher.Core.Services;

namespace QuickAudioSwitcher.Services
{
    /// <summary>Finds the screen the island belongs on and moves a window there in physical pixels (correct on mixed-DPI setups).</summary>
    public static class IslandMonitor
    {
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern nint MonitorFromPoint(POINT pt, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO info);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint hMonitor, int type, out uint dpiX, out uint dpiY);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hWnd, nint after, int x, int y, int cx, int cy, uint flags);

        private const uint MONITOR_DEFAULTTOPRIMARY = 1;
        private const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;

        /// <summary>Moves <paramref name="hwnd"/> to the top centre of the chosen screen. Returns false when it could not.</summary>
        public static bool PlaceTopCenter(nint hwnd, string screenMode, double windowWidthDip, double topOffsetDip)
        {
            try
            {
                POINT pt = default;
                if (IslandScreenMode.Normalize(screenMode) == IslandScreenMode.Cursor) GetCursorPos(out pt);
                // (0,0) is on the primary screen, so the default and the fallback are the same call.
                nint monitor = MonitorFromPoint(pt, MONITOR_DEFAULTTOPRIMARY);
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (monitor == 0 || !GetMonitorInfo(monitor, ref info)) return false;

                double scale = 1.0;
                if (GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0 && dpiX > 0) scale = dpiX / 96.0;

                var (x, y) = IslandPlacement.TopCenter(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right - info.rcWork.Left,
                    scale, windowWidthDip, topOffsetDip);
                return SetWindowPos(hwnd, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
                return false;
            }
        }
    }
}
