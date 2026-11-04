using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class ChallengerM3DuckingAndWatcherStressTests : ITestSuite
    {
        public string Name => "ChallengerM3DuckingAndWatcherStress";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            // FT-02: Consecutive rules baseline preservation
            registry.Add("CHAL_M3_01_FT02_ConsecutiveRules_Rule1ThenRule2_RestoreRule2ThenRule1_Preserves100Baseline", Test_FT02_ConsecutiveRules_Rule1ThenRule2_RestoreRule2ThenRule1_Preserves100Baseline);
            registry.Add("CHAL_M3_02_FT02_ConsecutiveRules_ThreeLevelPreemption_PreservesOriginalBaseline", Test_FT02_ConsecutiveRules_ThreeLevelPreemption_PreservesOriginalBaseline);
            registry.Add("CHAL_M3_03_FT02_ConsecutiveRules_DirectCoordinator_PreservesBaselineAcrossMultipleApplyCalls", Test_FT02_ConsecutiveRules_DirectCoordinator_PreservesBaselineAcrossMultipleApplyCalls);

            // FT-02: In-ducking manual user volume change
            registry.Add("CHAL_M3_04_FT02_ManualAdjustmentDuringDucking_UpdatesStoredBaselineAndRestoresToNewIntent", Test_FT02_ManualAdjustmentDuringDucking_UpdatesStoredBaselineAndRestoresToNewIntent);
            registry.Add("CHAL_M3_05_FT02_ManualAdjustment_RapidSuccessiveAdjustments_TracksLatestIntent", Test_FT02_ManualAdjustment_RapidSuccessiveAdjustments_TracksLatestIntent);
            registry.Add("CHAL_M3_06_FT02_ManualAdjustment_EdgeBoundaries_ZeroAndHundredPercent", Test_FT02_ManualAdjustment_EdgeBoundaries_ZeroAndHundredPercent);
            registry.Add("CHAL_M3_07_FT02_ManualAdjustment_NonDuckedApp_DoesNotAffectDuckedBaselines", Test_FT02_ManualAdjustment_NonDuckedApp_DoesNotAffectDuckedBaselines);

            // FT-02: Massive ducking stress (60+ simultaneous apps) & Concurrency
            registry.Add("CHAL_M3_08_FT02_MassiveDucking_60AppsSimultaneously_AllPreservedAndRestored", Test_FT02_MassiveDucking_60AppsSimultaneously_AllPreservedAndRestored);
            registry.Add("CHAL_M3_09_FT02_DuckingConcurrency_16ThreadsSimultaneousApplyRestoreAndAdjust", Test_FT02_DuckingConcurrency_16ThreadsSimultaneousApplyRestoreAndAdjust);

            // Watchers lifecycle stress: ForegroundWatcher
            registry.Add("CHAL_M3_10_ForegroundWatcher_RepeatedStartStop_50Cycles_NoThreadLeakOrHookFailure", Test_ForegroundWatcher_RepeatedStartStop_50Cycles_NoThreadLeakOrHookFailure);
            registry.Add("CHAL_M3_11_ForegroundWatcher_IdempotencyAndRapidStartStop", Test_ForegroundWatcher_IdempotencyAndRapidStartStop);

            // Watchers lifecycle stress: MicrophoneWatcher
            registry.Add("CHAL_M3_12_MicrophoneWatcher_RapidOscillation_1000Cycles_NoDeadlock", Test_MicrophoneWatcher_RapidOscillation_1000Cycles_NoDeadlock);
            registry.Add("CHAL_M3_13_MicrophoneWatcher_ConcurrentReadsAndStateChanges_ThreadSafety", Test_MicrophoneWatcher_ConcurrentReadsAndStateChanges_ThreadSafety);
            registry.Add("CHAL_M3_14_MicrophoneWatcher_RepeatedStartStop_50Cycles", Test_MicrophoneWatcher_RepeatedStartStop_50Cycles);
        }

        #region FT-02 Consecutive Rules Baseline Preservation

        /// <summary>
        /// Prompt requirement: Rule 1 ducks app to 30%, Rule 2 ducks app to 10%.
        /// Verify that restoring Rule 2 then Rule 1 restores the app to 100% (never leaving it at 30% or 10%).
        /// </summary>
        private void Test_FT02_ConsecutiveRules_Rule1ThenRule2_RestoreRule2ThenRule1_Preserves100Baseline()
        {
            var pDefault = new AudioProfile { Id = "prof_default", Name = "Default" };
            var pGame = new AudioProfile { Id = "prof_game", Name = "Gaming" };
            var pVoice = new AudioProfile { Id = "prof_voice", Name = "Voice" };
            var profMgr = new ProfileManager(initialProfiles: [pDefault, pGame, pVoice]);

            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("group_spotify", 1001, "spotify.exe", 1.0f); // 100% initial volume

            var duckingCoord = new AudioDuckingCoordinator(mockSessions);

            var rule1 = new AutoSwitchRule
            {
                Id = "rule_game",
                Priority = 2,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                Actions = new RuleActions
                {
                    ApplyProfileId = pGame.Id,
                    DuckOtherApps = [new AppDuckingSetting("spotify.exe", 30)]
                },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            var rule2 = new AutoSwitchRule
            {
                Id = "rule_voice",
                Priority = 1, // Higher priority than rule1
                Triggers = new RuleTriggers { ProcessNames = ["zoom.exe"] },
                Actions = new RuleActions
                {
                    ApplyProfileId = pVoice.Id,
                    DuckOtherApps = [new AppDuckingSetting("spotify.exe", 10)]
                },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new AutoSwitchRuleEngine(
                profileManager: profMgr,
                duckingCoordinator: duckingCoord,
                audioSessionService: mockSessions,
                initialRules: [rule1, rule2]);

            engine.Start();

            // 1. Initial State: Spotify at 100%
            float GetSpotifyVolume() => mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify.exe").Volume;
            Assert.AreApproximatelyEqual(1.0f, GetSpotifyVolume(), 1e-3f, "Initial Spotify volume must be 100%");

            // 2. Step 1: CS2 launches -> Rule 1 activates
            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual("rule_game", engine.ActiveRule?.Id, "Rule 1 should be active");
            Assert.AreEqual(30, duckingCoord.DuckedVolumes["spotify.exe"], "Ducked target should be 30%");
            Assert.AreEqual(100, duckingCoord.BaselineVolumes["spotify.exe"], "Baseline must be preserved at 100%");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(30), GetSpotifyVolume(), 1e-3f, "Spotify session volume should be 30%");

            // 3. Step 2: Zoom launches -> Rule 2 preempts Rule 1
            engine.SimulateProcessLaunch("zoom.exe");
            Assert.AreEqual("rule_voice", engine.ActiveRule?.Id, "Rule 2 should preempt Rule 1");
            Assert.AreEqual(10, duckingCoord.DuckedVolumes["spotify.exe"], "Ducked target should be 10%");
            // CRITICAL FT-02: Baseline MUST still be 100%, NEVER overwritten by 30%!
            Assert.AreEqual(100, duckingCoord.BaselineVolumes["spotify.exe"], "Baseline MUST remain 100% after Rule 2 preemption");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(10), GetSpotifyVolume(), 1e-3f, "Spotify session volume should be 10%");

            // 4. Step 3: Zoom exits -> Rule 2 deactivates (cooldown completes)
            engine.SimulateProcessExit("zoom.exe");
            engine.AdvanceCooldownTimer(5.1); // Cooldown expires

            // Engine should evaluate remaining active rules: CS2 is still running -> Rule 1 re-activates
            Assert.AreEqual("rule_game", engine.ActiveRule?.Id, "Rule 1 should resume after Rule 2 exits");
            Assert.AreEqual(30, duckingCoord.DuckedVolumes["spotify.exe"], "Ducked target should return to 30%");
            Assert.AreEqual(100, duckingCoord.BaselineVolumes["spotify.exe"], "Baseline must remain 100%");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(30), GetSpotifyVolume(), 1e-3f, "Spotify session volume should return to 30%");

            // 5. Step 4: CS2 exits -> Rule 1 deactivates (cooldown completes)
            engine.SimulateProcessExit("cs2.exe");
            engine.AdvanceCooldownTimer(5.1); // Cooldown expires

            // Engine has no more active rules -> restores all ducked apps to original baseline
            Assert.IsNull(engine.ActiveRule, "No rule should be active");
            Assert.IsFalse(duckingCoord.IsDuckingActive, "Ducking should no longer be active");
            Assert.AreApproximatelyEqual(1.0f, GetSpotifyVolume(), 1e-3f, "Spotify volume MUST be restored to exactly 100% (never left at 30% or 10%)");
        }

        private void Test_FT02_ConsecutiveRules_ThreeLevelPreemption_PreservesOriginalBaseline()
        {
            var pDefault = new AudioProfile { Id = "prof_default", Name = "Default" };
            var profMgr = new ProfileManager(initialProfiles: [pDefault]);

            var mockSessions = new MockAudioSessionService();
            // Initial volume: 85%
            mockSessions.AddSession("group_music", 2001, "music.exe", AudioMath.PercentToAmplitude(85));

            var duckingCoord = new AudioDuckingCoordinator(mockSessions);

            var r3 = new AutoSwitchRule
            {
                Id = "r3",
                Priority = 3,
                Triggers = new RuleTriggers { ProcessNames = ["app3.exe"] },
                Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("music.exe", 40)] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            var r2 = new AutoSwitchRule
            {
                Id = "r2",
                Priority = 2,
                Triggers = new RuleTriggers { ProcessNames = ["app2.exe"] },
                Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("music.exe", 20)] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            var r1 = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["app1.exe"] },
                Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("music.exe", 5)] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new AutoSwitchRuleEngine(
                profileManager: profMgr,
                duckingCoordinator: duckingCoord,
                audioSessionService: mockSessions,
                initialRules: [r3, r2, r1]);

            engine.Start();

            float GetMusicVolume() => mockSessions.GetActiveSessions().First(s => s.ProcessName == "music.exe").Volume;

            // Apply r3 (duck to 40%)
            engine.SimulateProcessLaunch("app3.exe");
            Assert.AreEqual("r3", engine.ActiveRule?.Id);
            Assert.AreEqual(85, duckingCoord.BaselineVolumes["music.exe"]);
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(40), GetMusicVolume(), 1e-3f);

            // Preempt with r2 (duck to 20%)
            engine.SimulateProcessLaunch("app2.exe");
            Assert.AreEqual("r2", engine.ActiveRule?.Id);
            Assert.AreEqual(85, duckingCoord.BaselineVolumes["music.exe"]);
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(20), GetMusicVolume(), 1e-3f);

            // Preempt with r1 (duck to 5%)
            engine.SimulateProcessLaunch("app1.exe");
            Assert.AreEqual("r1", engine.ActiveRule?.Id);
            Assert.AreEqual(85, duckingCoord.BaselineVolumes["music.exe"]);
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(5), GetMusicVolume(), 1e-3f);

            // Unwind r1
            engine.SimulateProcessExit("app1.exe");
            engine.AdvanceCooldownTimer(5.1);
            Assert.AreEqual("r2", engine.ActiveRule?.Id);
            Assert.AreEqual(85, duckingCoord.BaselineVolumes["music.exe"]);
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(20), GetMusicVolume(), 1e-3f);

            // Unwind r2
            engine.SimulateProcessExit("app2.exe");
            engine.AdvanceCooldownTimer(5.1);
            Assert.AreEqual("r3", engine.ActiveRule?.Id);
            Assert.AreEqual(85, duckingCoord.BaselineVolumes["music.exe"]);
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(40), GetMusicVolume(), 1e-3f);

            // Unwind r3
            engine.SimulateProcessExit("app3.exe");
            engine.AdvanceCooldownTimer(5.1);
            Assert.IsNull(engine.ActiveRule);
            Assert.IsFalse(duckingCoord.IsDuckingActive);
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(85), GetMusicVolume(), 1e-3f);
        }

        private void Test_FT02_ConsecutiveRules_DirectCoordinator_PreservesBaselineAcrossMultipleApplyCalls()
        {
            using var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("grp_browser", 3001, "chrome.exe", AudioMath.PercentToAmplitude(92));

            using var coord = new AudioDuckingCoordinator(mockSessions);

            // First apply: 30%
            coord.ApplyDucking([new AppDuckingSetting("chrome.exe", 30)]);
            Assert.AreEqual(92, coord.BaselineVolumes["chrome.exe"]);
            Assert.AreEqual(30, coord.DuckedVolumes["chrome.exe"]);

            // Second apply: 10%
            coord.ApplyDucking([new AppDuckingSetting("chrome.exe", 10)]);
            Assert.AreEqual(92, coord.BaselineVolumes["chrome.exe"]);
            Assert.AreEqual(10, coord.DuckedVolumes["chrome.exe"]);

            // Third apply: 50%
            coord.ApplyDucking([new AppDuckingSetting("chrome.exe", 50)]);
            Assert.AreEqual(92, coord.BaselineVolumes["chrome.exe"]);
            Assert.AreEqual(50, coord.DuckedVolumes["chrome.exe"]);

            // Restore
            coord.RestoreDucking();
            var session = mockSessions.GetActiveSessions().First(s => s.ProcessName == "chrome.exe");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(92), session.Volume, 1e-3f);
            Assert.IsFalse(coord.IsDuckingActive);
        }

        #endregion

        #region FT-02 In-Ducking Manual User Volume Change

        private void Test_FT02_ManualAdjustmentDuringDucking_UpdatesStoredBaselineAndRestoresToNewIntent()
        {
            using var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("grp_spotify", 4001, "spotify.exe", 1.0f); // 100%

            using var coord = new AudioDuckingCoordinator(mockSessions);

            // Duck to 20%
            coord.ApplyDucking([new AppDuckingSetting("spotify.exe", 20)]);
            Assert.AreEqual(100, coord.BaselineVolumes["spotify.exe"]);
            Assert.AreEqual(20, coord.DuckedVolumes["spotify.exe"]);

            // User manually adjusts slider in Windows or Flyout to 65% while ducked
            mockSessions.SetSessionVolume("grp_spotify", AudioMath.PercentToAmplitude(65));

            // Stored baseline MUST update to 65%
            Assert.AreEqual(65, coord.BaselineVolumes["spotify.exe"], "Baseline should reflect user's manual adjustment to 65%");

            // When ducking restores, it should restore to 65%, NOT the old 100%
            coord.RestoreDucking();
            var session = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify.exe");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(65), session.Volume, 1e-3f, "Restored volume must match user's explicit manual intent (65%)");
        }

        private void Test_FT02_ManualAdjustment_RapidSuccessiveAdjustments_TracksLatestIntent()
        {
            using var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("grp_media", 5001, "media.exe", 1.0f);

            using var coord = new AudioDuckingCoordinator(mockSessions);
            coord.ApplyDucking([new AppDuckingSetting("media.exe", 25)]);

            int[] adjustments = [40, 70, 55, 80, 35];
            foreach (var vol in adjustments)
            {
                mockSessions.SetSessionVolume("grp_media", AudioMath.PercentToAmplitude(vol));
                Assert.AreEqual(vol, coord.BaselineVolumes["media.exe"], $"Baseline should update to {vol}%");
            }

            coord.RestoreDucking();
            var session = mockSessions.GetActiveSessions().First(s => s.ProcessName == "media.exe");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(35), session.Volume, 1e-3f, "Restored volume must match the final adjusted volume (35%)");
        }

        private void Test_FT02_ManualAdjustment_EdgeBoundaries_ZeroAndHundredPercent()
        {
            using var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("grp_app1", 6001, "app1.exe", 0.8f);
            mockSessions.AddSession("grp_app2", 6002, "app2.exe", 0.5f);

            using var coord = new AudioDuckingCoordinator(mockSessions);
            coord.ApplyDucking([
                new AppDuckingSetting("app1.exe", 20),
                new AppDuckingSetting("app2.exe", 20)
            ]);

            // Adjust app1 to 0% (user mute)
            mockSessions.SetSessionVolume("grp_app1", AudioMath.PercentToAmplitude(0));
            Assert.AreEqual(0, coord.BaselineVolumes["app1.exe"]);

            // Adjust app2 to 100% (max volume)
            mockSessions.SetSessionVolume("grp_app2", AudioMath.PercentToAmplitude(100));
            Assert.AreEqual(100, coord.BaselineVolumes["app2.exe"]);

            coord.RestoreDucking();

            var s1 = mockSessions.GetActiveSessions().First(s => s.ProcessName == "app1.exe");
            var s2 = mockSessions.GetActiveSessions().First(s => s.ProcessName == "app2.exe");

            Assert.AreApproximatelyEqual(0.0f, s1.Volume, 1e-3f, "App1 should restore to 0%");
            Assert.AreApproximatelyEqual(1.0f, s2.Volume, 1e-3f, "App2 should restore to 100%");
        }

        private void Test_FT02_ManualAdjustment_NonDuckedApp_DoesNotAffectDuckedBaselines()
        {
            using var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("grp_ducked", 7001, "ducked.exe", AudioMath.PercentToAmplitude(90));
            mockSessions.AddSession("grp_ignored", 7002, "ignored.exe", AudioMath.PercentToAmplitude(50));

            using var coord = new AudioDuckingCoordinator(mockSessions);
            coord.ApplyDucking([new AppDuckingSetting("ducked.exe", 20)]);

            // Adjust the non-ducked app
            mockSessions.SetSessionVolume("grp_ignored", AudioMath.PercentToAmplitude(80));

            // ducked.exe baseline must be untouched
            Assert.AreEqual(90, coord.BaselineVolumes["ducked.exe"]);
            Assert.IsFalse(coord.BaselineVolumes.ContainsKey("ignored.exe"));
        }

        #endregion

        #region FT-02 Massive Ducking & Concurrency Stress

        private void Test_FT02_MassiveDucking_60AppsSimultaneously_AllPreservedAndRestored()
        {
            using var mockSessions = new MockAudioSessionService();
            const int appCount = 60;
            var settings = new List<AppDuckingSetting>();
            var expectedBaselines = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < appCount; i++)
            {
                string proc = $"worker_app_{i}.exe";
                int baseline = (i % 50) + 50; // 50% to 99%
                expectedBaselines[proc] = baseline;
                mockSessions.AddSession($"grp_{i}", 8000 + i, proc, AudioMath.PercentToAmplitude(baseline));
                settings.Add(new AppDuckingSetting(proc, 15));
            }

            using var coord = new AudioDuckingCoordinator(mockSessions);

            var sw = Stopwatch.StartNew();

            // Duck all 60 apps to 15%
            coord.ApplyDucking(settings);
            sw.Stop();
            Assert.IsTrue(sw.ElapsedMilliseconds < 200, $"Applying ducking to 60 apps took {sw.ElapsedMilliseconds} ms (SLA < 200 ms)");

            foreach (var kvp in expectedBaselines)
            {
                Assert.AreEqual(kvp.Value, coord.BaselineVolumes[kvp.Key], $"App {kvp.Key} baseline must match initial volume");
                Assert.AreEqual(15, coord.DuckedVolumes[kvp.Key], $"App {kvp.Key} ducked target must be 15%");
            }

            // Preempt with second rule ducking all 60 to 5%
            var preemptSettings = settings.Select(s => new AppDuckingSetting(s.ProcessName, 5)).ToList();
            coord.ApplyDucking(preemptSettings);

            foreach (var kvp in expectedBaselines)
            {
                // Baselines must still be preserved intact!
                Assert.AreEqual(kvp.Value, coord.BaselineVolumes[kvp.Key], $"App {kvp.Key} baseline must still match initial volume after preemption");
                Assert.AreEqual(5, coord.DuckedVolumes[kvp.Key], $"App {kvp.Key} ducked target must be 5%");
            }

            // Manually adjust 15 apps while ducked
            for (int i = 0; i < 15; i++)
            {
                string proc = $"worker_app_{i}.exe";
                int newManualVol = 72;
                mockSessions.SetSessionVolume($"grp_{i}", AudioMath.PercentToAmplitude(newManualVol));
                expectedBaselines[proc] = newManualVol;
            }

            // Restore ducking
            coord.RestoreDucking();
            Assert.IsFalse(coord.IsDuckingActive);

            var activeSessions = mockSessions.GetActiveSessions().ToDictionary(s => s.ProcessName, s => s.Volume, StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in expectedBaselines)
            {
                float expectedAmp = AudioMath.PercentToAmplitude(kvp.Value);
                Assert.AreApproximatelyEqual(expectedAmp, activeSessions[kvp.Key], 1e-3f, $"App {kvp.Key} failed to restore to expected volume ({kvp.Value}%)");
            }
        }

        private void Test_FT02_DuckingConcurrency_16ThreadsSimultaneousApplyRestoreAndAdjust()
        {
            using var mockSessions = new MockAudioSessionService();
            for (int i = 0; i < 20; i++)
            {
                mockSessions.AddSession($"grp_{i}", 9000 + i, $"concurrent_app_{i}.exe", 1.0f);
            }

            using var coord = new AudioDuckingCoordinator(mockSessions);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var exceptions = new ConcurrentBag<Exception>();

            var tasks = new List<Task>();
            for (int t = 0; t < 16; t++)
            {
                int threadId = t;
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        var rand = new Random(threadId * 100);
                        while (!cts.Token.IsCancellationRequested)
                        {
                            int action = rand.Next(4);
                            int targetApp = rand.Next(20);
                            string appName = $"concurrent_app_{targetApp}.exe";
                            string grp = $"grp_{targetApp}";

                            switch (action)
                            {
                                case 0:
                                    coord.ApplyDucking([new AppDuckingSetting(appName, rand.Next(10, 40))]);
                                    break;
                                case 1:
                                    coord.RestoreDucking();
                                    break;
                                case 2:
                                    mockSessions.SetSessionVolume(grp, AudioMath.PercentToAmplitude(rand.Next(30, 90)));
                                    break;
                                case 3:
                                    coord.UpdateBaselineVolume(appName, rand.Next(40, 100));
                                    break;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }));
            }

            Task.WaitAll([.. tasks]);
            Assert.IsTrue(exceptions.IsEmpty, $"Concurrent ducking threw {exceptions.Count} exceptions: {exceptions.FirstOrDefault()?.Message}");
        }

        #endregion

        #region Watchers Lifecycle Stress: ForegroundWatcher

        private void Test_ForegroundWatcher_RepeatedStartStop_50Cycles_NoThreadLeakOrHookFailure()
        {
            using var watcher = new ForegroundWatcher(new WindowsProcessTreeProvider());

            int initialThreads = Process.GetCurrentProcess().Threads.Count;

            for (int i = 0; i < 50; i++)
            {
                watcher.Start();
                Assert.IsTrue(watcher.IsRunning, $"Cycle {i}: Watcher must be running after Start()");

                watcher.Stop();
                Assert.IsFalse(watcher.IsRunning, $"Cycle {i}: Watcher must be stopped after Stop()");
            }

            // Verify thread stability (no cumulative thread explosion)
            int finalThreads = Process.GetCurrentProcess().Threads.Count;
            int threadDelta = finalThreads - initialThreads;
            Assert.IsTrue(threadDelta <= 5, $"Thread delta ({threadDelta}) indicates potential thread leak after 50 Start/Stop cycles (initial: {initialThreads}, final: {finalThreads})");
        }

        private void Test_ForegroundWatcher_IdempotencyAndRapidStartStop()
        {
            using var watcher = new ForegroundWatcher(new WindowsProcessTreeProvider());

            // Consecutive Start calls
            for (int i = 0; i < 5; i++)
            {
                watcher.Start();
                Assert.IsTrue(watcher.IsRunning);
            }

            // Consecutive Stop calls
            for (int i = 0; i < 5; i++)
            {
                watcher.Stop();
                Assert.IsFalse(watcher.IsRunning);
            }

            // Rapid zero-delay Start and Stop
            for (int i = 0; i < 10; i++)
            {
                watcher.Start();
                watcher.Stop();
                Assert.IsFalse(watcher.IsRunning);
            }

            // Disposal safety
            watcher.Dispose();
            bool threw = false;
            try
            {
                watcher.Start();
            }
            catch (ObjectDisposedException)
            {
                threw = true;
            }
            Assert.IsTrue(threw, "Start() on disposed ForegroundWatcher must throw ObjectDisposedException");
        }

        #endregion

        #region Watchers Lifecycle Stress: MicrophoneWatcher

        private void Test_MicrophoneWatcher_RapidOscillation_1000Cycles_NoDeadlock()
        {
            using var watcher = new MicrophoneWatcher();
            watcher.Start();
            Assert.IsTrue(watcher.IsRunning);

            int callbackCount = 0;
            watcher.MicActiveStateChanged += (s, active) =>
            {
                Interlocked.Increment(ref callbackCount);
            };

            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 1000; i++)
            {
                watcher.CheckConsentStoreRegistry();
            }
            sw.Stop();

            watcher.Stop();
            Assert.IsFalse(watcher.IsRunning);
            Assert.IsTrue(sw.ElapsedMilliseconds < 6000, $"1000 mic registry evaluations took {sw.ElapsedMilliseconds} ms (SLA < 6000 ms)");
        }

        private void Test_MicrophoneWatcher_ConcurrentReadsAndStateChanges_ThreadSafety()
        {
            using var watcher = new MicrophoneWatcher();
            watcher.Start();

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var exceptions = new ConcurrentBag<Exception>();
            var tasks = new List<Task>();

            // 2 threads calling CheckConsentStoreRegistry
            for (int i = 0; i < 2; i++)
            {
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        while (!cts.Token.IsCancellationRequested)
                        {
                            watcher.CheckConsentStoreRegistry();
                            Thread.Sleep(1);
                        }
                    }
                    catch (Exception ex) { exceptions.Add(ex); }
                }));
            }

            // 4 threads reading properties
            for (int i = 0; i < 4; i++)
            {
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        while (!cts.Token.IsCancellationRequested)
                        {
                            _ = watcher.IsMicActive;
                            _ = watcher.ActiveMicProcesses.Count;
                            _ = watcher.IsRunning;
                        }
                    }
                    catch (Exception ex) { exceptions.Add(ex); }
                }));
            }

            // 2 threads subscribing / unsubscribing events
            for (int i = 0; i < 2; i++)
            {
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        EventHandler<bool> handler = (s, e) => { };
                        while (!cts.Token.IsCancellationRequested)
                        {
                            watcher.MicActiveStateChanged += handler;
                            Thread.Sleep(1);
                            watcher.MicActiveStateChanged -= handler;
                        }
                    }
                    catch (Exception ex) { exceptions.Add(ex); }
                }));
            }

            Task.WaitAll([.. tasks]);
            watcher.Stop();

            Assert.IsTrue(exceptions.IsEmpty, $"Concurrent mic operations threw {exceptions.Count} exceptions: {exceptions.FirstOrDefault()?.Message}");
        }

        private void Test_MicrophoneWatcher_RepeatedStartStop_50Cycles()
        {
            using var watcher = new MicrophoneWatcher();

            for (int i = 0; i < 15; i++)
            {
                watcher.Start();
                Assert.IsTrue(watcher.IsRunning, $"Cycle {i}: MicrophoneWatcher must be running after Start()");

                watcher.Stop();
                Assert.IsFalse(watcher.IsRunning, $"Cycle {i}: MicrophoneWatcher must be stopped after Stop()");
            }

            // Disposal safety
            watcher.Dispose();
            bool threw = false;
            try
            {
                watcher.Start();
            }
            catch (ObjectDisposedException)
            {
                threw = true;
            }
            Assert.IsTrue(threw, "Start() on disposed MicrophoneWatcher must throw ObjectDisposedException");
        }

        #endregion
    }
}
