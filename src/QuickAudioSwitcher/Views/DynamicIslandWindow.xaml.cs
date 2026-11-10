using QuickAudioSwitcher.Localization;
using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Services;
using Wpf.Ui.Controls;

namespace QuickAudioSwitcher.Views
{
    /// <summary>
    /// Pro: a pill at the top-centre of the screen that morphs between states, like a phone's Dynamic Island:
    ///  - Hidden:  nothing on screen.
    ///  - Compact: a small pill with the track that is playing (optional).
    ///  - Event:   grows to show a volume / device / mic / profile change, then settles back.
    ///  - Media:   grows on hover to show the track with previous / play-pause / next.
    ///
    /// The window itself is a fixed transparent canvas (transparent pixels are click-through), so only the pill
    /// animates and only the pill takes the mouse. It never takes focus.
    /// </summary>
    public partial class DynamicIslandWindow : Window
    {
        private enum Mode { Hidden, Compact, Event, Media }

        private const double CompactWidth = 220, CompactHeight = 36, CompactRadius = 18;
        private const double EventWidth = 340, EventRadius = 28;
        private const double MediaWidth = 380, MediaHeight = 124, MediaRadius = 30;

        private static readonly Brush Blue = Frozen("#FF4CC2FF");
        private static readonly Brush Red = Frozen("#FFFF99A4");
        private static readonly Brush Green = Frozen("#FF6CCB5F");

        private readonly AppSettings _settings;
        private readonly ILicenseService? _license;
        private readonly INowPlayingService? _nowPlaying;
        private readonly DispatcherTimer _eventTimer;
        private readonly DispatcherTimer _leaveTimer;
        private readonly UIElement[] _panels;

        private Mode _mode = Mode.Hidden;
        private UIElement? _activePanel;
        private bool _pointerInside;
        private double _targetRadius = CompactRadius;

        public static readonly DependencyProperty PillRadiusProperty = DependencyProperty.Register(
            nameof(PillRadius), typeof(double), typeof(DynamicIslandWindow),
            new PropertyMetadata(CompactRadius, (d, e) =>
                ((DynamicIslandWindow)d).Pill.CornerRadius = new CornerRadius((double)e.NewValue)));

        public double PillRadius
        {
            get => (double)GetValue(PillRadiusProperty);
            set => SetValue(PillRadiusProperty, value);
        }

        public DynamicIslandWindow(AppSettings settings, ILicenseService? license = null, INowPlayingService? nowPlaying = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _license = license;
            _nowPlaying = nowPlaying;
            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();
            _panels = [CompactPanel, EventPanel, MediaPanel];

            _eventTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            _eventTimer.Tick += (_, _) => { _eventTimer.Stop(); SettleToIdle(); };

            _leaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _leaveTimer.Tick += (_, _) =>
            {
                _leaveTimer.Stop();
                if (!_pointerInside && _mode == Mode.Media) SettleToIdle();
            };

            Pill.MouseEnter += (_, _) =>
            {
                _pointerInside = true;
                _leaveTimer.Stop();
                if (_mode == Mode.Compact && _nowPlaying?.Current != null) ExpandMedia();
            };
            Pill.MouseLeave += (_, _) =>
            {
                _pointerInside = false;
                if (_mode == Mode.Media) _leaveTimer.Start();
            };

            if (_nowPlaying != null)
            {
                _nowPlaying.Changed += (_, _) => Dispatcher.BeginInvoke(OnNowPlayingChanged);
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            nint hwnd = new WindowInteropHelper(this).Handle;
            int ex = Win32Native.GetWindowLong(hwnd, Win32Native.GWL_EXSTYLE);
            // Never activate, never show in Alt+Tab. (No WS_EX_TRANSPARENT: the pill must receive hover and clicks.)
            Win32Native.SetWindowLong(hwnd, Win32Native.GWL_EXSTYLE,
                ex | Win32Native.WS_EX_TOPMOST | Win32Native.WS_EX_TOOLWINDOW | Win32Native.WS_EX_NOACTIVATE);
        }

        /// <summary>True when the island should replace the classic OSD (setting on and Pro/trial active).</summary>
        public bool IsActive => _settings.DynamicIsland.Enabled && (_license == null || _license.IsPro);

        private static Brush Frozen(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }

        private void PositionTopCenter()
        {
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2.0;
            Top = 0;
        }

        // ------------------------------------------------------------------ events (OSD replacement)

        public void ShowVolume(string title, int percent, bool isMuted)
        {
            SymbolRegular icon = isMuted || percent == 0 ? SymbolRegular.SpeakerMute24
                : percent < 34 ? SymbolRegular.Speaker024
                : percent < 67 ? SymbolRegular.Speaker124
                : SymbolRegular.Speaker224;
            ShowEvent(icon, title, isMuted ? Loc.Get("Common_Muted") : $"{percent}%", isMuted ? 0 : percent, isMuted ? Red : Blue);
        }

        public void ShowDeviceSwitch(string deviceName, bool isPlayback) =>
            ShowEvent(isPlayback ? SymbolRegular.Speaker224 : SymbolRegular.Mic24,
                Loc.Get(isPlayback ? "Osd_Playback" : "Osd_Capture"), deviceName, null, Blue);

        public void ShowMicMute(bool isMuted) =>
            ShowEvent(isMuted ? SymbolRegular.MicOff24 : SymbolRegular.Mic24,
                Loc.Get("Common_Microphone"), Loc.Get(isMuted ? "Osd_MicMuted" : "Osd_MicLive"), null, isMuted ? Red : Green);

        public void ShowProfileSwitch(AudioProfile profile)
        {
            SymbolRegular icon = profile.Icon switch
            {
                "Headset" or "Headphones" => SymbolRegular.Headphones24,
                "Speaker" or "Speakers" => SymbolRegular.Speaker224,
                "Mic" or "Microphone" => SymbolRegular.Mic24,
                "GameController" => SymbolRegular.Games24,
                _ => SymbolRegular.Options24
            };
            ShowEvent(icon, Loc.Get("Osd_Profile"), profile.Name, null, Blue);
        }

        public void ShowInfo(string message, SymbolRegular icon) =>
            ShowEvent(icon, "Quick Audio Switcher", message, null, Blue);

        private void ShowEvent(SymbolRegular icon, string title, string value, double? levelPercent, Brush tone)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!IsActive || !_settings.Osd.Enabled) return;

                EventIcon.Symbol = icon;
                EventIcon.Foreground = icon == SymbolRegular.MicOff24 || tone == Red ? Red : (Brush)FindResource("IslandText");
                EventTitle.Text = title;
                EventValue.Text = value;
                EventFill.Background = tone;

                bool hasLevel = levelPercent.HasValue;
                EventTrack.Visibility = hasLevel ? Visibility.Visible : Visibility.Collapsed;
                double height = hasLevel ? 76 : (value.Length > 34 ? 70 : 60);
                EventValue.TextWrapping = !hasLevel && value.Length > 34 ? TextWrapping.Wrap : TextWrapping.NoWrap;
                EventValue.MaxHeight = 40;
                if (hasLevel)
                {
                    double track = EventWidth - 42;
                    EventFill.Width = Math.Max(0, Math.Min(100, levelPercent!.Value)) / 100.0 * track;
                }

                _leaveTimer.Stop();
                _mode = Mode.Event;
                Morph(EventWidth, height, EventRadius, EventPanel);

                int duration = _settings.Osd.DurationMs;
                _eventTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(duration + 300, 1200, 6000));
                _eventTimer.Stop();
                _eventTimer.Start();
            });
        }

        // ------------------------------------------------------------------ now playing

        private bool ShouldShowCompact =>
            IsActive && _settings.DynamicIsland.ShowNowPlaying && _nowPlaying?.Current is { IsPlaying: true };

        /// <summary>Re-evaluates what to show (setting toggled, licence changed). Call on the UI thread.</summary>
        public void Refresh()
        {
            if (!IsActive)
            {
                _eventTimer.Stop();
                _mode = Mode.Hidden;
                HideIsland();
                return;
            }
            OnNowPlayingChanged();
        }

        private void OnNowPlayingChanged()
        {
            var np = _nowPlaying?.Current;
            if (np != null)
            {
                CompactText.Text = string.IsNullOrWhiteSpace(np.Artist) ? np.Title : $"{np.Title} · {np.Artist}";
                CompactIcon.Symbol = np.IsPlaying ? SymbolRegular.MusicNote124 : SymbolRegular.Pause24;
                MediaTitle.Text = np.Title;
                MediaArtist.Text = string.IsNullOrWhiteSpace(np.SourceApp) ? np.Artist
                    : string.IsNullOrWhiteSpace(np.Artist) ? np.SourceApp : $"{np.Artist} · {np.SourceApp}";
                PlayPauseIcon.Symbol = np.IsPlaying ? SymbolRegular.Pause24 : SymbolRegular.Play24;
                BtnPrevious.IsEnabled = np.CanPrevious;
                BtnNext.IsEnabled = np.CanNext;
            }

            if (_mode == Mode.Event) return;                       // the event settles back to idle by itself
            if (_mode == Mode.Media && _pointerInside) return;     // keep the card stable under the pointer

            if (ShouldShowCompact)
            {
                if (_mode != Mode.Compact)
                {
                    _mode = Mode.Compact;
                    Morph(CompactWidth, CompactHeight, CompactRadius, CompactPanel);
                }
            }
            else if (_mode == Mode.Compact || _mode == Mode.Media)
            {
                _mode = Mode.Hidden;
                HideIsland();
            }
        }

        /// <summary>Grows the pill into the media card (also what hovering does). Public for the snapshot tool.</summary>
        public void ExpandMedia()
        {
            _mode = Mode.Media;
            Morph(MediaWidth, MediaHeight, MediaRadius, MediaPanel);
        }

        private void SettleToIdle()
        {
            if (ShouldShowCompact)
            {
                _mode = Mode.Compact;
                Morph(CompactWidth, CompactHeight, CompactRadius, CompactPanel);
            }
            else
            {
                _mode = Mode.Hidden;
                HideIsland();
            }
        }

        private async void OnPlayPauseClicked(object sender, RoutedEventArgs e) { if (_nowPlaying != null) await _nowPlaying.TogglePlayPauseAsync(); }
        private async void OnNextClicked(object sender, RoutedEventArgs e) { if (_nowPlaying != null) await _nowPlaying.NextAsync(); }
        private async void OnPreviousClicked(object sender, RoutedEventArgs e) { if (_nowPlaying != null) await _nowPlaying.PreviousAsync(); }

        // ------------------------------------------------------------------ animation

        private void Morph(double width, double height, double radius, UIElement panel)
        {
            bool wasHidden = Visibility != Visibility.Visible || Pill.Opacity < 0.05;
            if (Visibility != Visibility.Visible)
            {
                PositionTopCenter();
                Visibility = Visibility.Visible;
            }

            double fromW = wasHidden ? Math.Max(90, width * 0.55) : Pill.ActualWidth;
            double fromH = wasHidden ? Math.Max(26, height * 0.6) : Pill.ActualHeight;
            if (fromW < 1) fromW = width;
            if (fromH < 1) fromH = height;

            // Back-ease overshoot gives the springy "island" feel when growing; a plain cubic when shrinking.
            IEasingFunction grow = new BackEase { Amplitude = 0.28, EasingMode = EasingMode.EaseOut };
            IEasingFunction shrink = new CubicEase { EasingMode = EasingMode.EaseInOut };
            bool growing = width * height >= fromW * fromH;
            var ease = growing ? grow : shrink;
            var dur = TimeSpan.FromMilliseconds(growing ? 380 : 260);

            Pill.Width = width;
            Pill.Height = height;
            Pill.BeginAnimation(WidthProperty, new DoubleAnimation(fromW, width, dur) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            Pill.BeginAnimation(HeightProperty, new DoubleAnimation(fromH, height, dur) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            _targetRadius = radius;
            BeginAnimation(PillRadiusProperty, new DoubleAnimation(PillRadius, radius, dur) { FillBehavior = FillBehavior.HoldEnd });

            double fromOpacity = Pill.Opacity;
            Pill.Opacity = 1;
            Pill.BeginAnimation(OpacityProperty, new DoubleAnimation(fromOpacity, 1, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.Stop });

            SwitchPanel(panel);
        }

        private void SwitchPanel(UIElement target)
        {
            if (ReferenceEquals(_activePanel, target)) return;
            _activePanel = target;
            foreach (var p in _panels)
            {
                if (ReferenceEquals(p, target))
                {
                    p.Visibility = Visibility.Visible;
                    p.Opacity = 1;
                    p.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170))
                    {
                        BeginTime = TimeSpan.FromMilliseconds(80),
                        FillBehavior = FillBehavior.Stop
                    });
                }
                else if (p.Visibility == Visibility.Visible)
                {
                    var capture = p;
                    var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(90)) { FillBehavior = FillBehavior.Stop };
                    fade.Completed += (_, _) =>
                    {
                        if (!ReferenceEquals(_activePanel, capture)) capture.Visibility = Visibility.Collapsed;
                    };
                    capture.Opacity = 0;
                    capture.BeginAnimation(OpacityProperty, fade);
                }
            }
        }

        /// <summary>Jumps every running animation to its end state. Used by the UI snapshot tool.</summary>
        public void SkipAnimations()
        {
            Pill.BeginAnimation(WidthProperty, null);
            Pill.BeginAnimation(HeightProperty, null);
            Pill.BeginAnimation(OpacityProperty, null);
            BeginAnimation(PillRadiusProperty, null);
            PillRadius = _targetRadius;
            foreach (var p in _panels) p.BeginAnimation(OpacityProperty, null);
            if (_activePanel != null)
            {
                foreach (var p in _panels) p.Visibility = ReferenceEquals(p, _activePanel) ? Visibility.Visible : Visibility.Collapsed;
                _activePanel.Opacity = 1;
                Pill.Opacity = 1;
            }
        }

        private void HideIsland()
        {
            if (Visibility != Visibility.Visible) return;
            _activePanel = null;
            var fade = new DoubleAnimation(Pill.Opacity, 0, TimeSpan.FromMilliseconds(200)) { FillBehavior = FillBehavior.Stop };
            fade.Completed += (_, _) =>
            {
                if (_mode == Mode.Hidden)
                {
                    Visibility = Visibility.Hidden;
                    foreach (var p in _panels) p.Visibility = Visibility.Collapsed;
                }
            };
            Pill.Opacity = 0;
            Pill.BeginAnimation(OpacityProperty, fade);
            var shrink = new DoubleAnimation(Pill.ActualWidth, Math.Max(90, Pill.ActualWidth * 0.6), TimeSpan.FromMilliseconds(200))
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            Pill.Width = Math.Max(90, Pill.ActualWidth * 0.6);
            Pill.BeginAnimation(WidthProperty, shrink);
        }
    }
}
