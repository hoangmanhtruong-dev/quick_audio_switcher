using System;
using System.Windows.Threading;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Views;

namespace QuickAudioSwitcher.Services
{
    public class OsdNotificationService : IOsdNotificationService
    {
        private readonly OsdOverlayWindow _overlayWindow;

        public OsdNotificationService(OsdOverlayWindow overlayWindow)
        {
            _overlayWindow = overlayWindow ?? throw new ArgumentNullException(nameof(overlayWindow));
        }

        public void ShowVolume(string title, int percent, bool isMuted, string? iconKey = null)
        {
            _overlayWindow.ShowVolume(title, percent, isMuted);
        }

        public void ShowDeviceSwitch(string deviceName, bool isPlayback)
        {
            _overlayWindow.ShowDeviceSwitch(deviceName, isPlayback);
        }

        public void ShowMicMute(bool isMuted)
        {
            _overlayWindow.ShowMicMute(isMuted);
        }

        public void ShowProfileSwitch(AudioProfile profile)
        {
            _overlayWindow.ShowProfileSwitch(profile);
        }

        public void ShowInfo(string message, Wpf.Ui.Controls.SymbolRegular icon = Wpf.Ui.Controls.SymbolRegular.Info24)
        {
            _overlayWindow.ShowInfo(message, icon);
        }
    }
}
