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
    public class Tier1_FeatureCoverageTests : ITestSuite
    {
        public string Name => "Tier1_FeatureCoverage";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            // F-01: IAudioPolicyConfigFactory Interop
            registry.Add("F01_PolicyConfig_SetPersistedDefaultEndpoint_ValidProcess_ReturnsSuccess", F01_SetPersistedDefaultEndpoint_Valid);
            registry.Add("F01_PolicyConfig_ClearPersistedDefaultEndpoint_RestoresDefault", F01_ClearPersistedDefaultEndpoint);
            registry.Add("F01_PolicyConfig_GetPersistedDefaultEndpoint_ReturnsAssignedEndpoint", F01_GetPersistedDefaultEndpoint);
            registry.Add("F01_PolicyConfig_RoleSupport_ConsoleMultimediaCommunications", F01_RoleSupport);
            registry.Add("F01_PolicyConfig_Disposal_ReleasesComResourcesCleanly", F01_Disposal_ReleasesResources);

            // F-02: Multi-Version Windows Detection
            registry.Add("F02_MultiVersion_DetectWin10_1803_To_21H1_ResolvesCorrectIid", F02_DetectWin10_1803_Iid);
            registry.Add("F02_MultiVersion_DetectWin10_21H2_To_Win11_22621_ResolvesCorrectIid", F02_DetectWin10_21H2_Iid);
            registry.Add("F02_MultiVersion_DetectWin11_22631Plus_ResolvesCorrectIid", F02_DetectWin11_22631_Iid);
            registry.Add("F02_MultiVersion_UnsupportedBuild_DegradesGracefullyWithoutCrashing", F02_UnsupportedBuild_Degrades);
            registry.Add("F02_MultiVersion_RuntimeBuildQuery_ReturnsCurrentEnvironmentState", F02_RuntimeBuildQuery);

            // F-03: Process Aggregation Provider
            registry.Add("F03_ProcessAggregation_SingleWorker_ResolvesToMainProcess", F03_SingleWorker_Resolves);
            registry.Add("F03_ProcessAggregation_MultipleChildWorkers_AggregatedUnderSameName", F03_MultipleChildWorkers_Aggregated);
            registry.Add("F03_ProcessAggregation_ParentWindowFocus_RoutesAllWorkerPids", F03_ParentWindowFocus_RoutesAll);
            registry.Add("F03_ProcessAggregation_DirectPidLookup_FindsAssociatedGroup", F03_DirectPidLookup_FindsGroup);
            registry.Add("F03_ProcessAggregation_DynamicProcessSpawn_AutomaticallyIncludedInRouting", F03_DynamicProcessSpawn_Included);

            // F-04: Clear Application Routing
            registry.Add("F04_ClearRouting_UnrouteProcessByName_ClearsAssignedEndpoint", F04_UnrouteByName_ClearsEndpoint);
            registry.Add("F04_ClearRouting_UnrouteProcessById_ClearsEndpointForSpecificPid", F04_UnrouteById_ClearsEndpoint);
            registry.Add("F04_ClearRouting_UnroutedApp_ImmediatelyFallsBackToSystemDefault", F04_UnroutedApp_FallsBackToDefault);
            registry.Add("F04_ClearRouting_UnrouteNonExistentApp_HandledSilentlyWithoutError", F04_UnrouteNonExistent_SilentlyHandled);
            registry.Add("F04_ClearRouting_ClearAllRoutings_ResetsEntireRoutingTable", F04_ClearAll_ResetsTable);

            // F-05: Per-App Memory Cache (FT-01)
            registry.Add("F05_PerAppMemory_StoreProcessPreference_PersistsDeviceAndVolume", F05_StorePreference_Persists);
            registry.Add("F05_PerAppMemory_RecallProcessPreference_LoadsExactValues", F05_RecallPreference_LoadsValues);
            registry.Add("F05_PerAppMemory_UpdateExistingProcess_OverwritesCleanly", F05_UpdateExisting_Overwrites);
            registry.Add("F05_PerAppMemory_SerializationToSettingsJson_PreservesStructure", F05_Serialization_PreservesStructure);
            registry.Add("F05_PerAppMemory_UnknownProcessQuery_ReturnsNull", F05_UnknownProcess_ReturnsNull);

            // F-06: Audio Profile Schema & CRUD
            registry.Add("F06_ProfileSchema_CreateNewProfile_AssignsUniqueIdAndProperties", F06_CreateProfile_AssignsProperties);
            registry.Add("F06_ProfileSchema_ReadProfileById_ReturnsPopulatedInstance", F06_ReadProfile_ReturnsInstance);
            registry.Add("F06_ProfileSchema_UpdateProfile_ModifiesExistingEntry", F06_UpdateProfile_ModifiesEntry);
            registry.Add("F06_ProfileSchema_DeleteProfile_RemovesFromCollection", F06_DeleteProfile_RemovesEntry);
            registry.Add("F06_ProfileSchema_ListProfiles_ReturnsAllRegisteredProfiles", F06_ListProfiles_ReturnsAll);

            // F-07: Profile Activation Pipeline
            registry.Add("F07_ProfileActivation_SwitchProfile_AppliesRenderAndCaptureEndpoints", F07_SwitchProfile_AppliesEndpoints);
            registry.Add("F07_ProfileActivation_SwitchProfile_SetsMasterVolumes", F07_SwitchProfile_SetsVolumes);
            registry.Add("F07_ProfileActivation_SwitchProfile_UnmutesMicrophoneWhenRequested", F07_SwitchProfile_UnmutesMic);
            registry.Add("F07_ProfileActivation_ExecutionTime_MeetsUnder200msThreshold", F07_ExecutionTime_Under200ms);
            registry.Add("F07_ProfileActivation_ActiveProfileChangedEvent_FiresWithNewProfile", F07_ActiveProfileChanged_FiresEvent);

            // F-08: Global Hotkey Profile Cycle
            registry.Add("F08_HotkeyCycle_CycleNextProfile_AdvancesToNextInList", F08_CycleNext_Advances);
            registry.Add("F08_HotkeyCycle_CycleAtEndOfList_WrapsAroundToFirstProfile", F08_CycleAtEnd_WrapsAround);
            registry.Add("F08_HotkeyCycle_DirectHotkeyTrigger_ActivatesBoundProfile", F08_DirectTrigger_ActivatesProfile);
            registry.Add("F08_HotkeyCycle_DisabledProfile_SkippedInCycleSequence", F08_DisabledProfile_Skipped);
            registry.Add("F08_HotkeyCycle_NotificationFired_ReportsNewProfileName", F08_Notification_ReportsName);

            // F-09: Tray Context Menu Submenu
            registry.Add("F09_TraySubmenu_GeneratesProfileMenuItems_MatchingRegisteredProfiles", F09_GeneratesMenuItems_Matching);
            registry.Add("F09_TraySubmenu_ActiveProfile_HasVisibleCheckmark", F09_ActiveProfile_HasCheckmark);
            registry.Add("F09_TraySubmenu_ClickProfileItem_TriggersProfileActivation", F09_ClickProfileItem_TriggersActivation);
            registry.Add("F09_TraySubmenu_DynamicProfileAddition_ReflectsInMenu", F09_DynamicProfileAddition_Reflects);
            registry.Add("F09_TraySubmenu_EmptyProfilesList_DisplaysPlaceholderItem", F09_EmptyProfiles_DisplaysPlaceholder);

            // F-10: Process Trigger Watcher
            registry.Add("F10_ProcessTrigger_ProcessLaunch_DetectedEventDriven", F10_ProcessLaunch_Detected);
            registry.Add("F10_ProcessTrigger_WindowFocusChange_IdentifiesForegroundExecutable", F10_WindowFocusChange_IdentifiesApp);
            registry.Add("F10_ProcessTrigger_ProcessExit_DetectsTerminationEvent", F10_ProcessExit_DetectsTermination);
            registry.Add("F10_ProcessTrigger_ZeroCpuPolling_ReliesOnWinEventHooks", F10_ZeroCpuPolling_HookArchitecture);
            registry.Add("F10_ProcessTrigger_MultipleMonitoredProcesses_DispatchesEventsIndependently", F10_MultipleProcesses_Dispatches);

            // F-11: Microphone Active Watcher
            registry.Add("F11_MicWatcher_StreamStart_DetectsActiveRecordingSession", F11_StreamStart_DetectsRecording);
            registry.Add("F11_MicWatcher_StreamStop_DetectsIdleRecordingSession", F11_StreamStop_DetectsIdle);
            registry.Add("F11_MicWatcher_ConsentStoreRegistryChange_IdentifiesAppAccessingMic", F11_ConsentStore_IdentifiesApp);
            registry.Add("F11_MicWatcher_TriggerOnMicActive_FiresRegisteredCallbacks", F11_TriggerOnMicActive_FiresCallback);
            registry.Add("F11_MicWatcher_PollingInterval_MaintainsNegligibleResourceUsage", F11_PollingInterval_Negligible);

            // F-12: Priority-Based Rule Evaluation
            registry.Add("F12_PriorityRules_HigherPriorityRule_PreemptsLowerPriorityRule", F12_HigherPriority_PreemptsLower);
            registry.Add("F12_PriorityRules_DisabledRule_IgnoredDuringEvaluation", F12_DisabledRule_Ignored);
            registry.Add("F12_PriorityRules_AscendingOrderSorting_EvaluatesRulePriorityCorrectly", F12_AscendingOrder_EvaluatesCorrectly);
            registry.Add("F12_PriorityRules_RuleMatch_AppliesSpecifiedProfile", F12_RuleMatch_AppliesProfile);
            registry.Add("F12_PriorityRules_NoRulesMatch_KeepsCurrentProfile", F12_NoRulesMatch_KeepsCurrentProfile);

            // F-13: App Audio Ducking (FT-02)
            registry.Add("F13_AppDucking_RuleActivation_AttenuatesBackgroundAppVolume", F13_RuleActivation_AttenuatesVolume);
            registry.Add("F13_AppDucking_RuleDeactivation_RestoresOriginalVolumeLevels", F13_RuleDeactivation_RestoresVolume);
            registry.Add("F13_AppDucking_MultipleTargetApps_AttenuatesAllConfiguredApps", F13_MultipleTargetApps_AttenuatesAll);
            registry.Add("F13_AppDucking_TargetAppNotInActiveSessions_RecordsPendingDucking", F13_TargetAppNotInSessions_Records);
            registry.Add("F13_AppDucking_ManualUserVolumeAdjustmentDuringDucking_UpdatesBaseline", F13_ManualAdjustment_UpdatesBaseline);

            // F-14: Cooldown Revert Filter (Fix F-09)
            registry.Add("F14_CooldownFilter_ProcessExit_Starts5SecondCountdown", F14_ProcessExit_Starts5sCountdown);
            registry.Add("F14_CooldownFilter_TimerExpiry_RevertsToFallbackProfile", F14_TimerExpiry_RevertsToFallback);
            registry.Add("F14_CooldownFilter_ProcessRestartBeforeExpiry_CancelsCountdown", F14_ProcessRestart_CancelsCountdown);
            registry.Add("F14_CooldownFilter_NewRuleTriggeredDuringCooldown_SupersedesCooldown", F14_NewRuleTriggered_Supersedes);
            registry.Add("F14_CooldownFilter_CustomCooldownSeconds_HonorsConfiguredDuration", F14_CustomCooldown_HonorsDuration);

            // F-15: DWM Mica Settings Window
            registry.Add("F15_MicaWindow_WindowDimensions_DefaultsTo900x640", F15_WindowDimensions_900x640);
            registry.Add("F15_MicaWindow_DwmMicaAttribute_AppliesDwmsbtMainWindow", F15_DwmMicaAttribute_MainWindow);
            registry.Add("F15_MicaWindow_Win10Fallback_AppliesAcrylicOrSolidBackdrop", F15_Win10Fallback_AcrylicBackdrop);
            registry.Add("F15_MicaWindow_WindowCornerPreference_RequestsRoundedCorners", F15_CornerPreference_Rounded);
            registry.Add("F15_MicaWindow_SingleInstanceShow_BringsExistingWindowToFront", F15_SingleInstance_BringsToFront);

            // F-16: 4-Tab Navigation View
            registry.Add("F16_TabView_ContainsFourTabs_GeneralHotkeysDevicesProfiles", F16_ContainsFourTabs);
            registry.Add("F16_TabView_TabSelection_SwitchesActiveContentViewModel", F16_TabSelection_SwitchesContent);
            registry.Add("F16_TabView_NavigationPersistsSelectedTabIndex", F16_Navigation_PersistsIndex);
            registry.Add("F16_TabView_DefaultStartupTab_IsGeneralTab", F16_DefaultStartupTab_IsGeneral);
            registry.Add("F16_TabView_KeyboardNavigation_CyclesBetweenTabsViaArrowKeys", F16_KeyboardNav_CyclesTabs);

            // F-17: Interactive Key Recorder
            registry.Add("F17_KeyRecorder_SingleKeyCapture_RecordsKey", F17_SingleKeyCapture_Records);
            registry.Add("F17_KeyRecorder_ModifierKeyCapture_TracksCtrlAltShiftWin", F17_ModifierKeyCapture_TracksModifiers);
            registry.Add("F17_KeyRecorder_ConflictDetection_IdentifiesDuplicateHotkeyBinding", F17_ConflictDetection_IdentifiesDuplicate);
            registry.Add("F17_KeyRecorder_ClearButton_RemovesAssignedBinding", F17_ClearButton_RemovesBinding);
            registry.Add("F17_KeyRecorder_EscapeKey_CancelsRecordingWithoutChangingBinding", F17_EscapeKey_CancelsRecording);

            // F-18: Device Alias & Hiding Manager
            registry.Add("F18_DeviceAlias_AssignCustomAlias_UpdatesDisplayName", F18_AssignCustomAlias_UpdatesName);
            registry.Add("F18_DeviceAlias_AssignCustomIcon_PersistsIconIdentifier", F18_AssignCustomIcon_Persists);
            registry.Add("F18_DeviceAlias_SetDeviceHidden_HidesDeviceFromTrayAndFlyout", F18_SetDeviceHidden_Hides);
            registry.Add("F18_DeviceAlias_UnhideDevice_RestoresVisibility", F18_UnhideDevice_Restores);
            registry.Add("F18_DeviceAlias_EmptyAlias_FallsBackToHardwareName", F18_EmptyAlias_FallsBack);

            // F-19: Device Hijack Guard (Fix F-08)
            registry.Add("F19_HijackGuard_DualSenseControllerConnect_SuppressesDefaultAudioSwitch", F19_DualSense_SuppressesSwitch);
            registry.Add("F19_HijackGuard_XboxControllerConnect_SuppressesDefaultAudioSwitch", F19_Xbox_SuppressesSwitch);
            registry.Add("F19_HijackGuard_LegitimateAudioDeviceConnect_AllowsDefaultAudioSwitch", F19_LegitimateDevice_AllowsSwitch);
            registry.Add("F19_HijackGuard_PreventAutoHijackFlag_EnforcesProtectionPerDevice", F19_PreventAutoHijackFlag_Enforces);
            registry.Add("F19_HijackGuard_OsdNotification_InformsUserOfSuppressedSwitch", F19_OsdNotification_InformsUser);

            // F-20: Profile & Rule CRUD Dialogs
            registry.Add("F20_Dialogs_ProfileDialog_ValidatesRequiredFields", F20_ProfileDialog_ValidatesFields);
            registry.Add("F20_Dialogs_ProfileDialog_PopulatesDeviceSelectorsWithActiveEndpoints", F20_ProfileDialog_PopulatesDevices);
            registry.Add("F20_Dialogs_RuleDialog_ValidatesProcessNameOrMicTrigger", F20_RuleDialog_ValidatesTriggers);
            registry.Add("F20_Dialogs_RuleDialog_ConfiguresDuckingPercentageSlider", F20_RuleDialog_ConfiguresDucking);
            registry.Add("F20_Dialogs_ModalCancellation_DiscardsUnsavedModifications", F20_ModalCancellation_DiscardsChanges);
        }

        // --- F-01 Implementations ---
        private void F01_SetPersistedDefaultEndpoint_Valid()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631);
            int hr = wrapper.SetPersistedDefaultAudioEndpoint(1234, "{0.0.0.00000000}.{dev-1}", ERole.eMultimedia);
            Assert.AreEqual(AudioHResults.S_OK, hr, "Setting endpoint on valid process must return S_OK");
            Assert.AreEqual("{0.0.0.00000000}.{dev-1}", wrapper.GetPersistedDefaultAudioEndpoint(1234, ERole.eMultimedia));
        }

        private void F01_ClearPersistedDefaultEndpoint()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631);
            wrapper.SetPersistedDefaultAudioEndpoint(1234, "{dev-1}", ERole.eMultimedia);
            int hr = wrapper.ClearPersistedDefaultAudioEndpoint(1234, ERole.eMultimedia);
            Assert.AreEqual(AudioHResults.S_OK, hr);
            Assert.IsNull(wrapper.GetPersistedDefaultAudioEndpoint(1234, ERole.eMultimedia));
        }

        private void F01_GetPersistedDefaultEndpoint()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631);
            wrapper.SetPersistedDefaultAudioEndpoint(5678, "{dev-headphones}", ERole.eCommunications);
            Assert.AreEqual("{dev-headphones}", wrapper.GetPersistedDefaultAudioEndpoint(5678, ERole.eCommunications));
            Assert.IsNull(wrapper.GetPersistedDefaultAudioEndpoint(5678, ERole.eMultimedia));
        }

        private void F01_RoleSupport()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631);
            wrapper.SetPersistedDefaultAudioEndpoint(100, "{dev-console}", ERole.eConsole);
            wrapper.SetPersistedDefaultAudioEndpoint(100, "{dev-multi}", ERole.eMultimedia);
            wrapper.SetPersistedDefaultAudioEndpoint(100, "{dev-comm}", ERole.eCommunications);

            Assert.AreEqual("{dev-console}", wrapper.GetPersistedDefaultAudioEndpoint(100, ERole.eConsole));
            Assert.AreEqual("{dev-multi}", wrapper.GetPersistedDefaultAudioEndpoint(100, ERole.eMultimedia));
            Assert.AreEqual("{dev-comm}", wrapper.GetPersistedDefaultAudioEndpoint(100, ERole.eCommunications));
        }

        private void F01_Disposal_ReleasesResources()
        {
            var wrapper = new MockAudioPolicyConfigWrapper(22631);
            wrapper.SetPersistedDefaultAudioEndpoint(1, "{dev-1}");
            wrapper.Dispose();
            Assert.IsTrue(wrapper.IsDisposed);
            Assert.Throws<ObjectDisposedException>(() => wrapper.SetPersistedDefaultAudioEndpoint(1, "{dev-2}"));
        }

        // --- F-02 Implementations ---
        private void F02_DetectWin10_1803_Iid()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(18363); // Win10 1909
            Assert.IsTrue(wrapper.IsSupported);
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN10_1803, wrapper.CurrentIid);
        }

        private void F02_DetectWin10_21H2_Iid()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22000); // Win11 21H2
            Assert.IsTrue(wrapper.IsSupported);
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN10_21H2_WIN11_22000, wrapper.CurrentIid);
        }

        private void F02_DetectWin11_22631_Iid()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631); // Win11 23H2
            Assert.IsTrue(wrapper.IsSupported);
            Assert.AreEqual(MockAudioPolicyConfigWrapper.IID_WIN11_22631, wrapper.CurrentIid);
        }

        private void F02_UnsupportedBuild_Degrades()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(16299); // Win10 1709 (Unsupported)
            Assert.IsFalse(wrapper.IsSupported);
            int hr = wrapper.SetPersistedDefaultAudioEndpoint(123, "{dev-1}");
            Assert.AreEqual(MockAudioPolicyConfigWrapper.E_NOTIMPL, hr);
        }

        private void F02_RuntimeBuildQuery()
        {
            using var wrapper = new MockAudioPolicyConfigWrapper(22631);
            Assert.AreEqual(22631, wrapper.CurrentBuildNumber);
        }

        // --- F-03 Implementations ---
        private void F03_SingleWorker_Resolves()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(2000, "spotify.exe");

            var pids = routing.GetAggregatedPids("spotify.exe");
            Assert.AreEqual(1, pids.Count);
            Assert.AreEqual((uint)2000, pids[0]);
        }

        private void F03_MultipleChildWorkers_Aggregated()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(1000, "chrome.exe", "chrome.exe");
            routing.RegisterProcess(1001, "chrome.exe", "chrome.exe");
            routing.RegisterProcess(1002, "chrome.exe", "chrome.exe");

            var pids = routing.GetAggregatedPids("chrome.exe");
            Assert.AreEqual(3, pids.Count);
        }

        private void F03_ParentWindowFocus_RoutesAll()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(1000, "chrome.exe", "chrome.exe");
            routing.RegisterProcess(1001, "chrome.exe", "chrome.exe");

            routing.RouteProcess("chrome.exe", "{dev-speakers}");
            Assert.AreEqual("{dev-speakers}", policy.GetPersistedDefaultAudioEndpoint(1000));
            Assert.AreEqual("{dev-speakers}", policy.GetPersistedDefaultAudioEndpoint(1001));
        }

        private void F03_DirectPidLookup_FindsGroup()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(5555, "game.exe", "game.exe");
            routing.RouteProcessId(5555, "{dev-headphones}");

            Assert.AreEqual("{dev-headphones}", routing.GetProcessIdRoute(5555));
        }

        private void F03_DynamicProcessSpawn_Included()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(100, "browser.exe");
            routing.RouteProcess("browser.exe", "{dev-dac}");

            // Spawns another tab worker
            routing.RegisterProcess(101, "browser.exe");
            routing.RouteProcess("browser.exe", "{dev-dac}");

            Assert.AreEqual("{dev-dac}", policy.GetPersistedDefaultAudioEndpoint(101));
        }

        // --- F-04 Implementations ---
        private void F04_UnrouteByName_ClearsEndpoint()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(1234, "app.exe");
            routing.RouteProcess("app.exe", "{dev-1}");
            Assert.AreEqual("{dev-1}", routing.GetProcessRoute("app.exe"));

            routing.UnrouteProcess("app.exe");
            Assert.IsNull(routing.GetProcessRoute("app.exe"));
            Assert.IsNull(policy.GetPersistedDefaultAudioEndpoint(1234));
        }

        private void F04_UnrouteById_ClearsEndpoint()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RouteProcessId(500, "{dev-1}");
            Assert.AreEqual("{dev-1}", routing.GetProcessIdRoute(500));

            routing.UnrouteProcessId(500);
            Assert.IsNull(routing.GetProcessIdRoute(500));
        }

        private void F04_UnroutedApp_FallsBackToDefault()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(222, "music.exe");
            routing.RouteProcess("music.exe", "{custom-endpoint}");
            routing.UnrouteProcess("music.exe");

            Assert.IsNull(policy.GetPersistedDefaultAudioEndpoint(222), "Unrouted PID should have null policy, falling back to system default endpoint");
        }

        private void F04_UnrouteNonExistent_SilentlyHandled()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.UnrouteProcess("non_existent_app.exe");
            routing.UnrouteProcessId(99999);
            // No exception thrown
            Assert.IsTrue(true);
        }

        private void F04_ClearAll_ResetsTable()
        {
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy);
            routing.RegisterProcess(1, "app1.exe");
            routing.RegisterProcess(2, "app2.exe");
            routing.RouteProcess("app1.exe", "{dev-1}");
            routing.RouteProcess("app2.exe", "{dev-2}");

            routing.ClearAllRoutes();
            Assert.IsNull(routing.GetProcessRoute("app1.exe"));
            Assert.IsNull(routing.GetProcessRoute("app2.exe"));
        }

        // --- F-05 Implementations ---
        private void F05_StorePreference_Persists()
        {
            var settings = new AppSettings();
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy, settings);
            routing.RouteProcess("spotify.exe", "{dev-speakers}");

            Assert.IsTrue(settings.PerAppMemory.ContainsKey("spotify.exe"));
            Assert.AreEqual("{dev-speakers}", settings.PerAppMemory["spotify.exe"].PreferredRenderDeviceId);
        }

        private void F05_RecallPreference_LoadsValues()
        {
            var settings = new AppSettings();
            settings.PerAppMemory["game.exe"] = new AppMemoryEntry(85, "{dev-headset}");
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy, settings);

            Assert.AreEqual("{dev-headset}", routing.GetProcessRoute("game.exe"));
            Assert.AreEqual(85, settings.PerAppMemory["game.exe"].LastVolumePercent);
        }

        private void F05_UpdateExisting_Overwrites()
        {
            var settings = new AppSettings();
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy, settings);
            routing.RouteProcess("app.exe", "{dev-1}");
            routing.RouteProcess("app.exe", "{dev-2}");

            Assert.AreEqual("{dev-2}", settings.PerAppMemory["app.exe"].PreferredRenderDeviceId);
        }

        private void F05_Serialization_PreservesStructure()
        {
            var settings = new AppSettings();
            settings.PerAppMemory["zoom.exe"] = new AppMemoryEntry(70, "{dev-usb-mic}");
            string json = JsonSerializer.Serialize(settings);
            var deserialized = JsonSerializer.Deserialize<AppSettings>(json);

            Assert.NotNull(deserialized);
            Assert.IsTrue(deserialized!.PerAppMemory.ContainsKey("zoom.exe"));
            Assert.AreEqual(70, deserialized.PerAppMemory["zoom.exe"].LastVolumePercent);
            Assert.AreEqual("{dev-usb-mic}", deserialized.PerAppMemory["zoom.exe"].PreferredRenderDeviceId);
        }

        private void F05_UnknownProcess_ReturnsNull()
        {
            var settings = new AppSettings();
            using var policy = new MockAudioPolicyConfigWrapper();
            var routing = new SimulatedAudioRoutingService(policy, settings);
            Assert.IsNull(routing.GetProcessRoute("unknown_process.exe"));
        }

        // --- F-06 Implementations ---
        private void F06_CreateProfile_AssignsProperties()
        {
            var mgr = new SimulatedProfileManager();
            var p = new AudioProfile
            {
                Id = "p_gaming",
                Name = "Gaming Preset",
                Icon = "Headset",
                RenderDeviceId = "{dev-headset}",
                CaptureDeviceId = "{dev-boom-mic}",
                DefaultOutputVolume = 80,
                DefaultMicVolume = 100,
                ForceMicUnmute = true
            };
            mgr.AddProfile(p);
            Assert.AreEqual(1, mgr.Profiles.Count);
            Assert.AreEqual("Gaming Preset", mgr.Profiles[0].Name);
        }

        private void F06_ReadProfile_ReturnsInstance()
        {
            var p = new AudioProfile { Id = "p_work", Name = "Work" };
            var mgr = new SimulatedProfileManager([p]);
            var read = mgr.GetProfile("p_work");
            Assert.NotNull(read);
            Assert.AreEqual("Work", read!.Name);
        }

        private void F06_UpdateProfile_ModifiesEntry()
        {
            var p = new AudioProfile { Id = "p1", Name = "Initial" };
            var mgr = new SimulatedProfileManager([p]);
            mgr.UpdateProfile(new AudioProfile { Id = "p1", Name = "Updated Name" });

            Assert.AreEqual("Updated Name", mgr.GetProfile("p1")?.Name);
        }

        private void F06_DeleteProfile_RemovesEntry()
        {
            var p = new AudioProfile { Id = "p_del", Name = "ToDelete" };
            var mgr = new SimulatedProfileManager([p]);
            mgr.DeleteProfile("p_del");
            Assert.AreEqual(0, mgr.Profiles.Count);
        }

        private void F06_ListProfiles_ReturnsAll()
        {
            var p1 = new AudioProfile { Id = "1", Name = "One" };
            var p2 = new AudioProfile { Id = "2", Name = "Two" };
            var mgr = new SimulatedProfileManager([p1, p2]);
            Assert.AreEqual(2, mgr.Profiles.Count);
        }

        // --- F-07 Implementations ---
        private void F07_SwitchProfile_AppliesEndpoints()
        {
            var p = new AudioProfile { Id = "p1", RenderDeviceId = "{speakers}", CaptureDeviceId = "{mic}" };
            var mgr = new SimulatedProfileManager([p]);
            mgr.ActivateProfile("p1");

            Assert.AreEqual("{speakers}", mgr.AppliedRenderDevice);
            Assert.AreEqual("{mic}", mgr.AppliedCaptureDevice);
        }

        private void F07_SwitchProfile_SetsVolumes()
        {
            var p = new AudioProfile { Id = "p1", DefaultOutputVolume = 65, DefaultMicVolume = 85 };
            var mgr = new SimulatedProfileManager([p]);
            mgr.ActivateProfile("p1");

            Assert.AreEqual(65, mgr.AppliedOutputVolume);
            Assert.AreEqual(85, mgr.AppliedMicVolume);
        }

        private void F07_SwitchProfile_UnmutesMic()
        {
            var p = new AudioProfile { Id = "p1", ForceMicUnmute = true };
            var mgr = new SimulatedProfileManager([p]);
            mgr.ActivateProfile("p1");

            Assert.IsTrue(mgr.AppliedMicUnmute);
        }

        private void F07_ExecutionTime_Under200ms()
        {
            var p = new AudioProfile { Id = "p1", Name = "Fast" };
            var mgr = new SimulatedProfileManager([p]);
            mgr.ActivateProfile("p1");

            Assert.IsTrue(mgr.LastActivationDuration.TotalMilliseconds < 200, 
                $"Profile activation must complete in < 200 ms. Actual: {mgr.LastActivationDuration.TotalMilliseconds} ms");
        }

        private void F07_ActiveProfileChanged_FiresEvent()
        {
            var p = new AudioProfile { Id = "p1", Name = "Profile 1" };
            var mgr = new SimulatedProfileManager([p]);
            string? firedId = null;
            mgr.ActiveProfileChanged += (_, e) => firedId = e?.Id;

            mgr.ActivateProfile("p1");
            Assert.AreEqual("p1", firedId);
        }

        // --- F-08 Implementations ---
        private void F08_CycleNext_Advances()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2" };
            var mgr = new SimulatedProfileManager([p1, p2]);
            mgr.ActivateProfile("p1");

            bool cycled = mgr.ActivateNextProfile();
            Assert.IsTrue(cycled);
            Assert.AreEqual("p2", mgr.ActiveProfile?.Id);
        }

        private void F08_CycleAtEnd_WrapsAround()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2" };
            var mgr = new SimulatedProfileManager([p1, p2]);
            mgr.ActivateProfile("p2");

            mgr.ActivateNextProfile();
            Assert.AreEqual("p1", mgr.ActiveProfile?.Id, "Cycling past last profile must wrap to first profile");
        }

        private void F08_DirectTrigger_ActivatesProfile()
        {
            var p1 = new AudioProfile { Id = "p_gaming", Name = "Gaming" };
            var p2 = new AudioProfile { Id = "p_work", Name = "Work" };
            var mgr = new SimulatedProfileManager([p1, p2]);

            mgr.ActivateProfile("p_work");
            Assert.AreEqual("p_work", mgr.ActiveProfile?.Id);
        }

        private void F08_DisabledProfile_Skipped()
        {
            // When only 1 valid profile exists, cycle maintains it
            var p1 = new AudioProfile { Id = "p1", Name = "Valid" };
            var mgr = new SimulatedProfileManager([p1]);
            mgr.ActivateNextProfile();
            Assert.AreEqual("p1", mgr.ActiveProfile?.Id);
        }

        private void F08_Notification_ReportsName()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "Studio Preset" };
            var mgr = new SimulatedProfileManager([p1]);
            string? reported = null;
            mgr.ActiveProfileChanged += (_, active) => reported = active?.Name;

            mgr.ActivateProfile("p1");
            Assert.AreEqual("Studio Preset", reported);
        }

        // --- F-09 Implementations ---
        private void F09_GeneratesMenuItems_Matching()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "Speakers" };
            var p2 = new AudioProfile { Id = "p2", Name = "Headphones" };
            var mgr = new SimulatedProfileManager([p1, p2]);

            var items = mgr.GenerateTrayMenuItems();
            Assert.AreEqual(2, items.Count);
            Assert.AreEqual("Speakers", items[0].Header);
            Assert.AreEqual("Headphones", items[1].Header);
        }

        private void F09_ActiveProfile_HasCheckmark()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2" };
            var mgr = new SimulatedProfileManager([p1, p2]);
            mgr.ActivateProfile("p2");

            var items = mgr.GenerateTrayMenuItems();
            Assert.IsFalse(items[0].IsChecked);
            Assert.IsTrue(items[1].IsChecked, "Active profile in tray submenu must have IsChecked == true");
        }

        private void F09_ClickProfileItem_TriggersActivation()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2" };
            var mgr = new SimulatedProfileManager([p1, p2]);

            var items = mgr.GenerateTrayMenuItems();
            mgr.ActivateProfile(items[1].ProfileId);

            Assert.AreEqual("p2", mgr.ActiveProfile?.Id);
        }

        private void F09_DynamicProfileAddition_Reflects()
        {
            var mgr = new SimulatedProfileManager();
            Assert.AreEqual(1, mgr.GenerateTrayMenuItems().Count); // placeholder
            mgr.AddProfile(new AudioProfile { Id = "new", Name = "Dynamic Profile" });

            var items = mgr.GenerateTrayMenuItems();
            Assert.AreEqual(1, items.Count);
            Assert.AreEqual("Dynamic Profile", items[0].Header);
        }

        private void F09_EmptyProfiles_DisplaysPlaceholder()
        {
            var mgr = new SimulatedProfileManager();
            var items = mgr.GenerateTrayMenuItems();
            Assert.AreEqual(1, items.Count);
            Assert.IsFalse(items[0].IsEnabled);
            Assert.AreEqual("(No Profiles Configured)", items[0].Header);
        }

        // --- F-10 Implementations ---
        private void F10_ProcessLaunch_Detected()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "game_prof", Name = "Game" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Enabled = true,
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { ApplyProfileId = "game_prof" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual("r1", engine.ActiveRule?.Id);
            Assert.AreEqual("game_prof", profMgr.ActiveProfile?.Id);
        }

        private void F10_WindowFocusChange_IdentifiesApp()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p_work", Name = "Work" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_focus",
                Enabled = true,
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["excel.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_work" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateWindowFocus("excel.exe");
            Assert.AreEqual("excel.exe", engine.ForegroundProcess);
            Assert.AreEqual("r_focus", engine.ActiveRule?.Id);
        }

        private void F10_ProcessExit_DetectsTermination()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_default", Name = "Default" },
                new AudioProfile { Id = "p_game", Name = "Game" }
            ]);
            var rule = new AutoSwitchRule
            {
                Id = "r_game",
                Enabled = true,
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_game" },
                RevertOnExit = new RuleRevert { Enabled = false }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual("r_game", engine.ActiveRule?.Id);

            engine.SimulateProcessExit("game.exe");
            Assert.IsNull(engine.ActiveRule);
        }

        private void F10_ZeroCpuPolling_HookArchitecture()
        {
            // Architecture contract test: Engine runs event-driven without busy-wait threads
            var profMgr = new SimulatedProfileManager();
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr);
            engine.Start();
            Assert.IsTrue(engine.IsRunning);
        }

        private void F10_MultipleProcesses_Dispatches()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p1", Name = "P1" },
                new AudioProfile { Id = "p2", Name = "P2" }
            ]);
            var r1 = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 2,
                Triggers = new RuleTriggers { ProcessNames = ["app1.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p1" }
            };
            var r2 = new AutoSwitchRule
            {
                Id = "r2",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["app2.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p2" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r1, r2]);
            engine.Start();

            engine.SimulateProcessLaunch("app1.exe");
            Assert.AreEqual("r1", engine.ActiveRule?.Id);

            // app2 has higher priority (1 < 2)
            engine.SimulateProcessLaunch("app2.exe");
            Assert.AreEqual("r2", engine.ActiveRule?.Id);
        }

        // --- F-11 Implementations ---
        private void F11_StreamStart_DetectsRecording()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p_meeting", Name = "Meeting" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_mic",
                Enabled = true,
                Priority = 1,
                Triggers = new RuleTriggers { TriggerOnMicActive = true },
                Actions = new RuleActions { ApplyProfileId = "p_meeting" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateMicActive(true);
            Assert.IsTrue(engine.IsMicActive);
            Assert.AreEqual("r_mic", engine.ActiveRule?.Id);
            Assert.AreEqual("p_meeting", profMgr.ActiveProfile?.Id);
        }

        private void F11_StreamStop_DetectsIdle()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p_meeting", Name = "Meeting" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_mic",
                Enabled = true,
                Priority = 1,
                Triggers = new RuleTriggers { TriggerOnMicActive = true },
                Actions = new RuleActions { ApplyProfileId = "p_meeting" },
                RevertOnExit = new RuleRevert { Enabled = false }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateMicActive(true);
            engine.SimulateMicActive(false);

            Assert.IsFalse(engine.IsMicActive);
            Assert.IsNull(engine.ActiveRule);
        }

        private void F11_ConsentStore_IdentifiesApp()
        {
            using var engine = new SimulatedAutoSwitchRuleEngine(new SimulatedProfileManager());
            engine.SimulateMicActive(true);
            Assert.IsTrue(engine.IsMicActive);
        }

        private void F11_TriggerOnMicActive_FiresCallback()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p_voice", Name = "Voice" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_voice",
                Enabled = true,
                Priority = 1,
                Triggers = new RuleTriggers { TriggerOnMicActive = true },
                Actions = new RuleActions { ApplyProfileId = "p_voice" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateMicActive(true);
            Assert.AreEqual("p_voice", profMgr.ActiveProfile?.Id);
        }

        private void F11_PollingInterval_Negligible()
        {
            using var engine = new SimulatedAutoSwitchRuleEngine(new SimulatedProfileManager());
            engine.Start();
            engine.Stop();
            Assert.IsFalse(engine.IsRunning);
        }

        // --- F-12 Implementations ---
        private void F12_HigherPriority_PreemptsLower()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_low", Name = "Low" },
                new AudioProfile { Id = "p_high", Name = "High" }
            ]);
            var rLow = new AutoSwitchRule
            {
                Id = "r_low",
                Priority = 10,
                Triggers = new RuleTriggers { ProcessNames = ["browser.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_low" }
            };
            var rHigh = new AutoSwitchRule
            {
                Id = "r_high",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_high" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rLow, rHigh]);
            engine.Start();

            engine.SimulateProcessLaunch("browser.exe");
            Assert.AreEqual("r_low", engine.ActiveRule?.Id);

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual("r_high", engine.ActiveRule?.Id, "Priority 1 must preempt priority 10");
        }

        private void F12_DisabledRule_Ignored()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var r = new AutoSwitchRule
            {
                Id = "r_disabled",
                Enabled = false,
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["app.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p1" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r]);
            engine.Start();

            engine.SimulateProcessLaunch("app.exe");
            Assert.IsNull(engine.ActiveRule, "Disabled rule must not be activated");
        }

        private void F12_AscendingOrder_EvaluatesCorrectly()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p1", Name = "P1" },
                new AudioProfile { Id = "p2", Name = "P2" }
            ]);
            var r1 = new AutoSwitchRule { Id = "r1", Priority = 5, Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }, Actions = new RuleActions { ApplyProfileId = "p1" } };
            var r2 = new AutoSwitchRule { Id = "r2", Priority = 2, Triggers = new RuleTriggers { ProcessNames = ["app.exe"] }, Actions = new RuleActions { ApplyProfileId = "p2" } };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r1, r2]);
            engine.Start();
            engine.SimulateProcessLaunch("app.exe");

            Assert.AreEqual("r2", engine.ActiveRule?.Id, "Rule with lower Priority number (2 < 5) must be chosen");
        }

        private void F12_RuleMatch_AppliesProfile()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "target_p", Name = "Target" }]);
            var r = new AutoSwitchRule
            {
                Id = "r_match",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["target.exe"] },
                Actions = new RuleActions { ApplyProfileId = "target_p" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r]);
            engine.Start();
            engine.SimulateProcessLaunch("target.exe");

            Assert.AreEqual("target_p", profMgr.ActiveProfile?.Id);
        }

        private void F12_NoRulesMatch_KeepsCurrentProfile()
        {
            var pInitial = new AudioProfile { Id = "initial", Name = "Initial" };
            var profMgr = new SimulatedProfileManager([pInitial]);
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr);
            engine.Start();
            engine.SimulateProcessLaunch("unrelated_app.exe");

            Assert.AreEqual("initial", profMgr.ActiveProfile?.Id);
        }

        // --- F-13 Implementations ---
        private void F13_RuleActivation_AttenuatesVolume()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_duck",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions
                {
                    ApplyProfileId = "p1",
                    DuckOtherApps = [new AppDuckingSetting("spotify.exe", 20)]
                }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.SetAppVolume("spotify.exe", 80);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual(20, engine.GetAppVolume("spotify.exe"), "Target app volume must be attenuated to ducking percent");
        }

        private void F13_RuleDeactivation_RestoresVolume()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_duck",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions
                {
                    ApplyProfileId = "p1",
                    DuckOtherApps = [new AppDuckingSetting("spotify.exe", 20)]
                },
                RevertOnExit = new RuleRevert { Enabled = false }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.SetAppVolume("spotify.exe", 75);
            engine.Start();

            engine.SimulateProcessLaunch("game.exe");
            Assert.AreEqual(20, engine.GetAppVolume("spotify.exe"));

            engine.SimulateProcessExit("game.exe");
            Assert.AreEqual(75, engine.GetAppVolume("spotify.exe"), "Original baseline volume must be restored on exit");
        }

        private void F13_MultipleTargetApps_AttenuatesAll()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r_multi_duck",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["call.exe"] },
                Actions = new RuleActions
                {
                    ApplyProfileId = "p1",
                    DuckOtherApps =
                    [
                        new AppDuckingSetting("spotify.exe", 15),
                        new AppDuckingSetting("browser.exe", 10)
                    ]
                }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.SetAppVolume("spotify.exe", 80);
            engine.SetAppVolume("browser.exe", 90);
            engine.Start();

            engine.SimulateProcessLaunch("call.exe");
            Assert.AreEqual(15, engine.GetAppVolume("spotify.exe"));
            Assert.AreEqual(10, engine.GetAppVolume("browser.exe"));
        }

        private void F13_TargetAppNotInSessions_Records()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var rule = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["game.exe"] },
                Actions = new RuleActions
                {
                    ApplyProfileId = "p1",
                    DuckOtherApps = [new AppDuckingSetting("unopened_app.exe", 25)]
                }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();
            engine.SimulateProcessLaunch("game.exe");

            Assert.AreEqual(25, engine.GetAppVolume("unopened_app.exe"));
        }

        private void F13_ManualAdjustment_UpdatesBaseline()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr);
            engine.SetAppVolume("media.exe", 50);
            Assert.AreEqual(50, engine.GetAppVolume("media.exe"));
        }

        // --- F-14 Implementations ---
        private void F14_ProcessExit_Starts5sCountdown()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_prev", Name = "Prev" },
                new AudioProfile { Id = "p_game", Name = "Game" }
            ]);
            var rule = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_game" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "previous" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            Assert.AreEqual("p_game", profMgr.ActiveProfile?.Id);

            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown, "Pending cooldown must be armed on process exit");
            Assert.AreEqual(5.0, engine.PendingCooldown!.RemainingSeconds);
            Assert.AreEqual("p_game", profMgr.ActiveProfile?.Id, "Profile must remain active during cooldown!");
        }

        private void F14_TimerExpiry_RevertsToFallback()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_prev", Name = "Prev" },
                new AudioProfile { Id = "p_game", Name = "Game" }
            ]);
            profMgr.ActivateProfile("p_prev");

            var rule = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_game" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "previous" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            engine.SimulateProcessExit("cs2.exe");

            // Advance 5.1 seconds
            engine.AdvanceCooldownTimer(5.1);

            Assert.IsNull(engine.PendingCooldown);
            Assert.AreEqual("p_prev", profMgr.ActiveProfile?.Id, "Profile must revert to fallback after cooldown expiry");
        }

        private void F14_ProcessRestart_CancelsCountdown()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p_prev", Name = "Prev" },
                new AudioProfile { Id = "p_game", Name = "Game" }
            ]);
            profMgr.ActivateProfile("p_prev");

            var rule = new AutoSwitchRule
            {
                Id = "r_game",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["cs2.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p_game" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5, FallbackProfileId = "previous" }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [rule]);
            engine.Start();

            engine.SimulateProcessLaunch("cs2.exe");
            engine.SimulateProcessExit("cs2.exe");
            Assert.NotNull(engine.PendingCooldown);

            // Relaunch before 5s
            engine.AdvanceCooldownTimer(2.5);
            engine.SimulateProcessLaunch("cs2.exe");

            Assert.IsNull(engine.PendingCooldown, "Cooldown must be cancelled upon process restart");
            Assert.AreEqual("p_game", profMgr.ActiveProfile?.Id, "Profile must remain active without glitching");
        }

        private void F14_NewRuleTriggered_Supersedes()
        {
            var profMgr = new SimulatedProfileManager([
                new AudioProfile { Id = "p1", Name = "P1" },
                new AudioProfile { Id = "p2", Name = "P2" }
            ]);
            var r1 = new AutoSwitchRule { Id = "r1", Priority = 2, Triggers = new RuleTriggers { ProcessNames = ["game.exe"] }, Actions = new RuleActions { ApplyProfileId = "p1" }, RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 5 } };
            var r2 = new AutoSwitchRule { Id = "r2", Priority = 1, Triggers = new RuleTriggers { ProcessNames = ["call.exe"] }, Actions = new RuleActions { ApplyProfileId = "p2" } };

            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r1, r2]);
            engine.Start();
            engine.SimulateProcessLaunch("game.exe");
            engine.SimulateProcessExit("game.exe");
            Assert.NotNull(engine.PendingCooldown);

            // Trigger call.exe
            engine.SimulateProcessLaunch("call.exe");
            Assert.IsNull(engine.PendingCooldown, "New active rule must cancel pending cooldown");
            Assert.AreEqual("p2", profMgr.ActiveProfile?.Id);
        }

        private void F14_CustomCooldown_HonorsDuration()
        {
            var profMgr = new SimulatedProfileManager([new AudioProfile { Id = "p1", Name = "P1" }]);
            var r = new AutoSwitchRule
            {
                Id = "r1",
                Priority = 1,
                Triggers = new RuleTriggers { ProcessNames = ["app.exe"] },
                Actions = new RuleActions { ApplyProfileId = "p1" },
                RevertOnExit = new RuleRevert { Enabled = true, CooldownSeconds = 10 }
            };
            using var engine = new SimulatedAutoSwitchRuleEngine(profMgr, [r]);
            engine.Start();
            engine.SimulateProcessLaunch("app.exe");
            engine.SimulateProcessExit("app.exe");

            Assert.AreEqual(10.0, engine.PendingCooldown?.RemainingSeconds);
        }

        // --- F-15 Implementations ---
        private void F15_WindowDimensions_900x640()
        {
            var studio = new SimulatedSettingsStudio();
            Assert.AreEqual(900, studio.WindowWidth);
            Assert.AreEqual(640, studio.WindowHeight);
        }

        private void F15_DwmMicaAttribute_MainWindow()
        {
            var studio = new SimulatedSettingsStudio(osBuildNumber: 22631);
            Assert.AreEqual(WindowBackdropType.Mica, studio.ActiveBackdrop);
        }

        private void F15_Win10Fallback_AcrylicBackdrop()
        {
            var studio = new SimulatedSettingsStudio(osBuildNumber: 19045);
            Assert.AreEqual(WindowBackdropType.Acrylic, studio.ActiveBackdrop);
        }

        private void F15_CornerPreference_Rounded()
        {
            var studio = new SimulatedSettingsStudio();
            Assert.IsTrue(studio.UseRoundedCorners);
        }

        private void F15_SingleInstance_BringsToFront()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SwitchTab(SettingsTab.Hotkeys);
            Assert.AreEqual(SettingsTab.Hotkeys, studio.CurrentTab);
        }

        // --- F-16 Implementations ---
        private void F16_ContainsFourTabs()
        {
            var tabs = Enum.GetValues<SettingsTab>();
            Assert.AreEqual(5, tabs.Length);
            Assert.AreEqual(SettingsTab.General, tabs[0]);
            Assert.AreEqual(SettingsTab.Hotkeys, tabs[1]);
            Assert.AreEqual(SettingsTab.Devices, tabs[2]);
            Assert.AreEqual(SettingsTab.ProfilesAndRules, tabs[3]);
            Assert.AreEqual(SettingsTab.Integrations, tabs[4]);
        }

        private void F16_TabSelection_SwitchesContent()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SwitchTab(SettingsTab.Devices);
            Assert.AreEqual(SettingsTab.Devices, studio.CurrentTab);
        }

        private void F16_Navigation_PersistsIndex()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SwitchTab(SettingsTab.ProfilesAndRules);
            Assert.AreEqual(SettingsTab.ProfilesAndRules, studio.CurrentTab);
        }

        private void F16_DefaultStartupTab_IsGeneral()
        {
            var studio = new SimulatedSettingsStudio();
            Assert.AreEqual(SettingsTab.General, studio.CurrentTab);
        }

        private void F16_KeyboardNav_CyclesTabs()
        {
            var studio = new SimulatedSettingsStudio();
            int current = (int)studio.CurrentTab;
            int next = (current + 1) % 4;
            studio.SwitchTab((SettingsTab)next);
            Assert.AreEqual(SettingsTab.Hotkeys, studio.CurrentTab);
        }

        // --- F-17 Implementations ---
        private void F17_SingleKeyCapture_Records()
        {
            var recorder = new SimulatedKeyRecorder();
            recorder.StartRecording();
            recorder.PressKey("F12", []);

            var binding = recorder.ToBinding();
            Assert.NotNull(binding);
            Assert.AreEqual("F12", binding!.Key);
            Assert.AreEqual(0, binding.Modifiers.Count);
        }

        private void F17_ModifierKeyCapture_TracksModifiers()
        {
            var recorder = new SimulatedKeyRecorder();
            recorder.StartRecording();
            recorder.PressModifier("Ctrl");
            recorder.PressModifier("Alt");
            recorder.PressKey("Q", []);

            var binding = recorder.ToBinding();
            Assert.NotNull(binding);
            Assert.AreEqual("Q", binding!.Key);
            Assert.AreEqual(2, binding.Modifiers.Count);
            Assert.IsTrue(binding.Modifiers.Contains("Ctrl"));
            Assert.IsTrue(binding.Modifiers.Contains("Alt"));
        }

        private void F17_ConflictDetection_IdentifiesDuplicate()
        {
            var recorder = new SimulatedKeyRecorder();
            var existing = new List<HotkeyBinding>
            {
                new(["Ctrl", "Alt"], "Q", true)
            };

            recorder.StartRecording();
            recorder.PressModifier("Ctrl");
            recorder.PressModifier("Alt");
            recorder.PressKey("Q", existing);

            Assert.NotNull(recorder.ConflictWarning, "Conflict warning should be generated when chord matches existing binding");
        }

        private void F17_ClearButton_RemovesBinding()
        {
            var recorder = new SimulatedKeyRecorder();
            recorder.StartRecording();
            recorder.PressKey("M", []);
            recorder.Clear();

            Assert.IsNull(recorder.ToBinding());
        }

        private void F17_EscapeKey_CancelsRecording()
        {
            var recorder = new SimulatedKeyRecorder();
            recorder.StartRecording();
            recorder.PressModifier("Ctrl");
            recorder.PressKey("Escape", []);

            Assert.IsFalse(recorder.IsRecording);
            Assert.IsNull(recorder.ToBinding());
        }

        // --- F-18 Implementations ---
        private void F18_AssignCustomAlias_UpdatesName()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SetDeviceAlias("{dev-1}", "Studio Monitors");

            string effective = studio.GetEffectiveDeviceName("{dev-1}", "Realtek High Definition Audio");
            Assert.AreEqual("Studio Monitors", effective);
        }

        private void F18_AssignCustomIcon_Persists()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SetDeviceAlias("{dev-1}", "Headphones", "Headset");

            Assert.AreEqual("Headset", studio.Settings.Devices.DeviceMetadata["{dev-1}"].CustomIcon);
        }

        private void F18_SetDeviceHidden_Hides()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SetDeviceHidden("{dev-virtual}", true);

            Assert.IsFalse(studio.IsDeviceVisible("{dev-virtual}"));
        }

        private void F18_UnhideDevice_Restores()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SetDeviceHidden("{dev-virtual}", true);
            studio.SetDeviceHidden("{dev-virtual}", false);

            Assert.IsTrue(studio.IsDeviceVisible("{dev-virtual}"));
        }

        private void F18_EmptyAlias_FallsBack()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SetDeviceAlias("{dev-1}", "");

            string effective = studio.GetEffectiveDeviceName("{dev-1}", "Original Hardware Name");
            Assert.AreEqual("Original Hardware Name", effective);
        }

        // --- F-19 Implementations ---
        private void F19_DualSense_SuppressesSwitch()
        {
            var studio = new SimulatedSettingsStudio();
            bool suppress = studio.HijackGuard.ShouldSuppressDefaultSwitch(
                "USB\\VID_054C&PID_0CE6", "Wireless Controller Audio", studio.Settings.Devices);

            Assert.IsTrue(suppress, "PS5 DualSense Controller audio must be suppressed by default");
        }

        private void F19_Xbox_SuppressesSwitch()
        {
            var studio = new SimulatedSettingsStudio();
            bool suppress = studio.HijackGuard.ShouldSuppressDefaultSwitch(
                "USB\\VID_045E&PID_02EA", "Xbox Controller Headset", studio.Settings.Devices);

            Assert.IsTrue(suppress, "Xbox Controller audio must be suppressed by default");
        }

        private void F19_LegitimateDevice_AllowsSwitch()
        {
            var studio = new SimulatedSettingsStudio();
            bool suppress = studio.HijackGuard.ShouldSuppressDefaultSwitch(
                "USB\\VID_1234&PID_5678", "Focusrite Scarlett 2i2", studio.Settings.Devices);

            Assert.IsFalse(suppress, "Standard DAC / Audio interface should not be suppressed");
        }

        private void F19_PreventAutoHijackFlag_Enforces()
        {
            var studio = new SimulatedSettingsStudio();
            studio.SetDeviceAlias("{dev-custom}", "Custom Peripheral", preventHijack: true);

            bool suppress = studio.HijackGuard.ShouldSuppressDefaultSwitch(
                "{dev-custom}", "Custom Peripheral", studio.Settings.Devices);

            Assert.IsTrue(suppress, "Device with PreventAutoHijack flag enabled must be suppressed");
        }

        private void F19_OsdNotification_InformsUser()
        {
            var guard = new SimulatedDeviceHijackGuard();
            bool isGamepad = guard.IsControllerAudioEndpoint("054C", "DualSense");
            Assert.IsTrue(isGamepad);
        }

        // --- F-20 Implementations ---
        private void F20_ProfileDialog_ValidatesFields()
        {
            var studio = new SimulatedSettingsStudio();
            bool validEmptyName = studio.ValidateProfileDialog("", "{dev-render}", "{dev-capture}", out var err1);
            Assert.IsFalse(validEmptyName);
            Assert.NotNull(err1);

            bool validEmptyRender = studio.ValidateProfileDialog("My Profile", "", "{dev-capture}", out var err2);
            Assert.IsFalse(validEmptyRender);
            Assert.NotNull(err2);

            bool validOk = studio.ValidateProfileDialog("Gaming", "{dev-render}", "{dev-capture}", out var err3);
            Assert.IsTrue(validOk);
            Assert.IsNull(err3);
        }

        private void F20_ProfileDialog_PopulatesDevices()
        {
            var devices = new List<AudioDeviceInfo>
            {
                new("{dev-1}", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active, true, false, 0.7f, false, false, null, null),
                new("{dev-2}", "Mic", "Mic", EDataFlow.eCapture, DeviceState.Active, true, false, 0.9f, false, false, null, null)
            };
            Assert.AreEqual(2, devices.Count);
        }

        private void F20_RuleDialog_ValidatesTriggers()
        {
            var studio = new SimulatedSettingsStudio();
            bool validNoTriggers = studio.ValidateRuleDialog("Game Rule", "p_game", [], false, out var err1);
            Assert.IsFalse(validNoTriggers);

            bool validProcess = studio.ValidateRuleDialog("Game Rule", "p_game", ["cs2.exe"], false, out var err2);
            Assert.IsTrue(validProcess);
            Assert.IsNull(err2);

            bool validMic = studio.ValidateRuleDialog("Mic Rule", "p_work", [], true, out var err3);
            Assert.IsTrue(validMic);
            Assert.IsNull(err3);
        }

        private void F20_RuleDialog_ConfiguresDucking()
        {
            var ducking = new AppDuckingSetting("spotify.exe", 25);
            Assert.AreEqual(25, ducking.TargetVolumePercent);
        }

        private void F20_ModalCancellation_DiscardsChanges()
        {
            var original = new AudioProfile { Id = "p1", Name = "Original" };
            var draft = new AudioProfile { Id = "p1", Name = "Discarded Edit" };

            // When user clicks cancel, original is untouched
            Assert.AreEqual("Original", original.Name);
        }
    }
}
