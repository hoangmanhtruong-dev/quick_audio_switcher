using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Views;

namespace QuickAudioSwitcher.Services
{
    /// <summary>
    /// Coordinates the 4 standalone PRO Desktop Surfaces (Side Edge Notch, Streamer Glass HUD,
    /// Taskbar Spectrum Dock, Rounded Screen Corners) plus the 10-second Live Preview experience.
    /// </summary>
    public sealed class ProSurfacesManager : IDisposable
    {
        private readonly AppSettings _settings;
        private readonly ILicenseService? _license;
        private readonly IAudioDeviceService _devices;
        private readonly IAudioSessionService _sessions;
        private readonly IChatMixEngine? _chatMix;
        private readonly IMicrophoneWatcher? _micWatcher;
        private readonly Action? _quickSwitchOutput;
        private readonly Action? _saveSettings;

        private SideEdgeNotchWindow? _sideEdgeNotch;
        private StreamerHudWindow? _streamerHud;
        private TaskbarSpectrumDockWindow? _spectrumDock;
        private ScreenCornersWindow? _screenCorners;

        private Window? _previewToast;
        private TextBlock? _previewToastText;
        private DispatcherTimer? _previewTimer;
        private int _previewSecondsRemaining;
        private Color _currentAccentColor = IslandThemeEngine.ResolveAccentColor(null, null);
        private bool _disposed;

        public bool IsPreviewActive { get; private set; }

        public bool CanShowProSurfaces => (_license == null || _license.IsPro) || IsPreviewActive;

        public bool IsSideEdgeNotchActive => CanShowProSurfaces && (_settings.DynamicIsland.SideEdgeNotchEnabled || IsPreviewActive);

        public event Action? OpenPaywallRequested;
        public event Action<int>? PreviewSecondsRemainingChanged;

        public ProSurfacesManager(
            AppSettings settings,
            ILicenseService? license,
            IAudioDeviceService devices,
            IAudioSessionService sessions,
            IChatMixEngine? chatMix,
            IMicrophoneWatcher? micWatcher,
            Action? quickSwitchOutput = null,
            Action? saveSettings = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _license = license;
            _devices = devices;
            _sessions = sessions;
            _chatMix = chatMix;
            _micWatcher = micWatcher;
            _quickSwitchOutput = quickSwitchOutput;
            _saveSettings = saveSettings;

            if (_devices != null)
            {
                _devices.DeviceVolumeChanged += OnDeviceVolumeChanged;
            }
        }

        /// <summary>
        /// Activates all 4 standalone PRO desktop surfaces live on screen for <paramref name="duration"/>
        /// with a floating obsidian countdown toast, then hides non-Pro surfaces and invokes <see cref="OpenPaywallRequested"/>.
        /// </summary>
        public void StartLivePreview(TimeSpan duration)
        {
            if (_disposed) return;

            int totalSeconds = Math.Max(1, (int)Math.Ceiling(duration.TotalSeconds));
            IsPreviewActive = true;
            _previewSecondsRemaining = totalSeconds;
            PreviewSecondsRemainingChanged?.Invoke(_previewSecondsRemaining);

            RunOnUi(() =>
            {
                if (_disposed || !IsPreviewActive) return;

                _previewTimer?.Stop();

                RefreshCore();

                // Showcase interactive surfaces immediately during preview
                _sideEdgeNotch?.PopVolumeBriefly();
                _screenCorners?.PulseAccent();

                ShowOrUpdatePreviewToast(_previewSecondsRemaining);

                _previewTimer ??= CreatePreviewTimer();
                _previewTimer.Start();
            });
        }

        /// <summary>Stops an active live preview immediately without opening the paywall.</summary>
        public void StopLivePreview()
        {
            if (_disposed && !IsPreviewActive) return;

            bool wasActive = IsPreviewActive;
            IsPreviewActive = false;
            _previewSecondsRemaining = 0;
            if (wasActive)
            {
                PreviewSecondsRemainingChanged?.Invoke(0);
            }

            RunOnUi(() =>
            {
                _previewTimer?.Stop();
                HidePreviewToast();

                if (!_disposed)
                {
                    RefreshCore();
                }
            });
        }

        /// <summary>Creates/shows or hides each of the 4 windows cleanly on the UI dispatcher.</summary>
        public void Refresh()
        {
            if (_disposed) return;
            RunOnUi(RefreshCore);
        }

        /// <summary>Triggers a subtle ambient pulse on the rounded screen corners when audio devices switch.</summary>
        public void NotifyDeviceSwitched()
        {
            if (_disposed) return;
            RunOnUi(() =>
            {
                if (_screenCorners is { IsVisible: true })
                {
                    _screenCorners.PulseAccent();
                }
            });
        }

        /// <summary>Applies the active theme accent color to all standalone Pro desktop surfaces.</summary>
        public void ApplyAccentColor(Color accent)
        {
            if (_disposed) return;
            _currentAccentColor = accent;
            RunOnUi(() =>
            {
                if (_disposed) return;
                _sideEdgeNotch?.ApplyAccentColor(accent);
                _streamerHud?.ApplyAccentColor(accent);
                _spectrumDock?.ApplyAccentColor(accent);
                _screenCorners?.ApplyAccentColor(accent);
            });
        }

        /// <summary>Pops the Side-Edge Notch open briefly to display Master Volume.</summary>
        public void PopSideEdgeVolume()
        {
            if (_disposed) return;
            RunOnUi(() =>
            {
                if (_disposed) return;
                _sideEdgeNotch?.PopVolumeBriefly();
            });
        }

        /// <summary>Unlocks click-through mode on the Streamer Glass HUD so the user can reposition it.</summary>
        public void UnlockStreamerHudClickThrough()
        {
            if (_disposed) return;
            _settings.DynamicIsland.StreamerHudClickThrough = false;
            RunOnUi(() =>
            {
                if (_disposed) return;
                _streamerHud?.SetClickThrough(false);
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_devices != null)
            {
                _devices.DeviceVolumeChanged -= OnDeviceVolumeChanged;
            }

            RunOnUi(() =>
            {
                _previewTimer?.Stop();
                _previewTimer = null;
                IsPreviewActive = false;

                CloseWindow(ref _previewToast);
                _previewToastText = null;
                CloseWindow(ref _sideEdgeNotch);
                CloseWindow(ref _streamerHud);
                CloseWindow(ref _spectrumDock);
                CloseWindow(ref _screenCorners);
            });
        }

        private void OnDeviceVolumeChanged(object? sender, (string DeviceId, float Volume, bool IsMuted) ev)
        {
            if (_disposed) return;
            RunOnUi(() =>
            {
                if (_disposed || _sideEdgeNotch is not { IsVisible: true }) return;
                var defaultOut = _devices?.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
                if (defaultOut != null && string.Equals(defaultOut.Id, ev.DeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    _sideEdgeNotch.PopVolumeBriefly();
                }
            });
        }

        private void RefreshCore()
        {
            if (_disposed) return;

            var d = _settings.DynamicIsland;
            bool allow = CanShowProSurfaces;

            bool showSideEdge = IsPreviewActive || (allow && d.SideEdgeNotchEnabled);
            bool showSpectrumDock = IsPreviewActive || (allow && d.TaskbarSpectrumDockEnabled);
            // Unified 3-in-1 Dock absorbs Streamer HUD when Spectrum Dock is active (eliminates redundant bottom-right bars).
            bool showStreamerHud = !showSpectrumDock && (IsPreviewActive || (allow && d.StreamerGlassHudEnabled));
            bool showScreenCorners = IsPreviewActive || (allow && d.RoundedScreenCornersEnabled);

            if (showSideEdge && _devices != null)
            {
                if (_sideEdgeNotch == null)
                {
                    _sideEdgeNotch = new SideEdgeNotchWindow(_settings, _devices, _sessions, _chatMix);
                    _sideEdgeNotch.ApplyAccentColor(_currentAccentColor);
                }
                _sideEdgeNotch.RefreshLayout();
                if (!_sideEdgeNotch.IsVisible) _sideEdgeNotch.Show();
            }
            else if (_sideEdgeNotch is { IsVisible: true })
            {
                _sideEdgeNotch.Hide();
            }

            if (showStreamerHud && _devices != null)
            {
                if (_streamerHud == null)
                {
                    _streamerHud = new StreamerHudWindow(_settings, _devices, _chatMix, _micWatcher);
                    _streamerHud.SettingsChanged += () => _saveSettings?.Invoke();
                    _streamerHud.ApplyAccentColor(_currentAccentColor);
                }
                _streamerHud.RefreshSettings();
                if (!_streamerHud.IsVisible) _streamerHud.Show();
            }
            else if (_streamerHud is { IsVisible: true })
            {
                _streamerHud.Hide();
            }

            if (showSpectrumDock && _devices != null)
            {
                if (_spectrumDock == null)
                {
                    _spectrumDock = new TaskbarSpectrumDockWindow(_devices, _micWatcher, _quickSwitchOutput);
                    _spectrumDock.ApplyAccentColor(_currentAccentColor);
                }
                _spectrumDock.Reposition();
                if (!_spectrumDock.IsVisible) _spectrumDock.Show();
            }
            else if (_spectrumDock is { IsVisible: true })
            {
                _spectrumDock.Hide();
            }

            if (showScreenCorners)
            {
                if (_screenCorners == null)
                {
                    _screenCorners = new ScreenCornersWindow(_devices, _micWatcher);
                    _screenCorners.ApplyAccentColor(_currentAccentColor);
                }
                _screenCorners.RefreshBounds();
                if (!_screenCorners.IsVisible) _screenCorners.Show();
            }
            else if (_screenCorners is { IsVisible: true })
            {
                _screenCorners.Hide();
            }
        }

        private DispatcherTimer CreatePreviewTimer()
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                if (_disposed || !IsPreviewActive)
                {
                    timer.Stop();
                    return;
                }

                _previewSecondsRemaining--;
                if (_previewSecondsRemaining > 0)
                {
                    ShowOrUpdatePreviewToast(_previewSecondsRemaining);
                    PreviewSecondsRemainingChanged?.Invoke(_previewSecondsRemaining);
                }
                else
                {
                    timer.Stop();
                    IsPreviewActive = false;
                    _previewSecondsRemaining = 0;
                    HidePreviewToast();
                    PreviewSecondsRemainingChanged?.Invoke(0);
                    RefreshCore();
                    OpenPaywallRequested?.Invoke();
                }
            };
            return timer;
        }

        private void ShowOrUpdatePreviewToast(int secondsRemaining)
        {
            if (_previewToast == null)
            {
                var bg = (SolidColorBrush)new BrushConverter().ConvertFromString("#EE09090F")!;
                bg.Freeze();
                var border = (SolidColorBrush)new BrushConverter().ConvertFromString("#554CC2FF")!;
                border.Freeze();
                var fg = (SolidColorBrush)new BrushConverter().ConvertFromString("#F5FFFFFF")!;
                fg.Freeze();

                _previewToastText = new TextBlock
                {
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = fg,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                var pill = new Border
                {
                    CornerRadius = new CornerRadius(16),
                    Background = bg,
                    BorderBrush = border,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(16, 7, 16, 7),
                    Child = _previewToastText
                };

                var win = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    Topmost = true,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    ResizeMode = ResizeMode.NoResize,
                    SizeToContent = SizeToContent.WidthAndHeight,
                    IsHitTestVisible = false,
                    Content = pill
                };

                win.SourceInitialized += (_, _) =>
                {
                    nint hwnd = new WindowInteropHelper(win).Handle;
                    int ex = Win32Native.GetWindowLong(hwnd, Win32Native.GWL_EXSTYLE);
                    Win32Native.SetWindowLong(hwnd, Win32Native.GWL_EXSTYLE,
                        ex | Win32Native.WS_EX_TOPMOST | Win32Native.WS_EX_TOOLWINDOW |
                        Win32Native.WS_EX_NOACTIVATE | Win32Native.WS_EX_TRANSPARENT);
                };

                win.SizeChanged += (_, _) => PositionPreviewToast(win);
                _previewToast = win;
            }

            if (_previewToastText != null)
            {
                _previewToastText.Text = QuickAudioSwitcher.Localization.Loc.Format("ProSurfaces_PreviewToastFormat", secondsRemaining);
            }

            if (!_previewToast.IsVisible)
            {
                _previewToast.Show();
            }
            PositionPreviewToast(_previewToast);
        }

        private static void PositionPreviewToast(Window win)
        {
            var work = SystemParameters.WorkArea;
            double w = win.ActualWidth > 0 ? win.ActualWidth : 280;
            win.Left = work.Left + (work.Width - w) / 2.0;
            win.Top = work.Top + 56;
        }

        private void HidePreviewToast()
        {
            if (_previewToast is { IsVisible: true })
            {
                _previewToast.Hide();
            }
        }

        private static void CloseWindow<T>(ref T? window) where T : Window
        {
            if (window == null) return;
            try { window.Close(); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            window = null;
        }

        private static void RunOnUi(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return;

            if (dispatcher.CheckAccess())
            {
                action();
            }
            else
            {
                dispatcher.BeginInvoke(action);
            }
        }
    }
}
