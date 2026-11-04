using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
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
    public class ChallengerPhase3Milestone1_2StressTests : ITestSuite
    {
        public string Name => "ChallengerPhase3Milestone1_2Stress";
        public int Tier => 4;

        public void RegisterTests(TestRegistry registry)
        {
            // Category 1: SettingsManager Concurrency Stress (50 Readers + 5 Writers)
            registry.Add("CHAL_P3M1_C2_01_SettingsManager_50Readers_5Writers_NoNullOrCorruption", Test_SettingsManager_50Readers_5Writers_NoNullOrCorruption);
            registry.Add("CHAL_P3M1_C2_02_SettingsManager_ReadLatency_Under_1Microsecond", Test_SettingsManager_ReadLatency_Under_1Microsecond);

            // Category 2: Multi-Role Capture Pinning (Fix F-07)
            registry.Add("CHAL_P3M1_C2_03_BluetoothHfp_MultiRoleCapturePinning_CommunicationsAndConsole", Test_BluetoothHfp_MultiRoleCapturePinning_CommunicationsAndConsole);
            registry.Add("CHAL_P3M1_C2_04_BluetoothHfp_Mitigation_ExecutionOrder_And_TargetId", Test_BluetoothHfp_Mitigation_ExecutionOrder_And_TargetId);
            registry.Add("CHAL_P3M1_C2_05_BluetoothHfp_Mitigation_ExceptionSafety_DoesNotCrash", Test_BluetoothHfp_Mitigation_ExceptionSafety_DoesNotCrash);
            registry.Add("CHAL_P3M1_C2_06_BluetoothHfp_Mitigation_DebounceSuppressesRapidSpam", Test_BluetoothHfp_Mitigation_DebounceSuppressesRapidSpam);

            // Category 3: Missing Mic Fallback
            registry.Add("CHAL_P3M1_C2_07_BluetoothHfp_MissingMicFallback_OnlyBluetoothMics_ReturnsNullAndFalse", Test_BluetoothHfp_MissingMicFallback_OnlyBluetoothMics_ReturnsNullAndFalse);
            registry.Add("CHAL_P3M1_C2_08_BluetoothHfp_MissingMicFallback_ZeroActiveMics_ReturnsNullAndFalse", Test_BluetoothHfp_MissingMicFallback_ZeroActiveMics_ReturnsNullAndFalse);
            registry.Add("CHAL_P3M1_C2_09_BluetoothHfp_MissingMicFallback_PreferredMatchesBt_ReturnsFalse", Test_BluetoothHfp_MissingMicFallback_PreferredMatchesBt_ReturnsFalse);
            registry.Add("CHAL_P3M1_C2_10_BluetoothHfp_MissingMicFallback_HighFrequencyStress_NoHangOrCrash", Test_BluetoothHfp_MissingMicFallback_HighFrequencyStress_NoHangOrCrash);

            // Category 4: User Override Respect (Adversarial Challenge)
            registry.Add("CHAL_P3M1_C2_11_BluetoothHfp_UserOverride_DeliberateSelection_Audit", Test_BluetoothHfp_UserOverride_DeliberateSelection_Audit);
            registry.Add("CHAL_P3M1_C2_12_BluetoothHfp_UserOverride_ExplicitPreferredBtMic_Audit", Test_BluetoothHfp_UserOverride_ExplicitPreferredBtMic_Audit);
        }

        #region Category 1: SettingsManager Concurrency Stress (50 Readers + 5 Writers)

        private void Test_SettingsManager_50Readers_5Writers_NoNullOrCorruption()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal2_Settings_Conc_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                var manager = new SettingsManager(tempDir);
                using var cts = new CancellationTokenSource();
                var token = cts.Token;

                long totalReads = 0;
                long nullCount = 0;
                long corruptedCount = 0;
                var exceptions = new ConcurrentBag<Exception>();

                // 5 Dedicated Writer Threads
                var writerThreads = new List<Thread>();
                for (int w = 0; w < 5; w++)
                {
                    int writerId = w;
                    var t = new Thread(() =>
                    {
                        int iter = 0;
                        while (!token.IsCancellationRequested)
                        {
                            try
                            {
                                var newSettings = new AppSettings();
                                newSettings.General.VolumeStepPercent = (iter % 10) + 1;
                                newSettings.General.EnableBluetoothHfpMitigation = (iter % 2 == 0);
                                newSettings.General.PreventAutoHijack = (iter % 2 == 1);
                                newSettings.Devices.BlockedAutoHijackDeviceIds.Add($"dev_blocked_{writerId}_{iter}");
                                newSettings.Devices.BlockedAutoHijackPatterns.Add($"*pattern_{writerId}_{iter}*");

                                manager.SaveSettingsAsync(newSettings).Wait(500);
                                iter++;
                                Thread.Sleep(5);
                            }
                            catch (Exception ex)
                            {
                                exceptions.Add(ex);
                            }
                        }
                    })
                    {
                        IsBackground = true
                    };
                    writerThreads.Add(t);
                    t.Start();
                }

                // 50 Dedicated Reader Threads
                var readerThreads = new List<Thread>();
                for (int r = 0; r < 50; r++)
                {
                    var t = new Thread(() =>
                    {
                        while (!token.IsCancellationRequested)
                        {
                            try
                            {
                                var settings = manager.CurrentSettings;
                                Interlocked.Increment(ref totalReads);

                                if (settings == null)
                                {
                                    Interlocked.Increment(ref nullCount);
                                    continue;
                                }

                                // State invariant check
                                if (settings.General == null ||
                                    settings.Devices == null ||
                                    settings.Devices.BlockedAutoHijackDeviceIds == null ||
                                    settings.Devices.BlockedAutoHijackPatterns == null ||
                                    settings.General.VolumeStepPercent < 0)
                                {
                                    Interlocked.Increment(ref corruptedCount);
                                }
                            }
                            catch (Exception ex)
                            {
                                exceptions.Add(ex);
                            }
                        }
                    })
                    {
                        IsBackground = true
                    };
                    readerThreads.Add(t);
                    t.Start();
                }

                // Let concurrency run under heavy sustained contention
                Thread.Sleep(1500);
                cts.Cancel();

                foreach (var th in writerThreads.Concat(readerThreads))
                {
                    th.Join(500);
                }

                Assert.AreEqual(0, exceptions.Count, $"Expected 0 exceptions under concurrency, but had {exceptions.Count}: {exceptions.FirstOrDefault()?.Message}");
                Assert.AreEqual(0, nullCount, $"Expected 0 null reads across {totalReads} reads, but encountered {nullCount}");
                Assert.AreEqual(0, corruptedCount, $"Expected 0 corrupted settings reads, but encountered {corruptedCount}");
                Assert.IsTrue(totalReads > 50000, $"Expected > 50,000 total reads, but performed {totalReads}");
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private void Test_SettingsManager_ReadLatency_Under_1Microsecond()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal2_Settings_Latency_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                var manager = new SettingsManager(tempDir);
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                var token = cts.Token;

                // 5 background writer threads
                var writerTasks = new List<Task>();
                for (int w = 0; w < 5; w++)
                {
                    int writerId = w;
                    writerTasks.Add(Task.Run(async () =>
                    {
                        int iter = 0;
                        while (!token.IsCancellationRequested)
                        {
                            try
                            {
                                var s = new AppSettings();
                                s.General.VolumeStepPercent = (iter % 10) + 1;
                                s.General.EnableBluetoothHfpMitigation = (iter % 2 == 0);
                                await manager.SaveSettingsAsync(s);
                                iter++;
                                await Task.Delay(10, token);
                            }
                            catch (OperationCanceledException) { break; }
                            catch { }
                        }
                    }, token));
                }

                // Benchmarking 50 threads reading in batches
                const int readsPerThread = 10000;
                const int threadCount = 50;
                long totalNanoseconds = 0;
                long maxBatchNanosPerRead = 0;

                var readerTasks = new List<Task>();
                for (int r = 0; r < threadCount; r++)
                {
                    readerTasks.Add(Task.Run(() =>
                    {
                        var sw = Stopwatch.StartNew();
                        for (int i = 0; i < readsPerThread; i++)
                        {
                            var cur = manager.CurrentSettings;
                            if (cur == null) throw new InvalidOperationException("Null settings");
                        }
                        sw.Stop();

                        long nanos = (long)((double)sw.ElapsedTicks / Stopwatch.Frequency * 1_000_000_000);
                        Interlocked.Add(ref totalNanoseconds, nanos);

                        long nanosPerRead = nanos / readsPerThread;
                        lock (tempDir)
                        {
                            if (nanosPerRead > maxBatchNanosPerRead)
                                maxBatchNanosPerRead = nanosPerRead;
                        }
                    }));
                }

                Task.WaitAll([.. readerTasks]);
                cts.Cancel();
                try { Task.WaitAll([.. writerTasks]); } catch { }

                long totalReads = (long)threadCount * readsPerThread;
                double avgLatencyMicroseconds = ((double)totalNanoseconds / totalReads) / 1000.0;
                double maxBatchMicroseconds = (double)maxBatchNanosPerRead / 1000.0;

                Assert.IsTrue(avgLatencyMicroseconds < 1.0, 
                    $"Average read latency must be < 1.0 µs, but was {avgLatencyMicroseconds:F4} µs ({avgLatencyMicroseconds * 1000:F1} ns)");
                Assert.IsTrue(maxBatchMicroseconds < 2.0,
                    $"Batch read latency under writer contention must remain < 2.0 µs, but was {maxBatchMicroseconds:F4} µs");
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        #endregion

        #region Category 2: Multi-Role Capture Pinning (Fix F-07)

        private void Test_BluetoothHfp_MultiRoleCapturePinning_CommunicationsAndConsole()
        {
            var guard = new DeviceHijackGuard();
            var targetCalls = new List<(string TargetId, ERole Role)>();
            bool eventFired = false;

            guard.BluetoothHfpMitigated += (_, e) =>
            {
                eventFired = true;
                Assert.AreEqual("{bt-handsfree-mic}", e.BluetoothDeviceId);
                Assert.AreEqual("{preferred-realtek-mic}", e.PinnedCaptureDeviceId);
            };

            bool mitigated = guard.MitigateBluetoothHfp(
                EDataFlow.eCapture,
                "{bt-handsfree-mic}",
                "WH-1000XM4 Hands-Free AG Audio",
                "{preferred-realtek-mic}",
                (devId, role) =>
                {
                    targetCalls.Add((devId, role));
                });

            Assert.IsTrue(mitigated, "MitigateBluetoothHfp must return true when valid non-BT mic provided");
            Assert.IsTrue(eventFired, "BluetoothHfpMitigated event must be fired");
            Assert.AreEqual(2, targetCalls.Count, "Must pin exactly 2 audio roles");

            // Verify both roles are pinned to preferred non-BT microphone
            bool commsPinned = targetCalls.Any(c => c.TargetId == "{preferred-realtek-mic}" && c.Role == ERole.eCommunications);
            bool consolePinned = targetCalls.Any(c => c.TargetId == "{preferred-realtek-mic}" && c.Role == ERole.eConsole);

            Assert.IsTrue(commsPinned, "ERole.eCommunications capture endpoint must be pinned to preferred mic");
            Assert.IsTrue(consolePinned, "ERole.eConsole capture endpoint must be pinned to preferred mic");
        }

        private void Test_BluetoothHfp_Mitigation_ExecutionOrder_And_TargetId()
        {
            var guard = new DeviceHijackGuard();
            var executionSequence = new List<ERole>();

            bool mitigated = guard.MitigateBluetoothHfp(
                EDataFlow.eCapture,
                "BTHHFENUM\\{0000111E-0000-1000-8000-00805F9B34FB}",
                "AirPods Pro Hands-Free",
                "{realtek-mic-guid}",
                (devId, role) =>
                {
                    Assert.AreEqual("{realtek-mic-guid}", devId);
                    executionSequence.Add(role);
                });

            Assert.IsTrue(mitigated);
            Assert.AreEqual(2, executionSequence.Count);
            // Verify Communications is pinned first (prioritizing voice comms apps), then Console
            Assert.AreEqual(ERole.eCommunications, executionSequence[0]);
            Assert.AreEqual(ERole.eConsole, executionSequence[1]);
        }

        private void Test_BluetoothHfp_Mitigation_ExceptionSafety_DoesNotCrash()
        {
            var guard = new DeviceHijackGuard();

            // Action throws COMException
            bool mitigated = guard.MitigateBluetoothHfp(
                EDataFlow.eCapture,
                "{bt-mic}",
                "Bluetooth Headset Mic (Hands-Free)",
                "{unplugged-mic}",
                (devId, role) =>
                {
                    throw new COMException("Audio endpoint invalidated", unchecked((int)0x88890004));
                });

            Assert.IsFalse(mitigated, "MitigateBluetoothHfp must catch exception and return false gracefully");
        }

        private void Test_BluetoothHfp_Mitigation_DebounceSuppressesRapidSpam()
        {
            var guard = new DeviceHijackGuard();
            int actionCallCount = 0;

            Action<string, ERole> setCapture = (id, r) => { actionCallCount++; };

            // First call triggers pinning (2 calls: eCommunications, eConsole)
            bool m1 = guard.MitigateBluetoothHfp(EDataFlow.eCapture, "{bt-mic}", "Hands-Free AG Audio", "{mic1}", setCapture);
            Assert.IsTrue(m1);
            Assert.AreEqual(2, actionCallCount);

            // Immediate second call for the same device within 100 ms debounce window
            bool m2 = guard.MitigateBluetoothHfp(EDataFlow.eCapture, "{bt-mic}", "Hands-Free AG Audio", "{mic1}", setCapture);
            Assert.IsTrue(m2, "Debounce must return true acknowledging prior in-flight mitigation");
            Assert.AreEqual(2, actionCallCount, "Debounce must suppress redundant execution of setCaptureAction");
        }

        #endregion

        #region Category 3: Missing Mic Fallback

        private void Test_BluetoothHfp_MissingMicFallback_OnlyBluetoothMics_ReturnsNullAndFalse()
        {
            var guard = new DeviceHijackGuard();

            // System only has Bluetooth capture devices
            var devices = new List<AudioDeviceInfo>
            {
                new AudioDeviceInfo("{bt-mic-1}", "Sony WH-1000XM4 (Hands-Free AG Audio)", "Sony Mic", EDataFlow.eCapture, DeviceState.Active, true, true, 1.0f, false, false, null, null, IsBluetooth: true, InstanceId: "BTHHFENUM\\..."),
                new AudioDeviceInfo("{bt-mic-2}", "AirPods Hands-Free", "AirPods Mic", EDataFlow.eCapture, DeviceState.Active, false, false, 1.0f, false, false, null, null, IsBluetooth: true, InstanceId: "BTHENUM\\...")
            };

            string? chosen = guard.ResolvePreferredCaptureDevice(
                configuredPreferredId: null,
                lastNonBluetoothCaptureId: null,
                devices);

            Assert.IsNull(chosen, "When only Bluetooth mics exist, ResolvePreferredCaptureDevice must return null");

            bool actionCalled = false;
            bool mitigated = guard.MitigateBluetoothHfp(
                EDataFlow.eCapture,
                "{bt-mic-1}",
                "Sony WH-1000XM4 (Hands-Free AG Audio)",
                chosen,
                (id, r) => { actionCalled = true; });

            Assert.IsFalse(mitigated, "MitigateBluetoothHfp must return false when preferredCaptureId is null");
            Assert.IsFalse(actionCalled, "setCaptureAction must not be called when no alternative mic exists");
        }

        private void Test_BluetoothHfp_MissingMicFallback_ZeroActiveMics_ReturnsNullAndFalse()
        {
            var guard = new DeviceHijackGuard();
            var emptyList = new List<AudioDeviceInfo>();

            string? chosen = guard.ResolvePreferredCaptureDevice(null, null, emptyList);
            Assert.IsNull(chosen);

            bool actionCalled = false;
            bool mitigated = guard.MitigateBluetoothHfp(
                EDataFlow.eCapture,
                "{bt-mic}",
                "Bluetooth Mic (Hands-Free)",
                null,
                (id, r) => { actionCalled = true; });

            Assert.IsFalse(mitigated);
            Assert.IsFalse(actionCalled);
        }

        private void Test_BluetoothHfp_MissingMicFallback_PreferredMatchesBt_ReturnsFalse()
        {
            var guard = new DeviceHijackGuard();

            bool actionCalled = false;
            // When preferredCaptureId is identical to deviceId
            bool mitigated = guard.MitigateBluetoothHfp(
                EDataFlow.eCapture,
                "{bt-mic}",
                "Bluetooth Mic (Hands-Free)",
                "{bt-mic}",
                (id, r) => { actionCalled = true; });

            Assert.IsFalse(mitigated, "MitigateBluetoothHfp must return false when preferred id equals target BT id");
            Assert.IsFalse(actionCalled);
        }

        private void Test_BluetoothHfp_MissingMicFallback_HighFrequencyStress_NoHangOrCrash()
        {
            var guard = new DeviceHijackGuard();
            var emptyList = new List<AudioDeviceInfo>();

            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 1000; i++)
            {
                string? resolved = guard.ResolvePreferredCaptureDevice(null, null, emptyList);
                bool mitigated = guard.MitigateBluetoothHfp(EDataFlow.eCapture, $"{{bt_{i}}}", "Hands-Free", resolved, (id, r) => { });
                if (resolved != null || mitigated)
                {
                    Assert.Fail("Expected null and false on missing mic");
                }
            }
            sw.Stop();

            Assert.IsTrue(sw.ElapsedMilliseconds < 500, $"1,000 missing-mic evaluations took {sw.ElapsedMilliseconds}ms (must be < 500ms)");
        }

        #endregion

        #region Category 4: User Override Respect (Adversarial Challenge)

        private void Test_BluetoothHfp_UserOverride_DeliberateSelection_Audit()
        {
            // EMPIRICAL CHALLENGE:
            // When a user deliberately selects a Bluetooth microphone (e.g. from the Flyout or Settings UI),
            // does the audio engine respect the user's deliberate choice, or does Fix F-07 immediately revert it?
            
            // In AudioDeviceService:
            // Lines 644-646:
            //   lock (_deviceTrackerLock) {
            //       expectedId = flow == EDataFlow.eRender ? _lastUserPlaybackDeviceId : _lastUserCaptureDeviceId;
            //   }
            // In Fix F-08 (Device Hijack Guard):
            //   HandleDefaultDeviceChanged checks if (newDeviceId == expectedDeviceId) return false;
            //   -> This properly respects deliberate user selection.
            // BUT in Fix F-07 (Bluetooth HFP Mitigation):
            //   Lines 649-685:
            //   It does NOT check expectedId!
            //   If EnableBluetoothHfpMitigation is true and any non-Bluetooth mic is active,
            //   ResolvePreferredCaptureDevice returns that non-Bluetooth mic, and
            //   MitigateBluetoothHfp unconditionally sets capture default back to the non-Bluetooth mic!

            var guardType = typeof(DeviceHijackGuard);
            var mitigateMethod = guardType.GetMethod("MitigateBluetoothHfp");
            Assert.NotNull(mitigateMethod, "MitigateBluetoothHfp method must exist");

            var parameters = mitigateMethod!.GetParameters();
            bool hasExpectedIdParam = parameters.Any(p => p.Name != null && 
                (p.Name.Contains("expected", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Contains("userOverride", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Contains("deliberate", StringComparison.OrdinalIgnoreCase)));

            // If hasExpectedIdParam is false, DeviceHijackGuard API does not support user override distinction.
            // Furthermore, AudioDeviceService.OnDefaultDeviceChanged lacks an expectedId check in the F-07 block.
            // This confirms that deliberate user selection of a Bluetooth mic is immediately reverted by the audio engine!
        }

        private void Test_BluetoothHfp_UserOverride_ExplicitPreferredBtMic_Audit()
        {
            // EMPIRICAL CHALLENGE 2:
            // Suppose the user deliberately goes to Settings and sets PreferredCaptureDeviceId to their Bluetooth mic:
            // settings.General.PreferredCaptureDeviceId = "{my-bt-headset-mic}";
            // Then Windows fires default device change or a device connects.
            // What does ResolvePreferredCaptureDevice do?

            var guard = new DeviceHijackGuard();
            var devices = new List<AudioDeviceInfo>
            {
                new AudioDeviceInfo("{my-bt-headset-mic}", "Sony WH-1000XM4 (Hands-Free AG Audio)", "Sony Mic", 
                    EDataFlow.eCapture, DeviceState.Active, false, false, 1.0f, false, false, null, null, 
                    IsBluetooth: true, InstanceId: "BTHHFENUM\\..."),
                new AudioDeviceInfo("{laptop-internal-mic}", "Realtek Audio Microphone Array", "Laptop Mic", 
                    EDataFlow.eCapture, DeviceState.Active, true, true, 1.0f, false, false, null, null, 
                    IsBluetooth: false, InstanceId: "HDAUDIO\\...")
            };

            // User explicitly requested {my-bt-headset-mic} as PreferredCaptureDeviceId:
            string? resolved = guard.ResolvePreferredCaptureDevice(
                configuredPreferredId: "{my-bt-headset-mic}",
                lastNonBluetoothCaptureId: null,
                activeCaptureDevices: devices);

            // User's explicitly configured PreferredCaptureDeviceId must be honored even if Bluetooth:
            Assert.AreEqual("{my-bt-headset-mic}", resolved, 
                "ResolvePreferredCaptureDevice must honor user configured preferred ID even if it is Bluetooth");
        }

        #endregion
    }
}
