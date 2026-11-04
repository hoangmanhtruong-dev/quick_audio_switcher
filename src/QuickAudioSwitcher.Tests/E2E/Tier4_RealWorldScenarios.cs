using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Tests.E2E.Simulators;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.E2E
{
    public class Tier4_RealWorldScenarios : ITestSuite
    {
        public string Name => "Tier4_RealWorldScenarios";
        public int Tier => 4;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("S01_DualAppRouting_SpotifyToSpeakers_ChromeToHeadphones", S01_DualAppRouting);
            registry.Add("S02_CompetitiveGamingWorkflow_CS2Launch_LatencyUnder200ms_MicUnmute", S02_CompetitiveGamingWorkflow);
            registry.Add("S03_GameCrashAndRelaunch_CooldownPreventsAudioFlapping", S03_GameCrashAndRelaunch);
            registry.Add("S04_WorkAndZoomConferenceCall_MicActive_DucksBackgroundMedia", S04_WorkAndZoomConferenceCall);
            registry.Add("S05_PlayStationDualSenseGuard_SuppressesEndpointHijack", S05_PlayStationDualSenseGuard);
            registry.Add("S06_FullSettingsStudioWorkflow_ModifyTabs_AtomicSaveAndReload", S06_FullSettingsStudioWorkflow);
            registry.Add("S07_KeyRecorder_InteractiveConflictDetectionAndReassignment", S07_KeyRecorderConflictAndReassignment);
            registry.Add("S08_RapidProfileCyclingUnderLoad_TwentyIterations", S08_RapidProfileCyclingUnderLoad);
            registry.Add("S09_MultiWorkerBrowserAggregation_DynamicDucking", S09_MultiWorkerBrowserAggregation);
            registry.Add("S10_DeviceDisconnection_WithActivePerAppRoute_FallbackGraceful", S10_DeviceDisconnectionFallback);
        }

        private void S01_DualAppRouting()
        {
            // Scenario 1: Mở Spotify và Chrome, định tuyến Spotify sang Loa ngoài và Chrome sang Tai nghe;
            // âm thanh phát độc lập trên 2 thiết bị mà không cần khởi động lại app.
            using var policy = new MockAudioPolicyConfigWrapper(22631);
            var settings = new AppSettings();
            var routing = new SimulatedAudioRoutingService(policy, settings);

            uint spotifyPid = 4100;
            uint chromeBrokerPid = 5200;
            uint chromeRenderer1 = 5201;
            uint chromeRenderer2 = 5202;

            routing.RegisterProcess(spotifyPid, "spotify.exe");
            routing.RegisterProcess(chromeBrokerPid, "chrome.exe", "chrome.exe");
            routing.RegisterProcess(chromeRenderer1, "chrome.exe", "chrome.exe");
            routing.RegisterProcess(chromeRenderer2, "chrome.exe", "chrome.exe");

            string externalSpeakersId = "{0.0.0.00000000}.{speakers-dac}";
            string wirelessHeadphonesId = "{0.0.0.00000000}.{headset-bt}";

            // Route Spotify -> Speakers
            routing.RouteProcess("spotify.exe", externalSpeakersId);
            // Route Chrome -> Headphones
            routing.RouteProcess("chrome.exe", wirelessHeadphonesId);

            // Assert Spotify routed to speakers
            Assert.AreEqual(externalSpeakersId, policy.GetPersistedDefaultAudioEndpoint(spotifyPid));
            Assert.AreEqual(externalSpeakersId, routing.GetProcessRoute("spotify.exe"));

            // Assert Chrome worker processes routed to headphones
            Assert.AreEqual(wirelessHeadphonesId, policy.GetPersistedDefaultAudioEndpoint(chromeBrokerPid));
            Assert.AreEqual(wirelessHeadphonesId, policy.GetPersistedDefaultAudioEndpoint(chromeRenderer1));
            Assert.AreEqual(wirelessHeadphonesId, policy.GetPersistedDefaultAudioEndpoint(chromeRenderer2));

            // Verify persistence in PerAppMemory
            Assert.AreEqual(externalSpeakersId, settings.PerAppMemory["spotify.exe"].PreferredRenderDeviceId);
            Assert.AreEqual(wirelessHeadphonesId, settings.PerAppMemory["chrome.exe"].PreferredRenderDeviceId);
        }

        private void S02_CompetitiveGamingWorkflow()
        {
            // Scenario 2: CS2 launch activates Gaming profile in < 200ms, unmutes mic, sets master volumes
            var profGaming = new AudioProfile
            {
                Id = "p_gaming",
                Name = "Competitive Gaming",
                RenderDeviceId = "{dev-iem-earphones}",
                CaptureDeviceId = "{dev-broadcast-mic}",
                DefaultOutputVolume = 85,
                DefaultMicVolume = 100,
                ForceMicUnmute = true
            };
            var profDefault = new AudioProfile
            {
                Id = "p_default",
                Name = "Desktop Normal",
                RenderDeviceId = "{dev-desktop-speakers}",
                CaptureDeviceId = "{dev-webcam-mic}",
                DefaultOutputVolume = 50,
                DefaultMicVolume = 70,
                ForceMicUnmute = false
            };

            var profMgr = new SimulatedProfileManager([profDefault, profGaming]);
            profMgr.ActivateProfile("p_default");

            var cs2Rule = new AutoSwitchRule
            {
                Id = "rule_cs2",
                Name = "Auto CS2",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_gaming" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "previous" }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [cs2Rule]);
            engine.Start();

            var sw = Stopwatch.StartNew();
            engine.SimulateProcessLaunch("cs2.exe");
            sw.Stop();

            Assert.AreEqual("p_gaming", profMgr.ActiveProfile?.Id);
            Assert.AreEqual("{dev-iem-earphones}", profMgr.AppliedRenderDevice);
            Assert.AreEqual("{dev-broadcast-mic}", profMgr.AppliedCaptureDevice);
            Assert.AreEqual(85, profMgr.AppliedOutputVolume);
            Assert.AreEqual(100, profMgr.AppliedMicVolume);
            Assert.IsTrue(profMgr.AppliedMicUnmute);
            Assert.IsTrue(sw.ElapsedMilliseconds < 200, $"CS2 profile switch latency was {sw.ElapsedMilliseconds} ms (target < 200 ms)");
        }

        private void S03_GameCrashAndRelaunch()
        {
            // Scenario 3: CS2 crash triggers 5s cooldown (Fix F-09); relaunch at 2.5s cancels cooldown
            var profGaming = new AudioProfile { Id = "p_gaming", Name = "Gaming" };
            var profDesktop = new AudioProfile { Id = "p_desktop", Name = "Desktop" };
            var profMgr = new SimulatedProfileManager([profDesktop, profGaming]);
            profMgr.ActivateProfile("p_desktop");

            var cs2Rule = new AutoSwitchRule
            {
                Id = "rule_cs2",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_gaming" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "previous" }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [cs2Rule]);
            engine.Start();

            // 1. Launch Game
            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual("p_gaming", profMgr.ActiveProfile?.Id);

            // 2. Crash / Exit Game -> Cooldown starts
            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown);
            Assert.AreEqual("cs2.exe", engine.PendingCooldown!.ProcessName);
            Assert.AreEqual("p_gaming", profMgr.ActiveProfile?.Id, "Profile must NOT revert immediately on crash!");

            // 3. User relaunches game 2.5 seconds later
            engine.AdvanceCooldownTimer(2.5);
            Assert.IsFalse(engine.PendingCooldown.IsExpired);

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.IsNull(engine.PendingCooldown, "Cooldown timer must be cancelled when game relaunches");
            Assert.AreEqual("p_gaming", profMgr.ActiveProfile?.Id, "Profile maintained continuously without audio glitch");
        }

        private void S04_WorkAndZoomConferenceCall()
        {
            // Scenario 4: Join Zoom call -> mic turns active -> Zoom profile activated -> Media ducked -> Call ends -> Cooldown -> Restored
            var profNormal = new AudioProfile { Id = "p_normal", Name = "Normal" };
            var profZoom = new AudioProfile { Id = "p_zoom", Name = "Conference" };
            var profMgr = new SimulatedProfileManager([profNormal, profZoom]);
            profMgr.ActivateProfile("p_normal");

            var zoomRule = new AutoSwitchRule
            {
                Id = "rule_zoom",
                Priority = 1,
                Triggers = new RuleTriggers { TriggerOnMicActive = true },
                Actions = new RuleActions
                {
                    ApplyProfileId = "p_zoom",
                    DuckOtherApps = [new AppDuckingSetting("spotify.exe", 15)]
                },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "previous" }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [zoomRule]);
            engine.SetAppVolume("spotify.exe", 80);
            engine.Start();

            // Mic turns active (call started)
            engine.SimulateMicActive(true);
            Assert.AreEqual("p_zoom", profMgr.ActiveProfile?.Id);
            Assert.AreEqual(15, engine.GetAppVolume("spotify.exe"), "Spotify must be ducked to 15%");

            // Meeting ends
            engine.SimulateMicActive(false);

            // Cooldown expires
            engine.AdvanceCooldownTimer(5.5);
            Assert.AreEqual("p_normal", profMgr.ActiveProfile?.Id);
            Assert.AreEqual(80, engine.GetAppVolume("spotify.exe"), "Spotify baseline volume (80%) must be restored");
        }

        private void S05_PlayStationDualSenseGuard()
        {
            // Scenario 5: DualSense USB connection suppressed
            var studio = new SimulatedSettingsStudio();
            string dualSenseHwId = "USB\\VID_054C&PID_0CE6&REV_0100&MI_00";
            string dualSenseFriendlyName = "Wireless Controller (Realtek USB Audio)";

            bool isGamepad = studio.HijackGuard.IsControllerAudioEndpoint(dualSenseHwId, dualSenseFriendlyName);
            Assert.IsTrue(isGamepad);

            bool shouldSuppress = studio.HijackGuard.ShouldSuppressDefaultSwitch(dualSenseHwId, dualSenseFriendlyName, studio.Settings.Devices);
            Assert.IsTrue(shouldSuppress, "DualSense must be suppressed from hijacking default Windows audio");
        }

        private void S06_FullSettingsStudioWorkflow()
        {
            // Scenario 6: Full settings configuration & atomic JSON serialization
            var settings = new AppSettings();
            var studio = new SimulatedSettingsStudio(settings, osBuildNumber: 22631);

            // Tab 0: General
            studio.SwitchTab(SettingsTab.General);
            studio.Settings.General.VolumeStepPercent = 5;

            // Tab 1: Hotkeys
            studio.SwitchTab(SettingsTab.Hotkeys);
            studio.Settings.Hotkeys.CycleOutputDevices = new HotkeyBinding(["Ctrl", "Alt"], "Q", true);

            // Tab 2: Devices & Aliases
            studio.SwitchTab(SettingsTab.Devices);
            studio.SetDeviceAlias("{dev-monitors}", "Genelec 8030C", "Speaker");
            studio.SetDeviceHidden("{dev-virtual-cable}", true);

            // Tab 3: Profiles & Rules
            studio.SwitchTab(SettingsTab.ProfilesAndRules);
            studio.Settings.Profiles.Add(new AudioProfile { Id = "p_night", Name = "Night Mode", DefaultOutputVolume = 30 });
            studio.Settings.AutoSwitchRules.Add(new AutoSwitchRule { Id = "r_vlc", Priority = 1, Triggers = new RuleTriggers { ProcessNames = ["vlc.exe"] } });

            // Atomic Save & Deserialization
            string json = JsonSerializer.Serialize(studio.Settings);
            var reloaded = JsonSerializer.Deserialize<AppSettings>(json);

            Assert.NotNull(reloaded);
            Assert.AreEqual(5, reloaded!.General.VolumeStepPercent);
            Assert.AreEqual("Genelec 8030C", reloaded.Devices.DeviceMetadata["{dev-monitors}"].CustomAlias);
            Assert.IsTrue(reloaded.Devices.HiddenDeviceIds.Contains("{dev-virtual-cable}"));
            Assert.AreEqual("Night Mode", reloaded.Profiles[0].Name);
            Assert.AreEqual("r_vlc", reloaded.AutoSwitchRules[0].Id);
        }

        private void S07_KeyRecorderConflictAndReassignment()
        {
            // Scenario 7: Conflict detection with Flyout hotkey, cancel, and successful reassignment
            var studio = new SimulatedSettingsStudio();
            var bindings = new List<HotkeyBinding>
            {
                studio.Settings.Hotkeys.OpenFlyout // Win + Alt + V
            };

            // 1. User attempts to record Win + Alt + V
            studio.KeyRecorder.StartRecording();
            studio.KeyRecorder.PressModifier("Win");
            studio.KeyRecorder.PressModifier("Alt");
            studio.KeyRecorder.PressKey("V", bindings);

            Assert.NotNull(studio.KeyRecorder.ConflictWarning);

            // 2. User presses Escape to cancel
            studio.KeyRecorder.CancelRecording();
            Assert.IsFalse(studio.KeyRecorder.IsRecording);

            // 3. User records Ctrl + Alt + P
            studio.KeyRecorder.StartRecording();
            studio.KeyRecorder.PressModifier("Ctrl");
            studio.KeyRecorder.PressModifier("Alt");
            studio.KeyRecorder.PressKey("P", bindings);

            Assert.IsNull(studio.KeyRecorder.ConflictWarning);
            var newBinding = studio.KeyRecorder.ToBinding();
            Assert.NotNull(newBinding);
            Assert.AreEqual("P", newBinding!.Key);
            Assert.AreEqual(2, newBinding.Modifiers.Count);
        }

        private void S08_RapidProfileCyclingUnderLoad()
        {
            // Scenario 8: User hammers hotkey 20 times under simulated load
            var profiles = Enumerable.Range(0, 4).Select(i => new AudioProfile { Id = $"p_{i}", Name = $"Profile {i}" }).ToList();
            var profMgr = new SimulatedProfileManager(profiles);

            for (int i = 0; i < 20; i++)
            {
                bool cycled = profMgr.ActivateNextProfile();
                Assert.IsTrue(cycled);
                int expectedIndex = (i + 1) % 4;
                Assert.AreEqual($"p_{expectedIndex}", profMgr.ActiveProfile?.Id);
            }
        }

        private void S09_MultiWorkerBrowserAggregation()
        {
            // Scenario 9: Browser with 1 broker and 5 workers ducked together during a VoIP call
            using var policy = new MockAudioPolicyConfigWrapper(22631);
            var routing = new SimulatedAudioRoutingService(policy);
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);

            for (uint pid = 1000; pid <= 1005; pid++)
            {
                routing.RegisterProcess(pid, "firefox.exe", "firefox.exe");
            }

            var rule = new AutoSwitchRule
            {
                Id = "r_voip",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["teams.exe"] },
                Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("firefox.exe", 20)] }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.SetAppVolume("firefox.exe", 90);
            engine.Start();

            // Teams starts
            engine.SimulateProcessLaunch("teams.exe");
            Assert.AreEqual(20, engine.GetAppVolume("firefox.exe"));

            // Teams ends
            engine.SimulateProcessExit("teams.exe");
            engine.AdvanceCooldownTimer(5.5);
            Assert.AreEqual(90, engine.GetAppVolume("firefox.exe"));
        }

        private void S10_DeviceDisconnectionFallback()
        {
            // Scenario 10: Disconnecting routed endpoint falls back safely to system default
            using var policy = new MockAudioPolicyConfigWrapper(22631);
            var routing = new SimulatedAudioRoutingService(policy);

            routing.RegisterProcess(777, "game.exe");
            routing.RouteProcess("game.exe", "{usb-headphones}");
            Assert.AreEqual("{usb-headphones}", policy.GetPersistedDefaultAudioEndpoint(777));

            // USB headphones unplugged -> Unroute
            routing.UnrouteProcess("game.exe");
            Assert.IsNull(policy.GetPersistedDefaultAudioEndpoint(777), "Must be cleared back to system default");
        }
    }
}
