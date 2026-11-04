using System;
using System.IO;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class AudioRoutingTests : ITestSuite
    {
        public string Name => "AudioRouting";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            // IAudioPolicyConfigWrapper Tests (PCW 01 - 05)
            registry.Add("PCW01_PolicyConfigWrapper_Mock_SetAndClear_RecordsHistory", Test_PolicyConfigWrapper_Mock_SetAndClear_RecordsHistory);
            registry.Add("PCW02_PolicyConfigWrapper_Mock_GetPersisted_ReturnsCurrent", Test_PolicyConfigWrapper_Mock_GetPersisted_ReturnsCurrent);
            registry.Add("PCW03_PolicyConfigWrapper_Mock_Disposed_ThrowsObjectDisposed", Test_PolicyConfigWrapper_Mock_Disposed_ThrowsObjectDisposed);
            registry.Add("PCW04_PolicyConfigWrapper_Real_Instantiation_And_Degradation", Test_PolicyConfigWrapper_Real_Instantiation_And_Degradation);
            registry.Add("PCW05_PolicyConfigWrapper_Real_Dispose_Idempotency", Test_PolicyConfigWrapper_Real_Dispose_Idempotency);

            // AudioRoutingService Tests (ARS 01 - 07)
            registry.Add("ARS01_AudioRoutingService_RouteProcess_SinglePid_Succeeds", Test_AudioRoutingService_RouteProcess_SinglePid_Succeeds);
            registry.Add("ARS02_AudioRoutingService_RouteProcessId_Succeeds", Test_AudioRoutingService_RouteProcessId_Succeeds);
            registry.Add("ARS03_AudioRoutingService_GetProcessRoute_ReturnsPersisted", Test_AudioRoutingService_GetProcessRoute_ReturnsPersisted);
            registry.Add("ARS04_AudioRoutingService_UnrouteProcess_ClearsAndSaves", Test_AudioRoutingService_UnrouteProcess_ClearsAndSaves);
            registry.Add("ARS05_AudioRoutingService_UnrouteProcessId_ClearsRoute", Test_AudioRoutingService_UnrouteProcessId_ClearsRoute);
            registry.Add("ARS06_AudioRoutingService_DynamicSessionCreated_AutoRoutes", Test_AudioRoutingService_DynamicSessionCreated_AutoRoutes);
            registry.Add("ARS07_AudioRoutingService_SettingsPersistence_Isolation", Test_AudioRoutingService_SettingsPersistence_Isolation);

            // Edge Case 1: Multi-PID Browser Aggregation (EC1 01 - 04)
            registry.Add("EC101_Browser_BrokerAndAudioWorker_BothRouted", Test_EC1_Browser_BrokerAndAudioWorker_BothRouted);
            registry.Add("EC102_Browser_SiblingWorker_ResolvedFromRenderer", Test_EC1_Browser_SiblingWorker_ResolvedFromRenderer);
            registry.Add("EC103_Browser_DynamicNewWorker_AutoRouted", Test_EC1_Browser_DynamicNewWorker_AutoRouted);
            registry.Add("EC104_GameLauncher_SpawnsChildGameProcess", Test_EC1_GameLauncher_SpawnsChildGameProcess);

            // Edge Case 2: Default Restore (EC2 01, 02, 04, 05)
            registry.Add("EC201_DefaultRestore_CallsClearOnAllPids", Test_EC2_DefaultRestore_CallsClearOnAllPids);
            registry.Add("EC202_DefaultRestore_RemovesFromPerAppMemory", Test_EC2_DefaultRestore_RemovesFromPerAppMemory);
            registry.Add("EC204_DefaultRestore_InactiveApp_ClearsSettings", Test_EC2_DefaultRestore_InactiveApp_ClearsSettings);
            registry.Add("EC205_DefaultRestore_Idempotent_DoubleCall", Test_EC2_DefaultRestore_Idempotent_DoubleCall);

            // Edge Case 3: Unsupported OS Graceful Degradation (EC3 01 - 04)
            registry.Add("EC301_Degradation_ServiceReflectsWrapperUnsupported", Test_EC3_Degradation_ServiceReflectsWrapperUnsupported);
            registry.Add("EC302_Degradation_RouteProcess_SafeNoOp", Test_EC3_Degradation_RouteProcess_SafeNoOp);
            registry.Add("EC303_Degradation_UnrouteProcess_SafeNoOp", Test_EC3_Degradation_UnrouteProcess_SafeNoOp);
            registry.Add("EC304_Degradation_SettingsUntouchedOnFailure", Test_EC3_Degradation_SettingsUntouchedOnFailure);
        }

        #region PCW Tests

        private void Test_PolicyConfigWrapper_Mock_SetAndClear_RecordsHistory()
        {
            var wrapper = new MockAudioPolicyConfigWrapper();
            int hrSet = wrapper.SetPersistedDefaultAudioEndpoint(4500, "dev_headset", ERole.eMultimedia);
            Assert.AreEqual(0, hrSet);
            Assert.AreEqual("dev_headset", wrapper.GetPersistedDefaultAudioEndpoint(4500, ERole.eMultimedia));

            int hrClear = wrapper.ClearPersistedDefaultAudioEndpoint(4500, ERole.eMultimedia);
            Assert.AreEqual(0, hrClear);
            Assert.IsNull(wrapper.GetPersistedDefaultAudioEndpoint(4500, ERole.eMultimedia));

            var history = wrapper.CallHistory;
            Assert.AreEqual(2, history.Count);
            Assert.AreEqual("Set", history[0].Operation);
            Assert.AreEqual(4500u, history[0].Pid);
            Assert.AreEqual("dev_headset", history[0].DeviceId);
            Assert.AreEqual("Clear", history[1].Operation);
        }

        private void Test_PolicyConfigWrapper_Mock_GetPersisted_ReturnsCurrent()
        {
            var wrapper = new MockAudioPolicyConfigWrapper();
            wrapper.SetPersistedDefaultAudioEndpoint(3000, "dev_speakers");
            Assert.AreEqual("dev_speakers", wrapper.GetPersistedDefaultAudioEndpoint(3000));

            wrapper.SetPersistedDefaultAudioEndpoint(3000, "dev_headphones");
            Assert.AreEqual("dev_headphones", wrapper.GetPersistedDefaultAudioEndpoint(3000));

            int hrInvalid = wrapper.SetPersistedDefaultAudioEndpoint(0, "dev_headphones");
            Assert.AreEqual(AudioHResults.E_INVALIDARG, hrInvalid);
        }

        private void Test_PolicyConfigWrapper_Mock_Disposed_ThrowsObjectDisposed()
        {
            var wrapper = new MockAudioPolicyConfigWrapper();
            wrapper.Dispose();

            bool threwSet = false;
            try
            {
                wrapper.SetPersistedDefaultAudioEndpoint(1000, "dev1");
            }
            catch (ObjectDisposedException)
            {
                threwSet = true;
            }
            Assert.IsTrue(threwSet, "SetPersistedDefaultAudioEndpoint must throw ObjectDisposedException when disposed");

            bool threwClear = false;
            try
            {
                wrapper.ClearPersistedDefaultAudioEndpoint(1000);
            }
            catch (ObjectDisposedException)
            {
                threwClear = true;
            }
            Assert.IsTrue(threwClear, "ClearPersistedDefaultAudioEndpoint must throw ObjectDisposedException when disposed");

            bool threwGet = false;
            try
            {
                wrapper.GetPersistedDefaultAudioEndpoint(1000);
            }
            catch (ObjectDisposedException)
            {
                threwGet = true;
            }
            Assert.IsTrue(threwGet, "GetPersistedDefaultAudioEndpoint must throw ObjectDisposedException when disposed");
        }

        private void Test_PolicyConfigWrapper_Real_Instantiation_And_Degradation()
        {
            using var wrapper = new AudioPolicyConfigWrapper();
            Assert.NotNull(wrapper, "Wrapper instance must be created");

            if (wrapper.IsSupported)
            {
                // On modern Windows: invoking with non-existent GUID should return safe error HRESULT, never crash
                int hr = wrapper.SetPersistedDefaultAudioEndpoint(999999, "{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}");
                Assert.IsTrue(hr != 0, $"Expected non-zero error HRESULT, got {hr}");
            }
            else
            {
                // On unsupported build or CI VM: Gracefully degrades
                int hr = wrapper.SetPersistedDefaultAudioEndpoint(1234, "dummy");
                Assert.AreEqual(AudioHResults.E_NOTIMPL, hr, "Unsupported wrapper must return E_NOTIMPL");
            }
        }

        private void Test_PolicyConfigWrapper_Real_Dispose_Idempotency()
        {
            var wrapper = new AudioPolicyConfigWrapper();
            wrapper.Dispose();
            // Second dispose must be completely harmless
            wrapper.Dispose();
            Assert.IsTrue(true, "Multiple Dispose calls must not throw");
        }

        #endregion

        #region ARS Tests

        private void Test_AudioRoutingService_RouteProcess_SinglePid_Succeeds()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Route_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockSession.AddSession("spotify", 2500, "spotify.exe");
                mockDevice.AddDevice(new AudioDeviceInfo("dev_usb_dac", "USB DAC", "DAC", EDataFlow.eRender, DeviceState.Active, false, false, 0.8f, false, false, null, null));

                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                routingService.RouteProcess("spotify", "dev_usb_dac");

                // Assert wrapper call
                Assert.AreEqual("dev_usb_dac", mockWrapper.GetPersistedDefaultAudioEndpoint(2500, ERole.eMultimedia));

                // Assert settings persistence
                var loaded = settings.LoadSettings();
                Assert.IsTrue(loaded.PerAppMemory.ContainsKey("spotify"));
                Assert.AreEqual("dev_usb_dac", loaded.PerAppMemory["spotify"].PreferredRenderDeviceId);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_AudioRoutingService_RouteProcessId_Succeeds()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_RouteId_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockSession.AddSession("vlc", 3200, "vlc.exe");
                mockTree.ImageMap[3200] = "vlc.exe";

                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                routingService.RouteProcessId(3200, "dev_spdif");

                Assert.AreEqual("dev_spdif", mockWrapper.GetPersistedDefaultAudioEndpoint(3200, ERole.eMultimedia));
                Assert.AreEqual("dev_spdif", routingService.GetProcessRoute("vlc"));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_AudioRoutingService_GetProcessRoute_ReturnsPersisted()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_GetRoute_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                var initialSettings = settings.LoadSettings();
                initialSettings.PerAppMemory["chrome"] = new AppMemoryEntry(85, "dev_dac");
                settings.SaveSettings(initialSettings);

                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                Assert.AreEqual("dev_dac", routingService.GetProcessRoute("chrome"));
                Assert.AreEqual("dev_dac", routingService.GetProcessRoute("chrome.exe"));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_AudioRoutingService_UnrouteProcess_ClearsAndSaves()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Unroute_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockSession.AddSession("game", 4100, "game.exe");
                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                routingService.RouteProcess("game", "dev_headset");
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(4100, ERole.eMultimedia));

                routingService.UnrouteProcess("game");
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(4100, ERole.eMultimedia));
                Assert.IsNull(routingService.GetProcessRoute("game"));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_AudioRoutingService_UnrouteProcessId_ClearsRoute()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_UnrouteId_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockTree.ImageMap[4200] = "game.exe";
                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                routingService.RouteProcessId(4200, "dev_headset");
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(4200, ERole.eMultimedia));

                routingService.UnrouteProcessId(4200);
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(4200, ERole.eMultimedia));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_AudioRoutingService_DynamicSessionCreated_AutoRoutes()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Dyn_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // Pre-configure app memory preference
                var initialSettings = settings.LoadSettings();
                initialSettings.PerAppMemory["discord"] = new AppMemoryEntry(80, "dev_headset");
                settings.SaveSettings(initialSettings);

                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                // App launches and creates audio session dynamically
                mockSession.AddSession("discord", 3400, "discord.exe");

                // Service should intercept dynamic session and apply preferred route automatically
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(3400, ERole.eMultimedia));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_AudioRoutingService_SettingsPersistence_Isolation()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Persist_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                routingService.RouteProcess("app1", "dev_soundbar");

                var settingsReloaded = new SettingsManager(tempDir);
                var loaded = settingsReloaded.LoadSettings();
                Assert.IsTrue(loaded.PerAppMemory.ContainsKey("app1"));
                Assert.AreEqual("dev_soundbar", loaded.PerAppMemory["app1"].PreferredRenderDeviceId);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion

        #region EC1 Tests

        private void Test_EC1_Browser_BrokerAndAudioWorker_BothRouted()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC1_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // Broker (1000) spawns Audio Service Worker (1003)
                mockTree.ParentMap[1001] = 1000;
                mockTree.ParentMap[1002] = 1000;
                mockTree.ParentMap[1003] = 1000;
                mockTree.ImageMap[1000] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1001] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1002] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1003] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";

                mockSession.AddSession("chrome", 1000, "chrome.exe");
                mockSession.AddSession("chrome", 1003, "chrome.exe");

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                // User routes "chrome" to headphones
                service.RouteProcess("chrome", "dev_headphones");

                // Must verify both broker and worker received route
                Assert.AreEqual("dev_headphones", mockWrapper.GetPersistedDefaultAudioEndpoint(1000, ERole.eMultimedia));
                Assert.AreEqual("dev_headphones", mockWrapper.GetPersistedDefaultAudioEndpoint(1003, ERole.eMultimedia));

                // Must also set eConsole role for consistent OS behavior
                Assert.AreEqual("dev_headphones", mockWrapper.GetPersistedDefaultAudioEndpoint(1000, ERole.eConsole));
                Assert.AreEqual("dev_headphones", mockWrapper.GetPersistedDefaultAudioEndpoint(1003, ERole.eConsole));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC1_Browser_SiblingWorker_ResolvedFromRenderer()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC1_Sib_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // Broker: 1000, Renderer: 1001, Audio Worker: 1003
                mockTree.ParentMap[1001] = 1000;
                mockTree.ParentMap[1003] = 1000;
                mockTree.ImageMap[1000] = "chrome.exe";
                mockTree.ImageMap[1001] = "chrome.exe";
                mockTree.ImageMap[1003] = "chrome.exe";

                mockSession.AddSession("chrome", 1003, "chrome.exe");

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                // Routing by renderer PID 1001 should resolve sibling audio worker 1003
                service.RouteProcessId(1001, "dev_headphones");

                Assert.AreEqual("dev_headphones", mockWrapper.GetPersistedDefaultAudioEndpoint(1001, ERole.eMultimedia));
                Assert.AreEqual("dev_headphones", mockWrapper.GetPersistedDefaultAudioEndpoint(1003, ERole.eMultimedia));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC1_Browser_DynamicNewWorker_AutoRouted()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC1_Dyn_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                service.RouteProcess("chrome", "dev_headphones");

                // Dynamically open a new tab/worker
                mockSession.AddSession("chrome", 1005, "chrome.exe");

                Assert.AreEqual("dev_headphones", mockWrapper.GetPersistedDefaultAudioEndpoint(1005, ERole.eMultimedia));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC1_GameLauncher_SpawnsChildGameProcess()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC1_Launcher_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockTree.ParentMap[2500] = 2000;
                mockTree.ImageMap[2000] = "steam.exe";
                mockTree.ImageMap[2500] = "cs2.exe";

                mockSession.AddSession("steam", 2000, "steam.exe");
                mockSession.AddSession("cs2", 2500, "cs2.exe");

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                // Routing steam propagates to child game binary cs2
                service.RouteProcess("steam", "dev_headset");

                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(2000, ERole.eMultimedia));
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(2500, ERole.eMultimedia));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion

        #region EC2 Tests

        private void Test_EC2_DefaultRestore_CallsClearOnAllPids()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC2_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockSession.AddSession("browser", 1000, "browser.exe");
                mockSession.AddSession("browser", 1002, "browser.exe");
                mockTree.ParentMap[1002] = 1000;

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                service.RouteProcess("browser", "dev_headset");

                // Unroute / Reset to default
                service.UnrouteProcess("browser");

                // Wrapper must show both PIDs cleared
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(1000, ERole.eMultimedia));
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(1002, ERole.eMultimedia));

                // Settings must no longer have preferred device
                var loaded = settings.LoadSettings();
                Assert.IsTrue(!loaded.PerAppMemory.TryGetValue("browser", out var entry) || string.IsNullOrEmpty(entry.PreferredRenderDeviceId));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC2_DefaultRestore_RemovesFromPerAppMemory()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC2_Rem_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                service.RouteProcess("media_player", "dev_speakers");
                Assert.AreEqual("dev_speakers", service.GetProcessRoute("media_player"));

                service.UnrouteProcess("media_player");
                Assert.IsNull(service.GetProcessRoute("media_player"));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC2_DefaultRestore_InactiveApp_ClearsSettings()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC2_Inactive_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                var initialSettings = settings.LoadSettings();
                initialSettings.PerAppMemory["offline_app"] = new AppMemoryEntry(100, "dev_old");
                settings.SaveSettings(initialSettings);

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                service.UnrouteProcess("offline_app");

                var loaded = settings.LoadSettings();
                Assert.IsNull(service.GetProcessRoute("offline_app"));
                Assert.IsTrue(!loaded.PerAppMemory.TryGetValue("offline_app", out var entry) || string.IsNullOrEmpty(entry.PreferredRenderDeviceId));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC2_DefaultRestore_Idempotent_DoubleCall()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC2_Idemp_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                service.UnrouteProcess("never_routed_app");
                service.UnrouteProcess("never_routed_app");
                Assert.IsTrue(true, "Double unroute call must execute safely");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion

        #region EC3 Tests

        private void Test_EC3_Degradation_ServiceReflectsWrapperUnsupported()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper { IsSupported = false };
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC3_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                Assert.IsFalse(service.IsRoutingSupported, "Service must report routing is unsupported when wrapper is unsupported");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC3_Degradation_RouteProcess_SafeNoOp()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper { IsSupported = false };
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC3_NoOp_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockSession.AddSession("app", 3000, "app.exe");
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                // Must not throw any exception
                service.RouteProcess("app", "dev_headset");

                Assert.AreEqual(0, mockWrapper.CallHistory.Count, "No COM calls should have been made to unsupported wrapper");
                var loaded = settings.LoadSettings();
                Assert.IsFalse(loaded.PerAppMemory.ContainsKey("app"), "Settings should not persist route on unsupported OS");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC3_Degradation_UnrouteProcess_SafeNoOp()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper { IsSupported = false };
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC3_UnrouteNoOp_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockSession.AddSession("app", 3000, "app.exe");
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                service.UnrouteProcess("app");
                Assert.AreEqual(0, mockWrapper.CallHistory.Count, "No COM calls should have been made to unsupported wrapper");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC3_Degradation_SettingsUntouchedOnFailure()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper { IsSupported = false };
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC3_Untouched_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                service.RouteProcess("app2", "dev2");
                service.RouteProcessId(9999, "dev2");

                var loaded = settings.LoadSettings();
                Assert.AreEqual(0, loaded.PerAppMemory.Count);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion
    }
}
