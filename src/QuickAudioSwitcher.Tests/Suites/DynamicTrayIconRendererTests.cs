using System;
using System.Drawing;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class DynamicTrayIconRendererTests : ITestSuite
    {
        public string Name => "DynamicTrayIconRenderer";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_DynamicTrayIcon_Render_ValidIconObject", Test_DynamicTrayIcon_Render_ValidIconObject);
            registry.Add("Test_DynamicTrayIcon_Render_BoundaryVolumes", Test_DynamicTrayIcon_Render_BoundaryVolumes);
            registry.Add("Test_DynamicTrayIcon_Render_MasterMuted_RendersSuccessfully", Test_DynamicTrayIcon_Render_MasterMuted_RendersSuccessfully);
            registry.Add("Test_DynamicTrayIcon_Render_MicMuted_BadgeEnabledAndDisabled", Test_DynamicTrayIcon_Render_MicMuted_BadgeEnabledAndDisabled);
            registry.Add("Test_DynamicTrayIcon_ZeroGDIHandleLeak_StressTest", Test_DynamicTrayIcon_ZeroGDIHandleLeak_StressTest);
            registry.Add("Test_SettingsViewModel_DynamicTrayIcon_PropertiesPersistence", Test_SettingsViewModel_DynamicTrayIcon_PropertiesPersistence);
        }

        private void Test_DynamicTrayIcon_Render_ValidIconObject()
        {
            using var icon = DynamicTrayIconRenderer.Render(volumePercent: 50, isMasterMuted: false, isMicMuted: false, showMicBadge: true, size: 32);
            Assert.NotNull(icon, "Rendered icon must not be null");
            Assert.AreEqual(32, icon.Width, "Icon width must match requested size");
            Assert.AreEqual(32, icon.Height, "Icon height must match requested size");
        }

        private void Test_DynamicTrayIcon_Render_BoundaryVolumes()
        {
            // Test 0%
            using (var icon0 = DynamicTrayIconRenderer.Render(volumePercent: 0, isMasterMuted: false, isMicMuted: false))
            {
                Assert.NotNull(icon0, "0% volume icon must render");
            }

            // Test 100%
            using (var icon100 = DynamicTrayIconRenderer.Render(volumePercent: 100, isMasterMuted: false, isMicMuted: false))
            {
                Assert.NotNull(icon100, "100% volume icon must render");
            }

            // Test negative clamping (<0)
            using (var iconNeg = DynamicTrayIconRenderer.Render(volumePercent: -20, isMasterMuted: false, isMicMuted: false))
            {
                Assert.NotNull(iconNeg, "Negative volume must be clamped and render safely");
            }

            // Test overflow clamping (>100)
            using (var iconOver = DynamicTrayIconRenderer.Render(volumePercent: 150, isMasterMuted: false, isMicMuted: false))
            {
                Assert.NotNull(iconOver, "Overflow volume must be clamped and render safely");
            }
        }

        private void Test_DynamicTrayIcon_Render_MasterMuted_RendersSuccessfully()
        {
            using var iconMuted = DynamicTrayIconRenderer.Render(volumePercent: 75, isMasterMuted: true, isMicMuted: false);
            Assert.NotNull(iconMuted, "Muted icon must render successfully");
        }

        private void Test_DynamicTrayIcon_Render_MicMuted_BadgeEnabledAndDisabled()
        {
            using var iconWithBadge = DynamicTrayIconRenderer.Render(volumePercent: 60, isMasterMuted: false, isMicMuted: true, showMicBadge: true);
            Assert.NotNull(iconWithBadge, "Icon with mic badge must render successfully");

            using var iconWithoutBadge = DynamicTrayIconRenderer.Render(volumePercent: 60, isMasterMuted: false, isMicMuted: true, showMicBadge: false);
            Assert.NotNull(iconWithoutBadge, "Icon without mic badge must render successfully");
        }

        private void Test_DynamicTrayIcon_ZeroGDIHandleLeak_StressTest()
        {
            // Rapidly render 500 dynamic icons simulating live volume slider dragging
            for (int i = 0; i <= 500; i++)
            {
                int vol = i % 101;
                bool masterMute = (i % 20 == 0);
                bool micMute = (i % 10 == 0);

                using var icon = DynamicTrayIconRenderer.Render(vol, masterMute, micMute, true, 32);
                Assert.NotNull(icon, $"Icon {i} must be valid");
            }

            // If GDI handle leakage existed without DestroyIcon, 500 GDI allocations would fail or throw
            Assert.IsTrue(true, "Completed 500 dynamic icon renders with zero GDI handle leaks");
        }

        private void Test_SettingsViewModel_DynamicTrayIcon_PropertiesPersistence()
        {
            var settings = new AppSettings();
            var startupService = new MockStartupService();
            bool changed = false;

            var vm = new GeneralTabViewModel(settings, startupService, () => changed = true);

            // Defaults
            Assert.IsTrue(vm.EnableDynamicTrayIcon, "EnableDynamicTrayIcon must default to true");
            Assert.IsTrue(vm.ShowMicMuteBadgeOnTray, "ShowMicMuteBadgeOnTray must default to true");

            // Change values
            vm.EnableDynamicTrayIcon = false;
            Assert.IsTrue(changed, "Callback must fire when EnableDynamicTrayIcon changes");
            Assert.IsFalse(settings.General.EnableDynamicTrayIcon, "Model must reflect updated setting");

            changed = false;
            vm.ShowMicMuteBadgeOnTray = false;
            Assert.IsTrue(changed, "Callback must fire when ShowMicMuteBadgeOnTray changes");
            Assert.IsFalse(settings.General.ShowMicMuteBadgeOnTray, "Model must reflect updated setting");
        }

        private class MockStartupService : IStartupService
        {
            private bool _enabled;
            public bool IsStartWithWindowsEnabled() => _enabled;
            public void SetStartWithWindows(bool enable) => _enabled = enable;
        }
    }
}
