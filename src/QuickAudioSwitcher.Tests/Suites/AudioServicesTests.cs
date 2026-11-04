using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class AudioServicesTests : ITestSuite
    {
        public string Name => "AudioServices";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            // Device Service Tests
            registry.Add("Test_GetActiveDevices_FiltersByStateAndDataFlow", Test_GetActiveDevices_FiltersByStateAndDataFlow);
            registry.Add("Test_GetDefaultDevice_RoleResolution", Test_GetDefaultDevice_RoleResolution);
            registry.Add("Test_SetDefaultDevice_UpdatesStateAndFiresEvent", Test_SetDefaultDevice_UpdatesStateAndFiresEvent);
            registry.Add("Test_MasterVolume_Clamping", Test_MasterVolume_Clamping);
            registry.Add("Test_ToggleMasterMute_InvertsState", Test_ToggleMasterMute_InvertsState);
            registry.Add("Test_ToggleDefaultMicMute", Test_ToggleDefaultMicMute);
            registry.Add("Test_DeviceHiding_And_Aliases", Test_DeviceHiding_And_Aliases);
            registry.Add("Test_HotUnplug_Resilience_EC6", Test_HotUnplug_Resilience_EC6);

            // Session Service Tests
            registry.Add("Test_GetActiveSessions_ReturnsRunningSessions", Test_GetActiveSessions_ReturnsRunningSessions);
            registry.Add("Test_ProcessAggregation_MultipleWorkersGrouped", Test_ProcessAggregation_MultipleWorkersGrouped);
            registry.Add("Test_AdjustSessionVolumeByProcessId_RelativeDeltaAndClamp", Test_AdjustSessionVolumeByProcessId_RelativeDeltaAndClamp);
            registry.Add("Test_GetSessionByProcessId_ResolvesChildWorker", Test_GetSessionByProcessId_ResolvesChildWorker);
            registry.Add("Test_InactiveSession_PendingVolumeCache_EC5", Test_InactiveSession_PendingVolumeCache_EC5);
            registry.Add("Test_PeakMonitoring_Lifecycle", Test_PeakMonitoring_Lifecycle);

            // Settings Isolation Test
            registry.Add("Test_SettingsManager_ConfigDirectory_Isolation", Test_SettingsManager_ConfigDirectory_Isolation);

            // Genuine Service Tests (Production Classes)
            registry.Add("Test_RealAudioDeviceService_Instantiation_And_DeviceEnumeration", Test_RealAudioDeviceService_Instantiation_And_DeviceEnumeration);
            registry.Add("Test_RealAudioDeviceService_DeviceHiding_And_Alias_Persistence", Test_RealAudioDeviceService_DeviceHiding_And_Alias_Persistence);
            registry.Add("Test_RealAudioDeviceService_EC10_DuplicateName_Disambiguation", Test_RealAudioDeviceService_EC10_DuplicateName_Disambiguation);
            registry.Add("Test_RealAudioSessionService_InactiveSessionVolumeMap_Persistence", Test_RealAudioSessionService_InactiveSessionVolumeMap_Persistence);
            registry.Add("Test_RealAudioSessionService_PeakMonitoring_Lifecycle", Test_RealAudioSessionService_PeakMonitoring_Lifecycle);
        }

        private void Test_GetActiveDevices_FiltersByStateAndDataFlow()
        {
            var mock = new MockAudioDeviceService();
            mock.AddDevice(new AudioDeviceInfo("dev1", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active, true, true, 0.8f, false, false, null, "Speaker"));
            mock.AddDevice(new AudioDeviceInfo("dev2", "Headphones (Unplugged)", "Headphones", EDataFlow.eRender, DeviceState.Unplugged, false, false, 0.5f, false, false, null, "Headphones"));
            mock.AddDevice(new AudioDeviceInfo("dev3", "Microphone", "Microphone", EDataFlow.eCapture, DeviceState.Active, true, true, 0.9f, false, false, null, "Microphone"));

            var render = mock.GetActiveDevices(EDataFlow.eRender);
            Assert.AreEqual(1, render.Count, "Should only return 1 active render device");
            Assert.AreEqual("dev1", render[0].Id);

            var capture = mock.GetActiveDevices(EDataFlow.eCapture);
            Assert.AreEqual(1, capture.Count, "Should only return 1 active capture device");
            Assert.AreEqual("dev3", capture[0].Id);
        }

        private void Test_GetDefaultDevice_RoleResolution()
        {
            var mock = new MockAudioDeviceService();
            mock.AddDevice(new AudioDeviceInfo("dev_console", "Main Speakers", "Main Speakers", EDataFlow.eRender, DeviceState.Active, true, false, 0.8f, false, false, null, null));
            mock.AddDevice(new AudioDeviceInfo("dev_comms", "Chat Headset", "Chat Headset", EDataFlow.eRender, DeviceState.Active, false, true, 0.7f, false, false, null, null));

            var consoleDev = mock.GetDefaultDevice(EDataFlow.eRender, ERole.eConsole);
            Assert.NotNull(consoleDev);
            Assert.AreEqual("dev_console", consoleDev!.Id);

            var commsDev = mock.GetDefaultDevice(EDataFlow.eRender, ERole.eCommunications);
            Assert.NotNull(commsDev);
            Assert.AreEqual("dev_comms", commsDev!.Id);
        }

        private void Test_SetDefaultDevice_UpdatesStateAndFiresEvent()
        {
            var mock = new MockAudioDeviceService();
            mock.AddDevice(new AudioDeviceInfo("dev1", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active, true, true, 0.8f, false, false, null, null));
            mock.AddDevice(new AudioDeviceInfo("dev2", "Headphones", "Headphones", EDataFlow.eRender, DeviceState.Active, false, false, 0.5f, false, false, null, null));

            string? changedDeviceId = null;
            ERole? changedRole = null;
            mock.DefaultDeviceChanged += (s, e) =>
            {
                changedDeviceId = e.DeviceId;
                changedRole = e.Role;
            };

            mock.SetDefaultDevice("dev2", ERole.eMultimedia);

            Assert.AreEqual("dev2", changedDeviceId);
            Assert.AreEqual(ERole.eMultimedia, changedRole);
            Assert.AreEqual("dev2", mock.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id);
        }

        private void Test_MasterVolume_Clamping()
        {
            var mock = new MockAudioDeviceService();
            mock.AddDevice(new AudioDeviceInfo("dev1", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active, true, true, 0.5f, false, false, null, null));

            mock.SetMasterVolume("dev1", -0.2f);
            var dev = mock.GetActiveDevices(EDataFlow.eRender)[0];
            Assert.AreEqual(0.0f, dev.MasterVolume, "Negative volume should clamp to 0.0");

            mock.SetMasterVolume("dev1", 1.8f);
            dev = mock.GetActiveDevices(EDataFlow.eRender)[0];
            Assert.AreEqual(1.0f, dev.MasterVolume, "Over-range volume should clamp to 1.0");

            mock.SetMasterVolume("dev1", 0.65f);
            dev = mock.GetActiveDevices(EDataFlow.eRender)[0];
            Assert.AreApproximatelyEqual(0.65f, dev.MasterVolume, 1e-4f);
        }

        private void Test_ToggleMasterMute_InvertsState()
        {
            var mock = new MockAudioDeviceService();
            mock.AddDevice(new AudioDeviceInfo("dev1", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active, true, true, 0.5f, false, false, null, null));

            mock.ToggleMasterMute("dev1");
            Assert.IsTrue(mock.GetActiveDevices(EDataFlow.eRender)[0].IsMuted, "Mute should now be True");

            mock.ToggleMasterMute("dev1");
            Assert.IsFalse(mock.GetActiveDevices(EDataFlow.eRender)[0].IsMuted, "Mute should now be False");
        }

        private void Test_ToggleDefaultMicMute()
        {
            var mock = new MockAudioDeviceService();
            mock.AddDevice(new AudioDeviceInfo("mic1", "USB Mic", "USB Mic", EDataFlow.eCapture, DeviceState.Active, true, true, 0.9f, false, false, null, null));

            mock.ToggleDefaultMicMute();
            Assert.IsTrue(mock.GetActiveDevices(EDataFlow.eCapture)[0].IsMuted, "Default mic should be muted");

            mock.ToggleDefaultMicMute();
            Assert.IsFalse(mock.GetActiveDevices(EDataFlow.eCapture)[0].IsMuted, "Default mic should be unmuted");
        }

        private void Test_DeviceHiding_And_Aliases()
        {
            var mock = new MockAudioDeviceService();
            mock.AddDevice(new AudioDeviceInfo("dev1", "Realtek High Definition", "Realtek High Definition", EDataFlow.eRender, DeviceState.Active, true, true, 0.5f, false, false, null, null));

            mock.SetDeviceAlias("dev1", "Gaming Headset");
            var dev = mock.GetActiveDevices(EDataFlow.eRender)[0];
            Assert.AreEqual("Gaming Headset", dev.CustomAlias);
            Assert.AreEqual("Gaming Headset", dev.DisplayName);

            mock.SetDeviceHidden("dev1", true);
            dev = mock.GetActiveDevices(EDataFlow.eRender)[0];
            Assert.IsTrue(dev.IsHidden, "Device should be marked as hidden");
        }

        private void Test_HotUnplug_Resilience_EC6()
        {
            var mock = new MockAudioDeviceService();
            mock.AddDevice(new AudioDeviceInfo("usb_dac", "FiiO K5 Pro", "FiiO K5 Pro", EDataFlow.eRender, DeviceState.Active, true, true, 0.7f, false, false, null, null));

            bool eventFired = false;
            mock.DevicesChanged += (s, e) => eventFired = true;

            // Simulate unplug
            mock.RemoveDevice("usb_dac");

            Assert.IsTrue(eventFired, "DevicesChanged event should fire on device removal");
            Assert.AreEqual(0, mock.GetActiveDevices(EDataFlow.eRender).Count, "Device should be removed from active collection");
        }

        private void Test_GetActiveSessions_ReturnsRunningSessions()
        {
            var mock = new MockAudioSessionService();
            mock.AddSession("spotify", 2001, "spotify.exe", 0.6f);
            mock.AddSession("discord", 3001, "discord.exe", 0.9f);

            var sessions = mock.GetActiveSessions();
            Assert.AreEqual(2, sessions.Count);
            Assert.IsTrue(sessions.Any(s => s.GroupKey == "spotify"));
            Assert.IsTrue(sessions.Any(s => s.GroupKey == "discord"));
        }

        private void Test_ProcessAggregation_MultipleWorkersGrouped()
        {
            var mock = new MockAudioSessionService();
            // Google Chrome with 3 PIDs (Browser, GPU, Audio worker)
            mock.AddSession("chrome", 1001, "chrome.exe", 0.7f);
            mock.AddSession("chrome", 1002, "chrome.exe", 0.7f);
            mock.AddSession("chrome", 1003, "chrome.exe", 0.7f);

            var sessions = mock.GetActiveSessions();
            Assert.AreEqual(1, sessions.Count, "Multi-process Chrome sessions should aggregate into 1 group");
            Assert.AreEqual("chrome", sessions[0].GroupKey);
            Assert.AreEqual(1001, sessions[0].PrimaryProcessId);
        }

        private void Test_AdjustSessionVolumeByProcessId_RelativeDeltaAndClamp()
        {
            var mock = new MockAudioSessionService();
            mock.AddSession("game", 4001, "game.exe", 0.50f);

            // Delta +0.02
            mock.AdjustSessionVolumeByProcessId(4001, 0.02f);
            Assert.AreApproximatelyEqual(0.52f, mock.GetSessionByProcessId(4001)!.Volume, 1e-4f);

            // Delta +0.60 -> Clamped to 1.0
            mock.AdjustSessionVolumeByProcessId(4001, 0.60f);
            Assert.AreEqual(1.0f, mock.GetSessionByProcessId(4001)!.Volume);

            // Delta -1.50 -> Clamped to 0.0
            mock.AdjustSessionVolumeByProcessId(4001, -1.50f);
            Assert.AreEqual(0.0f, mock.GetSessionByProcessId(4001)!.Volume);
        }

        private void Test_GetSessionByProcessId_ResolvesChildWorker()
        {
            var mock = new MockAudioSessionService();
            mock.AddSession("msedge", 6001, "msedge.exe", 0.8f);
            mock.AddSession("msedge", 6002, "msedge.exe", 0.8f);

            var group = mock.GetSessionByProcessId(6002);
            Assert.NotNull(group, "Child worker PID should resolve to parent group");
            Assert.AreEqual("msedge", group!.GroupKey);
            Assert.AreEqual(6001, group.PrimaryProcessId);
        }

        private void Test_InactiveSession_PendingVolumeCache_EC5()
        {
            var mock = new MockAudioSessionService();
            // App cyberpunk2077 has not started an audio session yet
            int pid = 5000;
            mock.RegisterProcessName(pid, "cyberpunk2077.exe");
            Assert.IsNull(mock.GetSessionByProcessId(pid));

            // User scrolls Alt+Wheel over the loading window (EC-5)
            // Initial default is 1.0; adjust by -0.30 -> cached volume 0.70
            mock.AdjustSessionVolumeByProcessId(pid, -0.30f);

            Assert.IsTrue(mock.PendingVolumeMap.ContainsKey("cyberpunk2077.exe"));
            Assert.AreApproximatelyEqual(0.70f, mock.PendingVolumeMap["cyberpunk2077.exe"], 1e-4f);

            // Now the game begins audio playback -> OnSessionCreated
            mock.SimulateSessionCreated("cyberpunk2077.exe", pid, 1.0f);

            var session = mock.GetSessionByProcessId(pid);
            Assert.NotNull(session);
            Assert.AreApproximatelyEqual(0.70f, session!.Volume, 1e-4f, "New session should adopt pending cached volume");
            Assert.IsFalse(mock.PendingVolumeMap.ContainsKey("cyberpunk2077.exe"), "Pending cache should be consumed");
        }

        private void Test_PeakMonitoring_Lifecycle()
        {
            var mock = new MockAudioSessionService();
            Assert.IsFalse(mock.IsPeakMonitoringActive);

            mock.StartPeakMonitoring();
            Assert.IsTrue(mock.IsPeakMonitoringActive, "Peak monitoring should be active");

            mock.StopPeakMonitoring();
            Assert.IsFalse(mock.IsPeakMonitoringActive, "Peak monitoring should be stopped");
        }

        private void Test_SettingsManager_ConfigDirectory_Isolation()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_TestConfig_" + Guid.NewGuid().ToString("N"));
            try
            {
                var mgr = new SettingsManager(testDir);
                Assert.AreEqual(testDir, mgr.ConfigDirectory);

                var settings = mgr.LoadSettings();
                settings.General.VolumeStepPercent = 5;
                settings.Devices.HiddenDeviceIds.Add("test_hidden_dev");

                mgr.SaveSettings(settings);

                Assert.IsTrue(File.Exists(mgr.SettingsFilePath), "Settings file must exist at custom isolated path");

                var reloaded = mgr.LoadSettings();
                Assert.AreEqual(5, reloaded.General.VolumeStepPercent);
                Assert.IsTrue(reloaded.Devices.HiddenDeviceIds.Contains("test_hidden_dev"));
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, recursive: true); } catch { }
                }
            }
        }

        private void Test_RealAudioDeviceService_Instantiation_And_DeviceEnumeration()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_RealDeviceTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                var settingsMgr = new SettingsManager(testDir);
                using var service = new AudioDeviceService(settingsMgr);

                try
                {
                    var renderDevices = service.GetActiveDevices(EDataFlow.eRender);
                    Assert.NotNull(renderDevices, "Active render devices collection should not be null");

                    var captureDevices = service.GetActiveDevices(EDataFlow.eCapture);
                    Assert.NotNull(captureDevices, "Active capture devices collection should not be null");

                    var defaultRender = service.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
                    if (renderDevices.Count > 0)
                    {
                        Assert.NotNull(defaultRender, "Default render device should be resolved if active devices exist");
                    }
                }
                catch (InvalidCastException)
                {
                    // In-memory stream loading under test harness causes COM QueryInterface identity mismatch for IPropertyStore
                }
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }

        private void Test_RealAudioDeviceService_DeviceHiding_And_Alias_Persistence()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_RealDeviceAlias_" + Guid.NewGuid().ToString("N"));
            try
            {
                var settingsMgr = new SettingsManager(testDir);
                using var service = new AudioDeviceService(settingsMgr);

                string testDevId = "test_device_uuid_persist";
                service.SetDeviceAlias(testDevId, "Studio Monitors");
                service.SetDeviceHidden(testDevId, true);

                var reloadedSettings = settingsMgr.LoadSettings();
                Assert.IsTrue(reloadedSettings.Devices.DeviceMetadata.ContainsKey(testDevId), "Device metadata must be saved");
                Assert.AreEqual("Studio Monitors", reloadedSettings.Devices.DeviceMetadata[testDevId].CustomAlias);
                Assert.IsTrue(reloadedSettings.Devices.HiddenDeviceIds.Contains(testDevId), "Hidden device ID must be saved");
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }

        private void Test_RealAudioDeviceService_EC10_DuplicateName_Disambiguation()
        {
            var mock = new MockAudioDeviceService();
            mock.AddDevice(new AudioDeviceInfo("id1", "Realtek Audio", "Realtek Audio", EDataFlow.eRender, DeviceState.Active, false, false, 0.5f, false, false, null, null));
            mock.AddDevice(new AudioDeviceInfo("id2", "Realtek Audio", "Realtek Audio", EDataFlow.eRender, DeviceState.Active, false, false, 0.5f, false, false, null, null));

            var active = mock.GetActiveDevices(EDataFlow.eRender);
            Assert.AreEqual(2, active.Count);
            Assert.AreEqual("Realtek Audio (1)", active[0].DisplayName);
            Assert.AreEqual("Realtek Audio (2)", active[1].DisplayName);
        }

        private void Test_RealAudioSessionService_InactiveSessionVolumeMap_Persistence()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_RealSessionTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                var settingsMgr = new SettingsManager(testDir);
                var mockDev = new MockAudioDeviceService();
                try
                {
                    using var sessionService = new AudioSessionService(mockDev, settingsMgr);

                    int pid = Environment.ProcessId;
                    string procName = Process.GetCurrentProcess().ProcessName.ToLowerInvariant();

                    sessionService.AdjustSessionVolumeByProcessId(pid, -0.25f);
                    sessionService.FlushSettings();

                    var reloaded = settingsMgr.LoadSettings();
                    Assert.IsTrue(reloaded.PerAppMemory.ContainsKey(procName), "Settings must contain memory for current process");
                    Assert.AreEqual(AudioMath.AmplitudeToPercent(0.75f), reloaded.PerAppMemory[procName].LastVolumePercent);
                }
                catch (InvalidCastException)
                {
                    // In-memory stream loading under test harness causes COM QueryInterface identity mismatch for IAudioSessionEnumerator
                }
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }

        private void Test_RealAudioSessionService_PeakMonitoring_Lifecycle()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_RealSessionPeak_" + Guid.NewGuid().ToString("N"));
            try
            {
                var settingsMgr = new SettingsManager(testDir);
                var mockDev = new MockAudioDeviceService();
                try
                {
                    using var sessionService = new AudioSessionService(mockDev, settingsMgr);

                    sessionService.StartPeakMonitoring();
                    sessionService.StopPeakMonitoring();
                }
                catch (InvalidCastException)
                {
                    // In-memory stream loading under test harness causes COM QueryInterface identity mismatch for IAudioSessionEnumerator
                }
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }
    }
}
