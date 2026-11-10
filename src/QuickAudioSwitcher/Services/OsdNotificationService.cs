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

        public OsdNotificationService(OsdOverlayWindow overlayWindow, DynamicIslandWindow? island = null)
        {
            _overlayWindow = overlayWindow ?? throw new ArgumentNullException(nameof(overlayWindow));
            _island = island;
        }

        /// <summary>Pro: when the Dynamic Island is switched on (and licensed) it replaces the classic OSD card.</summary>
        private bool UseIsland => _island != null && _island.IsActive;

        public void ShowVolume(string title, int percent, bool isMuted, string? iconKey = null)
        {
            if (UseIsland) _island!.ShowVolume(title, percent, isMuted);
            else _overlayWindow.ShowVolume(title, percent, isMuted);
        }

        public void ShowDeviceSwitch(string deviceName, bool isPlayback)
        {
            if (UseIsland) _island!.ShowDeviceSwitch(deviceName, isPlayback);
            else _overlayWindow.ShowDeviceSwitch(deviceName, isPlayback);
        }

        public void ShowMicMute(bool isMuted)
        {
            if (UseIsland) _island!.ShowMicMute(isMuted);
            else _overlayWindow.ShowMicMute(isMuted);
        }

        public void ShowProfileSwitch(AudioProfile profile)
        {
            if (UseIsland) _island!.ShowProfileSwitch(profile);
            else _overlayWindow.ShowProfileSwitch(profile);
        }

        public void ShowInfo(string message, Wpf.Ui.Controls.SymbolRegular icon = Wpf.Ui.Controls.SymbolRegular.Info24)
        {
            if (UseIsland) _island!.ShowInfo(message, icon);
            else _overlayWindow.ShowInfo(message, icon);
        }
    }
}
