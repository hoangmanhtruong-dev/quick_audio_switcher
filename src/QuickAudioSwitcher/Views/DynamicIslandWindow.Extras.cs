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
    /// Mouse gestures on the pill (wheel, middle click, right-click menu), hiding while an exclusive fullscreen
    /// app is in front (event-driven, no polling), the 5-bar spring audio visualizer &amp; level meter, and icon slide animation.
    /// </summary>
    public partial class DynamicIslandWindow
    {
        private const float WheelStep = 0.02f;                       // 2 % per notch
        private static readonly double[] VizWeights = [0.55, 0.85, 1.0, 0.78, 0.50];
        private readonly double[] _vizHeights = [4, 4, 4, 4, 4];
        private double _vizPhase;
        private bool _hiddenByUser, _tempHidden, _fullscreenSuppressed, _wasActive, _peakMonitoringRequested;
        private bool _altGhostActive;
        private bool _pillDragArmed, _pillDragMoved;
        private double _pillDragStartScreenX, _pillDragStartOffset;
        private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };   // 30 fps
        private readonly DispatcherTimer _altGhostTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
        private readonly DispatcherTimer _tempHideTimer = new() { Interval = TimeSpan.FromSeconds(5) };
        private nint _foregroundHook;
        private WinEventProc? _hookProc;                              // kept alive for as long as the hook exists
        private SymbolRegular? _restSymbol;

        private delegate void WinEventProc(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
        private const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;
        private const int VK_MENU = 0x12; // Alt key

        private void InitializeExtras()
        {
            Pill.MouseWheel += OnPillWheel;
            Pill.MouseDown += OnPillMouseDown;
            Pill.PreviewMouseLeftButtonDown += OnPillHorizDragDown;
            Pill.PreviewMouseMove += OnPillHorizDragMove;
            Pill.PreviewMouseLeftButtonUp += OnPillHorizDragUp;
            Pill.ContextMenu = BuildPillMenu();
            _meterTimer.Tick += (_, _) => TickMeter();
            _altGhostTimer.Tick += (_, _) => PollAltClickThrough();
            _altGhostTimer.Start();
            _tempHideTimer.Tick += (_, _) =>
            {
                _tempHideTimer.Stop();
                _tempHidden = false;
                OnNowPlayingChanged();
            };

            // Foreground changes tell us when a fullscreen app comes or goes: no timer needed.
            _hookProc = (_, _, _, _, _, _, _) => Dispatcher.BeginInvoke(UpdateFullscreenState, DispatcherPriority.Background);
            _foregroundHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, _hookProc, 0, 0, WINEVENT_OUTOFCONTEXT);
            Closed += (_, _) =>
            {
                _meterTimer.Stop();
                _altGhostTimer.Stop();
                _tempHideTimer.Stop();
                SetPeakMonitoring(false);
                var h = _foregroundHook;
                _foregroundHook = 0;
                if (h != 0) UnhookWinEvent(h);
            };
        }

        private void PollAltClickThrough()
        {
            if (_islandHwnd == nint.Zero) return;
            bool shouldGhost = IsVisible
                && _mode is Mode.Rest or Mode.Compact or Mode.Peek or Mode.Event
                && (Win32Native.GetAsyncKeyState(VK_MENU) & 0x8000) != 0;

            if (shouldGhost == _altGhostActive) return;
            _altGhostActive = shouldGhost;

            int ex = Win32Native.GetWindowLong(_islandHwnd, Win32Native.GWL_EXSTYLE);
            if (shouldGhost) ex |= Win32Native.WS_EX_TRANSPARENT;
            else ex &= ~Win32Native.WS_EX_TRANSPARENT;
            Win32Native.SetWindowLong(_islandHwnd, Win32Native.GWL_EXSTYLE, ex);

            Pill.BeginAnimation(OpacityProperty, new DoubleAnimation(shouldGhost ? 0.22 : 1.0, TimeSpan.FromMilliseconds(100)));
        }

        private void OnPillHorizDragDown(object sender, MouseButtonEventArgs e)
        {
            if (_mode is not (Mode.Rest or Mode.Compact)) return;
            if (_altGhostActive) return;
            _pillDragArmed = true;
            _pillDragMoved = false;
            _pillDragStartScreenX = PointToScreen(e.GetPosition(this)).X;
            _pillDragStartOffset = _settings.DynamicIsland.HorizontalOffset;
        }

        private void OnPillHorizDragMove(object sender, MouseEventArgs e)
        {
            if (!_pillDragArmed || e.LeftButton != MouseButtonState.Pressed) return;
            double curScreenX = PointToScreen(e.GetPosition(this)).X;
            double dx = curScreenX - _pillDragStartScreenX;
            if (!_pillDragMoved)
            {
                if (Math.Abs(dx) < 6.0) return;
                _pillDragMoved = true;
                Pill.CaptureMouse();
            }

            double dpiScale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double dxDip = dx / Math.Max(0.5, dpiScale);
            double maxShift = Math.Max(0.0, (SystemParameters.PrimaryScreenWidth - Pill.Width) / 2.0 - 20.0);
            _settings.DynamicIsland.HorizontalOffset = Math.Clamp(_pillDragStartOffset + dxDip, -maxShift, maxShift);
            PositionTopCenter();
            e.Handled = true;
        }

        private void OnPillHorizDragUp(object sender, MouseButtonEventArgs e)
        {
            if (!_pillDragArmed) return;
            _pillDragArmed = false;
            if (_pillDragMoved)
            {
                _pillDragMoved = false;
                Pill.ReleaseMouseCapture();
                SettingsEdited?.Invoke();
                e.Handled = true; // swallow click so dragging does not open Command Center
            }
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
            var ccItem = new MenuItem { Header = "Command Center" };
            ccItem.Click += (_, _) => OpenNotchView(NotchTab.CommandCenter);
            var calItem = new MenuItem { Header = "Calendar & Pomodoro Timer" };
            calItem.Click += (_, _) => OpenNotchView(NotchTab.Calendar);
            var devItem = new MenuItem { Header = "Connected Devices" };
            devItem.Click += (_, _) => OpenNotchView(NotchTab.Devices);
            var musicItem = new MenuItem { Header = "Music Player" };
            musicItem.Click += (_, _) => OpenNotchView(NotchTab.Media);

            var settings = new MenuItem { Header = Loc.Get("Island_OpenSettings") };
            settings.Click += (_, _) => OpenSettingsRequested?.Invoke();
            var fullSync = new MenuItem { Header = Loc.Get("Island_MenuFullSync") };
            fullSync.Click += (_, _) => PerformFullSync();
            var resetCenter = new MenuItem { Header = Loc.Get("Island_MenuResetCenter") };
            resetCenter.Click += (_, _) =>
            {
                _settings.DynamicIsland.HorizontalOffset = 0.0;
                SettingsEdited?.Invoke();
                PositionTopCenter();
            };
            var hide5s = new MenuItem { Header = Loc.Get("Island_MenuHide5s") };
            hide5s.Click += (_, _) =>
            {
                _tempHidden = true;
                _machine.Reset();
                OnNowPlayingChanged();
                _tempHideTimer.Stop();
                _tempHideTimer.Start();
            };
            var hide = new MenuItem { Header = Loc.Get("Island_MenuHideIsland") };
            hide.Click += (_, _) => { _hiddenByUser = true; _machine.Reset(); OnNowPlayingChanged(); };
            var exit = new MenuItem { Header = Loc.Get("Tray_Exit") };
            exit.Click += (_, _) => Application.Current?.Shutdown();

            menu.Items.Add(ccItem);
            menu.Items.Add(calItem);
            menu.Items.Add(devItem);
            menu.Items.Add(musicItem);
            menu.Items.Add(new Separator());
            menu.Items.Add(fullSync);
            menu.Items.Add(resetCenter);
            menu.Items.Add(hide5s);
            menu.Items.Add(hide);
            menu.Items.Add(settings);
            menu.Items.Add(new Separator());
            menu.Items.Add(exit);
            menu.ContextMenuOpening += (_, _) =>
            {
                settings.Header = Loc.Get("Island_OpenSettings");
                fullSync.Header = Loc.Get("Island_MenuFullSync");
                resetCenter.Header = Loc.Get("Island_MenuResetCenter");
                resetCenter.Visibility = Math.Abs(_settings.DynamicIsland.HorizontalOffset) > 1.0 ? Visibility.Visible : Visibility.Collapsed;
                hide5s.Header = Loc.Get("Island_MenuHide5s");
                hide.Header = Loc.Get("Island_MenuHideIsland");
                exit.Header = Loc.Get("Tray_Exit");
            };
            return menu;
        }

        // ------------------------------------------------------------------ fullscreen

        /// <summary>Hides the resting pill while an exclusive fullscreen app or presentation is in front; shows it again afterwards.</summary>
        private void UpdateFullscreenState()
        {
            bool now = _settings.Osd.SuppressInFullscreenExclusive && FullscreenDetector.IsFullscreenAppRunning();
            if (now == _fullscreenSuppressed) return;
            _fullscreenSuppressed = now;
            if (now) _machine.Reset();
            OnNowPlayingChanged();
        }

        /// <summary>Whether the persistent pill (rest / music) may be on screen right now.</summary>
        private bool BaseAllowed => !_hiddenByUser && !_tempHidden && !_fullscreenSuppressed;

        // ------------------------------------------------------------------ 5-bar spring visualizer & level meter

        private void SetPeakMonitoring(bool active)
        {
            if (active == _peakMonitoringRequested) return;
            _peakMonitoringRequested = active;
            if (active) _sessions?.StartPeakMonitoring();
            else _sessions?.StopPeakMonitoring();
        }

        private void UpdateMeterTimer()
        {
            bool mixerActive = IsActive && IsVisible && _mode == Mode.Panel &&
                               _activeTab == NotchTab.CommandCenter && _appMixerOpen && _sessions != null;
            SetPeakMonitoring(mixerActive);

            bool want = mixerActive ||
                        (IsActive && IsVisible && (_devices != null || _nowPlaying != null) &&
                         (_mode == Mode.Rest || _mode == Mode.Compact || _mode == Mode.Media ||
                          (_mode == Mode.Panel && _activeTab == NotchTab.Media)));
            if (want == _meterTimer.IsEnabled) return;
            if (want) _meterTimer.Start();
            else
            {
                _meterTimer.Stop();
                RestMeter.Width = 0;
                ResetVisualizerBars();
                ResetMixerPeakBars();
            }
        }

        private void ResetMixerPeakBars()
        {
            foreach (var tile in _mixerTiles.Values)
            {
                tile.PeakLevel = 0;
                tile.PeakBar.Width = 0;
            }
        }

        private void ResetVisualizerBars()
        {
            for (int i = 0; i < 5; i++) _vizHeights[i] = 4;
            ApplyVisualizerHeights();
        }

        private void ApplyVisualizerHeights()
        {
            Border[] restBars = [RestViz0, RestViz1, RestViz2, RestViz3, RestViz4];
            Border[] compactBars = [CompactViz0, CompactViz1, CompactViz2, CompactViz3, CompactViz4];
            Border[] notchBars = [NotchViz0, NotchViz1, NotchViz2, NotchViz3, NotchViz4];
            for (int i = 0; i < 5; i++)
            {
                double h = _vizHeights[i];
                restBars[i].Height = h;
                compactBars[i].Height = h;
                notchBars[i].Height = h;
            }
        }

        private void ApplyVisualizerAccentBrush(Brush brush)
        {
            Border[] restBars = [RestViz0, RestViz1, RestViz2, RestViz3, RestViz4];
            Border[] compactBars = [CompactViz0, CompactViz1, CompactViz2, CompactViz3, CompactViz4];
            Border[] notchBars = [NotchViz0, NotchViz1, NotchViz2, NotchViz3, NotchViz4];
            for (int i = 0; i < 5; i++)
            {
                restBars[i].Background = brush;
                compactBars[i].Background = brush;
                notchBars[i].Background = brush;
            }
        }

        private void TickMeter()
        {
            bool mixerActive = IsActive && IsVisible && _mode == Mode.Panel &&
                               _activeTab == NotchTab.CommandCenter && _appMixerOpen && _sessions != null;
            bool visualActive = IsActive && IsVisible &&
                                (_mode == Mode.Rest || _mode == Mode.Compact || _mode == Mode.Media ||
                                 (_mode == Mode.Panel && _activeTab == NotchTab.Media));

            if (!mixerActive && !visualActive)
            {
                UpdateMeterTimer();
                return;
            }

            if (mixerActive && _mixerTiles.Count > 0)
            {
                var sessions = _sessions!.GetActiveSessions();
                foreach (var s in sessions)
                {
                    if (_mixerTiles.TryGetValue(s.GroupKey, out var tile))
                    {
                        double maxPeakW = tile.TrackHost.ActualWidth > 0 ? tile.TrackHost.ActualWidth : 300.0;
                        float p = tile.IsMuted ? 0f : Math.Clamp(s.PeakValue, 0f, 1f);
                        double targetW = p * maxPeakW;
                        tile.PeakLevel += (targetW - tile.PeakLevel) * 0.45;
                        tile.PeakBar.Width = tile.PeakLevel < 0.5 ? 0 : tile.PeakLevel;
                        tile.PeakBar.Background = p > 0.85f ? Orange : Green;
                    }
                }
            }

            if (!visualActive) return;

            var output = PeekOutput;
            float peak = (_devices != null && output != null)
                ? Math.Clamp(_devices.GetDevicePeak(output.Id), 0f, 1f)
                : 0f;

            if (_mode == Mode.Rest && _settings.DynamicIsland.ShowLevelMeter && !HasActiveMedia && !_hoverTelemetryActive)
            {
                RestMeter.Width = peak * RestTrack.ActualWidth;
            }
            else
            {
                RestMeter.Width = 0;
            }

            bool playing = _nowPlaying?.Current?.IsPlaying == true;
            double energy = Math.Max(peak, playing ? 0.22 : 0.0);
            _vizPhase += 0.35;
            for (int i = 0; i < 5; i++)
            {
                double osc = 0.72 + 0.28 * Math.Sin(_vizPhase + i * 1.25);
                double target = energy > 0.01
                    ? 3.5 + 11.5 * Math.Clamp(energy * VizWeights[i] * osc, 0.0, 1.0)
                    : 3.5;
                _vizHeights[i] += (target - _vizHeights[i]) * 0.35;
            }
            ApplyVisualizerHeights();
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
