using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using QuickAudioSwitcher.Core.Services;
using Windows.Services.Store;

namespace QuickAudioSwitcher.Services
{
    /// <summary>
    /// Desktop (Win32/WPF) apps must bind every StoreContext UI call (purchase, rate &amp; review) to an owner
    /// window, otherwise the Store APIs fail with "Invalid window handle" (0x80070578).
    ///
    /// On .NET 5+ the classic <c>(IInitializeWithWindow)(object)context</c> ComImport cast does NOT work with
    /// CsWinRT projections; <see cref="WinRT.Interop.InitializeWithWindow"/> is the supported way.
    /// </summary>
    internal static class StoreWindowInterop
    {
        /// <summary>
        /// Returns a fresh StoreContext bound to <paramref name="owner"/> (or the best available app window).
        /// A fresh context is used per UI operation because a context can only be initialized once.
        /// </summary>
        public static StoreContext CreateContextForUi(IntPtr owner = default)
        {
            var context = StoreContext.GetDefault();
            IntPtr hwnd = owner != IntPtr.Zero ? owner : ResolveOwnerWindow();
            if (hwnd != IntPtr.Zero)
            {
                try
                {
                    WinRT.Interop.InitializeWithWindow.Initialize(context, hwnd);
                }
                catch (Exception ex)
                {
                    // Already initialized (GetDefault may hand back a shared instance) - safe to continue.
                    DiagnosticLogger.Instance.LogError("[StoreWindowInterop] InitializeWithWindow failed", ex);
                }
            }
            else
            {
                DiagnosticLogger.Instance.LogInfo("[StoreWindowInterop] No owner window available for Store UI call.");
            }
            return context;
        }

        /// <summary>Active visible WPF window, else any visible one. Must be called on the UI thread.</summary>
        public static IntPtr ResolveOwnerWindow()
        {
            var app = Application.Current;
            if (app == null) return IntPtr.Zero;

            if (!app.Dispatcher.CheckAccess())
            {
                return app.Dispatcher.Invoke(ResolveOwnerWindow);
            }

            var windows = app.Windows.OfType<Window>().Where(w => w.IsVisible).ToList();
            var owner = windows.FirstOrDefault(w => w.IsActive) ?? windows.FirstOrDefault();
            return owner == null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;
        }

        public static IntPtr GetHandle(Window? window) =>
            window == null ? IntPtr.Zero : new WindowInteropHelper(window).EnsureHandle();
    }
}
