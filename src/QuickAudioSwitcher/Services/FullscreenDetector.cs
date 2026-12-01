using System;
using System.Runtime.InteropServices;

namespace QuickAudioSwitcher.Services
{
    /// <summary>
    /// Tells whether a game is running in exclusive fullscreen or a presentation is on, where an overlay on top would
    /// be an interruption (and in true exclusive fullscreen usually cannot be drawn at all).
    /// Uses the shell's own "user notification state", the same signal Windows uses to hold back toasts.
    /// </summary>
    public static class FullscreenDetector
    {
        private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
        private const int QUNS_PRESENTATION_MODE = 4;

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int state);

        /// <summary>
        /// True when a D3D exclusive fullscreen app or presentation mode is active.
        /// Note: QUNS_BUSY (2) is intentionally excluded because Windows 11 reports QUNS_BUSY
        /// whenever Focus Assist / Do Not Disturb is active or a normal window is maximized.
        /// </summary>
        public static bool IsFullscreenAppRunning()
        {
            return IsExclusiveFullscreen();
        }

        public static bool IsExclusiveFullscreen()
        {
            try
            {
                return SHQueryUserNotificationState(out int state) == 0 &&
                       (state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_PRESENTATION_MODE);
            }
            catch
            {
                return false; // never block the overlay because of a failed probe
            }
        }
    }
}
