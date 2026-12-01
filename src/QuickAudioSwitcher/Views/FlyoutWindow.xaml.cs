using QuickAudioSwitcher.Localization;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Views
{
    // Backward-compatibility alias/subclass for SessionViewModel
    public class SessionViewModel : FlyoutSessionViewModel
    {
        public SessionViewModel(IAudioRoutingService? routingService = null) : base(routingService) { }
    }

    public partial class FlyoutWindow : Window, IDisposable
    {
        private readonly IAudioDeviceService? _deviceService;
        private readonly IAudioSessionService? _sessionService;
        private readonly IAudioRoutingService? _routingService;
        private readonly ILicenseService? _licenseService;
        private readonly AppSettings? _settings;
        private readonly DispatcherTimer _peakTimer;
        private long _lastDeactivatedTimestamp;

        public FlyoutViewModel ViewModel { get; }

        public ObservableCollection<DeviceViewModel> OutputDevices => ViewModel.OutputDevices;
        public ObservableCollection<DeviceViewModel> InputDevices => ViewModel.InputDevices;
        public ObservableCollection<FlyoutSessionViewModel> Sessions => ViewModel.Sessions;

        public FlyoutWindow(FlyoutViewModel viewModel, ILicenseService? licenseService = null, AppSettings? settings = null)
        {
            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();
            ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            _licenseService = licenseService;
            _settings = settings;
            DataContext = ViewModel;

            ViewModel.RequestPaywall += (s, e) => ShowPaywall();

            _peakTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(33) // ~30-60 FPS
            };
            _peakTimer.Tick += (s, e) => UpdatePeakMeters();

            Loaded += (s, e) =>
            {
                ApplyDwmBackdrop();
                PositionBottomRight();
            };

            Deactivated += OnWindowDeactivated;

            // The flyout sizes to its content and the app list fills in after it opens, so the first placement can
            // be too high/low. Re-anchor to the taskbar whenever the size changes so it never spills off screen.
            SizeChanged += (_, _) =>
            {
                if (IsVisible) PositionNextToTaskbar(updateLayout: false);
            };

            // While a volume slider is being dragged, device-list refreshes wait (the row must not be rebuilt
            // under the user's mouse) and stale values never overwrite what the user is setting.
            AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent,
                new System.Windows.Controls.Primitives.DragStartedEventHandler((_, _) => ViewModel.IsUserAdjustingVolume = true));
            AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent,
                new System.Windows.Controls.Primitives.DragCompletedEventHandler((_, _) => ViewModel.IsUserAdjustingVolume = false));
        }

        public FlyoutWindow(
            IAudioDeviceService deviceService,
            IAudioSessionService sessionService,
            IAudioRoutingService? routingService = null,
            ILicenseService? licenseService = null,
            AppSettings? settings = null,
            ISpatialAudioService? spatialAudioService = null,
            IChatMixEngine? chatMixEngine = null)
            : this(new FlyoutViewModel(
                deviceService,
                sessionService,
                routingService ?? new AudioRoutingService(sessionService: sessionService, deviceService: deviceService),
                licenseService,
                spatialAudioService,
                settings,
                chatMixEngine: chatMixEngine),
                licenseService,
                settings)
        {
            _deviceService = deviceService;
            _sessionService = sessionService;
            _routingService = routingService;
        }

        public void ShowPaywall()
        {
            var paywall = new PaywallWindow(_licenseService);
            paywall.Owner = this;
            // The paywall buys and restores by itself (and shows the result); nothing more to do here.
            paywall.ShowDialog();
        }

        private void ApplyDwmBackdrop()
        {
            // FlyoutWindow uses AllowsTransparency="True" with a 12px shadow margin and Smoked Liquid Glass
            // WPF visuals. Applying DWMSBT_TRANSIENTWINDOW (Windows 11 Acrylic) on a layered transparent
            // window causes Windows to draw an unwanted light-gray 12px frame behind the shadow margin.
            // Keep pure WPF layered transparency so the rounded glass shell and soft shadow render cleanly.
        }

        /// <summary>
        /// Places the flyout next to the taskbar, wherever it is (bottom, top, left or right), on the
        /// primary screen: the work area excludes the taskbar, so the edge it was trimmed from tells us where it is.
        /// </summary>
        public void PositionBottomRight() => PositionNextToTaskbar(updateLayout: true);

        private void PositionNextToTaskbar(bool updateLayout)
        {
            if (updateLayout) UpdateLayout();
            double h = ActualHeight > 0 ? ActualHeight : (double.IsNaN(Height) || Height <= 0 ? 380 : Height);
            double w = ActualWidth > 0 ? ActualWidth : (double.IsNaN(Width) || Width <= 0 ? 360 : Width);

            var work = SystemParameters.WorkArea;
            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;
            const double gap = 4; // the window already has a 12px shadow margin

            bool taskbarTop = work.Top > 0;
            bool taskbarLeft = work.Left > 0;
            bool taskbarRight = work.Right < screenW - 1 && !taskbarLeft;

            double bottomGap = gap;
            if (!taskbarTop && _settings?.DynamicIsland.TaskbarSpectrumDockEnabled == true)
            {
                // Leave room for the 34px Unified Spectrum Dock (docked 8px above work.Bottom -> 42px)
                // minus FlyoutWindow's 12px shadow margin so the Flyout floats cleanly 6px above the Dock.
                bottomGap = 36;
            }

            double left = taskbarLeft ? work.Left + gap : work.Right - w - gap;
            double top = taskbarTop ? work.Top + gap : work.Bottom - h - bottomGap;
            if (taskbarRight) left = work.Right - w - gap;

            Left = Math.Max(work.Left, Math.Min(left, work.Right - w));
            Top = Math.Max(work.Top, Math.Min(top, work.Bottom - h));
            _opensDownward = taskbarTop;
        }

        private bool _opensDownward;

        /// <summary>Short fade + slide from the taskbar edge (Windows 11 flyout feel).</summary>
        private void PlayOpenAnimation()
        {
            if (!SystemParameters.ClientAreaAnimation) return; // respect "Animation effects" off
            var transform = new System.Windows.Media.TranslateTransform(0, _opensDownward ? -12 : 12);
            Surface.RenderTransform = transform;
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(160);
            transform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0, duration) { EasingFunction = ease });
            Surface.BeginAnimation(OpacityProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        }

        public void ToggleVisibility()
        {
            if (Visibility == Visibility.Visible)
            {
                HideFlyout();
            }
            else
            {
                // UI-05: Prevent rapid reopen if deactivated within 250ms due to tray icon click
                if (_lastDeactivatedTimestamp > 0 &&
                    System.Diagnostics.Stopwatch.GetElapsedTime(_lastDeactivatedTimestamp).TotalMilliseconds < 250)
                {
                    return;
                }
                ShowFlyout();
            }
        }

        public void ShowFlyout()
        {
            ViewModel.Refresh();

            Visibility = Visibility.Visible;
            PositionBottomRight();
            PlayOpenAnimation();
            Activate();
            Focus();

            ViewModel.StartPeakMonitoring();
            _peakTimer.Start();
        }

        public void HideFlyout()
        {
            Visibility = Visibility.Hidden;
            _peakTimer.Stop();
            ViewModel.StopPeakMonitoring();
        }

        public void RouteSessionToDevice(string groupKey, string? deviceId)
        {
            var session = ViewModel.Sessions.FirstOrDefault(x => x.GroupKey == groupKey || x.ProcessName == groupKey);
            if (session != null)
            {
                if (string.IsNullOrEmpty(deviceId))
                {
                    session.SelectedDevice = session.AvailableDevices.FirstOrDefault(d => d.IsSystemDefault)
                                             ?? session.AvailableDevices.FirstOrDefault();
                }
                else
                {
                    session.SelectedDevice = session.AvailableDevices.FirstOrDefault(d => string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase))
                                             ?? session.AvailableDevices.FirstOrDefault(d => d.IsSystemDefault);
                }
            }
        }

        private void UpdatePeakMeters()
        {
            if (Visibility != Visibility.Visible) return;

            var gen = _settings?.General ?? App.Settings?.General;
            bool enabled = gen?.EnableFluentAudioGlow ?? true;
            if (!enabled)
            {
                return;
            }

            bool pauseOnBattery = gen?.PauseGlowOnBatterySaver ?? true;
            if (pauseOnBattery && Win32Native.IsBatterySaverActive())
            {
                if (_peakTimer.Interval != TimeSpan.FromMilliseconds(120))
                {
                    _peakTimer.Interval = TimeSpan.FromMilliseconds(120);
                }
            }
            else
            {
                if (_peakTimer.Interval != TimeSpan.FromMilliseconds(33))
                {
                    _peakTimer.Interval = TimeSpan.FromMilliseconds(33);
                }
            }

            ViewModel.UpdatePeakMeters();
        }

        private void OnMasterSliderValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (sender is Slider { Tag: string deviceId })
            {
                float linear = (float)Math.Clamp(e.NewValue / 100.0, 0.0, 1.0);
                ViewModel.SetMasterVolume(deviceId, linear);
            }
        }

        private void OnOutputDeviceSelected(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton { Tag: string deviceId })
            {
                ViewModel.SetDefaultOutputDevice(deviceId);
            }
        }

        private void OnInputDeviceSelected(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton { Tag: string deviceId })
            {
                ViewModel.SetDefaultInputDevice(deviceId);
            }
        }

        private void OnDeviceMuteClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string deviceId })
            {
                ViewModel.ToggleMasterMute(deviceId);
            }
        }

        private void OnSessionSliderValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (sender is Slider { Tag: string groupKey })
            {
                float linear = AudioMath.PercentToAmplitude((int)e.NewValue);
                ViewModel.SetSessionVolume(groupKey, linear);
            }
        }

        private void OnSessionMuteClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string groupKey })
            {
                var s = ViewModel.Sessions.FirstOrDefault(x => x.GroupKey == groupKey);
                if (s != null)
                {
                    ViewModel.SetSessionMute(groupKey, !s.IsMuted);
                }
            }
        }

        private void OnPinClick(object sender, RoutedEventArgs e)
        {
            ViewModel.TogglePin();
            Topmost = ViewModel.IsPinned;
        }

        private void OnChatMixSliderDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ViewModel.ResetChatMix();
        }

        private void OnResetChatMixClick(object sender, RoutedEventArgs e)
        {
            ViewModel.ResetChatMix();
        }

        // ---- Drag an app onto an output device to route it there (the ComboBox stays for keyboard users) ----
        private const string SessionDragFormat = "QAS.Session";
        private Point _sessionDragOrigin;

        private void OnSessionDragStart(object sender, MouseButtonEventArgs e) =>
            _sessionDragOrigin = e.GetPosition(null);

        private void OnSessionDragMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || sender is not FrameworkElement el || el.DataContext is not FlyoutSessionViewModel session) return;
            if (!session.CanRoute) return;
            var now = e.GetPosition(null);
            if (Math.Abs(now.X - _sessionDragOrigin.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(now.Y - _sessionDragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            DragDrop.DoDragDrop(el, new DataObject(SessionDragFormat, session), DragDropEffects.Move);
        }

        private void OnDeviceDragOver(object sender, DragEventArgs e)
        {
            bool ok = e.Data.GetDataPresent(SessionDragFormat);
            e.Effects = ok ? DragDropEffects.Move : DragDropEffects.None;
            if (ok && sender is Border b) b.BorderBrush = (System.Windows.Media.Brush)FindResource("AccentFillColorDefaultBrush");
            e.Handled = true;
        }

        private void OnDeviceDragLeave(object sender, DragEventArgs e)
        {
            if (sender is Border b) b.ClearValue(Border.BorderBrushProperty);
        }

        private void OnDeviceDrop(object sender, DragEventArgs e)
        {
            if (sender is not Border b) return;
            b.ClearValue(Border.BorderBrushProperty);
            if (e.Data.GetData(SessionDragFormat) is FlyoutSessionViewModel session && b.DataContext is DeviceViewModel device)
                session.RouteToDevice(device.Id);
            e.Handled = true;
        }

        private void OnDeviceCardClicked(object sender, MouseButtonEventArgs e)
        {
            // Do not trigger device switch when clicking inside interactive controls (Slider, Thumb, Button, RadioButton)
            if (e.OriginalSource is DependencyObject dep)
            {
                DependencyObject? curr = dep;
                while (curr != null && curr != sender)
                {
                    if (curr is Slider || curr is System.Windows.Controls.Primitives.Thumb || curr is Button || curr is RadioButton)
                    {
                        return;
                    }
                    curr = System.Windows.Media.VisualTreeHelper.GetParent(curr);
                }
            }

            if (sender is FrameworkElement fe && fe.DataContext is DeviceViewModel dev)
            {
                if (dev.DataFlow == EDataFlow.eRender)
                {
                    ViewModel.SetDefaultOutputDevice(dev.Id);
                }
                else
                {
                    ViewModel.SetDefaultInputDevice(dev.Id);
                }
            }
        }

        private void OnUnlockProClick(object sender, RoutedEventArgs e)
        {
            ShowPaywall();
        }

        private void OnCompactModeClick(object sender, RoutedEventArgs e)
        {
            ViewModel.ToggleCompactMode();
        }

        private void OnSpatialAudioClick(object sender, RoutedEventArgs e)
        {
            if (_licenseService != null && !_licenseService.IsPro)
            {
                ShowPaywall();
                return;
            }

            ViewModel.ToggleSpatialAudio();
        }

        public event EventHandler? OpenSettingsRequested;

        private void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            if (!ViewModel.IsPinned)
            {
                HideFlyout();
            }
            OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
        }

        private void OnWindowDeactivated(object? sender, EventArgs e)
        {
            _lastDeactivatedTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!ViewModel.IsPinned)
            {
                HideFlyout();
            }
        }

        public void Dispose()
        {
            _peakTimer.Stop();
            ViewModel.Dispose();
        }
    }
}
