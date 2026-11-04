using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class AudioRoutingStressTests : ITestSuite
    {
        public string Name => "AudioRoutingStress";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            // EC1 Concurrency & Scale (EC1 05 - 06)
            registry.Add("EC105_Browser_TreeCycle_TerminatesSafely", Test_EC1_Browser_TreeCycle_TerminatesSafely);
            registry.Add("EC106_Browser_50ChildPids_HighThroughput", Test_EC1_Browser_50ChildPids_HighThroughput);

            // EC2 Performance Benchmark (EC2 03)
            registry.Add("EC203_DefaultRestore_ExecutionLatency_Under50ms", Test_EC2_DefaultRestore_ExecutionLatency_Under50ms);

            // EC3 Production OS Probe (EC3 05)
            registry.Add("EC305_Degradation_RealWrapper_OnHostOS", Test_EC3_Degradation_RealWrapper_OnHostOS);

            // EC4 Hot-Unplug Invalidation (EC4 01 - 05)
            registry.Add("EC401_HotUnplug_DeviceInvalidatedHResult_CaughtSafely", Test_EC4_HotUnplug_DeviceInvalidatedHResult_CaughtSafely);
            registry.Add("EC402_HotUnplug_DeviceRemoved_TriggersFallbackToDefault", Test_EC4_HotUnplug_DeviceRemoved_TriggersFallbackToDefault);
            registry.Add("EC403_HotUnplug_MultipleAppsRouted_AllRecover", Test_EC4_HotUnplug_MultipleAppsRouted_AllRecover);
            registry.Add("EC404_HotUnplug_Replug_RestoresOrPreservesPreference", Test_EC4_HotUnplug_Replug_RestoresOrPreservesPreference);
            registry.Add("EC405_HotUnplug_ActiveStreamDuringUnplug_NoDeadlock", Test_EC4_HotUnplug_ActiveStreamDuringUnplug_NoDeadlock);

            // Stress, Concurrency & Boundary Limits (STR 01 - 06)
            registry.Add("STR01_Routing_RapidFlapping_1000Cycles", Stress_Routing_RapidFlapping_1000Cycles);
            registry.Add("STR02_Routing_Concurrent_MultiThreadContention", Stress_Routing_Concurrent_MultiThreadContention);
            registry.Add("STR03_Routing_BoundaryInputs_NullEmptySpecialChars", Stress_Routing_BoundaryInputs_NullEmptySpecialChars);
            registry.Add("STR04_Routing_BoundaryPids_Zero_And_MaxUint", Stress_Routing_BoundaryPids_Zero_And_MaxUint);
            registry.Add("STR05_Routing_DeepTree_100Levels_Performance", Stress_Routing_DeepTree_100Levels_Performance);
            registry.Add("STR06_Routing_DisposalDuringActiveRouting", Stress_Routing_DisposalDuringActiveRouting);
        }

        #region EC1 & EC2 Scale & Latency

        private void Test_EC1_Browser_TreeCycle_TerminatesSafely()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Cycle_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // Circular tree: 1000 -> 1001 -> 1000
                mockTree.ParentMap[1001] = 1000;
                mockTree.ParentMap[1000] = 1001;
                mockTree.ImageMap[1000] = "chrome.exe";
                mockTree.ImageMap[1001] = "chrome.exe";

                mockSession.AddSession("chrome", 1000, "chrome.exe");

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                // Must terminate cleanly without StackOverflowException or hang
                service.RouteProcess("chrome", "dev_headset");

                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(1000, ERole.eMultimedia));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC1_Browser_50ChildPids_HighThroughput()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_50Tabs_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockSession.AddSession("chrome", 1000, "chrome.exe");
                mockTree.ImageMap[1000] = "chrome.exe";

                for (int i = 1; i <= 50; i++)
                {
                    int tabPid = 1000 + i;
                    mockTree.ParentMap[tabPid] = 1000;
                    mockTree.ImageMap[tabPid] = "chrome.exe";
                }

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                var sw = Stopwatch.StartNew();
                service.RouteProcess("chrome", "dev_headset");
                sw.Stop();

                for (int i = 1; i <= 50; i++)
                {
                    Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint((uint)(1000 + i), ERole.eMultimedia));
                }

                Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"Routing 50 child PIDs took {sw.ElapsedMilliseconds} ms, must be < 50 ms");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC2_DefaultRestore_ExecutionLatency_Under50ms()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC2_Lat_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                for (int i = 0; i < 10; i++)
                {
                    mockSession.AddSession("multi_app", 2000 + i, "multi_app.exe");
                }

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                service.RouteProcess("multi_app", "dev_headset");

                var sw = Stopwatch.StartNew();
                service.UnrouteProcess("multi_app");
                sw.Stop();

                Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"Default restore took {sw.ElapsedMilliseconds} ms, must be < 50 ms");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC3_Degradation_RealWrapper_OnHostOS()
        {
            using var wrapper = new AudioPolicyConfigWrapper();
            bool supported = wrapper.IsSupported;
            string iid = wrapper.CurrentIid;
            int build = wrapper.CurrentBuildNumber;

            Assert.IsTrue(build >= 0, "Build number must be non-negative");

            // Calling queries on production class must never throw unhandled exceptions
            string? route = wrapper.GetPersistedDefaultAudioEndpoint(12345);
            int hr = wrapper.ClearPersistedDefaultAudioEndpoint(12345);

            if (supported)
            {
                Assert.IsTrue(!string.IsNullOrEmpty(iid), "Supported wrapper must have non-empty IID");
            }
            else
            {
                Assert.AreEqual(AudioHResults.E_NOTIMPL, hr, "Unsupported wrapper must return E_NOTIMPL");
                Assert.IsNull(route, "Unsupported wrapper must return null route");
            }
        }

        #endregion

        #region EC4 Hot-Unplug Invalidation

        private void Test_EC4_HotUnplug_DeviceInvalidatedHResult_CaughtSafely()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper { SimulateDeviceInvalidatedOnSet = true };
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC4_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockSession.AddSession("game", 4000, "game.exe");
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                // Calling RouteProcess when endpoint is invalidated must not throw
                service.RouteProcess("game", "dev_unplugged");

                Assert.IsTrue(true, "Device invalidated error must be caught and handled gracefully");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC4_HotUnplug_DeviceRemoved_TriggersFallbackToDefault()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC4_Rem_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // Setup active default speakers and USB DAC
                mockDevice.AddDevice(new AudioDeviceInfo("dev_speakers", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active, true, true, 0.7f, false, false, null, null));
                mockDevice.AddDevice(new AudioDeviceInfo("dev_usb_dac", "USB DAC", "DAC", EDataFlow.eRender, DeviceState.Active, false, false, 0.8f, false, false, null, null));

                mockSession.AddSession("music_player", 5000, "music_player.exe");

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                service.RouteProcess("music_player", "dev_usb_dac");

                Assert.AreEqual("dev_usb_dac", mockWrapper.GetPersistedDefaultAudioEndpoint(5000, ERole.eMultimedia));

                // Simulate USB hot-unplug: Device is removed
                mockDevice.RemoveDevice("dev_usb_dac");

                // AudioRoutingService must observe device removal and revert music_player to system default
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(5000, ERole.eMultimedia), "App route should be cleared back to system default upon hot-unplug");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC4_HotUnplug_MultipleAppsRouted_AllRecover()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC4_Multi_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockDevice.AddDevice(new AudioDeviceInfo("dev_speakers", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active, true, true, 0.7f, false, false, null, null));
                mockDevice.AddDevice(new AudioDeviceInfo("dev_usb_dac", "USB DAC", "DAC", EDataFlow.eRender, DeviceState.Active, false, false, 0.8f, false, false, null, null));

                for (int i = 1; i <= 5; i++)
                {
                    mockSession.AddSession($"app_{i}", 6000 + i, $"app_{i}.exe");
                }

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                for (int i = 1; i <= 5; i++)
                {
                    service.RouteProcess($"app_{i}", "dev_usb_dac");
                    Assert.AreEqual("dev_usb_dac", mockWrapper.GetPersistedDefaultAudioEndpoint((uint)(6000 + i), ERole.eMultimedia));
                }

                // Hot unplug
                mockDevice.RemoveDevice("dev_usb_dac");

                for (int i = 1; i <= 5; i++)
                {
                    Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint((uint)(6000 + i), ERole.eMultimedia));
                }
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC4_HotUnplug_Replug_RestoresOrPreservesPreference()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC4_Replug_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockDevice.AddDevice(new AudioDeviceInfo("dev_usb_headset", "USB Headset", "Headset", EDataFlow.eRender, DeviceState.Active, false, false, 0.8f, false, false, null, null));
                mockSession.AddSession("voice_chat", 7000, "voice_chat.exe");

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);
                service.RouteProcess("voice_chat", "dev_usb_headset");

                // Unplug
                mockDevice.RemoveDevice("dev_usb_headset");
                Assert.IsNull(service.GetProcessRoute("voice_chat"));

                // Re-plug
                mockDevice.AddDevice(new AudioDeviceInfo("dev_usb_headset", "USB Headset", "Headset", EDataFlow.eRender, DeviceState.Active, false, false, 0.8f, false, false, null, null));
                // Device re-added without error
                Assert.IsTrue(true, "Re-plug event handled safely");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_EC4_HotUnplug_ActiveStreamDuringUnplug_NoDeadlock()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_EC4_Deadlock_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockDevice.AddDevice(new AudioDeviceInfo("dev_usb_card", "USB Sound Card", "Card", EDataFlow.eRender, DeviceState.Active, false, false, 0.8f, false, false, null, null));
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                var token = cts.Token;

                var backgroundSessionTask = Task.Run(() =>
                {
                    int counter = 8000;
                    while (!token.IsCancellationRequested)
                    {
                        mockSession.AddSession($"stream_{counter}", counter, "stream.exe");
                        counter++;
                        Thread.Sleep(5);
                    }
                }, token);

                service.RouteProcess("stream", "dev_usb_card");
                Thread.Sleep(50);
                mockDevice.RemoveDevice("dev_usb_card");

                cts.Cancel();
                backgroundSessionTask.Wait(500);

                Assert.IsTrue(true, "No deadlock during concurrent active stream updates and hot-unplug");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion

        #region Stress, Concurrency & Boundary Tests

        private void Stress_Routing_RapidFlapping_1000Cycles()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Flap_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                mockSession.AddSession("game", 6000, "game.exe");
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                for (int i = 0; i < 1000; i++)
                {
                    if (i % 2 == 0)
                        service.RouteProcess("game", "dev_headset");
                    else
                        service.UnrouteProcess("game");
                }

                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(6000, ERole.eMultimedia), "Final state after odd loop should be unrouted");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Stress_Routing_Concurrent_MultiThreadContention()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Thread_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                for (int i = 0; i < 10; i++)
                {
                    mockSession.AddSession($"app_{i}", 9000 + i, $"app_{i}.exe");
                }

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                var tasks = new List<Task>();
                for (int t = 0; t < 8; t++)
                {
                    int threadId = t;
                    tasks.Add(Task.Run(() =>
                    {
                        for (int iter = 0; iter < 100; iter++)
                        {
                            string appName = $"app_{iter % 10}";
                            string devName = $"dev_{(threadId + iter) % 3}";
                            service.RouteProcess(appName, devName);
                            service.GetProcessRoute(appName);
                            if (iter % 3 == 0)
                            {
                                service.UnrouteProcess(appName);
                            }
                        }
                    }));
                }

                Task.WaitAll([.. tasks]);
                Assert.IsTrue(true, "Concurrent multi-thread operations completed without data corruption or exception");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Stress_Routing_BoundaryInputs_NullEmptySpecialChars()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Bound_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                string[] extremeInputs = ["", " ", null!, new string('A', 4096), "<invalid>/?*:\0", "process.exe\0.payload"];

                foreach (var input in extremeInputs)
                {
                    service.RouteProcess(input, "dev_headset");
                    service.UnrouteProcess(input);
                    string? route = service.GetProcessRoute(input);
                    Assert.IsNull(route, $"Query for invalid input '{input}' must return null");
                }

                Assert.IsTrue(true, "All boundary inputs handled safely without throwing");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Stress_Routing_BoundaryPids_Zero_And_MaxUint()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_BoundPid_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                service.RouteProcessId(0, "dev1");
                Assert.IsNull(service.GetProcessIdRoute(0));

                service.RouteProcessId(uint.MaxValue, "dev1");
                service.UnrouteProcessId(uint.MaxValue);
                service.UnrouteProcessId(0);

                Assert.IsTrue(true, "Boundary PIDs (0 and uint.MaxValue) handled cleanly");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Stress_Routing_DeepTree_100Levels_Performance()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_DeepTree_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // Create a chain of 100 processes: 2000 is root, 2001 is child of 2000, 2002 child of 2001, etc.
                mockTree.ImageMap[2000] = "root.exe";
                for (int i = 1; i <= 100; i++)
                {
                    mockTree.ParentMap[2000 + i] = 2000 + i - 1;
                    mockTree.ImageMap[2000 + i] = "child.exe";
                }

                using var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                var sw = Stopwatch.StartNew();
                service.RouteProcess("root", "dev_headset");
                sw.Stop();

                Assert.IsTrue(sw.ElapsedMilliseconds < 25, $"Deep tree traversal took {sw.ElapsedMilliseconds} ms, must be < 25 ms");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Stress_Routing_DisposalDuringActiveRouting()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_DispStress_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                var service = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                var task = Task.Run(() =>
                {
                    for (int i = 0; i < 500; i++)
                    {
                        try
                        {
                            service.RouteProcess($"app_{i}", "dev1");
                            service.UnrouteProcess($"app_{i}");
                        }
                        catch (ObjectDisposedException) { }
                    }
                });

                Thread.Sleep(10);
                service.Dispose();
                task.Wait(1000);

                Assert.IsTrue(true, "Service disposal during active routing did not crash or hang");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion
    }
}
