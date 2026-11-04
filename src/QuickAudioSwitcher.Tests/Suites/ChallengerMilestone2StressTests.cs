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
    public class ChallengerMilestone2StressTests : ITestSuite
    {
        public string Name => "ChallengerMilestone2Stress";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            // Group 1: Rapid Profile Cycling Under High Concurrency
            registry.Add("CHAL_M2_01_RapidCycling_800Cycles_16Threads_Contention", Test_RapidCycling_800Cycles_16Threads_Contention);
            registry.Add("CHAL_M2_02_RapidCycling_AlternatingDirectAndNext_HighContention", Test_RapidCycling_AlternatingDirectAndNext_HighContention);

            // Group 2: Latency SLA Verification (< 200 ms)
            registry.Add("CHAL_M2_03_LatencySLA_FullPipeline_UnderSimulatedHardwareDelay", Test_LatencySLA_FullPipeline_UnderSimulatedHardwareDelay);
            registry.Add("CHAL_M2_04_LatencySLA_HeavyLoadBurst_P99Analysis", Test_LatencySLA_HeavyLoadBurst_P99Analysis);

            // Group 3: Boundary Conditions
            registry.Add("CHAL_M2_05_Boundary_EmptyProfileList", Test_Boundary_EmptyProfileList);
            registry.Add("CHAL_M2_06_Boundary_SingleProfileList", Test_Boundary_SingleProfileList);
            registry.Add("CHAL_M2_07_Boundary_CorruptAndExtremeFields", Test_Boundary_CorruptAndExtremeFields);
            registry.Add("CHAL_M2_08_Boundary_DuplicateAndCasingAndWhitespaceIds", Test_Boundary_DuplicateAndCasingAndWhitespaceIds);

            // Group 4: Thread Safety & Concurrency Stress
            registry.Add("CHAL_M2_09_ThreadSafety_ConcurrentReadProfilesWhileMutating", Test_ThreadSafety_ConcurrentReadProfilesWhileMutating);
            registry.Add("CHAL_M2_10_ThreadSafety_ActiveProfileChanged_ReentrantRead", Test_ThreadSafety_ActiveProfileChanged_ReentrantRead);
            registry.Add("CHAL_M2_11_ThreadSafety_SubscriberThrowsOrSlowsDown", Test_ThreadSafety_SubscriberThrowsOrSlowsDown);
            registry.Add("CHAL_M2_12_Adversarial_RaceCondition_DeleteActiveWhileActivating", Test_Adversarial_RaceCondition_DeleteActiveWhileActivating);
            registry.Add("CHAL_M2_13_Adversarial_RaceCondition_ConcurrentActivations_OutdatedOverwritesNewer", Test_Adversarial_RaceCondition_ConcurrentActivations_OutdatedOverwritesNewer);
        }

        private static AudioDeviceInfo CreateRenderDevice(string id, string name) =>
            new(id, name, name, EDataFlow.eRender, DeviceState.Active, false, false, 0.7f, false, false, null, "Speaker");

        private static AudioDeviceInfo CreateCaptureDevice(string id, string name) =>
            new(id, name, name, EDataFlow.eCapture, DeviceState.Active, false, false, 0.9f, false, false, null, "Microphone");

        #region Group 1: Rapid Profile Cycling Under High Concurrency

        private void Test_RapidCycling_800Cycles_16Threads_Contention()
        {
            var mockDev = new MockAudioDeviceService();
            for (int i = 1; i <= 5; i++)
            {
                mockDev.AddDevice(CreateRenderDevice($"render_{i}", $"Speaker {i}"));
                mockDev.AddDevice(CreateCaptureDevice($"capture_{i}", $"Mic {i}"));
            }

            var profiles = Enumerable.Range(1, 5).Select(i => new AudioProfile
            {
                Id = $"prof_{i}",
                Name = $"Profile {i}",
                RenderDeviceId = $"render_{i}",
                CaptureDeviceId = $"capture_{i}",
                DefaultOutputVolume = 50 + (i * 10),
                DefaultMicVolume = 60 + (i * 8)
            }).ToList();

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: profiles);

            const int threadCount = 16;
            const int cyclesPerThread = 50;
            var exceptions = new ConcurrentBag<Exception>();
            int successfulCycles = 0;

            var threads = new Thread[threadCount];
            var barrier = new Barrier(threadCount);

            for (int t = 0; t < threadCount; t++)
            {
                threads[t] = new Thread(() =>
                {
                    barrier.SignalAndWait();
                    for (int c = 0; c < cyclesPerThread; c++)
                    {
                        try
                        {
                            bool cycled = mgr.ActivateNextProfile();
                            if (cycled)
                            {
                                Interlocked.Increment(ref successfulCycles);
                            }
                            else
                            {
                                exceptions.Add(new InvalidOperationException("ActivateNextProfile returned false unexpectedly."));
                            }
                        }
                        catch (Exception ex)
                        {
                            exceptions.Add(ex);
                        }
                    }
                });
                threads[t].Start();
            }

            foreach (var thread in threads)
            {
                Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "Thread timed out - potential deadlock detected.");
            }

            Assert.AreEqual(0, exceptions.Count, $"Encountered {exceptions.Count} exceptions during rapid cycling: {exceptions.FirstOrDefault()?.Message}");
            Assert.AreEqual(threadCount * cyclesPerThread, successfulCycles, "All 800 cycles must succeed.");
            Assert.NotNull(mgr.ActiveProfile, "ActiveProfile must not be null after cycling.");
            Assert.IsTrue(profiles.Any(p => p.Id == mgr.ActiveProfile!.Id), "ActiveProfile must be one of the registered profiles.");
        }

        private void Test_RapidCycling_AlternatingDirectAndNext_HighContention()
        {
            var mockDev = new MockAudioDeviceService();
            for (int i = 1; i <= 6; i++)
            {
                mockDev.AddDevice(CreateRenderDevice($"dev_r_{i}", $"Render {i}"));
            }

            var profiles = Enumerable.Range(1, 6).Select(i => new AudioProfile
            {
                Id = $"p_{i}",
                Name = $"Profile {i}",
                RenderDeviceId = $"dev_r_{i}"
            }).ToList();

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: profiles);

            const int threadCount = 16;
            var exceptions = new ConcurrentBag<Exception>();
            var barrier = new Barrier(threadCount);
            var threads = new Thread[threadCount];

            for (int t = 0; t < threadCount; t++)
            {
                int threadId = t;
                threads[t] = new Thread(() =>
                {
                    barrier.SignalAndWait();
                    for (int i = 0; i < 40; i++)
                    {
                        try
                        {
                            if (threadId % 2 == 0)
                            {
                                mgr.ActivateNextProfile();
                            }
                            else
                            {
                                string targetId = $"p_{(i % 6) + 1}";
                                mgr.ActivateProfile(targetId);
                            }
                        }
                        catch (Exception ex)
                        {
                            exceptions.Add(ex);
                        }
                    }
                });
                threads[t].Start();
            }

            foreach (var thread in threads)
            {
                Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "Thread timed out - deadlock in alternating cycling.");
            }

            Assert.AreEqual(0, exceptions.Count, $"Encountered exceptions: {exceptions.FirstOrDefault()?.Message}");
            Assert.NotNull(mgr.ActiveProfile);
            Assert.IsTrue(profiles.Any(p => p.Id == mgr.ActiveProfile!.Id));
        }

        #endregion

        #region Group 2: Latency SLA Verification (< 200 ms)

        private void Test_LatencySLA_FullPipeline_UnderSimulatedHardwareDelay()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("r_complex", "Complex Speakers"));
            mockDev.AddDevice(CreateCaptureDevice("c_complex", "Complex Mic"));

            var mockSession = new MockAudioSessionService();
            for (int i = 1; i <= 10; i++)
            {
                mockSession.AddSession($"app_{i}.exe", 2000 + i, $"app_{i}.exe", 0.5f);
            }

            var mockPolicy = new MockAudioPolicyConfigWrapper();
            var mockTree = new MockProcessTreeProvider();
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chal_Latency_" + Guid.NewGuid().ToString("N"));

            try
            {
                var settingsMgr = new SettingsManager(tempDir);
                using var routingService = new AudioRoutingService(mockPolicy, mockSession, mockDev, mockTree, settingsMgr);

                var volumeOverrides = new Dictionary<string, int>();
                var routingOverrides = new Dictionary<string, string>();
                for (int i = 1; i <= 10; i++)
                {
                    volumeOverrides[$"app_{i}.exe"] = 20 + i * 5;
                    routingOverrides[$"app_{i}.exe"] = "r_complex";
                }

                var fullProfile = new AudioProfile
                {
                    Id = "p_full",
                    Name = "Full Overrides Profile",
                    RenderDeviceId = "r_complex",
                    CaptureDeviceId = "c_complex",
                    DefaultOutputVolume = 85,
                    DefaultMicVolume = 95,
                    ForceMicUnmute = true,
                    IsPlaybackMuted = false,
                    AppVolumeOverrides = volumeOverrides,
                    AppRoutingOverrides = routingOverrides
                };

                var mgr = new ProfileManager(
                    deviceService: mockDev,
                    sessionService: mockSession,
                    routingService: routingService,
                    initialProfiles: [fullProfile]);

                // Perform 50 consecutive full activations and verify EVERY invocation satisfies < 200ms
                for (int iter = 0; iter < 50; iter++)
                {
                    bool activated = mgr.ActivateProfile("p_full");
                    Assert.IsTrue(activated, "Activation must succeed");
                    Assert.IsTrue(mgr.LastActivationDuration < TimeSpan.FromMilliseconds(200),
                        $"SLA violation: iteration {iter} took {mgr.LastActivationDuration.TotalMilliseconds:F2}ms (must be < 200ms)");
                }
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, true); } catch { }
                }
            }
        }

        private void Test_LatencySLA_HeavyLoadBurst_P99Analysis()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("r_bench", "Bench Speakers"));
            mockDev.AddDevice(CreateCaptureDevice("c_bench", "Bench Mic"));

            var p1 = new AudioProfile { Id = "p1", Name = "P1", RenderDeviceId = "r_bench", CaptureDeviceId = "c_bench" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2", RenderDeviceId = "r_bench", CaptureDeviceId = "c_bench" };

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: [p1, p2]);

            const int iterations = 200;
            var latencies = new List<double>(iterations);

            for (int i = 0; i < iterations; i++)
            {
                mgr.ActivateNextProfile();
                latencies.Add(mgr.LastActivationDuration.TotalMilliseconds);
            }

            latencies.Sort();
            double p50 = latencies[(int)(iterations * 0.50)];
            double p95 = latencies[(int)(iterations * 0.95)];
            double p99 = latencies[(int)(iterations * 0.99)];
            double max = latencies[^1];

            // All must be < 200ms SLA
            Assert.IsTrue(max < 200.0, $"Max latency {max:F2}ms violated 200ms SLA");
            Assert.IsTrue(p99 < 50.0, $"P99 latency {p99:F2}ms exceeded 50ms threshold");
            Assert.IsTrue(p50 < 10.0, $"P50 latency {p50:F2}ms exceeded 10ms threshold");
        }

        #endregion

        #region Group 3: Boundary Conditions

        private void Test_Boundary_EmptyProfileList()
        {
            var mgr = new ProfileManager();

            Assert.AreEqual(0, mgr.Profiles.Count, "Empty manager must have 0 profiles");
            Assert.IsNull(mgr.ActiveProfile, "ActiveProfile must be null when empty");

            // ActivateNext on empty list
            Assert.IsFalse(mgr.ActivateNextProfile(), "ActivateNextProfile must return false on empty list");

            // Activate direct ID on empty list
            Assert.IsFalse(mgr.ActivateProfile("nonexistent"), "ActivateProfile must return false for nonexistent on empty list");
            Assert.IsFalse(mgr.ActivateProfile(""), "ActivateProfile must return false for empty ID");
            Assert.IsFalse(mgr.ActivateProfile("   "), "ActivateProfile must return false for whitespace ID");

            // Delete on empty list
            mgr.DeleteProfile("ghost");
            mgr.DeleteProfile("");
            Assert.AreEqual(0, mgr.Profiles.Count);

            // GetProfile on empty list
            Assert.IsNull(mgr.GetProfile("any"));

            // Update on empty list must throw KeyNotFoundException
            Assert.Throws<KeyNotFoundException>(() => mgr.UpdateProfile(new AudioProfile { Id = "ghost", Name = "Ghost" }));
        }

        private void Test_Boundary_SingleProfileList()
        {
            var solo = new AudioProfile { Id = "solo_1", Name = "Solo Profile", DefaultOutputVolume = 65 };
            var mgr = new ProfileManager(initialProfiles: [solo]);

            Assert.AreEqual(1, mgr.Profiles.Count);
            Assert.NotNull(mgr.ActiveProfile);
            Assert.AreEqual("solo_1", mgr.ActiveProfile!.Id);

            // ActivateNext 10 times in a row must return true and stay on solo_1
            for (int i = 0; i < 10; i++)
            {
                bool cycled = mgr.ActivateNextProfile();
                Assert.IsTrue(cycled, $"ActivateNextProfile iteration {i} should succeed on single profile");
                Assert.AreEqual("solo_1", mgr.ActiveProfile?.Id);
            }

            // Deleting the single profile
            AudioProfile? observedActive = solo;
            mgr.ActiveProfileChanged += (s, active) => observedActive = active;

            mgr.DeleteProfile("solo_1");
            Assert.AreEqual(0, mgr.Profiles.Count);
            Assert.IsNull(mgr.ActiveProfile, "ActiveProfile must be null after deleting sole profile");
            Assert.IsNull(observedActive, "ActiveProfileChanged event must report null after deleting sole profile");
        }

        private void Test_Boundary_CorruptAndExtremeFields()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("r_valid", "Valid Render"));

            var mockSession = new MockAudioSessionService();
            mockSession.AddSession("test.exe", 9999, "test.exe", 0.5f);

            var extremeProfile = new AudioProfile
            {
                Id = "p_extreme",
                Name = null!, // Null Name boundary
                Icon = null!, // Null Icon boundary
                RenderDeviceId = "   ", // Whitespace device ID
                CaptureDeviceId = null!, // Null device ID
                DefaultOutputVolume = -5000, // Extreme negative volume
                DefaultMicVolume = 50000, // Extreme positive volume
                ForceMicUnmute = true,
                AppVolumeOverrides = null!, // Null dictionary boundary
                AppRoutingOverrides = null!, // Null dictionary boundary
                AppMuteOverrides = null!,
                Hotkey = null
            };

            var mgr = new ProfileManager(
                deviceService: mockDev,
                sessionService: mockSession,
                initialProfiles: [extremeProfile]);

            // Activation must execute gracefully without crashing or throwing NullReferenceException
            bool success = mgr.ActivateProfile("p_extreme");
            Assert.IsTrue(success, "Corrupt/extreme fields profile activation must succeed gracefully");

            // Overrides were null, session volume should remain unchanged
            var session = mockSession.GetActiveSessions().FirstOrDefault(s => s.GroupKey == "test.exe");
            Assert.NotNull(session);
            Assert.AreApproximatelyEqual(0.5f, session!.Volume, 1e-3f);
        }

        private void Test_Boundary_DuplicateAndCasingAndWhitespaceIds()
        {
            var mgr = new ProfileManager();
            mgr.AddProfile(new AudioProfile { Id = "work", Name = "Work Profile" });

            // Duplicate exact ID
            Assert.Throws<InvalidOperationException>(() => mgr.AddProfile(new AudioProfile { Id = "work", Name = "Work 2" }));

            // Duplicate case-insensitive ID
            Assert.Throws<InvalidOperationException>(() => mgr.AddProfile(new AudioProfile { Id = "WORK", Name = "Work Upper" }));
            Assert.Throws<InvalidOperationException>(() => mgr.AddProfile(new AudioProfile { Id = "WoRk", Name = "Work Mixed" }));

            // Empty or whitespace-only IDs
            Assert.Throws<ArgumentException>(() => mgr.AddProfile(new AudioProfile { Id = "" }));
            Assert.Throws<ArgumentException>(() => mgr.AddProfile(new AudioProfile { Id = "   " }));
            Assert.Throws<ArgumentException>(() => mgr.AddProfile(new AudioProfile { Id = "\t\r\n" }));

            // Null profile
            Assert.Throws<ArgumentNullException>(() => mgr.AddProfile(null!));
            Assert.Throws<ArgumentNullException>(() => mgr.UpdateProfile(null!));

            // Update nonexistent ID
            Assert.Throws<KeyNotFoundException>(() => mgr.UpdateProfile(new AudioProfile { Id = "missing_id", Name = "Missing" }));

            // Delete safe no-op on nonexistent, empty, null
            mgr.DeleteProfile("nonexistent");
            mgr.DeleteProfile("");
            mgr.DeleteProfile(null!);
            Assert.AreEqual(1, mgr.Profiles.Count);
        }

        #endregion

        #region Group 4: Thread Safety & Concurrency Stress

        private void Test_ThreadSafety_ConcurrentReadProfilesWhileMutating()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_r", "Render"));

            var initial = Enumerable.Range(1, 10).Select(i => new AudioProfile
            {
                Id = $"seed_{i}",
                Name = $"Seed {i}",
                RenderDeviceId = "dev_r"
            }).ToList();

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: initial);

            var cts = new CancellationTokenSource();
            var exceptions = new ConcurrentBag<Exception>();
            int readCount = 0;
            int writeCount = 0;

            const int readerThreads = 12;
            const int writerThreads = 6;
            var threads = new List<Thread>();

            // Reader threads
            for (int r = 0; r < readerThreads; r++)
            {
                var th = new Thread(() =>
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        try
                        {
                            var list = mgr.Profiles; // Snapshot read
                            int count = list.Count;
                            foreach (var item in list)
                            {
                                if (item.Id == null) throw new InvalidOperationException("Profile Id was null!");
                            }
                            var active = mgr.ActiveProfile;
                            Interlocked.Increment(ref readCount);
                            Thread.Yield();
                        }
                        catch (Exception ex)
                        {
                            exceptions.Add(ex);
                        }
                    }
                })
                { IsBackground = true };
                threads.Add(th);
                th.Start();
            }

            // Writer threads
            for (int w = 0; w < writerThreads; w++)
            {
                int writerId = w;
                var th = new Thread(() =>
                {
                    int counter = 0;
                    while (!cts.Token.IsCancellationRequested)
                    {
                        try
                        {
                            counter++;
                            string tempId = $"dyn_{writerId}_{counter}";

                            // Add
                            mgr.AddProfile(new AudioProfile { Id = tempId, Name = tempId });

                            // Update
                            mgr.UpdateProfile(new AudioProfile { Id = tempId, Name = tempId + "_upd" });

                            // Cycle or direct activate
                            if (counter % 2 == 0)
                            {
                                mgr.ActivateNextProfile();
                            }
                            else
                            {
                                mgr.ActivateProfile(tempId);
                            }

                            // Delete
                            mgr.DeleteProfile(tempId);

                            Interlocked.Increment(ref writeCount);
                            Thread.Yield();
                        }
                        catch (Exception ex)
                        {
                            exceptions.Add(ex);
                        }
                    }
                })
                { IsBackground = true };
                threads.Add(th);
                th.Start();
            }

            // Stress run for 1500 ms
            Thread.Sleep(1500);
            cts.Cancel();

            foreach (var th in threads)
            {
                th.Join(TimeSpan.FromSeconds(5));
            }

            Assert.AreEqual(0, exceptions.Count, $"Encountered exceptions during concurrent read/mutate: {exceptions.FirstOrDefault()?.ToString()}");
            Assert.IsTrue(readCount > 500, $"Reader should have executed many iterations: actual {readCount}");
            Assert.IsTrue(writeCount > 100, $"Writer should have executed many iterations: actual {writeCount}");
            Assert.IsTrue(mgr.Profiles.Count >= 10, "Base seed profiles must still be intact");
        }

        private void Test_ThreadSafety_ActiveProfileChanged_ReentrantRead()
        {
            var p1 = new AudioProfile { Id = "re_1", Name = "Reentrant 1" };
            var p2 = new AudioProfile { Id = "re_2", Name = "Reentrant 2" };

            var mgr = new ProfileManager(initialProfiles: [p1, p2]);

            var exceptions = new ConcurrentBag<Exception>();
            int reentrantInvocations = 0;

            // Subscriber reads mgr.Profiles and mgr.ActiveProfile re-entrantly inside the event
            mgr.ActiveProfileChanged += (s, active) =>
            {
                try
                {
                    var profiles = mgr.Profiles;
                    var current = mgr.ActiveProfile;
                    Assert.NotNull(profiles);
                    Assert.AreEqual(2, profiles.Count);
                    Assert.NotNull(current);
                    Interlocked.Increment(ref reentrantInvocations);
                }
                catch (Exception ex)
                {
                    exceptions.Add(ex);
                }
            };

            // Rapidly cycle across multiple threads
            const int threads = 8;
            Parallel.For(0, threads, _ =>
            {
                for (int i = 0; i < 20; i++)
                {
                    mgr.ActivateNextProfile();
                }
            });

            Assert.AreEqual(0, exceptions.Count, $"Re-entrant reads failed: {exceptions.FirstOrDefault()?.Message}");
            Assert.IsTrue(reentrantInvocations > 0, "Subscriber must have been invoked re-entrantly");
        }

        private void Test_ThreadSafety_SubscriberThrowsOrSlowsDown()
        {
            var p1 = new AudioProfile { Id = "sub_p1", Name = "Sub P1" };
            var p2 = new AudioProfile { Id = "sub_p2", Name = "Sub P2" };

            var mgr = new ProfileManager(initialProfiles: [p1, p2]);

            // Subscriber 1: deliberately throws
            mgr.ActiveProfileChanged += (s, e) => throw new InvalidOperationException("Subscriber 1 deliberate crash");

            // Subscriber 2: slow subscriber (simulates UI dispatcher queue lag)
            int sub2Received = 0;
            mgr.ActiveProfileChanged += (s, e) =>
            {
                Thread.Sleep(2);
                Interlocked.Increment(ref sub2Received);
            };

            // Subscriber 3: normal subscriber
            int sub3Received = 0;
            mgr.ActiveProfileChanged += (s, e) => Interlocked.Increment(ref sub3Received);

            for (int i = 0; i < 10; i++)
            {
                bool success = mgr.ActivateNextProfile();
                Assert.IsTrue(success, "Manager must succeed despite throwing subscriber");
            }

            Assert.AreEqual(10, sub2Received, "Subscriber 2 must receive all events despite subscriber 1 throwing");
            Assert.AreEqual(10, sub3Received, "Subscriber 3 must receive all events despite subscriber 1 throwing");
        }

        private void Test_Adversarial_RaceCondition_DeleteActiveWhileActivating()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_race", "Race Render"));

            var p1 = new AudioProfile { Id = "race_1", Name = "Race 1", RenderDeviceId = "dev_race" };
            var p2 = new AudioProfile { Id = "race_2", Name = "Race 2", RenderDeviceId = "dev_race" };

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: [p1, p2]);

            // When device volume is being set during ActivateProfile("race_1"), delete "race_1"!
            mockDev.DeviceVolumeChanged += (s, e) =>
            {
                if (e.DeviceId == "dev_race")
                {
                    // Concurrently delete the profile that is currently activating
                    mgr.DeleteProfile("race_1");
                }
            };

            // Trigger activation of race_1
            mgr.ActivateProfile("race_1");

            // Verify invariant:
            // "race_1" was deleted. Profiles only contains "race_2".
            var currentProfiles = mgr.Profiles;
            Assert.AreEqual(1, currentProfiles.Count);
            Assert.AreEqual("race_2", currentProfiles[0].Id);

            // What is ActiveProfile?
            // If the race condition exists, ActiveProfile was resurrected as race_1!
            Assert.NotNull(mgr.ActiveProfile, "ActiveProfile must not be null");
            Assert.IsTrue(currentProfiles.Any(p => p.Id == mgr.ActiveProfile!.Id),
                $"CRITICAL BUG REPRODUCED: ActiveProfile '{mgr.ActiveProfile?.Id}' is an orphaned reference to a deleted profile! It does not exist in Profiles: [{string.Join(", ", currentProfiles.Select(p => p.Id))}]");
        }

        private void Test_Adversarial_RaceCondition_ConcurrentActivations_OutdatedOverwritesNewer()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_slow", "Slow Render"));
            mockDev.AddDevice(CreateRenderDevice("dev_fast", "Fast Render"));

            var slowP = new AudioProfile { Id = "slow_p", Name = "Slow Profile", RenderDeviceId = "dev_slow" };
            var fastP = new AudioProfile { Id = "fast_p", Name = "Fast Profile", RenderDeviceId = "dev_fast" };

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: [slowP, fastP]);

            // Add delay hook for dev_slow
            mockDev.DeviceVolumeChanged += (s, e) =>
            {
                if (e.DeviceId == "dev_slow")
                {
                    Thread.Sleep(50);
                }
            };

            // Thread 1 launches slow activation
            var taskSlow = Task.Run(() => mgr.ActivateProfile("slow_p"));

            // Wait 10ms so taskSlow has definitely acquired target and started COM call
            Thread.Sleep(10);

            // Thread 2 launches fast activation (issued AFTER slow activation)
            var taskFast = Task.Run(() => mgr.ActivateProfile("fast_p"));

            Task.WaitAll(taskSlow, taskFast);

            // Since fast_p was activated AFTER slow_p, the resulting ActiveProfile should be fast_p!
            Assert.AreEqual("fast_p", mgr.ActiveProfile?.Id,
                $"RACE CONDITION: Outdated activation 'slow_p' completed last and clobbered newer activation 'fast_p'! Actual ActiveProfile: '{mgr.ActiveProfile?.Id}'");
        }

        #endregion
    }
}
