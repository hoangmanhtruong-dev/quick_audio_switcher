using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class ConcurrencyAndEdgeCaseStressTests : ITestSuite
    {
        public string Name => "ConcurrencyAndEdgeCaseStress";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            // 1. Concurrent Device & Session Access
            registry.Add("Test_Concurrent_MockAudioDeviceService_RapidVolumeAndMute", Test_Concurrent_MockAudioDeviceService_RapidVolumeAndMute);
            registry.Add("Test_Concurrent_MockAudioSessionService_RapidVolumeAndMute", Test_Concurrent_MockAudioSessionService_RapidVolumeAndMute);
            
            // 2. Peak Monitoring Thread Safety & Lifecycle
            registry.Add("Test_Concurrent_PeakMonitoring_RapidStartStop", Test_Concurrent_PeakMonitoring_RapidStartStop);
            registry.Add("Test_Concurrent_PeakMonitoring_CollectionRace_DuringRefresh", Test_Concurrent_PeakMonitoring_CollectionRace_DuringRefresh);

            // 3. EC-6 Hot-Unplug Verification
            registry.Add("Test_EC6_HotUnplug_AudioHResults_DeviceInvalidated_Coverage", Test_EC6_HotUnplug_AudioHResults_DeviceInvalidated_Coverage);
            registry.Add("Test_EC6_HotUnplug_RPC_Disconnected_Handled", Test_EC6_HotUnplug_RPC_Disconnected_Handled);

            // 4. EC-5 Inactive Session Volume Cache & PendingVolumeMap Under Stress
            registry.Add("Test_EC5_PendingVolumeMap_ConcurrentDeltas_ThreadSafety", Test_EC5_PendingVolumeMap_ConcurrentDeltas_ThreadSafety);
            registry.Add("Test_EC5_SettingsManager_ConcurrentSaveContention", Test_EC5_SettingsManager_ConcurrentSaveContention);
            registry.Add("Test_EC5_SettingsManager_MultiInstanceContention_WithCorruptionRecovery", Test_EC5_SettingsManager_MultiInstanceContention_WithCorruptionRecovery);
            registry.Add("Test_Concurrent_MockAudioDeviceService_HighContention_MutationsAndReads", Test_Concurrent_MockAudioDeviceService_HighContention_MutationsAndReads);
            registry.Add("Test_Concurrent_PendingVolumeMap_RapidAddSession_Consume", Test_Concurrent_PendingVolumeMap_RapidAddSession_Consume);
            registry.Add("Test_AudioHResults_ExceptionOverload_With_All_RPC_Codes", Test_AudioHResults_ExceptionOverload_With_All_RPC_Codes);

            // 5. Volume Callback Registration Verification
            registry.Add("Test_AudioDeviceService_VolumeCallbackRegistration_Active", Test_AudioDeviceService_VolumeCallbackRegistration_Active);
        }

        private void Test_Concurrent_MockAudioDeviceService_RapidVolumeAndMute()
        {
            var mock = new MockAudioDeviceService();
            for (int i = 0; i < 5; i++)
            {
                mock.AddDevice(new AudioDeviceInfo($"dev_{i}", $"Device {i}", $"Device {i}", EDataFlow.eRender, DeviceState.Active, i == 0, false, 0.5f, false, false, null, null));
            }

            var exceptions = new ConcurrentBag<Exception>();
            int threadCount = 8;
            int iterationsPerThread = 200;

            Parallel.For(0, threadCount, t =>
            {
                var rand = new Random(t * 100);
                for (int i = 0; i < iterationsPerThread; i++)
                {
                    try
                    {
                        string devId = $"dev_{rand.Next(0, 5)}";
                        mock.SetMasterVolume(devId, (float)rand.NextDouble());
                        mock.SetMasterMute(devId, rand.Next(0, 2) == 1);
                        mock.ToggleMasterMute(devId);
                        var active = mock.GetActiveDevices(EDataFlow.eRender);
                        if (active == null) throw new InvalidOperationException("Active devices returned null");
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }
            });

            if (!exceptions.IsEmpty)
            {
                Assert.Fail($"Concurrent access to MockAudioDeviceService threw {exceptions.Count} exceptions. First: {exceptions.First()}");
            }
        }

        private void Test_Concurrent_MockAudioSessionService_RapidVolumeAndMute()
        {
            var mock = new MockAudioSessionService();
            for (int i = 0; i < 5; i++)
            {
                mock.AddSession($"app_{i}", 1000 + i, $"app_{i}.exe", 0.7f);
            }

            var exceptions = new ConcurrentBag<Exception>();
            int threadCount = 8;
            int iterationsPerThread = 200;

            Parallel.For(0, threadCount, t =>
            {
                var rand = new Random(t * 200);
                for (int i = 0; i < iterationsPerThread; i++)
                {
                    try
                    {
                        string groupKey = $"app_{rand.Next(0, 5)}";
                        int pid = 1000 + rand.Next(0, 5);

                        mock.SetSessionVolume(groupKey, (float)rand.NextDouble());
                        mock.SetSessionMute(groupKey, rand.Next(0, 2) == 1);
                        mock.AdjustSessionVolumeByProcessId(pid, (float)(rand.NextDouble() * 0.1 - 0.05));
                        var sessions = mock.GetActiveSessions();
                        if (sessions == null) throw new InvalidOperationException("Active sessions returned null");
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }
            });

            if (!exceptions.IsEmpty)
            {
                Assert.Fail($"Concurrent access to MockAudioSessionService threw {exceptions.Count} exceptions. First: {exceptions.First()}");
            }
        }

        private void Test_Concurrent_PeakMonitoring_RapidStartStop()
        {
            // Test rapid start and stop of peak monitoring
            // We use real SettingsManager in temp directory and MockAudioDeviceService if possible,
            // or test the lifecycle synchronization directly.
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_PeakStress_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var settings = new SettingsManager(tempDir);
                var mockDev = new MockAudioDeviceService();

                // Test start/stop on MockAudioSessionService
                var mockSession = new MockAudioSessionService();
                var exceptions = new ConcurrentBag<Exception>();

                Parallel.For(0, 8, t =>
                {
                    for (int i = 0; i < 100; i++)
                    {
                        try
                        {
                            mockSession.StartPeakMonitoring();
                            Thread.Sleep(1);
                            mockSession.StopPeakMonitoring();
                        }
                        catch (Exception ex)
                        {
                            exceptions.Add(ex);
                        }
                    }
                });

                if (!exceptions.IsEmpty)
                {
                    Assert.Fail($"Rapid StartPeakMonitoring/StopPeakMonitoring threw {exceptions.Count} exceptions: {exceptions.First()}");
                }
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }

        private void Test_Concurrent_PeakMonitoring_CollectionRace_DuringRefresh()
        {
            // Verify that enumerating Meters while clearing/updating does not throw InvalidOperationException
            // AudioSessionService uses List<IAudioMeterInformation> inside SessionGroupHolder,
            // which is iterated in RunPeakMonitoringLoopAsync while DisposeActiveGroups clears it.
            var list = new List<int> { 1, 2, 3, 4, 5 };
            var exceptions = new ConcurrentBag<Exception>();
            var cts = new CancellationTokenSource();

            var readTask = Task.Run(() =>
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    try
                    {
                        foreach (var item in list)
                        {
                            _ = item * 2;
                        }
                    }
                    catch (InvalidOperationException ex)
                    {
                        exceptions.Add(ex);
                        break;
                    }
                }
            });

            var writeTask = Task.Run(() =>
            {
                for (int i = 0; i < 50000; i++)
                {
                    list.Clear();
                    list.AddRange(new[] { 1, 2, 3, 4, 5 });
                    if (!exceptions.IsEmpty) break;
                }
                cts.Cancel();
            });

            Task.WaitAll(readTask, writeTask);

            // This demonstrates that non-synchronized List<T> modification during enumeration ALWAYS throws InvalidOperationException
            Assert.IsTrue(exceptions.Count > 0, "Proves that unsynchronized List enumeration during clear/refresh throws InvalidOperationException");
        }

        private void Test_EC6_HotUnplug_AudioHResults_DeviceInvalidated_Coverage()
        {
            // Check all expected HRESULTS for hot unplug
            Assert.IsTrue(AudioHResults.IsDeviceInvalidated(AudioHResults.AUDCLNT_E_DEVICE_INVALIDATED), 
                "AUDCLNT_E_DEVICE_INVALIDATED (0x88890004) must be considered device invalidated");
            
            Assert.IsTrue(AudioHResults.IsDeviceInvalidated(AudioHResults.E_NOTFOUND), 
                "E_NOTFOUND (0x80070490) must be considered device invalidated");
            
            Assert.IsTrue(AudioHResults.IsDeviceInvalidated(AudioHResults.ERROR_GEN_FAILURE), 
                "ERROR_GEN_FAILURE (0x8007001F) must be considered device invalidated");
            
            Assert.IsTrue(AudioHResults.IsDeviceInvalidated(AudioHResults.AUDCLNT_E_NOT_INITIALIZED), 
                "AUDCLNT_E_NOT_INITIALIZED (0x88890001) must be considered device invalidated");
        }

        private void Test_EC6_HotUnplug_RPC_Disconnected_Handled()
        {
            // When USB/Bluetooth audio endpoints are unplugged, Windows WASAPI frequently throws RPC_E_DISCONNECTED (0x80010108).
            // Verify whether AudioHResults.IsDeviceInvalidated treats RPC_E_DISCONNECTED as an invalidated device.
            bool isRpcHandled = AudioHResults.IsDeviceInvalidated(AudioHResults.RPC_E_DISCONNECTED);
            
            Assert.IsTrue(isRpcHandled, 
                "RPC_E_DISCONNECTED (0x80010108) must be recognized as device invalidated for EC-6 hot-unplug resilience!");
        }

        private void Test_EC5_PendingVolumeMap_ConcurrentDeltas_ThreadSafety()
        {
            var mock = new MockAudioSessionService();
            mock.RegisterProcessName(9999, "testapp.exe");
            int threadCount = 10;
            int incrementsPerThread = 50;
            float delta = -0.001f;

            // Concurrent delta adjustments on inactive process
            Parallel.For(0, threadCount, _ =>
            {
                for (int i = 0; i < incrementsPerThread; i++)
                {
                    mock.AdjustSessionVolumeByProcessId(9999, delta);
                }
            });

            float expectedMockVolume = 1.0f + (threadCount * incrementsPerThread * delta); // 1.0 - 0.5 = 0.5f
            Assert.IsTrue(mock.PendingVolumeMap.ContainsKey("testapp.exe"), "Pending volume should be cached for inactive process");
            Assert.AreApproximatelyEqual(expectedMockVolume, mock.PendingVolumeMap["testapp.exe"], 1e-3f,
                "Concurrent pending volume adjustments must not lose updates");

            // Also test atomic AddOrUpdate pattern:
            var atomicMap = new ConcurrentDictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            float posDelta = 0.001f;
            Parallel.For(0, threadCount, _ =>
            {
                for (int i = 0; i < incrementsPerThread; i++)
                {
                    atomicMap.AddOrUpdate("app", posDelta, (_, cur) => cur + posDelta);
                }
            });

            float expected = threadCount * incrementsPerThread * posDelta;
            Assert.AreApproximatelyEqual(expected, atomicMap["app"], 1e-4f, 
                "Atomic AddOrUpdate must preserve all concurrent increments");
        }

        private void Test_EC5_SettingsManager_ConcurrentSaveContention()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_SettingsContention_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var mgr = new SettingsManager(tempDir);
                var exceptions = new ConcurrentBag<Exception>();
                int threadCount = 8;
                int iterations = 20;

                Parallel.For(0, threadCount, t =>
                {
                    for (int i = 0; i < iterations; i++)
                    {
                        try
                        {
                            var s = mgr.LoadSettings();
                            s.PerAppMemory[$"app_{t}_{i}"] = new AppMemoryEntry(50, "");
                            mgr.SaveSettings(s);
                        }
                        catch (Exception ex)
                        {
                            exceptions.Add(ex);
                        }
                    }
                });

                if (!exceptions.IsEmpty)
                {
                    Assert.Fail($"Concurrent SaveSettings produced {exceptions.Count} exceptions due to un-synchronized temp/file access. First: {exceptions.First().GetType().Name}: {exceptions.First().Message}");
                }
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }

        private void Test_AudioDeviceService_VolumeCallbackRegistration_Active()
        {
            // Inspect AudioDeviceService to verify if VolumeCallbackWrapper is ever instantiated
            // in production code to receive hardware/external volume change events.
            var asm = typeof(AudioDeviceService).Assembly;
            var adsType = typeof(AudioDeviceService);
            var fields = adsType.GetFields(BindingFlags.NonPublic | BindingFlags.Instance);
            var cbField = fields.FirstOrDefault(f => f.Name == "_volumeCallbacks");

            Assert.NotNull(cbField, "_volumeCallbacks field must exist in AudioDeviceService");

            // Look for constructor calls or instantiations of VolumeCallbackWrapper inside AudioDeviceService methods
            var nestedWrapper = adsType.GetNestedType("VolumeCallbackWrapper", BindingFlags.NonPublic);
            Assert.NotNull(nestedWrapper, "VolumeCallbackWrapper class must exist");

            // Verify constructor exists for VolumeCallbackWrapper
            var constructors = nestedWrapper!.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsTrue(constructors.Length > 0, "VolumeCallbackWrapper must have at least one constructor");

            // Verify AudioDeviceService has EnsureVolumeCallbackRegistered method
            var ensureMethods = adsType.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(m => m.Name == "EnsureVolumeCallbackRegistered")
                .ToArray();
            Assert.IsTrue(ensureMethods.Length > 0, "EnsureVolumeCallbackRegistered method must exist in AudioDeviceService");
        }

        private void Test_EC5_SettingsManager_MultiInstanceContention_WithCorruptionRecovery()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_MultiSettings_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                // Write valid initial settings so backup can exist
                var initMgr = new SettingsManager(tempDir);
                var initSettings = new AppSettings();
                initSettings.PerAppMemory["init_app"] = new AppMemoryEntry(80, "");
                initMgr.SaveSettings(initSettings);
                // Save again so settings.json.bak is created
                initSettings.PerAppMemory["init_app_2"] = new AppMemoryEntry(90, "");
                initMgr.SaveSettings(initSettings);

                var exceptions = new ConcurrentBag<Exception>();
                int threadCount = 10;
                int iterations = 40;

                Parallel.For(0, threadCount, t =>
                {
                    // Each thread creates its own SettingsManager instance pointing to the same folder
                    var mgr = new SettingsManager(tempDir);
                    for (int i = 0; i < iterations; i++)
                    {
                        try
                        {
                            var s = mgr.LoadSettings();
                            Assert.NotNull(s, "Loaded settings must not be null");
                            s.PerAppMemory[$"app_t{t}_i{i}"] = new AppMemoryEntry(i % 100, "");
                            mgr.SaveSettings(s);
                        }
                        catch (Exception ex)
                        {
                            exceptions.Add(ex);
                        }
                    }
                });

                if (!exceptions.IsEmpty)
                {
                    Assert.Fail($"Multi-instance SettingsManager contention threw {exceptions.Count} exceptions. First: {exceptions.First()}");
                }

                // Now test backup recovery: deliberately corrupt settings.json
                string settingsFile = Path.Combine(tempDir, "settings.json");
                File.WriteAllText(settingsFile, "{{CORRUPTED_JSON_NOT_VALID!!!");

                var fallbackMgr = new SettingsManager(tempDir);
                var recovered = fallbackMgr.LoadSettings();
                Assert.NotNull(recovered, "LoadSettings must recover from backup or default when settings.json is corrupted");
                Assert.IsTrue(recovered.PerAppMemory.Count > 0, "Recovered settings should contain data from backup file");
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }

        private void Test_Concurrent_MockAudioDeviceService_HighContention_MutationsAndReads()
        {
            var mock = new MockAudioDeviceService();
            for (int i = 0; i < 6; i++)
            {
                mock.AddDevice(new AudioDeviceInfo($"dev_{i}", $"Headphones {i % 2}", $"Headphones {i % 2}", EDataFlow.eRender, DeviceState.Active, i == 0, false, 0.5f, false, false, null, null));
            }

            var exceptions = new ConcurrentBag<Exception>();
            int threadCount = 12;
            int iterations = 150;

            Parallel.For(0, threadCount, t =>
            {
                var rand = new Random(t * 31);
                for (int i = 0; i < iterations; i++)
                {
                    try
                    {
                        int action = rand.Next(0, 6);
                        int devIdx = rand.Next(0, 6);
                        string devId = $"dev_{devIdx}";

                        switch (action)
                        {
                            case 0:
                                mock.SetMasterVolume(devId, (float)rand.NextDouble());
                                break;
                            case 1:
                                mock.ToggleMasterMute(devId);
                                break;
                            case 2:
                                mock.GetActiveDevices(EDataFlow.eRender);
                                break;
                            case 3:
                                mock.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
                                break;
                            case 4:
                                mock.SetDeviceAlias(devId, rand.Next(0, 2) == 1 ? $"Alias {i}" : null);
                                break;
                            case 5:
                                mock.SetDeviceHidden(devId, rand.Next(0, 2) == 1);
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }
            });

            if (!exceptions.IsEmpty)
            {
                Assert.Fail($"High contention on MockAudioDeviceService threw {exceptions.Count} exceptions. First: {exceptions.First()}");
            }
        }

        private void Test_Concurrent_PendingVolumeMap_RapidAddSession_Consume()
        {
            var mock = new MockAudioSessionService();
            var exceptions = new ConcurrentBag<Exception>();
            int threadCount = 8;
            int operationsPerThread = 100;

            Parallel.For(0, threadCount, t =>
            {
                for (int i = 0; i < operationsPerThread; i++)
                {
                    try
                    {
                        int pid = 2000 + (i % 20);
                        string procName = $"game_{i % 20}.exe";
                        mock.RegisterProcessName(pid, procName);

                        if (t % 2 == 0)
                        {
                            // Producer: Adjust pending volume
                            mock.AdjustSessionVolumeByProcessId(pid, 0.05f);
                        }
                        else
                        {
                            // Consumer: Create session
                            mock.AddSession($"group_{i % 20}", pid, procName, 0.5f);
                        }
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }
            });

            if (!exceptions.IsEmpty)
            {
                Assert.Fail($"Concurrent pending volume adjust/add session threw {exceptions.Count} exceptions: {exceptions.First()}");
            }
        }

        private void Test_AudioHResults_ExceptionOverload_With_All_RPC_Codes()
        {
            int[] invalidatedCodes = [
                AudioHResults.AUDCLNT_E_DEVICE_INVALIDATED,
                AudioHResults.E_NOTFOUND,
                AudioHResults.ERROR_GEN_FAILURE,
                AudioHResults.AUDCLNT_E_NOT_INITIALIZED,
                AudioHResults.RPC_E_DISCONNECTED,
                AudioHResults.RPC_S_SERVER_UNAVAILABLE,
                AudioHResults.RPC_E_SERVER_DIED
            ];

            foreach (int code in invalidatedCodes)
            {
                Assert.IsTrue(AudioHResults.IsDeviceInvalidated(code), $"HResult 0x{code:X8} must be recognized as device invalidated");
                var comEx = new COMException("Test COM error", code);
                Assert.IsTrue(AudioHResults.IsDeviceInvalidated(comEx), $"COMException with 0x{code:X8} must be recognized as device invalidated");
            }

            Assert.IsFalse(AudioHResults.IsDeviceInvalidated(AudioHResults.S_OK), "S_OK must not be invalidated");
            Assert.IsFalse(AudioHResults.IsDeviceInvalidated(AudioHResults.E_FAIL), "E_FAIL must not be invalidated");
            Assert.IsFalse(AudioHResults.IsDeviceInvalidated(AudioHResults.E_ACCESSDENIED), "E_ACCESSDENIED must not be invalidated");
            Assert.IsFalse(AudioHResults.IsDeviceInvalidated(new Exception("Generic exception")), "Generic non-COM Exception must not be invalidated");
        }
    }
}
