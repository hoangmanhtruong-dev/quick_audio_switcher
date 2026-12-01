using QuickAudioSwitcher.Localization;
using System;
using System.IO;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;

namespace QuickAudioSwitcher.ViewModels;

public class MicStatusPillViewModel : ViewModelBase, IDisposable
{
    private readonly IAudioDeviceService _deviceService;
    private readonly IMicrophoneWatcher _microphoneWatcher;
    private readonly SettingsManager _settingsManager;
    private readonly Action<Action> _dispatch;
    private readonly IPushToTalkService? _pttService;

    private bool _isVisible;
    private bool _isMuted;
    private bool _isRecording;
    private bool _isClickThrough;
    private bool _isCollapsed;
    private double _scale = 1.0;
    private bool _hasCustomPosition;
    private string _activeProcessName = string.Empty;
    private string _statusText = "🔴 MIC MUTED";
    private string _backgroundColorBrush = "#D92A1515";
    private string _borderColorBrush = "#80FF453A";
    private string _dotColorBrush = "#FF453A";
    private int _positionX;
    private int _positionY;
    private bool _disposed;

    public const double MinScale = 0.75;
    public const double MaxScale = 1.40;
    public const double ScaleStep = 0.10;

    public event EventHandler<(int X, int Y)>? PositionChanged;
    public event EventHandler<bool>? ClickThroughChanged;
    public event EventHandler? ResetPositionRequested;

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (SetProperty(ref _isVisible, value))
            {
                var settings = _settingsManager.CurrentSettings;
                if (settings.Osd.ShowMicStatusPill != value)
                {
                    settings.Osd.ShowMicStatusPill = value;
                    _settingsManager.SaveSettings(settings);
                }
            }
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        private set => SetProperty(ref _isMuted, value);
    }

    public bool IsRecording
    {
        get => _isRecording;
        private set => SetProperty(ref _isRecording, value);
    }

    public bool IsClickThrough
    {
        get => _isClickThrough;
        set
        {
            if (SetProperty(ref _isClickThrough, value))
            {
                OnPropertyChanged(nameof(CursorStyle));
                OnPropertyChanged(nameof(ClickThroughMenuText));
                ClickThroughChanged?.Invoke(this, value);
            }
        }
    }

    public string CursorStyle => IsClickThrough ? "Arrow" : "Hand";
    public string ClickThroughMenuText => IsClickThrough
        ? Loc.Get("MicPill_DisableClickThrough")
        : Loc.Get("MicPill_EnableClickThrough");

    public bool IsCollapsed
    {
        get => _isCollapsed;
        set
        {
            if (SetProperty(ref _isCollapsed, value))
            {
                OnPropertyChanged(nameof(CollapseMenuText));
                var settings = _settingsManager.CurrentSettings;
                if (settings.Osd.MicPillCollapsed != value)
                {
                    settings.Osd.MicPillCollapsed = value;
                    _settingsManager.SaveSettings(settings);
                }
            }
        }
    }

    public string CollapseMenuText => IsCollapsed
        ? Loc.Get("MicPill_Expand")
        : Loc.Get("MicPill_Collapse");

    public double Scale
    {
        get => _scale;
        set
        {
            double clamped = double.IsNaN(value) ? 1.0 : Math.Round(Math.Clamp(value, MinScale, MaxScale), 2);
            if (SetProperty(ref _scale, clamped))
            {
                var settings = _settingsManager.CurrentSettings;
                if (Math.Abs(settings.Osd.MicPillScale - clamped) > 0.001)
                {
                    settings.Osd.MicPillScale = clamped;
                    _settingsManager.SaveSettings(settings);
                }
            }
        }
    }

    public bool HasCustomPosition => _hasCustomPosition;
    public bool IsSpectrumDockEnabled => _settingsManager.CurrentSettings.DynamicIsland.TaskbarSpectrumDockEnabled;
    public bool IsStreamerHudEnabled => _settingsManager.CurrentSettings.DynamicIsland.StreamerGlassHudEnabled;
    public bool IsStreamerHudCollapsed => _settingsManager.CurrentSettings.DynamicIsland.StreamerHudCollapsed;
    public double StreamerHudScale => _settingsManager.CurrentSettings.DynamicIsland.StreamerHudScale;

    public string ActiveProcessName
    {
        get => _activeProcessName;
        private set => SetProperty(ref _activeProcessName, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set
        {
            if (SetProperty(ref _statusText, value))
            {
                OnPropertyChanged(nameof(Label));
            }
        }
    }

    /// <summary>Localized, emoji-free text shown in the pill (StatusText keeps its legacy format).</summary>
    public string Label
    {
        get
        {
            if (_statusText.Contains("MUTED", StringComparison.Ordinal)) return Loc.Get("MicPill_Muted");
            int paren = _statusText.IndexOf('(');
            return paren >= 0
                ? $"{Loc.Get("MicPill_Live")} · {_statusText.Substring(paren + 1).TrimEnd(')')}"
                : Loc.Get("MicPill_Live");
        }
    }

    public string BackgroundColorBrush
    {
        get => _backgroundColorBrush;
        private set => SetProperty(ref _backgroundColorBrush, value);
    }

    public string BorderColorBrush
    {
        get => _borderColorBrush;
        private set => SetProperty(ref _borderColorBrush, value);
    }

    public string DotColorBrush
    {
        get => _dotColorBrush;
        private set => SetProperty(ref _dotColorBrush, value);
    }

    public int PositionX
    {
        get => _positionX;
        set => SetProperty(ref _positionX, value);
    }

    public int PositionY
    {
        get => _positionY;
        set => SetProperty(ref _positionY, value);
    }

    public MicStatusPillViewModel(
        IAudioDeviceService deviceService,
        IMicrophoneWatcher microphoneWatcher,
        SettingsManager settingsManager,
        Action<Action>? uiDispatcher = null,
        IPushToTalkService? pttService = null)
    {
        _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
        _microphoneWatcher = microphoneWatcher ?? throw new ArgumentNullException(nameof(microphoneWatcher));
        _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
        _dispatch = uiDispatcher ?? (action =>
        {
            if (System.Windows.Application.Current?.Dispatcher != null &&
                !System.Windows.Application.Current.Dispatcher.CheckAccess())
            {
                System.Windows.Application.Current.Dispatcher.BeginInvoke(action);
            }
            else
            {
                action();
            }
        });
        _pttService = pttService;

        var settings = _settingsManager.CurrentSettings;
        _isVisible = settings.Osd.ShowMicStatusPill;
        _isClickThrough = settings.Osd.MicPillClickThrough;
        _isCollapsed = settings.Osd.MicPillCollapsed;
        _scale = Math.Clamp(settings.Osd.MicPillScale, MinScale, MaxScale);

        // Treat null or the legacy top-right hardcoded default (1820, 40) as using the dynamic bottom-right default.
        var savedPos = settings.Osd.MicPillPosition;
        _hasCustomPosition = savedPos != null && !(savedPos.X == 1820 && savedPos.Y == 40);
        _positionX = savedPos?.X ?? 0;
        _positionY = savedPos?.Y ?? 0;

        // Event Subscriptions
        _deviceService.DeviceVolumeChanged += OnDeviceVolumeChanged;
        _deviceService.DefaultDeviceChanged += OnDefaultDeviceChanged;
        _deviceService.DevicesChanged += OnDevicesChanged;
        _microphoneWatcher.MicActiveStateChanged += OnMicActiveStateChanged;

        if (_microphoneWatcher is MicrophoneWatcher mw)
        {
            mw.ActiveProcessesChanged += OnActiveProcessesChanged;
        }

        if (_pttService != null)
        {
            _pttService.PttStateChanged += OnPttStateChanged;
        }

        // Initial state evaluation
        RefreshState();
    }

    public void UpdatePosition(int x, int y)
    {
        _hasCustomPosition = true;
        PositionX = x;
        PositionY = y;

        var settings = _settingsManager.CurrentSettings;
        settings.Osd.MicPillPosition = new Point2D(x, y);
        _settingsManager.SaveSettings(settings);

        PositionChanged?.Invoke(this, (x, y));
    }

    public void ResetPosition()
    {
        _hasCustomPosition = false;
        var settings = _settingsManager.CurrentSettings;
        settings.Osd.MicPillPosition = null;
        _settingsManager.SaveSettings(settings);

        ResetPositionRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleCollapsed()
    {
        IsCollapsed = !IsCollapsed;
    }

    public void AdjustScale(double delta)
    {
        Scale = Scale + delta;
    }

    public void ResetScale()
    {
        Scale = 1.0;
    }

    public void ToggleClickThrough()
    {
        IsClickThrough = !IsClickThrough;
    }

    public void RefreshState()
    {
        _dispatch(() =>
        {
            var defaultMic = _deviceService.GetDefaultDevice(EDataFlow.eCapture);
            bool isMuted = defaultMic?.IsMuted ?? true;

            // Push-To-Talk Override: If PTT enabled and not actively speaking, mic is forced muted
            if (_pttService != null && !_pttService.IsPttActive && _settingsManager.CurrentSettings.Hotkeys.PushToTalk.Enabled)
            {
                isMuted = true;
            }

            string procName = string.Empty;
            bool isRecording = false;

            if (!isMuted)
            {
                var activeProcs = _microphoneWatcher.ActiveMicProcesses;
                if (activeProcs != null && activeProcs.Count > 0)
                {
                    isRecording = true;
                    procName = CleanProcessName(activeProcs[0]);
                }
            }

            IsMuted = isMuted;
            IsRecording = isRecording;
            ActiveProcessName = procName;

            if (isMuted)
            {
                // Red Capsule: Muted State
                StatusText = "🔴 MIC MUTED";
                BackgroundColorBrush = "#D92A1515";
                BorderColorBrush = "#80FF453A";
                DotColorBrush = "#FF453A";
            }
            else
            {
                // Green Capsule: Live / Recording State
                StatusText = isRecording ? $"🟢 LIVE ({procName})" : "🟢 LIVE";
                BackgroundColorBrush = "#D9142E1B";
                BorderColorBrush = "#8030D158";
                DotColorBrush = "#30D158";
            }
        });
    }

    public static string CleanProcessName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        string name = Path.GetFileName(raw.Replace('#', '\\'));
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        // Handle common UWP / Packaged app naming conventions
        if (name.Contains('_'))
        {
            name = name.Split('_')[0];
        }

        if (name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase))
        {
            name = name["Microsoft.".Length..];
        }

        if (name.EndsWith("App", StringComparison.OrdinalIgnoreCase) && name.Length > 3)
        {
            name = name[..^3];
        }

        // Truncate to maximum length of 16 characters for pill readability
        if (name.Length > 16)
        {
            name = name[..14] + "..";
        }

        return name;
    }

    private void OnDeviceVolumeChanged(object? sender, (string DeviceId, float Volume, bool IsMuted) e)
    {
        var defaultMic = _deviceService.GetDefaultDevice(EDataFlow.eCapture);
        if (defaultMic != null && string.Equals(defaultMic.Id, e.DeviceId, StringComparison.OrdinalIgnoreCase))
        {
            RefreshState();
        }
    }

    private void OnDefaultDeviceChanged(object? sender, (string DeviceId, ERole Role) e)
    {
        RefreshState();
    }

    private void OnDevicesChanged(object? sender, EventArgs e)
    {
        RefreshState();
    }

    private void OnMicActiveStateChanged(object? sender, bool e)
    {
        RefreshState();
    }

    private void OnActiveProcessesChanged(object? sender, IReadOnlyList<string> procs)
    {
        RefreshState();
    }

    private void OnPttStateChanged(object? sender, bool isSpeaking)
    {
        RefreshState();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _deviceService.DeviceVolumeChanged -= OnDeviceVolumeChanged;
        _deviceService.DefaultDeviceChanged -= OnDefaultDeviceChanged;
        _deviceService.DevicesChanged -= OnDevicesChanged;
        _microphoneWatcher.MicActiveStateChanged -= OnMicActiveStateChanged;

        if (_microphoneWatcher is MicrophoneWatcher mw)
        {
            mw.ActiveProcessesChanged -= OnActiveProcessesChanged;
        }

        if (_pttService != null)
        {
            _pttService.PttStateChanged -= OnPttStateChanged;
        }
    }
}
