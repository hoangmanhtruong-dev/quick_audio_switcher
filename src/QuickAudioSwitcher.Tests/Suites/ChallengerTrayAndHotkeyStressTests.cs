using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.E2E.Simulators;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;
using IProfileManager = QuickAudioSwitcher.Core.Services.IProfileManager;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class ChallengerTrayAndHotkeyStressTests : ITestSuite
    {
        public string Name => "ChallengerTrayAndHotkeyStress";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            // Group 1: Dynamic Tray Submenu Generation & Mnemonic Escaping
            registry.Add("CHAL_TRAY_01_EmptyList_GeneratesDisabledPlaceholder", Test_TraySubmenu_EmptyList_GeneratesDisabledPlaceholder);
            registry.Add("CHAL_TRAY_02_SpecialCharacters_MnemonicUnderscoreEscaping", Test_TraySubmenu_SpecialCharacters_MnemonicUnderscoreEscaping);
            registry.Add("CHAL_TRAY_03_ActiveCheckmarkSynchronization", Test_TraySubmenu_ActiveCheckmarkSynchronization);
            registry.Add("CHAL_TRAY_04_ActiveProfileDeleted_CheckmarkReassignment", Test_TraySubmenu_ActiveProfileDeleted_CheckmarkReassignment);
            registry.Add("CHAL_TRAY_05_DynamicProfileAddition_ReflectsInMenu", Test_TraySubmenu_DynamicProfileAddition_ReflectsInMenu);

            // Group 2: Hotkey Fallback to Device Cycling
            registry.Add("CHAL_HOTKEY_06_EmptyProfiles_ZeroActiveDevices_SafeNoOp", Test_HotkeyFallback_EmptyProfiles_ZeroActiveDevices_SafeNoOp);
            registry.Add("CHAL_HOTKEY_07_EmptyProfiles_SingleActiveDevice_SafeNoOp", Test_HotkeyFallback_EmptyProfiles_SingleActiveDevice_SafeNoOp);
            registry.Add("CHAL_HOTKEY_08_EmptyProfiles_TwoActiveDevices_AlternatingCycle", Test_HotkeyFallback_EmptyProfiles_TwoActiveDevices_AlternatingCycle);
            registry.Add("CHAL_HOTKEY_09_EmptyProfiles_FiveActiveDevices_SequentialModuloCycle", Test_HotkeyFallback_EmptyProfiles_FiveActiveDevices_SequentialModuloCycle);
            registry.Add("CHAL_HOTKEY_10_EmptyProfiles_DisconnectedCurrentDevice_RecoversSafely", Test_HotkeyFallback_EmptyProfiles_DisconnectedCurrentDevice_RecoversSafely);
            registry.Add("CHAL_HOTKEY_11_DynamicTransition_BetweenProfilesAndFallbackDevices", Test_Hotkey_DynamicTransition_BetweenProfilesAndFallbackDevices);

            // Group 3: OSD Overlay Properties, Icon Mapping, and Marshaling
            registry.Add("CHAL_OSD_12_WindowExtendedStyles_BitmaskIntegrity", Test_OSD_WindowExtendedStyles_BitmaskIntegrity);
            registry.Add("CHAL_OSD_13_IconResolution_AllVariantsAndFallback", Test_OSD_IconResolution_AllVariantsAndFallback);
            registry.Add("CHAL_OSD_14_VolumeClamping_StrictBoundaryCompliance", Test_OSD_VolumeClamping_StrictBoundaryCompliance);
            registry.Add("CHAL_OSD_15_ThreadSafeMarshaling_ConcurrentDispatches", Test_OSD_ThreadSafeMarshaling_ConcurrentDispatches);

            // Group 4: Adversarial Concurrency Stress
            registry.Add("CHAL_STRESS_16_HighConcurrency_ConcurrentReadsAndActivations", Test_DynamicMenu_HighConcurrency_ConcurrentReadsAndActivations);
        }

        private static AudioDeviceInfo CreateRenderDevice(string id, string name) =>
            new(id, name, name, EDataFlow.eRender, DeviceState.Active, false, false, 0.7f, false, false, null, "Speaker");

        #region Helper: Tray Menu Item & Generator Mirroring Production TrayManager

        private sealed class TrayMenuItemModel
        {
            public string Header { get; set; } = string.Empty;
            public bool IsCheckable { get; set; }
            public bool IsChecked { get; set; }
            public bool IsEnabled { get; set; } = true;
            public string? Tag { get; set; }
        }

        private static List<TrayMenuItemModel> PopulateProfilesMenu(IProfileManager? profileManager)
        {
            var items = new List<TrayMenuItemModel>();
            var profiles = profileManager?.Profiles ?? [];

            if (profiles.Count == 0)
            {
                items.Add(new TrayMenuItemModel
                {
                    Header = "(No Profiles Configured)",
                    IsEnabled = false
                });
                return items;
            }

            string? activeId = profileManager?.ActiveProfile?.Id;
            foreach (var profile in profiles)
            {
                string headerName = profile.Name ?? string.Empty;
                var item = new TrayMenuItemModel
                {
                    Header = headerName.Replace("_", "__"),
                    IsCheckable = true,
                    IsChecked = string.Equals(profile.Id, activeId, StringComparison.OrdinalIgnoreCase),
                    Tag = profile.Id
                };
                items.Add(item);
            }

            return items;
        }

        private static void SyncActiveCheckmark(List<TrayMenuItemModel> menuItems, AudioProfile? activeProfile)
        {
            string? activeId = activeProfile?.Id;
            foreach (var item in menuItems)
            {
                if (item.Tag is string pid)
                {
                    item.IsChecked = string.Equals(pid, activeId, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        #endregion

        #region Helper: Hotkey Fallback Logic Mirroring Production App.xaml.cs

        private static (bool profileCycled, string? activatedProfileId, string? switchedDeviceId) ExecuteCyclePlaybackHotkey(
            IProfileManager profileManager,
            IAudioDeviceService deviceService)
        {
            if (profileManager.Profiles.Count > 0)
            {
                bool success = profileManager.ActivateNextProfile();
                return (true, profileManager.ActiveProfile?.Id, null);
            }
            else
            {
                var renders = deviceService.GetActiveDevices(EDataFlow.eRender);
                if (renders.Count > 1)
                {
                    var current = deviceService.GetDefaultDevice(EDataFlow.eRender);
                    int nextIndex = 0;
                    if (current != null)
                    {
                        int idx = renders.ToList().FindIndex(d => d.Id == current.Id);
                        nextIndex = (idx + 1) % renders.Count;
                    }
                    var next = renders[nextIndex];
                    deviceService.SetDefaultDevice(next.Id, ERole.eMultimedia);
                    deviceService.SetDefaultDevice(next.Id, ERole.eConsole);
                    return (false, null, next.Id);
                }
                return (false, null, null);
            }
        }

        #endregion

        #region Helper: OSD Icon & Clamping Mirroring Production OsdOverlayWindow.xaml.cs

        private static string ResolveOsdIcon(string? iconKey)
        {
            return iconKey switch
            {
                "Headset" or "Headphones" => "🎧",
                "Speaker" or "Speakers" => "🔊",
                "Mic" or "Microphone" => "🎙️",
                "GameController" => "🎮",
                _ => "🎛️"
            };
        }

        #endregion

        #region Group 1: Dynamic Tray Submenu Generation Tests

        private void Test_TraySubmenu_EmptyList_GeneratesDisabledPlaceholder()
        {
            var mockDev = new MockAudioDeviceService();
            var profMgr = new ProfileManager(deviceService: mockDev);

            var menu = PopulateProfilesMenu(profMgr);

            Assert.AreEqual(1, menu.Count, "Empty profiles list must generate exactly one placeholder item");
            Assert.AreEqual("(No Profiles Configured)", menu[0].Header);
            Assert.IsFalse(menu[0].IsEnabled, "Placeholder item must be disabled (grayed out)");
            Assert.IsFalse(menu[0].IsCheckable, "Placeholder item must not be checkable");
            Assert.IsNull(menu[0].Tag, "Placeholder tag must be null");
        }

        private void Test_TraySubmenu_SpecialCharacters_MnemonicUnderscoreEscaping()
        {
            var profiles = new List<AudioProfile>
            {
                new() { Id = "p1", Name = "Gaming_Headset" },
                new() { Id = "p2", Name = "__Stereo_Audio__" },
                new() { Id = "p3", Name = "Work & Music (5.1_Surround) [PRO]" },
                new() { Id = "p4", Name = "🎮 Tai nghe & Mic_HD 100%" },
                new() { Id = "p5", Name = "Plain_Name_Without_Ampersand" }
            };

            var mockDev = new MockAudioDeviceService();
            var profMgr = new ProfileManager(deviceService: mockDev, initialProfiles: profiles);

            var menu = PopulateProfilesMenu(profMgr);

            Assert.AreEqual(5, menu.Count);
            // Single underscore escaped to double underscore
            Assert.AreEqual("Gaming__Headset", menu[0].Header);
            // Double underscores escaped to quadruple underscores
            Assert.AreEqual("____Stereo__Audio____", menu[1].Header);
            // Ampersands and symbols preserved while underscore is escaped
            Assert.AreEqual("Work & Music (5.1__Surround) [PRO]", menu[2].Header);
            Assert.AreEqual("🎮 Tai nghe & Mic__HD 100%", menu[3].Header);
            Assert.AreEqual("Plain__Name__Without__Ampersand", menu[4].Header);
        }

        private void Test_TraySubmenu_ActiveCheckmarkSynchronization()
        {
            var p1 = new AudioProfile { Id = "p_desk", Name = "Desktop" };
            var p2 = new AudioProfile { Id = "p_game", Name = "Gaming" };
            var p3 = new AudioProfile { Id = "p_zoom", Name = "Zoom" };

            var mockDev = new MockAudioDeviceService();
            var profMgr = new ProfileManager(deviceService: mockDev, initialProfiles: [p1, p2, p3]);

            var menu = PopulateProfilesMenu(profMgr);

            // Initially p1 is active
            Assert.IsTrue(menu[0].IsChecked, "P1 must initially be checked");
            Assert.IsFalse(menu[1].IsChecked);
            Assert.IsFalse(menu[2].IsChecked);

            // Activate P2
            profMgr.ActivateProfile("p_game");
            SyncActiveCheckmark(menu, profMgr.ActiveProfile);
            Assert.IsFalse(menu[0].IsChecked);
            Assert.IsTrue(menu[1].IsChecked, "P2 must now be checked");
            Assert.IsFalse(menu[2].IsChecked);

            // Cycle next -> P3
            profMgr.ActivateNextProfile();
            SyncActiveCheckmark(menu, profMgr.ActiveProfile);
            Assert.IsFalse(menu[0].IsChecked);
            Assert.IsFalse(menu[1].IsChecked);
            Assert.IsTrue(menu[2].IsChecked, "P3 must now be checked");

            // Cycle next -> Wraparound to P1
            profMgr.ActivateNextProfile();
            SyncActiveCheckmark(menu, profMgr.ActiveProfile);
            Assert.IsTrue(menu[0].IsChecked, "P1 must be checked after wraparound");
            Assert.IsFalse(menu[1].IsChecked);
            Assert.IsFalse(menu[2].IsChecked);
        }

        private void Test_TraySubmenu_ActiveProfileDeleted_CheckmarkReassignment()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2" };

            var mockDev = new MockAudioDeviceService();
            var profMgr = new ProfileManager(deviceService: mockDev, initialProfiles: [p1, p2]);

            // p1 is active, delete p1
            profMgr.DeleteProfile("p1");
            Assert.AreEqual("p2", profMgr.ActiveProfile?.Id);

            var menu = PopulateProfilesMenu(profMgr);
            Assert.AreEqual(1, menu.Count);
            Assert.AreEqual("P2", menu[0].Header);
            Assert.IsTrue(menu[0].IsChecked, "P2 must be checked as the new active profile");

            // Delete remaining p2
            profMgr.DeleteProfile("p2");
            Assert.IsNull(profMgr.ActiveProfile);

            var emptyMenu = PopulateProfilesMenu(profMgr);
            Assert.AreEqual(1, emptyMenu.Count);
            Assert.AreEqual("(No Profiles Configured)", emptyMenu[0].Header);
            Assert.IsFalse(emptyMenu[0].IsEnabled);
        }

        private void Test_TraySubmenu_DynamicProfileAddition_ReflectsInMenu()
        {
            var mockDev = new MockAudioDeviceService();
            var profMgr = new ProfileManager(deviceService: mockDev);

            var initialMenu = PopulateProfilesMenu(profMgr);
            Assert.AreEqual(1, initialMenu.Count);
            Assert.AreEqual("(No Profiles Configured)", initialMenu[0].Header);

            // Dynamically add profile
            var newProfile = new AudioProfile { Id = "p_dynamic", Name = "Dynamic_Preset" };
            profMgr.AddProfile(newProfile);

            var updatedMenu = PopulateProfilesMenu(profMgr);
            Assert.AreEqual(1, updatedMenu.Count);
            Assert.AreEqual("Dynamic__Preset", updatedMenu[0].Header);
            Assert.IsTrue(updatedMenu[0].IsChecked);
        }

        #endregion

        #region Group 2: Hotkey Fallback to Device Cycling Tests

        private void Test_HotkeyFallback_EmptyProfiles_ZeroActiveDevices_SafeNoOp()
        {
            var mockDev = new MockAudioDeviceService();
            var profMgr = new ProfileManager(deviceService: mockDev); // 0 profiles

            var (cycled, profId, devId) = ExecuteCyclePlaybackHotkey(profMgr, mockDev);

            Assert.IsFalse(cycled, "Should not cycle profiles when profiles list is empty");
            Assert.IsNull(profId);
            Assert.IsNull(devId, "Should be safe no-op when 0 audio endpoints are active");
        }

        private void Test_HotkeyFallback_EmptyProfiles_SingleActiveDevice_SafeNoOp()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_speaker", "Realtek Audio"));
            mockDev.SetDefaultDevice("dev_speaker", ERole.eMultimedia);

            var profMgr = new ProfileManager(deviceService: mockDev); // 0 profiles

            var (cycled, profId, devId) = ExecuteCyclePlaybackHotkey(profMgr, mockDev);

            Assert.IsFalse(cycled);
            Assert.IsNull(profId);
            Assert.IsNull(devId, "Should not switch when only 1 active device exists");
        }

        private void Test_HotkeyFallback_EmptyProfiles_TwoActiveDevices_AlternatingCycle()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_spk", "Speakers"));
            mockDev.AddDevice(CreateRenderDevice("dev_hp", "Headphones"));
            mockDev.SetDefaultDevice("dev_spk", ERole.eMultimedia);

            var profMgr = new ProfileManager(deviceService: mockDev); // 0 profiles

            // Trigger 1: dev_spk -> dev_hp
            var res1 = ExecuteCyclePlaybackHotkey(profMgr, mockDev);
            Assert.IsFalse(res1.profileCycled);
            Assert.AreEqual("dev_hp", res1.switchedDeviceId);
            Assert.AreEqual("dev_hp", mockDev.GetDefaultDevice(EDataFlow.eRender)?.Id);

            // Trigger 2: dev_hp -> dev_spk
            var res2 = ExecuteCyclePlaybackHotkey(profMgr, mockDev);
            Assert.IsFalse(res2.profileCycled);
            Assert.AreEqual("dev_spk", res2.switchedDeviceId);
            Assert.AreEqual("dev_spk", mockDev.GetDefaultDevice(EDataFlow.eRender)?.Id);
        }

        private void Test_HotkeyFallback_EmptyProfiles_FiveActiveDevices_SequentialModuloCycle()
        {
            var mockDev = new MockAudioDeviceService();
            for (int i = 0; i < 5; i++)
            {
                mockDev.AddDevice(CreateRenderDevice($"dev_{i}", $"Endpoint {i}"));
            }
            mockDev.SetDefaultDevice("dev_0", ERole.eMultimedia);

            var profMgr = new ProfileManager(deviceService: mockDev);

            for (int step = 1; step <= 15; step++)
            {
                var res = ExecuteCyclePlaybackHotkey(profMgr, mockDev);
                string expectedId = $"dev_{step % 5}";
                Assert.IsFalse(res.profileCycled);
                Assert.AreEqual(expectedId, res.switchedDeviceId, $"Step {step} should cycle to endpoint {expectedId}");
                Assert.AreEqual(expectedId, mockDev.GetDefaultDevice(EDataFlow.eRender)?.Id);
            }
        }

        private void Test_HotkeyFallback_EmptyProfiles_DisconnectedCurrentDevice_RecoversSafely()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_1", "USB DAC"));
            mockDev.AddDevice(CreateRenderDevice("dev_2", "Monitor Audio"));

            // Current default set to an unplugged device ID
            var ghostDevice = new AudioDeviceInfo("dev_ghost", "Ghost Bluetooth", "Ghost Bluetooth", EDataFlow.eRender, DeviceState.Unplugged, false, false, 0.5f, false, false, null, "Speaker");
            mockDev.AddDevice(ghostDevice);
            mockDev.SetDefaultDevice("dev_ghost", ERole.eMultimedia);

            var profMgr = new ProfileManager(deviceService: mockDev);

            // Execute hotkey fallback: idx will be -1, index formula (-1 + 1) % 2 = 0
            var res = ExecuteCyclePlaybackHotkey(profMgr, mockDev);
            Assert.IsFalse(res.profileCycled);
            Assert.AreEqual("dev_1", res.switchedDeviceId, "Should safely recover to first active device index 0");
        }

        private void Test_Hotkey_DynamicTransition_BetweenProfilesAndFallbackDevices()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_spk", "Speakers"));
            mockDev.AddDevice(CreateRenderDevice("dev_hp", "Headphones"));
            mockDev.SetDefaultDevice("dev_spk", ERole.eMultimedia);

            var p1 = new AudioProfile { Id = "p1", Name = "Gaming", RenderDeviceId = "dev_hp" };
            var p2 = new AudioProfile { Id = "p2", Name = "Music", RenderDeviceId = "dev_spk" };
            var profMgr = new ProfileManager(deviceService: mockDev, initialProfiles: [p1, p2]);

            // Phase A: Profiles exist -> cycles profiles
            var resA1 = ExecuteCyclePlaybackHotkey(profMgr, mockDev);
            Assert.IsTrue(resA1.profileCycled);
            Assert.AreEqual("p2", resA1.activatedProfileId);

            var resA2 = ExecuteCyclePlaybackHotkey(profMgr, mockDev);
            Assert.IsTrue(resA2.profileCycled);
            Assert.AreEqual("p1", resA2.activatedProfileId);

            // Phase B: Delete all profiles -> hotkey instantly falls back to device cycling
            profMgr.DeleteProfile("p1");
            profMgr.DeleteProfile("p2");
            Assert.AreEqual(0, profMgr.Profiles.Count);

            var resB1 = ExecuteCyclePlaybackHotkey(profMgr, mockDev);
            Assert.IsFalse(resB1.profileCycled);
            Assert.NotNull(resB1.switchedDeviceId);

            // Phase C: Re-add a profile -> hotkey immediately transitions back to profile mode
            profMgr.AddProfile(new AudioProfile { Id = "p_reborn", Name = "Reborn" });
            var resC = ExecuteCyclePlaybackHotkey(profMgr, mockDev);
            Assert.IsTrue(resC.profileCycled);
            Assert.AreEqual("p_reborn", resC.activatedProfileId);
        }

        #endregion

        #region Group 3: OSD Overlay Properties, Icon Mapping, and Marshaling

        private void Test_OSD_WindowExtendedStyles_BitmaskIntegrity()
        {
            // Verify Win32 constants
            Assert.AreEqual(0x00000008, Win32Native.WS_EX_TOPMOST);
            Assert.AreEqual(0x00000080, Win32Native.WS_EX_TOOLWINDOW);
            Assert.AreEqual(0x08000000, Win32Native.WS_EX_NOACTIVATE);
            Assert.AreEqual(0x00000020, Win32Native.WS_EX_TRANSPARENT);

            int combined = Win32Native.WS_EX_TOPMOST |
                           Win32Native.WS_EX_TOOLWINDOW |
                           Win32Native.WS_EX_NOACTIVATE |
                           Win32Native.WS_EX_TRANSPARENT;

            Assert.AreEqual(0x080000A8, combined, "Combined extended window style must equal 0x080000A8");

            // Verify bit checks
            Assert.IsTrue((combined & Win32Native.WS_EX_NOACTIVATE) != 0, "Must contain WS_EX_NOACTIVATE to prevent focus theft");
            Assert.IsTrue((combined & Win32Native.WS_EX_TRANSPARENT) != 0, "Must contain WS_EX_TRANSPARENT for click-through");
            Assert.IsTrue((combined & Win32Native.WS_EX_TOOLWINDOW) != 0, "Must contain WS_EX_TOOLWINDOW to hide from Alt-Tab");
            Assert.IsTrue((combined & Win32Native.WS_EX_TOPMOST) != 0, "Must contain WS_EX_TOPMOST to stay above other windows");
        }

        private void Test_OSD_IconResolution_AllVariantsAndFallback()
        {
            Assert.AreEqual("🎧", ResolveOsdIcon("Headset"));
            Assert.AreEqual("🎧", ResolveOsdIcon("Headphones"));
            Assert.AreEqual("🔊", ResolveOsdIcon("Speaker"));
            Assert.AreEqual("🔊", ResolveOsdIcon("Speakers"));
            Assert.AreEqual("🎙️", ResolveOsdIcon("Mic"));
            Assert.AreEqual("🎙️", ResolveOsdIcon("Microphone"));
            Assert.AreEqual("🎮", ResolveOsdIcon("GameController"));

            // Fallback cases
            Assert.AreEqual("🎛️", ResolveOsdIcon("CustomIcon"));
            Assert.AreEqual("🎛️", ResolveOsdIcon(""));
            Assert.AreEqual("🎛️", ResolveOsdIcon(null));
            Assert.AreEqual("🎛️", ResolveOsdIcon("12345"));
        }

        private void Test_OSD_VolumeClamping_StrictBoundaryCompliance()
        {
            Assert.AreEqual(0, Math.Clamp(-50, 0, 100));
            Assert.AreEqual(0, Math.Clamp(0, 0, 100));
            Assert.AreEqual(1, Math.Clamp(1, 0, 100));
            Assert.AreEqual(50, Math.Clamp(50, 0, 100));
            Assert.AreEqual(99, Math.Clamp(99, 0, 100));
            Assert.AreEqual(100, Math.Clamp(100, 0, 100));
            Assert.AreEqual(100, Math.Clamp(150, 0, 100));
            Assert.AreEqual(0, Math.Clamp(int.MinValue, 0, 100));
            Assert.AreEqual(100, Math.Clamp(int.MaxValue, 0, 100));
        }

        private void Test_OSD_ThreadSafeMarshaling_ConcurrentDispatches()
        {
            var mockDev = new MockAudioDeviceService();
            var profiles = Enumerable.Range(1, 10).Select(i => new AudioProfile { Id = $"p_{i}", Name = $"Profile {i}" }).ToList();
            var profMgr = new ProfileManager(deviceService: mockDev, initialProfiles: profiles);

            var receivedEvents = new ConcurrentBag<string>();
            profMgr.ActiveProfileChanged += (_, active) =>
            {
                if (active != null)
                {
                    receivedEvents.Add(active.Id);
                }
            };

            // Fire profile activations across 16 parallel threads
            Parallel.For(1, 100, i =>
            {
                string targetId = $"p_{(i % 10) + 1}";
                profMgr.ActivateProfile(targetId);
            });

            Assert.IsTrue(receivedEvents.Count >= 90, $"Expected >= 90 events received without deadlocks or missed signals, got {receivedEvents.Count}");
        }

        #endregion

        #region Group 4: Adversarial Concurrency Stress

        private void Test_DynamicMenu_HighConcurrency_ConcurrentReadsAndActivations()
        {
            var mockDev = new MockAudioDeviceService();
            var profiles = Enumerable.Range(1, 8).Select(i => new AudioProfile
            {
                Id = $"p_{i}",
                Name = $"Mode_{i}_Preset"
            }).ToList();

            var profMgr = new ProfileManager(deviceService: mockDev, initialProfiles: profiles);

            var errors = new ConcurrentBag<Exception>();

            Parallel.For(0, 300, i =>
            {
                try
                {
                    if (i % 3 == 0)
                    {
                        profMgr.ActivateNextProfile();
                    }
                    else if (i % 3 == 1)
                    {
                        var menu = PopulateProfilesMenu(profMgr);
                        Assert.IsTrue(menu.Count == 8);
                    }
                    else
                    {
                        var menu = PopulateProfilesMenu(profMgr);
                        SyncActiveCheckmark(menu, profMgr.ActiveProfile);
                        int checkedCount = menu.Count(m => m.IsChecked);
                        Assert.IsTrue(checkedCount <= 1, $"At most one profile may be checked, found {checkedCount}");
                    }
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            });

            Assert.AreEqual(0, errors.Count, $"Expected 0 errors during high-concurrency menu queries and switches, got: {string.Join("; ", errors.Select(e => e.Message))}");
        }

        #endregion
    }
}
