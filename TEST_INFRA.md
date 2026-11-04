# Quick Audio Switcher — Phase 2 Test Infrastructure Specification (TEST_INFRA.md)

## 1. Overview & Test Philosophy

Quick Audio Switcher (QAS) is a low-latency Windows audio utility built on .NET 8, C# 12, WPF, and Windows Core Audio / Undocumented COM APIs. 

The Phase 2 testing framework is designed around an **Opaque-Box, Requirement-Driven Methodology**. Testing treats system boundaries as black boxes and verifies behavior against documented functional specifications (`docs/specs/01_prd_functional_specs.md`, `02_architecture_core_engine.md`, `03_ui_ux_design_specs.md`, `04_data_model_and_persistence.md`, and `06_roadmap_and_qa_matrix.md`) and the Phase 2 user requirements in `ORIGINAL_REQUEST.md`.

### Core Methodologies:
1. **Category-Partition Method (TSL)**: Decomposes functional inputs into equivalence classes, environmental conditions, and error partitions.
2. **Boundary Value Analysis (BVA)**: Probes exact boundaries (min, min+1, nominal, max-1, max, beyond) for audio volumes, priority indexes, timer intervals, process IDs, and string lengths.
3. **Pairwise (Combinatorial) Testing**: Exercises orthogonal parameter combinations across features to surface latent cross-feature interactions and race conditions.
4. **Workload & Real-World Application Testing**: Simulates realistic multi-application workflows (Gaming, Zoom calls, Dual-device routing, USB controller hot-plug, Settings customization).

---

## 2. Feature Inventory & Coverage Mapping (20 Features)

| Feature # | Feature Name | Tier 1 (Functional) | Tier 2 (Boundary/Edge) | Primary Specification |
|---|---|---|---|---|
| **F-01** | `IAudioPolicyConfigFactory` COM Interop | 5 tests | 5 tests | SPEC-02 §3.2 |
| **F-02** | Multi-Version Windows Detection | 5 tests | 5 tests | SPEC-02 §3.2, Fix F-02 |
| **F-03** | Process Aggregation Provider | 5 tests | 5 tests | SPEC-01 §2.1, SPEC-02 §3.3 |
| **F-04** | Clear Application Routing | 5 tests | 5 tests | SPEC-02 §3.2 |
| **F-05** | Per-App Memory Cache (FT-01) | 5 tests | 5 tests | SPEC-01 §3.1, SPEC-04 §2 |
| **F-06** | Audio Profile Schema & CRUD | 5 tests | 5 tests | SPEC-04 §2, SPEC-01 §2.3 |
| **F-07** | Profile Activation Pipeline (<200ms) | 5 tests | 5 tests | ORIGINAL_REQUEST, SPEC-06 QA-04 |
| **F-08** | Global Hotkey Profile Cycle | 5 tests | 5 tests | SPEC-01 §2.3, SPEC-03 §2.2 |
| **F-09** | Tray Context Menu Submenu | 5 tests | 5 tests | SPEC-01 §2.3, ORIGINAL_REQUEST |
| **F-10** | Process Trigger Watcher (Zero-CPU) | 5 tests | 5 tests | SPEC-02 §5.1, Fix F-04 |
| **F-11** | Microphone Active Watcher | 5 tests | 5 tests | SPEC-02 §5.2, Fix F-05 |
| **F-12** | Priority-Based Rule Evaluation | 5 tests | 5 tests | SPEC-04 §2 |
| **F-13** | App Audio Ducking (FT-02) | 5 tests | 5 tests | SPEC-01 §3.2, SPEC-04 §2 |
| **F-14** | Cooldown Revert Filter (Fix F-09) | 5 tests | 5 tests | SPEC-01 §2.3, SPEC-06 QA-04 |
| **F-15** | DWM Mica Settings Window | 5 tests | 5 tests | SPEC-03 §1.1, §2.3 |
| **F-16** | 4-Tab Navigation View | 5 tests | 5 tests | SPEC-03 §2.3, ORIGINAL_REQUEST |
| **F-17** | Interactive Key Recorder | 5 tests | 5 tests | ORIGINAL_REQUEST, SPEC-03 §2.3 |
| **F-18** | Device Alias & Hiding Manager | 5 tests | 5 tests | SPEC-01 §2.1, SPEC-04 §2 |
| **F-19** | Device Hijack Guard (Fix F-08) | 5 tests | 5 tests | SPEC-06 EC-2, SPEC-04 §2 |
| **F-20** | Profile & Rule CRUD Dialogs | 5 tests | 5 tests | SPEC-03 §2.3 |

**Subtotal Tier 1**: 20 features × 5 tests = **100 tests**  
**Subtotal Tier 2**: 20 features × 5 tests = **100 tests**  
**Subtotal Tier 3 (Pairwise Cross-Feature)**: **15 tests**  
**Subtotal Tier 4 (Real-World Scenarios)**: **10 tests**  
**Total Phase 2 E2E Tests**: **225 tests** (Exceeds minimum threshold >= 220 tests)

---

## 3. Tier Architecture & Execution Hierarchy

The test execution hierarchy is divided into 4 tiers:

```
[Tier 1: Feature Coverage] — 100 Tests
  └── Verifies happy-path functional contracts for all 20 features.
[Tier 2: Boundary & Edge Stress] — 100 Tests
  └── Validates BVA limits, invalid arguments, corrupt files, exceptions, and timeouts.
[Tier 3: Pairwise Combinations] — 15 Tests
  └── Tests pairwise feature interactions (e.g., Profile switch during Ducking, Hijack guard during Cooldown).
[Tier 4: Real-World Workload Scenarios] — 10 Tests
  └── Simulates realistic multi-application flows (Spotify/Chrome dual route, CS2 game launch, Zoom meeting).
```

### Execution Commands:
- **Full Suite**: `dotnet run --project src/QuickAudioSwitcher.Tests/QuickAudioSwitcher.Tests.csproj`
- **Filter by Tier**: `dotnet run --project src/QuickAudioSwitcher.Tests/QuickAudioSwitcher.Tests.csproj --tier 1`
- **Filter by Name**: `dotnet run --project src/QuickAudioSwitcher.Tests/QuickAudioSwitcher.Tests.csproj --filter F07_ProfileActivation`

---

## 4. Test Case Catalog Details

### Tier 1: Functional Contract Coverage (100 Tests)
- **F-01 (IAudioPolicyConfigFactory Interop)**:
  1. `F01_PolicyConfig_SetPersistedDefaultEndpoint_ValidProcess_ReturnsSuccess`
  2. `F01_PolicyConfig_ClearPersistedDefaultEndpoint_RestoresDefault`
  3. `F01_PolicyConfig_GetPersistedDefaultEndpoint_ReturnsAssignedEndpoint`
  4. `F01_PolicyConfig_RoleSupport_ConsoleMultimediaCommunications`
  5. `F01_PolicyConfig_Disposal_ReleasesComResourcesCleanly`
- **F-02 (Multi-Version Windows Detection)**:
  1. `F02_MultiVersion_DetectWin10_1803_To_21H1_ResolvesCorrectIid`
  2. `F02_MultiVersion_DetectWin10_21H2_To_Win11_22621_ResolvesCorrectIid`
  3. `F02_MultiVersion_DetectWin11_22631Plus_ResolvesCorrectIid`
  4. `F02_MultiVersion_UnsupportedBuild_DegradesGracefullyWithoutCrashing`
  5. `F02_MultiVersion_RuntimeBuildQuery_ReturnsCurrentEnvironmentState`
- **F-03 (Process Aggregation Provider)**:
  1. `F03_ProcessAggregation_SingleWorker_ResolvesToMainProcess`
  2. `F03_ProcessAggregation_MultipleChildWorkers_AggregatedUnderSameName`
  3. `F03_ProcessAggregation_ParentWindowFocus_RoutesAllWorkerPids`
  4. `F03_ProcessAggregation_DirectPidLookup_FindsAssociatedGroup`
  5. `F03_ProcessAggregation_DynamicProcessSpawn_AutomaticallyIncludedInRouting`
- **F-04 (Clear Application Routing)**:
  1. `F04_ClearRouting_UnrouteProcessByName_ClearsAssignedEndpoint`
  2. `F04_ClearRouting_UnrouteProcessById_ClearsEndpointForSpecificPid`
  3. `F04_ClearRouting_UnroutedApp_ImmediatelyFallsBackToSystemDefault`
  4. `F04_ClearRouting_UnrouteNonExistentApp_HandledSilentlyWithoutError`
  5. `F04_ClearRouting_ClearAllRoutings_ResetsEntireRoutingTable`
- **F-05 (Per-App Memory Cache FT-01)**:
  1. `F05_PerAppMemory_StoreProcessPreference_PersistsDeviceAndVolume`
  2. `F05_PerAppMemory_RecallProcessPreference_LoadsExactValues`
  3. `F05_PerAppMemory_UpdateExistingProcess_OverwritesCleanly`
  4. `F05_PerAppMemory_SerializationToSettingsJson_PreservesStructure`
  5. `F05_PerAppMemory_UnknownProcessQuery_ReturnsNull`
- **F-06 (Audio Profile Schema & CRUD)**:
  1. `F06_ProfileSchema_CreateNewProfile_AssignsUniqueIdAndProperties`
  2. `F06_ProfileSchema_ReadProfileById_ReturnsPopulatedInstance`
  3. `F06_ProfileSchema_UpdateProfile_ModifiesExistingEntry`
  4. `F06_ProfileSchema_DeleteProfile_RemovesFromCollection`
  5. `F06_ProfileSchema_ListProfiles_ReturnsAllRegisteredProfiles`
- **F-07 (Profile Activation Pipeline)**:
  1. `F07_ProfileActivation_SwitchProfile_AppliesRenderAndCaptureEndpoints`
  2. `F07_ProfileActivation_SwitchProfile_SetsMasterVolumes`
  3. `F07_ProfileActivation_SwitchProfile_UnmutesMicrophoneWhenRequested`
  4. `F07_ProfileActivation_ExecutionTime_MeetsUnder200msThreshold`
  5. `F07_ProfileActivation_ActiveProfileChangedEvent_FiresWithNewProfile`
- **F-08 (Global Hotkey Profile Cycle)**:
  1. `F08_HotkeyCycle_CycleNextProfile_AdvancesToNextInList`
  2. `F08_HotkeyCycle_CycleAtEndOfList_WrapsAroundToFirstProfile`
  3. `F08_HotkeyCycle_DirectHotkeyTrigger_ActivatesBoundProfile`
  4. `F08_HotkeyCycle_DisabledProfile_SkippedInCycleSequence`
  5. `F08_HotkeyCycle_NotificationFired_ReportsNewProfileName`
- **F-09 (Tray Context Menu Submenu)**:
  1. `F09_TraySubmenu_GeneratesProfileMenuItems_MatchingRegisteredProfiles`
  2. `F09_TraySubmenu_ActiveProfile_HasVisibleCheckmark`
  3. `F09_TraySubmenu_ClickProfileItem_TriggersProfileActivation`
  4. `F09_TraySubmenu_DynamicProfileAddition_ReflectsInMenu`
  5. `F09_TraySubmenu_EmptyProfilesList_DisplaysPlaceholderItem`
- **F-10 (Process Trigger Watcher)**:
  1. `F10_ProcessTrigger_ProcessLaunch_DetectedEventDriven`
  2. `F10_ProcessTrigger_WindowFocusChange_IdentifiesForegroundExecutable`
  3. `F10_ProcessTrigger_ProcessExit_DetectsTerminationEvent`
  4. `F10_ProcessTrigger_ZeroCpuPolling_ReliesOnWinEventHooks`
  5. `F10_ProcessTrigger_MultipleMonitoredProcesses_DispatchesEventsIndependently`
- **F-11 (Microphone Active Watcher)**:
  1. `F11_MicWatcher_StreamStart_DetectsActiveRecordingSession`
  2. `F11_MicWatcher_StreamStop_DetectsIdleRecordingSession`
  3. `F11_MicWatcher_ConsentStoreRegistryChange_IdentifiesAppAccessingMic`
  4. `F11_MicWatcher_TriggerOnMicActive_FiresRegisteredCallbacks`
  5. `F11_MicWatcher_PollingInterval_MaintainsNegligibleResourceUsage`
- **F-12 (Priority-Based Rule Evaluation)**:
  1. `F12_PriorityRules_HigherPriorityRule_PreemptsLowerPriorityRule`
  2. `F12_PriorityRules_DisabledRule_IgnoredDuringEvaluation`
  3. `F12_PriorityRules_AscendingOrderSorting_EvaluatesRulePriorityCorrectly`
  4. `F12_PriorityRules_RuleMatch_AppliesSpecifiedProfile`
  5. `F12_PriorityRules_NoRulesMatch_KeepsCurrentProfile`
- **F-13 (App Audio Ducking FT-02)**:
  1. `F13_AppDucking_RuleActivation_AttenuatesBackgroundAppVolume`
  2. `F13_AppDucking_RuleDeactivation_RestoresOriginalVolumeLevels`
  3. `F13_AppDucking_MultipleTargetApps_AttenuatesAllConfiguredApps`
  4. `F13_AppDucking_TargetAppNotInActiveSessions_RecordsPendingDucking`
  5. `F13_AppDucking_ManualUserVolumeAdjustmentDuringDucking_UpdatesBaseline`
- **F-14 (Cooldown Revert Filter Fix F-09)**:
  1. `F14_CooldownFilter_ProcessExit_Starts5SecondCountdown`
  2. `F14_CooldownFilter_TimerExpiry_RevertsToFallbackProfile`
  3. `F14_CooldownFilter_ProcessRestartBeforeExpiry_CancelsCountdown`
  4. `F14_CooldownFilter_NewRuleTriggeredDuringCooldown_SupersedesCooldown`
  5. `F14_CooldownFilter_CustomCooldownSeconds_HonorsConfiguredDuration`
- **F-15 (DWM Mica Settings Window)**:
  1. `F15_MicaWindow_WindowDimensions_DefaultsTo900x640`
  2. `F15_MicaWindow_DwmMicaAttribute_AppliesDwmsbtMainWindow`
  3. `F15_MicaWindow_Win10Fallback_AppliesAcrylicOrSolidBackdrop`
  4. `F15_MicaWindow_WindowCornerPreference_RequestsRoundedCorners`
  5. `F15_MicaWindow_SingleInstanceShow_BringsExistingWindowToFront`
- **F-16 (4-Tab Navigation View)**:
  1. `F16_TabView_ContainsFourTabs_GeneralHotkeysDevicesProfiles`
  2. `F16_TabView_TabSelection_SwitchesActiveContentViewModel`
  3. `F16_TabView_NavigationPersistsSelectedTabIndex`
  4. `F16_TabView_DefaultStartupTab_IsGeneralTab`
  5. `F16_TabView_KeyboardNavigation_CyclesBetweenTabsViaArrowKeys`
- **F-17 (Interactive Key Recorder)**:
  1. `F17_KeyRecorder_SingleKeyCapture_RecordsKey`
  2. `F17_KeyRecorder_ModifierKeyCapture_TracksCtrlAltShiftWin`
  3. `F17_KeyRecorder_ConflictDetection_IdentifiesDuplicateHotkeyBinding`
  4. `F17_KeyRecorder_ClearButton_RemovesAssignedBinding`
  5. `F17_KeyRecorder_EscapeKey_CancelsRecordingWithoutChangingBinding`
- **F-18 (Device Alias & Hiding Manager)**:
  1. `F18_DeviceAlias_AssignCustomAlias_UpdatesDisplayName`
  2. `F18_DeviceAlias_AssignCustomIcon_PersistsIconIdentifier`
  3. `F18_DeviceAlias_SetDeviceHidden_HidesDeviceFromTrayAndFlyout`
  4. `F18_DeviceAlias_UnhideDevice_RestoresVisibility`
  5. `F18_DeviceAlias_EmptyAlias_FallsBackToHardwareName`
- **F-19 (Device Hijack Guard Fix F-08)**:
  1. `F19_HijackGuard_DualSenseControllerConnect_SuppressesDefaultAudioSwitch`
  2. `F19_HijackGuard_XboxControllerConnect_SuppressesDefaultAudioSwitch`
  3. `F19_HijackGuard_LegitimateAudioDeviceConnect_AllowsDefaultAudioSwitch`
  4. `F19_HijackGuard_PreventAutoHijackFlag_EnforcesProtectionPerDevice`
  5. `F19_HijackGuard_OsdNotification_InformsUserOfSuppressedSwitch`
- **F-20 (Profile & Rule CRUD Dialogs)**:
  1. `F20_Dialogs_ProfileDialog_ValidatesRequiredFields`
  2. `F20_Dialogs_ProfileDialog_PopulatesDeviceSelectorsWithActiveEndpoints`
  3. `F20_Dialogs_RuleDialog_ValidatesProcessNameOrMicTrigger`
  4. `F20_Dialogs_RuleDialog_ConfiguresDuckingPercentageSlider`
  5. `F20_Dialogs_ModalCancellation_DiscardsUnsavedModifications`

### Tier 2: Boundary Value Analysis & Edge Stress (100 Tests)
- 5 tests per feature covering:
  - Boundary volume scaling (0%, 1%, 99%, 100%, -5%, 120%, NaN)
  - Boundary cooldown timings (0s, 1s, 5s, 60s, negative values)
  - Boundary rule priorities (0, 1, 999, int.MaxValue, negative)
  - String boundaries (empty names, null paths, 260-char path limits, Unicode process names)
  - Concurrent mutations, process death during RPC calls, missing devices in profiles, and atomic JSON recovery.

### Tier 3: Pairwise Cross-Feature Interactions (15 Tests)
- P01: Profile activation during pending Rule Cooldown.
- P02: Process Ducking when target app has custom Per-App Routing.
- P03: Device Hijack Guard triggers while Profile is switching.
- P04: Key Recorder captures hotkey already assigned to Profile cycling.
- P05: Process Aggregation when child process exits before parent.
- P06: Dynamic Tray menu updates immediately when Profile deleted in Settings.
- P07: Multi-version COM fallback when per-app memory has invalid device ID.
- P08: Microphone Active Rule triggers while game process rule is active (priority conflict).
- P09: Device alias renaming reflects simultaneously in Profile Editor and Device Manager.
- P10: Clear routing when target process is already unmapped.
- P11: Ducking restoration when background app crashes while ducked.
- P12: Cooldown timer cancelled when rule is disabled mid-countdown.
- P13: Settings atomic save during active rule evaluation.
- P14: Mica backdrop fallback on Windows 10 without breaking Tab navigation.
- P15: Rapid hotkey cycling while Auto-Switch engine evaluates process triggers.

### Tier 4: Real-World Workload Scenarios (10 Tests)
- S01: Dual App Routing (Spotify to External Speakers, Chrome to Wireless Headset).
- S02: Competitive Gaming Workflow (`cs2.exe` opens -> Gaming Profile -> Latency < 200ms -> Mic unmute).
- S03: Game Crash & Relaunch with Cooldown (5s cooldown prevents audio flapping during crash recovery).
- S04: Work & Zoom Conference Call (Mic active detected -> Zoom profile -> Media apps ducked to 20% -> Call ends -> Restore).
- S05: PlayStation DualSense Controller Guard (Plugging in controller does not hijack default audio endpoint).
- S06: Full Settings Studio Workflow (Modify General, Hotkeys, Device Aliases, Profiles & Rules -> Atomic Save -> Reload).
- S07: Key Recorder Hotkey Conflict Detection and Interactive Rebinding.
- S08: Rapid Profile Cycling via Hotkey (`Ctrl+Alt+Q` 20 iterations under load).
- S09: Multi-Worker Browser Process Aggregation with Dynamic Audio Ducking.
- S10: Device Disconnection with Active Per-App Route & Graceful Fallback.

---

## 5. Pass / Fail Acceptance Criteria
1. **Compilation**: Solution builds cleanly with 0 Errors and 0 Warnings.
2. **Execution**: 100% of tests pass across Tier 1 (100 tests), Tier 2 (100 tests), Tier 3 (15 tests), and Tier 4 (10 tests) (total >= 220 tests).
3. **Execution Latency**: Full E2E suite completes within reasonable automated test time (< 15 seconds).
4. **Clean Handoff**: `TEST_READY.md` generated at workspace root upon verification.
