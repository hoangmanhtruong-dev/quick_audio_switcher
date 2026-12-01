using QuickAudioSwitcher.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Network;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Services;
using QuickAudioSwitcher.ViewModels;
using QuickAudioSwitcher.Views;

namespace QuickAudioSwitcher
{
    public partial class App : Application
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);
        private const int ATTACH_PARENT_PROCESS = -1;
        private const string EventWakeupName = "QuickAudioSwitcher_ShowFlyout_Event";

        private static Mutex? _singleInstanceMutex;
        private static bool _ownsMutex;
        private static EventWaitHandle? _wakeupEvent;
        private static CancellationTokenSource? _cts;
        private static Thread? _wakeupThread;

        private NamedPipeIpcServer? _ipcServer;
        private IpcCommandHandler? _ipcCommandHandler;
        private UriSchemeRegistrar? _uriSchemeRegistrar;
        private LocalApiServer? _localApiServer;
        private string? _localApiLastError;
        private readonly object _localApiLock = new();
        public static event Action? LocalApiStateChanged;

        private SettingsManager _settingsManager = null!;
        public static AppSettings Settings { get; private set; } = new();

        private AudioDeviceService _deviceService = null!;
        private AudioSessionService _sessionService = null!;
        private AudioRoutingService _routingService = null!;
        private ProfileManager _profileManager = null!;
        private AutoSwitchRuleEngine? _ruleEngine;
        private ForegroundWatcher? _foregroundWatcher;
        private MicrophoneWatcher? _microphoneWatcher;
        private AudioChimeService? _chimeService;
        private KeyboardHookService? _keyboardHookService;
        private PushToTalkService? _pttService;
        private SessionLockWatcher? _sessionLockWatcher;
        private MicStatusPillViewModel? _micPillViewModel;
        private MicStatusPillWindow? _micPillWindow;
        private SettingsWindow? _settingsWindow;
        private SmartDuckingEngine? _smartDuckingEngine;
        private DuckingLifecycle? _duckingLifecycle;
        private MemoryTrimmer? _memoryTrimmer;
        private InputHookService _inputHook = null!;
        private ILicenseService _licenseService = null!;
        private StoreReviewService? _reviewService;
        private BluetoothBatteryService? _batteryService;
        private SpatialAudioService? _spatialAudioService;
        private System.Windows.Threading.DispatcherTimer? _nightModeTimer;
        private readonly DeviceSwapHistory _swapHistory = new();
        private DeviceConnectAutoSwitcher? _connectAutoSwitcher;
        private MediaPauseOnDisconnect? _mediaPause;
        private MicLevelLock? _micLock;
        private VolumeMemory? _volumeMemory;
        private DefaultDevicePin? _devicePin;
        private SafeTransition? _safeTransition;
        private SleepTimerService? _sleepTimer;
        private DefaultDevicePin? _micPin;
        private DeviceVolumeLimiter? _volumeLimiter;
        private bool _volumeNoticeOpen;
        private INowPlayingService? _nowPlaying;
        private DynamicIslandWindow? _island;
        private ProSurfacesManager? _proSurfaces;
        private PaywallWindow? _paywallWindow;
        private OnboardingWindow? _onboardingWindow;
        private FocusModeController? _focusMode;
        private CallAutopilotService? _callAutopilot;
        private SoloFocusService? _soloFocus;
        private BluetoothBatteryGuard? _btBatteryGuard;
        private readonly ForegroundWindowResolver _foregroundResolver = new();
        private bool _crashNoticeShown;
        private ChatMixEngine? _chatMixEngine;
        public IChatMixEngine? ChatMixEngine => _chatMixEngine;

        private OsdOverlayWindow _osdOverlay = null!;
        private OsdNotificationService _osdService = null!;
        private FlyoutWindow _flyout = null!;
        private TrayManager _trayManager = null!;

        protected override void OnStartup(StartupEventArgs e)
        {
            string mutexName = IpcConstants.GetUserScopedMutexName();
            bool isOnlyInstance;

            try
            {
                _singleInstanceMutex = new Mutex(true, mutexName, out isOnlyInstance);
            }
            catch (AbandonedMutexException)
            {
                // Previous instance crashed or was killed; safely acquire ownership
                isOnlyInstance = true;
            }

            _ownsMutex = isOnlyInstance;

            if (!isOnlyInstance)
            {
                // Secondary instance fast-path exit (<150 ms turnaround, zero WPF UI loaded)
                ExecuteSecondaryInstanceFastPath(e);
                Shutdown(Environment.ExitCode);
                return;
            }

            AttachConsole(ATTACH_PARENT_PROCESS);
            // Core strings (hotkey errors, "System sounds") resolve through the app localizer.
            QuickAudioSwitcher.Core.CoreText.Resolver = key => Loc.Get(key);
            Loc.Instance.SetLanguage(Loc.System); // refined below once settings are loaded
            Console.WriteLine("\n========================================================");
            Console.WriteLine(Loc.Get("App_ConsoleRunning"));
            Console.WriteLine("========================================================");
            Console.WriteLine(Loc.Get("App_ConsoleFlyout"));
            Console.WriteLine(Loc.Get("App_ConsoleScroll"));
            Console.WriteLine(Loc.Get("App_ConsoleMic"));
            Console.WriteLine(Loc.Get("App_ConsolePlayback"));
            Console.WriteLine(Loc.Get("App_ConsoleCapture"));
            Console.WriteLine(Loc.Get("App_ConsoleTray"));
            Console.WriteLine("========================================================\n");

            base.OnStartup(e);
            DiagnosticLogger.Instance.LogInfo("Quick Audio Switcher started.");

            // 0. Anti-Crash Guard: Bắt toàn bộ Unhandled Exception và ghi log an toàn
            DispatcherUnhandledException += (s, args) =>
            {
                DiagnosticLogger.Instance.LogError("DispatcherUnhandledException caught by CrashGuard", args.Exception);
                args.Handled = true; // keep the tray app alive
                // Tell the user once per session instead of failing silently.
                if (!_crashNoticeShown && _osdService != null)
                {
                    _crashNoticeShown = true;
                    try { _osdService.ShowInfo(Loc.Get("Osd_UnexpectedError"), Wpf.Ui.Controls.SymbolRegular.ErrorCircle24); }
                    catch (Exception notifyEx) { DiagnosticLogger.Instance.LogSwallowed(notifyEx); }
                }
            };

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                {
                    DiagnosticLogger.Instance.LogError("AppDomain.UnhandledException caught by CrashGuard", ex);
                }
            };

            TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                DiagnosticLogger.Instance.LogError("TaskScheduler.UnobservedTaskException caught by CrashGuard", args.Exception);
                args.SetObserved(); // Đánh dấu đã quan sát để không làm sập tiến trình
            };

            try
            {
                // 1. Khởi tạo cấu hình & Dịch vụ Bản quyền (IAP)
                _settingsManager = new SettingsManager(Environment.GetEnvironmentVariable("QAS_TEST_CONFIG_DIRECTORY"));
                Settings = _settingsManager.CurrentSettings;
                if (SettingsMigrator.Migrate(Settings))
                {
                    _settingsManager.SaveSettings(Settings);
                }
                Loc.Instance.SetLanguage(Settings.General.Language);
                QuickAudioSwitcher.Services.ThemeManager.ApplyTheme(Settings.General.Theme);

                // Ensure initial default audio profiles for end users
                if (Settings.Profiles == null || Settings.Profiles.Count == 0)
                {
                    Settings.Profiles =
                    [
                        new AudioProfile { Id = "profile_gaming", Name = Loc.Get("Profile_DefaultGaming"), Icon = "Headset", IsDefault = true },
                        new AudioProfile { Id = "profile_media", Name = Loc.Get("Profile_DefaultMedia"), Icon = "Speaker", IsDefault = false }
                    ];
                    _settingsManager.SaveSettings(Settings);
                }

                if (StoreLicenseService.IsRunningPackaged())
                {
                    _licenseService = new StoreLicenseService(settingsManager: _settingsManager);
                }
                else
                {
                    // Unpackaged (developer) runs have no Store license. QAS_DEV_LICENSE=pro unlocks Pro for local
                    // testing; it cannot affect Store builds because those always take the packaged branch above.
                    bool devPro = string.Equals(Environment.GetEnvironmentVariable("QAS_DEV_LICENSE"), "pro", StringComparison.OrdinalIgnoreCase);
                    _licenseService = new MockLicenseService(devPro ? LicenseStatus.ProLifetime : LicenseStatus.Free);
                    DiagnosticLogger.Instance.LogInfo($"[License] Unpackaged run, mock license: {(devPro ? "Pro (QAS_DEV_LICENSE)" : "Free")}");
                }
                _ = _licenseService.InitializeAsync();
                _reviewService = new StoreReviewService(_settingsManager);
                _batteryService = new BluetoothBatteryService();
                _batteryService.StartMonitoring(TimeSpan.FromSeconds(30));
                _spatialAudioService = new SpatialAudioService();

                // 2. Khởi tạo dịch vụ Core Audio & Routing
                _deviceService = new AudioDeviceService(_settingsManager, batteryService: _batteryService);
                _sessionService = new AudioSessionService(_deviceService, _settingsManager);
                _routingService = new AudioRoutingService(
                    sessionService: _sessionService,
                    deviceService: _deviceService,
                    settingsManager: _settingsManager,
                    licenseService: _licenseService);
                _profileManager = new ProfileManager(
                    _settingsManager,
                    _deviceService,
                    _sessionService,
                    _routingService,
                    licenseService: _licenseService);

                // 3. Khởi tạo giao diện OSD và Flyout
                _osdOverlay = new OsdOverlayWindow(Settings);
                _nowPlaying = new NowPlayingService();
                _island = new DynamicIslandWindow(Settings, _licenseService, _nowPlaying);
                _osdService = new OsdNotificationService(
                    _osdOverlay,
                    _island,
                    isSuppressed: () => (_island?.IsAudioDndActive == true) ||
                                        (Settings.Osd.SuppressInFullscreenExclusive && FullscreenDetector.IsExclusiveFullscreen()),
                    tryShowSideEdgeVolume: () =>
                    {
                        if (_proSurfaces?.IsSideEdgeNotchActive == true)
                        {
                            _proSurfaces.PopSideEdgeVolume();
                            return true;
                        }
                        return false;
                    });
                _island.AttachDeviceService(_deviceService);
                _island.AttachProAudioServices(_routingService, _spatialAudioService, _profileManager);
                _island.AccentColorChanged += color => Dispatcher.BeginInvoke(() => _proSurfaces?.ApplyAccentColor(color));
                _island.UseDeviceRequested += (id, flow) => Dispatcher.BeginInvoke(() =>
                {
                    SwitchDeviceManually(id, flow);
                });
                _island.QuickSwitchRequested += () => Dispatcher.BeginInvoke(QuickSwitchOutput);
                _island.OpenSettingsRequested += () => Dispatcher.BeginInvoke(() => ShowSettings(SettingsTab.General));
                _island.ToggleFlyoutRequested += () => Dispatcher.BeginInvoke(() => _flyout?.ToggleVisibility());
                _island.OpenPaywallRequested += () => Dispatcher.BeginInvoke(ShowPaywall);
                _island.PreviewProSurfacesRequested += () => Dispatcher.BeginInvoke(() => _proSurfaces?.StartLivePreview(TimeSpan.FromSeconds(10)));
                _island.SettingsEdited += () => _ = _settingsManager.SaveSettingsAsync(_settingsManager.CurrentSettings);
                Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
                Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
                _ = _nowPlaying.StartAsync();
                // The island follows the settings toggle and the licence (trial ending turns it back into the classic OSD).
                _settingsManager.SettingsChanged += (_, _) => Dispatcher.BeginInvoke(() => { _island?.Refresh(); _proSurfaces?.Refresh(); _micPillWindow?.RefreshLayoutFromSettings(); SyncLocalApiServer(); });
                _licenseService.LicenseChanged += (_, _) => Dispatcher.BeginInvoke(() => { _island?.Refresh(); _proSurfaces?.Refresh(); _micPillWindow?.RefreshLayoutFromSettings(); SyncLocalApiServer(); });

                // Pro: pause the music when the output in use disappears (headphones unplugged / Bluetooth off)
                _mediaPause = new MediaPauseOnDisconnect(_deviceService, _settingsManager,
                    pauseMedia: () => _ = _nowPlaying.PauseAllAsync(), _licenseService,
                    dispatch: action => Dispatcher.BeginInvoke(action));
                _mediaPause.Paused += (_, _) => Dispatcher.BeginInvoke(() =>
                    _osdService.ShowInfo(Loc.Get("Osd_MediaPaused"), Wpf.Ui.Controls.SymbolRegular.Pause24));
                _mediaPause.Start();

                // Pro: keep the default microphone at the chosen input level
                _micLock = new MicLevelLock(_deviceService, _settingsManager, _licenseService);
                _micLock.Start();

                // Pro volume safety: bring a device that reconnects louder than before back down, and per-device maximum volume
                _volumeMemory = new VolumeMemory(_deviceService, _settingsManager, _licenseService);
                _volumeMemory.Restored += (_, ev) => Dispatcher.BeginInvoke(() =>
                    _osdService.ShowInfo(Loc.Format("Osd_VolumeRestored", DeviceNameFor(ev.DeviceId), (int)Math.Round(ev.To * 100)),
                        Wpf.Ui.Controls.SymbolRegular.Speaker224));
                _volumeMemory.Start();
                _volumeLimiter = new DeviceVolumeLimiter(_deviceService, _settingsManager, _licenseService);
                var lastLimitNotice = DateTime.MinValue;
                _volumeLimiter.Limited += (_, ev) => Dispatcher.BeginInvoke(() =>
                {
                    if ((DateTime.UtcNow - lastLimitNotice).TotalMilliseconds < 1500) return; // holding a volume key must not flood the OSD
                    lastLimitNotice = DateTime.UtcNow;
                    _osdService.ShowVolume(Loc.Format("Osd_VolumeLimit", DeviceNameFor(ev.DeviceId)), (int)Math.Round(ev.To * 100), false);
                });
                _volumeLimiter.Start();

                // Pro: speakers -> headphones fades the volume in instead of playing at the speaker level
                _safeTransition = new SafeTransition(_deviceService, _settingsManager, _licenseService);
                _safeTransition.Start();

                // Pro: sleep timer fades the output out, pauses the media and puts the volume back
                _sleepTimer = new SleepTimerService(_deviceService, () => _nowPlaying?.PauseAllAsync() ?? System.Threading.Tasks.Task.CompletedTask, _licenseService);
                _sleepTimer.StateChanged += (_, st) => Dispatcher.BeginInvoke(() =>
                {
                    if (st == SleepTimerState.Fading)
                        _osdService.ShowInfo(Loc.Get("Sleep_Fading"), Wpf.Ui.Controls.SymbolRegular.WeatherMoon24);
                });
                _sleepTimer.Finished += (_, _) => Dispatcher.BeginInvoke(() =>
                    _osdService.ShowInfo(Loc.Get("Sleep_Done"), Wpf.Ui.Controls.SymbolRegular.WeatherMoon24));

                // Pro: a pinned output device is put back when Windows or a driver switches away from it on its own
                _devicePin = new DefaultDevicePin(_deviceService, _settingsManager, _licenseService);
                _devicePin.Reverted += (_, ev) => Dispatcher.BeginInvoke(() =>
                    _osdService.ShowInfo(Loc.Format("Osd_PinRestored", DeviceNameFor(ev.PinnedId)), Wpf.Ui.Controls.SymbolRegular.Pin24));
                _devicePin.Start();

                // ...and the same for the microphone (VR headsets, game controllers and Bluetooth headsets like to grab it)
                _micPin = new DefaultDevicePin(_deviceService, _settingsManager, _licenseService, flow: EDataFlow.eCapture);
                _micPin.Reverted += (_, ev) => Dispatcher.BeginInvoke(() =>
                    _osdService.ShowInfo(Loc.Format("Osd_PinRestored", DeviceNameFor(ev.PinnedId)), Wpf.Ui.Controls.SymbolRegular.Pin24));
                _micPin.Start();
                _licenseService.LicenseChanged += (_, _) => Dispatcher.BeginInvoke(ShowVolumeMemoryNoticeIfNeeded);

                // Pro: follow newly connected headphones/speakers and return when they disconnect
                _connectAutoSwitcher = new DeviceConnectAutoSwitcher(_deviceService, _settingsManager, _licenseService,
                    dispatch: action => Dispatcher.BeginInvoke(action));
                _connectAutoSwitcher.Switched += (s, ev) =>
                {
                    string verb = Loc.Get(ev.Connected ? "Osd_AutoConnected" : "Osd_AutoReturned");
                    Dispatcher.BeginInvoke(() => _osdService.ShowDeviceSwitch($"{verb}: {ev.Device.DisplayName}", true,
                        ev.Connected ? ev.Device.BatteryLevelPercent : null));
                };
                _connectAutoSwitcher.Start();

                // Pro: Chat-Mix engine for balancing game/media audio vs voice chat
                _chatMixEngine = new ChatMixEngine(_sessionService, Settings);
                _chatMixEngine.BalanceChanged += (s, state) =>
                {
                    int gamePercent = (int)Math.Round(state.GameVolumeScale * 100f);
                    int chatPercent = (int)Math.Round(state.ChatVolumeScale * 100f);
                    Dispatcher.BeginInvoke(() => _osdService.ShowChatMix(state.Balance, gamePercent, chatPercent));
                };

                _flyout = new FlyoutWindow(_deviceService, _sessionService, _routingService, _licenseService, Settings, _spatialAudioService, _chatMixEngine);

                // The app lives hidden in the tray: when none of its windows has been in use for a minute, hand back unused memory.
                _memoryTrimmer = new MemoryTrimmer(isBusy: IsUserUsingAWindow);
                _flyout.IsVisibleChanged += (_, ev) => { if (ev.NewValue is false) _memoryTrimmer?.TrimSoon(); };
                _memoryTrimmer.TrimSoon();

                // 4. Khởi tạo Khay hệ thống
                _flyout.ViewModel.ManualDeviceSwitch = SwitchDeviceManually;
                _trayManager = new TrayManager(_flyout, _deviceService, _osdService, Settings, _profileManager)
                {
                    ManualDeviceSwitch = SwitchDeviceManually
                };
                _trayManager.IsSleepTimerActive = () => _sleepTimer?.IsActive == true;
                _trayManager.SleepTimerRequested += (_, req) => Dispatcher.BeginInvoke(() => HandleSleepRequest(req.Minutes, req.EndOfTrack));
                _trayManager.OverlaysSettingsChanged += (_, _) => Dispatcher.BeginInvoke(() =>
                {
                    _settingsManager.SaveSettings(Settings);
                    _island?.Refresh();
                    _proSurfaces?.Refresh();
                });
                _trayManager.UnlockStreamerHudRequested += (_, _) => Dispatcher.BeginInvoke(() =>
                {
                    _proSurfaces?.UnlockStreamerHudClickThrough();
                    _settingsManager.SaveSettings(Settings);
                });
                _trayManager.ReplayOnboardingRequested += (_, _) => ShowOnboarding();

                // Lắng nghe sự kiện chuyển Profile để hiển thị OSD
                _profileManager.ActiveProfileChanged += (s, activeProfile) =>
                {
                    if (activeProfile != null)
                    {
                        Dispatcher.BeginInvoke(() => _osdService.ShowProfileSwitch(activeProfile));
                        _reviewService?.RecordAction();
                    }
                };

                // 5. Khởi tạo Auto-Switch Rule Engine & Watchers
                _foregroundWatcher = new ForegroundWatcher();
                _microphoneWatcher = new MicrophoneWatcher(_deviceService);
                _microphoneWatcher.Start();
                _island?.AttachMicrophoneWatcher(_microphoneWatcher);

                // v3.4.0.1 Pro Audio Automation: Call Autopilot, Solo Focus, Bluetooth Battery Guard
                _callAutopilot = new CallAutopilotService(
                    micWatcher: _microphoneWatcher,
                    settingsManager: _settingsManager,
                    isMediaPlaying: () => _nowPlaying?.Current?.IsPlaying == true,
                    pauseMediaAsync: () => _nowPlaying?.PauseAllAsync() ?? System.Threading.Tasks.Task.CompletedTask,
                    resumeMediaAsync: () => _nowPlaying != null && _nowPlaying.Current?.IsPlaying != true
                        ? _nowPlaying.TogglePlayPauseAsync()
                        : System.Threading.Tasks.Task.CompletedTask,
                    licenseService: _licenseService);
                _callAutopilot.PausedForCall += (_, _) => Dispatcher.BeginInvoke(() =>
                    _osdService.ShowInfo(Loc.Get("Island_CallAutopilotPaused"), Wpf.Ui.Controls.SymbolRegular.Pause24));

                _soloFocus = new SoloFocusService(_sessionService, _licenseService);

                _btBatteryGuard = new BluetoothBatteryGuard(_deviceService, _settingsManager, _licenseService);
                _btBatteryGuard.LowBatteryDetected += (_, ev) => Dispatcher.BeginInvoke(() =>
                    _island?.ShowLowBatteryAlert(ev.Device, ev.FallbackSpeaker));

                _island?.AttachV3401ProServices(_soloFocus, _callAutopilot, GetForegroundProcessName);

                _ruleEngine = new AutoSwitchRuleEngine(
                    profileManager: _profileManager,
                    settingsManager: _settingsManager,
                    duckingCoordinator: new AudioDuckingCoordinator(_sessionService),
                    cooldownFilter: new CooldownFilter(),
                    foregroundWatcher: _foregroundWatcher,
                    microphoneWatcher: _microphoneWatcher,
                    audioSessionService: _sessionService,
                    initialRules: Settings.AutoSwitchRules,
                    licenseService: _licenseService,
                    audioDeviceService: _deviceService,
                    routingService: _routingService);

                _ruleEngine.Start();

                // 5.1 Khởi tạo Audio Chimes, PTT & Session Lock Watcher (Milestone 2)
                _chimeService = new AudioChimeService(_settingsManager);
                _keyboardHookService = new KeyboardHookService();
                _pttService = new PushToTalkService(_deviceService, _keyboardHookService, Settings.Hotkeys.PushToTalk, _chimeService);
                if (Settings.Hotkeys.PushToTalk.Enabled)
                {
                    _pttService.Start();
                }

                _sessionLockWatcher = new SessionLockWatcher(_deviceService, _settingsManager, _pttService);
                _sessionLockWatcher.Start();

                // 5.2 Khởi tạo Mic Status Pill Widget (Milestone 2)
                _micPillViewModel = new MicStatusPillViewModel(_deviceService, _microphoneWatcher, _settingsManager, pttService: _pttService);
                _micPillWindow = new MicStatusPillWindow(_micPillViewModel);
                _micPillWindow.OpenSettingsRequested += (s, ev) => ShowSettings(SettingsTab.General);
                if (Settings.Osd.ShowMicStatusPill)
                {
                    _micPillWindow.Show();
                }

                _flyout.OpenSettingsRequested += (s, ev) => ShowSettings(SettingsTab.General);
                _trayManager.OpenSettingsRequested += (s, ev) => ShowSettings(SettingsTab.General);

                // 5.3 Khởi tạo Smart Real-Time Audio Ducking Engine (Milestone 3)
                _smartDuckingEngine = new SmartDuckingEngine(_sessionService, _settingsManager, licenseService: _licenseService);
                // Runs only while Smart Ducking is switched on (and Pro): a running engine polls 40x/s and keeps the
                // peak meters going, which must not cost CPU for users who never enabled it.
                _duckingLifecycle = new DuckingLifecycle(_smartDuckingEngine, _settingsManager, _licenseService);
                _duckingLifecycle.Start();

                // 6. Khởi tạo Input Hook & Phím tắt
                _inputHook = new InputHookService(
                    hotkeyService: new GlobalHotkeyService(Settings.Hotkeys),
                    mouseHookService: new MouseHookService(Settings.Hotkeys.FocusedAppVolumeScroll),
                    windowResolver: new ForegroundWindowResolver(),
                    sessionService: _sessionService);

                // The mouse hook follows the Alt+scroll setting at runtime (settings import/reset swap the settings object).
                _settingsManager.SettingsChanged += (_, changed) =>
                    _inputHook?.MouseHook.ApplySettings(changed.Hotkeys.FocusedAppVolumeScroll);

                // Đăng ký các sự kiện phím tắt (Non-blocking BeginInvoke chống AppHangB1)
                _inputHook.FlyoutShortcutTriggered += (s, ev) =>
                {
                    Dispatcher.BeginInvoke(() => _flyout.ToggleVisibility());
                };

                _inputHook.CyclePlaybackShortcutTriggered += (s, ev) =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        CyclePlaybackDevice();
                        _reviewService?.RecordAction();
                    });
                };

                // Pro focus mode: mute everything except the foreground app (press again to restore)
                _focusMode = new FocusModeController(_sessionService, new ForegroundWindowResolver(), _licenseService);
                _inputHook.FocusModeShortcutTriggered += (s, ev) => Dispatcher.BeginInvoke(ToggleFocusMode);

                // "Alt+Tab for audio": flip back to the previously used playback device.
                _swapHistory.Record(_deviceService.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id);
                _deviceService.DefaultDeviceChanged += (s, ev) =>
                {
                    if (ev.Role != ERole.eMultimedia) return;
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (_deviceService.GetActiveDevices(EDataFlow.eRender).Any(d => string.Equals(d.Id, ev.DeviceId, StringComparison.OrdinalIgnoreCase)))
                        {
                            _swapHistory.Record(ev.DeviceId);
                        }
                    });
                };
                _inputHook.SwapPlaybackShortcutTriggered += (s, ev) => Dispatcher.BeginInvoke(SwapToPreviousOutput);

                _inputHook.CycleCaptureShortcutTriggered += (s, ev) =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        var captures = _deviceService.GetActiveDevices(EDataFlow.eCapture);
                        if (captures.Count > 1)
                        {
                            var current = _deviceService.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications)
                                       ?? _deviceService.GetDefaultDevice(EDataFlow.eCapture, ERole.eConsole);
                            int nextIndex = 0;
                            if (current != null)
                            {
                                int idx = captures.ToList().FindIndex(d => d.Id == current.Id);
                                nextIndex = (idx + 1) % captures.Count;
                            }
                            var next = captures[nextIndex];
                            SwitchDeviceManually(next.Id, EDataFlow.eCapture);
                        }
                        else if (captures.Count == 1)
                        {
                            _osdService.ShowDeviceSwitch(captures[0].DisplayName, false);
                        }
                        _reviewService?.RecordAction();
                    });
                };

                _inputHook.MicMuteShortcutTriggered += (s, ev) => Dispatcher.BeginInvoke(ToggleMicMute);

                // Pro command palette: type to switch device / profile / run an action
                _inputHook.CommandPaletteShortcutTriggered += (s, ev) => Dispatcher.BeginInvoke(ShowCommandPalette);
                _inputHook.HotkeyService.RadialWheelShortcutTriggered += (s, ev) => Dispatcher.BeginInvoke(ShowRadialWheel);
                _inputHook.HotkeyService.GameChatPriorityShortcutTriggered += (s, ev) =>
                {
                    if (_licenseService.IsPro) _ruleEngine.ToggleGameChatPriority();
                };
                _inputHook.HotkeyService.IslandSwitchShortcutTriggered += (s, ev) => Dispatcher.BeginInvoke(QuickSwitchOutput);

                _inputHook.ActiveWindowScrollTriggered += (s, ev) =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        // Điều chỉnh âm lượng riêng của ứng dụng đang active
                        float deltaPercent = (float)(ev.DeltaWheels * Settings.General.VolumeStepPercent) / 100.0f;
                        _sessionService.AdjustSessionVolumeByProcessId(ev.ProcessId, deltaPercent);

                        var session = _sessionService.GetSessionByProcessId(ev.ProcessId);
                        if (session != null)
                        {
                            int pct = AudioMath.AmplitudeToPercent(session.Volume);
                            if (Settings.General.NightMode.IsNightTime() && pct > Settings.General.NightMode.NightMaxVolumePercent)
                            {
                                float deltaToCap = (float)(Settings.General.NightMode.NightMaxVolumePercent - pct) / 100.0f;
                                _sessionService.AdjustSessionVolumeByProcessId(ev.ProcessId, deltaToCap);
                                pct = Settings.General.NightMode.NightMaxVolumePercent;
                                _osdService.ShowVolume(Loc.Format("Osd_SafeHearing", session.DisplayName), pct, session.IsMuted);
                            }
                            else
                            {
                                _osdService.ShowVolume(session.DisplayName, pct, session.IsMuted);
                            }
                        }
                        _reviewService?.RecordAction();
                    });
                };

                // Kích hoạt hooks
                _inputHook.Initialize();

                // Lắng nghe tín hiệu đánh thức từ instance thứ 2 (nếu người dùng bấm mở lại app)
                _cts = new CancellationTokenSource();
                _wakeupEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventWakeupName);
                _wakeupThread = new Thread(() =>
                {
                    try
                    {
                        while (!_cts.Token.IsCancellationRequested)
                        {
                            if (_wakeupEvent.WaitOne(500))
                            {
                                Dispatcher.BeginInvoke(() => _flyout.ShowFlyout());
                            }
                        }
                    }
                    catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
                })
                {
                    IsBackground = true,
                    Name = "QAS-WakeupListener"
                };
                _wakeupThread.Start();

                // 7. Khởi tạo IPC Command Handler & Server (Tất cả callback chuyển sang BeginInvoke)
                _ipcCommandHandler = new IpcCommandHandler(
                    deviceService: _deviceService,
                    profileManager: _profileManager,
                    sessionService: _sessionService,
                    onOsdDeviceSwitch: (name, isRender) => Dispatcher.BeginInvoke(() => _osdService.ShowDeviceSwitch(name, isRender)),
                    onOsdVolume: (name, pct, isMuted) => Dispatcher.BeginInvoke(() => _osdService.ShowVolume(name, pct, isMuted)),
                    onOsdMicMute: (isMuted) => Dispatcher.BeginInvoke(() =>
                    {
                        if (isMuted) _chimeService?.PlayMicMutedChime();
                        else _chimeService?.PlayMicUnmutedChime();
                        _osdService.ShowMicMute(isMuted);
                    }),
                    onShowFlyout: () => Dispatcher.BeginInvoke(() => _flyout.ShowFlyout()),
                    onShowSettings: () => Dispatcher.BeginInvoke(() => ShowSettings(SettingsTab.General))
                );

                _ipcServer = new NamedPipeIpcServer(IpcConstants.GetUserScopedPipeName());
                _ipcServer.Start(req => _ipcCommandHandler.HandleAsync(req));

                // 7.1 Start Local Control REST & WebSocket Server if enabled and Pro
                SyncLocalApiServer();

                // 8. Đăng ký URI scheme qas:// trong HKCU (Zero UAC)
                _uriSchemeRegistrar = new UriSchemeRegistrar();
                _uriSchemeRegistrar.EnsureRegistered();

                // 9. Nếu Primary instance được khởi chạy cùng tham số CLI, thực thi tham số đó
                if (e.Args.Length > 0)
                {
                    _ = System.Threading.Tasks.Task.Run(async () =>
                    {
                        var parser = new CommandLineParser();
                        var command = parser.Parse(e.Args);
                        if (command is not InvalidCommand and not HelpCommand and not VersionCommand)
                        {
                            var request = command.ToIpcRequest();
                            await _ipcCommandHandler.HandleAsync(request);
                        }
                    });
                }

                // 10. Khởi động Timer theo dõi và thực thi Night Mode an toàn
                // Runs on the UI thread like every other audio call (COM device objects are not thread-agile here).
                _nightModeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                _nightModeTimer.Tick += (_, _) =>
                {
                    try
                    {
                        if (Settings?.General?.NightMode != null && Settings.General.NightMode.IsNightTime())
                        {
                            var dev = _deviceService?.GetDefaultDevice(EDataFlow.eRender);
                            if (dev != null)
                            {
                                int cur = AudioMath.AmplitudeToPercent(dev.MasterVolume);
                                if (cur > Settings.General.NightMode.NightMaxVolumePercent)
                                {
                                    _deviceService?.SetMasterVolume(dev.Id, AudioMath.PercentToAmplitude(Settings.General.NightMode.NightMaxVolumePercent));
                                    _trayManager?.UpdateDynamicTrayIcon();
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLogger.Instance.LogError("[NightMode] Volume cap tick failed", ex);
                    }
                };
                _nightModeTimer.Start();

                bool isExplicitlyMinimized = e.Args != null && e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
                if (!Settings.General.HasCompletedOnboarding && !isExplicitlyMinimized)
                {
                    // First run: interactive 5-step tour instead of the "ready" toast.
                    ShowOnboarding(isFirstRun: true);
                }
                else
                {
                    if (!isExplicitlyMinimized)
                    {
                        Dispatcher.BeginInvoke(StartupSplashWindow.ShowBrief);
                    }

                    _osdService.ShowInfo(Loc.Get("Osd_Ready"), Wpf.Ui.Controls.SymbolRegular.Headphones24);

                    // Start minimized or open the flyout according to StartMinimized
                    if (!isExplicitlyMinimized && !Settings.General.StartMinimized)
                    {
                        Dispatcher.BeginInvoke(() => _flyout.ShowFlyout());
                    }

                    // Visible launches only: a minimized autostart must never pop a dialog.
                    if (!isExplicitlyMinimized) Dispatcher.BeginInvoke(ShowFirstRunNotices, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                }

                _proSurfaces = new ProSurfacesManager(
                    Settings,
                    _licenseService,
                    _deviceService,
                    _sessionService,
                    _chatMixEngine,
                    _microphoneWatcher,
                    QuickSwitchOutput,
                    () => _ = _settingsManager.SaveSettingsAsync(_settingsManager.CurrentSettings));
                _proSurfaces.OpenPaywallRequested += () => Dispatcher.BeginInvoke(ShowPaywall);
                _proSurfaces.ApplyAccentColor(IslandThemeEngine.ResolveAccentColor(Settings.DynamicIsland.AccentTheme, null));
                _proSurfaces.Refresh();

                _island?.AttachSessionServices(_sessionService, _chatMixEngine);
                _island?.Refresh();
                _btBatteryGuard?.CheckNow();

                // Tự động kiểm tra bản cập nhật mới khi khởi chạy (nếu được bật)
                if (Settings.General.AutoCheckUpdates)
                {
                    _ = System.Threading.Tasks.Task.Run(async () =>
                    {
                        try
                        {
                            await System.Threading.Tasks.Task.Delay(3000);
                            if (StoreLicenseService.IsRunningPackaged())
                            {
                                var context = global::Windows.Services.Store.StoreContext.GetDefault();
                                var updates = await context.GetAppAndOptionalStorePackageUpdatesAsync();
                                if (updates != null && updates.Count > 0)
                                {
                                    _ = Dispatcher.BeginInvoke(() =>
                                    {
                                        _osdService?.ShowInfo(Loc.Format("Osd_UpdatesAvailable", updates.Count), Wpf.Ui.Controls.SymbolRegular.ArrowDownload24);
                                    });
                                }
                                else
                                {
                                    DiagnosticLogger.Instance.LogInfo("[AutoCheckUpdates] Already on the latest Store version.");
                                }
                            }
                            else
                            {
                                DiagnosticLogger.Instance.LogInfo($"[AutoCheckUpdates] Running unpackaged v{QuickAudioSwitcher.Core.AppInfo.Version}; Store update check skipped.");
                            }
                        }
                        catch (Exception ex)
                        {
                            DiagnosticLogger.Instance.LogError("[AutoCheckUpdates] Update check failed", ex);
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("Startup failed", ex);
                AppDialog.Show(Loc.Format("App_StartupError", ex.Message), Loc.Get("Common_Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
            }
        }

        private void ExecuteSecondaryInstanceFastPath(StartupEventArgs e)
        {
            AttachConsole(ATTACH_PARENT_PROCESS);

            if (e.Args == null || e.Args.Length == 0)
            {
                Console.WriteLine(Loc.Get("App_ConsoleAlreadyRunning"));
                try
                {
                    var client = new NamedPipeIpcClient(IpcConstants.GetUserScopedPipeName());
                    var resp = client.SendCommand(new IpcRequest("flyout"), TimeSpan.FromMilliseconds(IpcConstants.FastConnectTimeoutMs));
                    if (!resp.Success)
                    {
                        if (EventWaitHandle.TryOpenExisting(EventWakeupName, out var handle))
                        {
                            handle.Set();
                        }
                    }
                }
                catch (System.Exception swallowedEx5)
                {
                    QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx5);
                    try
                    {
                        if (EventWaitHandle.TryOpenExisting(EventWakeupName, out var handle))
                        {
                            handle.Set();
                        }
                    }
                    catch (System.Exception swallowedEx2) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2); }
                }
                Environment.ExitCode = 0;
            }
            else
            {
                var parser = new CommandLineParser();
                var command = parser.Parse(e.Args);

                if (command is InvalidCommand inv)
                {
                    Console.Error.WriteLine($"\n[Quick Audio Switcher Error] {inv.ErrorMessage}");
                    if (!string.IsNullOrWhiteSpace(inv.Usage))
                    {
                        Console.Error.WriteLine(inv.Usage);
                    }
                    Environment.ExitCode = 1;
                }
                else if (command is HelpCommand help)
                {
                    Console.WriteLine(parser.GetHelpText(help.Topic));
                    Environment.ExitCode = 0;
                }
                else if (command is VersionCommand)
                {
                    Console.WriteLine(parser.GetVersionText());
                    Environment.ExitCode = 0;
                }
                else
                {
                    var request = command.ToIpcRequest();
                    var client = new NamedPipeIpcClient(IpcConstants.GetUserScopedPipeName());
                    try
                    {
                        var response = client.SendCommand(request, TimeSpan.FromMilliseconds(IpcConstants.DefaultClientTimeoutMs));
                        if (response.Success)
                        {
                            Console.WriteLine($"[Quick Audio Switcher] {response.Message}");
                            Environment.ExitCode = response.ExitCode;
                        }
                        else
                        {
                            Console.Error.WriteLine($"\n[Quick Audio Switcher Error] {response.Message}");
                            Environment.ExitCode = response.ExitCode != 0 ? response.ExitCode : 1;
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"\n[Quick Audio Switcher Error] Failed to connect to running instance: {ex.Message}");
                        Environment.ExitCode = 1;
                    }
                }
            }

            _singleInstanceMutex?.Dispose();
            _singleInstanceMutex = null;

            Current.Shutdown(Environment.ExitCode);
        }

        /// <summary>Pro focus mode toggle with OSD feedback.</summary>
        /// <summary>
        /// One-time offer: "try all Pro features free for 30 days". Shown once per install, only to people who are
        /// not Pro and have never started a trial. Accepting starts the trial; declining never asks again
        /// (the trial can still be started from the Pro window).
        /// </summary>
        private void ShowTrialOfferIfNeeded()
        {
            try
            {
                var license = _settingsManager.CurrentSettings.License;
                if (license.TrialOfferShown || _licenseService == null) return;
                if (_licenseService.IsPro || _licenseService.IsTrialStarted) return;
                if (FreeProProgram.IsOver(_licenseService.FreeProEndsUtc, DateTime.UtcNow)) return;   // programme over: nothing to offer

                license.TrialOfferShown = true;
                _ = _settingsManager.SaveSettingsAsync(_settingsManager.CurrentSettings);

                var answer = AppDialog.Show(new DialogOptions
                {
                    Title = Loc.Get("Trial_OfferTitle"),
                    Message = Loc.Format("Trial_OfferMessage", Math.Max(1, (int)Math.Ceiling(((_licenseService.FreeProEndsUtc ?? DateTime.UtcNow.AddDays(FreeProProgram.OfferDays)) - DateTime.UtcNow).TotalDays))),
                    Buttons = MessageBoxButton.YesNo,
                    Icon = Wpf.Ui.Controls.SymbolRegular.Premium24,
                    PrimaryText = Loc.Get("Trial_OfferStart"),
                    SecondaryText = Loc.Get("Common_NotNow"),
                });
                if (answer == MessageBoxResult.Yes)
                {
                    _licenseService.StartTrial();
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[Trial] Offer failed", ex);
            }
        }

        /// <summary>True while one of the interactive windows (not the overlays) is open: memory trimming then waits.</summary>
        private bool IsUserUsingAWindow()
        {
            try
            {
                return Dispatcher.Invoke(() => Windows.OfType<Window>().Any(w => w.IsVisible &&
                        (w is FlyoutWindow || w is SettingsWindow || w is PaywallWindow || w is OnboardingWindow ||
                         w is CommandPaletteWindow || w is NoticeDialog)),
                    System.Windows.Threading.DispatcherPriority.Background, CancellationToken.None, TimeSpan.FromSeconds(2));
            }
            catch
            {
                return true; // when in doubt, do not trim
            }
        }

        /// <summary>Starts or cancels the sleep timer from the tray menu or the command palette.</summary>
        private void HandleSleepRequest(int minutes, bool endOfTrack)
        {
            if (_sleepTimer == null) return;
            if (minutes <= 0 && !endOfTrack)
            {
                _sleepTimer.Cancel();
                _osdService.ShowInfo(Loc.Get("Sleep_Cancelled"), Wpf.Ui.Controls.SymbolRegular.WeatherMoon24);
                return;
            }

            if (_licenseService != null && !_licenseService.IsPro)
            {
                _osdService.ShowInfo(Loc.Format("Osd_ProOnly", Loc.Get("Tray_Sleep")), Wpf.Ui.Controls.SymbolRegular.Premium24);
                return;
            }

            TimeSpan duration;
            if (endOfTrack)
            {
                var playing = _nowPlaying?.Current;
                if (playing == null || playing.Duration <= TimeSpan.Zero)
                {
                    _osdService.ShowInfo(Loc.Get("Sleep_NoTrack"), Wpf.Ui.Controls.SymbolRegular.WeatherMoon24);
                    return;
                }
                duration = playing.Duration - playing.PositionNow(DateTime.UtcNow);
            }
            else
            {
                duration = TimeSpan.FromMinutes(minutes);
            }

            if (_sleepTimer.Start(duration))
            {
                int shown = Math.Max(1, (int)Math.Ceiling(duration.TotalMinutes));
                _osdService.ShowInfo(Loc.Format("Sleep_Started", shown), Wpf.Ui.Controls.SymbolRegular.WeatherMoon24);
            }
        }

        private string DeviceNameFor(string deviceId) =>
            _deviceService.GetActiveDevices(EDataFlow.eRender).Concat(_deviceService.GetActiveDevices(EDataFlow.eCapture))
                .FirstOrDefault(d => string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase))?.DisplayName ?? "";

        /// <summary>One-time dialogs on the first visible launch: the Pro trial offer, then the volume memory notice.</summary>
        private void ShowFirstRunNotices()
        {
            ShowPromoEndNoticeIfNeeded();
            ShowTrialOfferIfNeeded();
            ShowVolumeMemoryNoticeIfNeeded();
        }

        /// <summary>One-time apology: the free Pro month programme has ended, 3 days of offer are left, then Pro is paid.</summary>
        private void ShowPromoEndNoticeIfNeeded()
        {
            try
            {
                var license = _settingsManager.CurrentSettings.License;
                if (!PromoEndNotice.ShouldShow(license, _licenseService?.IsPro == true)) return;

                license.PromoEndNoticeShownUtc = DateTime.UtcNow;
                _ = _settingsManager.SaveSettingsAsync(_settingsManager.CurrentSettings);

                var endUtc = _licenseService?.FreeProEndsUtc ?? license.FreeProEndsUtc;
                var endDate = endUtc.HasValue ? endUtc.Value.ToLocalTime().Date : PromoEndNotice.OfferEndsOn(DateTime.Now);
                AppDialog.Show(new DialogOptions
                {
                    Title = Loc.Get("Promo_EndTitle"),
                    Message = Loc.Format("Promo_EndMessage", PromoEndNotice.OfferDaysLeft, endDate.ToString("d", System.Globalization.CultureInfo.CurrentUICulture)),
                    Buttons = MessageBoxButton.OK,
                    Icon = Wpf.Ui.Controls.SymbolRegular.Heart24,
                    PrimaryText = Loc.Get("Promo_EndButton"),
                });
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[Promo] End notice failed", ex);
            }
        }

        /// <summary>
        /// Volume memory is on by default, but it never changes a volume before the user has been told about it:
        /// the feature waits for <c>VolumeMemoryNoticeShown</c>, which is set only after this dialog was answered.
        /// Pro users only (the feature is Pro), shown once.
        /// </summary>
        private void ShowVolumeMemoryNoticeIfNeeded()
        {
            try
            {
                var devices = _settingsManager.CurrentSettings.Devices;
                if (_volumeNoticeOpen || (devices.VolumeMemoryNoticeShown && devices.SafeTransitionNoticeShown)) return;
                if (_licenseService == null || !_licenseService.IsPro) return;

                _volumeNoticeOpen = true;
                var answer = AppDialog.Show(new DialogOptions
                {
                    Title = Loc.Get("VolMem_NoticeTitle"),
                    Message = Loc.Get("VolMem_NoticeText"),
                    Buttons = MessageBoxButton.YesNo,
                    Icon = Wpf.Ui.Controls.SymbolRegular.ShieldCheckmark24,
                    PrimaryText = Loc.Get("VolMem_KeepOn"),
                    SecondaryText = Loc.Get("VolMem_TurnOff"),
                });
                // One answer for both volume-safety features; they stay inactive until it was given.
                bool keep = answer != MessageBoxResult.No;
                devices.RememberVolumeOnReconnect = keep;
                devices.SafeTransitionEnabled = keep;
                devices.VolumeMemoryNoticeShown = true;
                devices.SafeTransitionNoticeShown = true;
                _ = _settingsManager.SaveSettingsAsync(_settingsManager.CurrentSettings);
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[VolumeMemory] Notice failed", ex);
            }
            finally
            {
                _volumeNoticeOpen = false;
            }
        }

        private void ToggleFocusMode()
        {
            var (result, kept, _) = _focusMode.Toggle();
            string message = result switch
            {
                FocusModeController.Result.Enabled when !string.IsNullOrWhiteSpace(kept) => Loc.Format("Osd_FocusOnKeeping", kept),
                FocusModeController.Result.Enabled => Loc.Get("Osd_FocusOn"),
                FocusModeController.Result.Disabled => Loc.Get("Osd_FocusOff"),
                _ => Loc.Format("Osd_ProOnly", Loc.Get("Settings_FocusTitle")),
            };
            _osdService.ShowInfo(message, result == FocusModeController.Result.Enabled
                ? Wpf.Ui.Controls.SymbolRegular.SpeakerMute24
                : Wpf.Ui.Controls.SymbolRegular.Speaker224);
            if (result != FocusModeController.Result.NotAllowed) _reviewService?.RecordAction();
        }

        /// <summary>Flip to the previously used playback device (falls back to next device).</summary>
        private void SwapToPreviousOutput()
        {
            var renders = _deviceService.GetActiveDevices(EDataFlow.eRender);
            var current = _deviceService.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
            string? previousId = _swapHistory.GetPrevious(current?.Id, renders.Select(d => d.Id));
            var target = previousId == null ? null : renders.FirstOrDefault(d => string.Equals(d.Id, previousId, StringComparison.OrdinalIgnoreCase));
            if (target == null)
            {
                CyclePlaybackDevice(); // nothing used before yet: behave like "next device"
            }
            else
            {
                SwitchDeviceManually(target.Id, EDataFlow.eRender);
                _swapHistory.Record(target.Id);
            }
            _reviewService?.RecordAction();
        }

        /// <summary>Mute/unmute the default microphone with chime and OSD.</summary>
        private void ToggleMicMute()
        {
            bool isMuted = _deviceService.ToggleDefaultMicMute();
            if (isMuted)
                _chimeService?.PlayMicMutedChime();
            else
                _chimeService?.PlayMicUnmutedChime();

            _osdService.ShowMicMute(isMuted);
            _reviewService?.RecordAction();
        }

        private CommandPaletteWindow? _commandPalette;
        private RadialWheelWindow? _radialWheel;
        private long _lastRescanTicks;

        /// <summary>The island's quick-switch button: next playback device, favourites first (when there are at least two).</summary>
        private void QuickSwitchOutput()
        {
            var hidden = Settings.Devices.HiddenDeviceIds;
            var pool = _deviceService.GetActiveDevices(EDataFlow.eRender).Where(d => !d.IsHidden && !hidden.Contains(d.Id)).ToList();
            var favourites = pool.Where(d => Settings.Devices.FavoriteRenderDeviceIds.Contains(d.Id)).ToList();
            if (favourites.Count >= 2) pool = favourites;

            if (_licenseService != null && !_licenseService.IsPro)
            {
                _osdService.ShowInfo(Loc.Format("Osd_ProOnly", Loc.Get("Settings_IslandSwitchTitle")), Wpf.Ui.Controls.SymbolRegular.Premium24);
                return;
            }
            if (pool.Count < 2)
            {
                _osdService.ShowInfo(Loc.Get(pool.Count == 0 ? "Island_NoDevice" : "Island_OnlyOneDevice"), Wpf.Ui.Controls.SymbolRegular.Speaker224);
                return;
            }

            var current = _deviceService.GetDefaultDevice(EDataFlow.eRender);
            var next = DeviceCycler.Next(pool, current?.Id);
            if (next == null) return;
            try
            {
                SwitchDeviceManually(next.Id, EDataFlow.eRender);
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
                _osdService.ShowInfo(Loc.Format("Island_SwitchFailed", next.DisplayName), Wpf.Ui.Controls.SymbolRegular.Warning24);   // the old device stays
            }
        }

        private void OnPowerModeChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            DiagnosticLogger.Instance.LogInfo($"[Power] {e.Mode}");
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) RescanDevicesSoon("resume from sleep");
        }

        private void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionUnlock or Microsoft.Win32.SessionSwitchReason.RemoteConnect
                or Microsoft.Win32.SessionSwitchReason.ConsoleConnect or Microsoft.Win32.SessionSwitchReason.SessionLogon)
                RescanDevicesSoon("session " + e.Reason);
        }

        /// <summary>
        /// After sleep or a session change Windows needs a moment to bring its audio devices back; wait 2 s, then read the
        /// devices again from scratch. Several triggers close together become one rescan.
        /// </summary>
        private void RescanDevicesSoon(string why)
        {
            long now = Environment.TickCount64;
            long last = System.Threading.Interlocked.Read(ref _lastRescanTicks);
            if (now - last < 4000) return;
            System.Threading.Interlocked.Exchange(ref _lastRescanTicks, now);
            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    await System.Threading.Tasks.Task.Delay(3000);
                    DiagnosticLogger.Instance.LogInfo($"[Audio] Rescanning devices after {why}");
                    _deviceService?.Rescan();
                }
                catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            });
        }
        private DateTime _radialClosedAt = DateTime.MinValue;

        /// <summary>Pro: hold the shortcut to show the wheel at the pointer, release over a slice to act.</summary>
        private void ShowRadialWheel()
        {
            if (_radialWheel != null || DateTime.UtcNow - _radialClosedAt < TimeSpan.FromMilliseconds(400)) return; // key auto-repeat
            if (_licenseService != null && !_licenseService.IsPro)
            {
                _osdService.ShowInfo(Loc.Format("Osd_ProOnly", Loc.Get("Settings_RadialTitle")), Wpf.Ui.Controls.SymbolRegular.Premium24);
                return;
            }

            var binding = Settings.Hotkeys.RadialWheel;
            if (!Enum.TryParse<System.Windows.Input.Key>(MapKeyName(binding.Key), true, out var key)) return;
            int vk = System.Windows.Input.KeyInterop.VirtualKeyFromKey(key);
            if (vk == 0 || (Core.Interop.Win32Native.GetAsyncKeyState(vk) & 0x8000) == 0) return;      // released already: a tap, not a hold

            var wheel = new RadialWheelWindow(vk, a => Loc.Get(a switch
            {
                RadialAction.Headphones => "Radial_Headphones",
                RadialAction.Speakers => "Radial_Speakers",
                RadialAction.MicMute => "Radial_MicMute",
                _ => "Radial_AppDown",
            }));
            wheel.Chosen += ExecuteRadialAction;
            wheel.Closed += (_, _) => { _radialWheel = null; _radialClosedAt = DateTime.UtcNow; };
            _radialWheel = wheel;
            wheel.ShowAtPointer();
        }

        private static string MapKeyName(string key) => key switch { "Win" => "LWin", _ => key };

        private void ExecuteRadialAction(RadialAction action)
        {
            try
            {
                switch (action)
                {
                    case RadialAction.Headphones:
                    case RadialAction.Speakers:
                    {
                        bool personal = action == RadialAction.Headphones;
                        var current = _deviceService.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
                        var target = RadialWheel.PickOutput(_deviceService.GetActiveDevices(EDataFlow.eRender), personal, current?.Id);
                        if (target == null)
                        {
                            _osdService.ShowInfo(Loc.Get(current != null && DeviceKinds.IsPersonalAudio(current) == personal ? "Radial_AlreadyThere" : "Radial_NoDevice"),
                                Wpf.Ui.Controls.SymbolRegular.Headphones24);
                            return;
                        }
                        SwitchDeviceManually(target.Id, EDataFlow.eRender);
                        break;
                    }
                    case RadialAction.MicMute:
                        ToggleMicMute();
                        break;
                    case RadialAction.AppVolumeDown:
                    {
                        int pid = new ForegroundWindowResolver().ResolveActiveSessionProcessId(_sessionService.GetActiveSessions());
                        if (pid > 0)
                        {
                            _sessionService.AdjustSessionVolumeByProcessId(pid, RadialWheel.AppVolumeStepPercent);
                            _osdService.ShowInfo(Loc.Format("Radial_AppDownDone", (int)-RadialWheel.AppVolumeStepPercent), Wpf.Ui.Controls.SymbolRegular.SpeakerMute24);
                        }
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[RadialWheel] Action failed", ex);
            }
        }

        /// <summary>Opens the command palette (Pro). Items are rebuilt each time so they match current devices/profiles.</summary>
        private void ShowCommandPalette()
        {
            if (_licenseService != null && !_licenseService.IsPro)
            {
                _osdService.ShowInfo(Loc.Format("Osd_ProOnly", Loc.Get("Settings_PaletteTitle")), Wpf.Ui.Controls.SymbolRegular.Premium24);
                return;
            }
            if (_commandPalette != null)
            {
                _commandPalette.Activate();
                return;
            }

            var items = new List<CommandPaletteItem>();
            string current = Loc.Get("Palette_Current");

            var defaultOut = _deviceService.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id;
            foreach (var d in _deviceService.GetActiveDevices(EDataFlow.eRender).Where(d => !d.IsHidden))
            {
                var dev = d;
                bool isCurrent = string.Equals(dev.Id, defaultOut, StringComparison.OrdinalIgnoreCase);
                items.Add(new CommandPaletteItem(
                    Loc.Format("Palette_OutputTo", dev.DisplayName),
                    Loc.Get("Palette_KindOutput") + (isCurrent ? $" · {current}" : ""),
                    dev.IsBluetooth ? Wpf.Ui.Controls.SymbolRegular.Headphones24 : Wpf.Ui.Controls.SymbolRegular.Speaker224,
                    () =>
                    {
                        SwitchDeviceManually(dev.Id, EDataFlow.eRender);
                    }, Loc.Get("Palette_KeywordsOutput")));
            }

            var defaultMic = _deviceService.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications)?.Id;
            foreach (var d in _deviceService.GetActiveDevices(EDataFlow.eCapture).Where(d => !d.IsHidden))
            {
                var dev = d;
                bool isCurrent = string.Equals(dev.Id, defaultMic, StringComparison.OrdinalIgnoreCase);
                items.Add(new CommandPaletteItem(
                    Loc.Format("Palette_MicTo", dev.DisplayName),
                    Loc.Get("Palette_KindMic") + (isCurrent ? $" · {current}" : ""),
                    Wpf.Ui.Controls.SymbolRegular.Mic24,
                    () =>
                    {
                        SwitchDeviceManually(dev.Id, EDataFlow.eCapture);
                    }, Loc.Get("Palette_KeywordsMic")));
            }

            foreach (var p in _profileManager.Profiles)
            {
                var profile = p;
                items.Add(new CommandPaletteItem(
                    Loc.Format("Palette_Profile", profile.Name), Loc.Get("Palette_KindProfile"),
                    Wpf.Ui.Controls.SymbolRegular.Flash24,
                    () => _profileManager.ActivateProfile(profile.Id)));
            }

            string action = Loc.Get("Palette_KindAction");
            items.Add(new CommandPaletteItem(Loc.Get("Tray_ToggleMic"), action, Wpf.Ui.Controls.SymbolRegular.MicOff24, ToggleMicMute));
            foreach (int minutes in new[] { 15, 30, 45, 60 })
            {
                int m = minutes;
                items.Add(new CommandPaletteItem(Loc.Format("Sleep_PaletteTitle", m), action,
                    Wpf.Ui.Controls.SymbolRegular.WeatherMoon24, () => HandleSleepRequest(m, false)));
            }
            items.Add(new CommandPaletteItem(Loc.Get("Sleep_PaletteEndOfTrack"), action, Wpf.Ui.Controls.SymbolRegular.WeatherMoon24, () => HandleSleepRequest(0, true)));
            if (_sleepTimer?.IsActive == true)
                items.Add(new CommandPaletteItem(Loc.Get("Sleep_Cancel"), action, Wpf.Ui.Controls.SymbolRegular.WeatherMoon24, () => HandleSleepRequest(0, false)));
            items.Add(new CommandPaletteItem(Loc.Get("Settings_SwapTitle"), action, Wpf.Ui.Controls.SymbolRegular.ArrowSwap24, SwapToPreviousOutput));
            items.Add(new CommandPaletteItem(Loc.Get("Settings_FocusTitle"), action, Wpf.Ui.Controls.SymbolRegular.SpeakerMute24, ToggleFocusMode));
            items.Add(new CommandPaletteItem(Loc.Get("Tray_Open"), action, Wpf.Ui.Controls.SymbolRegular.Window24, () => _flyout.ShowFlyout()));
            items.Add(new CommandPaletteItem(Loc.Get("Tray_Settings").TrimEnd('.', '…'), action, Wpf.Ui.Controls.SymbolRegular.Settings24, () => ShowSettings(SettingsTab.General)));

            _commandPalette = new CommandPaletteWindow(new CommandPaletteViewModel(items));
            _commandPalette.Closed += (_, _) => _commandPalette = null;
            _commandPalette.Show();
            _reviewService?.RecordAction();
        }

        /// <summary>Make the next active playback device the default (or the next profile when there is only one device).</summary>
        private void CyclePlaybackDevice()
        {
            var renders = _deviceService.GetActiveDevices(EDataFlow.eRender);
            if (renders.Count > 1)
            {
                var current = _deviceService.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)
                           ?? _deviceService.GetDefaultDevice(EDataFlow.eRender, ERole.eConsole);
                int nextIndex = 0;
                if (current != null)
                {
                    int idx = renders.ToList().FindIndex(d => d.Id == current.Id);
                    nextIndex = (idx + 1) % renders.Count;
                }
                var next = renders[nextIndex];
                SwitchDeviceManually(next.Id, EDataFlow.eRender);
            }
            else if (renders.Count == 1)
            {
                _osdService.ShowDeviceSwitch(renders[0].DisplayName, true);
            }
            else if (_profileManager.Profiles.Count > 0)
            {
                _profileManager.ActivateNextProfile();
            }
        }

        private void SwitchDeviceManually(string deviceId, EDataFlow flow)
        {
            bool playback = flow == EDataFlow.eRender;
            bool linkCommunications = !playback ||
                (Settings.Devices.KeepCommunicationsLinked && DeviceSwitch.IsCommunicationsLinked(_deviceService, flow));
            var snapshot = new DefaultDeviceOverride(_deviceService);
            snapshot.Apply(flow, deviceId, linkCommunications, includeMultimedia: playback);
            DateTime switchedAt = _deviceService.LastDefaultSetByAppUtc;
            Action? undo = snapshot.HasChanges ? () =>
            {
                if (_deviceService.LastDefaultSetByAppUtc == switchedAt) snapshot.Restore(requireAllChanges: true);
            } : null;
            _osdService.ShowManualDeviceSwitch(DeviceNameFor(deviceId), playback, undo);
            _proSurfaces?.NotifyDeviceSwitched();
        }

        private void ShowPaywall()
        {
            try
            {
                if (_paywallWindow != null && _paywallWindow.IsLoaded)
                {
                    if (_paywallWindow.WindowState == WindowState.Minimized)
                    {
                        _paywallWindow.WindowState = WindowState.Normal;
                    }
                    _paywallWindow.Activate();
                    return;
                }

                _paywallWindow = new PaywallWindow(_licenseService);
                _paywallWindow.Closed += (_, _) => { _paywallWindow = null; _memoryTrimmer?.TrimSoon(); };
                _paywallWindow.Show();
                _paywallWindow.Activate();
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("Could not open Paywall", ex);
            }
        }

        public static void ShowSettings(SettingsTab tab = SettingsTab.General)
        {
            if (Current is App app)
            {
                app.ShowSettingsInternal(tab);
            }
        }

        public void ShowSettingsInternal(SettingsTab tab = SettingsTab.General)
        {
            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    if (_settingsWindow == null || !_settingsWindow.IsLoaded)
                    {
                        DiagnosticLogger.Instance.LogInfo($"[ShowSettingsInternal] Creating new SettingsWindow for tab={tab}");
                        _settingsWindow = new SettingsWindow(_settingsManager, _deviceService, _profileManager, _ruleEngine!, _licenseService);
                        _settingsWindow.HideInsteadOfClose = true;
                        _settingsWindow.PreviewProSurfacesRequested += () => Dispatcher.BeginInvoke(() => _proSurfaces?.StartLivePreview(TimeSpan.FromSeconds(10)));
                        _settingsWindow.ReplayOnboardingRequested += () => ShowOnboarding();
                        _settingsWindow.Closed += (s, ev) => { _settingsWindow = null; _memoryTrimmer?.TrimSoon(); };
                        _settingsWindow.SelectTab(tab);
                        _settingsWindow.Show();
                        _settingsWindow.BringToFront();
                    }
                    else
                    {
                        DiagnosticLogger.Instance.LogInfo($"[ShowSettingsInternal] Bringing existing SettingsWindow to front for tab={tab}");
                        bool wasHidden = !_settingsWindow.IsVisible;
                        _settingsWindow.SelectTab(tab);
                        if (wasHidden)
                        {
                            _settingsWindow.Opacity = 0;
                            _settingsWindow.Show();
                            _settingsWindow.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120))
                            {
                                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                            });
                        }
                        _settingsWindow.BringToFront();
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticLogger.Instance.LogError("Could not open Settings", ex);
                    AppDialog.Show(Loc.Format("App_OpenSettingsError", ex.Message), Loc.Get("Common_Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            });
        }

        private string? GetForegroundProcessName()
        {
            try
            {
                var (_, pid, name) = _foregroundResolver.GetForegroundWindowInfo();
                if (pid <= 0 || string.IsNullOrWhiteSpace(name) || string.Equals(name, "Unknown", StringComparison.OrdinalIgnoreCase))
                    return null;
                return name;
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
                return null;
            }
        }

        private void ShowOnboarding(bool isFirstRun = false)
        {
            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    if (_onboardingWindow != null && _onboardingWindow.IsLoaded)
                    {
                        if (_onboardingWindow.WindowState == WindowState.Minimized)
                        {
                            _onboardingWindow.WindowState = WindowState.Normal;
                        }
                        _onboardingWindow.Activate();
                        return;
                    }

                    var onboarding = new OnboardingWindow(_settingsManager, licenseService: _licenseService);
                    onboarding.DemoDynamicIslandRequested += () => Dispatcher.BeginInvoke(() =>
                    {
                        if (!Settings.DynamicIsland.Enabled)
                        {
                            Settings.DynamicIsland.Enabled = true;
                            _settingsManager.SaveSettings(Settings);
                            _island?.Refresh();
                        }
                        _island?.ExpandPanel();
                    });
                    onboarding.ProSurfacesChanged += () => Dispatcher.BeginInvoke(() =>
                    {
                        _settingsManager.SaveSettings(Settings);
                        _proSurfaces?.Refresh();
                    });
                    onboarding.Closed += (_, _) =>
                    {
                        _onboardingWindow = null;
                        if (isFirstRun)
                        {
                            _flyout.ShowFlyout();
                            ShowFirstRunNotices();
                        }
                        _memoryTrimmer?.TrimSoon();
                    };
                    _onboardingWindow = onboarding;
                    onboarding.Show();
                    onboarding.Activate();
                }
                catch (Exception ex)
                {
                    DiagnosticLogger.Instance.LogError("Could not open OnboardingWindow", ex);
                }
            });
        }

        public static (bool IsRunning, int Port, int ConnectedClients, string? LastError) GetLocalApiStatusSnapshot()
        {
            if (Current is App app)
            {
                lock (app._localApiLock)
                {
                    return (
                        app._localApiServer?.IsRunning == true,
                        app._localApiServer?.Port ?? app._settingsManager?.CurrentSettings.LocalApiPort ?? 49152,
                        app._localApiServer?.ConnectedClientsCount ?? 0,
                        app._localApiLastError);
                }
            }
            return (false, 49152, 0, null);
        }

        public static void SyncLocalApiServerNow()
        {
            if (Current is App app)
            {
                app.SyncLocalApiServer();
            }
        }

        private void SyncLocalApiServer()
        {
            if (_settingsManager == null || _licenseService == null || _deviceService == null)
            {
                return;
            }

            var current = _settingsManager.CurrentSettings;
            bool shouldRun = current.IsLocalApiEnabled && _licenseService.IsPro;
            int desiredPort = Math.Clamp(current.LocalApiPort, 1024, 65535);

            lock (_localApiLock)
            {
                if (!shouldRun)
                {
                    if (_localApiServer != null)
                    {
                        try { _localApiServer.Dispose(); }
                        catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
                        _localApiServer = null;
                    }
                    _localApiLastError = null;
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(current.LocalApiToken))
                    {
                        current.LocalApiToken = AppSettings.GenerateApiToken();
                    }

                    if (_localApiServer != null && _localApiServer.IsRunning && _localApiServer.Port == desiredPort)
                    {
                        _localApiLastError = null;
                    }
                    else
                    {
                        if (_localApiServer != null)
                        {
                            try { _localApiServer.Dispose(); }
                            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
                            _localApiServer = null;
                        }

                        try
                        {
                            var server = new LocalApiServer(
                                current,
                                _deviceService,
                                _sessionService,
                                _chatMixEngine,
                                _profileManager,
                                _licenseService);
                            server.StartAsync().GetAwaiter().GetResult();
                            _localApiServer = server;
                            _localApiLastError = null;
                        }
                        catch (Exception ex)
                        {
                            _localApiLastError = ex.Message;
                            DiagnosticLogger.Instance.LogError($"[LocalApi] Failed to start server on port {desiredPort}", ex);
                        }
                    }
                }
            }

            try { LocalApiStateChanged?.Invoke(); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            DiagnosticLogger.Instance.LogInfo($"Quick Audio Switcher shutdown requested (exit code {e.ApplicationExitCode}).");
            try { _localApiServer?.Dispose(); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            _localApiServer = null;
            _ipcServer?.Dispose();
            _ipcServer = null;

            _cts?.Cancel();
            _wakeupEvent?.Dispose();

            _callAutopilot?.Dispose();
            _callAutopilot = null;
            _btBatteryGuard?.Dispose();
            _btBatteryGuard = null;
            _soloFocus?.RestoreAll();
            _soloFocus = null;

            _island?.RestoreAudioDndIfNeeded();
            _settingsWindow?.ForceClose();
            _settingsWindow = null;
            _micPillWindow?.Close();
            _micPillViewModel?.Dispose();
            _proSurfaces?.Dispose();
            _proSurfaces = null;
            _sessionLockWatcher?.Dispose();
            _pttService?.Dispose();
            _chimeService?.Dispose();
            _chatMixEngine?.Dispose();
            _chatMixEngine = null;
            _duckingLifecycle?.Dispose();
            _memoryTrimmer?.Dispose();
            _smartDuckingEngine?.Dispose();
            _nightModeTimer?.Stop();
            _nightModeTimer = null;

            _inputHook?.Dispose();
            _ruleEngine?.Dispose();
            _foregroundWatcher?.Dispose();
            _microphoneWatcher?.Dispose();
            _trayManager?.Dispose();
            _sessionService?.Dispose();
            _routingService?.Dispose();
            _deviceService?.Dispose();
            _batteryService?.Dispose();
            _connectAutoSwitcher?.Dispose();
            _mediaPause?.Dispose();
            _micLock?.Dispose();
            _volumeMemory?.Dispose();
            _volumeLimiter?.Dispose();
            _devicePin?.Dispose();
            _safeTransition?.Dispose();
            _sleepTimer?.Dispose();
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
            _micPin?.Dispose();
            _nowPlaying?.Dispose();

            if (_ownsMutex && _singleInstanceMutex != null)
            {
                try
                {
                    _singleInstanceMutex.ReleaseMutex();
                }
                catch (System.Exception swallowedEx3) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx3); }
                try
                {
                    _singleInstanceMutex.Dispose();
                }
                catch (System.Exception swallowedEx4) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx4); }
                _singleInstanceMutex = null;
            }

            base.OnExit(e);
        }
    }
}
