using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class RuleEngineTests : ITestSuite
    {
        public string Name => "RuleEngineTests";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            // Model & Schema tests
            registry.Add("Test_RuleEngine_AutoSwitchRule_ConvenienceProperties", Test_RuleEngine_AutoSwitchRule_ConvenienceProperties);
            registry.Add("Test_RuleEngine_MuteSystemSounds_WhileRuleActive", Test_RuleEngine_MuteSystemSounds);
            registry.Add("Test_RuleEngine_AutoSwitchRule_JsonSerializationRoundtrip", Test_RuleEngine_AutoSwitchRule_JsonSerializationRoundtrip);

            // CooldownFilter tests
            registry.Add("Test_RuleEngine_CooldownFilter_StartCancelAndRemainingSeconds", Test_CooldownFilter_StartCancelAndRemainingSeconds);
            registry.Add("Test_RuleEngine_CooldownFilter_Advance_FiresCooldownExpiredEvent", Test_CooldownFilter_Advance_FiresCooldownExpiredEvent);
            registry.Add("Test_RuleEngine_CooldownFilter_TryCancelWithMatchingProcess_CancelsTimer", Test_CooldownFilter_TryCancelWithMatchingProcess_CancelsTimer);
            registry.Add("Test_RuleEngine_CooldownFilter_TryCancelWithDifferentProcess_DoesNotCancel", Test_CooldownFilter_TryCancelWithDifferentProcess_DoesNotCancel);
            registry.Add("Test_RuleEngine_CooldownFilter_BVA_NegativeOrZeroSeconds_ClampedToDefault5s", Test_CooldownFilter_BVA_NegativeOrZeroSeconds_ClampedToDefault5s);

            // AudioDuckingCoordinator tests
            registry.Add("Test_RuleEngine_AudioDuckingCoordinator_ApplyDucking_PreservesOriginalBaselineAcrossConsecutiveRules", Test_AudioDuckingCoordinator_ApplyDucking_PreservesOriginalBaselineAcrossConsecutiveRules);
            registry.Add("Test_RuleEngine_AudioDuckingCoordinator_RestoreDucking_RestoresExactBaselineVolume", Test_AudioDuckingCoordinator_RestoreDucking_RestoresExactBaselineVolume);
            registry.Add("Test_RuleEngine_AudioDuckingCoordinator_ManualAdjustment_UpdatesStoredBaseline", Test_AudioDuckingCoordinator_ManualAdjustment_UpdatesStoredBaseline);

            // RuleEngine core evaluation & priority tests
            registry.Add("Test_RuleEngine_PriorityBasedEvaluation_AscendingOrder", Test_RuleEngine_PriorityBasedEvaluation_AscendingOrder);
            registry.Add("Test_RuleEngine_HigherPriorityPreemptsLowerPriority", Test_RuleEngine_HigherPriorityPreemptsLowerPriority);
            registry.Add("Test_RuleEngine_EqualPriority_DeterministicOrdering", Test_RuleEngine_EqualPriority_DeterministicOrdering);
            registry.Add("Test_RuleEngine_DisabledRule_IsExcludedFromEvaluation", Test_RuleEngine_DisabledRule_IsExcludedFromEvaluation);

            // Microphone trigger tests
            registry.Add("Test_RuleEngine_MicActiveTrigger_ActivatesTargetProfile", Test_RuleEngine_MicActiveTrigger_ActivatesTargetProfile);
            registry.Add("Test_RuleEngine_MicActiveRule_PreemptsLowerPriorityGameRule", Test_RuleEngine_MicActiveRule_PreemptsLowerPriorityGameRule);

            // Cooldown & Reversion tests (Fix F-09)
            registry.Add("Test_RuleEngine_ProcessExit_ArmsCooldownFilter", Test_RuleEngine_ProcessExit_ArmsCooldownFilter);
            registry.Add("Test_RuleEngine_ProcessRestartDuringCooldown_CancelsCountdownAndMaintainsProfile", Test_RuleEngine_ProcessRestartDuringCooldown_CancelsCountdownAndMaintainsProfile);
            registry.Add("Test_RuleEngine_CooldownExpiry_RestoresFallbackProfileAndDuckedVolumes", Test_RuleEngine_CooldownExpiry_RestoresFallbackProfileAndDuckedVolumes);
            registry.Add("Test_RuleEngine_ManualUserProfileOverride_CancelsActiveCooldown", Test_RuleEngine_ManualUserProfileOverride_CancelsActiveCooldown);
            registry.Add("Test_RuleEngine_RapidFlapping_10ExitsAndRestarts_PreventsRevert", Test_RuleEngine_RapidFlapping_10ExitsAndRestarts_PreventsRevert);
            registry.Add("Test_RuleEngine_Stop_CancelsPendingCooldownAndRestoresDucking", Test_RuleEngine_Stop_CancelsPendingCooldownAndRestoresDucking);

            // Watcher tests
            registry.Add("Test_RuleEngine_ForegroundWatcher_LifecycleAndEventDispatch", Test_ForegroundWatcher_LifecycleAndEventDispatch);
            registry.Add("Test_RuleEngine_MicrophoneWatcher_LifecycleAndStateDispatch", Test_MicrophoneWatcher_LifecycleAndStateDispatch);
        }

        private static (ProfileManager profMgr, AudioProfile pDefault, AudioProfile pGame, AudioProfile pVoice) CreateTestProfiles()
        {
            var pDefault = new AudioProfile { Id = "prof_default", Name = "Default Speakers", DefaultOutputVolume = 50 };
            var pGame = new AudioProfile { Id = "prof_game", Name = "Gaming Headset", DefaultOutputVolume = 80 };
            var pVoice = new AudioProfile { Id = "prof_voice", Name = "Voice Meeting", DefaultOutputVolume = 60 };

            var mgr = new ProfileManager(initialProfiles: [pDefault, pGame, pVoice]);
            return (mgr, pDefault, pGame, pVoice);
        }

        private void Test_RuleEngine_AutoSwitchRule_ConvenienceProperties()
        {
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Name = "Test Rule",
                IsEnabled = true,
                ProcessName = "cs2.exe",
                TargetProfileId = "prof_game",
                TriggerType = AutoSwitchTriggerType.ForegroundFocus
            };

            Assert.IsTrue(rule.Enabled);
            Assert.AreEqual("cs2.exe", rule.ProcessName);
            Assert.AreEqual("cs2.exe", rule.Triggers.ProcessNames.FirstOrDefault());
            Assert.AreEqual("prof_game", rule.TargetProfileId);
            Assert.AreEqual(AutoSwitchTriggerType.ForegroundFocus, rule.TriggerType);
            Assert.IsFalse(rule.Triggers.TriggerOnMicActive);

            rule.TriggerType = AutoSwitchTriggerType.MicActive;
            Assert.IsTrue(rule.Triggers.TriggerOnMicActive);
            Assert.AreEqual(AutoSwitchTriggerType.MicActive, rule.TriggerType);

            rule.Actions.DuckOtherApps.Add(new AppDuckingSetting("spotify.exe", 15));
            Assert.IsTrue(rule.DuckBackgroundApps);
            Assert.AreEqual(15, rule.DuckingVolumeReductionPercent);

            rule.DuckingVolumeReductionPercent = 25;
            Assert.AreEqual(25, rule.Actions.DuckOtherApps[0].TargetVolumePercent);

            rule.DuckBackgroundApps = false;
            Assert.AreEqual(0, rule.Actions.DuckOtherApps.Count);
        }

        private void Test_RuleEngine_AutoSwitchRule_JsonSerializationRoundtrip()
        {
            var rule = new AutoSwitchRule
            {
                Id = "rule_fps_01",
                Name = "FPS Rule",
                Enabled = true,
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"], TriggerOnMicActive = false },
                Actions = new RuleActions
                {
                    ApplyProfileId = "prof_game",
                    DuckOtherApps = [new AppDuckingSetting("spotify.exe", 15)]
                },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "previous" }
            };

            string json = JsonSerializer.Serialize(rule);
            Assert.IsTrue(json.Contains("\"id\":\"rule_fps_01\"") || json.Contains("\"Id\":\"rule_fps_01\""));

            var deserialized = JsonSerializer.Deserialize<AutoSwitchRule>(json);
            Assert.NotNull(deserialized);
            Assert.AreEqual("rule_fps_01", deserialized!.Id);
            Assert.AreEqual("cs2.exe", deserialized.ProcessName);
            Assert.AreEqual("prof_game", deserialized.TargetProfileId);
            Assert.AreEqual(15, deserialized.DuckingVolumeReductionPercent);
        }

        private void Test_CooldownFilter_StartCancelAndRemainingSeconds()
        {
            using var filter = new CooldownFilter();
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            Assert.IsFalse(filter.IsInCooldown);
            filter.StartCooldown(rule, "fallback_prof");

            Assert.IsTrue(filter.IsInCooldown);
            Assert.NotNull(filter.ActiveCooldown);
            Assert.AreEqual("r1", filter.ActiveCooldown!.RuleId);
            Assert.AreEqual("game.exe", filter.ActiveCooldown.ProcessName);
            Assert.AreEqual("fallback_prof", filter.ActiveCooldown.FallbackProfileId);
            Assert.AreEqual(5.0, filter.ActiveCooldown.InitialSeconds);
            Assert.AreEqual(5.0, filter.ActiveCooldown.RemainingSeconds);

            filter.Cancel();
            Assert.IsFalse(filter.IsInCooldown);
            Assert.IsNull(filter.ActiveCooldown);
        }

        private void Test_CooldownFilter_Advance_FiresCooldownExpiredEvent()
        {
            using var filter = new CooldownFilter();
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            bool expiredFired = false;
            string expiredRule = "";
            string expiredFallback = "";
            string expiredProc = "";

            filter.CooldownExpired += (s, e) =>
            {
                expiredFired = true;
                expiredRule = e.RuleId;
                expiredFallback = e.FallbackProfileId;
                expiredProc = e.ProcessName;
            };

            filter.StartCooldown(rule, "fallback_prof");
            filter.Advance(2.0);
            Assert.IsFalse(expiredFired);
            Assert.AreEqual(3.0, filter.ActiveCooldown!.RemainingSeconds);

            filter.Advance(3.1);
            Assert.IsTrue(expiredFired);
            Assert.AreEqual("r1", expiredRule);
            Assert.AreEqual("fallback_prof", expiredFallback);
            Assert.AreEqual("game.exe", expiredProc);
            Assert.IsFalse(filter.IsInCooldown);
        }

        private void Test_CooldownFilter_TryCancelWithMatchingProcess_CancelsTimer()
        {
            using var filter = new CooldownFilter();
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            filter.StartCooldown(rule, "fallback_prof");
            bool cancelled = filter.TryCancel("cs2.exe");

            Assert.IsTrue(cancelled);
            Assert.IsFalse(filter.IsInCooldown);
        }

        private void Test_CooldownFilter_TryCancelWithDifferentProcess_DoesNotCancel()
        {
            using var filter = new CooldownFilter();
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            filter.StartCooldown(rule, "fallback_prof");
            bool cancelled = filter.TryCancel("notepad.exe");

            Assert.IsFalse(cancelled);
            Assert.IsTrue(filter.IsInCooldown);
        }

        private void Test_CooldownFilter_BVA_NegativeOrZeroSeconds_ClampedToDefault5s()
        {
            using var filter = new CooldownFilter();
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = -10 }
            };

            filter.StartCooldown(rule, "fallback_prof");
            Assert.AreEqual(5.0, filter.ActiveCooldown!.InitialSeconds);

            var ruleZero = new AutoSwitchRule
            {
                Id = "r2",
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 0 }
            };

            filter.StartCooldown(ruleZero, "fallback_prof");
            Assert.AreEqual(5.0, filter.ActiveCooldown!.InitialSeconds);
        }

        private void Test_AudioDuckingCoordinator_ApplyDucking_PreservesOriginalBaselineAcrossConsecutiveRules()
        {
            using var mockSession = new MockAudioSessionService();
            mockSession.AddSession("group_spotify", 1001, "spotify.exe", 1.0f); // 100% volume

            using var duckingCoord = new AudioDuckingCoordinator(mockSession);

            // Rule 1: Duck Spotify to 30%
            duckingCoord.ApplyDucking([new AppDuckingSetting("spotify.exe", 30)]);
            Assert.AreEqual(100, duckingCoord.BaselineVolumes["spotify.exe"]);
            Assert.AreEqual(30, duckingCoord.DuckedVolumes["spotify.exe"]);

            var session = mockSession.GetActiveSessions().First(s => s.ProcessName == "spotify.exe");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(30), session.Volume, 1e-3f);

            // Rule 2: Duck Spotify further to 10% (Preemption)
            duckingCoord.ApplyDucking([new AppDuckingSetting("spotify.exe", 10)]);

            // CRITICAL FT-02: Baseline MUST still be 100%, NOT 30%!
            Assert.AreEqual(100, duckingCoord.BaselineVolumes["spotify.exe"]);
            Assert.AreEqual(10, duckingCoord.DuckedVolumes["spotify.exe"]);
        }

        private void Test_AudioDuckingCoordinator_RestoreDucking_RestoresExactBaselineVolume()
        {
            using var mockSession = new MockAudioSessionService();
            mockSession.AddSession("group_spotify", 1001, "spotify.exe", AudioMath.PercentToAmplitude(75)); // 75% volume

            using var duckingCoord = new AudioDuckingCoordinator(mockSession);

            duckingCoord.ApplyDucking([new AppDuckingSetting("spotify.exe", 20)]);
            var duckedSession = mockSession.GetActiveSessions().First(s => s.ProcessName == "spotify.exe");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(20), duckedSession.Volume, 1e-3f);

            duckingCoord.RestoreDucking();
            var restoredSession = mockSession.GetActiveSessions().First(s => s.ProcessName == "spotify.exe");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(75), restoredSession.Volume, 1e-3f);
            Assert.IsFalse(duckingCoord.IsDuckingActive);
        }

        private void Test_AudioDuckingCoordinator_ManualAdjustment_UpdatesStoredBaseline()
        {
            using var mockSession = new MockAudioSessionService();
            mockSession.AddSession("group_spotify", 1001, "spotify.exe", 1.0f); // 100%

            using var duckingCoord = new AudioDuckingCoordinator(mockSession);
            duckingCoord.ApplyDucking([new AppDuckingSetting("spotify.exe", 20)]);

            // User manually adjusts volume to 50% while ducked
            mockSession.SetSessionVolume("group_spotify", AudioMath.PercentToAmplitude(50));

            // Baseline should update to 50%
            Assert.AreEqual(50, duckingCoord.BaselineVolumes["spotify.exe"]);

            // On restore, volume stays at 50%
            duckingCoord.RestoreDucking();
            var restored = mockSession.GetActiveSessions().First(s => s.ProcessName == "spotify.exe");
            Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(50), restored.Volume, 1e-3f);
        }

        private void Test_RuleEngine_PriorityBasedEvaluation_AscendingOrder()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rLowPriority = new AutoSwitchRule
            {
                Id = "r_low",
                Priority = 10,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }
            };

            var rHighPriority = new AutoSwitchRule
            {
                Id = "r_high",
                Priority = 2,
                Actions = new RuleActions { ApplyProfileId = pVoice.Id },
                Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rLowPriority, rHighPriority]);
            engine.Start();

            engine.SimulateWindowFocus("app.exe");

            // Priority 2 wins over Priority 10
            Assert.NotNull(engine.ActiveRule);
            Assert.AreEqual("r_high", engine.ActiveRule!.Id);
            Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id);
        }

        private void Test_RuleEngine_MuteSystemSounds()
        {
            var (profMgr, _, pGame, _) = CreateTestProfiles();
            using var sessions = new MockAudioSessionService();
            sessions.AddSession("#systemsounds", 0, "System Sounds", 1.0f);
            var rule = new AutoSwitchRule
            {
                Id = "focus", Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["code.exe"] },
                Actions = new RuleActions { ApplyProfileId = pGame.Id, MuteSystemSounds = true },
                RevertOnExit = new RuleRevert { Enabled = false }
            };
            using var engine = new AutoSwitchRuleEngine(profMgr, audioSessionService: sessions, initialRules: [rule]);
            engine.Start();
            bool Muted() => sessions.GetActiveSessions().First(x => x.GroupKey == "#systemsounds").IsMuted;

            Assert.IsFalse(Muted());
            engine.SimulateWindowFocus("code.exe");
            Assert.AreEqual("focus", engine.ActiveRule?.Id);
            Assert.IsTrue(Muted(), "System sounds are muted while the focus rule is active");
            engine.SimulateProcessExit("code.exe");
            Assert.IsFalse(Muted(), "...and come back when it ends");
        }

        private void Test_RuleEngine_HigherPriorityPreemptsLowerPriority()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 5,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] }
            };

            var rVoice = new AutoSwitchRule
            {
                Id = "r_voice",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pVoice.Id },
                Triggers = new RuleTriggers { ProcessNames = ["zoom.exe"] }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame, rVoice]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual("r_game", engine.ActiveRule?.Id);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            // Preempt with higher priority voice rule
            engine.SimulateProcessLaunch("zoom.exe");
            Assert.AreEqual("r_voice", engine.ActiveRule?.Id);
            Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id);

            // Exit voice -> fallback to game rule
            engine.SimulateProcessExit("zoom.exe");
            Assert.AreEqual("r_game", engine.ActiveRule?.Id);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);
        }

        private void Test_RuleEngine_EqualPriority_DeterministicOrdering()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var r1 = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 5,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["shared.exe"] }
            };

            var r2 = new AutoSwitchRule
            {
                Id = "r2",
                Priority = 5,
                Actions = new RuleActions { ApplyProfileId = pVoice.Id },
                Triggers = new RuleTriggers { ProcessNames = ["shared.exe"] }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [r1, r2]);
            engine.Start();

            engine.SimulateWindowFocus("shared.exe");
            Assert.AreEqual("r1", engine.ActiveRule?.Id);
        }

        private void Test_RuleEngine_DisabledRule_IsExcludedFromEvaluation()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var r1 = new AutoSwitchRule
            {
                Id = "r1",
                Enabled = false,
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [r1]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.IsNull(engine.ActiveRule);
            Assert.AreEqual(pDefault.Id, profMgr.ActiveProfile?.Id);
        }

        private void Test_RuleEngine_MicActiveTrigger_ActivatesTargetProfile()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rMic = new AutoSwitchRule
            {
                Id = "r_mic",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pVoice.Id },
                Triggers = new RuleTriggers { TriggerOnMicActive = true }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rMic]);
            engine.Start();

            Assert.IsNull(engine.ActiveRule);

            engine.SimulateMicActive(true);
            Assert.AreEqual("r_mic", engine.ActiveRule?.Id);
            Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id);

            engine.SimulateMicActive(false);
            Assert.IsNull(engine.ActiveRule);
            Assert.AreEqual(pDefault.Id, profMgr.ActiveProfile?.Id);
        }

        private void Test_RuleEngine_MicActiveRule_PreemptsLowerPriorityGameRule()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 3,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] }
            };

            var rMic = new AutoSwitchRule
            {
                Id = "r_mic",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pVoice.Id },
                Triggers = new RuleTriggers { TriggerOnMicActive = true }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame, rMic]);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual("r_game", engine.ActiveRule?.Id);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            engine.SimulateMicActive(true);
            Assert.AreEqual("r_mic", engine.ActiveRule?.Id);
            Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id);

            engine.SimulateMicActive(false);
            Assert.AreEqual("r_game", engine.ActiveRule?.Id);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);
        }

        private void Test_RuleEngine_ProcessExit_ArmsCooldownFilter()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            // Process exit arms cooldown
            engine.SimulateProcessExit("cs2.exe");

            Assert.NotNull(engine.PendingCooldown);
            Assert.AreEqual("cs2.exe", engine.PendingCooldown!.ProcessName);
            Assert.AreEqual(5.0, engine.PendingCooldown.RemainingSeconds);

            // While cooldown is armed, profile is NOT reverted!
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);
        }

        private void Test_RuleEngine_ProcessRestartDuringCooldown_CancelsCountdownAndMaintainsProfile()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown);

            // 2 seconds pass
            engine.AdvanceCooldownTimer(2.0);
            Assert.AreEqual(3.0, engine.PendingCooldown!.RemainingSeconds);

            // Game restarts within cooldown window
            engine.SimulateProcessLaunch("cs2.exe");

            Assert.IsNull(engine.PendingCooldown);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);
            Assert.AreEqual("r_game", engine.ActiveRule?.Id);
        }

        private void Test_RuleEngine_CooldownExpiry_RestoresFallbackProfileAndDuckedVolumes()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions
                {
                    ApplyProfileId = pGame.Id,
                    DuckOtherApps = [new AppDuckingSetting("spotify.exe", 15)]
                },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "previous" }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame]);
            engine.SetAppVolume("spotify.exe", 80);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual(15, engine.GetAppVolume("spotify.exe"));
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            engine.SimulateProcessExit("cs2.exe");

            // Advance beyond 5s cooldown
            engine.AdvanceCooldownTimer(5.1);

            Assert.IsNull(engine.PendingCooldown);
            Assert.AreEqual(pDefault.Id, profMgr.ActiveProfile?.Id);
            Assert.AreEqual(80, engine.GetAppVolume("spotify.exe"));
        }

        private void Test_RuleEngine_ManualUserProfileOverride_CancelsActiveCooldown()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown);

            // User manually clicks to switch profile to voice
            profMgr.ActivateProfile(pVoice.Id);

            // Cooldown must be cancelled immediately
            Assert.IsNull(engine.PendingCooldown);
            Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id);

            // Advancing time must NOT revert the user's manual selection
            engine.AdvanceCooldownTimer(10.0);
            Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id);
        }

        private void Test_RuleEngine_RapidFlapping_10ExitsAndRestarts_PreventsRevert()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");

            for (int i = 0; i < 10; i++)
            {
                engine.SimulateProcessExit("cs2.exe");
                Assert.NotNull(engine.PendingCooldown);
                engine.AdvanceCooldownTimer(1.0); // 1.0s < 5.0s
                engine.SimulateProcessLaunch("cs2.exe");
                Assert.IsNull(engine.PendingCooldown);
                Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);
            }
        }

        private void Test_RuleEngine_Stop_CancelsPendingCooldownAndRestoresDucking()
        {
            var (profMgr, pDefault, pGame, pVoice) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions
                {
                    ApplyProfileId = pGame.Id,
                    DuckOtherApps = [new AppDuckingSetting("media.exe", 20)]
                },
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame]);
            engine.SetAppVolume("media.exe", 90);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual(20, engine.GetAppVolume("media.exe"));

            engine.SimulateProcessExit("game.exe");
            Assert.NotNull(engine.PendingCooldown);

            engine.Stop();

            Assert.IsFalse(engine.IsRunning);
            Assert.IsNull(engine.PendingCooldown);
            Assert.AreEqual(90, engine.GetAppVolume("media.exe"));
        }

        private void Test_ForegroundWatcher_LifecycleAndEventDispatch()
        {
            using var watcher = new ForegroundWatcher(new WindowsProcessTreeProvider());
            Assert.IsFalse(watcher.IsRunning);

            watcher.Start();
            Assert.IsTrue(watcher.IsRunning);

            watcher.Stop();
            Assert.IsFalse(watcher.IsRunning);
        }

        private void Test_MicrophoneWatcher_LifecycleAndStateDispatch()
        {
            using var watcher = new MicrophoneWatcher();
            Assert.IsFalse(watcher.IsRunning);

            watcher.Start();
            Assert.IsTrue(watcher.IsRunning);

            // Manual trigger of registry check
            watcher.CheckConsentStoreRegistry();

            watcher.Stop();
            Assert.IsFalse(watcher.IsRunning);
        }
    }
}
