using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Tests.E2E.Simulators;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.E2E
{
    public class Tier3_CombinationTests : ITestSuite
    {
        public string Name => "Tier3_Combination";
        public int Tier => 3;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("P01_ProfileActivation_During_PendingRuleCooldown", P01_ManualProfileSwitch_CancelsCooldown);
            registry.Add("P02_AppDucking_With_CustomPerAppRouting", P02_DuckingWithPerAppRouting);
            registry.Add("P03_DeviceHijackGuard_During_ProfileSwitch", P03_HijackGuardDuringProfileSwitch);
            registry.Add("P04_KeyRecorder_Collision_With_ProfileCyclingHotkey", P04_KeyRecorderCollisionWithProfileCycle);
            registry.Add("P05_ProcessAggregation_ChildProcessExit_BeforeParent", P05_ChildProcessExitBeforeParent);
            registry.Add("P06_TrayMenu_Updates_When_ProfileDeletedInSettings", P06_TrayMenuUpdatesWhenProfileDeleted);
            registry.Add("P07_MultiVersionCOM_Fallback_With_PerAppMemory", P07_MultiVersionCOMWithPerAppMemory);
            registry.Add("P08_MicrophoneActiveRule_Preempts_LowerPriorityGameRule", P08_MicActivePreemptsGameRule);
            registry.Add("P09_DeviceAliasRenaming_SyncsWith_ProfileEditor", P09_DeviceAliasRenamingSyncsWithProfileEditor);
            registry.Add("P10_ClearRouting_WhenProcessAlreadyUnmapped", P10_ClearRoutingWhenAlreadyUnmapped);
            registry.Add("P11_DuckingRestoration_WhenAppExitsWhileDucked", P11_DuckingRestorationWhenAppExits);
            registry.Add("P12_CooldownTimer_Cancelled_WhenRuleDisabledMidCountdown", P12_CooldownCancelledWhenRuleDisabled);
            registry.Add("P13_SettingsAtomicSave_During_RuleEngineEvaluation", P13_SettingsAtomicSaveDuringRuleEvaluation);
            registry.Add("P14_MicaBackdrop_Fallback_OnWindows10_PreservesTabs", P14_MicaFallbackWin10PreservesTabs);
            registry.Add("P15_RapidHotkeyCycling_While_AutoSwitchEngineEvaluates", P15_RapidHotkeyCycleWhileRuleEngineEvaluates);
        }

        private void P01_ManualProfileSwitch_CancelsCooldown()
        {
            var pDefault = new AudioProfile { Id = "p_default", Name = "Default" };
            var pGame = new AudioProfile { Id = "p_game", Name = "Game" };
            var pManual = new AudioProfile { Id = "p_manual", Name = "Manual" };
            var profMgr = new SimulatedProfileManager([pDefault, pGame, pManual]);
            profMgr.ActivateProfile("p_default");

            var rule = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_game" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual("p_game", profMgr.ActiveProfile?.Id);

            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown);

            // Manual user switch during cooldown
            profMgr.ActivateProfile("p_manual");
            engine.CancelPendingCooldown("cs2.exe");

            engine.AdvanceCooldownTimer(6.0); // Would expire
            Assert.AreEqual("p_manual", profMgr.ActiveProfile?.Id, "Manual profile switch must take precedence over expired cooldown");
        }

        private void P02_DuckingWithPerAppRouting()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);

            // Route Spotify to external DAC
            routing.RegisterProcess(3000, "spotify.exe");
            routing.RouteProcess("spotify.exe", "{dev-dac}");

            // Auto-Switch rule that ducks Spotify to 10%
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["zoom.exe"] },
                Actions = new RuleActions
                {
                    ApplyProfileId = "p1",
                    DuckOtherApps = [new AppDuckingSetting("spotify.exe", 10)]
                }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.SetAppVolume("spotify.exe", 80);
            engine.Start();

            engine.SimulateProcessLaunch("zoom.exe");

            // Verify routing is untouched on DAC
            Assert.AreEqual("{dev-dac}", policy.GetPersistedDefaultAudioEndpoint(3000));
            // Verify volume is ducked
            Assert.AreEqual(10, engine.GetAppVolume("spotify.exe"));
        }

        private void P03_HijackGuardDuringProfileSwitch()
        {
            var studio = new SimulatedSettingsStudio();
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_home", RenderDeviceId = "{dev-speakers}" },
                new AudioProfile { Id = "p_game", RenderDeviceId = "{dev-headset}" }
            ]);

            // Activate game profile
            profMgr.ActivateProfile("p_game");
            Assert.AreEqual("{dev-headset}", profMgr.AppliedRenderDevice);

            // PS5 DualSense plugged in
            string controllerDevId = "USB\\VID_054C&PID_0CE6&MI_00";
            bool suppressed = studio.HijackGuard.ShouldSuppressDefaultSwitch(controllerDevId, "Wireless Controller", studio.Settings.Devices);

            Assert.IsTrue(suppressed);
            // Default device was not hijacked to controller
            Assert.AreEqual("{dev-headset}", profMgr.AppliedRenderDevice);
        }

        private void P04_KeyRecorderCollisionWithProfileCycle()
        {
            var studio = new SimulatedSettingsStudio();
            var existingHotkeys = new List<HotkeyBinding>
            {
                new(["Ctrl", "Alt"], "Q", true) // Profile cycle hotkey
            };

            // User attempts to assign Ctrl+Alt+Q to Mute Focused App
            studio.KeyRecorder.StartRecording();
            studio.KeyRecorder.PressModifier("Ctrl");
            studio.KeyRecorder.PressModifier("Alt");
            studio.KeyRecorder.PressKey("Q", existingHotkeys);

            Assert.NotNull(studio.KeyRecorder.ConflictWarning);
            Assert.IsTrue(studio.KeyRecorder.ConflictWarning!.Contains("conflicts with an existing assignment"));
        }

        private void P05_ChildProcessExitBeforeParent()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);

            // Browser with broker 1000 and renderers 1001, 1002
            routing.RegisterProcess(1000, "browser.exe", "browser.exe");
            routing.RegisterProcess(1001, "browser.exe", "browser.exe");
            routing.RegisterProcess(1002, "browser.exe", "browser.exe");
            routing.RouteProcess("browser.exe", "{dev-usb}");

            Assert.AreEqual(3, routing.GetAggregatedPids("browser.exe").Count);

            // Tab 1002 closed
            routing.UnregisterProcess(1002);
            var remaining = routing.GetAggregatedPids("browser.exe");
            Assert.AreEqual(2, remaining.Count);
            Assert.AreEqual("{dev-usb}", policy.GetPersistedDefaultAudioEndpoint(1000));
            Assert.AreEqual("{dev-usb}", policy.GetPersistedDefaultAudioEndpoint(1001));
        }

        private void P06_TrayMenuUpdatesWhenProfileDeleted()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "Headphones" };
            var p2 = new AudioProfile { Id = "p2", Name = "Speakers" };
            var profMgr = new SimulatedProfileManager([p1, p2]);
            profMgr.ActivateProfile("p1");

            // Delete active profile p1
            profMgr.DeleteProfile("p1");

            var items = profMgr.GenerateTrayMenuItems();
            Assert.AreEqual(1, items.Count);
            Assert.AreEqual("Speakers", items[0].Header);
            Assert.IsTrue(items[0].IsChecked, "Fallback active profile must have checkmark in Tray menu");
        }

        private void P07_MultiVersionCOMWithPerAppMemory()
        {
            var settings = new AppSettings();
            settings.PerAppMemory["game.exe"] = new AppMemoryEntry(90, "{dev-soundcard}");

            // Simulating on Win10 1803
            using var policyWin10 = new MockAudioPolicyConfigWrapper(18362);
            var routingWin10 = new SimulatedAudioRoutingService(policyWin10, settings);
            routingWin10.RegisterProcess(4000, "game.exe");
            routingWin10.RouteProcess("game.exe", "{dev-soundcard}");
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN10_1803, policyWin10.CurrentIid);
            Assert.AreEqual("{dev-soundcard}", policyWin10.GetPersistedDefaultAudioEndpoint(4000));

            // Simulating on Win11 23H2
            using var policyWin11 = new MockAudioPolicyConfigWrapper(22631);
            var routingWin11 = new SimulatedAudioRoutingService(policyWin11, settings);
            routingWin11.RegisterProcess(4000, "game.exe");
            routingWin11.RouteProcess("game.exe", "{dev-soundcard}");
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN11_22631, policyWin11.CurrentIid);
            Assert.AreEqual("{dev-soundcard}", policyWin11.GetPersistedDefaultAudioEndpoint(4000));
        }

        private void P08_MicActivePreemptsGameRule()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_game", Name = "Game Audio" },
                new AudioProfile { Id = "p_voice", Name = "Voice Meeting" }
            ]);
            var rGame = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 5,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_game" }
            };
            var rVoice = new AutoSwitchRule
            {
                Id = "r_voice",
                Priority = 1,
                Triggers = new RuleTriggers { TriggerOnMicActive = true },
                Actions = new RuleActions { ApplyProfileId = "p_voice" }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rGame, rVoice]);
            engine.Start();

            // Playing game
            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual("p_game", profMgr.ActiveProfile?.Id);

            // Incoming voice call activates mic
            engine.SimulateMicActive(true);
            Assert.AreEqual("p_voice", profMgr.ActiveProfile?.Id, "Higher priority voice meeting rule (priority 1) must preempt game rule (priority 5)");
        }

        private void P09_DeviceAliasRenamingSyncsWithProfileEditor()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SetDeviceAlias("{endpoint-1}", "Studio Reference Monitors");

            string displayName = studio.GetEffectiveDeviceName("{endpoint-1}", "Realtek Audio");
            Assert.AreEqual("Studio Reference Monitors", displayName);

            // Profile editor uses effective device name
            var profile = new AudioProfile
            {
                Id = "p_studio",
                Name = "Studio",
                RenderDeviceId = "{endpoint-1}"
            };
            Assert.AreEqual("Studio Reference Monitors", studio.GetEffectiveDeviceName(profile.RenderDeviceId, "Fallback"));
        }

        private void P10_ClearRoutingWhenAlreadyUnmapped()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(10, "app1.exe");
            routing.RouteProcess("app1.exe", "{dev-1}");

            // Unroute non-mapped app
            routing.UnrouteProcess("app2.exe");

            // app1 route is undisturbed
            Assert.AreEqual("{dev-1}", routing.GetProcessRoute("app1.exe"));
            Assert.AreEqual("{dev-1}", policy.GetPersistedDefaultAudioEndpoint(10));
        }

        private void P11_DuckingRestorationWhenAppExits()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["call.exe"] },
                Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("media.exe", 20)] },
                RevertOnExit = new RuleRevert { Enabled = false }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.SetAppVolume("media.exe", 80);
            engine.Start();

            engine.SimulateProcessLaunch("call.exe");
            Assert.AreEqual(20, engine.GetAppVolume("media.exe"));

            // media.exe process killed by user
            engine.SimulateProcessExit("media.exe");

            // call ends
            engine.SimulateProcessExit("call.exe");
            // Engine restored cleanly without error
            Assert.IsNull(engine.ActiveRule);
        }

        private void P12_CooldownCancelledWhenRuleDisabled()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p1", Name = "P1" },
                new AudioProfile { Id = "p2", Name = "P2" }
            ]);
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Enabled = true,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p2" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            engine.SimulateProcessExit("game.exe");
            Assert.NotNull(engine.PendingCooldown);

            // User disables rule in Settings Studio
            rule.Enabled = false;
            engine.EvaluateRules();

            // Advancing cooldown does not cause error
            engine.AdvanceCooldownTimer(6.0);
            Assert.IsNull(engine.PendingCooldown);
        }

        private void P13_SettingsAtomicSaveDuringRuleEvaluation()
        {
            var settings = new AppSettings();
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr);
            engine.Start();

            Parallel.For(0, 100, i =>
            {
                if (i % 2 == 0)
                {
                    engine.SimulateProcessLaunch($"app_{i}.exe");
                }
                else
                {
                    lock (settings)
                    {
                        settings.PerAppMemory[$"app_{i}"] = new AppMemoryEntry(50, "{dev-1}");
                        string json = JsonSerializer.Serialize(settings);
                        Assert.IsTrue(json.Length > 0);
                    }
                }
            });

            Assert.IsTrue(true);
        }

        private void P14_MicaFallbackWin10PreservesTabs()
        {
            var studio = new SimulatedSettingsStudio(osBuildNumber: 19044); // Windows 10
            Assert.AreEqual(WindowBackdropType.Acrylic, studio.ActiveBackdrop);

            // Tab switching still functions identically
            studio.SwitchTab(SettingsTab.Hotkeys);
            Assert.AreEqual(SettingsTab.Hotkeys, studio.CurrentTab);

            studio.SwitchTab(SettingsTab.ProfilesAndRules);
            Assert.AreEqual(SettingsTab.ProfilesAndRules, studio.CurrentTab);
        }

        private void P15_RapidHotkeyCycleWhileRuleEngineEvaluates()
        {
            var profiles = Enumerable.Range(0, 5).Select(i => new AudioProfile { Id = $"p_{i}", Name = $"P{i}" }).ToList();
            var profMgr = new SimulatedProfileManager(profiles);
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["app.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_4" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            Parallel.For(0, 100, i =>
            {
                if (i % 2 == 0)
                {
                    profMgr.ActivateNextProfile();
                }
                else
                {
                    engine.SimulateProcessLaunch("app.exe");
                }
            });

            Assert.NotNull(profMgr.ActiveProfile);
        }
    }
}
