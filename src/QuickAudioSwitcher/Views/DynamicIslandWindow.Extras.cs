using QuickAudioSwitcher.Localization;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Services;
using Wpf.Ui.Controls;
using MenuItem = System.Windows.Controls.MenuItem;

namespace QuickAudioSwitcher.Views
{
    /// <summary>
    /// The finishing touches: mouse gestures on the pill (wheel, middle click, right-click menu), hiding while a fullscreen
    /// app is in front (event-driven, no polling), the optional level meter, and the icon's slide animation.
    /// </summary>
    public partial class DynamicIslandWindow
    {
        private const float WheelStep = 0.02f;                       // 2 % per notch
        private bool _hiddenByUser, _fullscreenSuppressed, _wasActive;
        private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };   // 30 fps
        private nint _foregroundHook;
        private WinEventProc? _hookProc;                              // kept alive for as long as the hook exists
        private SymbolRegular? _restSymbol;

        private delegate void WinEventProc(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
        private const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;

        private void InitializeExtras()
        {
            Pill.MouseWheel += OnPillWheel;
            Pill.MouseDown += OnPillMouseDown;
            Pill.ContextMenu = BuildPillMenu();
            _meterTimer.Tick += (_, _) => TickMeter();

            // Foreground changes tell us when a fullscreen app comes or goes: no timer needed.
            _hookProc = (_, _, _, _, _, _, _) => Dispatcher.BeginInvoke(UpdateFullscreenState, DispatcherPriority.Background);
            _foregroundHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, _hookProc, 0, 0, WINEVENT_OUTOFCONTEXT);
            Closed += (_, _) => { var h = _foregroundHook; _foregroundHook = 0; if (h != 0) UnhookWinEvent(h); };
        }

        // ------------------------------------------------------------------ mouse gestures

        private void OnPillWheel(object sender, MouseWheelEventArgs e)
        {
            if (_mode == Mode.Panel || _devices == null || e.Delta == 0) return;
            var output = PeekOutput;
            if (output == null) return;
            float level = Math.Clamp(output.MasterVolume + (e.Delta > 0 ? WheelStep : -WheelStep), 0f, 1f);
            if (output.IsMuted && e.Delta > 0) _devices.SetMasterMute(output.Id, false);
            _devices.SetMasterVolume(output.Id, level);
            e.Handled = true;
        }

        private void OnPillMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle || _devices == null || _mode == Mode.Panel) return;
            var output = PeekOutput;
            if (output == null) return;
            _devices.SetMasterMute(output.Id, !output.IsMuted);
            e.Handled = true;
        }

        private ContextMenu BuildPillMenu()
        {
            var menu = new ContextMenu();
            var settings = new MenuItem { Header = Loc.Get("Island_OpenSettings") };
            settings.Click += (_, _) => OpenSettingsRequested?.Invoke();
            var hide = new MenuItem { Header = Loc.Get("Island_MenuHideIsland") };
            hide.Click += (_, _) => { _hiddenByUser = true; _machine.Reset(); OnNowPlayingChanged(); };
            var exit = new MenuItem { Header = Loc.Get("Tray_Exit") };
            exit.Click += (_, _) => Application.Current?.Shutdown();
            menu.Items.Add(settings);
            menu.Items.Add(hide);
            menu.Items.Add(new Separator());
            menu.Items.Add(exit);
            menu.ContextMenuOpening += (_, _) =>
            {
                // labels follow the language at the moment of opening
                settings.Header = Loc.Get("Island_OpenSettings");
                hide.Header = Loc.Get("Island_MenuHideIsland");
                exit.Header = Loc.Get("Tray_Exit");
            };
            return menu;
        }

        // ------------------------------------------------------------------ fullscreen

        /// <summary>Hides the resting pill while a fullscreen app or a presentation is in front; shows it again afterwards.</summary>
        private void UpdateFullscreenState()
        {
            bool now = _settings.Osd.SuppressInFullscreenExclusive && FullscreenDetector.IsFullscreenAppRunning();
            if (now == _fullscreenSuppressed) return;
            _fullscreenSuppressed = now;
            if (now) _machine.Reset();
            OnNowPlayingChanged();
        }

        /// <summary>Whether the persistent pill (rest / music) may be on screen right now.</summary>
        private bool BaseAllowed => !_hiddenByUser && !_fullscreenSuppressed;

        // ------------------------------------------------------------------ level meter (optional)

        private void UpdateMeterTimer()
        {
            bool want = IsActive && _settings.DynamicIsland.ShowLevelMeter && _mode == Mode.Rest && IsVisible && _devices != null;
            if (want == _meterTimer.IsEnabled) return;
            if (want) _meterTimer.Start();
            else
            {
                _meterTimer.Stop();
                RestMeter.Width = 0;
            }
        }

        private void TickMeter()
        {
            var output = PeekOutput;
            if (_mode != Mode.Rest || output == null || !_settings.DynamicIsland.ShowLevelMeter) { UpdateMeterTimer(); return; }
            float peak = _devices!.GetDevicePeak(output.Id);
            RestMeter.Width = Math.Clamp(peak, 0f, 1f) * RestTrack.ActualWidth;
        }

        // ------------------------------------------------------------------ icon slide

        /// <summary>Sets the resting icon; when the device (and so the symbol) changes, the old one slides up and the new one in from below.</summary>
        private void SetRestIcon(SymbolRegular symbol)
        {
            bool animate = SystemParameters.ClientAreaAnimation && _restSymbol.HasValue && _restSymbol != symbol && IsVisible && Pill.Opacity > 0.5;
            _restSymbol = symbol;
            if (!animate) { RestIcon.Symbol = symbol; return; }

            var move = new TranslateTransform();
            RestIcon.RenderTransform = move;
            var up = new DoubleAnimation(0, -9, TimeSpan.FromMilliseconds(90)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(90));
            up.Completed += (_, _) =>
            {
                RestIcon.Symbol = symbol;
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(9, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                RestIcon.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
            };
            move.BeginAnimation(TranslateTransform.YProperty, up);
            RestIcon.BeginAnimation(OpacityProperty, fade);
        }
    }
}
