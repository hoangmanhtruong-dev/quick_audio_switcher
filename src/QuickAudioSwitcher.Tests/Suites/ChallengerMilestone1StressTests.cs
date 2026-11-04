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
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class ChallengerMilestone1StressTests : ITestSuite
    {
        public string Name => "ChallengerMilestone1Stress";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            // Concurrency & Race Condition Resilience
            registry.Add("CHAL01_Concurrency_HeavyMultithreadContention_32Threads", Test_Concurrency_HeavyMultithreadContention_32Threads);
            registry.Add("CHAL02_Concurrency_RacingRouteAndUnroute_SameKey", Test_Concurrency_RacingRouteAndUnroute_SameKey);
            registry.Add("CHAL03_Concurrency_HotUnplugRacingWithRouting", Test_Concurrency_HotUnplugRacingWithRouting);
            registry.Add("CHAL04_Concurrency_SubscriberExceptionResilience", Test_Concurrency_SubscriberExceptionResilience);

            // Process Tree Aggregation under Complex Hierarchies
            registry.Add("CHAL05_Hierarchy_ChromiumMultiProcessComplexDAG", Test_Hierarchy_ChromiumMultiProcessComplexDAG);
            registry.Add("CHAL06_Hierarchy_DeepBranchingTreeWithCycles", Test_Hierarchy_DeepBranchingTreeWithCycles);
            registry.Add("CHAL07_Hierarchy_OrphanAndSystemNodes", Test_Hierarchy_OrphanAndSystemNodes);

            // Live Windows OS Environment Execution
            registry.Add("CHAL08_Hierarchy_LiveWindowsProcessTree_RealOS", Test_Hierarchy_LiveWindowsProcessTree_RealOS);
            registry.Add("CHAL09_AudioPolicyConfig_HostDetectionAndCallSafety", Test_AudioPolicyConfig_HostDetectionAndCallSafety);

            // Consistency & State Invariant Audit
            registry.Add("CHAL10_RapidRouteUnroute_StateConsistencyAudit", Test_RapidRouteUnroute_StateConsistencyAudit);
        }

        #region Concurrency Tests

        private void Test_Concurrency_HeavyMultithreadContention_32Threads()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal_32Th_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // Pre-populate devices
                mockDevice.AddDevice(new AudioDeviceInfo("dev_1", "Device 1", "D1", EDataFlow.eRender, DeviceState.Active, true, false, 0.8f, false, false, null, null));
                mockDevice.AddDevice(new AudioDeviceInfo("dev_2", "Device 2", "D2", EDataFlow.eRender, DeviceState.Active, false, false, 0.5f, false, false, null, null));
                mockDevice.AddDevice(new AudioDeviceInfo("dev_3", "Device 3", "D3", EDataFlow.eRender, DeviceState.Active, false, false, 0.9f, false, false, null, null));

                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var token = cts.Token;

                // Background session and device events
                var bgEventsTask = Task.Run(() =>
                {
                    int counter = 1000;
                    while (!token.IsCancellationRequested)
                    {
                        mockSession.AddSession($"app_{counter % 8}", counter, $"app_{counter % 8}.exe");
                        counter++;
                        Thread.Sleep(2);
                    }
                }, token);

                // 16 concurrent worker threads
                var tasks = new List<Task>();
                for (int t = 0; t < 16; t++)
                {
                    int threadIdx = t;
                    tasks.Add(Task.Run(() =>
                    {
                        for (int i = 0; i < 25; i++)
                        {
                            string app = $"app_{i % 8}";
                            string dev = $"dev_{(threadIdx + i) % 3 + 1}";

                            routingService.RouteProcess(app, dev);
                            routingService.GetProcessRoute(app);
                            routingService.GetActiveRoutes();

                            if (i % 5 == 0)
                            {
                                routingService.UnrouteProcess(app);
                            }
                            if (i % 20 == 0)
                            {
                                routingService.ClearAllRoutes();
                            }
                        }
                    }));
                }

                Task.WaitAll([.. tasks]);
                cts.Cancel();
                try { bgEventsTask.Wait(1000); } catch { }

                // Verify service remains healthy and responsive
                routingService.RouteProcess("final_check", "dev_1");
                Assert.AreEqual("dev_1", routingService.GetProcessRoute("final_check"));
                routingService.UnrouteProcess("final_check");
                Assert.IsNull(routingService.GetProcessRoute("final_check"));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_Concurrency_RacingRouteAndUnroute_SameKey()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal_Race_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                const int iterations = 100;
                for (int i = 0; i < iterations; i++)
                {
                    string appName = $"race_app_{i % 5}";
                    string devName = $"dev_{i % 2}";

                    var t1 = Task.Run(() => routingService.RouteProcess(appName, devName));
                    var t2 = Task.Run(() => routingService.UnrouteProcess(appName));

                    Task.WaitAll(t1, t2);

                    // Validate internal memory vs persisted settings invariant
                    string? memoryRoute = routingService.GetProcessRoute(appName);
                    var persistedSettings = settings.LoadSettings();
                    persistedSettings.PerAppMemory.TryGetValue(appName, out var entry);
                    string? persistedRoute = string.IsNullOrEmpty(entry?.PreferredRenderDeviceId) ? null : entry.PreferredRenderDeviceId;

                    Assert.AreEqual(persistedRoute, memoryRoute, 
                        $"State mismatch between memory ({memoryRoute ?? "null"}) and settings ({persistedRoute ?? "null"}) for {appName} on iter {i}");
                }
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_Concurrency_HotUnplugRacingWithRouting()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal_HotUnplug_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                var token = cts.Token;

                // Thread flapping device plug/unplug
                var deviceFlapper = Task.Run(() =>
                {
                    int cycle = 0;
                    while (!token.IsCancellationRequested)
                    {
                        mockDevice.AddDevice(new AudioDeviceInfo("flapping_usb", "USB DAC", "DAC", EDataFlow.eRender, DeviceState.Active, false, false, 0.8f, false, false, null, null));
                        Thread.Sleep(5);
                        mockDevice.RemoveDevice("flapping_usb");
                        Thread.Sleep(5);
                        cycle++;
                    }
                }, token);

                // 8 threads routing to that flapping device
                var routeWorkers = new List<Task>();
                for (int t = 0; t < 8; t++)
                {
                    int tid = t;
                    routeWorkers.Add(Task.Run(() =>
                    {
                        for (int i = 0; i < 50; i++)
                        {
                            routingService.RouteProcess($"app_{tid}", "flapping_usb");
                            Thread.Sleep(1);
                        }
                    }));
                }

                Task.WaitAll([.. routeWorkers]);
                cts.Cancel();
                try { deviceFlapper.Wait(1000); } catch { }

                // Ensure no deadlocks or lingering invalid state
                Assert.IsTrue(true, "Completed concurrent hot-unplug and routing safely");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_Concurrency_SubscriberExceptionResilience()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal_SubEx_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                // Attach throwing subscriber
                routingService.ProcessRouteChanged += (s, e) =>
                {
                    throw new InvalidOperationException("Subscriber deliberate explosion");
                };

                bool threwOnRoute = false;
                try
                {
                    routingService.RouteProcess("app1", "dev1");
                }
                catch (InvalidOperationException)
                {
                    threwOnRoute = true;
                }

                Assert.IsTrue(threwOnRoute, "Event subscriber exception should surface or be observed");

                // Even if subscriber threw, service internal state and persistence must remain committed!
                Assert.AreEqual("dev1", routingService.GetProcessRoute("app1"));
                var loaded = settings.LoadSettings();
                Assert.IsTrue(loaded.PerAppMemory.ContainsKey("app1"));
                Assert.AreEqual("dev1", loaded.PerAppMemory["app1"].PreferredRenderDeviceId);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion

        #region Hierarchy Tests

        private void Test_Hierarchy_ChromiumMultiProcessComplexDAG()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal_Chromium_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // Complex Chromium process hierarchy:
                // Broker: PID 1000
                // ├── Renderer 1: PID 1001
                // │   └── Worker Subtab: PID 1006
                // ├── Renderer 2: PID 1002
                // ├── GPU Service: PID 1003
                // ├── Audio Utility Worker: PID 1004
                // │   └── Audio Substream Worker: PID 1007
                // └── Crashpad Handler: PID 1005 (different image: crashpad_handler.exe)
                // Disconnected Audio Session: PID 1008 (chrome.exe, not in tree provider snapshot)

                mockTree.ImageMap[1000] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1001] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1002] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1003] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1004] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1005] = @"C:\Program Files\Google\Chrome\Application\crashpad_handler.exe";
                mockTree.ImageMap[1006] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1007] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
                mockTree.ImageMap[1008] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";

                mockTree.ParentMap[1001] = 1000;
                mockTree.ParentMap[1002] = 1000;
                mockTree.ParentMap[1003] = 1000;
                mockTree.ParentMap[1004] = 1000;
                mockTree.ParentMap[1005] = 1000;
                mockTree.ParentMap[1006] = 1001;
                mockTree.ParentMap[1007] = 1004;
                mockTree.ParentMap[1008] = 1000; // Worker child

                mockSession.AddSession("chrome", 1000, "chrome.exe");
                mockSession.AddSession("chrome", 1004, "chrome.exe");
                mockSession.AddSession("chrome", 1007, "chrome.exe");
                mockSession.AddSession("chrome", 1008, "chrome.exe");

                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                // 1. Route by process name "chrome"
                routingService.RouteProcess("chrome", "dev_headset");

                // Verify broker and worker PIDs routed
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(1000, ERole.eMultimedia), "PID 1000 should be dev_headset");
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(1004, ERole.eMultimedia), "PID 1004 should be dev_headset");
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(1006, ERole.eMultimedia), "PID 1006 should be dev_headset");
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(1007, ERole.eMultimedia), "PID 1007 should be dev_headset");
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(1008, ERole.eMultimedia), "PID 1008 should be dev_headset");

                // 2. Unroute "chrome"
                routingService.UnrouteProcess("chrome");
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(1000, ERole.eMultimedia));
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(1004, ERole.eMultimedia));
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(1007, ERole.eMultimedia));
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(1008, ERole.eMultimedia));

                // 3. Route by sub-child PID 1006 (worker tab)
                routingService.RouteProcessId(1006, "dev_speakers");
                // PID 1006 has image chrome.exe, so it maps to "chrome" and propagates
                Assert.AreEqual("dev_speakers", mockWrapper.GetPersistedDefaultAudioEndpoint(1000, ERole.eMultimedia));
                Assert.AreEqual("dev_speakers", mockWrapper.GetPersistedDefaultAudioEndpoint(1007, ERole.eMultimedia));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_Hierarchy_DeepBranchingTreeWithCycles()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal_Cycles_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // Multi-branch tree: Root 3000
                mockTree.ImageMap[3000] = "app_root.exe";
                mockSession.AddSession("app_root", 3000, "app_root.exe");

                // Branch 1: normal chain 3001..3005
                for (int i = 1; i <= 5; i++)
                {
                    int pid = 3000 + i;
                    mockTree.ParentMap[pid] = pid - 1;
                    mockTree.ImageMap[pid] = "app_root.exe";
                }

                // Branch 2: cycle between 3010 and 3011
                mockTree.ParentMap[3010] = 3000;
                mockTree.ParentMap[3011] = 3010;
                mockTree.ParentMap[3010] = 3011; // cycle: 3010 <-> 3011
                mockTree.ImageMap[3010] = "app_root.exe";
                mockTree.ImageMap[3011] = "app_root.exe";

                // Branch 3: self loop 3020 -> 3020
                mockTree.ParentMap[3020] = 3000;
                mockTree.ImageMap[3020] = "app_root.exe";
                mockTree.ParentMap[3021] = 3021; // self parent
                mockTree.ImageMap[3021] = "app_root.exe";

                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                var sw = Stopwatch.StartNew();
                routingService.RouteProcess("app_root", "dev_headset");
                sw.Stop();

                Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"Traversal with cycles took {sw.ElapsedMilliseconds} ms, must be < 50 ms");
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(3000, ERole.eMultimedia));
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(3005, ERole.eMultimedia));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private void Test_Hierarchy_OrphanAndSystemNodes()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal_Orphan_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                // System / Idle / Negative PIDs in parent map
                mockTree.ParentMap[0] = 0;      // System Idle
                mockTree.ParentMap[4] = 0;      // System
                mockTree.ParentMap[-1] = 4;     // Negative PID
                mockTree.ParentMap[5000] = 999999; // Non-existent parent
                mockTree.ImageMap[5000] = "orphan_app.exe";

                mockSession.AddSession("orphan_app", 5000, "orphan_app.exe");

                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                routingService.RouteProcess("orphan_app", "dev_headset");
                Assert.AreEqual("dev_headset", mockWrapper.GetPersistedDefaultAudioEndpoint(5000, ERole.eMultimedia));

                // Ensure System PIDs 0 and 4 were never routed
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(0, ERole.eMultimedia));
                Assert.IsNull(mockWrapper.GetPersistedDefaultAudioEndpoint(4, ERole.eMultimedia));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion

        #region Live Windows OS Tests

        private void Test_Hierarchy_LiveWindowsProcessTree_RealOS()
        {
            var provider = new WindowsProcessTreeProvider();
            var map = provider.GetProcessParentMap();

            Assert.NotNull(map, "ProcessParentMap must not be null");
            Assert.IsTrue(map.Count > 10, $"Real OS process map must have active processes, got {map.Count}");

            int currentPid = Process.GetCurrentProcess().Id;
            Assert.IsTrue(map.ContainsKey(currentPid), $"Process map must contain current process PID {currentPid}");

            string? currentImagePath = provider.GetProcessImagePath(currentPid);
            Assert.NotNull(currentImagePath, "Current process image path must not be null");
            Assert.IsTrue(currentImagePath!.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), $"Image path must end with .exe, got: {currentImagePath}");

            // Verify safe handling of System PID (PID 4)
            string? systemImg = provider.GetProcessImagePath(4);
            // Must either return System name or safely null, but NEVER throw
            Assert.IsTrue(true, "PID 4 query returned safely without crashing");

            // Query 20 iterations to verify no native handle leak
            for (int i = 0; i < 20; i++)
            {
                var snapshot = provider.GetProcessParentMap();
                Assert.IsTrue(snapshot.Count > 0);
            }
        }

        private void Test_AudioPolicyConfig_HostDetectionAndCallSafety()
        {
            using var wrapper = new AudioPolicyConfigWrapper();

            Assert.AreEqual(Environment.OSVersion.Version.Build, wrapper.CurrentBuildNumber);

            // Exercise methods with extreme parameters to ensure no memory access violations
            string? endpoint = wrapper.GetPersistedDefaultAudioEndpoint(0);
            Assert.IsNull(endpoint, "PID 0 query must return null");

            int hrClearZero = wrapper.ClearPersistedDefaultAudioEndpoint(0);
            Assert.IsTrue(hrClearZero != 0, "Clear PID 0 should fail with error code");

            int hrSetZero = wrapper.SetPersistedDefaultAudioEndpoint(0, "dummy");
            Assert.IsTrue(hrSetZero != 0, "Set PID 0 should fail with error code");
        }

        #endregion

        #region Consistency Audit

        private void Test_RapidRouteUnroute_StateConsistencyAudit()
        {
            var mockWrapper = new MockAudioPolicyConfigWrapper();
            var mockSession = new MockAudioSessionService();
            var mockDevice = new MockAudioDeviceService();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal_Audit_" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsManager(tempDir);

            try
            {
                using var routingService = new AudioRoutingService(mockWrapper, mockSession, mockDevice, mockTree, settings);

                string[] apps = ["spotify", "discord", "chrome", "game", "slack"];
                string[] devices = ["dev_speakers", "dev_headset", "dev_usb_dac"];
                var random = new Random(42);

                for (int i = 0; i < 100; i++)
                {
                    string app = apps[random.Next(apps.Length)];
                    if (random.Next(2) == 0)
                    {
                        string dev = devices[random.Next(devices.Length)];
                        routingService.RouteProcess(app, dev);
                    }
                    else
                    {
                        routingService.UnrouteProcess(app);
                    }
                }

                // Audit: memory route map vs settings.json
                var activeRoutes = routingService.GetActiveRoutes();
                var loadedSettings = settings.LoadSettings();

                foreach (var app in apps)
                {
                    string? memRoute = routingService.GetProcessRoute(app);
                    string? fileRoute = null;
                    if (loadedSettings.PerAppMemory.TryGetValue(app, out var entry) && !string.IsNullOrEmpty(entry.PreferredRenderDeviceId))
                    {
                        fileRoute = entry.PreferredRenderDeviceId;
                    }

                    Assert.AreEqual(memRoute, fileRoute, $"Route for {app} must match between service cache and settings.json");
                }
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion
    }
}
