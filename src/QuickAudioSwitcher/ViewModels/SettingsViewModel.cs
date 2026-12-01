using QuickAudioSwitcher.Services;
using QuickAudioSwitcher.Localization;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace QuickAudioSwitcher.ViewModels
{
    public enum SettingsTab
    {
        General = 0,
        Hotkeys = 1,
        Devices = 2,
        ProfilesAndRules = 3,
        Integrations = 4
    }

    public abstract class ViewModelBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(storage, value))
                return false;

            storage = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class RelayCommand : ICommand
    {
        private readonly Action<object?> _execute;
        private readonly Func<object?, bool>? _canExecute;

        public event EventHandler? CanExecuteChanged;

        public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        public RelayCommand(Action execute, Func<bool>? canExecute = null)
            : this(_ => execute(), canExecute != null ? _ => canExecute() : null) { }

        public bool CanExecute(object? parameter) => _canExecute == null || _canExecute(parameter);

        public void Execute(object? parameter) => _execute(parameter);

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    public class AsyncRelayCommand : ICommand
    {
        private readonly Func<object?, Task> _executeAsync;
        private readonly Func<object?, bool>? _canExecute;
        private bool _isExecuting;

        public event EventHandler? CanExecuteChanged;

        public bool IsExecuting
        {
            get => _isExecuting;
            private set
            {
                if (_isExecuting != value)
                {
                    _isExecuting = value;
                    RaiseCanExecuteChanged();
                }
            }
        }

        public AsyncRelayCommand(Func<object?, Task> executeAsync, Func<object?, bool>? canExecute = null)
        {
            _executeAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
            _canExecute = canExecute;
        }

        public AsyncRelayCommand(Func<Task> executeAsync, Func<bool>? canExecute = null)
            : this(_ => executeAsync(), canExecute != null ? _ => canExecute() : null) { }

        public bool CanExecute(object? parameter) => !_isExecuting && (_canExecute == null || _canExecute(parameter));

        public async void Execute(object? parameter)
        {
            if (!CanExecute(parameter)) return;

            try
            {
                IsExecuting = true;
                await _executeAsync(parameter);
            }
            finally
            {
                IsExecuting = false;
            }
        }

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    public interface IStartupService
    {
        bool IsStartWithWindowsEnabled();
        void SetStartWithWindows(bool enable);
    }

    /// <summary>
    /// Start-with-Windows. Packaged (Store) builds use the manifest StartupTask only: HKCU\...\Run writes are
    /// virtualized inside MSIX and the exe path under WindowsApps changes on every update. The Run key is
    /// used only for unpackaged developer builds.
    /// </summary>
    public class WindowsRegistryStartupService : IStartupService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "QuickAudioSwitcher";
        private const string StartupTaskId = "QuickAudioSwitcherStartup";

        public bool IsStartWithWindowsEnabled()
        {
            try
            {
                if (QuickAudioSwitcher.Services.StoreLicenseService.IsRunningPackaged())
                {
                    var task = global::Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId).AsTask().GetAwaiter().GetResult();
                    return task.State is global::Windows.ApplicationModel.StartupTaskState.Enabled
                                      or global::Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
                }

                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
                return key?.GetValue(AppName) != null;
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[Startup] IsStartWithWindowsEnabled failed", ex);
                return false;
            }
        }

        public void SetStartWithWindows(bool enable)
        {
            if (QuickAudioSwitcher.Services.StoreLicenseService.IsRunningPackaged())
            {
                _ = SetStartupTaskAsync(enable);
                return;
            }

            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
                if (key == null) return;
                if (enable)
                {
                    key.SetValue(AppName, $"\"{Environment.ProcessPath ?? ""}\" --minimized");
                }
                else
                {
                    key.DeleteValue(AppName, false);
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[Startup] Run key update failed", ex);
            }
        }

        private static async Task SetStartupTaskAsync(bool enable)
        {
            try
            {
                var task = await global::Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId);
                if (enable)
                {
                    if (task.State == global::Windows.ApplicationModel.StartupTaskState.Disabled)
                    {
                        var state = await task.RequestEnableAsync();
                        DiagnosticLogger.Instance.LogInfo($"[Startup] RequestEnableAsync -> {state}");
                    }
                    else if (task.State == global::Windows.ApplicationModel.StartupTaskState.DisabledByUser)
                    {
                        // Windows only lets the user re-enable this from Task Manager > Startup apps.
                        DiagnosticLogger.Instance.LogInfo("[Startup] Startup disabled by user in Task Manager; cannot enable programmatically.");
                    }
                }
                else if (task.State == global::Windows.ApplicationModel.StartupTaskState.Enabled)
                {
                    task.Disable();
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[Startup] StartupTask update failed", ex);
            }
        }
    }

    public class GeneralTabViewModel : ViewModelBase
    {
        private readonly AppSettings _settings;
        private readonly IStartupService _startupService;
        private readonly Action _onChangedCallback;
        private readonly Action<string>? _showStatus;

        private bool _startWithWindows;
        private bool _startMinimized;
        private string _theme;
        private string _language = Loc.System;
        private string _osdPosition = "TopCenter";
        private bool _osdEnabled;
        private int _osdDurationMs;
        private bool _autoCheckUpdates;
        private int _volumeStepPercent;
        private bool _suppressAltMenu;
        private bool _enableDynamicTrayIcon;
        private bool _showMicMuteBadgeOnTray;
        private bool _enableFluentAudioGlow;
        private bool _pauseGlowOnBatterySaver;

        public IReadOnlyList<string> AvailableThemes { get; } = ["System", "Dark", "Light"];
        public IReadOnlyList<string> AvailableLanguages { get; } = [Loc.System, Loc.English, Loc.Vietnamese];
        public IReadOnlyList<string> AvailableOsdPositions { get; } = ["TopCenter", "TopLeft", "TopRight", "BottomCenter", "BottomRight"];
        public IReadOnlyList<int> AvailableHours { get; } = Enumerable.Range(0, 24).ToList();

        public bool StartWithWindows
        {
            get => _startWithWindows;
            set
            {
                if (SetProperty(ref _startWithWindows, value))
                {
                    _startupService.SetStartWithWindows(value);
                    _settings.General.StartWithWindows = value;
                    _showStatus?.Invoke(value
                        ? Loc.Get("SettingsVm_StartupOn")
                        : Loc.Get("SettingsVm_StartupOff"));
                    _onChangedCallback();
                }
            }
        }

        public bool StartMinimized
        {
            get => _startMinimized;
            set
            {
                if (SetProperty(ref _startMinimized, value))
                {
                    _settings.General.StartMinimized = value;
                    _showStatus?.Invoke(value
                        ? Loc.Get("SettingsVm_MinimizedOn")
                        : Loc.Get("SettingsVm_MinimizedOff"));
                    _onChangedCallback();
                }
            }
        }

        public string Theme
        {
            get => _theme;
            set
            {
                if (SetProperty(ref _theme, value))
                {
                    _settings.General.Theme = value;
                    QuickAudioSwitcher.Services.ThemeManager.ApplyTheme(value);
                    string name = value switch
                    {
                        "Light" => Loc.Get("SettingsVm_ThemeLight"),
                        "Dark" => Loc.Get("SettingsVm_ThemeDark"),
                        _ => Loc.Get("SettingsVm_ThemeSystem")
                    };
                    _showStatus?.Invoke(Loc.Format("SettingsVm_ThemeApplied", name));
                    _onChangedCallback();
                }
            }
        }

        public string Language
        {
            get => _language;
            set
            {
                if (SetProperty(ref _language, value))
                {
                    _settings.General.Language = value;
                    var app = Application.Current;
                    if (app?.Dispatcher != null)
                    {
                        app.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            Loc.Instance.SetLanguage(value);
                            string langName = value switch
                            {
                                Loc.English => Loc.Get("Lang_English"),
                                Loc.Vietnamese => Loc.Get("Lang_Vietnamese"),
                                _ => Loc.Get("Lang_System"),
                            };
                            _showStatus?.Invoke(Loc.Format("SettingsVm_LanguageApplied", langName));
                        }), System.Windows.Threading.DispatcherPriority.Background);
                    }
                    else
                    {
                        Loc.Instance.SetLanguage(value);
                        string langName = value switch
                        {
                            Loc.English => Loc.Get("Lang_English"),
                            Loc.Vietnamese => Loc.Get("Lang_Vietnamese"),
                            _ => Loc.Get("Lang_System"),
                        };
                        _showStatus?.Invoke(Loc.Format("SettingsVm_LanguageApplied", langName));
                    }
                    _onChangedCallback();
                }
            }
        }

        public string OsdPosition
        {
            get => _osdPosition;
            set
            {
                if (SetProperty(ref _osdPosition, value))
                {
                    _settings.Osd.Position = value;
                    string name = value switch
                    {
                        "TopLeft" => Loc.Get("SettingsVm_OsdTopLeft"),
                        "TopRight" => Loc.Get("SettingsVm_OsdTopRight"),
                        "BottomCenter" => Loc.Get("SettingsVm_OsdBottomCenter"),
                        "BottomRight" => Loc.Get("SettingsVm_OsdBottomRight"),
                        _ => Loc.Get("SettingsVm_OsdTopCenter")
                    };
                    _showStatus?.Invoke(Loc.Format("SettingsVm_OsdPositionApplied", name));
                    _onChangedCallback();
                }
            }
        }

        public bool OsdEnabled
        {
            get => _osdEnabled;
            set
            {
                if (SetProperty(ref _osdEnabled, value))
                {
                    _settings.Osd.Enabled = value;
                    _showStatus?.Invoke(Loc.Get(value ? "SettingsVm_OsdOn" : "SettingsVm_OsdOff"));
                    _onChangedCallback();
                }
            }
        }

        public int OsdDurationMs
        {
            get => _osdDurationMs;
            set
            {
                int clamped = Math.Clamp(value, 500, 5000);
                if (SetProperty(ref _osdDurationMs, clamped))
                {
                    _settings.Osd.DurationMs = clamped;
                    OnPropertyChanged(nameof(OsdDurationText));
                    _onChangedCallback();
                }
            }
        }

        public string OsdDurationText => $"{OsdDurationMs} ms";

        public bool AutoCheckUpdates
        {
            get => _autoCheckUpdates;
            set
            {
                if (SetProperty(ref _autoCheckUpdates, value))
                {
                    _settings.General.AutoCheckUpdates = value;
                    _showStatus?.Invoke(value
                        ? Loc.Get("SettingsVm_UpdatesOn")
                        : Loc.Get("SettingsVm_UpdatesOff"));
                    _onChangedCallback();
                }
            }
        }

        public int VolumeStepPercent
        {
            get => _volumeStepPercent;
            set
            {
                int clamped = Math.Clamp(value, 1, 10);
                if (SetProperty(ref _volumeStepPercent, clamped))
                {
                    _settings.General.VolumeStepPercent = clamped;
                    OnPropertyChanged(nameof(VolumeStepText));
                    _onChangedCallback();
                }
            }
        }

        public string VolumeStepText => $"{VolumeStepPercent}%";

        public bool SuppressAltMenu
        {
            get => _suppressAltMenu;
            set
            {
                if (SetProperty(ref _suppressAltMenu, value))
                {
                    _settings.Hotkeys.FocusedAppVolumeScroll.SuppressAltMenuBar = value;
                    _onChangedCallback();
                }
            }
        }

        public bool EnableDynamicTrayIcon
        {
            get => _enableDynamicTrayIcon;
            set
            {
                if (SetProperty(ref _enableDynamicTrayIcon, value))
                {
                    _settings.General.EnableDynamicTrayIcon = value;
                    _onChangedCallback();
                }
            }
        }

        public bool ShowMicMuteBadgeOnTray
        {
            get => _showMicMuteBadgeOnTray;
            set
            {
                if (SetProperty(ref _showMicMuteBadgeOnTray, value))
                {
                    _settings.General.ShowMicMuteBadgeOnTray = value;
                    _onChangedCallback();
                }
            }
        }

        public bool EnableFluentAudioGlow
        {
            get => _enableFluentAudioGlow;
            set
            {
                if (SetProperty(ref _enableFluentAudioGlow, value))
                {
                    _settings.General.EnableFluentAudioGlow = value;
                    _onChangedCallback();
                }
            }
        }

        public bool PauseGlowOnBatterySaver
        {
            get => _pauseGlowOnBatterySaver;
            set
            {
                if (SetProperty(ref _pauseGlowOnBatterySaver, value))
                {
                    _settings.General.PauseGlowOnBatterySaver = value;
                    _onChangedCallback();
                }
            }
        }

        private bool _isFlyoutCompactMode;
        public bool IsFlyoutCompactMode
        {
            get => _isFlyoutCompactMode;
            set
            {
                if (SetProperty(ref _isFlyoutCompactMode, value))
                {
                    _settings.General.IsFlyoutCompactMode = value;
                    _onChangedCallback();
                }
            }
        }

        private bool _enableSpatialAudioToggle;
        public bool EnableSpatialAudioToggle
        {
            get => _enableSpatialAudioToggle;
            set
            {
                if (SetProperty(ref _enableSpatialAudioToggle, value))
                {
                    _settings.General.EnableSpatialAudioToggle = value;
                    _onChangedCallback();
                }
            }
        }

        private bool _nightModeEnabled;
        public bool NightModeEnabled
        {
            get => _nightModeEnabled;
            set
            {
                if (SetProperty(ref _nightModeEnabled, value))
                {
                    _settings.General.NightMode.Enabled = value;
                    _onChangedCallback();
                }
            }
        }

        private int _nightModeStartHour;
        public int NightModeStartHour
        {
            get => _nightModeStartHour;
            set
            {
                int clamped = Math.Clamp(value, 0, 23);
                if (SetProperty(ref _nightModeStartHour, clamped))
                {
                    _settings.General.NightMode.StartHour = clamped;
                    OnPropertyChanged(nameof(NightModeHoursText));
                    _onChangedCallback();
                }
            }
        }

        private int _nightModeEndHour;
        public int NightModeEndHour
        {
            get => _nightModeEndHour;
            set
            {
                int clamped = Math.Clamp(value, 0, 23);
                if (SetProperty(ref _nightModeEndHour, clamped))
                {
                    _settings.General.NightMode.EndHour = clamped;
                    OnPropertyChanged(nameof(NightModeHoursText));
                    _onChangedCallback();
                }
            }
        }

        private int _nightModeMaxVolumePercent;
        public int NightModeMaxVolumePercent
        {
            get => _nightModeMaxVolumePercent;
            set
            {
                int clamped = Math.Clamp(value, 5, 100);
                if (SetProperty(ref _nightModeMaxVolumePercent, clamped))
                {
                    _settings.General.NightMode.NightMaxVolumePercent = clamped;
                    OnPropertyChanged(nameof(NightModeMaxVolumeText));
                    _onChangedCallback();
                }
            }
        }

        public string NightModeMaxVolumeText => $"{NightModeMaxVolumePercent}%";
        public string NightModeHoursText => Loc.Format("SettingsVm_NightHours", NightModeStartHour, NightModeEndHour);

        public GeneralTabViewModel(AppSettings settings, IStartupService startupService, Action onChangedCallback, Action<string>? showStatus = null)
        {
            _settings = settings;
            _startupService = startupService;
            _onChangedCallback = onChangedCallback;
            _showStatus = showStatus;

            _startWithWindows = _startupService.IsStartWithWindowsEnabled();
            _startMinimized = settings.General.StartMinimized;
            _theme = string.IsNullOrWhiteSpace(settings.General.Theme) ? "System" : settings.General.Theme;
            _language = string.IsNullOrWhiteSpace(settings.General.Language) ? Loc.System : settings.General.Language;
            _osdPosition = string.IsNullOrWhiteSpace(settings.Osd.Position) ? "TopCenter" : settings.Osd.Position;
            _osdEnabled = settings.Osd.Enabled;
            _osdDurationMs = Math.Clamp(settings.Osd.DurationMs, 500, 5000);
            _autoCheckUpdates = settings.General.AutoCheckUpdates;
            _volumeStepPercent = Math.Clamp(settings.General.VolumeStepPercent, 1, 10);
            _suppressAltMenu = settings.Hotkeys.FocusedAppVolumeScroll.SuppressAltMenuBar;
            _enableDynamicTrayIcon = settings.General.EnableDynamicTrayIcon;
            _showMicMuteBadgeOnTray = settings.General.ShowMicMuteBadgeOnTray;
            _enableFluentAudioGlow = settings.General.EnableFluentAudioGlow;
            _pauseGlowOnBatterySaver = settings.General.PauseGlowOnBatterySaver;
            _isFlyoutCompactMode = settings.General.IsFlyoutCompactMode;
            _enableSpatialAudioToggle = settings.General.EnableSpatialAudioToggle;
            _nightModeEnabled = settings.General.NightMode.Enabled;
            _nightModeStartHour = settings.General.NightMode.StartHour;
            _nightModeEndHour = settings.General.NightMode.EndHour;
            _nightModeMaxVolumePercent = settings.General.NightMode.NightMaxVolumePercent;
        }

        public void ApplyToModel(AppSettings settings)
        {
            settings.General.StartWithWindows = StartWithWindows;
            settings.General.StartMinimized = StartMinimized;
            settings.General.Theme = Theme;
            settings.General.Language = Language;
            settings.Osd.Position = OsdPosition;
            settings.General.VolumeStepPercent = VolumeStepPercent;
            settings.General.AutoCheckUpdates = AutoCheckUpdates;
            settings.General.EnableDynamicTrayIcon = EnableDynamicTrayIcon;
            settings.General.ShowMicMuteBadgeOnTray = ShowMicMuteBadgeOnTray;
            settings.General.EnableFluentAudioGlow = EnableFluentAudioGlow;
            settings.General.PauseGlowOnBatterySaver = PauseGlowOnBatterySaver;
            settings.General.IsFlyoutCompactMode = IsFlyoutCompactMode;
            settings.General.EnableSpatialAudioToggle = EnableSpatialAudioToggle;
            settings.General.NightMode.Enabled = NightModeEnabled;
            settings.General.NightMode.StartHour = NightModeStartHour;
            settings.General.NightMode.EndHour = NightModeEndHour;
            settings.General.NightMode.NightMaxVolumePercent = NightModeMaxVolumePercent;
            settings.Osd.Enabled = OsdEnabled;
            settings.Osd.DurationMs = OsdDurationMs;
            settings.Hotkeys.FocusedAppVolumeScroll.SuppressAltMenuBar = SuppressAltMenu;
        }
    }

    public class KeyRecorderViewModel : ViewModelBase
    {
        private readonly Func<IEnumerable<HotkeyBinding>> _getAllActiveBindings;
        private readonly Action<HotkeyBinding?> _onBindingCommitted;

        private bool _isRecording;
        private string _displayString;
        private string? _conflictWarning;
        private HotkeyBinding? _currentBinding;
        private readonly List<string> _pressedModifiers = [];

        public bool IsRecording
        {
            get => _isRecording;
            private set
            {
                if (SetProperty(ref _isRecording, value))
                {
                    OnPropertyChanged(nameof(StatusPrompt));
                }
            }
        }

        public string DisplayString
        {
            get => _displayString;
            private set => SetProperty(ref _displayString, value);
        }

        public string? ConflictWarning
        {
            get => _conflictWarning;
            private set
            {
                if (SetProperty(ref _conflictWarning, value))
                {
                    OnPropertyChanged(nameof(HasConflict));
                }
            }
        }

        public bool HasConflict => !string.IsNullOrEmpty(ConflictWarning);

        public string StatusPrompt => IsRecording ? Loc.Get("Hotkey_RecordingPrompt") : DisplayString;

        public HotkeyBinding? CurrentBinding
        {
            get => _currentBinding;
            set
            {
                if (SetProperty(ref _currentBinding, value))
                {
                    _displayString = value != null ? value.ToString() : Loc.Get("Hotkey_NotAssigned");
                    OnPropertyChanged(nameof(DisplayString));
                    OnPropertyChanged(nameof(StatusPrompt));
                    _onBindingCommitted?.Invoke(value);
                }
            }
        }

        public ICommand StartRecordingCommand { get; }
        public ICommand ClearCommand { get; }
        public ICommand CancelRecordingCommand { get; }

        public KeyRecorderViewModel(
            HotkeyBinding? initialBinding,
            Func<IEnumerable<HotkeyBinding>> getAllActiveBindings,
            Action<HotkeyBinding?> onBindingCommitted)
        {
            _currentBinding = initialBinding;
            _getAllActiveBindings = getAllActiveBindings;
            _onBindingCommitted = onBindingCommitted;
            _displayString = initialBinding != null ? initialBinding.ToString() : Loc.Get("Hotkey_NotAssigned");

            StartRecordingCommand = new RelayCommand(StartRecording);
            ClearCommand = new RelayCommand(Clear);
            CancelRecordingCommand = new RelayCommand(CancelRecording);
        }

        public void StartRecording()
        {
            IsRecording = true;
            _pressedModifiers.Clear();
            ConflictWarning = null;
        }

        public void PressModifier(string modifier)
        {
            if (!IsRecording) return;
            if (!_pressedModifiers.Contains(modifier, StringComparer.OrdinalIgnoreCase))
            {
                _pressedModifiers.Add(modifier);
            }
        }

        public void PressKey(string key)
        {
            if (!IsRecording) return;

            if (string.Equals(key, "Escape", StringComparison.OrdinalIgnoreCase))
            {
                CancelRecording();
                return;
            }

            var candidate = new HotkeyBinding(_pressedModifiers.ToList(), key, true);
            IsRecording = false;

            // Validate modifiers
            if (!HotkeyHelper.ValidateModifiers(key, _pressedModifiers, true, out var valError))
            {
                ConflictWarning = valError;
                _currentBinding = candidate;
                DisplayString = candidate.ToString();
                _onBindingCommitted(candidate);
                return;
            }

            // Conflict check
            if (HotkeyHelper.CheckConflict(candidate, _getAllActiveBindings(), out var conflictMsg))
            {
                ConflictWarning = conflictMsg;
            }
            else
            {
                ConflictWarning = null;
            }

            _currentBinding = candidate;
            DisplayString = candidate.ToString();
            _onBindingCommitted(candidate);
        }

        public void Clear()
        {
            _currentBinding = null;
            DisplayString = Loc.Get("Hotkey_NotAssigned");
            ConflictWarning = null;
            IsRecording = false;
            _onBindingCommitted(null);
        }

        public void CancelRecording()
        {
            IsRecording = false;
            _pressedModifiers.Clear();
            ConflictWarning = null;
        }
    }

    public class ProfileHotkeyItemViewModel : ViewModelBase
    {
        public string ProfileId { get; }
        public string ProfileName { get; }
        public KeyRecorderViewModel KeyRecorder { get; }

        public ProfileHotkeyItemViewModel(AudioProfile profile, Func<IEnumerable<HotkeyBinding>> getAllBindings, Action onProfileHotkeyChanged)
        {
            ProfileId = profile.Id;
            ProfileName = profile.Name;
            KeyRecorder = new KeyRecorderViewModel(profile.Hotkey, getAllBindings, binding =>
            {
                profile.Hotkey = binding;
                onProfileHotkeyChanged();
            });
        }
    }

    public class HotkeysTabViewModel : ViewModelBase
    {
        private readonly AppSettings _settings;
        private readonly IProfileManager _profileManager;
        private readonly Action _onChangedCallback;

        public KeyRecorderViewModel FlyoutRecorder { get; }
        public KeyRecorderViewModel CyclePlaybackRecorder { get; }
        public KeyRecorderViewModel CycleCaptureRecorder { get; }
        public KeyRecorderViewModel MicMuteRecorder { get; }
        public KeyRecorderViewModel SwapPlaybackRecorder { get; }
        public KeyRecorderViewModel FocusModeRecorder { get; }
        public KeyRecorderViewModel CommandPaletteRecorder { get; }
        public KeyRecorderViewModel RadialWheelRecorder { get; }
        public KeyRecorderViewModel GameChatRecorder { get; }
        public KeyRecorderViewModel IslandSwitchRecorder { get; }

        public ObservableCollection<ProfileHotkeyItemViewModel> ProfileHotkeys { get; } = [];

        public HotkeysTabViewModel(AppSettings settings, IProfileManager profileManager, Action onChangedCallback)
        {
            _settings = settings;
            _profileManager = profileManager;
            _onChangedCallback = onChangedCallback;

            FlyoutRecorder = new KeyRecorderViewModel(settings.Hotkeys.OpenFlyout, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.OpenFlyout = b;
                _onChangedCallback();
            });

            CyclePlaybackRecorder = new KeyRecorderViewModel(settings.Hotkeys.CyclePlaybackDevice, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.CyclePlaybackDevice = b;
                _onChangedCallback();
            });

            CycleCaptureRecorder = new KeyRecorderViewModel(settings.Hotkeys.CycleCaptureDevice, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.CycleCaptureDevice = b;
                _onChangedCallback();
            });

            MicMuteRecorder = new KeyRecorderViewModel(settings.Hotkeys.ToggleMicMute, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.ToggleMicMute = b;
                _onChangedCallback();
            });

            SwapPlaybackRecorder = new KeyRecorderViewModel(settings.Hotkeys.SwapPreviousPlayback, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.SwapPreviousPlayback = b;
                _onChangedCallback();
            });

            FocusModeRecorder = new KeyRecorderViewModel(settings.Hotkeys.FocusMode, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.FocusMode = b;
                _onChangedCallback();
            });

            CommandPaletteRecorder = new KeyRecorderViewModel(settings.Hotkeys.CommandPalette, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.CommandPalette = b;
                _onChangedCallback();
            });

            RadialWheelRecorder = new KeyRecorderViewModel(settings.Hotkeys.RadialWheel, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.RadialWheel = b;
                _onChangedCallback();
            });

            GameChatRecorder = new KeyRecorderViewModel(settings.Hotkeys.GameChatPriority, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.GameChatPriority = b;
                _onChangedCallback();
            });

            IslandSwitchRecorder = new KeyRecorderViewModel(settings.Hotkeys.IslandQuickSwitch, GetAllActiveBindings, b =>
            {
                if (b != null) settings.Hotkeys.IslandQuickSwitch = b;
                _onChangedCallback();
            });

            RefreshProfileHotkeys();
        }

        public void RefreshProfileHotkeys()
        {
            ProfileHotkeys.Clear();
            foreach (var p in _profileManager.Profiles)
            {
                ProfileHotkeys.Add(new ProfileHotkeyItemViewModel(p, GetAllActiveBindings, _onChangedCallback));
            }
        }

        public IEnumerable<HotkeyBinding> ActiveBindings => GetAllActiveBindings();

        public IEnumerable<HotkeyBinding> GetAllActiveBindings()
        {
            var list = new List<HotkeyBinding>();
            if (_settings.Hotkeys.OpenFlyout != null) list.Add(_settings.Hotkeys.OpenFlyout);
            if (_settings.Hotkeys.CyclePlaybackDevice != null) list.Add(_settings.Hotkeys.CyclePlaybackDevice);
            if (_settings.Hotkeys.CycleCaptureDevice != null) list.Add(_settings.Hotkeys.CycleCaptureDevice);
            if (_settings.Hotkeys.ToggleMicMute != null) list.Add(_settings.Hotkeys.ToggleMicMute);
            if (_settings.Hotkeys.SwapPreviousPlayback != null) list.Add(_settings.Hotkeys.SwapPreviousPlayback);
            if (_settings.Hotkeys.FocusMode != null) list.Add(_settings.Hotkeys.FocusMode);
            if (_settings.Hotkeys.CommandPalette != null) list.Add(_settings.Hotkeys.CommandPalette);
            if (_settings.Hotkeys.RadialWheel != null) list.Add(_settings.Hotkeys.RadialWheel);
            if (_settings.Hotkeys.GameChatPriority != null) list.Add(_settings.Hotkeys.GameChatPriority);
            if (_settings.Hotkeys.IslandQuickSwitch != null) list.Add(_settings.Hotkeys.IslandQuickSwitch);

            foreach (var p in _profileManager.Profiles)
            {
                if (p.Hotkey != null) list.Add(p.Hotkey);
            }

            return list;
        }

        public void ApplyToModel(AppSettings settings)
        {
            if (FlyoutRecorder.CurrentBinding != null) settings.Hotkeys.OpenFlyout = FlyoutRecorder.CurrentBinding;
            if (CyclePlaybackRecorder.CurrentBinding != null) settings.Hotkeys.CyclePlaybackDevice = CyclePlaybackRecorder.CurrentBinding;
            if (CycleCaptureRecorder.CurrentBinding != null) settings.Hotkeys.CycleCaptureDevice = CycleCaptureRecorder.CurrentBinding;
            if (MicMuteRecorder.CurrentBinding != null) settings.Hotkeys.ToggleMicMute = MicMuteRecorder.CurrentBinding;
            if (SwapPlaybackRecorder.CurrentBinding != null) settings.Hotkeys.SwapPreviousPlayback = SwapPlaybackRecorder.CurrentBinding;
            if (FocusModeRecorder.CurrentBinding != null) settings.Hotkeys.FocusMode = FocusModeRecorder.CurrentBinding;
            if (CommandPaletteRecorder.CurrentBinding != null) settings.Hotkeys.CommandPalette = CommandPaletteRecorder.CurrentBinding;
            if (RadialWheelRecorder.CurrentBinding != null) settings.Hotkeys.RadialWheel = RadialWheelRecorder.CurrentBinding;
            if (GameChatRecorder.CurrentBinding != null) settings.Hotkeys.GameChatPriority = GameChatRecorder.CurrentBinding;
            if (IslandSwitchRecorder.CurrentBinding != null) settings.Hotkeys.IslandQuickSwitch = IslandSwitchRecorder.CurrentBinding;
        }
    }

    public class DeviceItemViewModel : ViewModelBase
    {
        private readonly DevicesSettings _devicesSettings;
        private readonly Action _onChangedCallback;

        private string _customAlias;
        private string _customIcon;
        private bool _isHidden;
        private bool _preventAutoHijack;

        public string Id { get; }
        public string HardwareName { get; }
        public EDataFlow DataFlow { get; }
        public bool IsPlayback => DataFlow == EDataFlow.eRender;
        public bool IsCapture => DataFlow == EDataFlow.eCapture;
        public bool IsDefault { get; }
        public bool IsControllerAudio { get; }

        public const string AutoIcon = "Auto";

        public IReadOnlyList<string> AvailableIcons { get; } =
            [AutoIcon, "Headset", "Speakers", "Monitor", "TV", "Headphones", "Mic", "Studio Mic"];

        public string CustomAlias
        {
            get => _customAlias;
            set
            {
                if (SetProperty(ref _customAlias, value))
                {
                    OnPropertyChanged(nameof(EffectiveDisplayName));
                    UpdateMetadata();
                    _onChangedCallback();
                }
            }
        }

        public string EffectiveDisplayName => !string.IsNullOrWhiteSpace(CustomAlias) ? CustomAlias : HardwareName;

        public string CustomIcon
        {
            get => _customIcon;
            set
            {
                if (SetProperty(ref _customIcon, value))
                {
                    UpdateMetadata();
                    _onChangedCallback();
                }
            }
        }

        public bool IsHidden
        {
            get => _isHidden;
            set
            {
                if (SetProperty(ref _isHidden, value))
                {
                    if (value && !_devicesSettings.HiddenDeviceIds.Contains(Id))
                    {
                        _devicesSettings.HiddenDeviceIds.Add(Id);
                    }
                    else if (!value)
                    {
                        _devicesSettings.HiddenDeviceIds.Remove(Id);
                    }
                    _onChangedCallback();
                }
            }
        }

        public bool PreventAutoHijack
        {
            get => _preventAutoHijack;
            set
            {
                if (SetProperty(ref _preventAutoHijack, value))
                {
                    UpdateMetadata();
                    _onChangedCallback();
                }
            }
        }

        private int _maxVolumePercent = 100;

        /// <summary>Pro: maximum volume of this playback device in percent; 100 = no limit.</summary>
        public int MaxVolumePercent
        {
            get => _maxVolumePercent;
            set
            {
                int v = Math.Clamp(value, 10, 100);
                if (!SetProperty(ref _maxVolumePercent, v)) return;
                OnPropertyChanged(nameof(MaxVolumeText));
                // Copy-on-write: the limiter reads this dictionary from audio callback threads.
                var copy = new Dictionary<string, int>(_devicesSettings.DeviceVolumeCaps);
                if (v >= 100) copy.Remove(Id); else copy[Id] = v;
                _devicesSettings.DeviceVolumeCaps = copy;
                _onChangedCallback();
            }
        }

        public string MaxVolumeText => _maxVolumePercent >= 100 ? Loc.Get("Settings_NoLimit") : $"{_maxVolumePercent}%";

        private readonly Action? _onPinChanged;

        /// <summary>Pro: Windows or a driver changing the default output is undone by switching back to this device.</summary>
        public bool IsPinnedDefault
        {
            get => string.Equals(IsPlayback ? _devicesSettings.PinnedPlaybackDeviceId : _devicesSettings.PinnedCaptureDeviceId, Id, StringComparison.OrdinalIgnoreCase);
            set
            {
                if (IsPinnedDefault == value) return;
                string? pinned = value ? Id : null;
                if (IsPlayback) _devicesSettings.PinnedPlaybackDeviceId = pinned; else _devicesSettings.PinnedCaptureDeviceId = pinned;
                OnPropertyChanged();
                _onChangedCallback();
                _onPinChanged?.Invoke();   // only one device can be the home device: the other rows uncheck
            }
        }

        public void RefreshPinState() => OnPropertyChanged(nameof(IsPinnedDefault));

        public DeviceItemViewModel(
            AudioDeviceInfo info,
            DevicesSettings devicesSettings,
            Action onChangedCallback,
            Action? onPinChanged = null)
        {
            _devicesSettings = devicesSettings;
            _onChangedCallback = onChangedCallback;
            _onPinChanged = onPinChanged;

            Id = info.Id;
            HardwareName = info.Name;
            DataFlow = info.DataFlow;
            IsDefault = info.IsDefaultConsole || info.IsDefaultCommunications;

            devicesSettings.DeviceMetadata.TryGetValue(Id, out var meta);
            _customAlias = meta?.CustomAlias ?? "";
            // No stored icon = "Auto": the flyout picks headset/TV/speaker from the device itself.
            _customIcon = string.IsNullOrWhiteSpace(meta?.CustomIcon) ? AutoIcon : meta.CustomIcon;
            _isHidden = devicesSettings.HiddenDeviceIds.Contains(Id);
            _preventAutoHijack = meta?.PreventAutoHijack ?? false;
            _maxVolumePercent = devicesSettings.DeviceVolumeCaps.TryGetValue(Id, out int cap) ? Math.Clamp(cap, 10, 100) : 100;

            IsControllerAudio = DevicesTabViewModel.IsControllerAudioEndpoint(Id, HardwareName);
        }

        private void UpdateMetadata()
        {
            if (!_devicesSettings.DeviceMetadata.TryGetValue(Id, out var meta))
            {
                meta = new DeviceMetadata();
                _devicesSettings.DeviceMetadata[Id] = meta;
            }
            meta.CustomAlias = _customAlias;
            // Saving must not freeze an explicit icon onto devices the user never customized.
            meta.CustomIcon = _customIcon == AutoIcon ? "" : _customIcon;
            meta.PreventAutoHijack = _preventAutoHijack;
        }
    }

    /// <summary>Pro extras that apply immediately (no Save button): Dynamic Island, pause on disconnect, mic level lock.</summary>
    public class ProExtrasViewModel : ViewModelBase
    {
        private readonly AppSettings _settings;
        private readonly Action _onChangedCallback;

        public ProExtrasViewModel(AppSettings settings, Action onChangedCallback)
        {
            _settings = settings;
            _onChangedCallback = onChangedCallback;
        }

        public bool IslandEnabled
        {
            get => _settings.DynamicIsland.Enabled;
            set
            {
                if (_settings.DynamicIsland.Enabled == value) return;
                _settings.DynamicIsland.Enabled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsClassicOsdActive));
                _onChangedCallback();
            }
        }

        public bool IsClassicOsdActive => !_settings.DynamicIsland.Enabled;

        public bool IslandShowNowPlaying
        {
            get => _settings.DynamicIsland.ShowNowPlaying;
            set { if (_settings.DynamicIsland.ShowNowPlaying == value) return; _settings.DynamicIsland.ShowNowPlaying = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        /// <summary>Alt + mouse wheel changes the volume of the app in front. Off = the mouse hook is removed.</summary>
        public bool AltScrollVolumeEnabled
        {
            get => _settings.Hotkeys.FocusedAppVolumeScroll.Enabled;
            set { if (_settings.Hotkeys.FocusedAppVolumeScroll.Enabled == value) return; _settings.Hotkeys.FocusedAppVolumeScroll.Enabled = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        /// <summary>What a double-click on the tray icon does (see TrayDoubleClickAction).</summary>
        public string TrayDoubleClickAction
        {
            get => QuickAudioSwitcher.Core.Services.TrayDoubleClickAction.Normalize(_settings.General.TrayDoubleClickAction);
            set
            {
                string v = QuickAudioSwitcher.Core.Services.TrayDoubleClickAction.Normalize(value);
                if (_settings.General.TrayDoubleClickAction == v) return;
                _settings.General.TrayDoubleClickAction = v;
                OnPropertyChanged();
                _onChangedCallback();
            }
        }

        public double IslandNoticeSeconds
        {
            get => _settings.DynamicIsland.NoticeSeconds;
            set
            {
                double rounded = Math.Round(value, 1);
                if (Math.Abs(_settings.DynamicIsland.NoticeSeconds - rounded) < 0.001) return;
                _settings.DynamicIsland.NoticeSeconds = rounded;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IslandNoticeSecondsText));
                _onChangedCallback();
            }
        }

        public string IslandNoticeSecondsText => $"{_settings.DynamicIsland.NoticeSeconds:0.#} s";

        public bool IslandNoticeDeviceChange
        {
            get => _settings.DynamicIsland.NoticeDeviceChange;
            set { if (_settings.DynamicIsland.NoticeDeviceChange == value) return; _settings.DynamicIsland.NoticeDeviceChange = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool IslandNoticePlugUnplug
        {
            get => _settings.DynamicIsland.NoticePlugUnplug;
            set { if (_settings.DynamicIsland.NoticePlugUnplug == value) return; _settings.DynamicIsland.NoticePlugUnplug = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool IslandShowLevelMeter
        {
            get => _settings.DynamicIsland.ShowLevelMeter;
            set { if (_settings.DynamicIsland.ShowLevelMeter == value) return; _settings.DynamicIsland.ShowLevelMeter = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool IslandShowRest
        {
            get => _settings.DynamicIsland.ShowRest;
            set { if (_settings.DynamicIsland.ShowRest == value) return; _settings.DynamicIsland.ShowRest = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        /// <summary>True: the island follows the screen the pointer is on; false: always the main screen.</summary>
        public bool IslandOnCursorScreen
        {
            get => QuickAudioSwitcher.Core.Services.IslandScreenMode.Normalize(_settings.DynamicIsland.ScreenMode) == QuickAudioSwitcher.Core.Services.IslandScreenMode.Cursor;
            set
            {
                string v = value ? QuickAudioSwitcher.Core.Services.IslandScreenMode.Cursor : QuickAudioSwitcher.Core.Services.IslandScreenMode.Primary;
                if (_settings.DynamicIsland.ScreenMode == v) return;
                _settings.DynamicIsland.ScreenMode = v;
                OnPropertyChanged();
                _onChangedCallback();
            }
        }

        public bool IslandShowMicInUse
        {
            get => _settings.DynamicIsland.ShowMicInUse;
            set { if (_settings.DynamicIsland.ShowMicInUse == value) return; _settings.DynamicIsland.ShowMicInUse = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool IslandUseEdgeNotchStyle
        {
            get => _settings.DynamicIsland.UseEdgeNotchStyle;
            set { if (_settings.DynamicIsland.UseEdgeNotchStyle == value) return; _settings.DynamicIsland.UseEdgeNotchStyle = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool IslandOpenOnHover
        {
            get => _settings.DynamicIsland.OpenOnHover;
            set { if (_settings.DynamicIsland.OpenOnHover == value) return; _settings.DynamicIsland.OpenOnHover = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public IReadOnlyList<string> AvailableIslandAccentThemes { get; } =
            QuickAudioSwitcher.Services.IslandThemeEngine.ThemeKeys;

        public string IslandAccentTheme
        {
            get => NormalizeAccentTheme(_settings.DynamicIsland.AccentTheme);
            set
            {
                string normalized = NormalizeAccentTheme(value);
                if (string.Equals(_settings.DynamicIsland.AccentTheme, normalized, StringComparison.Ordinal)) return;
                _settings.DynamicIsland.AccentTheme = normalized;
                OnPropertyChanged();
                _onChangedCallback();
            }
        }

        private static string NormalizeAccentTheme(string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                foreach (var key in QuickAudioSwitcher.Services.IslandThemeEngine.ThemeKeys)
                {
                    if (string.Equals(key, value, StringComparison.OrdinalIgnoreCase))
                        return key;
                }
            }
            return "ObsidianBlue";
        }

        public bool SideEdgeNotchEnabled
        {
            get => _settings.DynamicIsland.SideEdgeNotchEnabled;
            set { if (_settings.DynamicIsland.SideEdgeNotchEnabled == value) return; _settings.DynamicIsland.SideEdgeNotchEnabled = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public string SideEdgePosition
        {
            get => string.Equals(_settings.DynamicIsland.SideEdgePosition, "Right", StringComparison.OrdinalIgnoreCase) ? "Right" : "Left";
            set
            {
                string normalized = string.Equals(value, "Right", StringComparison.OrdinalIgnoreCase) ? "Right" : "Left";
                if (string.Equals(_settings.DynamicIsland.SideEdgePosition, normalized, StringComparison.Ordinal)) return;
                _settings.DynamicIsland.SideEdgePosition = normalized;
                OnPropertyChanged();
                _onChangedCallback();
            }
        }

        public bool StreamerGlassHudEnabled
        {
            get => _settings.DynamicIsland.StreamerGlassHudEnabled;
            set { if (_settings.DynamicIsland.StreamerGlassHudEnabled == value) return; _settings.DynamicIsland.StreamerGlassHudEnabled = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool StreamerHudClickThrough
        {
            get => _settings.DynamicIsland.StreamerHudClickThrough;
            set { if (_settings.DynamicIsland.StreamerHudClickThrough == value) return; _settings.DynamicIsland.StreamerHudClickThrough = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool TaskbarSpectrumDockEnabled
        {
            get => _settings.DynamicIsland.TaskbarSpectrumDockEnabled;
            set { if (_settings.DynamicIsland.TaskbarSpectrumDockEnabled == value) return; _settings.DynamicIsland.TaskbarSpectrumDockEnabled = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool RoundedScreenCornersEnabled
        {
            get => _settings.DynamicIsland.RoundedScreenCornersEnabled;
            set { if (_settings.DynamicIsland.RoundedScreenCornersEnabled == value) return; _settings.DynamicIsland.RoundedScreenCornersEnabled = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool KeepCommunicationsLinked
        {
            get => _settings.Devices.KeepCommunicationsLinked;
            set { if (_settings.Devices.KeepCommunicationsLinked == value) return; _settings.Devices.KeepCommunicationsLinked = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool PauseMediaOnOutputDisconnect
        {
            get => _settings.Devices.PauseMediaOnOutputDisconnect;
            set { if (_settings.Devices.PauseMediaOnOutputDisconnect == value) return; _settings.Devices.PauseMediaOnOutputDisconnect = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool AutoPauseMusicOnCall
        {
            get => _settings.Devices.AutoPauseMusicOnCall;
            set { if (_settings.Devices.AutoPauseMusicOnCall == value) return; _settings.Devices.AutoPauseMusicOnCall = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool AutoResumeMusicAfterCall
        {
            get => _settings.Devices.AutoResumeMusicAfterCall;
            set { if (_settings.Devices.AutoResumeMusicAfterCall == value) return; _settings.Devices.AutoResumeMusicAfterCall = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool BluetoothLowBatteryAlertEnabled
        {
            get => _settings.Devices.BluetoothLowBatteryAlertEnabled;
            set { if (_settings.Devices.BluetoothLowBatteryAlertEnabled == value) return; _settings.Devices.BluetoothLowBatteryAlertEnabled = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool SafeTransitionEnabled
        {
            get => _settings.Devices.SafeTransitionEnabled;
            set { if (_settings.Devices.SafeTransitionEnabled == value) return; _settings.Devices.SafeTransitionEnabled = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool RememberVolumeOnReconnect
        {
            get => _settings.Devices.RememberVolumeOnReconnect;
            set { if (_settings.Devices.RememberVolumeOnReconnect == value) return; _settings.Devices.RememberVolumeOnReconnect = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public bool MicLockEnabled
        {
            get => _settings.Devices.MicLockEnabled;
            set { if (_settings.Devices.MicLockEnabled == value) return; _settings.Devices.MicLockEnabled = value; OnPropertyChanged(); _onChangedCallback(); }
        }

        public int MicLockLevelPercent
        {
            get => Math.Clamp(_settings.Devices.MicLockLevelPercent, 1, 100);
            set
            {
                int clamped = Math.Clamp(value, 1, 100);
                if (_settings.Devices.MicLockLevelPercent == clamped) return;
                _settings.Devices.MicLockLevelPercent = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(MicLockLevelText));
                _onChangedCallback();
            }
        }

        public string MicLockLevelText => $"{MicLockLevelPercent}%";

        public void Refresh() => OnPropertyChanged(string.Empty);
    }

    public class DevicesTabViewModel : ViewModelBase
    {
        private static readonly string[] ControllerSignatures =
        [
            "054C", // Sony DualSense
            "045E", // Microsoft Xbox Controller
            "DualSense",
            "Wireless Controller",
            "Xbox Controller",
            "USB Audio Device"
        ];

        public static bool IsControllerAudioEndpoint(string deviceId, string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceId) && string.IsNullOrWhiteSpace(deviceName))
                return false;

            return ControllerSignatures.Any(sig =>
                deviceId.Contains(sig, StringComparison.OrdinalIgnoreCase) ||
                deviceName.Contains(sig, StringComparison.OrdinalIgnoreCase));
        }

        private readonly AppSettings _settings;
        private readonly IAudioDeviceService _deviceService;
        private readonly Action _onChangedCallback;

        private bool _globalPreventAutoHijack;
        private bool _enableBluetoothHfpMitigation;
        private bool _showHiddenDevices;

        public ObservableCollection<DeviceItemViewModel> RenderDevices { get; } = [];
        public ObservableCollection<DeviceItemViewModel> CaptureDevices { get; } = [];

        public bool AutoSwitchOnConnect
        {
            get => _settings.Devices.AutoSwitchOnConnect;
            set
            {
                if (_settings.Devices.AutoSwitchOnConnect == value) return;
                _settings.Devices.AutoSwitchOnConnect = value;
                OnPropertyChanged();
                _onChangedCallback();
            }
        }

        public bool GlobalPreventAutoHijack
        {
            get => _globalPreventAutoHijack;
            set
            {
                if (SetProperty(ref _globalPreventAutoHijack, value))
                {
                    _settings.General.PreventAutoHijack = value;
                    _onChangedCallback();
                }
            }
        }

        public bool EnableBluetoothHfpMitigation
        {
            get => _enableBluetoothHfpMitigation;
            set
            {
                if (SetProperty(ref _enableBluetoothHfpMitigation, value))
                {
                    _settings.General.EnableBluetoothHfpMitigation = value;
                    _onChangedCallback();
                }
            }
        }

        public bool ShowHiddenDevices
        {
            get => _showHiddenDevices;
            set
            {
                if (SetProperty(ref _showHiddenDevices, value))
                {
                    RefreshDevices();
                }
            }
        }

        public DevicesTabViewModel(AppSettings settings, IAudioDeviceService deviceService, Action onChangedCallback)
        {
            _settings = settings;
            _deviceService = deviceService;
            _onChangedCallback = onChangedCallback;
            _globalPreventAutoHijack = settings.General.PreventAutoHijack;
            _enableBluetoothHfpMitigation = settings.General.EnableBluetoothHfpMitigation;

            RefreshDevices();
        }

        public void RefreshDevices()
        {
            RenderDevices.Clear();
            CaptureDevices.Clear();

            var renders = _deviceService.GetActiveDevices(EDataFlow.eRender);
            foreach (var r in renders)
            {
                if (!_showHiddenDevices && _settings.Devices.HiddenDeviceIds.Contains(r.Id))
                    continue;

                RenderDevices.Add(new DeviceItemViewModel(r, _settings.Devices, _onChangedCallback, RefreshPinStates));
            }

            var captures = _deviceService.GetActiveDevices(EDataFlow.eCapture);
            foreach (var c in captures)
            {
                if (!_showHiddenDevices && _settings.Devices.HiddenDeviceIds.Contains(c.Id))
                    continue;

                CaptureDevices.Add(new DeviceItemViewModel(c, _settings.Devices, _onChangedCallback, RefreshPinStates));
            }
        }

        private void RefreshPinStates()
        {
            foreach (var device in RenderDevices) device.RefreshPinState();
            foreach (var device in CaptureDevices) device.RefreshPinState();
        }

        public void ApplyToModel(AppSettings settings)
        {
            settings.General.PreventAutoHijack = GlobalPreventAutoHijack;
            settings.General.EnableBluetoothHfpMitigation = EnableBluetoothHfpMitigation;
        }
    }

    public class ProfileItemViewModel : ViewModelBase
    {
        public AudioProfile Model { get; }

        public string Id => Model.Id;
        public string Name => Model.Name;
        public string Description => string.IsNullOrWhiteSpace(Model.Description) ? Loc.Get("SettingsVm_ProfileDescriptionDefault") : Model.Description;
        public string Icon => Model.Icon;
        public int DefaultOutputVolume => Model.DefaultOutputVolume;
        public int DefaultMicVolume => Model.DefaultMicVolume;
        public string RenderDeviceName { get; set; } = Loc.Get("Common_SystemDefault");
        public string CaptureDeviceName { get; set; } = Loc.Get("Common_SystemDefault");

        private bool _isActive;
        public bool IsActive
        {
            get => _isActive;
            set
            {
                if (SetProperty(ref _isActive, value))
                {
                    OnPropertyChanged(nameof(ActiveBadgeVisibility));
                    OnPropertyChanged(nameof(ActivateButtonVisibility));
                }
            }
        }

        public string ActiveBadgeVisibility => IsActive ? "Visible" : "Collapsed";

        /// <summary>The active profile shows the "Active" badge instead of an "Activate" button.</summary>
        public string ActivateButtonVisibility => IsActive ? "Collapsed" : "Visible";

        public ProfileItemViewModel(AudioProfile model, bool isActive)
        {
            Model = model;
            _isActive = isActive;
        }
    }

    public class RuleItemViewModel : ViewModelBase
    {
        public AutoSwitchRule Model { get; }

        public string Id => Model.Id;
        public string Name => Model.Name;
        public int Priority => Model.Priority;
        public string PriorityText => Loc.Format("SettingsVm_Priority", Priority);
        public string TriggerDescription { get; set; } = "";
        public string ActionDescription { get; set; } = "";

        public bool IsEnabled
        {
            get => Model.IsEnabled;
            set
            {
                if (Model.IsEnabled != value)
                {
                    Model.IsEnabled = value;
                    OnPropertyChanged();
                }
            }
        }

        public RuleItemViewModel(AutoSwitchRule model)
        {
            Model = model;
        }
    }

    public class ProfileEditorViewModel : ViewModelBase
    {
        private string _name = "";
        private string _icon = "Headset";
        private string _renderDeviceId = "";
        private string _captureDeviceId = "";
        private int _defaultOutputVolume = 70;
        private int _defaultMicVolume = 90;
        private bool _forceMicUnmute = true;
        private string? _errorMessage;

        public IReadOnlyList<string> AvailableIcons { get; } =
            ["Headset", "Speakers", "Monitor", "TV", "Headphones", "Mic", "Studio Mic"];

        public ObservableCollection<AudioDeviceInfo> AvailableRenderDevices { get; } = [];
        public ObservableCollection<AudioDeviceInfo> AvailableCaptureDevices { get; } = [];
        public string FallbackRenderDeviceId { get; set; } = "";
        public string FallbackCaptureDeviceId { get; set; } = "";
        public ObservableCollection<AppVolumeOverrideItemViewModel> AppVolumeOverrides { get; } = [];

        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        public string Icon
        {
            get => _icon;
            set => SetProperty(ref _icon, value);
        }

        public string RenderDeviceId
        {
            get => _renderDeviceId;
            set => SetProperty(ref _renderDeviceId, value);
        }

        public string CaptureDeviceId
        {
            get => _captureDeviceId;
            set => SetProperty(ref _captureDeviceId, value);
        }

        public int DefaultOutputVolume
        {
            get => _defaultOutputVolume;
            set => SetProperty(ref _defaultOutputVolume, Math.Clamp(value, 0, 100));
        }

        public int DefaultMicVolume
        {
            get => _defaultMicVolume;
            set => SetProperty(ref _defaultMicVolume, Math.Clamp(value, 0, 100));
        }

        public bool ForceMicUnmute
        {
            get => _forceMicUnmute;
            set => SetProperty(ref _forceMicUnmute, value);
        }

        public string? ErrorMessage
        {
            get => _errorMessage;
            set => SetProperty(ref _errorMessage, value);
        }

        public ICommand AddAppOverrideCommand { get; }
        public ICommand RemoveAppOverrideCommand { get; }

        public ProfileEditorViewModel(IAudioDeviceService deviceService)
        {
            foreach (var dev in deviceService.GetActiveDevices(EDataFlow.eRender))
                AvailableRenderDevices.Add(dev);

            foreach (var dev in deviceService.GetActiveDevices(EDataFlow.eCapture))
                AvailableCaptureDevices.Add(dev);

            AddAppOverrideCommand = new RelayCommand(() =>
            {
                AppVolumeOverrides.Add(new AppVolumeOverrideItemViewModel("newapp.exe", 50, false));
            });

            RemoveAppOverrideCommand = new RelayCommand(param =>
            {
                if (param is AppVolumeOverrideItemViewModel item)
                    AppVolumeOverrides.Remove(item);
            });
        }

        public void LoadFromModel(AudioProfile profile)
        {
            Name = profile.Name;
            Icon = string.IsNullOrWhiteSpace(profile.Icon) ? "Headset" : profile.Icon;
            RenderDeviceId = profile.DefaultRenderDeviceId;
            CaptureDeviceId = profile.DefaultCaptureDeviceId;
            FallbackRenderDeviceId = profile.FallbackRenderDeviceId;
            FallbackCaptureDeviceId = profile.FallbackCaptureDeviceId;
            OnPropertyChanged(nameof(FallbackRenderDeviceId));
            OnPropertyChanged(nameof(FallbackCaptureDeviceId));
            DefaultOutputVolume = profile.DefaultOutputVolume;
            DefaultMicVolume = profile.DefaultMicVolume;
            ForceMicUnmute = profile.ForceMicUnmute;

            AppVolumeOverrides.Clear();
            foreach (var proc in profile.AppVolumeOverrides.Keys.Union(profile.AppRoutingOverrides.Keys, StringComparer.OrdinalIgnoreCase))
            {
                bool muted = profile.AppMuteOverrides.GetValueOrDefault(proc, false);
                AppVolumeOverrides.Add(new AppVolumeOverrideItemViewModel(proc,
                    profile.AppVolumeOverrides.GetValueOrDefault(proc, 100), muted)
                {
                    OutputDeviceId = profile.AppRoutingOverrides.GetValueOrDefault(proc, "")
                });
            }
        }

        public bool Validate(out string? error)
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                error = Loc.Get("SettingsVm_ErrProfileName");
                ErrorMessage = error;
                return false;
            }

            if (string.IsNullOrWhiteSpace(RenderDeviceId))
            {
                error = Loc.Get("SettingsVm_ErrPlayback");
                ErrorMessage = error;
                return false;
            }

            error = null;
            ErrorMessage = null;
            return true;
        }

        public void SaveToModel(AudioProfile profile)
        {
            profile.Name = Name.Trim();
            profile.Icon = Icon;
            profile.DefaultRenderDeviceId = RenderDeviceId;
            profile.DefaultCaptureDeviceId = CaptureDeviceId;
            profile.FallbackRenderDeviceId = FallbackRenderDeviceId ?? "";
            profile.FallbackCaptureDeviceId = FallbackCaptureDeviceId ?? "";
            profile.DefaultOutputVolume = DefaultOutputVolume;
            profile.DefaultMicVolume = DefaultMicVolume;
            profile.ForceMicUnmute = ForceMicUnmute;

            profile.AppVolumeOverrides.Clear();
            profile.AppMuteOverrides.Clear();
            profile.AppRoutingOverrides.Clear();
            foreach (var item in AppVolumeOverrides)
            {
                if (!string.IsNullOrWhiteSpace(item.ProcessName))
                {
                    string p = item.ProcessName.Trim().ToLowerInvariant();
                    profile.AppVolumeOverrides[p] = item.VolumePercent;
                    profile.AppMuteOverrides[p] = item.IsMuted;
                    if (!string.IsNullOrWhiteSpace(item.OutputDeviceId)) profile.AppRoutingOverrides[p] = item.OutputDeviceId;
                }
            }
        }
    }

    public class AppVolumeOverrideItemViewModel : ViewModelBase
    {
        public string OutputDeviceId { get; set; } = "";
        private string _processName;
        private int _volumePercent;
        private bool _isMuted;

        public string ProcessName
        {
            get => _processName;
            set => SetProperty(ref _processName, value);
        }

        public int VolumePercent
        {
            get => _volumePercent;
            set => SetProperty(ref _volumePercent, Math.Clamp(value, 0, 100));
        }

        public bool IsMuted
        {
            get => _isMuted;
            set => SetProperty(ref _isMuted, value);
        }

        public AppVolumeOverrideItemViewModel(string processName, int volumePercent, bool isMuted)
        {
            _processName = processName;
            _volumePercent = volumePercent;
            _isMuted = isMuted;
        }
    }

    public class RuleEditorViewModel : ViewModelBase
    {
        private string _name = "";
        private int _priority = 1;
        private AutoSwitchTriggerType _triggerType = AutoSwitchTriggerType.ForegroundFocus;
        private string _processNamesCsv = "";
        private string _targetProfileId = "";
        private bool _duckBackgroundApps = false;
        private bool _muteSystemSounds = false;
        private int _duckingVolumePercent = 20;
        private string _fallbackProfileId = "previous";
        private double _cooldownSeconds = 5.0;
        private string? _errorMessage;

        public IReadOnlyList<AutoSwitchTriggerType> AvailableTriggerTypes { get; } =
            [AutoSwitchTriggerType.ForegroundFocus, AutoSwitchTriggerType.ProcessLaunch, AutoSwitchTriggerType.MicActive, AutoSwitchTriggerType.TimeOfDay, AutoSwitchTriggerType.GameMode];

        public ObservableCollection<AudioProfile> AvailableProfiles { get; } = [];

        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        public int Priority
        {
            get => _priority;
            set => SetProperty(ref _priority, value);
        }

        public AutoSwitchTriggerType TriggerType
        {
            get => _triggerType;
            set
            {
                if (SetProperty(ref _triggerType, value))
                {
                    OnPropertyChanged(nameof(IsProcessTrigger));
                    OnPropertyChanged(nameof(IsTimeTrigger));
                    OnPropertyChanged(nameof(IsGameTrigger));
                    OnPropertyChanged(nameof(ShowStandardRuleActions));
                }
            }
        }

        public bool IsProcessTrigger => TriggerType is not AutoSwitchTriggerType.MicActive and not AutoSwitchTriggerType.TimeOfDay;
        public bool IsGameTrigger => TriggerType == AutoSwitchTriggerType.GameMode;
        public bool ShowStandardRuleActions => !IsGameTrigger;
        public bool IsTimeTrigger => TriggerType == AutoSwitchTriggerType.TimeOfDay;

        public IReadOnlyList<int> AvailableHours { get; } = Enumerable.Range(0, 24).ToList();

        private int _timeStartHour = 9;
        public int TimeStartHour
        {
            get => _timeStartHour;
            set => SetProperty(ref _timeStartHour, Math.Clamp(value, 0, 23));
        }

        private int _timeEndHour = 18;
        public int TimeEndHour
        {
            get => _timeEndHour;
            set => SetProperty(ref _timeEndHour, Math.Clamp(value, 0, 23));
        }

        public string ProcessNamesCsv
        {
            get => _processNamesCsv;
            set => SetProperty(ref _processNamesCsv, value);
        }

        public string TargetProfileId
        {
            get => _targetProfileId;
            set => SetProperty(ref _targetProfileId, value);
        }

        public bool DuckBackgroundApps
        {
            get => _duckBackgroundApps;
            set => SetProperty(ref _duckBackgroundApps, value);
        }

        public bool MuteSystemSounds
        {
            get => _muteSystemSounds;
            set => SetProperty(ref _muteSystemSounds, value);
        }

        public int DuckingVolumePercent
        {
            get => _duckingVolumePercent;
            set => SetProperty(ref _duckingVolumePercent, Math.Clamp(value, 0, 100));
        }

        public string FallbackProfileId
        {
            get => _fallbackProfileId;
            set => SetProperty(ref _fallbackProfileId, value);
        }

        public double CooldownSeconds
        {
            get => _cooldownSeconds;
            set => SetProperty(ref _cooldownSeconds, Math.Clamp(value, 0.0, 30.0));
        }

        public string? ErrorMessage
        {
            get => _errorMessage;
            set => SetProperty(ref _errorMessage, value);
        }

        private readonly IProfileManager _profileManager;

        public RuleEditorViewModel(IProfileManager profileManager)
        {
            _profileManager = profileManager;
            RefreshProfiles();
        }

        /// <summary>Reload the profile list (profiles can be created after the editor was constructed).</summary>
        public void RefreshProfiles()
        {
            AvailableProfiles.Clear();
            foreach (var p in _profileManager.Profiles)
                AvailableProfiles.Add(p);
        }

        public void LoadFromModel(AutoSwitchRule rule)
        {
            Name = rule.Name;
            Priority = rule.Priority;
            TriggerType = rule.TriggerType;
            TimeStartHour = rule.Triggers.TimeStartHour;
            TimeEndHour = rule.Triggers.TimeEndHour;
            ProcessNamesCsv = string.Join(", ", rule.TargetProcesses);
            TargetProfileId = rule.TargetProfileId;
            DuckBackgroundApps = rule.DuckBackgroundApps;
            MuteSystemSounds = rule.Actions.MuteSystemSounds;
            DuckingVolumePercent = rule.DuckingVolumeReductionPercent;
            FallbackProfileId = rule.RevertOnExit.FallbackProfileId;
            CooldownSeconds = rule.CooldownSeconds;
        }

        public bool Validate(out string? error)
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                error = Loc.Get("SettingsVm_ErrRuleName");
                ErrorMessage = error;
                return false;
            }

            if (string.IsNullOrWhiteSpace(TargetProfileId))
            {
                error = Loc.Get("SettingsVm_ErrRuleProfile");
                ErrorMessage = error;
                return false;
            }

            if (IsGameTrigger && !AvailableProfiles.Any(profile => profile.Id == TargetProfileId &&
                !string.IsNullOrWhiteSpace(profile.RenderDeviceId) && !string.IsNullOrWhiteSpace(profile.CaptureDeviceId)))
            {
                error = Loc.Get("Editor_GameNeedsDevices");
                ErrorMessage = error;
                return false;
            }

            if (IsProcessTrigger)
            {
                var processes = ProcessNamesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (processes.Length == 0)
                {
                    error = Loc.Get("SettingsVm_ErrRuleProcess");
                    ErrorMessage = error;
                    return false;
                }
            }

            error = null;
            ErrorMessage = null;
            return true;
        }

        public void SaveToModel(AutoSwitchRule rule)
        {
            rule.Name = Name.Trim();
            rule.Priority = Priority;
            rule.TriggerType = TriggerType;
            rule.Triggers.TimeStartHour = TimeStartHour;
            rule.Triggers.TimeEndHour = TimeEndHour;
            rule.TargetProfileId = TargetProfileId;
            rule.DuckBackgroundApps = DuckBackgroundApps;
            rule.Actions.MuteSystemSounds = MuteSystemSounds;
            rule.DuckingVolumeReductionPercent = DuckingVolumePercent;
            rule.RevertOnExit.FallbackProfileId = FallbackProfileId;
            rule.CooldownSeconds = CooldownSeconds;

            if (IsProcessTrigger)
            {
                rule.TargetProcesses = ProcessNamesCsv
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToList();
            }
            else
            {
                rule.TargetProcesses.Clear();
            }
        }
    }

    public class ProfilesAndRulesTabViewModel : ViewModelBase
    {
        private readonly AppSettings _settings;
        private readonly IProfileManager _profileManager;
        private readonly IAutoSwitchRuleEngine _ruleEngine;
        private readonly IAudioDeviceService _deviceService;
        private readonly Action _onChangedCallback;
        private readonly Action<string> _showStatusCallback;

        public ObservableCollection<ProfileItemViewModel> Profiles { get; } = [];
        public ObservableCollection<RuleItemViewModel> Rules { get; } = [];

        public ProfileEditorViewModel ProfileEditor { get; }
        public RuleEditorViewModel RuleEditor { get; }

        private bool _isProfileEditorOpen;
        public bool IsProfileEditorOpen
        {
            get => _isProfileEditorOpen;
            set => SetProperty(ref _isProfileEditorOpen, value);
        }

        private bool _isRuleEditorOpen;
        public bool IsRuleEditorOpen
        {
            get => _isRuleEditorOpen;
            set => SetProperty(ref _isRuleEditorOpen, value);
        }

        private string? _editingProfileId;
        private string? _editingRuleId;

        // Commands
        public ICommand AddProfileCommand { get; }
        public ICommand EditProfileCommand { get; }
        public ICommand CloneProfileCommand { get; }
        public ICommand DeleteProfileCommand { get; }
        public ICommand TestActivateProfileCommand { get; }
        public ICommand SaveProfileEditorCommand { get; }
        public ICommand CancelProfileEditorCommand { get; }

        public ICommand AddRuleCommand { get; }
        public ICommand EditRuleCommand { get; }
        public ICommand CloneRuleCommand { get; }
        public ICommand PauseRulesCommand { get; }
        public ICommand ResumeRulesCommand { get; }
        public ICommand PreviewRuleCommand { get; }
        public ICommand LastRuleRunCommand { get; }
        public ICommand ExportProfilesCommand { get; }
        public ICommand ImportProfilesCommand { get; }
        public ICommand ObsAudioCommand { get; }

        private string _ruleStatus = "";
        public string RuleStatus
        {
            get => _ruleStatus;
            private set => SetProperty(ref _ruleStatus, value);
        }
        public ICommand DeleteRuleCommand { get; }
        public ICommand MoveRuleUpCommand { get; }
        public ICommand MoveRuleDownCommand { get; }
        public ICommand SaveRuleEditorCommand { get; }
        public ICommand CancelRuleEditorCommand { get; }

        public ProfilesAndRulesTabViewModel(
            AppSettings settings,
            IProfileManager profileManager,
            IAutoSwitchRuleEngine ruleEngine,
            IAudioDeviceService deviceService,
            Action onChangedCallback,
            Action<string> showStatusCallback)
        {
            _settings = settings;
            _profileManager = profileManager;
            _ruleEngine = ruleEngine;
            _deviceService = deviceService;
            _onChangedCallback = onChangedCallback;
            _showStatusCallback = showStatusCallback;

            ProfileEditor = new ProfileEditorViewModel(_deviceService);
            RuleEditor = new RuleEditorViewModel(_profileManager);

            // Profile Commands
            AddProfileCommand = new RelayCommand(OpenAddProfile);
            EditProfileCommand = new RelayCommand(param => OpenEditProfile(param as string));
            CloneProfileCommand = new RelayCommand(param => CloneProfile(param as string));
            DeleteProfileCommand = new RelayCommand(param => DeleteProfile(param as string));
            TestActivateProfileCommand = new AsyncRelayCommand(param => TestActivateProfileAsync(param as string));
            SaveProfileEditorCommand = new RelayCommand(SaveProfileEditor);
            CancelProfileEditorCommand = new RelayCommand(() => IsProfileEditorOpen = false);

            // Rule Commands
            AddRuleCommand = new RelayCommand(OpenAddRule);
            EditRuleCommand = new RelayCommand(param => OpenEditRule(param as string));
            CloneRuleCommand = new RelayCommand(param => CloneRule(param as string));
            DeleteRuleCommand = new RelayCommand(param => DeleteRule(param as string));
            MoveRuleUpCommand = new RelayCommand(param => MoveRule(param as string, -1));
            MoveRuleDownCommand = new RelayCommand(param => MoveRule(param as string, 1));
            SaveRuleEditorCommand = new RelayCommand(SaveRuleEditor);
            CancelRuleEditorCommand = new RelayCommand(() => IsRuleEditorOpen = false);

            PauseRulesCommand = new AsyncRelayCommand(async value =>
            {
                TimeSpan? duration = int.TryParse(value as string, out int minutes) ? TimeSpan.FromMinutes(minutes) : null;
                await Task.Run(() => _ruleEngine.PauseRules(duration));
                RuleStatus = duration.HasValue ? Loc.Format("Pro_RulesPausedFor", duration.Value.TotalMinutes) : Loc.Get("Pro_RulesPaused");
            });
            ResumeRulesCommand = new AsyncRelayCommand(async () =>
            {
                await Task.Run(_ruleEngine.ResumeRules);
                RuleStatus = Loc.Get("Pro_RulesResumed");
            });
            PreviewRuleCommand = new RelayCommand(() =>
            {
                var decision = _ruleEngine.PreviewRule();
                RuleStatus = decision == null ? Loc.Get("Pro_NoRuleMatch") :
                    Loc.Format(_ruleEngine.RulesPaused ? "Pro_RulePreviewPaused" : "Pro_RulePreview",
                        decision.RuleName, decision.Trigger, _profileManager.GetProfile(decision.ProfileId)?.Name ?? decision.ProfileId);
            });
            LastRuleRunCommand = new RelayCommand(value =>
            {
                var decision = value is string id ? _ruleEngine.LastRun(id) : null;
                RuleStatus = decision == null ? Loc.Get("Pro_NoRuleRun") : Loc.Format("Pro_RuleLastRun",
                    decision.RuleName, decision.Trigger, _profileManager.GetProfile(decision.ProfileId)?.Name ?? decision.ProfileId, decision.At);
            });
            ExportProfilesCommand = new AsyncRelayCommand(ExportProfilesAsync);
            ImportProfilesCommand = new AsyncRelayCommand(ImportProfilesAsync);
            ObsAudioCommand = new RelayCommand(() =>
            {
                var dialog = new QuickAudioSwitcher.Views.ObsAudioSetupWindow(_deviceService, _profileManager, _ruleEngine.Rules);
                dialog.Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive);
                dialog.ShowDialog();
            });

            RefreshProfiles();
            RefreshRules();
        }

        private async Task ExportProfilesAsync()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "qas-profiles-and-rules.json" };
            if (dialog.ShowDialog() != true) return;
            try
            {
                string json = new ProfileRuleBundle(_profileManager.Profiles.ToList(), _ruleEngine.Rules.ToList()).Export();
                await System.IO.File.WriteAllTextAsync(dialog.FileName, json);
                RuleStatus = Loc.Get("Pro_ProfilesExported");
            }
            catch (Exception ex) { RuleStatus = Loc.Format("Pro_TransferError", ex.Message); }
        }

        private async Task ImportProfilesAsync()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog() != true) return;
            try
            {
                var bundle = await Task.Run(async () =>
                {
                    if (new System.IO.FileInfo(dialog.FileName).Length > 4 * 1024 * 1024)
                        throw new System.IO.InvalidDataException("File exceeds 4 MB.");
                    return ProfileRuleBundle.Import(await System.IO.File.ReadAllTextAsync(dialog.FileName));
                });
                foreach (var profile in bundle.Profiles) _profileManager.AddProfile(profile);
                foreach (var rule in bundle.Rules) _ruleEngine.AddRule(rule);
                RefreshProfiles();
                RefreshRules();
                _onChangedCallback();
                RuleStatus = Loc.Format("Pro_ProfilesImported", bundle.Profiles.Count, bundle.Rules.Count);
            }
            catch (Exception ex) { RuleStatus = Loc.Format("Pro_TransferError", ex.Message); }
        }

        public void RefreshProfiles()
        {
            Profiles.Clear();
            var active = _profileManager.ActiveProfile;

            foreach (var p in _profileManager.Profiles)
            {
                bool isActive = active != null && string.Equals(active.Id, p.Id, StringComparison.OrdinalIgnoreCase);
                var vm = new ProfileItemViewModel(p, isActive);

                if (!string.IsNullOrEmpty(p.DefaultRenderDeviceId))
                {
                    var dev = _deviceService.GetActiveDevices(EDataFlow.eRender).FirstOrDefault(d => d.Id == p.DefaultRenderDeviceId);
                    vm.RenderDeviceName = dev?.DisplayName ?? dev?.Name ?? p.DefaultRenderDeviceId;
                }

                if (!string.IsNullOrEmpty(p.DefaultCaptureDeviceId))
                {
                    var dev = _deviceService.GetActiveDevices(EDataFlow.eCapture).FirstOrDefault(d => d.Id == p.DefaultCaptureDeviceId);
                    vm.CaptureDeviceName = dev?.DisplayName ?? dev?.Name ?? p.DefaultCaptureDeviceId;
                }

                Profiles.Add(vm);
            }
        }

        public void RefreshRules()
        {
            Rules.Clear();
            var sorted = _ruleEngine.Rules.OrderBy(r => r.Priority).ToList();

            foreach (var r in sorted)
            {
                var vm = new RuleItemViewModel(r);
                vm.TriggerDescription = r.TriggerType switch
                {
                    AutoSwitchTriggerType.ForegroundFocus => Loc.Format("SettingsVm_TriggerFocus", string.Join(", ", r.TargetProcesses)),
                    AutoSwitchTriggerType.GameMode => Loc.Format("SettingsVm_TriggerGame", string.Join(", ", r.TargetProcesses)),
                    AutoSwitchTriggerType.ProcessLaunch => Loc.Format("SettingsVm_TriggerLaunch", string.Join(", ", r.TargetProcesses)),
                    AutoSwitchTriggerType.MicActive => Loc.Get("SettingsVm_TriggerMic"),
                    AutoSwitchTriggerType.TimeOfDay => Loc.Format("SettingsVm_TriggerTime", r.Triggers.TimeStartHour, r.Triggers.TimeEndHour),
                    _ => Loc.Get("SettingsVm_TriggerAuto")
                };

                var prof = _profileManager.GetProfile(r.TargetProfileId);
                vm.ActionDescription = r.IsGameMode
                    ? Loc.Format("SettingsVm_GameAction", prof?.Name ?? r.TargetProfileId)
                    : Loc.Format("SettingsVm_RuleAction", prof?.Name ?? r.TargetProfileId, r.CooldownSeconds);
                Rules.Add(vm);
            }
        }

        private void OpenAddProfile()
        {
            _editingProfileId = null;
            var newProfile = new AudioProfile
            {
                Id = $"profile_{Guid.NewGuid():N}"[..18],
                Name = Loc.Format("SettingsVm_NewProfileName", Profiles.Count + 1),
                DefaultRenderDeviceId = _deviceService.GetDefaultDevice(EDataFlow.eRender)?.Id ?? "",
                DefaultCaptureDeviceId = _deviceService.GetDefaultDevice(EDataFlow.eCapture)?.Id ?? "",
                DefaultOutputVolume = 70,
                DefaultMicVolume = 90
            };
            ProfileEditor.LoadFromModel(newProfile);
            ProfileEditor.ErrorMessage = null;
            IsProfileEditorOpen = true;
        }

        private void OpenEditProfile(string? profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId)) return;
            var prof = _profileManager.GetProfile(profileId);
            if (prof == null) return;

            _editingProfileId = prof.Id;
            ProfileEditor.LoadFromModel(prof);
            ProfileEditor.ErrorMessage = null;
            IsProfileEditorOpen = true;
        }

        private void CloneProfile(string? profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId)) return;
            var source = _profileManager.GetProfile(profileId);
            if (source == null) return;

            var clone = new AudioProfile
            {
                Id = $"profile_{Guid.NewGuid():N}"[..18],
                Name = Loc.Format("SettingsVm_CopySuffix", source.Name),
                Icon = source.Icon,
                DefaultRenderDeviceId = source.DefaultRenderDeviceId,
                DefaultCaptureDeviceId = source.DefaultCaptureDeviceId,
                FallbackRenderDeviceId = source.FallbackRenderDeviceId,
                FallbackCaptureDeviceId = source.FallbackCaptureDeviceId,
                DefaultOutputVolume = source.DefaultOutputVolume,
                DefaultMicVolume = source.DefaultMicVolume,
                ForceMicUnmute = source.ForceMicUnmute,
                AppVolumeOverrides = new Dictionary<string, int>(source.AppVolumeOverrides),
                IsPlaybackMuted = source.IsPlaybackMuted,
                AppRoutingOverrides = new Dictionary<string, string>(source.AppRoutingOverrides),
                AppMuteOverrides = new Dictionary<string, bool>(source.AppMuteOverrides)
            };

            _profileManager.AddProfile(clone);
            RefreshProfiles();
            _onChangedCallback();
            _showStatusCallback(Loc.Format("SettingsVm_ProfileCloned", clone.Name));
        }

        private void DeleteProfile(string? profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId)) return;
            if (_profileManager.Profiles.Count <= 1)
            {
                _showStatusCallback(Loc.Get("SettingsVm_CannotDeleteLastProfile"));
                return;
            }

            _profileManager.DeleteProfile(profileId);
            RefreshProfiles();
            _onChangedCallback();
            _showStatusCallback(Loc.Get("SettingsVm_ProfileDeleted"));
        }

        private async Task TestActivateProfileAsync(string? profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId)) return;
            var sw = Stopwatch.StartNew();
            bool ok = await _profileManager.ActivateProfileAsync(profileId);
            sw.Stop();

            if (ok)
            {
                RefreshProfiles();
                _showStatusCallback(Loc.Format("SettingsVm_ProfileActivated", sw.ElapsedMilliseconds));
            }
            else
            {
                _showStatusCallback(Loc.Get("SettingsVm_ProfileActivateFailed"));
            }
        }

        private void SaveProfileEditor()
        {
            if (!ProfileEditor.Validate(out _)) return;

            if (_editingProfileId == null)
            {
                var newProfile = new AudioProfile
                {
                    Id = $"profile_{Guid.NewGuid():N}"[..18]
                };
                ProfileEditor.SaveToModel(newProfile);
                _profileManager.AddProfile(newProfile);
                _showStatusCallback(Loc.Get("SettingsVm_ProfileCreated"));
            }
            else
            {
                var existing = _profileManager.GetProfile(_editingProfileId);
                if (existing != null)
                {
                    ProfileEditor.SaveToModel(existing);
                    _profileManager.UpdateProfile(existing);
                    _showStatusCallback(Loc.Get("SettingsVm_ProfileUpdated"));
                }
            }

            IsProfileEditorOpen = false;
            RefreshProfiles();
            _onChangedCallback();
        }

        private void OpenAddRule()
        {
            var firstProf = _profileManager.Profiles.FirstOrDefault();
            if (firstProf == null)
            {
                _showStatusCallback(Loc.Get("SettingsVm_NeedProfileForRule"));
                return;
            }

            _editingRuleId = null;
            var newRule = new AutoSwitchRule
            {
                Id = $"rule_{Guid.NewGuid():N}"[..14],
                Name = Loc.Format("SettingsVm_NewRuleName", Rules.Count + 1),
                Priority = Rules.Count + 1,
                TargetProfileId = firstProf.Id,
                EnableCooldown = true,
                CooldownSeconds = 5.0
            };
            RuleEditor.RefreshProfiles();
            RuleEditor.LoadFromModel(newRule);
            RuleEditor.ErrorMessage = null;
            IsRuleEditorOpen = true;
        }

        private void OpenEditRule(string? ruleId)
        {
            if (string.IsNullOrWhiteSpace(ruleId)) return;
            var rule = _ruleEngine.Rules.FirstOrDefault(r => string.Equals(r.Id, ruleId, StringComparison.OrdinalIgnoreCase));
            if (rule == null) return;

            _editingRuleId = rule.Id;
            RuleEditor.RefreshProfiles();
            RuleEditor.LoadFromModel(rule);
            RuleEditor.ErrorMessage = null;
            IsRuleEditorOpen = true;
        }

        private void CloneRule(string? ruleId)
        {
            var source = _ruleEngine.Rules.FirstOrDefault(rule => rule.Id == ruleId);
            if (source == null) return;

            var clone = System.Text.Json.JsonSerializer.Deserialize<AutoSwitchRule>(
                System.Text.Json.JsonSerializer.Serialize(source))!;
            clone.Id = $"rule_{Guid.NewGuid():N}"[..14];
            clone.Name = Loc.Format("SettingsVm_CopySuffix", source.Name);
            clone.Enabled = false;
            _ruleEngine.AddRule(clone);
            RefreshRules();
            _onChangedCallback();
            OpenEditRule(clone.Id);
        }

        private void DeleteRule(string? ruleId)
        {
            if (string.IsNullOrWhiteSpace(ruleId)) return;
            _ruleEngine.RemoveRule(ruleId);
            RefreshRules();
            _onChangedCallback();
            _showStatusCallback(Loc.Get("SettingsVm_RuleDeleted"));
        }

        private void MoveRule(string? ruleId, int direction)
        {
            if (string.IsNullOrWhiteSpace(ruleId)) return;
            var list = _ruleEngine.Rules.OrderBy(r => r.Priority).ToList();
            int idx = list.FindIndex(r => string.Equals(r.Id, ruleId, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return;

            int targetIdx = idx + direction;
            if (targetIdx < 0 || targetIdx >= list.Count) return;

            // Swap priorities
            int currentPriority = list[idx].Priority;
            int targetPriority = list[targetIdx].Priority;

            list[idx].Priority = targetPriority;
            list[targetIdx].Priority = currentPriority;

            RefreshRules();
            _onChangedCallback();
        }

        private void SaveRuleEditor()
        {
            if (!RuleEditor.Validate(out _)) return;

            if (_editingRuleId == null)
            {
                var newRule = new AutoSwitchRule
                {
                    Id = $"rule_{Guid.NewGuid():N}"[..14]
                };
                RuleEditor.SaveToModel(newRule);
                _ruleEngine.AddRule(newRule);
                _showStatusCallback(Loc.Get("SettingsVm_RuleCreated"));
            }
            else
            {
                var existing = _ruleEngine.Rules.FirstOrDefault(r => string.Equals(r.Id, _editingRuleId, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    RuleEditor.SaveToModel(existing);
                    _showStatusCallback(Loc.Get("SettingsVm_RuleUpdated"));
                }
            }

            IsRuleEditorOpen = false;
            RefreshRules();
            _onChangedCallback();
        }

        public void ApplyToModel(AppSettings settings)
        {
            settings.Profiles = _profileManager.Profiles.ToList();
            settings.AutoSwitchRules = _ruleEngine.Rules.ToList();
        }
    }

    public class SettingsViewModel : ViewModelBase, IDisposable
    {
        private readonly SettingsManager _settingsManager;
        private readonly IAudioDeviceService _deviceService;
        private readonly IProfileManager _profileManager;
        private readonly IAutoSwitchRuleEngine _ruleEngine;
        private readonly IStartupService _startupService;

        private AppSettings _settings;
        private SettingsTab _currentTab = SettingsTab.General;
        private string _statusMessage = "";
        private bool _isSaving;
        private bool _hasChanges;
        private CancellationTokenSource? _debounceCts;

        public bool HasChanges
        {
            get => _hasChanges;
            set => SetProperty(ref _hasChanges, value);
        }

        public SettingsTab CurrentTab
        {
            get => _currentTab;
            set
            {
                if (SetProperty(ref _currentTab, value))
                {
                    OnPropertyChanged(nameof(IsGeneralTabActive));
                    OnPropertyChanged(nameof(IsHotkeysTabActive));
                    OnPropertyChanged(nameof(IsDevicesTabActive));
                    OnPropertyChanged(nameof(IsProfilesAndRulesTabActive));
                    OnPropertyChanged(nameof(IsIntegrationsTabActive));
                }
            }
        }

        public bool IsGeneralTabActive => CurrentTab == SettingsTab.General;
        public bool IsHotkeysTabActive => CurrentTab == SettingsTab.Hotkeys;
        public bool IsDevicesTabActive => CurrentTab == SettingsTab.Devices;
        public bool IsProfilesAndRulesTabActive => CurrentTab == SettingsTab.ProfilesAndRules;
        public bool IsIntegrationsTabActive => CurrentTab == SettingsTab.Integrations;

        private bool _isTokenRevealed;

        public bool IsLocalApiEnabled
        {
            get => _settings.IsLocalApiEnabled;
            set
            {
                if (_settings.IsLocalApiEnabled != value)
                {
                    if (value && _licenseService != null && !_licenseService.IsPro)
                    {
                        OpenPaywallCommand.Execute(null);
                        OnPropertyChanged();
                        return;
                    }

                    _settings.IsLocalApiEnabled = value;
                    if (value && string.IsNullOrWhiteSpace(_settings.LocalApiToken))
                    {
                        _settings.LocalApiToken = AppSettings.GenerateApiToken();
                        OnPropertyChanged(nameof(LocalApiToken));
                        OnPropertyChanged(nameof(TokenDisplayText));
                    }
                    _settingsManager.SaveSettings(_settings);
                    App.SyncLocalApiServerNow();
                    OnPropertyChanged();
                    RefreshLocalApiStatus();
                }
            }
        }

        public int LocalApiPort
        {
            get => _settings.LocalApiPort;
            set
            {
                int clamped = Math.Clamp(value, 1024, 65535);
                if (_settings.LocalApiPort != clamped)
                {
                    _settings.LocalApiPort = clamped;
                    _settingsManager.SaveSettings(_settings);
                    if (_settings.IsLocalApiEnabled)
                    {
                        App.SyncLocalApiServerNow();
                    }
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(LocalApiBaseUrl));
                    OnPropertyChanged(nameof(LocalApiWsUrl));
                    RefreshLocalApiStatus();
                }
            }
        }

        public string LocalApiBaseUrl => $"http://127.0.0.1:{LocalApiPort}";
        public string LocalApiWsUrl => $"ws://127.0.0.1:{LocalApiPort}/ws";

        private void RefreshLocalApiStatus()
        {
            OnPropertyChanged(nameof(LocalApiStatusText));
            OnPropertyChanged(nameof(LocalApiStatusBrush));
        }

        public string LocalApiToken
        {
            get => _settings.LocalApiToken ?? "";
            set
            {
                if (_settings.LocalApiToken != value)
                {
                    _settings.LocalApiToken = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(TokenDisplayText));
                    OnSettingsChangedDebounced();
                }
            }
        }

        public bool IsTokenRevealed
        {
            get => _isTokenRevealed;
            set
            {
                if (SetProperty(ref _isTokenRevealed, value))
                {
                    OnPropertyChanged(nameof(TokenDisplayText));
                    OnPropertyChanged(nameof(TokenRevealToolTip));
                    OnPropertyChanged(nameof(TokenRevealIcon));
                }
            }
        }

        public string TokenDisplayText
        {
            get
            {
                if (string.IsNullOrEmpty(LocalApiToken)) return "";
                return IsTokenRevealed ? LocalApiToken : new string('●', Math.Min(LocalApiToken.Length, 32));
            }
        }

        public string TokenRevealToolTip => Loc.Get(IsTokenRevealed ? "Settings_TokenHide" : "Settings_TokenReveal");

        public SymbolRegular TokenRevealIcon => IsTokenRevealed ? SymbolRegular.EyeOff24 : SymbolRegular.Eye24;

        public string LocalApiStatusText
        {
            get
            {
                var snap = App.GetLocalApiStatusSnapshot();
                if (!string.IsNullOrWhiteSpace(snap.LastError))
                {
                    return Loc.Format("Settings_LocalApiStatusError", snap.LastError);
                }
                if (!IsLocalApiEnabled)
                {
                    return Loc.Get("Settings_LocalApiStatusStopped");
                }
                if (snap.IsRunning)
                {
                    return Loc.Format("Settings_LocalApiStatusRunningLive", snap.Port, snap.ConnectedClients);
                }
                return Loc.Format("Settings_LocalApiStatusRunning", LocalApiPort);
            }
        }

        public System.Windows.Media.Brush LocalApiStatusBrush
        {
            get
            {
                var snap = App.GetLocalApiStatusSnapshot();
                if (!string.IsNullOrWhiteSpace(snap.LastError))
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
                if (IsLocalApiEnabled && snap.IsRunning)
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 197, 94));
                return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
            }
        }

        public ICommand GenerateNewTokenCommand { get; }
        public ICommand CopyTokenCommand { get; }
        public ICommand ToggleTokenRevealCommand { get; }
        public ICommand InstallStreamDeckPluginCommand { get; }
        public ICommand TestLocalApiCommand { get; }
        public ICommand CopyApiBaseUrlCommand { get; }
        public ICommand CopyCurlExampleCommand { get; }

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        public bool IsSaving
        {
            get => _isSaving;
            set => SetProperty(ref _isSaving, value);
        }

        // Sub-ViewModels
        public GeneralTabViewModel GeneralTab { get; }
        public HotkeysTabViewModel HotkeysTab { get; }
        public DevicesTabViewModel DevicesTab { get; }
        public ProExtrasViewModel ProExtras { get; }
        public ProfilesAndRulesTabViewModel ProfilesAndRulesTab { get; }

        // Commands
        public ICommand SwitchTabCommand { get; }
        public ICommand SaveSettingsCommand { get; }
        public ICommand DiscardChangesCommand { get; }
        public ICommand CloseCommand { get; }
        public ICommand OpenPaywallCommand { get; }
        public ICommand RestorePurchasesCommand { get; }
        public const string SupportStudioUrl = "https://paypal.me/Developerhoangtruong";
        public ICommand RateOnStoreCommand { get; }
        public ICommand SupportStudioCommand { get; }
        public ICommand ResetDefaultsCommand { get; }
        public ICommand ExportSettingsCommand { get; }
        public ICommand ImportSettingsCommand { get; }

        public event EventHandler? RequestClose;
        public event EventHandler? RequestPaywall;

        private readonly ILicenseService? _licenseService;
        private readonly EventHandler<QuickAudioSwitcher.Core.Models.LicenseStatus>? _licenseChangedHandler;
        private readonly EventHandler? _languageChangedHandler;
        public bool IsPro => _licenseService == null || _licenseService.IsPro;
        public bool ShowProTeaserBanner => !IsPro;
        public bool IsTrialActive => _licenseService != null && _licenseService.IsTrialActive;
        public string TrialBadgeText => IsTrialActive
            ? Loc.Format("Trial_ActiveBadgeFormat", Math.Max(1, _licenseService!.DaysRemainingInTrial))
            : "";
        public string LicenseStatusText
        {
            get
            {
                if (_licenseService != null && _licenseService.IsTrialActive)
                {
                    return Loc.Format("SettingsVm_LicenseTrial", _licenseService.DaysRemainingInTrial);
                }
                return Loc.Get(IsPro ? "SettingsVm_LicensePro" : "SettingsVm_LicenseFree");
            }
        }

        public SettingsViewModel(
            SettingsManager settingsManager,
            IAudioDeviceService deviceService,
            IProfileManager profileManager,
            IAutoSwitchRuleEngine ruleEngine,
            IStartupService? startupService = null,
            ILicenseService? licenseService = null)
        {
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
            _profileManager = profileManager ?? throw new ArgumentNullException(nameof(profileManager));
            _ruleEngine = ruleEngine ?? throw new ArgumentNullException(nameof(ruleEngine));
            _startupService = startupService ?? new WindowsRegistryStartupService();
            _licenseService = licenseService;

            if (_licenseService != null)
            {
                _licenseChangedHandler = (s, e) =>
                {
                    OnPropertyChanged(nameof(IsPro));
                    OnPropertyChanged(nameof(ShowProTeaserBanner));
                    OnPropertyChanged(nameof(IsTrialActive));
                    OnPropertyChanged(nameof(TrialBadgeText));
                    OnPropertyChanged(nameof(LicenseStatusText));
                };
                _licenseService.LicenseChanged += _licenseChangedHandler;
            }

            _languageChangedHandler = (s, e) =>
            {
                OnPropertyChanged(nameof(TrialBadgeText));
                OnPropertyChanged(nameof(LicenseStatusText));
                OnPropertyChanged(nameof(LocalApiStatusText));
                OnPropertyChanged(nameof(TokenRevealToolTip));
            };
            Loc.Instance.LanguageChanged += _languageChangedHandler;

            OpenPaywallCommand = new RelayCommand(() => RequestPaywall?.Invoke(this, EventArgs.Empty));
            RateOnStoreCommand = new RelayCommand(() =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-windows-store://review/?ProductId=9PC7TTDCCN2V") { UseShellExecute = true });
                }
                catch (System.Exception swallowedEx2)
                {
                    QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2);
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://www.microsoft.com/store/productId/9PC7TTDCCN2V") { UseShellExecute = true });
                    }
                    catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
                }
            });
            SupportStudioCommand = new RelayCommand(() =>
            {
                try
                {
                    var dialog = new QuickAudioSwitcher.Views.SupportStudioWindow();
                    var owner = Application.Current?.Windows
                        .OfType<QuickAudioSwitcher.Views.SettingsWindow>()
                        .FirstOrDefault(w => w.IsVisible);
                    if (owner != null)
                    {
                        dialog.Owner = owner;
                        dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                    }
                    else
                    {
                        dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    }
                    dialog.ShowDialog();
                }
                catch (System.Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            });
            RestorePurchasesCommand = new RelayCommand(async () =>
            {
                if (_licenseService != null)
                {
                    bool ok = await _licenseService.RestorePurchasesAsync();
                    if (ok && _licenseService.IsPro)
                    {
                        ShowStatus(Loc.Get("SettingsVm_RestoreOk"));
                    }
                    else
                    {
                        ShowStatus(Loc.Get("SettingsVm_RestoreNone"));
                    }
                }
            });

            _settings = _settingsManager.CurrentSettings;

            // Instantiate Sub-ViewModels
            GeneralTab = new GeneralTabViewModel(_settings, _startupService, OnSettingsChangedDebounced, ShowStatus);
            HotkeysTab = new HotkeysTabViewModel(_settings, _profileManager, OnSettingsChangedDebounced);
            DevicesTab = new DevicesTabViewModel(_settings, _deviceService, OnSettingsChangedDebounced);
            ProExtras = new ProExtrasViewModel(_settings, OnSettingsChangedDebounced);
            ProfilesAndRulesTab = new ProfilesAndRulesTabViewModel(_settings, _profileManager, _ruleEngine, _deviceService, OnSettingsChangedDebounced, ShowStatus);

            SwitchTabCommand = new RelayCommand(param =>
            {
                if (param is SettingsTab tab)
                {
                    CurrentTab = tab;
                }
                else if (param is int tabIdx && tabIdx >= 0 && tabIdx <= 4)
                {
                    CurrentTab = (SettingsTab)tabIdx;
                }
                else if (param is string tabStr && Enum.TryParse<SettingsTab>(tabStr, true, out var parsed))
                {
                    CurrentTab = parsed;
                }
            });

            GenerateNewTokenCommand = new RelayCommand(() =>
            {
                string token = AppSettings.GenerateApiToken();
                LocalApiToken = token;
                _settings.LocalApiToken = token;
                _settingsManager.SaveSettings(_settings);
                ShowStatus(Loc.Get("Settings_TokenGenerated"));
            });

            CopyTokenCommand = new RelayCommand(() =>
            {
                if (!string.IsNullOrEmpty(LocalApiToken))
                {
                    try
                    {
                        Clipboard.SetText(LocalApiToken);
                        ShowStatus(Loc.Get("Settings_TokenCopied"));
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLogger.Instance.LogError("[Settings] Failed to copy token to clipboard", ex);
                    }
                }
            });

            ToggleTokenRevealCommand = new RelayCommand(() =>
            {
                IsTokenRevealed = !IsTokenRevealed;
            });

            CopyApiBaseUrlCommand = new RelayCommand(() =>
            {
                try
                {
                    Clipboard.SetText(LocalApiBaseUrl);
                    ShowStatus(Loc.Get("Settings_LocalApiUrlCopied"));
                }
                catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            });

            CopyCurlExampleCommand = new RelayCommand(() =>
            {
                try
                {
                    string cmd = $"curl -H \"Authorization: Bearer {LocalApiToken}\" {LocalApiBaseUrl}/api/v1/status";
                    Clipboard.SetText(cmd);
                    ShowStatus(Loc.Get("Settings_LocalApiCurlCopied"));
                }
                catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            });

            TestLocalApiCommand = new RelayCommand(async () =>
            {
                if (_licenseService != null && !_licenseService.IsPro)
                {
                    OpenPaywallCommand.Execute(null);
                    return;
                }

                if (!IsLocalApiEnabled)
                {
                    ShowStatus(Loc.Get("Settings_LocalApiTestStopped"));
                    return;
                }

                App.SyncLocalApiServerNow();
                RefreshLocalApiStatus();

                try
                {
                    using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2.5) };
                    using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, $"{LocalApiBaseUrl}/api/v1/status");
                    if (!string.IsNullOrEmpty(LocalApiToken))
                    {
                        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", LocalApiToken);
                    }
                    var sw = Stopwatch.StartNew();
                    using var resp = await http.SendAsync(req);
                    sw.Stop();

                    if (resp.IsSuccessStatusCode)
                    {
                        ShowStatus(Loc.Format("Settings_LocalApiTestOk", (int)sw.ElapsedMilliseconds));
                    }
                    else
                    {
                        ShowStatus(Loc.Format("Settings_LocalApiTestFail", $"HTTP {(int)resp.StatusCode}"));
                    }
                }
                catch (Exception ex)
                {
                    ShowStatus(Loc.Format("Settings_LocalApiTestFail", ex.Message));
                }
                finally
                {
                    RefreshLocalApiStatus();
                }
            });

            InstallStreamDeckPluginCommand = new RelayCommand(() =>
            {
                if (_licenseService != null && !_licenseService.IsPro)
                {
                    OpenPaywallCommand.Execute(null);
                    return;
                }

                // Auto-enable and start Local Control Server so Stream Deck connects out of the box
                if (!IsLocalApiEnabled)
                {
                    IsLocalApiEnabled = true;
                }

                try
                {
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string? pluginFile = null;

                    // 1. Search in application directory and subfolders
                    try
                    {
                        pluginFile = Directory.EnumerateFiles(baseDir, "*.streamDeckPlugin", SearchOption.AllDirectories).FirstOrDefault();
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLogger.Instance.LogSwallowed(ex);
                    }

                    // 2. Check candidate locations including artifacts folder
                    if (pluginFile == null || !File.Exists(pluginFile))
                    {
                        string[] candidates =
                        [
                            Path.Combine(baseDir, "com.mtdstudio.quickaudioswitcher.streamDeckPlugin"),
                            Path.Combine(baseDir, "artifacts", "com.mtdstudio.quickaudioswitcher.streamDeckPlugin"),
                            Path.Combine(baseDir, "..", "..", "..", "artifacts", "com.mtdstudio.quickaudioswitcher.streamDeckPlugin"),
                            Path.Combine(baseDir, "..", "..", "..", "..", "artifacts", "com.mtdstudio.quickaudioswitcher.streamDeckPlugin")
                        ];

                        foreach (var path in candidates)
                        {
                            try
                            {
                                string fullPath = Path.GetFullPath(path);
                                if (File.Exists(fullPath))
                                {
                                    pluginFile = fullPath;
                                    break;
                                }
                            }
                            catch (Exception ex)
                            {
                                DiagnosticLogger.Instance.LogSwallowed(ex);
                            }
                        }
                    }

                    if (pluginFile != null && File.Exists(pluginFile))
                    {
                        Process.Start(new ProcessStartInfo(pluginFile) { UseShellExecute = true });
                        ShowStatus(Loc.Get("Settings_StreamDeckInstallLaunched"));
                    }
                    else
                    {
                        ShowStatus(Loc.Get("Settings_StreamDeckPluginNotFound"));
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticLogger.Instance.LogError("[Settings] Failed to launch Stream Deck plugin installer", ex);
                    ShowStatus(Loc.Format("Common_Error") + ": " + ex.Message);
                }
            });

            SaveSettingsCommand = new RelayCommand(SaveAndApplySettings);
            DiscardChangesCommand = new RelayCommand(DiscardChanges);
            CloseCommand = new RelayCommand(() => RequestClose?.Invoke(this, EventArgs.Empty));
            ResetDefaultsCommand = new RelayCommand(ResetDefaults);
            ExportSettingsCommand = new RelayCommand(ExportSettings);
            ImportSettingsCommand = new RelayCommand(ImportSettings);
        }

        public void OnSettingsChangedDebounced()
        {
            HasChanges = true;
            _debounceCts?.Cancel();
            _debounceCts = new CancellationTokenSource();
            var token = _debounceCts.Token;

            Task.Delay(500, token).ContinueWith(t =>
            {
                if (!t.IsCanceled && !token.IsCancellationRequested)
                {
                    // Fix UI-07: Dispatch back to UI thread and lock _settings during debounce save
                    System.Windows.Application.Current?.Dispatcher?.BeginInvoke(() =>
                    {
                        if (token.IsCancellationRequested) return;
                        lock (_settings)
                        {
                            GeneralTab.ApplyToModel(_settings);
                            HotkeysTab.ApplyToModel(_settings);
                            DevicesTab.ApplyToModel(_settings);
                            ProfilesAndRulesTab.ApplyToModel(_settings);
                            _settings.IsLocalApiEnabled = IsLocalApiEnabled;
                            _settings.LocalApiPort = LocalApiPort;
                            _settings.LocalApiToken = LocalApiToken;
                            _settingsManager.SaveSettings(_settings);
                        }
                    });
                }
            }, TaskScheduler.Default);
        }

        public void SaveAndApplySettings()
        {
            _debounceCts?.Cancel();
            IsSaving = true;

            try
            {
                GeneralTab.ApplyToModel(_settings);
                HotkeysTab.ApplyToModel(_settings);
                DevicesTab.ApplyToModel(_settings);
                ProfilesAndRulesTab.ApplyToModel(_settings);
                _settings.IsLocalApiEnabled = IsLocalApiEnabled;
                _settings.LocalApiPort = LocalApiPort;
                _settings.LocalApiToken = LocalApiToken;

                _startupService.SetStartWithWindows(GeneralTab.StartWithWindows);
                _settingsManager.SaveSettings(_settings);
                HasChanges = false;
                ShowStatus(Loc.Get("SettingsVm_Saved"));
            }
            catch (Exception ex)
            {
                ShowStatus(Loc.Format("SettingsVm_SaveError", ex.Message));
            }
            finally
            {
                IsSaving = false;
            }
        }

        public Task SaveAndApplySettingsAsync()
        {
            SaveAndApplySettings();
            return Task.CompletedTask;
        }

        public void DiscardChanges()
        {
            _debounceCts?.Cancel();
            _settings = _settingsManager.CurrentSettings;
            GeneralTab.Theme = _settings.General.Theme;
            QuickAudioSwitcher.Services.ThemeManager.ApplyTheme(_settings.General.Theme);
            GeneralTab.Language = _settings.General.Language;
            GeneralTab.OsdPosition = _settings.Osd.Position;
            GeneralTab.VolumeStepPercent = _settings.General.VolumeStepPercent;
            GeneralTab.OsdDurationMs = _settings.Osd.DurationMs;
            GeneralTab.OsdEnabled = _settings.Osd.Enabled;
            GeneralTab.StartWithWindows = _startupService.IsStartWithWindowsEnabled();
            GeneralTab.IsFlyoutCompactMode = _settings.General.IsFlyoutCompactMode;
            GeneralTab.EnableSpatialAudioToggle = _settings.General.EnableSpatialAudioToggle;
            GeneralTab.NightModeEnabled = _settings.General.NightMode.Enabled;
            GeneralTab.NightModeStartHour = _settings.General.NightMode.StartHour;
            GeneralTab.NightModeEndHour = _settings.General.NightMode.EndHour;
            GeneralTab.NightModeMaxVolumePercent = _settings.General.NightMode.NightMaxVolumePercent;
            DevicesTab.RefreshDevices();
            ProExtras.Refresh();
            HotkeysTab.RefreshProfileHotkeys();
            ProfilesAndRulesTab.RefreshProfiles();
            ProfilesAndRulesTab.RefreshRules();
            IsTokenRevealed = false;
            OnPropertyChanged(nameof(IsLocalApiEnabled));
            OnPropertyChanged(nameof(LocalApiPort));
            OnPropertyChanged(nameof(LocalApiToken));
            OnPropertyChanged(nameof(TokenDisplayText));
            OnPropertyChanged(nameof(LocalApiStatusText));
            HasChanges = false;
            ShowStatus(Loc.Get("SettingsVm_Discarded"));
        }

        private const string BackupFilter = "Quick Audio Switcher settings (*.qas.json)|*.qas.json|JSON (*.json)|*.json";

        public void ExportSettings()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = BackupFilter,
                FileName = $"QuickAudioSwitcher-{DateTime.Now:yyyy-MM-dd}.qas.json",
                AddExtension = true,
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                SaveAndApplySettings(); // export what the user sees, including unsaved edits
                _settingsManager.ExportTo(dialog.FileName);
                ShowStatus(Loc.Format("SettingsVm_Exported", System.IO.Path.GetFileName(dialog.FileName)));
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[Settings] Export failed", ex);
                ShowStatus(Loc.Format("SettingsVm_ExportFailed", ex.Message));
            }
        }

        public void ImportSettings()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = BackupFilter, CheckFileExists = true };
            if (dialog.ShowDialog() != true) return;
            try
            {
                _settingsManager.ImportFrom(dialog.FileName);
                _settings = _settingsManager.CurrentSettings;
                DiscardChanges(); // re-read every tab from the imported settings
                QuickAudioSwitcher.Services.ThemeManager.ApplyTheme(_settings.General.Theme);
                Loc.Instance.SetLanguage(_settings.General.Language);
                ShowStatus(Loc.Get("SettingsVm_Imported"));
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[Settings] Import failed", ex);
                AppDialog.Show(Loc.Format("SettingsVm_ImportFailed", ex.Message), Loc.Get("Common_Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public void ResetDefaults()
        {
            var confirm = AppDialog.Show(
                Loc.Get("SettingsVm_ResetConfirm"),
                Loc.Get("SettingsVm_ResetTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            // Reset in place: keeps the shared instance (and the license/trial state) intact.
            _settingsManager.ResetToDefaults();
            _settings = _settingsManager.CurrentSettings;
            DiscardChanges();
            QuickAudioSwitcher.Services.ThemeManager.ApplyTheme(_settings.General.Theme);
            ShowStatus(Loc.Get("SettingsVm_ResetDone"));
        }

        public void ShowStatus(string message)
        {
            StatusMessage = message;
            Task.Delay(3500).ContinueWith(_ =>
            {
                if (StatusMessage == message)
                {
                    StatusMessage = "";
                }
            }, TaskScheduler.Default);
        }

        public void Dispose()
        {
            if (_licenseService != null && _licenseChangedHandler != null)
            {
                _licenseService.LicenseChanged -= _licenseChangedHandler;
            }
            if (_languageChangedHandler != null)
            {
                Loc.Instance.LanguageChanged -= _languageChangedHandler;
            }
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
        }
    }
}
