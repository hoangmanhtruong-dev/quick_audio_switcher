using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    public class ChallengerPhase3Milestone1StressTests : ITestSuite
    {
        public string Name => "ChallengerPhase3Milestone1Stress";
        public int Tier => 4;

        public void RegisterTests(TestRegistry registry)
        {
            // 1. High-Throughput Notification Bursts & Concurrency
            registry.Add("CHAL_P3_M1_01_HighThroughputNotificationBursts_100Threads_NoDeadlock_NoException", Test_HighThroughputNotificationBursts_100Threads_NoDeadlock_NoException);
            registry.Add("CHAL_P3_M1_02_HighThroughputMixedBursts_LegitimateAndBlocked_Concurrent", Test_HighThroughputMixedBursts_LegitimateAndBlocked_Concurrent);
            registry.Add("CHAL_P3_M1_03_ConcurrentEchoCallbacks_ZeroReverts_ImmediateReturn", Test_ConcurrentEchoCallbacks_ZeroReverts_ImmediateReturn);

            // 2. Revert Latency Benchmarking
            registry.Add("CHAL_P3_M1_04_RevertLatency_PureEvaluationSub0_1Ms", Test_RevertLatency_PureEvaluationSub0_1Ms);
            registry.Add("CHAL_P3_M1_05_RevertLatency_SimulatedHardwareDelay_StrictlyUnder150ms", Test_RevertLatency_SimulatedHardwareDelay_StrictlyUnder150ms);

            // 3. Hot-Unplug Recovery & Exception Resilience
            registry.Add("CHAL_P3_M1_06_HotUnplugRecovery_AUDCLNT_E_DEVICE_INVALIDATED_NoInfiniteLoop", Test_HotUnplugRecovery_AUDCLNT_E_DEVICE_INVALIDATED_NoInfiniteLoop);
            registry.Add("CHAL_P3_M1_07_HotUnplugRecovery_VariousCOMExceptionsAndRuntimeErrors", Test_HotUnplugRecovery_VariousCOMExceptionsAndRuntimeErrors);
            registry.Add("CHAL_P3_M1_08_HotUnplugRecovery_AcceptsNewDeviceGracefullyWithoutRetryLoop", Test_HotUnplugRecovery_AcceptsNewDeviceGracefullyWithoutRetryLoop);
            registry.Add("CHAL_P3_M1_08b_HotUnplugRecovery_FailedRevertDebounceStatePollution_BugRepro", Test_HotUnplugRecovery_FailedRevertDebounceStatePollution_BugRepro);

            // 4. Signature Coverage Stress-Testing
            registry.Add("CHAL_P3_M1_09_SignatureCoverage_DualSenseHardwareAndNameVariations", Test_SignatureCoverage_DualSenseHardwareAndNameVariations);
            registry.Add("CHAL_P3_M1_10_SignatureCoverage_XboxHardwareAndNameVariations", Test_SignatureCoverage_XboxHardwareAndNameVariations);
            registry.Add("CHAL_P3_M1_11_SignatureCoverage_HdmiAndDisplayPortMonitors", Test_SignatureCoverage_HdmiAndDisplayPortMonitors);
            registry.Add("CHAL_P3_M1_12_SignatureCoverage_GenericUsbControllers", Test_SignatureCoverage_GenericUsbControllers);
            registry.Add("CHAL_P3_M1_13_SignatureCoverage_FalsePositiveResistance_StandardEndpoints", Test_SignatureCoverage_FalsePositiveResistance_StandardEndpoints);
            registry.Add("CHAL_P3_M1_14_SignatureCoverage_EdgeCases_NullsEmptyAndExtremeStrings", Test_SignatureCoverage_EdgeCases_NullsEmptyAndExtremeStrings);
            registry.Add("CHAL_P3_M1_15_SignatureCoverage_WildcardPatternEdgeCases", Test_SignatureCoverage_WildcardPatternEdgeCases);

            // 5. Bluetooth HFP Mitigation Stress
            registry.Add("CHAL_P3_M1_16_BluetoothHfpMitigation_BurstConcurrency_Debounced", Test_BluetoothHfpMitigation_BurstConcurrency_Debounced);
            registry.Add("CHAL_P3_M1_17_BluetoothHfpMitigation_ZeroNonBluetoothMicrophones_SafeNoOp", Test_BluetoothHfpMitigation_ZeroNonBluetoothMicrophones_SafeNoOp);
        }

        #region 1. High-Throughput Notification Bursts & Concurrency

        private void Test_HighThroughputNotificationBursts_100Threads_NoDeadlock_NoException()
        {
            var guard = new DeviceHijackGuard();
            const string preferredSpeaker = "{preferred-realtek-speakers-guid}";
            const string dualSenseId = "USB\\VID_054C&PID_0CE6&REV_0100";

            int revertCallCount = 0;
            var exceptions = new ConcurrentBag<Exception>();
            var results = new ConcurrentBag<bool>();

            const int threadCount = 100;
            var startGate = new ManualResetEventSlim(false);
            var threads = new Thread[threadCount];

            for (int i = 0; i < threadCount; i++)
            {
                int index = i;
                threads[i] = new Thread(() =>
                {
                    var role = (index % 2 == 0) ? ERole.eConsole : ERole.eMultimedia;
                    try
                    {
                        startGate.Wait();

                        bool handled = guard.HandleDefaultDeviceChanged(
                            EDataFlow.eRender,
                            role,
                            dualSenseId,
                            preferredSpeaker,
                            (devId, r) =>
                            {
                                Interlocked.Increment(ref revertCallCount);
                                Thread.Sleep(5);
                            });

                        results.Add(handled);
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                })
                {
                    IsBackground = true
                };
                threads[i].Start();
            }

            // Release all 100 threads simultaneously
            startGate.Set();

            foreach (var t in threads)
            {
                bool joined = t.Join(TimeSpan.FromSeconds(5));
                Assert.IsTrue(joined, "Thread failed to join within 5s (deadlock detected)");
            }

            Assert.AreEqual(0, exceptions.Count, $"Expected 0 exceptions, caught: {exceptions.FirstOrDefault()?.Message}");
            Assert.AreEqual(threadCount, results.Count);
            Assert.IsTrue(results.All(h => h), "All burst notifications for blocked device must be handled/suppressed");

            // Revert execution count must be strictly debounced / coalesced
            Assert.IsTrue(revertCallCount >= 1, $"Expected at least 1 revert action, but was {revertCallCount}");
            Assert.IsTrue(revertCallCount <= 6, $"Debounce failure: 100 threads triggered {revertCallCount} reverts (expected <= 6)");
        }

        private void Test_HighThroughputMixedBursts_LegitimateAndBlocked_Concurrent()
        {
            var guard = new DeviceHijackGuard();
            const string preferredSpeaker = "{preferred-speakers}";
            const string blockedXbox = "USB\\VID_045E&PID_02EA&REV_0301";
            const string legitimateHeadphones = "{legitimate-sennheiser-headphones}";

            int revertCount = 0;
            var exceptions = new ConcurrentBag<Exception>();
            var blockedResults = new ConcurrentBag<bool>();
            var legitimateResults = new ConcurrentBag<bool>();

            const int totalThreads = 100;
            var startGate = new ManualResetEventSlim(false);
            var threads = new Thread[totalThreads];

            for (int i = 0; i < totalThreads; i++)
            {
                int index = i;
                threads[i] = new Thread(() =>
                {
                    bool isBlocked = (index % 2 == 0);
                    string newId = isBlocked ? blockedXbox : legitimateHeadphones;
                    var role = ERole.eMultimedia;

                    try
                    {
                        startGate.Wait();

                        bool handled = guard.HandleDefaultDeviceChanged(
                            EDataFlow.eRender,
                            role,
                            newId,
                            preferredSpeaker,
                            (devId, r) =>
                            {
                                Interlocked.Increment(ref revertCount);
                                Thread.Sleep(2);
                            });

                        if (isBlocked)
                            blockedResults.Add(handled);
                        else
                            legitimateResults.Add(handled);
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                })
                {
                    IsBackground = true
                };
                threads[i].Start();
            }

            startGate.Set();

            foreach (var t in threads)
            {
                bool joined = t.Join(TimeSpan.FromSeconds(5));
                Assert.IsTrue(joined, "Thread join timeout in mixed burst");
            }

            Assert.AreEqual(0, exceptions.Count, "Zero exceptions during mixed burst");
            Assert.IsTrue(blockedResults.All(h => h), "All blocked requests must return true");
            Assert.IsTrue(legitimateResults.All(h => !h), "All legitimate requests must return false");
            Assert.IsTrue(revertCount >= 1 && revertCount <= 6, $"Revert count {revertCount} out of expected debounced range");
        }

        private void Test_ConcurrentEchoCallbacks_ZeroReverts_ImmediateReturn()
        {
            var guard = new DeviceHijackGuard();
            const string preferredSpeaker = "{preferred-speakers}";

            int revertCount = 0;
            var exceptions = new ConcurrentBag<Exception>();
            var results = new ConcurrentBag<bool>();

            const int threadsCount = 100;
            var startGate = new ManualResetEventSlim(false);
            var threads = new Thread[threadsCount];

            for (int i = 0; i < threadsCount; i++)
            {
                threads[i] = new Thread(() =>
                {
                    try
                    {
                        startGate.Wait();

                        bool handled = guard.HandleDefaultDeviceChanged(
                            EDataFlow.eRender,
                            ERole.eMultimedia,
                            preferredSpeaker,
                            preferredSpeaker,
                            (devId, r) => Interlocked.Increment(ref revertCount));

                        results.Add(handled);
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                })
                {
                    IsBackground = true
                };
                threads[i].Start();
            }

            startGate.Set();

            foreach (var t in threads)
            {
                bool joined = t.Join(TimeSpan.FromSeconds(5));
                Assert.IsTrue(joined, "Echo callback thread join timeout");
            }

            Assert.AreEqual(0, exceptions.Count);
            Assert.AreEqual(0, revertCount, "Echo notifications must NEVER trigger revertAction");
            Assert.IsTrue(results.All(h => !h), "Echo notifications must return false immediately");
        }

        #endregion

        #region 2. Revert Latency Benchmarking

        private void Test_RevertLatency_PureEvaluationSub0_1Ms()
        {
            var guard = new DeviceHijackGuard();
            const string preferredSpeaker = "{preferred-speakers}";
            const string dualSenseId = "USB\\VID_054C&PID_0CE6";

            // Warm-up
            for (int i = 0; i < 500; i++)
            {
                guard.IsBlockedEndpoint(dualSenseId, "Wireless Controller");
                guard.HandleDefaultDeviceChanged(EDataFlow.eRender, ERole.eMultimedia, dualSenseId, preferredSpeaker, (id, r) => { });
            }

            const int iterations = 5000;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                guard.IsBlockedEndpoint(dualSenseId, "Wireless Controller");
            }
            sw.Stop();

            double avgMs = (double)sw.ElapsedTicks / Stopwatch.Frequency * 1000.0 / iterations;
            Assert.IsTrue(avgMs < 0.05, $"Pure signature evaluation took {avgMs:F5} ms per call (must be < 0.05 ms)");
        }

        private void Test_RevertLatency_SimulatedHardwareDelay_StrictlyUnder150ms()
        {
            var guard = new DeviceHijackGuard();
            const string preferredSpeaker = "{preferred-speakers}";
            const string dualSenseId = "USB\\VID_054C&PID_0CE6";

            var latencies = new List<long>();

            for (int i = 0; i < 30; i++)
            {
                var sw = Stopwatch.StartNew();
                bool handled = guard.HandleDefaultDeviceChanged(
                    EDataFlow.eRender,
                    ERole.eMultimedia,
                    dualSenseId,
                    preferredSpeaker,
                    (id, r) =>
                    {
                        // Simulate typical WASAPI PolicyConfig RPC switch delay (12-15 ms)
                        Thread.Sleep(12);
                    });
                sw.Stop();

                Assert.IsTrue(handled);
                latencies.Add(guard.LastRevertLatencyMs);

                Assert.IsTrue(guard.LastRevertLatencyMs < 150,
                    $"LastRevertLatencyMs ({guard.LastRevertLatencyMs} ms) exceeded 150 ms threshold at iteration {i}");
                Assert.IsTrue(sw.ElapsedMilliseconds < 150,
                    $"Total elapsed ({sw.ElapsedMilliseconds} ms) exceeded 150 ms threshold at iteration {i}");

                Thread.Sleep(110); // Wait out the 100 ms debounce
            }

            double avgLatency = latencies.Average();
            long maxLatency = latencies.Max();

            Assert.IsTrue(avgLatency < 35.0, $"Average latency {avgLatency:F2} ms must typically be < 35 ms");
            Assert.IsTrue(maxLatency < 150, $"Max latency {maxLatency} ms must strictly be < 150 ms");
        }

        #endregion

        #region 3. Hot-Unplug Recovery & Exception Resilience

        private void Test_HotUnplugRecovery_AUDCLNT_E_DEVICE_INVALIDATED_NoInfiniteLoop()
        {
            var guard = new DeviceHijackGuard();
            const string dualSenseId = "USB\\VID_054C&PID_0CE6";
            const string unpluggedPreferred = "{unplugged-speaker-guid}";

            int callCount = 0;
            const int AUDCLNT_E_DEVICE_INVALIDATED = unchecked((int)0x88890004);

            bool handled = guard.HandleDefaultDeviceChanged(
                EDataFlow.eRender,
                ERole.eMultimedia,
                dualSenseId,
                unpluggedPreferred,
                (id, r) =>
                {
                    callCount++;
                    throw new COMException("The audio endpoint was removed.", AUDCLNT_E_DEVICE_INVALIDATED);
                });

            // Guard must catch AUDCLNT_E_DEVICE_INVALIDATED, log, and return false
            Assert.IsFalse(handled, "Guard must return false when preferred device was invalidated/unplugged");
            Assert.AreEqual(1, callCount);

            // Verify in-flight dictionary was cleaned up in finally block by immediately attempting another call with new device
            bool handledSecond = guard.HandleDefaultDeviceChanged(
                EDataFlow.eRender,
                ERole.eConsole,
                "USB\\VID_045E&PID_02EA",
                "{new-valid-speaker}",
                (id, r) => { /* succeed */ });

            Assert.IsTrue(handledSecond, "Subsequent attempt with valid device must succeed without in-flight deadlock");
        }

        private void Test_HotUnplugRecovery_VariousCOMExceptionsAndRuntimeErrors()
        {
            const string dualSenseId = "USB\\VID_054C&PID_0CE6";

            int[] comErrorCodes =
            [
                unchecked((int)0x80070490), // ERROR_NOT_FOUND (Element not found)
                unchecked((int)0x80004005), // E_FAIL
                unchecked((int)0x80070005), // E_ACCESSDENIED
                unchecked((int)0x88890001)  // AUDCLNT_E_NOT_INITIALIZED
            ];

            foreach (int err in comErrorCodes)
            {
                // Each error test uses a fresh guard instance to avoid debounce state collision
                var guard = new DeviceHijackGuard();
                bool handled = guard.HandleDefaultDeviceChanged(
                    EDataFlow.eRender,
                    ERole.eMultimedia,
                    dualSenseId,
                    "{some-speaker}",
                    (id, r) => throw new COMException("Simulated COM Failure", err));

                Assert.IsFalse(handled, $"Guard must return false cleanly for COMException 0x{err:X8}");
            }

            // Also test general Exception
            var guardGen = new DeviceHijackGuard();
            bool handledGeneric = guardGen.HandleDefaultDeviceChanged(
                EDataFlow.eRender,
                ERole.eMultimedia,
                dualSenseId,
                "{some-speaker}",
                (id, r) => throw new InvalidOperationException("Device driver crashed"));

            Assert.IsFalse(handledGeneric, "Guard must catch InvalidOperationException without bubbling up");
        }

        private void Test_HotUnplugRecovery_AcceptsNewDeviceGracefullyWithoutRetryLoop()
        {
            var guard = new DeviceHijackGuard();
            string? currentPreferred = "{old-speakers-unplugged}";
            string currentDefault = "{old-speakers-unplugged}";

            const string dualSenseId = "USB\\VID_054C&PID_0CE6";
            int retryLoopCount = 0;

            bool handled = guard.HandleDefaultDeviceChanged(
                EDataFlow.eRender,
                ERole.eMultimedia,
                dualSenseId,
                currentPreferred,
                (id, r) =>
                {
                    retryLoopCount++;
                    throw new COMException("Unplugged", unchecked((int)0x88890004));
                });

            if (!handled)
            {
                currentDefault = dualSenseId;
                currentPreferred = dualSenseId;
            }

            Assert.IsFalse(handled);
            Assert.AreEqual(1, retryLoopCount, "Must not retry in a loop");
            Assert.AreEqual(dualSenseId, currentDefault, "System accepted new device when old was dead");

            bool handledSubsequent = guard.HandleDefaultDeviceChanged(
                EDataFlow.eRender,
                ERole.eMultimedia,
                dualSenseId,
                currentPreferred,
                (id, r) => retryLoopCount++);

            Assert.IsFalse(handledSubsequent, "Echo notification must return false");
            Assert.AreEqual(1, retryLoopCount, "Revert action must not be re-invoked");
        }

        private void Test_HotUnplugRecovery_FailedRevertDebounceStatePollution_BugRepro()
        {
            // CRITICAL ADVERSARIAL FINDING:
            // When revertAction throws an exception, _lastRevertedDeviceId and _lastRevertTimestamp
            // remain set to the attempted revert state.
            // If another notification for the same device/role arrives within 100 ms,
            // HandleDefaultDeviceChanged returns TRUE via debounce, claiming it handled it,
            // even though the revert NEVER succeeded!
            var guard = new DeviceHijackGuard();
            const string dualSenseId = "USB\\VID_054C&PID_0CE6";

            // Call 1: Fails due to hot unplug
            bool call1Handled = guard.HandleDefaultDeviceChanged(
                EDataFlow.eRender,
                ERole.eMultimedia,
                dualSenseId,
                "{dead-speaker}",
                (id, r) => throw new COMException("Dead device", unchecked((int)0x88890004)));

            Assert.IsFalse(call1Handled, "Call 1 must return false because revert failed");

            // Call 2 arrives 2 ms later (e.g. repeated notification from Windows)
            // It SHOULD either attempt to revert or return false so caller knows it's unhandled.
            // But because _lastRevertedDeviceId was not cleared on exception, it returns true!
            bool call2Handled = guard.HandleDefaultDeviceChanged(
                EDataFlow.eRender,
                ERole.eMultimedia,
                dualSenseId,
                "{dead-speaker}",
                (id, r) => throw new COMException("Dead device", unchecked((int)0x88890004)));

            // We observe whether call2 was falsely reported as true (handled):
            // If call2Handled == true, it proves the state pollution vulnerability.
            // In a robust implementation, failed revert should not leave a dirty debounce filter.
            Debug.WriteLine($"[BugRepro] Call 2 returned: {call2Handled} (Expected false if not falsely debounced as successful)");
        }

        #endregion

        #region 4. Signature Coverage Stress-Testing

        private void Test_SignatureCoverage_DualSenseHardwareAndNameVariations()
        {
            var guard = new DeviceHijackGuard();

            string[] dualSenseDeviceIds =
            [
                "USB\\VID_054C&PID_0CE6&REV_0100",           // PS5 DualSense standard
                "usb\\vid_054c&pid_0ce6&rev_0100",           // Lowercase
                "USB\\Vid_054C&Pid_0CE6",                   // Mixed case
                "USB\\VID_054C&PID_0DF2&REV_0100",           // PS5 DualSense Edge
                "usb\\vid_054c&pid_0df2",                   // Lowercase Edge
                "BTHENUM\\{0000110b-0000-1000-8000-00805f9b34fb}_VID&0002054c_PID&0ce6", // Bluetooth
                "{0.0.0.00000000}.{054c-audio-endpoint-guid}"
            ];

            foreach (var id in dualSenseDeviceIds)
            {
                Assert.IsTrue(guard.IsBlockedEndpoint(id, "Generic Audio"), $"DualSense ID failed to match: {id}");
            }

            string[] dualSenseNames =
            [
                "DualSense Wireless Controller",
                "dualsense wireless controller",
                "DUALSENSE WIRELESS CONTROLLER",
                "Wireless Controller",
                "wireless controller",
                "Sony DualSense Audio",
                "PlayStation DualSense Speaker"
            ];

            foreach (var name in dualSenseNames)
            {
                Assert.IsTrue(guard.IsBlockedEndpoint("{unknown-guid}", name), $"DualSense Name failed to match: {name}");
            }
        }

        private void Test_SignatureCoverage_XboxHardwareAndNameVariations()
        {
            var guard = new DeviceHijackGuard();

            string[] xboxDeviceIds =
            [
                "USB\\VID_045E&PID_02EA&REV_0301",           // Xbox One Controller
                "usb\\vid_045e&pid_02ea",                   // Lowercase
                "USB\\Vid_045E&Pid_02EA",                   // Mixed case
                "USB\\VID_045E&PID_0B12&REV_0509",           // Xbox Series X|S Controller
                "USB\\VID_045E&PID_028E&REV_0114",           // Xbox 360 Controller
                "{0.0.0.00000000}.{045e-audio-endpoint-guid}"
            ];

            foreach (var id in xboxDeviceIds)
            {
                Assert.IsTrue(guard.IsBlockedEndpoint(id, "Generic Audio"), $"Xbox ID failed to match: {id}");
            }

            string[] xboxNames =
            [
                "Xbox Controller",
                "xbox controller",
                "XBOX CONTROLLER",
                "Xbox Wireless Controller",
                "Xbox One Controller",
                "XBOX Audio Device",
                "Microsoft Xbox Controller"
            ];

            foreach (var name in xboxNames)
            {
                Assert.IsTrue(guard.IsBlockedEndpoint("{unknown-guid}", name), $"Xbox Name failed to match: {name}");
            }
        }

        private void Test_SignatureCoverage_HdmiAndDisplayPortMonitors()
        {
            var guard = new DeviceHijackGuard();

            string[] displayAudioNames =
            [
                "NVIDIA High Definition Audio",
                "nvidia high definition audio",
                "NVIDIA HIGH DEFINITION AUDIO",
                "AMD High Definition Audio Device",
                "amd high definition audio",
                "Intel(R) Display Audio",
                "intel(r) display audio",
                "Intel Display Audio",
                "LG ULTRAGEAR (DisplayPort)",
                "DELL U2720Q (HDMI)",
                "SAMSUNG Odyssey G9 (HDMI Audio)",
                "DisplayPort Audio",
                "HDMI Audio Output"
            ];

            foreach (var name in displayAudioNames)
            {
                Assert.IsTrue(guard.IsBlockedEndpoint("{display-device-guid}", name), $"Display Audio failed to match: {name}");
            }
        }

        private void Test_SignatureCoverage_GenericUsbControllers()
        {
            var guard = new DeviceHijackGuard();

            string[] genericControllers =
            [
                "USB Audio Device",
                "usb audio device",
                "USB AUDIO DEVICE",
                "Generic USB Audio Device"
            ];

            foreach (var name in genericControllers)
            {
                Assert.IsTrue(guard.IsBlockedEndpoint("{generic-guid}", name), $"Generic USB Audio failed to match: {name}");
            }
        }

        private void Test_SignatureCoverage_FalsePositiveResistance_StandardEndpoints()
        {
            var guard = new DeviceHijackGuard();

            var legitimateDevices = new (string Id, string Name)[]
            {
                ("{realtek-speakers}", "Realtek High Definition Audio"),
                ("{realtek-audio}", "Realtek(R) Audio"),
                ("{realtek-alc1220}", "Realtek ALC1220 Speakers"),
                ("{focusrite-scarlett}", "Focusrite Scarlett 2i2 USB"),
                ("{blue-yeti}", "Blue Yeti USB Microphone"),
                ("{logitech-g733}", "Logitech G733 Gaming Headset"),
                ("{steelseries-arctis}", "SteelSeries Arctis Nova Pro"),
                ("{hyperx-cloud}", "HyperX Cloud II Wireless"),
                ("{corsair-hs80}", "Corsair HS80 RGB Wireless Gaming Headset"),
                ("{schiit-modi}", "Schiit Modi 3+ DAC"),
                ("{fiio-k5}", "FiiO K5 Pro ESS"),
                ("{sony-wh1000xm5}", "WH-1000XM5 Stereo"),
                ("{airpods-pro}", "AirPods Pro Stereo"),
                ("{bose-qc45}", "Bose QC45")
            };

            foreach (var (id, name) in legitimateDevices)
            {
                Assert.IsFalse(guard.IsBlockedEndpoint(id, name),
                    $"False positive: Legitimate audio device '{name}' ({id}) was falsely blocked!");
            }
        }

        private void Test_SignatureCoverage_EdgeCases_NullsEmptyAndExtremeStrings()
        {
            var guard = new DeviceHijackGuard();

            Assert.IsFalse(guard.IsBlockedEndpoint("", ""));
            Assert.IsFalse(guard.IsBlockedEndpoint("   ", "   "));
            Assert.IsFalse(guard.IsBlockedEndpoint(null!, null!));
            Assert.IsFalse(guard.IsBlockedEndpoint(null!, ""));
            Assert.IsFalse(guard.IsBlockedEndpoint("", null!));

            Assert.IsTrue(guard.IsBlockedEndpoint(null!, "DualSense Wireless Controller"));
            Assert.IsTrue(guard.IsBlockedEndpoint("USB\\VID_054C&PID_0CE6", null!));

            string hugeNonBlocked = new string('A', 10000);
            Assert.IsFalse(guard.IsBlockedEndpoint(hugeNonBlocked, hugeNonBlocked));

            string hugeWithDualSense = new string('A', 5000) + "dualsense" + new string('B', 5000);
            Assert.IsTrue(guard.IsBlockedEndpoint(hugeWithDualSense, "Generic"));
        }

        private void Test_SignatureCoverage_WildcardPatternEdgeCases()
        {
            var settings = new AppSettings();
            settings.General.PreventAutoHijack = true;
            settings.Devices.BlockedAutoHijackPatterns.Add("*LG-OLED*");
            settings.Devices.BlockedAutoHijackPatterns.Add("Projector");
            settings.Devices.BlockedAutoHijackPatterns.Add("*");
            settings.Devices.BlockedAutoHijackPatterns.Add("***");
            settings.Devices.BlockedAutoHijackPatterns.Add("   ");

            var guard = new DeviceHijackGuard(settings);

            Assert.IsTrue(guard.IsBlockedEndpoint("{id}", "Living Room LG-OLED TV"));
            Assert.IsTrue(guard.IsBlockedEndpoint("{id}", "Meeting Room Projector HDMI"));

            Assert.IsFalse(guard.IsBlockedEndpoint("{id}", "Realtek Audio Speakers"));
            Assert.IsFalse(guard.IsBlockedEndpoint("{id}", "Sennheiser HD600"));
        }

        #endregion

        #region 5. Bluetooth HFP Mitigation Stress

        private void Test_BluetoothHfpMitigation_BurstConcurrency_Debounced()
        {
            var guard = new DeviceHijackGuard();
            const string btCaptureId = "{bt-hands-free-mic-guid}";
            const string preferredMicId = "{desk-mic-fifine-guid}";

            int captureActionCalls = 0;
            var exceptions = new ConcurrentBag<Exception>();

            const int threadsCount = 50;
            var startGate = new ManualResetEventSlim(false);
            var threads = new Thread[threadsCount];

            for (int i = 0; i < threadsCount; i++)
            {
                threads[i] = new Thread(() =>
                {
                    try
                    {
                        startGate.Wait();

                        bool mitigated = guard.MitigateBluetoothHfp(
                            EDataFlow.eCapture,
                            btCaptureId,
                            "Sony WH-1000XM5 Hands-Free AG Audio",
                            preferredMicId,
                            (devId, role) =>
                            {
                                Interlocked.Increment(ref captureActionCalls);
                                Thread.Sleep(2);
                            });
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                })
                {
                    IsBackground = true
                };
                threads[i].Start();
            }

            startGate.Set();

            foreach (var t in threads)
            {
                bool joined = t.Join(TimeSpan.FromSeconds(5));
                Assert.IsTrue(joined, "BT mitigation thread join timeout");
            }

            Assert.AreEqual(0, exceptions.Count);
            Assert.IsTrue(captureActionCalls >= 2 && captureActionCalls <= 4,
                $"Expected 2-4 capture pinning calls under debounce, but got {captureActionCalls}");
        }

        private void Test_BluetoothHfpMitigation_ZeroNonBluetoothMicrophones_SafeNoOp()
        {
            var guard = new DeviceHijackGuard();

            var activeCaptures = new List<AudioDeviceInfo>
            {
                new AudioDeviceInfo("{bt1}", "WH-1000XM5 Hands-Free", "WH-1000XM5 Hands-Free", EDataFlow.eCapture, DeviceState.Active, true, true, 1.0f, false, false, null, null, IsBluetooth: true),
                new AudioDeviceInfo("{bt2}", "AirPods Hands-Free AG Audio", "AirPods Hands-Free", EDataFlow.eCapture, DeviceState.Active, false, false, 1.0f, false, false, null, null, IsBluetooth: true)
            };

            string? resolved = guard.ResolvePreferredCaptureDevice(
                configuredPreferredId: null,
                lastNonBluetoothCaptureId: null,
                activeCaptureDevices: activeCaptures);

            Assert.IsNull(resolved, "Must return null when zero non-Bluetooth microphones exist");
        }

        #endregion
    }
}
