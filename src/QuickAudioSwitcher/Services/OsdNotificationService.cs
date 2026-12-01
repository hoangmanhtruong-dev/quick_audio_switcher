using System;
using System.Windows.Threading;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Views;

namespace QuickAudioSwitcher.Services
{
    public class OsdNotificationService : IOsdNotificationService
    {
        private readonly OsdOverlayWindow _overlayWindow;
        private readonly DynamicIslandWindow? _island;
        private readonly Func<bool> _isSuppressed;
        private readonly Func<bool>? _tryShowSideEdgeVolume;

        /// <param name="isSuppressed">When true nothing is shown (a game in exclusive fullscreen, a presentation).</param>
        /// <param name="tryShowSideEdgeVolume">When returning true, the Side-Edge Notch handled the volume popup so no duplicate OSD is shown.</param>
        public OsdNotificationService(
            OsdOverlayWindow overlayWindow,
            DynamicIslandWindow? island = null,
            Func<bool>? isSuppressed = null,
            Func<bool>? tryShowSideEdgeVolume = null)
        {
            _overlayWindow = overlayWindow ?? throw new ArgumentNullException(nameof(overlayWindow));
            _island = island;
            _isSuppressed = isSuppressed ?? (() => false);
            _tryShowSideEdgeVolume = tryShowSideEdgeVolume;
        }

        /// <summary>Pro: when the Dynamic Island is switched on (and licensed) it replaces the classic OSD card.</summary>
        private bool UseIsland => _island != null && _island.IsActive;

        public void ShowVolume(string title, int percent, bool isMuted, string? iconKey = null)
        {
            if (_isSuppressed()) return;
            if (_tryShowSideEdgeVolume?.Invoke() == true) return;
            if (UseIsland) _island!.ShowVolume(title, percent, isMuted);
            else _overlayWindow.ShowVolume(title, percent, isMuted);
        }

        public void ShowDeviceSwitch(string deviceName, bool isPlayback, int? batteryPercent = null)
        {
            if (_isSuppressed()) return;
            if (UseIsland) _island!.ShowDeviceSwitch(deviceName, isPlayback, batteryPercent);
            else _overlayWindow.ShowDeviceSwitch(batteryPercent.HasValue ? $"{deviceName} · {batteryPercent}%" : deviceName, isPlayback);
        }

        public void ShowManualDeviceSwitch(string deviceName, bool isPlayback, Action? undo)
        {
            if (undo == null) ShowDeviceSwitch(deviceName, isPlayback);
            else if (!_isSuppressed()) _overlayWindow.ShowDeviceSwitch(deviceName, isPlayback, undo);
        }

        public void ShowMicMute(bool isMuted)
        {
            if (_isSuppressed()) return;
            if (UseIsland) _island!.ShowMicMute(isMuted);
            else _overlayWindow.ShowMicMute(isMuted);
        }

        public void ShowProfileSwitch(AudioProfile profile)
        {
            if (_isSuppressed()) return;
            if (UseIsland) _island!.ShowProfileSwitch(profile);
            else _overlayWindow.ShowProfileSwitch(profile);
        }

        public void ShowInfo(string message, Wpf.Ui.Controls.SymbolRegular icon = Wpf.Ui.Controls.SymbolRegular.Info24)
        {
            if (_isSuppressed()) return;
            if (UseIsland) _island!.ShowInfo(message, icon);
            else _overlayWindow.ShowInfo(message, icon);
        }

        public void ShowChatMix(float balance, int gamePercent, int chatPercent)
        {
            if (_isSuppressed()) return;
            if (UseIsland) _island!.ShowChatMix(balance, gamePercent, chatPercent);
            else _overlayWindow.ShowChatMix(balance, gamePercent, chatPercent);
        }
    }
}
