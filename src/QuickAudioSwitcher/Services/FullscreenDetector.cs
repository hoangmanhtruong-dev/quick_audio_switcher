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
        /// Any fullscreen app (video player, F11 browser, game) or a presentation: states BUSY, D3D fullscreen and presentation mode.
        /// The persistent island hides for all of these; one-off notices only for the exclusive ones (see <see cref="IsExclusiveFullscreen"/>).
        /// </summary>
        public static bool IsFullscreenAppRunning()
        {
            try
            {
                return SHQueryUserNotificationState(out int state) == 0 && state is 2 or QUNS_RUNNING_D3D_FULL_SCREEN or QUNS_PRESENTATION_MODE;
            }
            catch
            {
                return false;
            }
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
