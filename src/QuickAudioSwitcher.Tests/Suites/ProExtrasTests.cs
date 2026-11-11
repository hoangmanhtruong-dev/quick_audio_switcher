using System;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Tests.Suites
{
    /// <summary>v3.1 Pro extras: pause media when the output disappears, microphone level lock, Dynamic Island settings.</summary>
    public class ProExtrasTests : ITestSuite
    {
        public string Name => "ProExtrasTests";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_P31_Defaults_ExtrasAreSafe", Test_Defaults);
            registry.Add("Test_P31_ViewModel_WritesThroughAndClamps", Test_ViewModel);
            registry.Add("Test_P31_Pause_DefaultOutputRemoved_PausesOnce", Test_Pause_Removed);
            registry.Add("Test_P31_Pause_OtherDeviceOrManualSwitch_DoesNothing", Test_Pause_NotRemoved);
            registry.Add("Test_P31_Pause_FreeUsersAndSettingOff_DoNothing", Test_Pause_Gated);
            registry.Add("Test_P31_MicLock_PutsLevelBack", Test_MicLock_Corrects);
            registry.Add("Test_P31_MicLock_OnlyDefaultMicAndOnlyWhenAllowed", Test_MicLock_Scope);
            registry.Add("Test_P31_MicLock_BacksOffWhenSomethingFightsIt", Test_MicLock_BackOff);
            registry.Add("Test_P31_MicLock_DoesNotChaseAMicThatSnapsToSteps", Test_MicLock_StepSnapping);
            registry.Add("Test_P32_VolumeMemory_LouderReconnect_IsLoweredNeverRaised", Test_VolMem_Restore);
            registry.Add("Test_P32_VolumeMemory_WaitsForNoticeProAndSetting", Test_VolMem_Gated);
            registry.Add("Test_P32_VolumeMemory_RemembersPassivelyAndSkipsMics", Test_VolMem_Remembers);
            registry.Add("Test_P32_Limiter_ClampsAboveCap_OnlyLimitedDevices", Test_Limiter_Clamps);
            registry.Add("Test_P32_Limiter_EnforcesOnStart_FreeUsersExempt", Test_Limiter_StartAndGate);
            registry.Add("Test_P32_Flyout_SliderEndsAtDeviceLimit", Test_Flyout_MaxPercent);
            registry.Add("Test_P32_NowPlaying_PositionExtrapolatesAndClamps", Test_NowPlaying_Position);
            registry.Add("Test_P32_Island_MicInUseIsOnByDefault", Test_Island_Defaults);
            registry.Add("Test_P33_DeviceCycler_VisitsEveryDeviceAndWraps", Test_Cycler);
            registry.Add("Test_P33_TrayAction_UnknownFallsBackToCycleOutput", Test_TrayAction);
            registry.Add("Test_P33_Pin_ExternalChangeIsUndone_AppChoiceIsRespected", Test_Pin_Revert);
            registry.Add("Test_P33_Pin_PinnedDeviceAppearingBecomesDefault", Test_Pin_Appears);
            registry.Add("Test_P33_Pin_GatedAndIgnoresMics", Test_Pin_Gated);
            registry.Add("Test_P33_Pin_BacksOffWhenSomethingKeepsFightingIt", Test_Pin_BackOff);
            registry.Add("Test_P33_AppIcon_ReadsTheIconOfARunningProcess", Test_AppIcon);
            registry.Add("Test_P33_SettingsViewModel_PinIsExclusive_TrayActionRoundTrips", Test_Settings_Pin);
            registry.Add("Test_P40_PeakMonitoring_IsReferenceCounted", Test_Peak_RefCount);
            registry.Add("Test_P40_Ducking_SurvivesTheFlyoutClosing", Test_Peak_DuckingSurvivesFlyout);
            registry.Add("Test_P40_Flyout_BorrowsPeakMeasuringOncePerShow", Test_Peak_FlyoutIdempotent);
            registry.Add("Test_P40_Perf_MicWatcherPollCost", Test_Perf_MicWatcher);
            registry.Add("Test_P40_DuckingLifecycle_RunsOnlyWhileEnabledAndPro", Test_DuckingLifecycle);
            registry.Add("Test_P40_MemoryTrimmer_WaitsWhileBusyThenTrimsOnce", Test_Trimmer);
            registry.Add("Test_P40_MouseHook_ExistsOnlyWhileAltScrollIsOn", Test_MouseHook_Follows);
            registry.Add("Test_P41_MicPin_ExternalChangeUndone_AppChoiceRespected_RenderUntouched", Test_MicPin);
            registry.Add("Test_P41_DeviceSwitch_CommunicationsFollowOnlyWhenLinked", Test_DeviceSwitch);
            registry.Add("Test_P41_Settings_MicRowsCanBePinned", Test_Settings_MicPin);
            registry.Add("Test_P42_EaseOutCubic_ShapeAndClamping", Test_Ease);
            registry.Add("Test_P42_DeviceKinds_HeadphonesVsSpeakers", Test_DeviceKinds);
            registry.Add("Test_P42_SafeTransition_FadesInSpeakersToHeadphones", Test_Safe_Fade);
            registry.Add("Test_P42_SafeTransition_OnlyWhenItShould", Test_Safe_Gating);
            registry.Add("Test_P42_SafeTransition_UserTakesOverStopsTheFade", Test_Safe_UserTakesOver);
            registry.Add("Test_P43_SleepTimer_FadesPausesAndRestoresTheVolume", Test_Sleep_Full);
            registry.Add("Test_P43_SleepTimer_CancelAndTakeOver", Test_Sleep_Cancel);
            registry.Add("Test_P43_SleepTimer_ProGateAndLimits", Test_Sleep_Gate);
            registry.Add("Test_P50_DragAndDrop_RouteToDevice", Test_Drag_RouteToDevice);
            registry.Add("Test_P51_PromoEndNotice_OnlyOnceAndNotForNewInstalls", Test_Promo_End);
            registry.Add("Test_P51_FreeProProgram_CutsTrialAtTheFixedDate", Test_FreePro_Cutoff);
            registry.Add("Test_P52_RadialWheel_SlicesAndDevicePick", Test_Radial);
            registry.Add("Test_P60_IslandPlacement_TopCenterOnAnyScreenAndDpi", Test_IslandPlacement);
            registry.Add("Test_P61_AudioDeviceService_RescanKeepsDevicesAndRaisesChange", Test_Rescan);
            registry.Add("Test_P62_IslandMachine_HoverPeekAndLeave", Test_Island_Hover);
            registry.Add("Test_P62_IslandMachine_NoticeRules", Test_Island_Notice);
            registry.Add("Test_P63_DeviceChangeDetector_PlugUnplugDefault", Test_DeviceChanges);
            registry.Add("Test_P64_IslandSettings_DefaultsLimitsAndPersistence", Test_IslandSettings);
            registry.Add("Test_P65_DeviceNames_DuplicatesGetNumbers", Test_DeviceNames);
        }

        private static AudioDeviceInfo Render(string id, string name, bool isDefault = false) =>
            new(id, name, name, EDataFlow.eRender, DeviceState.Active, isDefault, isDefault, 0.5f, false, false, null, null);

        private static AudioDeviceInfo Mic(string id, string name, float volume, bool isDefault = true) =>
            new(id, name, name, EDataFlow.eCapture, DeviceState.Active, isDefault, isDefault, volume, false, false, null, null);

        private static SettingsManager NewSettings() =>
            new(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qas_p31_" + Guid.NewGuid().ToString("N")));

        // ------------------------------------------------------------------ settings

        private static void Test_Defaults()
        {
            var s = new AppSettings();
            Assert.IsFalse(s.DynamicIsland.Enabled, "The island changes how the OSD looks, so it is opt-in");
            Assert.IsTrue(s.DynamicIsland.ShowNowPlaying, "Now playing is on once the island is on");
            Assert.IsTrue(s.Devices.PauseMediaOnOutputDisconnect, "Pausing when headphones are pulled is the expected behaviour");
            Assert.IsFalse(s.Devices.MicLockEnabled, "Mic lock changes system state, so it is opt-in");
            Assert.AreEqual(80, s.Devices.MicLockLevelPercent);
        }

        private static void Test_ViewModel()
        {
            var s = new AppSettings();
            int changes = 0;
            var vm = new ProExtrasViewModel(s, () => changes++);

            vm.IslandEnabled = true;
            vm.IslandShowNowPlaying = false;
            vm.PauseMediaOnOutputDisconnect = false;
            vm.MicLockEnabled = true;
            vm.MicLockLevelPercent = 250;

            Assert.IsTrue(s.DynamicIsland.Enabled);
            Assert.IsFalse(s.DynamicIsland.ShowNowPlaying);
            Assert.IsFalse(s.Devices.PauseMediaOnOutputDisconnect);
            Assert.IsTrue(s.Devices.MicLockEnabled);
            Assert.AreEqual(100, s.Devices.MicLockLevelPercent, "Level is clamped to 1..100");
            Assert.AreEqual("100%", vm.MicLockLevelText);
            Assert.AreEqual(5, changes, "Every change is reported so it gets saved");

            vm.MicLockLevelPercent = 0;
            Assert.AreEqual(1, s.Devices.MicLockLevelPercent, "0% would silence the mic; the minimum is 1%");
        }

        // ------------------------------------------------------------------ pause on disconnect

        private static (MockAudioDeviceService dev, SettingsManager mgr, MediaPauseOnDisconnect pause, Func<int> pauses) CreatePause(
            LicenseStatus license = LicenseStatus.ProLifetime)
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(Render("{spk}", "Speakers", isDefault: true));
            dev.AddDevice(Render("{hp}", "Headphones"));
            var mgr = NewSettings();
            int count = 0;
            var pause = new MediaPauseOnDisconnect(dev, mgr, () => count++, new MockLicenseService(license));
            pause.Start();
            return (dev, mgr, pause, () => count);
        }

        private static void Test_Pause_Removed()
        {
            var (dev, _, pause, pauses) = CreatePause();
            dev.SetDefaultDevice("{hp}", ERole.eMultimedia);   // the user is listening on the headphones
            Assert.AreEqual(0, pauses(), "Switching output by hand is not a disconnect");

            dev.RemoveDevice("{hp}");                           // ...and they get unplugged
            Assert.AreEqual(1, pauses(), "Default output vanished -> pause the media");

            dev.RemoveDevice("{ghost}");                        // unrelated churn afterwards
            Assert.AreEqual(1, pauses(), "Pauses once, not on every later device event");
            pause.Dispose();
        }

        private static void Test_Pause_NotRemoved()
        {
            var (dev, _, pause, pauses) = CreatePause();
            dev.RemoveDevice("{hp}");                           // headphones were NOT the default
            Assert.AreEqual(0, pauses(), "A device that was not in use disappearing must not stop the music");

            dev.AddDevice(Render("{tv}", "LG TV"));
            dev.SetDefaultDevice("{tv}", ERole.eMultimedia);
            dev.SetDefaultDevice("{spk}", ERole.eMultimedia);
            Assert.AreEqual(0, pauses(), "Switching between devices that are all still connected never pauses");
            pause.Dispose();
        }

        private static void Test_Pause_Gated()
        {
            var (dev, mgr, pause, pauses) = CreatePause();
            mgr.CurrentSettings.Devices.PauseMediaOnOutputDisconnect = false;
            dev.RemoveDevice("{spk}");
            Assert.AreEqual(0, pauses(), "Setting off -> nothing happens");
            pause.Dispose();

            var (dev2, _, pause2, pauses2) = CreatePause(LicenseStatus.Free);
            dev2.RemoveDevice("{spk}");
            Assert.AreEqual(0, pauses2(), "Pro feature: free users are not affected");
            pause2.Dispose();
        }

        // ------------------------------------------------------------------ volume memory / limiter (v3.2)

        private static AudioDeviceInfo RenderVol(string id, string name, float volume, bool isDefault = false) =>
            new(id, name, name, EDataFlow.eRender, DeviceState.Active, isDefault, isDefault, volume, false, false, null, null);

        private static (MockAudioDeviceService dev, SettingsManager mgr, VolumeMemory mem) CreateMemory(
            LicenseStatus license = LicenseStatus.ProLifetime, bool noticeShown = true)
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(RenderVol("{spk}", "Speakers", 0.50f, isDefault: true));
            dev.AddDevice(RenderVol("{hp}", "Headphones", 0.30f));
            var mgr = NewSettings();
            mgr.CurrentSettings.Devices.VolumeMemoryNoticeShown = noticeShown;
            var now = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
            // Immediate scheduling: the delayed re-checks run at once.
            var mem = new VolumeMemory(dev, mgr, new MockLicenseService(license), (_, a) => a(), () => now);
            mem.Start();
            return (dev, mgr, mem);
        }

        private static float VolumeOf(MockAudioDeviceService dev, string id) =>
            dev.GetActiveDevices(EDataFlow.eRender).Single(d => d.Id == id).MasterVolume;

        private static void Test_VolMem_Restore()
        {
            var (dev, _, mem) = CreateMemory();
            dev.SetMasterVolume("{hp}", 0.35f);                         // the user's level for the headphones
            dev.RemoveDevice("{hp}");
            dev.AddDevice(RenderVol("{hp}", "Headphones", 1.00f));      // Bluetooth reconnects at 100%
            Assert.AreEqual(0.35f, VolumeOf(dev, "{hp}"), "A device that comes back louder is brought down to what it was");

            dev.RemoveDevice("{hp}");
            dev.AddDevice(RenderVol("{hp}", "Headphones", 0.20f));      // comes back quieter
            Assert.AreEqual(0.20f, VolumeOf(dev, "{hp}"), "Never raises a volume");

            dev.RemoveDevice("{hp}");
            dev.AddDevice(RenderVol("{hp}", "Headphones", 0.36f));      // within the margin
            Assert.AreEqual(0.36f, VolumeOf(dev, "{hp}"), "Differences inside the margin are left alone");
            mem.Dispose();
        }

        private static void Test_VolMem_Gated()
        {
            var (dev, _, mem) = CreateMemory(noticeShown: false);
            dev.RemoveDevice("{hp}");
            dev.AddDevice(RenderVol("{hp}", "Headphones", 1.00f));
            Assert.AreEqual(1.00f, VolumeOf(dev, "{hp}"), "Nothing is touched before the user was told about the feature");
            mem.Dispose();

            var (dev2, _, mem2) = CreateMemory(LicenseStatus.Free);
            dev2.RemoveDevice("{hp}");
            dev2.AddDevice(RenderVol("{hp}", "Headphones", 1.00f));
            Assert.AreEqual(1.00f, VolumeOf(dev2, "{hp}"), "Pro feature: free users are not affected");
            mem2.Dispose();

            var (dev3, mgr3, mem3) = CreateMemory();
            mgr3.CurrentSettings.Devices.RememberVolumeOnReconnect = false;
            dev3.RemoveDevice("{hp}");
            dev3.AddDevice(RenderVol("{hp}", "Headphones", 1.00f));
            Assert.AreEqual(1.00f, VolumeOf(dev3, "{hp}"), "Setting off -> nothing happens");
            mem3.Dispose();
        }

        private static void Test_VolMem_Remembers()
        {
            var (dev, mgr, mem) = CreateMemory(noticeShown: false);     // before the notice it only watches
            dev.AddDevice(Mic("{mic}", "Microphone", 0.60f));
            dev.SetMasterVolume("{hp}", 0.42f);
            dev.SetMasterVolume("{mic}", 0.10f);
            var map = mgr.CurrentSettings.Devices.RememberedVolumes;
            Assert.AreEqual(0.42f, map["{hp}"], "The level the user chose is remembered, even before the notice");
            Assert.IsFalse(map.ContainsKey("{mic}"), "Only playback devices are remembered");
            Assert.AreEqual(0.50f, map["{spk}"], "Devices present at start are seeded");
            mem.Dispose();
        }

        private static (MockAudioDeviceService dev, SettingsManager mgr, DeviceVolumeLimiter lim) CreateLimiter(
            LicenseStatus license = LicenseStatus.ProLifetime, float headphones = 0.30f)
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(RenderVol("{spk}", "Speakers", 0.50f, isDefault: true));
            dev.AddDevice(RenderVol("{hp}", "Headphones", headphones));
            var mgr = NewSettings();
            mgr.CurrentSettings.Devices.DeviceVolumeCaps = new() { ["{hp}"] = 60 };
            var lim = new DeviceVolumeLimiter(dev, mgr, new MockLicenseService(license));
            lim.Start();
            return (dev, mgr, lim);
        }

        private static void Test_Limiter_Clamps()
        {
            var (dev, _, lim) = CreateLimiter();
            int limited = 0;
            lim.Limited += (_, _) => limited++;

            dev.SetMasterVolume("{hp}", 0.90f);                         // Windows keys / a slider / a Bluetooth reset
            Assert.AreEqual(0.60f, VolumeOf(dev, "{hp}"), "Above the limit -> brought back to it");
            Assert.AreEqual(1, limited);

            dev.SetMasterVolume("{hp}", 0.55f);
            Assert.AreEqual(0.55f, VolumeOf(dev, "{hp}"), "Below the limit is left alone");

            dev.SetMasterVolume("{spk}", 1.00f);
            Assert.AreEqual(1.00f, VolumeOf(dev, "{spk}"), "Devices without a limit are never touched");
            Assert.AreEqual(1, limited);
            lim.Dispose();
        }

        private static void Test_Limiter_StartAndGate()
        {
            var (dev, _, lim) = CreateLimiter(headphones: 0.95f);       // already too loud when the app starts
            Assert.AreEqual(0.60f, VolumeOf(dev, "{hp}"), "Limits are enforced right away, not only on the next change");
            lim.Dispose();

            var (dev2, _, lim2) = CreateLimiter(LicenseStatus.Free, headphones: 0.95f);
            Assert.AreEqual(0.95f, VolumeOf(dev2, "{hp}"), "Pro feature: free users are not limited");
            lim2.Dispose();

            var (_, mgr3, lim3) = CreateLimiter();
            mgr3.CurrentSettings.Devices.DeviceVolumeCaps = new() { ["{hp}"] = 100, ["{spk}"] = 0 };
            Assert.IsTrue(lim3.GetLimit("{hp}") == null && lim3.GetLimit("{spk}") == null, "100% or an invalid value means no limit");
            lim3.Dispose();
        }

        private static void Test_Flyout_MaxPercent()
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(RenderVol("{spk}", "Speakers", 0.50f, isDefault: true));
            dev.AddDevice(RenderVol("{hp}", "Headphones", 0.30f));
            var settings = new AppSettings();
            settings.Devices.DeviceVolumeCaps = new() { ["{hp}"] = 60 };
            var sessions = new MockAudioSessionService();

            var pro = new FlyoutViewModel(dev, sessions, new MockAudioRoutingService(), new MockLicenseService(LicenseStatus.ProLifetime),
                null, settings, dispatcher: a => a());
            pro.Refresh();
            Assert.AreEqual(60.0, pro.OutputDevices.Single(d => d.Id == "{hp}").MaxPercent, "The slider ends at the device's limit");
            Assert.AreEqual(100.0, pro.OutputDevices.Single(d => d.Id == "{spk}").MaxPercent, "Others keep the full range");

            var free = new FlyoutViewModel(dev, sessions, new MockAudioRoutingService(), new MockLicenseService(LicenseStatus.Free),
                null, settings, dispatcher: a => a());
            free.Refresh();
            Assert.AreEqual(100.0, free.OutputDevices.Single(d => d.Id == "{hp}").MaxPercent, "Without Pro the limit is not applied");
        }

        private static void Test_NowPlaying_Position()
        {
            var t0 = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
            var playing = new QuickAudioSwitcher.Services.NowPlayingInfo("T", "A", "S", true, true, true,
                null, TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(60), t0, true);
            Assert.AreEqual(TimeSpan.FromSeconds(70), playing.PositionNow(t0.AddSeconds(10)), "A playing track keeps moving");
            Assert.AreEqual(TimeSpan.FromSeconds(200), playing.PositionNow(t0.AddMinutes(10)), "Never past the end of the track");

            var paused = playing with { IsPlaying = false };
            Assert.AreEqual(TimeSpan.FromSeconds(60), paused.PositionNow(t0.AddSeconds(30)), "A paused track stays where it is");

            var live = playing with { Duration = default, Position = default, PositionAtUtc = default };
            Assert.AreEqual(TimeSpan.Zero, live.PositionNow(t0), "No timeline (live stream) -> zero, no crash");
        }

        private static void Test_Island_Defaults()
        {
            var s = new AppSettings();
            Assert.IsTrue(s.DynamicIsland.ShowMicInUse, "The mic indicator is a privacy aid, on once the island is on");
            var vm = new ProExtrasViewModel(s, () => { });
            vm.IslandShowMicInUse = false;
            Assert.IsFalse(s.DynamicIsland.ShowMicInUse);
        }

        // ------------------------------------------------------------------ cycling, tray action, pin, icons (v3.3)

        private static void Test_Cycler()
        {
            var a = RenderVol("{a}", "A", 0.5f);
            var b = RenderVol("{b}", "B", 0.5f);
            var c = RenderVol("{c}", "C", 0.5f);
            var all = new[] { a, b, c };
            Assert.AreEqual("{b}", DeviceCycler.Next(all, "{a}")!.Id);
            Assert.AreEqual("{c}", DeviceCycler.Next(all, "{b}")!.Id, "The third device is reachable (the old code only flipped between two)");
            Assert.AreEqual("{a}", DeviceCycler.Next(all, "{c}")!.Id, "Wraps around");
            Assert.AreEqual("{a}", DeviceCycler.Next(all, "{gone}")!.Id, "Unknown current -> start at the first");
            Assert.IsTrue(DeviceCycler.Next(new[] { a }, "{a}") == null, "Nothing to switch to with one device");
            Assert.IsTrue(DeviceCycler.Next(Array.Empty<AudioDeviceInfo>(), null) == null);
        }

        private static void Test_TrayAction()
        {
            Assert.AreEqual(TrayDoubleClickAction.CycleOutput, TrayDoubleClickAction.Normalize(null));
            Assert.AreEqual(TrayDoubleClickAction.CycleOutput, TrayDoubleClickAction.Normalize("Dance"));
            Assert.AreEqual(TrayDoubleClickAction.NextProfile, TrayDoubleClickAction.Normalize("nextprofile"), "Case does not matter");
            Assert.AreEqual(TrayDoubleClickAction.None, TrayDoubleClickAction.Normalize("None"));
            Assert.AreEqual(6, TrayDoubleClickAction.All.Count);
            Assert.AreEqual("CycleOutput", new AppSettings().General.TrayDoubleClickAction, "The classic behaviour stays the default");
        }

        private static (MockAudioDeviceService dev, SettingsManager mgr, DefaultDevicePin pin) CreatePin(
            LicenseStatus license = LicenseStatus.ProLifetime, string? pinned = "{hp}", bool headphonesPresent = true)
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(RenderVol("{spk}", "Speakers", 0.50f, isDefault: true));
            if (headphonesPresent) dev.AddDevice(RenderVol("{hp}", "Headphones", 0.30f));
            dev.AddDevice(Mic("{mic}", "Microphone", 0.60f));
            var mgr = NewSettings();
            mgr.CurrentSettings.Devices.PinnedPlaybackDeviceId = pinned;
            // Immediate scheduling: the "wait for Windows to settle" delay runs at once.
            var pin = new DefaultDevicePin(dev, mgr, new MockLicenseService(license), (_, a) => a());
            pin.Start();
            return (dev, mgr, pin);
        }

        private static string? DefaultRenderId(MockAudioDeviceService dev) =>
            dev.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id;

        private static void Test_Pin_Revert()
        {
            var (dev, _, pin) = CreatePin();
            Assert.AreEqual("{hp}", DefaultRenderId(dev), "At start the pinned device becomes the default");

            dev.SimulateExternalDefaultChange("{spk}");            // Windows or a driver switches away on its own
            Assert.AreEqual("{hp}", DefaultRenderId(dev), "...and is put back");

            dev.SetDefaultDevice("{spk}", ERole.eMultimedia);       // the user picks speakers through the app
            Assert.AreEqual("{spk}", DefaultRenderId(dev), "A choice made through the app is never undone");
            pin.Dispose();
        }

        private static void Test_Pin_Appears()
        {
            var (dev, _, pin) = CreatePin(headphonesPresent: false);
            Assert.AreEqual("{spk}", DefaultRenderId(dev), "Pinned device not connected: nothing to do");
            dev.AddDevice(RenderVol("{hp}", "Headphones", 0.30f));
            Assert.AreEqual("{hp}", DefaultRenderId(dev), "When the pinned device shows up it becomes the default");
            pin.Dispose();
        }

        private static void Test_Pin_Gated()
        {
            var (dev, _, pin) = CreatePin(LicenseStatus.Free);
            Assert.AreEqual("{spk}", DefaultRenderId(dev), "Pro feature: nothing happens for free users");
            dev.SimulateExternalDefaultChange("{hp}");
            dev.SimulateExternalDefaultChange("{spk}");
            Assert.AreEqual("{spk}", DefaultRenderId(dev));
            pin.Dispose();

            var (dev2, _, pin2) = CreatePin(pinned: null);
            dev2.SimulateExternalDefaultChange("{hp}");
            Assert.AreEqual("{hp}", DefaultRenderId(dev2), "No pin -> the default is left to Windows");
            pin2.Dispose();

            var (dev3, _, pin3) = CreatePin();
            dev3.SimulateExternalDefaultChange("{mic}");            // a recording device became default: not our business
            Assert.AreEqual("{hp}", DefaultRenderId(dev3), "Microphones never trigger the pin");
            pin3.Dispose();
        }

        private static void Test_Pin_BackOff()
        {
            var (dev, _, pin) = CreatePin();
            int reverts = 0;
            pin.Reverted += (_, _) => reverts++;
            for (int i = 0; i < 10; i++) dev.SimulateExternalDefaultChange("{spk}");   // something keeps switching it away
            // The start-up switch (1) counts too: at most five per minute, then it stops fighting.
            Assert.AreEqual(DefaultDevicePin.MaxRevertsPerMinute - 1, reverts, "Stops after the per-minute limit");
            Assert.AreEqual("{spk}", DefaultRenderId(dev), "After backing off it leaves the device alone");
            pin.Dispose();
        }

        private static void Test_AppIcon()
        {
            int pid = Environment.ProcessId;
            string? path = QuickAudioSwitcher.Services.AppIconProvider.GetExecutablePath(pid);
            Assert.IsTrue(!string.IsNullOrEmpty(path) && System.IO.File.Exists(path), "The path of a running process is found");
            Assert.IsTrue(QuickAudioSwitcher.Services.AppIconProvider.GetExecutablePath(0) == null, "Pid 0 has no icon");
            Assert.IsTrue(QuickAudioSwitcher.Services.AppIconProvider.GetIcon(null, 0) == null, "No process and no icon file -> no icon, no crash");
            Assert.IsTrue(QuickAudioSwitcher.Services.AppIconProvider.GetIcon("@{pkg?ms-resource:x}", 0) == null, "Resource strings are not file paths");
            var icon = QuickAudioSwitcher.Services.AppIconProvider.GetIcon(null, pid);
            Assert.IsTrue(icon != null && icon.IsFrozen, "The icon of an executable is read and frozen (safe to share)");
        }

        private static void Test_Settings_Pin()
        {
            var settings = new AppSettings();
            var a = new AudioDeviceInfo("{a}", "A", "A", EDataFlow.eRender, DeviceState.Active, true, true, 0.5f, false, false, null, null);
            var b = new AudioDeviceInfo("{b}", "B", "B", EDataFlow.eRender, DeviceState.Active, false, false, 0.5f, false, false, null, null);
            var micDevice = Mic("{m}", "Mic", 0.5f);
            int pinChanges = 0, changes = 0;
            DeviceItemViewModel? rowA = null, rowB = null;
            void Refresh() { pinChanges++; rowA!.RefreshPinState(); rowB!.RefreshPinState(); }
            rowA = new DeviceItemViewModel(a, settings.Devices, () => changes++, Refresh);
            rowB = new DeviceItemViewModel(b, settings.Devices, () => changes++, Refresh);
            var rowMic = new DeviceItemViewModel(micDevice, settings.Devices, () => changes++, Refresh);

            rowA.IsPinnedDefault = true;
            Assert.AreEqual("{a}", settings.Devices.PinnedPlaybackDeviceId);
            rowB.IsPinnedDefault = true;
            Assert.AreEqual("{b}", settings.Devices.PinnedPlaybackDeviceId, "Only one device can be the home device");
            Assert.IsFalse(rowA.IsPinnedDefault, "The previously pinned row unchecks itself");
            rowB.IsPinnedDefault = false;
            Assert.IsTrue(settings.Devices.PinnedPlaybackDeviceId == null, "Unchecking removes the pin");
            rowMic.IsPinnedDefault = true;
            Assert.IsTrue(settings.Devices.PinnedPlaybackDeviceId == null, "Pinning a microphone does not touch the playback pin");
            Assert.AreEqual("{m}", settings.Devices.PinnedCaptureDeviceId, "A microphone row pins the microphone");
            Assert.AreEqual(4, pinChanges);

            var extras = new ProExtrasViewModel(settings, () => changes++);
            extras.TrayDoubleClickAction = "OpenFlyout";
            Assert.AreEqual("OpenFlyout", settings.General.TrayDoubleClickAction);
            extras.TrayDoubleClickAction = "bogus";
            Assert.AreEqual("CycleOutput", settings.General.TrayDoubleClickAction, "An unknown value falls back to the default");
        }

        // ------------------------------------------------------------------ peak measuring shared between features (v4 / P0)

        private static void Test_Peak_RefCount()
        {
            var sessions = new MockAudioSessionService();
            sessions.StartPeakMonitoring();      // the flyout opens
            sessions.StartPeakMonitoring();      // smart ducking starts
            sessions.StopPeakMonitoring();       // the flyout closes
            Assert.IsTrue(sessions.IsPeakMonitoringActive, "Still needed by the second user");
            sessions.StopPeakMonitoring();
            Assert.IsFalse(sessions.IsPeakMonitoringActive, "Nobody needs it any more");
            sessions.StopPeakMonitoring();       // an extra stop must not go negative
            sessions.StartPeakMonitoring();
            Assert.IsTrue(sessions.IsPeakMonitoringActive, "A stray stop does not break the next start");
        }

        private static void Test_Peak_DuckingSurvivesFlyout()
        {
            var sessions = new MockAudioSessionService();
            using var engine = new SmartDuckingEngine(sessions, settings: new SmartDuckingSettings { Enabled = true });
            engine.Start();
            Assert.IsTrue(sessions.IsPeakMonitoringActive, "Ducking measures while it runs");

            sessions.StartPeakMonitoring();      // the user opens the flyout...
            sessions.StopPeakMonitoring();       // ...and closes it again
            Assert.IsTrue(sessions.IsPeakMonitoringActive, "Closing the flyout must not blind smart ducking");

            engine.Stop();
            Assert.IsFalse(sessions.IsPeakMonitoringActive, "Ducking gives the measuring back when it stops");
        }

        private static void Test_Peak_FlyoutIdempotent()
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(RenderVol("{spk}", "Speakers", 0.5f, isDefault: true));
            var sessions = new MockAudioSessionService();
            var vm = new FlyoutViewModel(dev, sessions, new MockAudioRoutingService(), new MockLicenseService(LicenseStatus.ProLifetime),
                null, new AppSettings(), dispatcher: a => a());
            vm.StartPeakMonitoring();
            vm.StartPeakMonitoring();            // shown twice without hiding in between
            vm.StopPeakMonitoring();
            Assert.IsFalse(sessions.IsPeakMonitoringActive, "One hide releases it, however often it was shown");
            vm.StopPeakMonitoring();             // hidden again: nothing to release
            Assert.IsFalse(sessions.IsPeakMonitoringActive);
        }

        private static void Test_MouseHook_Follows()
        {
            var off = new FocusedAppVolumeScrollSettings { Enabled = false };
            using var hook = new MouseHookService(off);
            Assert.IsFalse(hook.Start(), "Switched off: no hook is installed");
            Assert.IsFalse(hook.IsHookActive);

            hook.ApplySettings(new FocusedAppVolumeScrollSettings { Enabled = true });
            Assert.IsTrue(hook.IsHookActive, "Switched on at runtime: the hook is installed");

            hook.ApplySettings(new FocusedAppVolumeScrollSettings { Enabled = false });
            Assert.IsFalse(hook.IsHookActive, "Switched off again: the hook is removed, not just ignored");

            hook.ApplySettings(new FocusedAppVolumeScrollSettings { Enabled = true, UseMouseWheel = false });
            Assert.IsFalse(hook.IsHookActive, "Without the mouse wheel there is nothing to hook");
        }

        private static (MockAudioDeviceService dev, DefaultDevicePin micPin) CreateMicPin(string pinned = "{micB}")
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(RenderVol("{spk}", "Speakers", 0.5f, isDefault: true));
            dev.AddDevice(Mic("{micA}", "Laptop mic", 0.6f, isDefault: true));
            dev.AddDevice(Mic("{micB}", "Studio mic", 0.6f, isDefault: false));
            var mgr = NewSettings();
            mgr.CurrentSettings.Devices.PinnedCaptureDeviceId = pinned;
            var pin = new DefaultDevicePin(dev, mgr, new MockLicenseService(LicenseStatus.ProLifetime), (_, a) => a(), flow: EDataFlow.eCapture);
            pin.Start();
            return (dev, pin);
        }

        private static string? DefaultMicId(MockAudioDeviceService dev) =>
            dev.GetDefaultDevice(EDataFlow.eCapture, ERole.eConsole)?.Id;

        private static void Test_MicPin()
        {
            var (dev, pin) = CreateMicPin();
            Assert.AreEqual("{micB}", DefaultMicId(dev), "At start the pinned microphone becomes the default");

            dev.SimulateExternalDefaultChange("{micA}");           // a VR headset / Bluetooth headset grabs the mic
            Assert.AreEqual("{micB}", DefaultMicId(dev), "...and the pinned microphone is put back");

            dev.SetDefaultDevice("{micA}", ERole.eConsole);         // the user picks the other mic through the app
            Assert.AreEqual("{micA}", DefaultMicId(dev), "A choice made through the app is respected");

            dev.SimulateExternalDefaultChange("{spk}");              // a playback device changing is not its business
            Assert.AreEqual("{micA}", DefaultMicId(dev), "The microphone pin ignores playback devices");
            pin.Dispose();

            var (dev2, pin2) = CreateMicPin(pinned: "");
            dev2.SimulateExternalDefaultChange("{micB}");
            Assert.AreEqual("{micB}", DefaultMicId(dev2), "No pin -> left to Windows");
            pin2.Dispose();
        }

        private static void Test_DeviceSwitch()
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(RenderVol("{spk}", "Speakers", 0.5f, isDefault: true));   // default for media AND calls
            dev.AddDevice(RenderVol("{hp}", "Headphones", 0.3f));
            dev.AddDevice(RenderVol("{tv}", "TV", 0.3f));

            DeviceSwitch.SetOutput(dev, "{hp}", linkCommunications: true);
            Assert.AreEqual("{hp}", dev.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)!.Id);
            Assert.AreEqual("{hp}", dev.GetDefaultDevice(EDataFlow.eRender, ERole.eCommunications)!.Id,
                "Calls were on the media device, so they move with it (like Windows' own \"Set default\")");

            dev.SetDefaultDevice("{tv}", ERole.eCommunications);     // the user chose a separate call device
            DeviceSwitch.SetOutput(dev, "{spk}", linkCommunications: true);
            Assert.AreEqual("{spk}", dev.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)!.Id);
            Assert.AreEqual("{tv}", dev.GetDefaultDevice(EDataFlow.eRender, ERole.eCommunications)!.Id,
                "A call device the user set separately is left alone");

            var dev2 = new MockAudioDeviceService();
            dev2.AddDevice(RenderVol("{spk}", "Speakers", 0.5f, isDefault: true));
            dev2.AddDevice(RenderVol("{hp}", "Headphones", 0.3f));
            DeviceSwitch.SetOutput(dev2, "{hp}", linkCommunications: false);
            Assert.AreEqual("{spk}", dev2.GetDefaultDevice(EDataFlow.eRender, ERole.eCommunications)!.Id,
                "With the setting off only the media device moves");

            Assert.IsTrue(new AppSettings().Devices.KeepCommunicationsLinked, "On by default: it matches what Windows does itself");
        }

        private static void Test_Settings_MicPin()
        {
            var settings = new AppSettings();
            var micA = Mic("{ma}", "Mic A", 0.5f);
            var micB = Mic("{mb}", "Mic B", 0.5f);
            var spk = RenderVol("{s}", "Speakers", 0.5f, isDefault: true);
            DeviceItemViewModel? a = null, b = null, speakers = null;
            void Refresh() { a!.RefreshPinState(); b!.RefreshPinState(); speakers!.RefreshPinState(); }
            a = new DeviceItemViewModel(micA, settings.Devices, () => { }, Refresh);
            b = new DeviceItemViewModel(micB, settings.Devices, () => { }, Refresh);
            speakers = new DeviceItemViewModel(spk, settings.Devices, () => { }, Refresh);

            a.IsPinnedDefault = true;
            Assert.AreEqual("{ma}", settings.Devices.PinnedCaptureDeviceId, "A microphone row pins the microphone");
            Assert.IsTrue(settings.Devices.PinnedPlaybackDeviceId == null, "...not the playback device");
            b.IsPinnedDefault = true;
            Assert.AreEqual("{mb}", settings.Devices.PinnedCaptureDeviceId, "Only one microphone can be pinned");
            Assert.IsFalse(a.IsPinnedDefault, "The previous one unchecks itself");

            speakers.IsPinnedDefault = true;
            Assert.AreEqual("{s}", settings.Devices.PinnedPlaybackDeviceId, "Playback and recording are pinned independently");
            Assert.AreEqual("{mb}", settings.Devices.PinnedCaptureDeviceId, "Pinning a speaker does not disturb the microphone pin");
        }

        private static AudioDeviceInfo Dev(string id, string name, float volume, bool isDefault = false, bool bluetooth = false,
            string? icon = null, bool muted = false) =>
            new(id, name, name, EDataFlow.eRender, DeviceState.Active, isDefault, isDefault, volume, muted, false, null, icon, bluetooth);

        private static void Test_Ease()
        {
            Assert.AreEqual(0.0, AudioMath.EaseOutCubic(0));
            Assert.AreEqual(1.0, AudioMath.EaseOutCubic(1));
            Assert.AreEqual(0.875, AudioMath.EaseOutCubic(0.5), "1 - (1 - 0.5)^3");
            Assert.AreEqual(0.0, AudioMath.EaseOutCubic(-3), "Below 0 is clamped");
            Assert.AreEqual(1.0, AudioMath.EaseOutCubic(9), "Above 1 is clamped");
            Assert.AreEqual(0.0, AudioMath.EaseOutCubic(double.NaN), "NaN never escapes");
            double last = -1;
            for (int i = 0; i <= 100; i++)
            {
                double v = AudioMath.EaseOutCubic(i / 100.0);
                Assert.IsTrue(v >= last, "The curve never goes backwards");
                last = v;
            }
            Assert.IsTrue(AudioMath.EaseOutCubic(0.1) > 0.25, "It starts quickly (that is the ease-out)");
        }

        private static void Test_DeviceKinds()
        {
            Assert.IsTrue(DeviceKinds.IsPersonalAudio(Dev("{a}", "Headphones (Realtek)", 0.5f)));
            Assert.IsTrue(DeviceKinds.IsPersonalAudio(Dev("{b}", "WH-1000XM5", 0.5f, bluetooth: true)), "A Bluetooth output is usually a headset");
            Assert.IsFalse(DeviceKinds.IsPersonalAudio(Dev("{c}", "JBL Boombox Speaker", 0.5f, bluetooth: true)), "...unless it calls itself a speaker");
            Assert.IsFalse(DeviceKinds.IsPersonalAudio(Dev("{d}", "Speakers (Realtek)", 0.5f)));
            Assert.IsFalse(DeviceKinds.IsPersonalAudio(Dev("{e}", "LG TV (NVIDIA High Definition Audio)", 0.5f)));
            Assert.IsTrue(DeviceKinds.IsPersonalAudio(Dev("{f}", "USB DAC", 0.5f, icon: "Headphones")), "The icon the user chose wins");
            Assert.IsFalse(DeviceKinds.IsPersonalAudio(Dev("{g}", "Tai nghe gia dinh", 0.5f, icon: "Speakers")), "...in both directions");
            Assert.IsFalse(DeviceKinds.IsPersonalAudio(Mic("{m}", "Headset Microphone", 0.5f)), "Only playback devices count");
            Assert.IsFalse(DeviceKinds.IsPersonalAudio(null));
        }

        /// <summary>A fade rig: instant background work, time that moves 0.1 s per wait, every volume write recorded.</summary>
        private static (MockAudioDeviceService dev, SafeTransition fade, List<float> writes, Action<Action<int>> onStep, SettingsManager mgr)
            CreateFade(LicenseStatus license = LicenseStatus.ProLifetime, bool noticeShown = true, bool enabled = true,
                bool headphonesPresentAtStart = true, Action<int>? duringStep = null)
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(Dev("{spk}", "Speakers", 0.50f, isDefault: true));
            if (headphonesPresentAtStart) dev.AddDevice(Dev("{hp}", "Headphones", 0.70f));
            dev.AddDevice(Dev("{tv}", "LG TV", 0.40f));
            var mgr = NewSettings();
            mgr.CurrentSettings.Devices.SafeTransitionNoticeShown = noticeShown;
            mgr.CurrentSettings.Devices.SafeTransitionEnabled = enabled;

            double clock = 0; int steps = 0;
            Action<int>? hook = duringStep;
            var fade = new SafeTransition(dev, mgr, new MockLicenseService(license),
                runBackground: a => a(), clock: () => new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc),
                elapsedSeconds: () => clock, wait: _ => { clock += 0.1; steps++; hook?.Invoke(steps); });
            var writes = new List<float>();
            dev.DeviceVolumeChanged += (_, e) => { if (e.DeviceId == "{hp}") writes.Add(e.Volume); };
            fade.Start();
            return (dev, fade, writes, h => hook = h, mgr);
        }

        private static void Test_Safe_Fade()
        {
            var (dev, fade, writes, _, _) = CreateFade();
            int completed = 0;
            fade.Completed += (_, _) => completed++;

            dev.SetDefaultDevice("{hp}", ERole.eMultimedia);          // speakers -> headphones

            Assert.IsTrue(writes.Count >= 8, $"The volume moves in many small steps, got {writes.Count}");
            Assert.AreEqual(0f, writes[0], "It starts silent: no blast while the fade is set up");
            for (int i = 1; i < writes.Count; i++)
                Assert.IsTrue(writes[i] >= writes[i - 1] - 0.0001f, "The volume only goes up during the fade");
            Assert.AreEqual(0.70f, writes[^1], "It ends exactly at the level the headphones had");
            Assert.AreEqual(1, completed);
            Assert.IsFalse(VolumeRampGuard.IsRamping("{hp}"), "The ramp marker is released afterwards");
            fade.Dispose();
        }

        private static void Test_Safe_Gating()
        {
            // headphones -> speakers: loud room, nothing to protect
            var (dev1, fade1, writes1, _, _) = CreateFade();
            dev1.SetDefaultDevice("{hp}", ERole.eMultimedia);
            writes1.Clear();
            dev1.SetDefaultDevice("{spk}", ERole.eMultimedia);
            dev1.SetDefaultDevice("{tv}", ERole.eMultimedia);
            Assert.AreEqual(0, writes1.Count, "Only speaker -> headphones fades; the other direction never does");
            fade1.Dispose();

            var (dev2, fade2, writes2, _, _) = CreateFade(noticeShown: false);
            dev2.SetDefaultDevice("{hp}", ERole.eMultimedia);
            Assert.AreEqual(0, writes2.Count, "Nothing happens before the user has been told");
            fade2.Dispose();

            var (dev3, fade3, writes3, _, _) = CreateFade(enabled: false);
            dev3.SetDefaultDevice("{hp}", ERole.eMultimedia);
            Assert.AreEqual(0, writes3.Count, "Setting off");
            fade3.Dispose();

            var (dev4, fade4, writes4, _, _) = CreateFade(LicenseStatus.Free);
            dev4.SetDefaultDevice("{hp}", ERole.eMultimedia);
            Assert.AreEqual(0, writes4.Count, "Pro feature");
            fade4.Dispose();

            var (dev5, fade5, writes5, _, _) = CreateFade(headphonesPresentAtStart: false);
            dev5.AddDevice(Dev("{hp}", "Headphones", 0.70f));         // just connected: volume memory's business
            dev5.SetDefaultDevice("{hp}", ERole.eMultimedia);
            Assert.AreEqual(0, writes5.Count, "A device that has just appeared is not faded");
            fade5.Dispose();
        }

        private static void Test_Safe_UserTakesOver()
        {
            MockAudioDeviceService? deviceRef = null;
            var (dev, fade, writes, _, _) = CreateFade(duringStep: step =>
            {
                if (step == 4) deviceRef!.SetMasterVolume("{hp}", 0.95f);   // the user grabs the volume key mid-fade
            });
            deviceRef = dev;
            int completed = 0;
            fade.Completed += (_, _) => completed++;

            dev.SetDefaultDevice("{hp}", ERole.eMultimedia);

            Assert.AreEqual(0, completed, "A fade the user interrupted is not 'completed'");
            Assert.AreEqual(0.95f, writes[^1], "The user's level is left exactly as they set it");
            fade.Dispose();
        }

        private static (MockAudioDeviceService dev, SleepTimerService timer, Func<int> pauses, DateTime t0) CreateSleep(
            LicenseStatus license = LicenseStatus.ProLifetime)
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(Dev("{spk}", "Speakers", 0.80f, isDefault: true));
            int pauses = 0;
            var t0 = new DateTime(2026, 11, 10, 22, 0, 0, DateTimeKind.Utc);
            var now = t0;
            var timer = new SleepTimerService(dev, () => { pauses++; return System.Threading.Tasks.Task.CompletedTask; },
                new MockLicenseService(license), () => now, autoTick: false);
            return (dev, timer, () => pauses, t0);
        }

        private static void Test_Sleep_Full()
        {
            var (dev, timer, pauses, t0) = CreateSleep();
            var states = new List<SleepTimerState>();
            int finished = 0;
            timer.StateChanged += (_, st) => states.Add(st);
            timer.Finished += (_, _) => finished++;

            Assert.IsTrue(timer.Start(TimeSpan.FromMinutes(10)));
            Assert.AreEqual(SleepTimerState.Waiting, timer.State);

            timer.Tick(t0.AddMinutes(9));                               // still 60 s to go: not yet fading
            Assert.AreEqual(SleepTimerState.Waiting, timer.State);
            Assert.AreEqual(0.80f, VolumeOf(dev, "{spk}"), "The volume is untouched until the last stretch");

            timer.Tick(t0.AddMinutes(9).AddSeconds(45));                // 15 s left of the 30 s fade: half way
            Assert.AreEqual(SleepTimerState.Fading, timer.State);
            Assert.IsTrue(Math.Abs(VolumeOf(dev, "{spk}") - 0.40f) < 0.02f, $"Half way through the fade, got {VolumeOf(dev, "{spk}")}");
            Assert.IsTrue(VolumeRampGuard.IsRamping("{spk}"), "Volume memory is told not to record the fade");

            timer.Tick(t0.AddMinutes(9).AddSeconds(59));
            Assert.IsTrue(VolumeOf(dev, "{spk}") < 0.05f, "Almost silent at the end");
            Assert.AreEqual(0, pauses(), "Not paused before the end");

            timer.Tick(t0.AddMinutes(10));
            Assert.AreEqual(1, pauses(), "At the end the media is paused, once");
            Assert.AreEqual(0.80f, VolumeOf(dev, "{spk}"), "...and the volume is put back so tomorrow's first song is not silent");
            Assert.AreEqual(SleepTimerState.Idle, timer.State);
            Assert.AreEqual(1, finished);
            Assert.IsFalse(VolumeRampGuard.IsRamping("{spk}"), "Marker released");
            Assert.AreEqual(3, states.Count, "Waiting, Fading, Idle");

            timer.Tick(t0.AddMinutes(11));
            Assert.AreEqual(1, pauses(), "An idle timer does nothing");
            timer.Dispose();
        }

        private static void Test_Sleep_Cancel()
        {
            var (dev, timer, pauses, t0) = CreateSleep();
            timer.Start(TimeSpan.FromMinutes(10));
            timer.Cancel();
            timer.Tick(t0.AddMinutes(11));
            Assert.AreEqual(0, pauses(), "A cancelled timer never pauses anything");

            timer.Start(TimeSpan.FromMinutes(10));
            timer.Tick(t0.AddMinutes(9).AddSeconds(50));
            Assert.IsTrue(VolumeOf(dev, "{spk}") < 0.5f, "Fading");
            timer.Cancel();
            Assert.AreEqual(0.80f, VolumeOf(dev, "{spk}"), "Cancelling mid-fade puts the volume back (not left half-way)");

            timer.Start(TimeSpan.FromMinutes(10));
            timer.Tick(t0.AddMinutes(9).AddSeconds(40));
            dev.SetMasterVolume("{spk}", 0.95f);                       // the user is still awake and turns it up
            timer.Tick(t0.AddMinutes(9).AddSeconds(50));
            Assert.AreEqual(SleepTimerState.Idle, timer.State, "Touching the volume means you are awake: the timer stops");
            Assert.AreEqual(0.95f, VolumeOf(dev, "{spk}"), "...and the volume stays exactly where the user set it");
            Assert.AreEqual(0, pauses());
            timer.Dispose();
        }

        private static void Test_Sleep_Gate()
        {
            var (_, free, _, _) = CreateSleep(LicenseStatus.Free);
            Assert.IsFalse(free.Start(TimeSpan.FromMinutes(30)), "Pro feature");
            Assert.AreEqual(SleepTimerState.Idle, free.State);
            free.Dispose();

            var (_, timer, _, t0) = CreateSleep();
            timer.Start(TimeSpan.FromSeconds(1));
            Assert.AreEqual(SleepTimerService.MinDuration, timer.Remaining, "Very short timers are raised to the minimum");
            timer.Start(TimeSpan.FromDays(3));
            Assert.AreEqual(SleepTimerService.MaxDuration, timer.Remaining, "...and very long ones capped");
            Assert.AreEqual(t0 + SleepTimerService.MaxDuration, timer.EndsAtUtc, "The end time is reported");
            timer.Cancel();
            Assert.IsTrue(timer.EndsAtUtc == null, "No end time without a timer");
            timer.Dispose();
        }

        private static void Test_Drag_RouteToDevice()
        {
            var vm = new QuickAudioSwitcher.ViewModels.FlyoutSessionViewModel { GroupKey = "spotify", ProcessName = "spotify" };
            var def = QuickAudioSwitcher.ViewModels.RoutingDeviceOption.CreateDefault("Default");
            var hp = new QuickAudioSwitcher.ViewModels.RoutingDeviceOption { Id = "{hp}", DisplayName = "Headphones" };
            vm.UpdateAvailableDevices([def, hp], null);

            Assert.IsTrue(vm.RouteToDevice("{hp}"), "Dropping an app on a listed device routes it");
            Assert.AreEqual("{hp}", vm.SelectedPlaybackDevice!.Id);
            Assert.IsFalse(vm.RouteToDevice("{gone}"), "A device that is not offered is ignored");
            Assert.IsFalse(vm.RouteToDevice(""), "Empty id is ignored");

            var sys = new QuickAudioSwitcher.ViewModels.FlyoutSessionViewModel { GroupKey = "#systemsounds" };
            sys.UpdateAvailableDevices([def, hp], null);
            Assert.IsFalse(sys.RouteToDevice("{hp}"), "System sounds cannot be routed");
        }

        private static void Test_Promo_End()
        {
            var fresh = new LicenseSettings();
            Assert.IsFalse(PromoEndNotice.ShouldShow(fresh, false), "A brand new install has nothing to apologise for");

            var existing = new LicenseSettings { TrialOfferShown = true };
            Assert.IsTrue(PromoEndNotice.ShouldShow(existing, false), "People who have used the app see it");
            Assert.IsTrue(PromoEndNotice.ShouldShow(fresh, true), "...as do Pro users");
            Assert.IsTrue(PromoEndNotice.ShouldShow(new LicenseSettings { IsTrialStarted = true }, false));

            existing.PromoEndNoticeShownUtc = DateTime.UtcNow;
            Assert.IsFalse(PromoEndNotice.ShouldShow(existing, true), "Only once");

            Assert.AreEqual(new DateTime(2026, 11, 13), PromoEndNotice.OfferEndsOn(new DateTime(2026, 11, 10, 22, 30, 0)), "3 more days");
        }

        private static void Test_FreePro_Cutoff()
        {
            var t0 = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
            var cutoff = FreeProProgram.NewCutoff(t0);
            Assert.AreEqual(t0.AddDays(3), cutoff);

            // A trial that started a week ago would run 23 more days: it now stops at the cutoff.
            var started = t0.AddDays(-7);
            Assert.AreEqual(cutoff, FreeProProgram.EffectiveTrialEnd(started, 30, cutoff));
            // A trial that would end before the cutoff anyway is unchanged.
            var old = t0.AddDays(-29);
            Assert.AreEqual(old.AddDays(30), FreeProProgram.EffectiveTrialEnd(old, 30, cutoff));
            // Without a cutoff nothing changes.
            Assert.AreEqual(started.AddDays(30), FreeProProgram.EffectiveTrialEnd(started, 30, null));

            Assert.IsFalse(FreeProProgram.IsOver(cutoff, t0.AddDays(2.9)));
            Assert.IsTrue(FreeProProgram.IsOver(cutoff, t0.AddDays(3)));
            Assert.IsFalse(FreeProProgram.IsOver(null, t0.AddDays(99)));

            // The earlier date always wins, so deleting settings.json cannot push the end date out.
            Assert.AreEqual(cutoff, FreeProProgram.Earliest(cutoff, cutoff.AddDays(10)));
            Assert.AreEqual(cutoff, FreeProProgram.Earliest(null, cutoff));
        }

        private static void Test_Radial()
        {
            const double dz = 20;
            Assert.AreEqual(RadialAction.None, RadialWheel.ActionAt(5, -5, dz), "Inside the hub nothing is chosen");
            Assert.AreEqual(RadialAction.Headphones, RadialWheel.ActionAt(0, -100, dz), "12 o'clock");
            Assert.AreEqual(RadialAction.Headphones, RadialWheel.ActionAt(30, -100, dz), "A little right of up is still headphones");
            Assert.AreEqual(RadialAction.Speakers, RadialWheel.ActionAt(100, 0, dz), "3 o'clock");
            Assert.AreEqual(RadialAction.MicMute, RadialWheel.ActionAt(0, 100, dz), "6 o'clock (screen y grows downward)");
            Assert.AreEqual(RadialAction.AppVolumeDown, RadialWheel.ActionAt(-100, 0, dz), "9 o'clock");
            Assert.AreEqual(RadialAction.Speakers, RadialWheel.ActionAt(100, -90, dz), "Between 12 and 3, past 45 degrees: speakers");
            Assert.AreEqual(RadialAction.Headphones, RadialWheel.ActionAt(-10, -100, dz), "Slightly left of up wraps to headphones");

            var devices = new List<AudioDeviceInfo>
            {
                Dev("{spk}", "Speakers", 0.5f, isDefault: true),
                Dev("{hp}", "Headphones", 0.5f),
                Dev("{tv}", "HDMI TV", 0.5f),
            };
            Assert.AreEqual("{hp}", RadialWheel.PickOutput(devices, true, "{spk}")!.Id, "Headphones slice picks the headphones");
            Assert.IsTrue(RadialWheel.PickOutput(devices, false, "{spk}") == null, "Already on speakers: nothing to do");
            Assert.AreEqual("{spk}", RadialWheel.PickOutput(devices, false, "{hp}")!.Id, "From headphones to the first speaker");
            Assert.IsTrue(RadialWheel.PickOutput(devices.Where(d => d.Id != "{hp}"), true, "{spk}") == null, "No headphones connected");
        }

        private static void Test_IslandPlacement()
        {
            // 1920 px wide main screen at 100 %: a 420 DIP window is centred, 6 DIP below the top.
            Assert.AreEqual((750, 6), IslandPlacement.TopCenter(0, 0, 1920, 1.0, 420, 6));
            // 150 %: the window is 630 px wide and the gap 9 px.
            Assert.AreEqual((645, 9), IslandPlacement.TopCenter(0, 0, 1920, 1.5, 420, 6));
            // A second screen to the right of the first, with a taskbar at the top (work area starts 48 px down).
            Assert.AreEqual((1920 + 750, 48 + 6), IslandPlacement.TopCenter(1920, 48, 1920, 1.0, 420, 6));
            // A screen left of the main one has negative coordinates.
            Assert.AreEqual((-1920 + 750, 6), IslandPlacement.TopCenter(-1920, 0, 1920, 1.0, 420, 6));
            // Nonsense input does not escape.
            Assert.AreEqual((750, 6), IslandPlacement.TopCenter(0, 0, 1920, 0, 420, 6), "Scale 0 falls back to 100 %");
            Assert.AreEqual(200, IslandPlacement.TopCenter(0, 0, 1920, 1.0, 420, 99999).Y, "Offset is capped");

            Assert.AreEqual("Cursor", IslandScreenMode.Normalize("cursor"));
            Assert.AreEqual("Primary", IslandScreenMode.Normalize("whatever"));
            Assert.AreEqual("Primary", IslandScreenMode.Normalize(null));
            var d = new DynamicIslandSettings();
            Assert.IsTrue(d.ShowRest, "The resting pill is the default look");
            Assert.AreEqual("Primary", d.ScreenMode);
        }

        private static void Test_Rescan()
        {
            // Real endpoint enumerator: after a rescan the same devices must be there and listeners must hear about it.
            using var svc = new AudioDeviceService(new SettingsManager(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qas_rescan_" + Guid.NewGuid().ToString("N"))));
            var before = svc.GetActiveDevices(EDataFlow.eRender).Select(d => d.Id).OrderBy(x => x).ToList();
            int changed = 0;
            svc.DevicesChanged += (_, _) => changed++;

            svc.Rescan();
            svc.Rescan();   // twice in a row must be harmless

            var after = svc.GetActiveDevices(EDataFlow.eRender).Select(d => d.Id).OrderBy(x => x).ToList();
            Assert.AreEqual(before.Count, after.Count, "Same number of playback devices after a rescan");
            Assert.IsTrue(before.SequenceEqual(after), "Same devices after a rescan");
            Assert.IsTrue(changed >= 2, "Listeners are told after every rescan");
        }

        private static void Test_Island_Hover()
        {
            var t = new DateTime(2026, 11, 12, 9, 0, 0, DateTimeKind.Utc);
            var m = new IslandStateMachine();
            Assert.IsTrue(m.NextDeadline == null, "Nothing pending while idle: no polling");

            m.PointerEntered(t);
            m.Tick(t.AddMilliseconds(100));
            Assert.AreEqual(IslandState.Rest, m.State, "Not yet: the pointer must rest for 150 ms");
            m.Tick(t.AddMilliseconds(150));
            Assert.AreEqual(IslandState.Peek, m.State);

            m.PointerLeft(t.AddSeconds(1));
            m.Tick(t.AddSeconds(1).AddMilliseconds(399));
            Assert.AreEqual(IslandState.Peek, m.State, "Stays open for 400 ms after leaving");
            m.PointerEntered(t.AddSeconds(1).AddMilliseconds(399));
            m.Tick(t.AddSeconds(3));
            Assert.AreEqual(IslandState.Peek, m.State, "Coming back cancels the shrink");
            m.PointerLeft(t.AddSeconds(3));
            m.Tick(t.AddSeconds(3).AddMilliseconds(400));
            Assert.AreEqual(IslandState.Rest, m.State);

            var t2 = t.AddMinutes(1);
            m.PointerEntered(t2);
            m.PointerLeft(t2.AddMilliseconds(80));
            m.Tick(t2.AddSeconds(1));
            Assert.AreEqual(IslandState.Rest, m.State, "A brush past is ignored");

            var t3 = t.AddMinutes(2);
            m.PointerEntered(t3, canPeek: false);
            m.Tick(t3.AddSeconds(1));
            Assert.AreEqual(IslandState.Rest, m.State, "The music pill opens its own card: no peek");
        }

        private static void Test_Island_Notice()
        {
            var t = new DateTime(2026, 11, 12, 9, 0, 0, DateTimeKind.Utc);
            var m = new IslandStateMachine();
            var absorbed = new List<IslandNotice>();
            m.NoticeAbsorbed += absorbed.Add;

            m.Notify(new IslandNotice("device", "Playing", "Sony WH-1000XM5"), t);
            Assert.AreEqual(IslandState.Notice, m.State);
            m.Tick(t.AddMilliseconds(2499));
            Assert.AreEqual(IslandState.Notice, m.State);
            m.Tick(t.AddMilliseconds(2500));
            Assert.AreEqual(IslandState.Rest, m.State, "Collapses after 2.5 s");

            m.Notify(new IslandNotice("a", "A", "old"), t);
            m.Notify(new IslandNotice("b", "B", "new"), t.AddSeconds(2));
            Assert.AreEqual("new", m.Notice!.Text);
            m.Tick(t.AddSeconds(4));
            Assert.AreEqual(IslandState.Notice, m.State, "Timer restarted by the newer notice");
            m.Tick(t.AddSeconds(4.6));
            Assert.AreEqual(IslandState.Rest, m.State);

            m.Notify(new IslandNotice("plug", "Connected", "AirPods", ActionLabel: "Use now", ActionDeviceId: "{ap}"), t.AddMinutes(1));
            m.Tick(t.AddMinutes(1).AddSeconds(4.9));
            Assert.AreEqual(IslandState.Notice, m.State, "A notice with a button stays 5 s");
            m.Tick(t.AddMinutes(1).AddSeconds(5));
            Assert.AreEqual(IslandState.Rest, m.State);

            var t2 = t.AddMinutes(2);
            m.Notify(new IslandNotice("x", "X", "y"), t2);
            m.PointerEntered(t2.AddMilliseconds(300));
            Assert.AreEqual(IslandState.Peek, m.State, "Pointer entering during a notice turns it into a peek");
            m.Tick(t2.AddSeconds(10));
            Assert.AreEqual(IslandState.Peek, m.State, "The auto-collapse timer is gone");

            m.Notify(new IslandNotice("vol", "Volume", "40%"), t2.AddSeconds(11));
            Assert.AreEqual(IslandState.Peek, m.State, "A notice never interrupts a peek");
            Assert.AreEqual(1, absorbed.Count);

            m.Reset();
            for (int i = 0; i < 10; i++) m.Notify(new IslandNotice("k", "K", "n" + i), t2.AddMinutes(1).AddMilliseconds(i * 50));
            Assert.AreEqual("n9", m.Notice!.Text, "A burst keeps only the newest");
            Assert.AreEqual(IslandState.Notice, m.State);

            // The full panel: a click opens it from any shape, hovering and notices do not disturb it, closing returns to rest.
            var t3 = t2.AddMinutes(5);
            m.Reset();
            m.Click(t3);
            Assert.AreEqual(IslandState.Panel, m.State);
            Assert.IsTrue(m.NextDeadline == null, "No timers while the panel is open");
            m.PointerEntered(t3.AddSeconds(1));
            m.PointerLeft(t3.AddSeconds(2));
            m.Tick(t3.AddSeconds(30));
            Assert.AreEqual(IslandState.Panel, m.State, "Moving the pointer does not close the panel");
            int before = absorbed.Count;
            m.Notify(new IslandNotice("vol", "Volume", "10%"), t3.AddSeconds(31));
            Assert.AreEqual(IslandState.Panel, m.State, "A notice does not interrupt the panel");
            Assert.AreEqual(before + 1, absorbed.Count);
            m.ClosePanel();
            Assert.AreEqual(IslandState.Rest, m.State);
            m.Notify(new IslandNotice("n", "N", "m"), t3.AddMinutes(1));
            m.Click(t3.AddMinutes(1).AddSeconds(1));
            Assert.AreEqual(IslandState.Panel, m.State, "Clicking during a notice opens the panel");
            Assert.IsTrue(m.Notice == null && m.NextDeadline == null, "...and cancels the notice timer");
        }

        private static void Test_DeviceChanges()
        {
            AudioDeviceInfo Out(string id, string name) => Dev(id, name, 0.5f);
            AudioDeviceInfo In(string id, string name) =>
                new(id, name, name, EDataFlow.eCapture, DeviceState.Active, false, false, 0.5f, false, false, null, null, false);

            var det = new DeviceChangeDetector();
            var spk = Out("{spk}", "Speakers");
            var mic = In("{mic}", "Blue Yeti");

            Assert.AreEqual(0, det.Update([spk, mic], "{spk}", "{mic}").Count, "The first snapshot only primes: no start-up noise");
            Assert.AreEqual(0, det.Update([spk, mic], "{spk}", "{mic}").Count, "A rescan that finds the same devices says nothing");

            var ap = Out("{ap}", "AirPods Pro");
            var plug = det.Update([spk, mic, ap], "{spk}", "{mic}");
            Assert.AreEqual(1, plug.Count);
            Assert.AreEqual(DeviceChangeKind.Plugged, plug[0].Kind);
            Assert.AreEqual("AirPods Pro", plug[0].Name);

            var det2 = new DeviceChangeDetector();
            det2.Update([spk], "{spk}", null);
            var auto = det2.Update([spk, ap], "{ap}", null);
            Assert.AreEqual(1, auto.Count, "Windows switched by itself: only the default announcement");
            Assert.AreEqual(DeviceChangeKind.DefaultChanged, auto[0].Kind);
            Assert.AreEqual("AirPods Pro", auto[0].Name);

            det.Update([spk, mic, ap], "{ap}", "{mic}");
            var unplug = det.Update([spk, mic], "{spk}", "{mic}");
            Assert.AreEqual(1, unplug.Count, "Unplug + default move is one announcement");
            Assert.AreEqual(DeviceChangeKind.UnpluggedWasDefault, unplug[0].Kind);
            Assert.AreEqual("AirPods Pro", unplug[0].Name);
            Assert.AreEqual("Speakers", unplug[0].ReplacementName);

            det.Update([spk, mic, ap], "{spk}", "{mic}");
            Assert.AreEqual(0, det.Update([spk, mic], "{spk}", "{mic}").Count, "Unplugging something not in use is silent");

            var mic2 = In("{mic2}", "Headset mic");
            det.Update([spk, mic, mic2], "{spk}", "{mic}");
            var micChange = det.Update([spk, mic, mic2], "{spk}", "{mic2}");
            Assert.AreEqual(1, micChange.Count);
            Assert.AreEqual(EDataFlow.eCapture, micChange[0].Flow);
            Assert.AreEqual("Headset mic", micChange[0].Name);

            for (int i = 0; i < 10; i++)
            {
                Assert.AreEqual(1, det.Update([spk, mic, mic2, ap], "{spk}", "{mic2}").Count, "plug " + i);
                Assert.AreEqual(0, det.Update([spk, mic, mic2], "{spk}", "{mic2}").Count, "unplug (not in use) " + i);
            }
        }

        private static void Test_IslandSettings()
        {
            var d = new DynamicIslandSettings();
            Assert.AreEqual(2.5, d.NoticeSeconds, "Default 2.5 s");
            d.NoticeSeconds = 0.2;
            Assert.AreEqual(1.5, d.NoticeSeconds, "Lower limit 1.5 s");
            d.NoticeSeconds = 99;
            Assert.AreEqual(5.0, d.NoticeSeconds, "Upper limit 5 s");
            d.NoticeSeconds = double.NaN;
            Assert.AreEqual(2.5, d.NoticeSeconds, "NaN falls back to the default");
            Assert.IsTrue(d.NoticeDeviceChange && d.NoticePlugUnplug, "Every notice type is on by default");

            var h = new HotkeysSettings();
            Assert.AreEqual("A", h.IslandQuickSwitch.Key);
            Assert.IsTrue(h.IslandQuickSwitch.Modifiers.SequenceEqual(["Ctrl", "Alt"]));
            Assert.IsFalse(HotkeyHelper.AreChordsEqual(h.IslandQuickSwitch, h.RadialWheel), "No clash with the radial wheel");
            Assert.IsFalse(HotkeyHelper.AreChordsEqual(h.IslandQuickSwitch, h.CycleOutputDevices), "No clash with the cycle shortcut");

            // Everything survives a restart (save to disk, load again).
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qas_island_" + Guid.NewGuid().ToString("N"));
            var mgr = new SettingsManager(dir);
            var cfg = mgr.CurrentSettings;
            cfg.DynamicIsland.ScreenMode = "Cursor";
            cfg.DynamicIsland.NoticeSeconds = 4;
            cfg.DynamicIsland.NoticePlugUnplug = false;
            cfg.DynamicIsland.ShowRest = false;
            cfg.Devices.FavoriteRenderDeviceIds.Add("{fav}");
            cfg.Hotkeys.IslandQuickSwitch = new HotkeyBinding(["Ctrl", "Shift"], "J", true);
            mgr.SaveSettingsAsync(cfg).GetAwaiter().GetResult();

            var reloaded = new SettingsManager(dir).CurrentSettings;
            Assert.AreEqual("Cursor", reloaded.DynamicIsland.ScreenMode);
            Assert.AreEqual(4.0, reloaded.DynamicIsland.NoticeSeconds);
            Assert.IsFalse(reloaded.DynamicIsland.NoticePlugUnplug);
            Assert.IsFalse(reloaded.DynamicIsland.ShowRest);
            Assert.IsTrue(reloaded.Devices.FavoriteRenderDeviceIds.Contains("{fav}"));
            Assert.AreEqual("J", reloaded.Hotkeys.IslandQuickSwitch.Key);
        }

        private static void Test_DeviceNames()
        {
            var a = Dev("{a}", "USB Audio", 0.5f);
            var b = Dev("{b}", "USB Audio", 0.5f);
            var c = Dev("{c}", "usb audio", 0.5f);
            var d = Dev("{d}", "Speakers", 0.5f);
            var names = DeviceNames.Disambiguate([a, b, c, d]);
            Assert.AreEqual("USB Audio", names["{a}"], "The first keeps its name");
            Assert.AreEqual("USB Audio (2)", names["{b}"]);
            Assert.AreEqual("usb audio (3)", names["{c}"], "Names are compared ignoring case");
            Assert.AreEqual("Speakers", names["{d}"], "Unique names are untouched");

            var alias = new AudioDeviceInfo("{e}", "Realtek", "Realtek", EDataFlow.eRender, DeviceState.Active, false, false, 0.5f, false, false, "Desk speakers", null, false);
            Assert.AreEqual("Desk speakers", DeviceNames.Disambiguate([alias])["{e}"], "The name the user chose wins");
        }

        private static void Test_Trimmer()
        {
            bool busy = true;
            using var trimmer = new QuickAudioSwitcher.Services.MemoryTrimmer(() => busy, () => { }, TimeSpan.FromMilliseconds(40));
            trimmer.TrimSoon();
            System.Threading.Thread.Sleep(250);
            Assert.AreEqual(0, trimmer.TrimCount, "Nothing is trimmed while a window is in use");

            busy = false;
            for (int i = 0; i < 40 && trimmer.TrimCount == 0; i++) System.Threading.Thread.Sleep(25);
            Assert.AreEqual(1, trimmer.TrimCount, "Once the user is away it trims (it kept retrying while busy)");

            System.Threading.Thread.Sleep(200);
            Assert.AreEqual(1, trimmer.TrimCount, "One trim per request, no endless loop");
        }

        private static void Test_DuckingLifecycle()
        {
            var sessions = new MockAudioSessionService();
            var mgr = NewSettings();                                   // smart ducking is off by default
            using var engine = new SmartDuckingEngine(sessions, mgr, licenseService: new MockLicenseService(LicenseStatus.ProLifetime));
            using var life = new DuckingLifecycle(engine, mgr, new MockLicenseService(LicenseStatus.ProLifetime));
            life.Start();
            Assert.IsFalse(engine.IsRunning, "Disabled: the engine must not run (it would poll 40x/s for nothing)");
            Assert.IsFalse(sessions.IsPeakMonitoringActive, "...and must not keep the peak meters going");

            mgr.CurrentSettings.SmartDucking.Enabled = true;
            mgr.SaveSettings(mgr.CurrentSettings);                     // raises SettingsChanged
            Assert.IsTrue(engine.IsRunning, "Switched on in Settings -> it starts");
            Assert.IsTrue(sessions.IsPeakMonitoringActive);

            mgr.CurrentSettings.SmartDucking.Enabled = false;
            mgr.SaveSettings(mgr.CurrentSettings);
            Assert.IsFalse(engine.IsRunning, "Switched off -> it stops again");
            Assert.IsFalse(sessions.IsPeakMonitoringActive, "...and gives the peak measuring back");

            var freeSessions = new MockAudioSessionService();
            var freeMgr = NewSettings();
            freeMgr.CurrentSettings.SmartDucking.Enabled = true;
            using var freeEngine = new SmartDuckingEngine(freeSessions, freeMgr);
            using var freeLife = new DuckingLifecycle(freeEngine, freeMgr, new MockLicenseService(LicenseStatus.Free));
            freeLife.Start();
            Assert.IsFalse(freeEngine.IsRunning, "Pro feature: a free user never starts it, even with the setting on");
        }

        /// <summary>
        /// Performance probe on the REAL audio stack: what one 500 ms poll of the mic watcher costs. Prints the numbers
        /// (run with --filter ProExtrasTests) and keeps a generous budget so a regression cannot slip in unnoticed.
        /// </summary>
        private static void Test_Perf_MicWatcher()
        {
            using var devices = new AudioDeviceService();
            using var watcher = new MicrophoneWatcher(devices);

            const int rounds = 100;
            watcher.CheckActiveMicrophoneProcesses(); // warm up
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < rounds; i++) watcher.CheckActiveMicrophoneProcesses();
            double total = sw.Elapsed.TotalMilliseconds / rounds;

            sw.Restart();
            for (int i = 0; i < rounds; i++) watcher.ReadConsentStoreRegistry();
            double registry = sw.Elapsed.TotalMilliseconds / rounds;

            watcher.Poll(); // warm up the cached session manager
            sw.Restart();
            for (int i = 0; i < rounds; i++) watcher.Poll();
            double poll = sw.Elapsed.TotalMilliseconds / rounds;

            int keys = 0;
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone"))
            {
                if (k != null) keys = k.GetSubKeyNames().Length;
            }

            Console.WriteLine($"  [perf] mic watcher poll: {total:F2} ms total, {registry:F2} ms of it registry ({keys} app keys) -> full check at 2 Hz = {total * 2 / 10:F2}% of one core");
            Console.WriteLine($"  [perf] mic watcher FAST poll (what the loop runs): {poll:F2} ms -> at 2 Hz = {poll * 2 / 10:F2}% of one core");
            Assert.IsTrue(poll < 25, $"One mic poll must stay cheap, got {poll:F1} ms");
        }

        // ------------------------------------------------------------------ mic lock

        private static (MockAudioDeviceService dev, SettingsManager mgr, MicLevelLock mlock) CreateLock(
            LicenseStatus license = LicenseStatus.ProLifetime, bool enabled = true, Func<DateTime>? clock = null)
        {
            var dev = new MockAudioDeviceService();
            dev.AddDevice(Render("{spk}", "Speakers", isDefault: true));
            dev.AddDevice(Mic("{mic}", "Microphone", 0.30f));
            var mgr = NewSettings();
            mgr.CurrentSettings.Devices.MicLockEnabled = enabled;
            mgr.CurrentSettings.Devices.MicLockLevelPercent = 80;
            // Long debounce: tests call Enforce() themselves instead of racing the timer.
            var mlock = new MicLevelLock(dev, mgr, new MockLicenseService(license), TimeSpan.FromMinutes(5), clock);
            return (dev, mgr, mlock);
        }

        private static float MicVolume(MockAudioDeviceService dev) =>
            dev.GetDefaultDevice(EDataFlow.eCapture, ERole.eMultimedia)!.MasterVolume;

        private static void Test_MicLock_Corrects()
        {
            var (dev, _, mlock) = CreateLock();
            mlock.Enforce();
            Assert.AreEqual(0.80f, MicVolume(dev), "Drifted mic is put back at the locked level");
            Assert.AreEqual(1, mlock.CorrectionCount);

            mlock.Enforce();
            Assert.AreEqual(1, mlock.CorrectionCount, "Already at the level -> nothing to do");

            dev.SetMasterVolume("{mic}", 0.795f);               // within 1%: ignore the jitter
            mlock.Enforce();
            Assert.AreEqual(1, mlock.CorrectionCount, "Tiny differences are left alone");
            mlock.Dispose();
        }

        private static void Test_MicLock_Scope()
        {
            var (dev, mgr, mlock) = CreateLock();
            dev.SetMasterVolume("{spk}", 0.10f);
            mlock.Enforce();
            Assert.AreEqual(0.10f, dev.GetDefaultDevice(EDataFlow.eRender)!.MasterVolume, "Never touches speakers");
            mlock.Dispose();

            var (dev2, _, off) = CreateLock(enabled: false);
            off.Enforce();
            Assert.AreEqual(0.30f, MicVolume(dev2), "Setting off -> the mic is left alone");
            off.Dispose();

            var (dev3, _, free) = CreateLock(LicenseStatus.Free);
            free.Enforce();
            Assert.AreEqual(0.30f, MicVolume(dev3), "Pro feature: free users are not affected");
            free.Dispose();

            mgr.CurrentSettings.Devices.MicLockLevelPercent = 400;
            Assert.AreEqual(1.0f, new MicLevelLock(dev, mgr).TargetLevel, "Target is clamped to 100%");
        }

        private static void Test_MicLock_StepSnapping()
        {
            // Hardware that only takes discrete steps: asking for 80% reads back 77%. That must settle, not loop.
            var (dev, _, mlock) = CreateLock();
            mlock.Enforce();                                    // 30% -> asks for 80%
            dev.SetMasterVolume("{mic}", 0.77f);                // the device snaps to its nearest step
            mlock.Enforce();                                    // 3% off: one more attempt
            dev.SetMasterVolume("{mic}", 0.77f);                // ...and it lands on the same step again
            int settled = mlock.CorrectionCount;
            for (int i = 0; i < 5; i++) mlock.Enforce();
            Assert.AreEqual(settled, mlock.CorrectionCount, "A device that cannot go closer must not be chased forever");
            Assert.IsTrue(settled <= 2, $"At most two attempts, got {settled}");

            dev.SetMasterVolume("{mic}", 0.30f);                // a real change (an app dragged it down) is still fixed
            mlock.Enforce();
            Assert.AreEqual(0.80f, MicVolume(dev), "Real drift is still corrected");

            // Within 2% counts as "there" (0.79 is fine)
            dev.SetMasterVolume("{mic}", 0.79f);
            int before = mlock.CorrectionCount;
            mlock.Enforce();
            Assert.AreEqual(before, mlock.CorrectionCount, "Within 2% is left alone");
            mlock.Dispose();
        }

        private static void Test_MicLock_BackOff()
        {
            var now = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
            var (dev, _, mlock) = CreateLock(clock: () => now);

            // An app keeps dragging the level down right after every correction.
            for (int i = 0; i < MicLevelLock.MaxCorrectionsPerWindow; i++)
            {
                dev.SetMasterVolume("{mic}", 0.30f);
                mlock.Enforce();
                now = now.AddMilliseconds(100);
            }
            Assert.AreEqual(MicLevelLock.MaxCorrectionsPerWindow, mlock.CorrectionCount);

            dev.SetMasterVolume("{mic}", 0.30f);
            mlock.Enforce();
            Assert.AreEqual(0.30f, MicVolume(dev), "Too many corrections in a few seconds -> stop fighting");
            Assert.AreEqual(MicLevelLock.MaxCorrectionsPerWindow, mlock.CorrectionCount);

            now = now.Add(MicLevelLock.BackOff).AddSeconds(1);
            mlock.Enforce();
            Assert.AreEqual(0.80f, MicVolume(dev), "After the back-off the lock works again");
            mlock.Dispose();
        }
    }
}
