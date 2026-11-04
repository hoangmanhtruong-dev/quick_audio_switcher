using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class ChallengerMilestone3StressTests : ITestSuite
    {
        public string Name => "ChallengerMilestone3Stress";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            // Group 1: Priority Resolution & Preemption
            registry.Add("CHAL_M3_01_Priority_AscendingPreemption_UnderRapidAlternatingLoad", Test_Priority_AscendingPreemption_UnderRapidAlternatingLoad);
            registry.Add("CHAL_M3_02_Priority_ExtremeBoundaries_IntMinIntMaxZeroNegative", Test_Priority_ExtremeBoundaries_IntMinIntMaxZeroNegative);
            registry.Add("CHAL_M3_03_Priority_EqualPriorityTieBreaking_DeterministicOrderPreserved", Test_Priority_EqualPriorityTieBreaking_DeterministicOrderPreserved);
            registry.Add("CHAL_M3_04_DynamicEnableDisable_UnderActiveLoad_FallsBackAndRestores", Test_DynamicEnableDisable_UnderActiveLoad_FallsBackAndRestores);
            registry.Add("CHAL_M3_05_DynamicRuleMutation_AddAndRemoveRules_WhileEngineRunning", Test_DynamicRuleMutation_AddAndRemoveRules_WhileEngineRunning);

            // Group 2: Cooldown Filter (Fix F-09) Anti-Flapping
            registry.Add("CHAL_M3_06_Cooldown_RapidProcessFlapping_50CyclesHighFrequency", Test_Cooldown_RapidProcessFlapping_50CyclesHighFrequency);
            registry.Add("CHAL_M3_07_Cooldown_5SecondExpiration_StateRestorationToFallback", Test_Cooldown_5SecondExpiration_StateRestorationToFallback);
            registry.Add("CHAL_M3_07B_Cooldown_RealTimerTick_RestoresFallbackProfile", Test_Cooldown_RealTimerTick_RestoresFallbackProfile);
            registry.Add("CHAL_M3_08_Cooldown_ManualProfileSwitch_CancelsTimer_PreventsRevert", Test_Cooldown_ManualProfileSwitch_CancelsTimer_PreventsRevert);
            registry.Add("CHAL_M3_09_Cooldown_ManualProfileSwitch_ClearsActiveRuleAndRestoresDucking", Test_Cooldown_ManualProfileSwitch_ClearsActiveRuleAndRestoresDucking);
            registry.Add("CHAL_M3_10_Cooldown_MultiProcessRule_SecondaryProcessExitAndRelaunch", Test_Cooldown_MultiProcessRule_SecondaryProcessExitAndRelaunch);

            // Group 3: FT-02 Ducking Cascades
            registry.Add("CHAL_M3_11_FT02_Ducking_MultiLevelPreemption_ThreeRulesCascading", Test_FT02_Ducking_MultiLevelPreemption_ThreeRulesCascading);
            registry.Add("CHAL_M3_12_FT02_Ducking_ManualUserAdjustment_UpdatesBaseline", Test_FT02_Ducking_ManualUserAdjustment_UpdatesBaseline);

            // Group 4: Concurrency & Stress
            registry.Add("CHAL_M3_13_Concurrency_RapidConcurrentLaunchesAndExits_ThreadSafe", Test_Concurrency_RapidConcurrentLaunchesAndExits_ThreadSafe);
            registry.Add("CHAL_M3_14_Lifecycle_StopAndDispose_DuringActiveCooldown", Test_Lifecycle_StopAndDispose_DuringActiveCooldown);
        }

        private static (ProfileManager profMgr, AudioProfile pDefault, AudioProfile pGame, AudioProfile pVoice, AudioProfile pMedia) CreateTestProfiles()
        {
            var pDefault = new AudioProfile { Id = "prof_default", Name = "Default Speakers", DefaultOutputVolume = 50 };
            var pGame = new AudioProfile { Id = "prof_game", Name = "Gaming Headset", DefaultOutputVolume = 80 };
            var pVoice = new AudioProfile { Id = "prof_voice", Name = "Voice Meeting", DefaultOutputVolume = 60 };
            var pMedia = new AudioProfile { Id = "prof_media", Name = "Media System", DefaultOutputVolume = 70 };

            var mgr = new ProfileManager(initialProfiles: [pDefault, pGame, pVoice, pMedia]);
            return (mgr, pDefault, pGame, pVoice, pMedia);
        }

        #region Group 1: Priority Resolution & Preemption

        private void Test_Priority_AscendingPreemption_UnderRapidAlternatingLoad()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var rP1 = new AutoSwitchRule
            {
                Id = "r_p1",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pVoice.Id },
                Triggers = new RuleTriggers { ProcessNames = ["zoom.exe"] },
                RevertOnExit = new RuleRevert { Enabled = false }
            };

            var rP2 = new AutoSwitchRule
            {
                Id = "r_p2",
                Priority = 2,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = false }
            };

            var rP5 = new AutoSwitchRule
            {
                Id = "r_p5",
                Priority = 5,
                Actions = new RuleActions { ApplyProfileId = pMedia.Id },
                Triggers = new RuleTriggers { ProcessNames = ["spotify.exe"] },
                RevertOnExit = new RuleRevert { Enabled = false }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rP5, rP2, rP1]);
            engine.Start();

            // Rapid 100 alternating switches
            for (int i = 0; i < 100; i++)
            {
                engine.SimulateProcessLaunch("spotify.exe");
                Assert.AreEqual("r_p5", engine.ActiveRule?.Id);
                Assert.AreEqual(pMedia.Id, profMgr.ActiveProfile?.Id);

                // P2 preempts P5
                engine.SimulateProcessLaunch("cs2.exe");
                Assert.AreEqual("r_p2", engine.ActiveRule?.Id);
                Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

                // P1 preempts P2
                engine.SimulateProcessLaunch("zoom.exe");
                Assert.AreEqual("r_p1", engine.ActiveRule?.Id);
                Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id);

                // P1 exits -> falls back to P2
                engine.SimulateProcessExit("zoom.exe");
                Assert.AreEqual("r_p2", engine.ActiveRule?.Id);
                Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

                // P2 exits -> falls back to P5
                engine.SimulateProcessExit("cs2.exe");
                Assert.AreEqual("r_p5", engine.ActiveRule?.Id);
                Assert.AreEqual(pMedia.Id, profMgr.ActiveProfile?.Id);

                // P5 exits -> falls back to default
                engine.SimulateProcessExit("spotify.exe");
                Assert.IsNull(engine.ActiveRule);
                Assert.AreEqual(pDefault.Id, profMgr.ActiveProfile?.Id);
            }
        }

        private void Test_Priority_ExtremeBoundaries_IntMinIntMaxZeroNegative()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var rMin = new AutoSwitchRule
            {
                Id = "r_min",
                Priority = int.MinValue,
                Actions = new RuleActions { ApplyProfileId = pVoice.Id },
                Triggers = new RuleTriggers { ProcessNames = ["critical.exe"] }
            };

            var rNeg = new AutoSwitchRule
            {
                Id = "r_neg",
                Priority = -100,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["urgent.exe"] }
            };

            var rZero = new AutoSwitchRule
            {
                Id = "r_zero",
                Priority = 0,
                Actions = new RuleActions { ApplyProfileId = pMedia.Id },
                Triggers = new RuleTriggers { ProcessNames = ["zero.exe"] }
            };

            var rMax = new AutoSwitchRule
            {
                Id = "r_max",
                Priority = int.MaxValue,
                Actions = new RuleActions { ApplyProfileId = pDefault.Id },
                Triggers = new RuleTriggers { ProcessNames = ["idle.exe"] }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rMax, rZero, rMin, rNeg]);
            engine.Start();

            // All running simultaneously
            engine.SimulateProcessLaunch("idle.exe");
            Assert.AreEqual("r_max", engine.ActiveRule?.Id);

            engine.SimulateProcessLaunch("zero.exe");
            Assert.AreEqual("r_zero", engine.ActiveRule?.Id);

            engine.SimulateProcessLaunch("urgent.exe");
            Assert.AreEqual("r_neg", engine.ActiveRule?.Id);

            engine.SimulateProcessLaunch("critical.exe");
            Assert.AreEqual("r_min", engine.ActiveRule?.Id);
            Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id);
        }

        private void Test_Priority_EqualPriorityTieBreaking_DeterministicOrderPreserved()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var r1 = new AutoSwitchRule
            {
                Id = "rule_first",
                Priority = 10,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["tie.exe"] }
            };

            var r2 = new AutoSwitchRule
            {
                Id = "rule_second",
                Priority = 10,
                Actions = new RuleActions { ApplyProfileId = pVoice.Id },
                Triggers = new RuleTriggers { ProcessNames = ["tie.exe"] }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [r1, r2]);
            engine.Start();

            for (int i = 0; i < 20; i++)
            {
                engine.SimulateProcessLaunch("tie.exe");
                Assert.AreEqual("rule_first", engine.ActiveRule?.Id, "Stable sort must always select first-registered rule on equal priority");
                engine.SimulateProcessExit("tie.exe");
            }
        }

        private void Test_DynamicEnableDisable_UnderActiveLoad_FallsBackAndRestores()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] }
            };

            var rFallback = new AutoSwitchRule
            {
                Id = "r_media",
                Priority = 5,
                Actions = new RuleActions { ApplyProfileId = pMedia.Id },
                Triggers = new RuleTriggers { ProcessNames = ["spotify.exe"] }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame, rFallback]);
            engine.Start();

            engine.SimulateProcessLaunch("spotify.exe");
            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual("r_game", engine.ActiveRule?.Id);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            // Dynamically disable active rule
            rGame.Enabled = false;
            engine.EvaluateRules();

            // Must fall back to r_media
            Assert.AreEqual("r_media", engine.ActiveRule?.Id);
            Assert.AreEqual(pMedia.Id, profMgr.ActiveProfile?.Id);

            // Re-enable
            rGame.Enabled = true;
            engine.EvaluateRules();

            // Re-claims priority
            Assert.AreEqual("r_game", engine.ActiveRule?.Id);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);
        }

        private void Test_DynamicRuleMutation_AddAndRemoveRules_WhileEngineRunning()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            using var engine = new AutoSwitchRuleEngine(profMgr);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.IsNull(engine.ActiveRule);

            // Add rule dynamically
            var rGame = new AutoSwitchRule
            {
                Id = "r_dyn_game",
                Priority = 5,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] }
            };
            engine.AddRule(rGame);

            // Rule must be evaluated and applied
            Assert.AreEqual("r_dyn_game", engine.ActiveRule?.Id);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            // Remove rule dynamically
            engine.RemoveRule("r_dyn_game");

            // Must revert to default profile
            Assert.IsNull(engine.ActiveRule);
            Assert.AreEqual(pDefault.Id, profMgr.ActiveProfile?.Id);
        }

        #endregion

        #region Group 2: Cooldown Filter (Fix F-09) Anti-Flapping

        private void Test_Cooldown_RapidProcessFlapping_50CyclesHighFrequency()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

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

            // 50 rapid exit and restart cycles (0.1s apart, well below 5.0s cooldown)
            for (int i = 0; i < 50; i++)
            {
                engine.SimulateProcessExit("cs2.exe");
                Assert.NotNull(engine.PendingCooldown, $"Pending cooldown should be armed on cycle {i}");
                Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id, "Profile must not revert during active cooldown");

                engine.AdvanceCooldownTimer(0.1);
                engine.SimulateProcessLaunch("cs2.exe");

                Assert.IsNull(engine.PendingCooldown, $"Cooldown should be disarmed on restart cycle {i}");
                Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id, "Profile must remain uninterrupted");
            }
        }

        private void Test_Cooldown_5SecondExpiration_StateRestorationToFallback()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "previous" }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown);

            // 4.9 seconds advance: Cooldown still active
            engine.AdvanceCooldownTimer(4.9);
            Assert.NotNull(engine.PendingCooldown);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            // 0.2 seconds advance (total 5.1s >= 5.0s): Cooldown expires
            engine.AdvanceCooldownTimer(0.2);
            Assert.IsNull(engine.PendingCooldown);
            Assert.IsNull(engine.ActiveRule);
            Assert.AreEqual(pDefault.Id, profMgr.ActiveProfile?.Id, "Fallback profile must be restored when cooldown elapses");
        }

        private void Test_Cooldown_RealTimerTick_RestoresFallbackProfile()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            // Real timer with 0.15s duration
            var rQuick = new AutoSwitchRule
            {
                Id = "r_quick",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["app.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 1, FallbackProfileId = "previous" }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rQuick]);
            engine.Start();

            engine.SimulateProcessLaunch("app.exe");
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            engine.SimulateProcessExit("app.exe");
            Assert.NotNull(engine.PendingCooldown);

            // Wait 200ms: still in cooldown
            Thread.Sleep(200);
            Assert.NotNull(engine.PendingCooldown);

            // Wait another 950ms (total ~1150ms > 1000ms): Real Timer tick must have executed
            Thread.Sleep(950);
            Assert.IsNull(engine.PendingCooldown, "Real timer tick must disarm active cooldown upon expiration");
            Assert.AreEqual(pDefault.Id, profMgr.ActiveProfile?.Id, "Real timer tick must restore profile");
        }

        private void Test_Cooldown_ManualProfileSwitch_CancelsTimer_PreventsRevert()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "prof_default" }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown);

            // User manually clicks to switch profile to Voice
            profMgr.ActivateProfile(pVoice.Id);

            // Cooldown must be cancelled immediately
            Assert.IsNull(engine.PendingCooldown);
            Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id);

            // Advance timer past 5.0s: user's manual selection MUST NOT be overwritten!
            engine.AdvanceCooldownTimer(10.0);
            Assert.AreEqual(pVoice.Id, profMgr.ActiveProfile?.Id, "Expired cooldown timer must never overwrite user choice");
        }

        private void Test_Cooldown_ManualProfileSwitch_ClearsActiveRuleAndRestoresDucking()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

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
            engine.SetAppVolume("spotify.exe", 90);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual(15, engine.GetAppVolume("spotify.exe"));
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown);

            // User manually overrides profile during cooldown
            profMgr.ActivateProfile(pVoice.Id);

            // Adversarial check: Is ActiveRule cleared?
            Assert.IsNull(engine.ActiveRule, "ActiveRule must be set to null when user manually overrides profile during cooldown");

            // Adversarial check: Is ducking restored?
            Assert.AreEqual(90, engine.GetAppVolume("spotify.exe"), "Ducked app volume must be restored to baseline when user manually overrides profile");

            // Adversarial check: If game is re-launched later, does the rule apply cleanly?
            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual("r_game", engine.ActiveRule?.Id, "Relaunching game must re-activate game rule");
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id, "Relaunching game must switch profile back to game");
            Assert.AreEqual(15, engine.GetAppVolume("spotify.exe"), "Relaunching game must re-apply ducking");
        }

        private void Test_Cooldown_MultiProcessRule_SecondaryProcessExitAndRelaunch()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var rMulti = new AutoSwitchRule
            {
                Id = "r_multi",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id },
                Triggers = new RuleTriggers { ProcessNames = ["launcher.exe", "game.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rMulti]);
            engine.Start();

            // game.exe launches (index 1 in ProcessNames)
            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual("r_multi", engine.ActiveRule?.Id);
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);

            // game.exe exits
            engine.SimulateProcessExit("game.exe");
            Assert.NotNull(engine.PendingCooldown);

            // game.exe relaunches within cooldown
            engine.SimulateProcessLaunch("game.exe");

            // Cooldown MUST be cancelled and profile preserved
            Assert.IsNull(engine.PendingCooldown, "Cooldown must be cancelled when the secondary process in ProcessNames relaunches");
            Assert.AreEqual(pGame.Id, profMgr.ActiveProfile?.Id);
        }

        #endregion

        #region Group 3: FT-02 Ducking Cascades

        private void Test_FT02_Ducking_MultiLevelPreemption_ThreeRulesCascading()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var r1 = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 10,
                Actions = new RuleActions { ApplyProfileId = pGame.Id, DuckOtherApps = [new AppDuckingSetting("media.exe", 60)] },
                Triggers = new RuleTriggers { ProcessNames = ["app1.exe"] },
                RevertOnExit = new RuleRevert { Enabled = false }
            };

            var r2 = new AutoSwitchRule
            {
                Id = "r2",
                Priority = 5,
                Actions = new RuleActions { ApplyProfileId = pVoice.Id, DuckOtherApps = [new AppDuckingSetting("media.exe", 30)] },
                Triggers = new RuleTriggers { ProcessNames = ["app2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = false }
            };

            var r3 = new AutoSwitchRule
            {
                Id = "r3",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pMedia.Id, DuckOtherApps = [new AppDuckingSetting("media.exe", 10)] },
                Triggers = new RuleTriggers { ProcessNames = ["app3.exe"] },
                RevertOnExit = new RuleRevert { Enabled = false }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [r1, r2, r3]);
            engine.SetAppVolume("media.exe", 100);
            engine.Start();

            // R1 active -> 60%
            engine.SimulateProcessLaunch("app1.exe");
            Assert.AreEqual(60, engine.GetAppVolume("media.exe"));

            // R2 preempts R1 -> 30%
            engine.SimulateProcessLaunch("app2.exe");
            Assert.AreEqual(30, engine.GetAppVolume("media.exe"));

            // R3 preempts R2 -> 10%
            engine.SimulateProcessLaunch("app3.exe");
            Assert.AreEqual(10, engine.GetAppVolume("media.exe"));

            // R3 exits -> falls back to R2 (30%)
            engine.SimulateProcessExit("app3.exe");
            Assert.AreEqual(30, engine.GetAppVolume("media.exe"));

            // R2 exits -> falls back to R1 (60%)
            engine.SimulateProcessExit("app2.exe");
            Assert.AreEqual(60, engine.GetAppVolume("media.exe"));

            // R1 exits -> restores true 100% baseline!
            engine.SimulateProcessExit("app1.exe");
            Assert.AreEqual(100, engine.GetAppVolume("media.exe"), "Original baseline must be restored after cascading preemption releases");
        }

        private void Test_FT02_Ducking_ManualUserAdjustment_UpdatesBaseline()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var r1 = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Actions = new RuleActions { ApplyProfileId = pGame.Id, DuckOtherApps = [new AppDuckingSetting("media.exe", 20)] },
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] }
            };

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [r1]);
            engine.SetAppVolume("media.exe", 80);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual(20, engine.GetAppVolume("media.exe"));

            // User adjusts volume slider to 50% while ducked
            engine.SetAppVolume("media.exe", 50);

            // Exit game -> volume stays at 50% (not 80%)
            engine.SimulateProcessExit("game.exe");
            Assert.AreEqual(50, engine.GetAppVolume("media.exe"), "Manual volume adjustment during ducking must become the new baseline");
        }

        #endregion

        #region Group 4: Concurrency & Stress

        private void Test_Concurrency_RapidConcurrentLaunchesAndExits_ThreadSafe()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var rules = new List<AutoSwitchRule>();
            for (int i = 0; i < 20; i++)
            {
                rules.Add(new AutoSwitchRule
                {
                    Id = $"rule_{i}",
                    Priority = i + 1,
                    Actions = new RuleActions { ApplyProfileId = (i % 2 == 0) ? pGame.Id : pVoice.Id },
                    Triggers = new RuleTriggers { ProcessNames = [$"proc_{i}.exe"] },
                    RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
                });
            }

            using var engine = new AutoSwitchRuleEngine(profMgr, initialRules: rules);
            engine.Start();

            var exceptions = new ConcurrentBag<Exception>();
            var tasks = new Task[10];

            for (int t = 0; t < 10; t++)
            {
                int threadId = t;
                tasks[t] = Task.Run(() =>
                {
                    try
                    {
                        var rand = new Random(threadId * 100);
                        for (int k = 0; k < 50; k++)
                        {
                            int p = rand.Next(0, 20);
                            engine.SimulateProcessLaunch($"proc_{p}.exe");
                            Thread.Sleep(rand.Next(1, 3));
                            engine.SimulateProcessExit($"proc_{p}.exe");
                            engine.AdvanceCooldownTimer(0.5);
                        }
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                });
            }

            Task.WaitAll(tasks);
            Assert.IsTrue(exceptions.IsEmpty, $"Concurrent operations threw exceptions: {exceptions.FirstOrDefault()?.Message}");
        }

        private void Test_Lifecycle_StopAndDispose_DuringActiveCooldown()
        {
            var (profMgr, pDefault, pGame, pVoice, pMedia) = CreateTestProfiles();

            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Actions = new RuleActions
                {
                    ApplyProfileId = pGame.Id,
                    DuckOtherApps = [new AppDuckingSetting("spotify.exe", 10)]
                },
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            var engine = new AutoSwitchRuleEngine(profMgr, initialRules: [rGame]);
            engine.SetAppVolume("spotify.exe", 100);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown);

            // Stop during active cooldown
            engine.Stop();
            Assert.IsNull(engine.PendingCooldown);
            Assert.AreEqual(100, engine.GetAppVolume("spotify.exe"), "Stopping engine must restore ducked volumes");

            // Dispose must be clean and idempotent
            engine.Dispose();
            engine.Dispose();
        }

        #endregion
    }
}
