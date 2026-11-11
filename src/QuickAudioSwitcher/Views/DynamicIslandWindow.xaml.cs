using QuickAudioSwitcher.Localization;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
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
    ///  - Compact: a small pill with the track that is playing (with its cover) and/or an orange dot while an app
    ///             is using the microphone.
    ///  - Event:   grows to show a volume / device (with Bluetooth battery) / mic / profile change, then settles back.
    ///  - Media:   grows on hover to show cover, title, previous / play-pause / next and a timeline you can click.
    ///
    /// The window itself is a fixed transparent canvas (transparent pixels are click-through), so only the pill
    /// animates and only the pill takes the mouse. It never takes focus.
    /// </summary>
    public partial class DynamicIslandWindow : Window
    {
        private enum Mode { Hidden, Rest, Peek, Compact, Event, Media, Panel }

        private const double RestWidth = 140, RestHeight = 32, RestRadius = 16;
        private const double PeekWidth = 360, PeekHeight = 56, PeekRadius = 28;
        private const double CompactWidth = 240, CompactHeight = 36, CompactRadius = 18;
        private const double EventWidth = 340, EventRadius = 28;
        private const double MediaWidth = 380, MediaHeight = 168, MediaRadius = 30;

        private static readonly Brush Blue = Frozen("#FF4CC2FF");
        private static readonly Brush Red = Frozen("#FFFF99A4");
        private static readonly Brush Green = Frozen("#FF6CCB5F");
        private static readonly Brush Orange = Frozen("#FFFF9F43");

        private readonly AppSettings _settings;
        private readonly ILicenseService? _license;
        private readonly INowPlayingService? _nowPlaying;
        private IMicrophoneWatcher? _micWatcher;
        private IAudioDeviceService? _devices;
        private readonly DispatcherTimer _restTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
        private readonly IslandStateMachine _machine = new();
        private readonly DispatcherTimer _machineTimer = new();
        private readonly DeviceChangeDetector _detector = new();
        private DateTime _lastAppDeviceNoticeUtc = DateTime.MinValue;
        private double _eventHeight = 60;
        private Action? _eventAction;
        private bool _draggingVolume;

        /// <summary>The user pressed "Use now" on a connected device (id, playback or recording).</summary>
        public event Action<string, EDataFlow>? UseDeviceRequested;
        /// <summary>The user pressed the quick-switch button in the peek.</summary>
        public event Action? QuickSwitchRequested;
        private double _restRatio;
        private double _peekRatio;
        private readonly DispatcherTimer _eventTimer;
        private readonly DispatcherTimer _leaveTimer;
        private readonly DispatcherTimer _timelineTimer;
        private readonly UIElement[] _panels;

        private Mode _mode = Mode.Hidden;
        private UIElement? _activePanel;
        private bool _pointerInside;
        private double _targetRadius = CompactRadius;
        private byte[]? _artBytes;
        private BitmapSource? _artImage;

        public static readonly DependencyProperty PillRadiusProperty = DependencyProperty.Register(
            nameof(PillRadius), typeof(double), typeof(DynamicIslandWindow),
            new PropertyMetadata(CompactRadius, (d, e) =>
                ((DynamicIslandWindow)d).Pill.CornerRadius = new CornerRadius((double)e.NewValue)));

        public double PillRadius
        {
            get => (double)GetValue(PillRadiusProperty);
            set => SetValue(PillRadiusProperty, value);
        }

        public DynamicIslandWindow(AppSettings settings, ILicenseService? license = null, INowPlayingService? nowPlaying = null,
            IMicrophoneWatcher? micWatcher = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _license = license;
            _nowPlaying = nowPlaying;
            _micWatcher = micWatcher;
            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();
            _panels = [RestPanel, PeekPanel, PanelPanel, CompactPanel, EventPanel, MediaPanel];
            InitializePanel();
            InitializeExtras();

            _eventTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };   // kept for Refresh(); the machine owns notice timing now

            _machine.StateChanged += OnMachineState;
            _machine.NoticeAbsorbed += _ => { if (_mode == Mode.Peek) UpdatePeek(); };
            _machineTimer.Tick += (_, _) => { _machineTimer.Stop(); _machine.Tick(DateTime.UtcNow); ArmMachineTimer(); };

            _leaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _leaveTimer.Tick += (_, _) =>
            {
                _leaveTimer.Stop();
                if (!_pointerInside && _mode == Mode.Media) SettleToIdle();
            };

            // Moves the timeline while the media card is open.
            _timelineTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timelineTimer.Tick += (_, _) => UpdateTimeline();

            _restTimer.Tick += (_, _) =>
            {
                _restTimer.Stop();
                RunDeviceDetector(announce: true);
                if (_mode == Mode.Peek) { if (!_draggingVolume) UpdatePeek(); }
                else if (_mode == Mode.Panel) { if (_renameBox == null && !_menuOpen) { BuildPanel(); Morph(PanelWidth, PanelPixelHeight(), PanelRadius, PanelPanel); } }
                else if (_mode == Mode.Rest || _mode == Mode.Hidden) OnNowPlayingChanged();
            };

            // The track is measured after the pill has grown to its size, so the fill follows the real width.
            RestTrack.SizeChanged += (_, _) => RestFill.Width = _restRatio * RestTrack.ActualWidth;
            PeekTrack.SizeChanged += (_, _) => PeekFill.Width = _peekRatio * PeekTrack.ActualWidth;

            Pill.MouseEnter += (_, _) =>
            {
                _pointerInside = true;
                _leaveTimer.Stop();
                if (_mode == Mode.Compact && _nowPlaying?.Current != null) ExpandMedia();
                _machine.PointerEntered(DateTime.UtcNow, canPeek: !ShouldShowCompact && _mode != Mode.Media);
                ArmMachineTimer();
            };
            Pill.MouseLeave += (_, _) =>
            {
                _pointerInside = false;
                if (_mode == Mode.Media) _leaveTimer.Start();
                if (_draggingVolume) return;                       // the pointer may leave the bar while it is being dragged
                _machine.PointerLeft(DateTime.UtcNow);
                ArmMachineTimer();
            };

            if (_nowPlaying != null)
            {
                _nowPlaying.Changed += (_, _) => Dispatcher.BeginInvoke(OnNowPlayingChanged);
            }
            if (_micWatcher != null)
            {
                _micWatcher.MicActiveStateChanged += (_, _) => Dispatcher.BeginInvoke(OnNowPlayingChanged);
            }
        }

        /// <summary>The resting pill shows the default output and its volume; it follows the device service.</summary>
        public void AttachDeviceService(IAudioDeviceService devices)
        {
            if (ReferenceEquals(_devices, devices)) return;
            _devices = devices;
            RunDeviceDetector(announce: false);          // prime: what exists now is not news
            devices.DeviceVolumeChanged += (_, _) => QueueRestRefresh();
            devices.DefaultDeviceChanged += (_, _) => QueueRestRefresh();
            devices.DevicesChanged += (_, _) => QueueRestRefresh();
            QueueRestRefresh();
        }

        /// <summary>Windows raises several events for one change (one per role): update the pill once, 150 ms after the first.</summary>
        private void QueueRestRefresh() =>
            Dispatcher.BeginInvoke(() => { if (!_restTimer.IsEnabled) _restTimer.Start(); });

        private bool ShouldShowRest => IsActive && BaseAllowed && _settings.DynamicIsland.ShowRest && _devices != null;

        private void UpdateRest()
        {
            if (_devices == null) return;
            var output = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
            var input = _devices.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications)
                        ?? _devices.GetDefaultDevice(EDataFlow.eCapture, ERole.eMultimedia);

            bool muted = output?.IsMuted == true;
            SetRestIcon(muted ? SymbolRegular.SpeakerMute24
                : output == null ? SymbolRegular.Warning24
                : DeviceKinds.IsPersonalAudio(output) ? SymbolRegular.Headphones24
                : SymbolRegular.Speaker224);
            double percent = output == null ? 0 : Math.Clamp(output.MasterVolume, 0f, 1f) * 100.0;
            RestFill.Background = muted ? Frozen("#FF8A8A8A") : Blue;
            _restRatio = muted ? 0 : percent / 100.0;
            RestFill.Width = _restRatio * RestTrack.ActualWidth;
            RestMicDot.Visibility = input?.IsMuted == true ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>The microphone watcher is created after the island at start-up; hook it up once it exists.</summary>
        public void AttachMicrophoneWatcher(IMicrophoneWatcher watcher)
        {
            if (ReferenceEquals(_micWatcher, watcher)) return;
            _micWatcher = watcher;
            watcher.MicActiveStateChanged += (_, _) => Dispatcher.BeginInvoke(OnNowPlayingChanged);
            Dispatcher.BeginInvoke(OnNowPlayingChanged);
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
            var d = _settings.DynamicIsland;
            nint hwnd = new WindowInteropHelper(this).EnsureHandle();
            if (!IslandMonitor.PlaceTopCenter(hwnd, d.ScreenMode, Width, d.TopOffsetDip))
            {
                Left = (SystemParameters.PrimaryScreenWidth - Width) / 2.0;
                Top = d.TopOffsetDip;
            }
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

        public void ShowDeviceSwitch(string deviceName, bool isPlayback, int? batteryPercent = null)
        {
            _lastAppDeviceNoticeUtc = DateTime.UtcNow;
            ShowEvent(isPlayback ? SymbolRegular.Speaker224 : SymbolRegular.Mic24,
                Loc.Get(isPlayback ? "Osd_Playback" : "Osd_Capture"), deviceName, null, Blue, batteryPercent);
        }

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

        private void ShowEvent(SymbolRegular icon, string title, string value, double? levelPercent, Brush tone, int? batteryPercent = null,
            string? actionLabel = null, Action? action = null)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!IsActive || !_settings.Osd.Enabled) return;

                EventIcon.Symbol = icon;
                EventIcon.Foreground = icon == SymbolRegular.MicOff24 || tone == Red ? Red : (Brush)FindResource("IslandText");
                EventTitle.Text = title;
                EventValue.Text = value;
                EventFill.Background = tone;

                _eventAction = action;
                EventAction.Visibility = actionLabel != null ? Visibility.Visible : Visibility.Collapsed;
                if (actionLabel != null) EventAction.Content = actionLabel;

                if (batteryPercent.HasValue && actionLabel == null)
                {
                    var color = batteryPercent.Value < 20 ? Red : Green;
                    var c = ((SolidColorBrush)color).Color;
                    EventBattery.Visibility = Visibility.Visible;
                    EventBatteryText.Text = $"{batteryPercent.Value}%";
                    EventBatteryText.Foreground = color;
                    EventBattery.Background = new SolidColorBrush(c) { Opacity = 0.18 };
                }
                else
                {
                    EventBattery.Visibility = Visibility.Collapsed;
                }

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

                _eventHeight = height;
                _leaveTimer.Stop();
                var notice = new IslandNotice("event", title, value, ActionLabel: actionLabel,
                    Duration: TimeSpan.FromSeconds(Math.Clamp(_settings.DynamicIsland.NoticeSeconds, 1.5, 5.0)));
                if (actionLabel != null) notice = notice with { Duration = null };           // 5 s: there is a button to reach
                _machine.Notify(notice, DateTime.UtcNow);
                ArmMachineTimer();
            });
        }

        // ------------------------------------------------------------------ now playing / microphone

        private bool MicInUse =>
            IsActive && _settings.DynamicIsland.ShowMicInUse && _micWatcher is { IsMicActive: true };

        private bool ShouldShowCompact =>
            IsActive && BaseAllowed &&
            ((_settings.DynamicIsland.ShowNowPlaying && _nowPlaying?.Current is { IsPlaying: true }) || MicInUse);

        /// <summary>Re-evaluates what to show (setting toggled, licence changed). Call on the UI thread.</summary>
        public void Refresh()
        {
            if (IsActive && !_wasActive) _hiddenByUser = false;   // switching it off and on again undoes "hide for now"
            _wasActive = IsActive;
            if (!IsActive)
            {
                _eventTimer.Stop();
                _machine.Reset();
                _mode = Mode.Hidden;
                HideIsland();
                return;
            }
            OnNowPlayingChanged();
        }

        private string MicAppName()
        {
            string? raw = _micWatcher?.ActiveMicProcesses.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));
            string name = string.IsNullOrWhiteSpace(raw) ? "" : Path.GetFileNameWithoutExtension(raw.Trim());
            if (string.IsNullOrWhiteSpace(name)) return Loc.Get("Island_MicSomeApp");
            return char.ToUpperInvariant(name[0]) + name[1..];
        }

        private void UpdateCompact()
        {
            var np = _nowPlaying?.Current;
            bool music = _settings.DynamicIsland.ShowNowPlaying && np is { IsPlaying: true };
            bool mic = MicInUse;

            if (music)
            {
                CompactText.Text = string.IsNullOrWhiteSpace(np!.Artist) ? np.Title : $"{np.Title} · {np.Artist}";
                bool hasArt = _artImage != null;
                CompactArtFrame.Visibility = hasArt ? Visibility.Visible : Visibility.Collapsed;
                CompactIcon.Visibility = hasArt ? Visibility.Collapsed : Visibility.Visible;
                CompactIcon.Symbol = SymbolRegular.MusicNote124;
                CompactIcon.Foreground = Blue;
                CompactMicDot.Visibility = mic ? Visibility.Visible : Visibility.Collapsed;
            }
            else if (mic)
            {
                CompactText.Text = Loc.Format("Island_MicInUse", MicAppName());
                CompactArtFrame.Visibility = Visibility.Collapsed;
                CompactIcon.Visibility = Visibility.Visible;
                CompactIcon.Symbol = SymbolRegular.Mic24;
                CompactIcon.Foreground = Orange;
                CompactMicDot.Visibility = Visibility.Collapsed;
            }
        }

        private void SetArt(byte[]? art)
        {
            if (ReferenceEquals(art, _artBytes)) return;
            _artBytes = art;
            _artImage = art == null ? null : DecodeArt(art);
            MediaArt.Source = _artImage;
            CompactArt.Source = _artImage;
        }

        private static BitmapSource? DecodeArt(byte[] bytes)
        {
            try
            {
                var bmp = new BitmapImage();
                using var ms = new MemoryStream(bytes);
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 160; // enough for the 64 px card at high DPI
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null; // a cover that cannot be decoded just means no cover
            }
        }

        private static string FormatTime(TimeSpan t) =>
            t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

        private void UpdateTimeline()
        {
            var np = _nowPlaying?.Current;
            bool show = np != null && np.Duration > TimeSpan.Zero;
            TimelineRow.Visibility = show ? Visibility.Visible : Visibility.Hidden; // Hidden keeps the card's height stable
            if (!show) return;

            var pos = np!.PositionNow(DateTime.UtcNow);
            ElapsedText.Text = FormatTime(pos);
            DurationText.Text = FormatTime(np.Duration);
            double ratio = Math.Clamp(pos.TotalSeconds / np.Duration.TotalSeconds, 0, 1);
            SeekFill.Width = SeekHit.ActualWidth * ratio;
            SeekHit.Cursor = np.CanSeek ? Cursors.Hand : Cursors.Arrow;
        }

        private void OnNowPlayingChanged()
        {
            var np = _nowPlaying?.Current;
            SetArt(np?.Art);
            if (np != null)
            {
                MediaTitle.Text = np.Title;
                MediaArtist.Text = string.IsNullOrWhiteSpace(np.SourceApp) ? np.Artist
                    : string.IsNullOrWhiteSpace(np.Artist) ? np.SourceApp : $"{np.Artist} · {np.SourceApp}";
                PlayPauseIcon.Symbol = np.IsPlaying ? SymbolRegular.Pause24 : SymbolRegular.Play24;
                BtnPrevious.IsEnabled = np.CanPrevious;
                BtnNext.IsEnabled = np.CanNext;
                UpdateTimeline();
            }
            UpdateCompact();

            if (_mode is Mode.Event or Mode.Peek or Mode.Panel) return; // the machine settles these back to rest by itself
            if (_mode == Mode.Media && _pointerInside) return;     // keep the card stable under the pointer

            ShowBase();
        }

        /// <summary>The pill that stays on screen: the music/mic module, else the resting pill, else nothing.</summary>
        private void ShowBase()
        {
            if (ShouldShowCompact)
            {
                if (_mode != Mode.Compact)
                {
                    _mode = Mode.Compact;
                    Morph(CompactWidth, CompactHeight, CompactRadius, CompactPanel);
                }
            }
            else if (ShouldShowRest)
            {
                UpdateRest();
                if (_mode != Mode.Rest)
                {
                    _mode = Mode.Rest;
                    Morph(RestWidth, RestHeight, RestRadius, RestPanel);
                }
            }
            else if (_mode != Mode.Hidden)
            {
                _mode = Mode.Hidden;
                HideIsland();
            }
            UpdateMeterTimer();
        }

        /// <summary>Grows the pill into the media card (also what hovering does). Public for the snapshot tool.</summary>
        public void ExpandMedia()
        {
            _mode = Mode.Media;
            UpdateTimeline();
            Morph(MediaWidth, MediaHeight, MediaRadius, MediaPanel);
        }

        // ------------------------------------------------------------------ state machine glue

        private void ArmMachineTimer()
        {
            _machineTimer.Stop();
            var next = _machine.NextDeadline;
            if (next == null) return;
            _machineTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(10, (next.Value - DateTime.UtcNow).TotalMilliseconds));
            _machineTimer.Start();
        }

        private void OnMachineState(IslandState state)
        {
            switch (state)
            {
                case IslandState.Notice:
                    _mode = Mode.Event;
                    Morph(EventWidth, _eventHeight, EventRadius, EventPanel);
                    break;
                case IslandState.Panel:
                    OpenPanelUi();
                    break;
                case IslandState.Peek:
                    if (_mode == Mode.Panel) ClosePanelUi();
                    _mode = Mode.Peek;
                    UpdatePeek();
                    Morph(PeekWidth, PeekHeight, PeekRadius, PeekPanel);
                    break;
                default:
                    if (_mode == Mode.Panel) ClosePanelUi();
                    EventAction.Visibility = Visibility.Collapsed;
                    SettleToIdle();
                    break;
            }
        }

        // ------------------------------------------------------------------ device announcements

        /// <summary>Compares the devices with the last look and announces what changed. The first call only primes it.</summary>
        private void RunDeviceDetector(bool announce)
        {
            if (_devices == null) return;
            try
            {
                var active = _devices.GetActiveDevices(EDataFlow.eRender).Concat(_devices.GetActiveDevices(EDataFlow.eCapture)).ToList();
                string? renderDefault = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id;
                string? captureDefault = (_devices.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications)
                                          ?? _devices.GetDefaultDevice(EDataFlow.eCapture, ERole.eMultimedia))?.Id;
                var changes = _detector.Update(active, renderDefault, captureDefault);
                if (!announce || !IsActive) return;

                var d = _settings.DynamicIsland;
                foreach (var c in changes)
                {
                    bool playback = c.Flow == EDataFlow.eRender;
                    switch (c.Kind)
                    {
                        case DeviceChangeKind.Plugged when d.NoticePlugUnplug:
                            ShowPlugged(c.Name, c.DeviceId, c.Flow);
                            break;
                        case DeviceChangeKind.UnpluggedWasDefault when d.NoticePlugUnplug:
                            ShowEvent(SymbolRegular.PlugDisconnected24, Loc.Get("Island_Disconnected"),
                                c.ReplacementName != null ? Loc.Format("Island_DisconnectedMoved", c.Name, c.ReplacementName) : c.Name, null, Orange);
                            break;
                        case DeviceChangeKind.DefaultChanged when d.NoticeDeviceChange:
                            if (DateTime.UtcNow - _lastAppDeviceNoticeUtc < TimeSpan.FromMilliseconds(1500)) break;   // the app announced its own switch
                            ShowEvent(playback ? SymbolRegular.Speaker224 : SymbolRegular.Mic24,
                                Loc.Get(playback ? "Osd_Playback" : "Osd_Capture"), c.Name, null, Blue);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
            }
        }

        /// <summary>"Connected: X" with a "Use now" button. Public for the snapshot tool.</summary>
        public void ShowPlugged(string name, string deviceId, EDataFlow flow) =>
            ShowEvent(flow == EDataFlow.eRender ? SymbolRegular.PlugConnected24 : SymbolRegular.Mic24, Loc.Get("Island_Connected"), name, null, Green,
                actionLabel: Loc.Get("Island_UseNow"), action: () => UseDeviceRequested?.Invoke(deviceId, flow));

        /// <summary>Opens the quick controls as if the pointer had rested on the pill. Public for the snapshot tool.</summary>
        public void ExpandPeek()
        {
            var t = DateTime.UtcNow;
            _machine.PointerEntered(t);
            _machine.Tick(t + IslandStateMachine.HoverDelay);
        }

        // ------------------------------------------------------------------ peek (quick controls)

        private AudioDeviceInfo? PeekOutput => _devices?.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
        private AudioDeviceInfo? PeekInput => _devices == null ? null
            : _devices.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications) ?? _devices.GetDefaultDevice(EDataFlow.eCapture, ERole.eMultimedia);

        private static string Shorten(string name) => name.Length <= 22 ? name : name[..21] + "…";

        private void UpdatePeek()
        {
            if (_devices == null) return;
            var output = PeekOutput;
            var input = PeekInput;
            bool muted = output?.IsMuted == true;

            PeekName.Text = output == null ? Loc.Get("Island_NoDevice") : Shorten(DeviceChangeDetector.NameOf(output));
            PeekIcon.Symbol = output == null ? SymbolRegular.Warning24 : DeviceKinds.IsPersonalAudio(output) ? SymbolRegular.Headphones24 : SymbolRegular.Speaker224;
            PeekMuteIcon.Symbol = muted ? SymbolRegular.SpeakerMute24 : SymbolRegular.Speaker224;
            PeekMuteIcon.Foreground = muted ? Red : (Brush)FindResource("IslandText");
            PeekMicIcon.Symbol = input?.IsMuted == true ? SymbolRegular.MicOff24 : SymbolRegular.Mic24;
            PeekMicIcon.Foreground = input?.IsMuted == true ? Red : (Brush)FindResource("IslandText");
            BtnPeekMic.IsEnabled = input != null;
            BtnPeekMute.IsEnabled = output != null;
            BtnPeekSwitch.Visibility = _devices.GetActiveDevices(EDataFlow.eRender).Count > 1 ? Visibility.Visible : Visibility.Collapsed;

            if (!_draggingVolume) SetPeekLevel(muted ? 0 : (output?.MasterVolume ?? 0), showPercent: false);
        }

        private void SetPeekLevel(double ratio, bool showPercent)
        {
            ratio = Math.Clamp(ratio, 0, 1);
            _peekRatio = ratio;
            PeekFill.Width = ratio * PeekTrack.ActualWidth;
            PeekPercent.Text = showPercent ? $"{(int)Math.Round(ratio * 100)}%" : "";
        }

        private void ApplyPeekPointer(MouseEventArgs e)
        {
            var output = PeekOutput;
            if (_devices == null || output == null || PeekTrackHit.ActualWidth <= 0) return;
            double ratio = Math.Clamp(e.GetPosition(PeekTrackHit).X / PeekTrackHit.ActualWidth, 0, 1);
            if (output.IsMuted) _devices.SetMasterMute(output.Id, false);
            _devices.SetMasterVolume(output.Id, (float)ratio);
            SetPeekLevel(ratio, showPercent: true);
        }

        private void OnPeekTrackDown(object sender, MouseButtonEventArgs e)
        {
            _draggingVolume = true;
            PeekTrackHit.CaptureMouse();
            ApplyPeekPointer(e);
            e.Handled = true;
        }

        private void OnPeekTrackMove(object sender, MouseEventArgs e)
        {
            if (_draggingVolume && e.LeftButton == MouseButtonState.Pressed) ApplyPeekPointer(e);
        }

        private void OnPeekTrackUp(object sender, MouseButtonEventArgs e)
        {
            if (!_draggingVolume) return;
            _draggingVolume = false;
            PeekTrackHit.ReleaseMouseCapture();
            if (!Pill.IsMouseOver) { _machine.PointerLeft(DateTime.UtcNow); ArmMachineTimer(); }
            UpdatePeek();
            e.Handled = true;
        }

        private void OnPeekMuteClicked(object sender, RoutedEventArgs e)
        {
            var output = PeekOutput;
            if (_devices == null || output == null) return;
            _devices.SetMasterMute(output.Id, !output.IsMuted);
            UpdatePeek();
        }

        private void OnPeekMicClicked(object sender, RoutedEventArgs e)
        {
            var input = PeekInput;
            if (_devices == null || input == null) return;
            _devices.SetMasterMute(input.Id, !input.IsMuted);
            UpdatePeek();
        }

        private void OnPeekSwitchClicked(object sender, RoutedEventArgs e) => QuickSwitchRequested?.Invoke();

        private void OnEventActionClicked(object sender, RoutedEventArgs e)
        {
            var action = _eventAction;
            _eventAction = null;
            _machine.Reset();
            ArmMachineTimer();
            action?.Invoke();
        }

        private void SettleToIdle()
        {
            UpdateCompact();
            _mode = Mode.Hidden;        // force ShowBase to re-enter the resting shape after an event or the media card
            ShowBase();
        }

        private async void OnPlayPauseClicked(object sender, RoutedEventArgs e) { if (_nowPlaying != null) await _nowPlaying.TogglePlayPauseAsync(); }
        private async void OnNextClicked(object sender, RoutedEventArgs e) { if (_nowPlaying != null) await _nowPlaying.NextAsync(); }
        private async void OnPreviousClicked(object sender, RoutedEventArgs e) { if (_nowPlaying != null) await _nowPlaying.PreviousAsync(); }

        private async void OnSeekClicked(object sender, MouseButtonEventArgs e)
        {
            var np = _nowPlaying?.Current;
            if (_nowPlaying == null || np is not { CanSeek: true }) return;
            double width = SeekHit.ActualWidth;
            if (width <= 0) return;

            double ratio = Math.Clamp(e.GetPosition(SeekHit).X / width, 0, 1);
            var target = TimeSpan.FromTicks((long)(np.Duration.Ticks * ratio));
            SeekFill.Width = width * ratio;                 // respond at once; the player confirms a moment later
            ElapsedText.Text = FormatTime(target);
            await _nowPlaying.SeekAsync(target);
        }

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
            _timelineTimer.IsEnabled = _mode == Mode.Media;
            if (!SystemParameters.ClientAreaAnimation) SkipAnimations();   // Windows has animations off: change shape at once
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
            UpdateLayout();
            UpdateTimeline();
        }

        private void HideIsland()
        {
            _timelineTimer.Stop();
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
