using QuickAudioSwitcher.Localization;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Views
{
    public partial class OsdOverlayWindow : Window
    {
        private readonly DispatcherTimer _hideTimer;
        private readonly Storyboard _fadeInStoryboard;
        private readonly Storyboard _fadeOutStoryboard;
        private readonly AppSettings? _settings;
        private Action? _undo;

        public OsdOverlayWindow(AppSettings? settings = null)
        {
            _settings = settings;
            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();

            // Fade in animation
            var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(120));
            Storyboard.SetTarget(fadeIn, RootBorder);
            Storyboard.SetTargetProperty(fadeIn, new PropertyPath("Opacity"));
            _fadeInStoryboard = new Storyboard();
            _fadeInStoryboard.Children.Add(fadeIn);

            // Fade out animation
            var fadeOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(200));
            Storyboard.SetTarget(fadeOut, RootBorder);
            Storyboard.SetTargetProperty(fadeOut, new PropertyPath("Opacity"));
            fadeOut.Completed += (s, e) => Visibility = Visibility.Hidden;
            _fadeOutStoryboard = new Storyboard();
            _fadeOutStoryboard.Children.Add(fadeOut);

            _hideTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1500)
            };
            _hideTimer.Tick += (s, e) =>
            {
                _hideTimer.Stop();
                SetUndo(null);
                _fadeOutStoryboard.Begin();
            };

            Loaded += (s, e) => UpdatePosition();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            nint hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = Win32Native.GetWindowLong(hwnd, Win32Native.GWL_EXSTYLE);
            
            // WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT
            int newExStyle = exStyle | 
                             Win32Native.WS_EX_TOPMOST | 
                             Win32Native.WS_EX_TOOLWINDOW | 
                             Win32Native.WS_EX_NOACTIVATE | 
                             Win32Native.WS_EX_TRANSPARENT;
            
            Win32Native.SetWindowLong(hwnd, Win32Native.GWL_EXSTYLE, newExStyle);
        }

        public void PositionTopCenter() => UpdatePosition();

        public void UpdatePosition()
        {
            double screenWidth = SystemParameters.WorkArea.Width;
            double screenHeight = SystemParameters.WorkArea.Height;
            double workLeft = SystemParameters.WorkArea.Left;
            double workTop = SystemParameters.WorkArea.Top;

            string pos = _settings?.Osd?.Position ?? "TopCenter";
            switch (pos)
            {
                case "TopLeft":
                    Left = workLeft + 40;
                    Top = workTop + 60;
                    break;
                case "TopRight":
                    Left = workLeft + screenWidth - Width - 40;
                    Top = workTop + 60;
                    break;
                case "BottomCenter":
                    Left = workLeft + (screenWidth - Width) / 2.0;
                    Top = workTop + screenHeight - (ActualHeight > 0 ? ActualHeight : 88) - 60;
                    break;
                case "BottomRight":
                    Left = workLeft + screenWidth - Width - 40;
                    Top = workTop + screenHeight - (ActualHeight > 0 ? ActualHeight : 88) - 60;
                    break;
                case "TopCenter":
                default:
                    Left = workLeft + (screenWidth - Width) / 2.0;
                    Top = workTop + 60;
                    break;
            }
        }

        private void SetUndo(Action? undo)
        {
            _undo = undo;
            UndoButton.Visibility = undo == null ? Visibility.Collapsed : Visibility.Visible;
            nint hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == 0) return;
            int style = Win32Native.GetWindowLong(hwnd, Win32Native.GWL_EXSTYLE);
            style = undo == null ? style | Win32Native.WS_EX_TRANSPARENT : style & ~Win32Native.WS_EX_TRANSPARENT;
            Win32Native.SetWindowLong(hwnd, Win32Native.GWL_EXSTYLE, style);
        }

        private void OnUndoClick(object sender, RoutedEventArgs e)
        {
            var undo = _undo;
            SetUndo(null);
            _hideTimer.Stop();
            _fadeOutStoryboard.Begin();
            undo?.Invoke();
        }

        private void BeginDisplay(Action? undo = null)
        {
            if (_settings != null && !_settings.Osd.Enabled)
            {
                return;
            }

            UpdatePosition();

            int duration = _settings?.Osd.DurationMs ?? 1500;
            _hideTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(duration, undo == null ? 500 : 5000, 10000));

            Visibility = Visibility.Visible;
            SetUndo(undo);
            _fadeInStoryboard.Begin();
            _hideTimer.Start();
        }

        private void SetTone(string brushKey)
        {
            // Default layout: title left, value right, progress bar below.
            ProgressTrack.Visibility = Visibility.Visible;
            System.Windows.Controls.Grid.SetRow(ValueText, 0);
            System.Windows.Controls.Grid.SetColumn(ValueText, 1);
            System.Windows.Controls.Grid.SetColumnSpan(ValueText, 1);
            ValueText.HorizontalAlignment = HorizontalAlignment.Right;
            ValueText.MaxWidth = 190;
            ValueText.TextWrapping = TextWrapping.NoWrap;
            var brush = (TryFindResource(brushKey) as System.Windows.Media.Brush)
                        ?? System.Windows.Media.Brushes.DodgerBlue;
            VolumeProgress.Foreground = brush;
            Icon.Foreground = brushKey == "AccentFillColorDefaultBrush"
                ? (TryFindResource("TextFillColorPrimaryBrush") as System.Windows.Media.Brush ?? brush)
                : brush;
        }

        private const string Accent = "AccentFillColorDefaultBrush";
        private const string Critical = "SystemFillColorCriticalBrush";
        private const string Success = "SystemFillColorSuccessBrush";

        public void ShowVolume(string title, int percent, bool isMuted)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_settings != null && !_settings.Osd.Enabled) return;
                _fadeOutStoryboard.Stop();
                _hideTimer.Stop();

                TitleText.Text = title;
                ValueText.Text = isMuted ? Loc.Get("Common_Muted") : $"{percent}%";
                VolumeProgress.Value = isMuted ? 0 : percent;
                Icon.Symbol = isMuted || percent == 0
                    ? Wpf.Ui.Controls.SymbolRegular.SpeakerMute24
                    : percent < 34 ? Wpf.Ui.Controls.SymbolRegular.Speaker024
                    : percent < 67 ? Wpf.Ui.Controls.SymbolRegular.Speaker124
                    : Wpf.Ui.Controls.SymbolRegular.Speaker224;
                SetTone(isMuted ? Critical : Accent);

                BeginDisplay();
            });
        }

        public void ShowDeviceSwitch(string deviceName, bool isPlayback, Action? undo = null)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_settings != null && !_settings.Osd.Enabled) return;
                _fadeOutStoryboard.Stop();
                _hideTimer.Stop();

                Icon.Symbol = isPlayback ? Wpf.Ui.Controls.SymbolRegular.Speaker224 : Wpf.Ui.Controls.SymbolRegular.Mic24;
                TitleText.Text = Loc.Get(isPlayback ? "Osd_Playback" : "Osd_Capture");
                ValueText.Text = deviceName;
                VolumeProgress.Value = 100;
                SetTone(Accent);

                BeginDisplay(undo);
            });
        }

        public void ShowMicMute(bool isMuted)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_settings != null && !_settings.Osd.Enabled) return;
                _fadeOutStoryboard.Stop();
                _hideTimer.Stop();

                Icon.Symbol = isMuted ? Wpf.Ui.Controls.SymbolRegular.MicOff24 : Wpf.Ui.Controls.SymbolRegular.Mic24;
                TitleText.Text = Loc.Get("Common_Microphone");
                ValueText.Text = Loc.Get(isMuted ? "Osd_MicMuted" : "Osd_MicLive");
                VolumeProgress.Value = 100;
                SetTone(isMuted ? Critical : Success);

                BeginDisplay();
            });
        }

        public void ShowInfo(string message, Wpf.Ui.Controls.SymbolRegular icon)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_settings != null && !_settings.Osd.Enabled) return;
                _fadeOutStoryboard.Stop();
                _hideTimer.Stop();

                SetTone(Accent);
                ProgressTrack.Visibility = Visibility.Collapsed;
                // Info layout: app name on top, the message below using the full width (wraps to 2 lines).
                System.Windows.Controls.Grid.SetRow(ValueText, 1);
                System.Windows.Controls.Grid.SetColumn(ValueText, 0);
                System.Windows.Controls.Grid.SetColumnSpan(ValueText, 2);
                ValueText.HorizontalAlignment = HorizontalAlignment.Left;
                ValueText.MaxWidth = 260;
                ValueText.TextWrapping = TextWrapping.Wrap;
                Icon.Symbol = icon;
                Icon.Foreground = (TryFindResource(Accent) as System.Windows.Media.Brush) ?? Icon.Foreground;
                TitleText.Text = "Quick Audio Switcher";
                ValueText.Text = message;

                BeginDisplay();
            });
        }

        public void ShowProfileSwitch(AudioProfile profile)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_settings != null && !_settings.Osd.Enabled) return;
                _fadeOutStoryboard.Stop();
                _hideTimer.Stop();

                Icon.Symbol = profile.Icon switch
                {
                    "Headset" or "Headphones" => Wpf.Ui.Controls.SymbolRegular.Headphones24,
                    "Speaker" or "Speakers" => Wpf.Ui.Controls.SymbolRegular.Speaker224,
                    "Mic" or "Microphone" => Wpf.Ui.Controls.SymbolRegular.Mic24,
                    "GameController" => Wpf.Ui.Controls.SymbolRegular.Games24,
                    _ => Wpf.Ui.Controls.SymbolRegular.Options24
                };
                TitleText.Text = Loc.Get("Osd_Profile");
                ValueText.Text = profile.Name;
                VolumeProgress.Value = Math.Clamp(profile.DefaultOutputVolume, 0, 100);
                SetTone(Accent);

                BeginDisplay();
            });
        }

        public void ShowChatMix(float balance, int gamePercent, int chatPercent)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_settings != null && !_settings.Osd.Enabled) return;
                _fadeOutStoryboard.Stop();
                _hideTimer.Stop();

                Icon.Symbol = Wpf.Ui.Controls.SymbolRegular.Games24;
                TitleText.Text = "Chat-Mix";
                ValueText.Text = $"🎮 {gamePercent}% | {chatPercent}% 🎧";
                VolumeProgress.Value = Math.Clamp((balance + 1.0f) * 50f, 0, 100);
                SetTone(Accent);

                BeginDisplay();
            });
        }
    }
}
