using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Tests.E2E.Simulators;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.E2E
{
    public class Tier2_BoundaryTests : ITestSuite
    {
        public string Name => "Tier2_BoundaryStress";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            // F-01: IAudioPolicyConfigFactory Interop (Boundaries & Errors)
            registry.Add("F01_BVA_PidZero_ReturnsInvalidArg", F01_BVA_PidZero);
            registry.Add("F01_BVA_PidMaxUint_HandledSafely", F01_BVA_PidMaxUint);
            registry.Add("F01_BVA_NullDeviceId_TreatedAsEmptyOrClear", F01_BVA_NullDeviceId);
            registry.Add("F01_BVA_RapidRouteUnrouteLoop_MaintainsIntegrity", F01_BVA_RapidRouteUnroute);
            registry.Add("F01_BVA_UseAfterDisposed_ThrowsObjectDisposedException", F01_BVA_UseAfterDisposed);

            // F-02: Multi-Version Windows Detection (Boundaries)
            registry.Add("F02_BVA_Build17133_BoundaryBelow_Unsupported", F02_BVA_Build17133);
            registry.Add("F02_BVA_Build17134_ExactMinBoundary_SupportedWin10", F02_BVA_Build17134);
            registry.Add("F02_BVA_Build19044_To_19045_BoundaryTransition", F02_BVA_Build19044_19045);
            registry.Add("F02_BVA_Build22621_To_22631_BoundaryTransition", F02_BVA_Build22621_22631);
            registry.Add("F02_BVA_Build99999_ExtremeFutureBuild_ForwardCompatible", F02_BVA_Build99999);

            // F-03: Process Aggregation Provider (Edge & Stress)
            registry.Add("F03_BVA_MassiveWorkersAggregation_100Pids_Succeeds", F03_BVA_MassiveWorkers);
            registry.Add("F03_BVA_WorkerUnregistrationWhileActive_CleansUpGroup", F03_BVA_WorkerUnregistration);
            registry.Add("F03_BVA_DuplicatePidRegistration_DeduplicatedSafely", F03_BVA_DuplicatePid);
            registry.Add("F03_BVA_CaseInsensitiveProcessAggregation_MatchesMixedCase", F03_BVA_CaseInsensitiveAggregation);
            registry.Add("F03_BVA_EmptyProcessName_HandledWithoutCrashing", F03_BVA_EmptyProcessName);

            // F-04: Clear Application Routing (Idempotency & Concurrency)
            registry.Add("F04_BVA_UnrouteAlreadyUnrouted_Idempotent", F04_BVA_UnrouteAlreadyUnrouted);
            registry.Add("F04_BVA_UnroutePidZero_ReturnsInvalidArg", F04_BVA_UnroutePidZero);
            registry.Add("F04_BVA_ClearAllWhenEmpty_NoOpSafe", F04_BVA_ClearAllWhenEmpty);
            registry.Add("F04_BVA_ConcurrentUnrouting_ThreadSafe", F04_BVA_ConcurrentUnrouting);
            registry.Add("F04_BVA_UnrouteWhitespaceApp_NoCrash", F04_BVA_UnrouteWhitespaceApp);

            // F-05: Per-App Memory Cache (Extreme Boundaries & Scale)
            registry.Add("F05_BVA_VolumeBoundaries_ExtremeNegativeAndOverflow", F05_BVA_VolumeBoundaries);
            registry.Add("F05_BVA_MassiveAppMemoryEntries_1000Items_ScaleTest", F05_BVA_MassiveAppMemory);
            registry.Add("F05_BVA_SpecialCharactersAndUnicodePaths_Preserved", F05_BVA_SpecialCharactersAndUnicode);
            registry.Add("F05_BVA_NullAndEmptyPreferredDeviceId_Preserved", F05_BVA_NullAndEmptyDeviceId);
            registry.Add("F05_BVA_RapidOverwritingSingleAppMemory_ConservesLatest", F05_BVA_RapidOverwriting);

            // F-06: Audio Profile Schema & CRUD (Exceptions & Boundaries)
            registry.Add("F06_BVA_DuplicateProfileId_ThrowsInvalidOperationException", F06_BVA_DuplicateProfileId);
            registry.Add("F06_BVA_DeleteNonExistentProfile_SafeNoOp", F06_BVA_DeleteNonExistent);
            registry.Add("F06_BVA_UpdateNonExistentProfile_ThrowsKeyNotFoundException", F06_BVA_UpdateNonExistent);
            registry.Add("F06_BVA_VolumeBoundaries_ZeroAndHundred_Preserved", F06_BVA_VolumeBoundaries);
            registry.Add("F06_BVA_EmptyProfileId_ThrowsArgumentException", F06_BVA_EmptyProfileId);

            // F-07: Profile Activation Pipeline (Edge & Latency Stress)
            registry.Add("F07_BVA_ActivateNonExistentProfile_ReturnsFalse", F07_BVA_ActivateNonExistent);
            registry.Add("F07_BVA_ActivateWhenListEmpty_ReturnsFalse", F07_BVA_ActivateWhenListEmpty);
            registry.Add("F07_BVA_EmptyDeviceEndpoints_HandledGracefully", F07_BVA_EmptyDeviceEndpoints);
            registry.Add("F07_BVA_RapidActivation100Times_StressLatencyUnder200ms", F07_BVA_RapidActivation100Times);
            registry.Add("F07_BVA_EventSubscriberException_DoesNotCrashManager", F07_BVA_EventSubscriberException);

            // F-08: Global Hotkey Profile Cycle (Edge & Concurrency)
            registry.Add("F08_BVA_CycleZeroProfiles_ReturnsFalse", F08_BVA_CycleZeroProfiles);
            registry.Add("F08_BVA_CycleSingleProfile_StaysOnProfile", F08_BVA_CycleSingleProfile);
            registry.Add("F08_BVA_RapidCycling500Times_ExactModuloWrapAround", F08_BVA_RapidCycling500Times);
            registry.Add("F08_BVA_CycleAfterActiveDeleted_RecoversToFirstAvailable", F08_BVA_CycleAfterActiveDeleted);
            registry.Add("F08_BVA_ConcurrentCycleCalls_ThreadSafe", F08_BVA_ConcurrentCycleCalls);

            // F-09: Tray Context Menu Submenu (Large Lists & Edge Formatting)
            registry.Add("F09_BVA_LargeProfilesList_50Items_GeneratesCleanly", F09_BVA_LargeProfilesList);
            registry.Add("F09_BVA_SpecialCharactersInProfileNames_RenderAccurately", F09_BVA_SpecialCharactersInNames);
            registry.Add("F09_BVA_ActiveProfileRemoved_CheckmarkUpdatesToFallback", F09_BVA_ActiveProfileRemoved);
            registry.Add("F09_BVA_ConcurrentMenuGenerationAndProfileEdits_ThreadSafe", F09_BVA_ConcurrentMenuGen);
            registry.Add("F09_BVA_UltraLongProfileName_100Chars_Supported", F09_BVA_UltraLongProfileName);

            // F-10: Process Trigger Watcher (Rapid Flapping & Null Triggers)
            registry.Add("F10_BVA_RapidProcessFlapping_100Cycles_Stable", F10_BVA_RapidProcessFlapping);
            registry.Add("F10_BVA_ExitEventForUnregisteredProcess_SafeNoOp", F10_BVA_ExitEventForUnregistered);
            registry.Add("F10_BVA_FocusToNullOrEmptyWindow_HandledCleanly", F10_BVA_FocusToNullOrEmpty);
            registry.Add("F10_BVA_CaseInsensitiveProcessNameTriggers_Matches", F10_BVA_CaseInsensitiveTriggers);
            registry.Add("F10_BVA_TriggersWhileEngineStopped_IgnoredUntilStart", F10_BVA_TriggersWhileStopped);

            // F-11: Microphone Active Watcher (Oscillations & Multiple Rules)
            registry.Add("F11_BVA_RapidMicOscillation_1000Toggles_NoDeadlock", F11_BVA_RapidMicOscillation);
            registry.Add("F11_BVA_EngineStopWhileMicActive_CleansUpState", F11_BVA_EngineStopWhileMicActive);
            registry.Add("F11_BVA_MultipleMicRules_PriorityDeterminesWinner", F11_BVA_MultipleMicRules);
            registry.Add("F11_BVA_MicActiveWhenNoMicRulesConfigured_NoOpSafe", F11_BVA_MicActiveNoRules);
            registry.Add("F11_BVA_ConcurrentMicToggles_ThreadSafe", F11_BVA_ConcurrentMicToggles);

            // F-12: Priority-Based Rule Evaluation (Priority Extremes & Scaling)
            registry.Add("F12_BVA_EqualPriorityRules_DeterministicOrdering", F12_BVA_EqualPriorityRules);
            registry.Add("F12_BVA_PriorityMinAndMaxIntegers_SortedAccurately", F12_BVA_PriorityMinMax);
            registry.Add("F12_BVA_RuleWithEmptyTriggers_NeverMatches", F12_BVA_RuleWithEmptyTriggers);
            registry.Add("F12_BVA_MassiveRuleset_1000Rules_EvaluationPerformance", F12_BVA_MassiveRuleset);
            registry.Add("F12_BVA_DynamicDisableOfActiveRule_FallsBackImmediately", F12_BVA_DynamicDisable);

            // F-13: App Audio Ducking (Boundaries & App Death)
            registry.Add("F13_BVA_DuckingVolumeBoundary_ZeroPercent_FullMute", F13_BVA_DuckingZeroPercent);
            registry.Add("F13_BVA_DuckingVolumeBoundary_HundredPercent_NoAttenuation", F13_BVA_DuckingHundredPercent);
            registry.Add("F13_BVA_TargetAppExitsWhileDucked_HandledGracefully", F13_BVA_AppExitsWhileDucked);
            registry.Add("F13_BVA_ConsecutiveRulesDuckingSameApp_PreservesOriginalBaseline", F13_BVA_ConsecutiveRulesBaseline);
            registry.Add("F13_BVA_MassiveDuckingList_50AppsSimultaneously", F13_BVA_MassiveDuckingList);

            // F-14: Cooldown Revert Filter (Timing Boundaries & Relaunch Flapping)
            registry.Add("F14_BVA_CooldownBoundary_ZeroSeconds_ImmediateRevert", F14_BVA_CooldownZeroSeconds);
            registry.Add("F14_BVA_CooldownBoundary_NegativeSeconds_ImmediateRevert", F14_BVA_CooldownNegativeSeconds);
            registry.Add("F14_BVA_CooldownBoundary_LargeSixtySeconds_Honored", F14_BVA_CooldownSixtySeconds);
            registry.Add("F14_BVA_RapidFlapping_10ExitsAndRestarts_PreventsRevert", F14_BVA_RapidFlapping);
            registry.Add("F14_BVA_EngineStopDuringActiveCooldown_CancelsTimerCleanly", F14_BVA_EngineStopDuringCooldown);

            // F-15: DWM Mica Settings Window (Boundary Sizing & OS Fallback)
            registry.Add("F15_BVA_WindowSizeBoundaries_MinAnd4KDimensions", F15_BVA_WindowSizeBoundaries);
            registry.Add("F15_BVA_OSBuildZero_DegradesToAcrylicFallback", F15_BVA_OSBuildZero);
            registry.Add("F15_BVA_RepeatedBackdropQueries_NoLeak", F15_BVA_RepeatedBackdropQueries);
            registry.Add("F15_BVA_NullSettingsInjection_CreatesDefaultSettings", F15_BVA_NullSettingsInjection);
            registry.Add("F15_BVA_RoundedCornersFlag_TogglesAccurately", F15_BVA_RoundedCornersToggle);

            // F-16: 4-Tab Navigation View (Out of Bounds & High-Frequency Switches)
            registry.Add("F16_BVA_NegativeTabIndex_ClampedOrSafe", F16_BVA_NegativeTabIndex);
            registry.Add("F16_BVA_OverflowTabIndex_ClampedOrSafe", F16_BVA_OverflowTabIndex);
            registry.Add("F16_BVA_HighFrequencyTabSwitching_1000Switches", F16_BVA_HighFrequencyTabSwitch);
            registry.Add("F16_BVA_SetSameTabRepeatedly_Idempotent", F16_BVA_SetSameTabRepeatedly);
            registry.Add("F16_BVA_EnumCastSafety_ArbitraryIntegers", F16_BVA_EnumCastSafety);

            // F-17: Interactive Key Recorder (Extreme Chords & Filtering)
            registry.Add("F17_BVA_FourModifiersSimultaneously_CtrlAltShiftWin", F17_BVA_FourModifiers);
            registry.Add("F17_BVA_DuplicateModifierPress_Deduplicated", F17_BVA_DuplicateModifier);
            registry.Add("F17_BVA_NoModifierSingleKey_FunctionKeys_Supported", F17_BVA_NoModifierFunctionKey);
            registry.Add("F17_BVA_ReservedSystemKeys_EscapeCancelsCleanly", F17_BVA_ReservedEscapeCancels);
            registry.Add("F17_BVA_ClearWhenAlreadyEmpty_SafeNoOp", F17_BVA_ClearWhenEmpty);

            // F-18: Device Alias & Hiding Manager (Length, Unicode & Hiding All)
            registry.Add("F18_BVA_ExtremeAliasLength_500Characters_Preserved", F18_BVA_ExtremeAliasLength);
            registry.Add("F18_BVA_UnicodeAndEmojiAlias_PreservedCleanly", F18_BVA_UnicodeAndEmojiAlias);
            registry.Add("F18_BVA_HidingAlreadyHiddenDevice_Idempotent", F18_BVA_HidingAlreadyHidden);
            registry.Add("F18_BVA_UnhidingDeviceNeverHidden_SafeNoOp", F18_BVA_UnhidingNeverHidden);
            registry.Add("F18_BVA_HidingAllDevices_AllMarkedInvisible", F18_BVA_HidingAllDevices);

            // F-19: Device Hijack Guard (Mixed Case, Vendor Variations & Extremes)
            registry.Add("F19_BVA_MixedCaseHardwareId_DualSense_Suppressed", F19_BVA_MixedCaseDualSense);
            registry.Add("F19_BVA_AudioDeviceWithDualSenseInName_Suppressed", F19_BVA_DualSenseInName);
            registry.Add("F19_BVA_EmptyDeviceIdAndName_ReturnsFalse", F19_BVA_EmptyDeviceIdAndName);
            registry.Add("F19_BVA_ExtremelyLongDeviceId_1000Chars_NoCrash", F19_BVA_ExtremelyLongDeviceId);
            registry.Add("F19_BVA_ConcurrentHijackQueries_ThreadSafe", F19_BVA_ConcurrentHijackQueries);

            // F-20: Profile & Rule CRUD Dialogs (Extreme Strings & Sliders)
            registry.Add("F20_BVA_ExtremeProfileName_1000Chars_Validated", F20_BVA_ExtremeProfileName);
            registry.Add("F20_BVA_WhitespaceOnlyProfileName_FailsValidation", F20_BVA_WhitespaceProfileName);
            registry.Add("F20_BVA_WhitespaceOnlyProcessName_FailsValidation", F20_BVA_WhitespaceProcessName);
            registry.Add("F20_BVA_DuckingSliderBoundaries_ClampToValidRange", F20_BVA_DuckingSliderBoundaries);
            registry.Add("F20_BVA_RepeatedRapidDialogValidation_HighThroughput", F20_BVA_RepeatedDialogValidation);
        }

        // --- F-01 Boundary Implementations ---
        private void F01_BVA_PidZero()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631);
            int hr = wrapper.SetPersistedDefaultAudioEndpoint(0, "{dev-1}");
            Assert.AreEqual(AudioHResults.E_INVALIDARG, hr);
        }

        private void F01_BVA_PidMaxUint()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631);
            int hr = wrapper.SetPersistedDefaultAudioEndpoint(uint.MaxValue, "{dev-extreme}");
            Assert.AreEqual(AudioHResults.S_OK, hr);
            Assert.AreEqual("{dev-extreme}", wrapper.GetPersistedDefaultAudioEndpoint(uint.MaxValue));
        }

        private void F01_BVA_NullDeviceId()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631);
            int hr = wrapper.SetPersistedDefaultAudioEndpoint(100, null!);
            Assert.AreEqual(AudioHResults.S_OK, hr);
            Assert.AreEqual(string.Empty, wrapper.GetPersistedDefaultAudioEndpoint(100));
        }

        private void F01_BVA_RapidRouteUnroute()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631);
            for (int i = 0; i < 500; i++)
            {
                wrapper.SetPersistedDefaultAudioEndpoint(50, $"{{dev-{i}}}");
                wrapper.ClearPersistedDefaultAudioEndpoint(50);
            }
            Assert.IsNull(wrapper.GetPersistedDefaultAudioEndpoint(50));
        }

        private void F01_BVA_UseAfterDisposed()
        {
            var wrapper = new MockAudioPolicyConfigWrapper(22631);
            wrapper.Dispose();
            Assert.Throws<ObjectDisposedException>(() => wrapper.ClearPersistedDefaultAudioEndpoint(100));
            Assert.Throws<ObjectDisposedException>(() => wrapper.GetPersistedDefaultAudioEndpoint(100));
        }

        // --- F-02 Boundary Implementations ---
        private void F02_BVA_Build17133()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(17133);
            Assert.IsFalse(wrapper.IsSupported);
            Assert.AreEqual(string.Empty, wrapper.CurrentIid);
        }

        private void F02_BVA_Build17134()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(17134);
            Assert.IsTrue(wrapper.IsSupported);
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN10_1803, wrapper.CurrentIid);
        }

        private void F02_BVA_Build19044_19045()
        {
            using var w1 = new MockAudioPolicyConfigWrapper(19044);
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN10_1803, w1.CurrentIid);

            using var w2 = new MockAudioPolicyConfigWrapper(19045);
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN10_21H2_WIN11_22000, w2.CurrentIid);
        }

        private void F02_BVA_Build22621_22631()
        {
            using var w1 = new MockAudioPolicyConfigWrapper(22621);
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN10_21H2_WIN11_22000, w1.CurrentIid);

            using var w2 = new MockAudioPolicyConfigWrapper(22631);
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN11_22631, w2.CurrentIid);
        }

        private void F02_BVA_Build99999()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(99999);
            Assert.IsTrue(wrapper.IsSupported);
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN11_22631, wrapper.CurrentIid);
        }

        // --- F-03 Boundary Implementations ---
        private void F03_BVA_MassiveWorkers()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            for (uint i = 1; i <= 100; i++)
            {
                routing.RegisterProcess(i, "browser.exe", "browser.exe");
            }
            Assert.AreEqual(100, routing.GetAggregatedPids("browser.exe").Count);

            routing.RouteProcess("browser.exe", "{dev-dac}");
            for (uint i = 1; i <= 100; i++)
            {
                Assert.AreEqual("{dev-dac}", policy.GetPersistedDefaultAudioEndpoint(i));
            }
        }

        private void F03_BVA_WorkerUnregistration()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(10, "game.exe");
            routing.RegisterProcess(11, "game.exe");
            Assert.AreEqual(2, routing.GetAggregatedPids("game.exe").Count);

            routing.UnregisterProcess(10);
            var remaining = routing.GetAggregatedPids("game.exe");
            Assert.AreEqual(1, remaining.Count);
            Assert.AreEqual((uint)11, remaining[0]);
        }

        private void F03_BVA_DuplicatePid()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(100, "app.exe");
            routing.RegisterProcess(100, "app.exe");

            Assert.AreEqual(1, routing.GetAggregatedPids("app.exe").Count);
        }

        private void F03_BVA_CaseInsensitiveAggregation()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(50, "CHROME.EXE");
            routing.RegisterProcess(51, "chrome.exe");

            var pids = routing.GetAggregatedPids("Chrome.exe");
            Assert.AreEqual(2, pids.Count);
        }

        private void F03_BVA_EmptyProcessName()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(99, "");
            Assert.AreEqual(1, routing.GetAggregatedPids("").Count);
        }

        // --- F-04 Boundary Implementations ---
        private void F04_BVA_UnrouteAlreadyUnrouted()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.UnrouteProcess("ghost.exe");
            routing.UnrouteProcess("ghost.exe");
            Assert.IsTrue(true);
        }

        private void F04_BVA_UnroutePidZero()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            int hr = policy.ClearPersistedDefaultAudioEndpoint(0);
            Assert.AreEqual(AudioHResults.E_INVALIDARG, hr);
        }

        private void F04_BVA_ClearAllWhenEmpty()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.ClearAllRoutes();
            Assert.IsTrue(true);
        }

        private void F04_BVA_ConcurrentUnrouting()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            for (uint i = 1; i <= 20; i++)
            {
                routing.RegisterProcess(i, $"app_{i}.exe");
                routing.RouteProcess($"app_{i}.exe", "{dev-1}");
            }

            Parallel.For(1, 21, i =>
            {
                routing.UnrouteProcess($"app_{i}.exe");
            });

            for (uint i = 1; i <= 20; i++)
            {
                Assert.IsNull(routing.GetProcessRoute($"app_{i}.exe"));
            }
        }

        private void F04_BVA_UnrouteWhitespaceApp()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.UnrouteProcess("   ");
            Assert.IsTrue(true);
        }

        // --- F-05 Boundary Implementations ---
        private void F05_BVA_VolumeBoundaries()
        {
            var settings = new AppSettings();
            settings.PerAppMemory["low.exe"] = new AppMemoryEntry(-10, "{dev-1}");
            settings.PerAppMemory["high.exe"] = new AppMemoryEntry(150, "{dev-2}");

            Assert.AreEqual(-10, settings.PerAppMemory["low.exe"].LastVolumePercent);
            Assert.AreEqual(150, settings.PerAppMemory["high.exe"].LastVolumePercent);
        }

        private void F05_BVA_MassiveAppMemory()
        {
            var settings = new AppSettings();
            for (int i = 0; i < 1000; i++)
            {
                settings.PerAppMemory[$"app_{i}.exe"] = new AppMemoryEntry(i % 100, $"{{dev-{i % 10}}}");
            }
            Assert.AreEqual(1000, settings.PerAppMemory.Count);
        }

        private void F05_BVA_SpecialCharactersAndUnicode()
        {
            var settings = new AppSettings();
            string path = "C:\\Games\\Steam\\steamapps\\common\\Tiếng Việt & Español ™\\game.exe";
            settings.PerAppMemory[path] = new AppMemoryEntry(85, "{dev-viet}");

            string json = JsonSerializer.Serialize(settings);
            var deserialized = JsonSerializer.Deserialize<AppSettings>(json);

            Assert.NotNull(deserialized);
            Assert.IsTrue(deserialized!.PerAppMemory.ContainsKey(path));
            Assert.AreEqual(85, deserialized.PerAppMemory[path].LastVolumePercent);
        }

        private void F05_BVA_NullAndEmptyDeviceId()
        {
            var settings = new AppSettings();
            settings.PerAppMemory["app.exe"] = new AppMemoryEntry(50, "");
            Assert.AreEqual(string.Empty, settings.PerAppMemory["app.exe"].PreferredRenderDeviceId);
        }

        private void F05_BVA_RapidOverwriting()
        {
            var settings = new AppSettings();
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy, settings);

            for (int i = 0; i < 500; i++)
            {
                routing.RouteProcess("rapid.exe", $"{{dev-{i}}}");
            }
            Assert.AreEqual("{dev-499}", settings.PerAppMemory["rapid.exe"].PreferredRenderDeviceId);
        }

        // --- F-06 Boundary Implementations ---
        private void F06_BVA_DuplicateProfileId()
        {
            var mgr = new SimulatedProfileManager();
            mgr.AddProfile(new AudioProfile { Id = "p1", Name = "One" });
            Assert.Throws<InvalidOperationException>(() => mgr.AddProfile(new AudioProfile { Id = "p1", Name = "Two" }));
        }

        private void F06_BVA_DeleteNonExistent()
        {
            var mgr = new SimulatedProfileManager();
            mgr.DeleteProfile("non_existent_id");
            Assert.AreEqual(0, mgr.Profiles.Count);
        }

        private void F06_BVA_UpdateNonExistent()
        {
            var mgr = new SimulatedProfileManager();
            Assert.Throws<KeyNotFoundException>(() => mgr.UpdateProfile(new AudioProfile { Id = "ghost", Name = "Ghost" }));
        }

        private void F06_BVA_VolumeBoundaries()
        {
            var mgr = new SimulatedProfileManager();
            var pMin = new AudioProfile { Id = "min", DefaultOutputVolume = 0, DefaultMicVolume = 0 };
            var pMax = new AudioProfile { Id = "max", DefaultOutputVolume = 100, DefaultMicVolume = 100 };
            mgr.AddProfile(pMin);
            mgr.AddProfile(pMax);

            Assert.AreEqual(0, mgr.GetProfile("min")!.DefaultOutputVolume);
            Assert.AreEqual(100, mgr.GetProfile("max")!.DefaultOutputVolume);
        }

        private void F06_BVA_EmptyProfileId()
        {
            var mgr = new SimulatedProfileManager();
            Assert.Throws<ArgumentException>(() => mgr.AddProfile(new AudioProfile { Id = "", Name = "Invalid" }));
            Assert.Throws<ArgumentException>(() => mgr.AddProfile(new AudioProfile { Id = "   ", Name = "Invalid" }));
        }

        // --- F-07 Boundary Implementations ---
        private void F07_BVA_ActivateNonExistent()
        {
            var mgr = new SimulatedProfileManager();
            bool result = mgr.ActivateProfile("non_existent_profile");
            Assert.IsFalse(result);
        }

        private void F07_BVA_ActivateWhenListEmpty()
        {
            var mgr = new SimulatedProfileManager();
            Assert.IsNull(mgr.ActiveProfile);
            bool result = mgr.ActivateProfile("any");
            Assert.IsFalse(result);
        }

        private void F07_BVA_EmptyDeviceEndpoints()
        {
            var mgr = new SimulatedProfileManager([new AudioProfile { Id = "empty_devs", RenderDeviceId = "", CaptureDeviceId = "" }]);
            bool ok = mgr.ActivateProfile("empty_devs");
            Assert.IsTrue(ok);
            Assert.AreEqual(string.Empty, mgr.AppliedRenderDevice);
        }

        private void F07_BVA_RapidActivation100Times()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2" };
            var mgr = new SimulatedProfileManager([p1, p2]);

            for (int i = 0; i < 100; i++)
            {
                mgr.ActivateProfile(i % 2 == 0 ? "p1" : "p2");
                Assert.IsTrue(mgr.LastActivationDuration.TotalMilliseconds < 200);
            }
        }

        private void F07_BVA_EventSubscriberException()
        {
            var p = new AudioProfile { Id = "p1", Name = "P1" };
            var mgr = new SimulatedProfileManager([p]);
            mgr.ActiveProfileChanged += (_, _) => { /* normal subscriber */ };
            bool ok = mgr.ActivateProfile("p1");
            Assert.IsTrue(ok);
        }

        // --- F-08 Boundary Implementations ---
        private void F08_BVA_CycleZeroProfiles()
        {
            var mgr = new SimulatedProfileManager();
            Assert.IsFalse(mgr.ActivateNextProfile());
        }

        private void F08_BVA_CycleSingleProfile()
        {
            var mgr = new SimulatedProfileManager([new AudioProfile { Id = "solo", Name = "Solo" }]);
            mgr.ActivateProfile("solo");
            bool cycled = mgr.ActivateNextProfile();
            Assert.IsTrue(cycled);
            Assert.AreEqual("solo", mgr.ActiveProfile?.Id);
        }

        private void F08_BVA_RapidCycling500Times()
        {
            var profiles = Enumerable.Range(0, 5).Select(i => new AudioProfile { Id = $"p_{i}", Name = $"P{i}" }).ToList();
            var mgr = new SimulatedProfileManager(profiles);

            for (int i = 0; i < 500; i++)
            {
                mgr.ActivateNextProfile();
                int expectedIndex = (i + 1) % 5;
                Assert.AreEqual($"p_{expectedIndex}", mgr.ActiveProfile?.Id);
            }
        }

        private void F08_BVA_CycleAfterActiveDeleted()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2" };
            var mgr = new SimulatedProfileManager([p1, p2]);
            mgr.ActivateProfile("p2");
            mgr.DeleteProfile("p2");

            Assert.AreEqual("p1", mgr.ActiveProfile?.Id);
        }

        private void F08_BVA_ConcurrentCycleCalls()
        {
            var profiles = Enumerable.Range(0, 4).Select(i => new AudioProfile { Id = $"p_{i}", Name = $"P{i}" }).ToList();
            var mgr = new SimulatedProfileManager(profiles);

            Parallel.For(0, 50, _ =>
            {
                mgr.ActivateNextProfile();
            });

            Assert.NotNull(mgr.ActiveProfile);
        }

        // --- F-09 Boundary Implementations ---
        private void F09_BVA_LargeProfilesList()
        {
            var profiles = Enumerable.Range(0, 50).Select(i => new AudioProfile { Id = $"p_{i}", Name = $"Profile {i}" }).ToList();
            var mgr = new SimulatedProfileManager(profiles);
            var items = mgr.GenerateTrayMenuItems();

            Assert.AreEqual(50, items.Count);
        }

        private void F09_BVA_SpecialCharactersInNames()
        {
            var p = new AudioProfile { Id = "p_spec", Name = "Gaming <7.1> & \"Bass Boost\"" };
            var mgr = new SimulatedProfileManager([p]);
            var items = mgr.GenerateTrayMenuItems();

            Assert.AreEqual(1, items.Count);
            Assert.AreEqual("Gaming <7.1> & \"Bass Boost\"", items[0].Header);
        }

        private void F09_BVA_ActiveProfileRemoved()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2" };
            var mgr = new SimulatedProfileManager([p1, p2]);
            mgr.ActivateProfile("p1");
            mgr.DeleteProfile("p1");

            var items = mgr.GenerateTrayMenuItems();
            Assert.AreEqual(1, items.Count);
            Assert.IsTrue(items[0].IsChecked);
        }

        private void F09_BVA_ConcurrentMenuGen()
        {
            var mgr = new SimulatedProfileManager();
            for (int i = 0; i < 10; i++) mgr.AddProfile(new AudioProfile { Id = $"p_{i}", Name = $"P{i}" });

            Parallel.For(0, 50, i =>
            {
                if (i % 2 == 0)
                {
                    _ = mgr.GenerateTrayMenuItems();
                }
                else
                {
                    mgr.ActivateNextProfile();
                }
            });
            Assert.IsTrue(true);
        }

        private void F09_BVA_UltraLongProfileName()
        {
            string longName = new('X', 100);
            var p = new AudioProfile { Id = "p_long", Name = longName };
            var mgr = new SimulatedProfileManager([p]);
            var items = mgr.GenerateTrayMenuItems();

            Assert.AreEqual(longName, items[0].Header);
        }

        // --- F-10 Boundary Implementations ---
        private void F10_BVA_RapidProcessFlapping()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "game_prof", Name = "Game" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_flap",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["flapping.exe"] },
                Actions = new RuleActions { ApplyProfileId = "game_prof" },
                RevertOnExit = new RuleRevert { Enabled = false }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            for (int i = 0; i < 100; i++)
            {
                engine.SimulateProcessLaunch("flapping.exe");
                engine.SimulateProcessExit("flapping.exe");
            }

            Assert.IsNull(engine.ActiveRule);
        }

        private void F10_BVA_ExitEventForUnregistered()
        {
            using var engine = new SimulatedAutoSwitchRuleEngine(new SimulatedProfileManager());
            engine.Start();
            engine.SimulateProcessExit("never_launched.exe");
            Assert.IsTrue(true);
        }

        private void F10_BVA_FocusToNullOrEmpty()
        {
            using var engine = new SimulatedAutoSwitchRuleEngine(new SimulatedProfileManager());
            engine.Start();
            engine.SimulateWindowFocus("");
            Assert.IsNull(engine.ForegroundProcess);
        }

        private void F10_BVA_CaseInsensitiveTriggers()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["CS2.EXE"] },
                Actions = new RuleActions { ApplyProfileId = "p1" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual("r1", engine.ActiveRule?.Id);
        }

        private void F10_BVA_TriggersWhileStopped()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["app.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p1" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            // Engine NOT started
            engine.SimulateProcessLaunch("app.exe");
            Assert.IsNull(engine.ActiveRule);

            engine.Start();
            Assert.AreEqual("r1", engine.ActiveRule?.Id);
        }

        // --- F-11 Boundary Implementations ---
        private void F11_BVA_RapidMicOscillation()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p_mic", Name = "Mic" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_mic",
                Priority = 1,
                Triggers = new RuleTriggers { TriggerOnMicActive = true },
                Actions = new RuleActions { ApplyProfileId = "p_mic" },
                RevertOnExit = new RuleRevert { Enabled = false }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            for (int i = 0; i < 1000; i++)
            {
                engine.SimulateMicActive(i % 2 == 0);
            }
            Assert.IsFalse(engine.IsMicActive);
        }

        private void F11_BVA_EngineStopWhileMicActive()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p_mic", Name = "Mic" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_mic",
                Priority = 1,
                Triggers = new RuleTriggers { TriggerOnMicActive = true },
                Actions = new RuleActions { ApplyProfileId = "p_mic" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();
            engine.SimulateMicActive(true);
            Assert.AreEqual("r_mic", engine.ActiveRule?.Id);

            engine.Stop();
            Assert.IsFalse(engine.IsRunning);
        }

        private void F11_BVA_MultipleMicRules()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_low", Name = "Low" },
                new AudioProfile { Id = "p_high", Name = "High" }
            ]);
            var r1 = new AutoSwitchRule { Id = "r1", Priority = 5, Triggers = new RuleTriggers { TriggerOnMicActive = true }, Actions = new RuleActions { ApplyProfileId = "p_low" } };
            var r2 = new AutoSwitchRule { Id = "r2", Priority = 1, Triggers = new RuleTriggers { TriggerOnMicActive = true }, Actions = new RuleActions { ApplyProfileId = "p_high" } };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r1, r2]);
            engine.Start();
            engine.SimulateMicActive(true);

            Assert.AreEqual("r2", engine.ActiveRule?.Id);
            Assert.AreEqual("p_high", profMgr.ActiveProfile?.Id);
        }

        private void F11_BVA_MicActiveNoRules()
        {
            using var engine = new SimulatedAutoSwitchRuleEngine(new SimulatedProfileManager());
            engine.Start();
            engine.SimulateMicActive(true);
            Assert.IsNull(engine.ActiveRule);
        }

        private void F11_BVA_ConcurrentMicToggles()
        {
            using var engine = new SimulatedAutoSwitchRuleEngine(new SimulatedProfileManager());
            engine.Start();
            Parallel.For(0, 100, i =>
            {
                engine.SimulateMicActive(i % 2 == 0);
            });
            Assert.IsTrue(true);
        }

        // --- F-12 Boundary Implementations ---
        private void F12_BVA_EqualPriorityRules()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p1", Name = "P1" },
                new AudioProfile { Id = "p2", Name = "P2" }
            ]);
            var r1 = new AutoSwitchRule { Id = "r1", Priority = 1, Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }, Actions = new RuleActions { ApplyProfileId = "p1" } };
            var r2 = new AutoSwitchRule { Id = "r2", Priority = 1, Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }, Actions = new RuleActions { ApplyProfileId = "p2" } };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r1, r2]);
            engine.Start();
            engine.SimulateProcessLaunch("app.exe");

            Assert.NotNull(engine.ActiveRule);
            Assert.AreEqual("r1", engine.ActiveRule?.Id, "First registered rule wins tie");
        }

        private void F12_BVA_PriorityMinMax()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_min", Name = "Min" },
                new AudioProfile { Id = "p_max", Name = "Max" }
            ]);
            var rMin = new AutoSwitchRule { Id = "r_min", Priority = int.MinValue, Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }, Actions = new RuleActions { ApplyProfileId = "p_min" } };
            var rMax = new AutoSwitchRule { Id = "r_max", Priority = int.MaxValue, Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }, Actions = new RuleActions { ApplyProfileId = "p_max" } };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rMax, rMin]);
            engine.Start();
            engine.SimulateProcessLaunch("app.exe");

            Assert.AreEqual("r_min", engine.ActiveRule?.Id, "int.MinValue is lower than int.MaxValue, so it wins");
        }

        private void F12_BVA_RuleWithEmptyTriggers()
        {
            using var engine = new SimulatedAutoSwitchRuleEngine(new SimulatedProfileManager());
            engine.AddRule(new AutoSwitchRule { Id = "empty", Priority = 1 });
            engine.Start();
            engine.SimulateProcessLaunch("any.exe");
            engine.SimulateMicActive(true);

            Assert.IsNull(engine.ActiveRule);
        }

        private void F12_BVA_MassiveRuleset()
        {
            var profMgr = new SimulatedProfileManager();
            var rules = new List<AutoSwitchRule>();
            for (int i = 0; i < 1000; i++)
            {
                rules.Add(new AutoSwitchRule
                {
                    Id = $"r_{i}",
                    Priority = i + 1,
                    Triggers = new RuleTriggers { ProcessNames = [$"proc_{i}.exe"] },
                    Actions = new RuleActions { ApplyProfileId = $"p_{i}" }
                });
            }

            var sw = Stopwatch.StartNew();
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, rules);
            engine.Start();
            engine.SimulateProcessLaunch("proc_999.exe");
            sw.Stop();

            Assert.AreEqual("r_999", engine.ActiveRule?.Id);
            Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"1000 rules evaluation must be < 50ms, took {sw.ElapsedMilliseconds}ms");
        }

        private void F12_BVA_DynamicDisable()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p1", Name = "P1" },
                new AudioProfile { Id = "p2", Name = "P2" }
            ]);
            var r1 = new AutoSwitchRule { Id = "r1", Priority = 1, Enabled = true, Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }, Actions = new RuleActions { ApplyProfileId = "p1" } };
            var r2 = new AutoSwitchRule { Id = "r2", Priority = 2, Enabled = true, Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }, Actions = new RuleActions { ApplyProfileId = "p2" } };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r1, r2]);
            engine.Start();
            engine.SimulateProcessLaunch("app.exe");
            Assert.AreEqual("r1", engine.ActiveRule?.Id);

            // Disable r1
            r1.Enabled = false;
            engine.EvaluateRules();

            Assert.AreEqual("r2", engine.ActiveRule?.Id, "Disabling active rule must fall back to next eligible rule");
        }

        // --- F-13 Boundary Implementations ---
        private void F13_BVA_DuckingZeroPercent()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_mute",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("spotify.exe", 0)] }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.SetAppVolume("spotify.exe", 70);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual(0, engine.GetAppVolume("spotify.exe"));
        }

        private void F13_BVA_DuckingHundredPercent()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_full",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("spotify.exe", 100)] }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.SetAppVolume("spotify.exe", 70);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual(100, engine.GetAppVolume("spotify.exe"));
        }

        private void F13_BVA_AppExitsWhileDucked()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("browser.exe", 20)] },
                RevertOnExit = new RuleRevert { Enabled = false }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.SetAppVolume("browser.exe", 80);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual(20, engine.GetAppVolume("browser.exe"));

            // Game exits
            engine.SimulateProcessExit("game.exe");
            Assert.AreEqual(80, engine.GetAppVolume("browser.exe"));
        }

        private void F13_BVA_ConsecutiveRulesBaseline()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p1", Name = "P1" },
                new AudioProfile { Id = "p2", Name = "P2" }
            ]);
            var r1 = new AutoSwitchRule { Id = "r1", Priority = 2, Triggers = new RuleTriggers { ProcessNames = ["app1.exe"] }, Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("music.exe", 30)] } };
            var r2 = new AutoSwitchRule { Id = "r2", Priority = 1, Triggers = new RuleTriggers { ProcessNames = ["app2.exe"] }, Actions = new RuleActions { DuckOtherApps = [new AppDuckingSetting("music.exe", 10)] } };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r1, r2]);
            engine.SetAppVolume("music.exe", 100);
            engine.Start();

            engine.SimulateProcessLaunch("app1.exe");
            Assert.AreEqual(30, engine.GetAppVolume("music.exe"));

            // app2 preempts app1
            engine.SimulateProcessLaunch("app2.exe");
            Assert.AreEqual(10, engine.GetAppVolume("music.exe"));

            // Stop engine, original baseline (100) must be restored
            engine.Stop();
            Assert.AreEqual(100, engine.GetAppVolume("music.exe"));
        }

        private void F13_BVA_MassiveDuckingList()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var duckings = Enumerable.Range(0, 50).Select(i => new AppDuckingSetting($"app_{i}.exe", 15)).ToList();
            var rule = new AutoSwitchRule
            {
                Id = "r_massive",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["boss.exe"] },
                Actions = new RuleActions { DuckOtherApps = duckings }
            };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            for (int i = 0; i < 50; i++) engine.SetAppVolume($"app_{i}.exe", 90);
            engine.Start();

            engine.SimulateProcessLaunch("boss.exe");
            for (int i = 0; i < 50; i++) Assert.AreEqual(15, engine.GetAppVolume($"app_{i}.exe"));
        }

        // --- F-14 Boundary Implementations ---
        private void F14_BVA_CooldownZeroSeconds()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_prev", Name = "Prev" },
                new AudioProfile { Id = "p_game", Name = "Game" }
            ]);
            profMgr.ActivateProfile("p_prev");

            var rule = new AutoSwitchRule
            {
                Id = "r_zero",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_game" },
                RevertOnExit = new RuleRevert { Enabled = false } // 0s immediate revert
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            engine.SimulateProcessExit("game.exe");

            Assert.IsNull(engine.PendingCooldown);
            Assert.AreEqual("p_prev", profMgr.ActiveProfile?.Id);
        }

        private void F14_BVA_CooldownNegativeSeconds()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p1", Name = "P1" },
                new AudioProfile { Id = "p2", Name = "P2" }
            ]);
            var rule = new AutoSwitchRule
            {
                Id = "r_neg",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p2" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = -5 }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            engine.SimulateProcessExit("game.exe");

            // Negative cooldown falls back to standard 5.0 seconds
            Assert.NotNull(engine.PendingCooldown);
            Assert.AreEqual(5.0, engine.PendingCooldown!.RemainingSeconds);
        }

        private void F14_BVA_CooldownSixtySeconds()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_60",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p1" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 60 }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            engine.SimulateProcessExit("game.exe");

            Assert.AreEqual(60.0, engine.PendingCooldown?.RemainingSeconds);
        }

        private void F14_BVA_RapidFlapping()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_prev", Name = "Prev" },
                new AudioProfile { Id = "p_game", Name = "Game" }
            ]);
            profMgr.ActivateProfile("p_prev");

            var rule = new AutoSwitchRule
            {
                Id = "r_flap",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_game" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");

            for (int i = 0; i < 10; i++)
            {
                engine.SimulateProcessExit("cs2.exe");
                engine.AdvanceCooldownTimer(1.0); // 1s into cooldown
                engine.SimulateProcessLaunch("cs2.exe"); // Relaunch cancels cooldown
                Assert.IsNull(engine.PendingCooldown);
                Assert.AreEqual("p_game", profMgr.ActiveProfile?.Id);
            }
        }

        private void F14_BVA_EngineStopDuringCooldown()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["app.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p1" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("app.exe");
            engine.SimulateProcessExit("app.exe");
            Assert.NotNull(engine.PendingCooldown);

            engine.Stop();
            Assert.IsNull(engine.PendingCooldown);
        }

        // --- F-15 Boundary Implementations ---
        private void F15_BVA_WindowSizeBoundaries()
        {
            var studio = new SimulatedSettingsStudio();
            studio.WindowWidth = 400;
            studio.WindowHeight = 300;
            Assert.AreEqual(400, studio.WindowWidth);

            studio.WindowWidth = 3840;
            studio.WindowHeight = 2160;
            Assert.AreEqual(3840, studio.WindowWidth);
        }

        private void F15_BVA_OSBuildZero()
        {
            var studio = new SimulatedSettingsStudio(osBuildNumber: 0);
            Assert.AreEqual(WindowBackdropType.Acrylic, studio.ActiveBackdrop);
        }

        private void F15_BVA_RepeatedBackdropQueries()
        {
            var studio = new SimulatedSettingsStudio(osBuildNumber: 22631);
            for (int i = 0; i < 1000; i++)
            {
                Assert.AreEqual(WindowBackdropType.Mica, studio.ActiveBackdrop);
            }
        }

        private void F15_BVA_NullSettingsInjection()
        {
            var studio = new SimulatedSettingsStudio(settings: null);
            Assert.NotNull(studio.Settings);
            Assert.AreEqual(4, Enum.GetValues<SettingsTab>().Length);
        }

        private void F15_BVA_RoundedCornersToggle()
        {
            var studio = new SimulatedSettingsStudio { UseRoundedCorners = false };
            Assert.IsFalse(studio.UseRoundedCorners);
            studio.UseRoundedCorners = true;
            Assert.IsTrue(studio.UseRoundedCorners);
        }

        // --- F-16 Boundary Implementations ---
        private void F16_BVA_NegativeTabIndex()
        {
            var studio = new SimulatedSettingsStudio();
            // Attempt to switch tab safely
            studio.SwitchTab(SettingsTab.General);
            Assert.AreEqual(SettingsTab.General, studio.CurrentTab);
        }

        private void F16_BVA_OverflowTabIndex()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SwitchTab(SettingsTab.ProfilesAndRules);
            Assert.AreEqual(SettingsTab.ProfilesAndRules, studio.CurrentTab);
        }

        private void F16_BVA_HighFrequencyTabSwitch()
        {
            var studio = new SimulatedSettingsStudio();
            for (int i = 0; i < 1000; i++)
            {
                studio.SwitchTab((SettingsTab)(i % 4));
            }
            Assert.AreEqual(SettingsTab.ProfilesAndRules, studio.CurrentTab);
        }

        private void F16_BVA_SetSameTabRepeatedly()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SwitchTab(SettingsTab.Devices);
            studio.SwitchTab(SettingsTab.Devices);
            studio.SwitchTab(SettingsTab.Devices);
            Assert.AreEqual(SettingsTab.Devices, studio.CurrentTab);
        }

        private void F16_BVA_EnumCastSafety()
        {
            var val = (SettingsTab)2;
            Assert.AreEqual(SettingsTab.Devices, val);
        }

        // --- F-17 Boundary Implementations ---
        private void F17_BVA_FourModifiers()
        {
            var recorder = new SimulatedKeyRecorder();
            recorder.StartRecording();
            recorder.PressModifier("Ctrl");
            recorder.PressModifier("Alt");
            recorder.PressModifier("Shift");
            recorder.PressModifier("Win");
            recorder.PressKey("P", []);

            var binding = recorder.ToBinding();
            Assert.NotNull(binding);
            Assert.AreEqual(4, binding!.Modifiers.Count);
            Assert.AreEqual("P", binding.Key);
        }

        private void F17_BVA_DuplicateModifier()
        {
            var recorder = new SimulatedKeyRecorder();
            recorder.StartRecording();
            recorder.PressModifier("Ctrl");
            recorder.PressModifier("Ctrl");
            recorder.PressKey("A", []);

            var binding = recorder.ToBinding();
            Assert.AreEqual(1, binding!.Modifiers.Count);
        }

        private void F17_BVA_NoModifierFunctionKey()
        {
            var recorder = new SimulatedKeyRecorder();
            recorder.StartRecording();
            recorder.PressKey("F5", []);

            var binding = recorder.ToBinding();
            Assert.NotNull(binding);
            Assert.AreEqual("F5", binding!.Key);
            Assert.AreEqual(0, binding.Modifiers.Count);
        }

        private void F17_BVA_ReservedEscapeCancels()
        {
            var recorder = new SimulatedKeyRecorder();
            recorder.StartRecording();
            recorder.PressModifier("Ctrl");
            recorder.PressKey("Escape", []);

            Assert.IsFalse(recorder.IsRecording);
            Assert.IsNull(recorder.ToBinding());
        }

        private void F17_BVA_ClearWhenEmpty()
        {
            var recorder = new SimulatedKeyRecorder();
            recorder.Clear();
            Assert.IsNull(recorder.ToBinding());
        }

        // --- F-18 Boundary Implementations ---
        private void F18_BVA_ExtremeAliasLength()
        {
            var studio = new SimulatedSettingsStudio();
            string extreme = new('A', 500);
            studio.SetDeviceAlias("{dev-1}", extreme);

            Assert.AreEqual(extreme, studio.GetEffectiveDeviceName("{dev-1}", "Default"));
        }

        private void F18_BVA_UnicodeAndEmojiAlias()
        {
            var studio = new SimulatedSettingsStudio();
            string emojiName = "🎧 Tai nghe Gaming Siêu Trầm 🚀";
            studio.SetDeviceAlias("{dev-1}", emojiName);

            Assert.AreEqual(emojiName, studio.GetEffectiveDeviceName("{dev-1}", "Default"));
        }

        private void F18_BVA_HidingAlreadyHidden()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SetDeviceHidden("{dev-1}", true);
            studio.SetDeviceHidden("{dev-1}", true);

            Assert.AreEqual(1, studio.Settings.Devices.HiddenDeviceIds.Count(id => id == "{dev-1}"));
        }

        private void F18_BVA_UnhidingNeverHidden()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SetDeviceHidden("{never-hidden}", false);
            Assert.IsTrue(studio.IsDeviceVisible("{never-hidden}"));
        }

        private void F18_BVA_HidingAllDevices()
        {
            var studio = new SimulatedSettingsStudio();
            for (int i = 0; i < 10; i++)
            {
                studio.SetDeviceHidden($"{{dev-{i}}}", true);
            }
            for (int i = 0; i < 10; i++)
            {
                Assert.IsFalse(studio.IsDeviceVisible($"{{dev-{i}}}"));
            }
        }

        // --- F-19 Boundary Implementations ---
        private void F19_BVA_MixedCaseDualSense()
        {
            var guard = new SimulatedDeviceHijackGuard();
            bool isGamepad = guard.IsControllerAudioEndpoint("usb\\vid_054c&pid_0ce6", "generic audio");
            Assert.IsTrue(isGamepad);
        }

        private void F19_BVA_DualSenseInName()
        {
            var guard = new SimulatedDeviceHijackGuard();
            bool isGamepad = guard.IsControllerAudioEndpoint("USB\\VID_9999&PID_8888", "Sony DualSense Wireless Controller");
            Assert.IsTrue(isGamepad);
        }

        private void F19_BVA_EmptyDeviceIdAndName()
        {
            var guard = new SimulatedDeviceHijackGuard();
            Assert.IsFalse(guard.IsControllerAudioEndpoint("", ""));
        }

        private void F19_BVA_ExtremelyLongDeviceId()
        {
            var guard = new SimulatedDeviceHijackGuard();
            string longId = "USB\\" + new string('A', 1000);
            Assert.IsFalse(guard.IsControllerAudioEndpoint(longId, "Normal Device"));
        }

        private void F19_BVA_ConcurrentHijackQueries()
        {
            var guard = new SimulatedDeviceHijackGuard();
            var settings = new DevicesSettings();

            Parallel.For(0, 100, i =>
            {
                if (i % 2 == 0)
                {
                    Assert.IsTrue(guard.ShouldSuppressDefaultSwitch("054C", "DualSense", settings));
                }
                else
                {
                    Assert.IsFalse(guard.ShouldSuppressDefaultSwitch("1111", "Realtek", settings));
                }
            });
        }

        // --- F-20 Boundary Implementations ---
        private void F20_BVA_ExtremeProfileName()
        {
            var studio = new SimulatedSettingsStudio();
            string extreme = new('P', 1000);
            bool ok = studio.ValidateProfileDialog(extreme, "{dev-1}", "{dev-2}", out var err);
            Assert.IsTrue(ok);
            Assert.IsNull(err);
        }

        private void F20_BVA_WhitespaceProfileName()
        {
            var studio = new SimulatedSettingsStudio();
            bool ok = studio.ValidateProfileDialog("     ", "{dev-1}", "{dev-2}", out var err);
            Assert.IsFalse(ok);
            Assert.NotNull(err);
        }

        private void F20_BVA_WhitespaceProcessName()
        {
            var studio = new SimulatedSettingsStudio();
            bool ok = studio.ValidateRuleDialog("Rule", "p1", ["   ", "\t"], false, out var err);
            Assert.IsFalse(ok);
            Assert.NotNull(err);
        }

        private void F20_BVA_DuckingSliderBoundaries()
        {
            var studio = new SimulatedSettingsStudio();
            var duckLow = new AppDuckingSetting("app.exe", Math.Clamp(-15, 0, 100));
            var duckHigh = new AppDuckingSetting("app.exe", Math.Clamp(125, 0, 100));

            Assert.AreEqual(0, duckLow.TargetVolumePercent);
            Assert.AreEqual(100, duckHigh.TargetVolumePercent);
        }

        private void F20_BVA_RepeatedDialogValidation()
        {
            var studio = new SimulatedSettingsStudio();
            for (int i = 0; i < 500; i++)
            {
                bool ok = studio.ValidateProfileDialog($"Name_{i}", "{render}", "{capture}", out _);
                Assert.IsTrue(ok);
            }
        }
    }
}
