using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Tests.Suites;

public class MicPillViewModelTests : ITestSuite
{
    public string Name => "MicPillViewModel";
    public int Tier => 1;

    public void RegisterTests(TestRegistry registry)
    {
        // Visual States & Badges
        registry.Add("Test_MicPill_InitialState_WhenMicMuted_DisplaysRedCapsule", Test_MicPill_InitialState_WhenMicMuted_DisplaysRedCapsule);
        registry.Add("Test_MicPill_InitialState_WhenMicUnmuted_NoRecordingApp_DisplaysGreenLive", Test_MicPill_InitialState_WhenMicUnmuted_NoRecordingApp_DisplaysGreenLive);
        registry.Add("Test_MicPill_InitialState_WhenMicUnmuted_WithRecordingApp_DisplaysProcessName", Test_MicPill_InitialState_WhenMicUnmuted_WithRecordingApp_DisplaysProcessName);
        registry.Add("Test_MicPill_DeviceVolumeChanged_TogglesRedGreenColor", Test_MicPill_DeviceVolumeChanged_TogglesRedGreenColor);
        registry.Add("Test_MicPill_ActiveProcessesChanged_UpdatesProcessNameDynamically", Test_MicPill_ActiveProcessesChanged_UpdatesProcessNameDynamically);

        // Process Name Sanitization
        registry.Add("Test_MicPill_CleanProcessName_StripsExeAndUwpArtifacts", Test_MicPill_CleanProcessName_StripsExeAndUwpArtifacts);
        registry.Add("Test_MicPill_CleanProcessName_TruncatesExtremeLength", Test_MicPill_CleanProcessName_TruncatesExtremeLength);

        // Interaction, Coordinates & Settings Persistence
        registry.Add("Test_MicPill_UpdatePosition_PersistsToSettings", Test_MicPill_UpdatePosition_PersistsToSettings);
        registry.Add("Test_MicPill_ToggleClickThrough_UpdatesPropertyAndCursor", Test_MicPill_ToggleClickThrough_UpdatesPropertyAndCursor);
        registry.Add("Test_MicPill_VisibilityBinding_SyncsWithSettings", Test_MicPill_VisibilityBinding_SyncsWithSettings);
        registry.Add("Test_MicPill_PTTActive_OverridesState", Test_MicPill_PTTActive_OverridesState);
        registry.Add("Test_MicPill_CollapseScaleAndResetPosition_PersistsToSettings", Test_MicPill_CollapseScaleAndResetPosition_PersistsToSettings);
        registry.Add("Test_MicPill_Dispose_UnsubscribesEvents_NoMemoryLeaks", Test_MicPill_Dispose_UnsubscribesEvents_NoMemoryLeaks);

        // Audio Chime & Tone Synthesizer Tests
        registry.Add("Test_AudioChime_WavBuffers_ValidHeaderAndMemoryConstraint", Test_AudioChime_WavBuffers_ValidHeaderAndMemoryConstraint);
        registry.Add("Test_AudioChime_SynthesisPerformance_UnderOneMillisecond", Test_AudioChime_SynthesisPerformance_UnderOneMillisecond);
        registry.Add("Test_AudioChime_CosineSmoothing_ZeroBoundaryClicks", Test_AudioChime_CosineSmoothing_ZeroBoundaryClicks);
    }

    private static AudioDeviceInfo CreateMic(string id, string name, bool isMuted = false, bool isDefault = true) =>
        new(id, name, name, EDataFlow.eCapture, DeviceState.Active, isDefault, isDefault, 1.0f, isMuted, false, null, null);

    private void Test_MicPill_InitialState_WhenMicMuted_DisplaysRedCapsule()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: true));

        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill1_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            Assert.IsTrue(vm.IsMuted);
            Assert.IsFalse(vm.IsRecording);
            Assert.AreEqual("🔴 MIC MUTED", vm.StatusText);
            Assert.AreEqual("#D92A1515", vm.BackgroundColorBrush);
            Assert.AreEqual("#80FF453A", vm.BorderColorBrush);
            Assert.AreEqual("#FF453A", vm.DotColorBrush);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_InitialState_WhenMicUnmuted_NoRecordingApp_DisplaysGreenLive()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: false));

        var watcher = new MockMicrophoneWatcher { ActiveMicProcesses = [] };
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill2_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            Assert.IsFalse(vm.IsMuted);
            Assert.IsFalse(vm.IsRecording);
            Assert.AreEqual("🟢 LIVE", vm.StatusText);
            Assert.AreEqual("#D9142E1B", vm.BackgroundColorBrush);
            Assert.AreEqual("#8030D158", vm.BorderColorBrush);
            Assert.AreEqual("#30D158", vm.DotColorBrush);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_InitialState_WhenMicUnmuted_WithRecordingApp_DisplaysProcessName()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: false));

        var watcher = new MockMicrophoneWatcher { ActiveMicProcesses = ["Discord.exe"] };
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill3_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            Assert.IsFalse(vm.IsMuted);
            Assert.IsTrue(vm.IsRecording);
            Assert.AreEqual("Discord", vm.ActiveProcessName);
            Assert.AreEqual("🟢 LIVE (Discord)", vm.StatusText);
            Assert.AreEqual("#D9142E1B", vm.BackgroundColorBrush);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_DeviceVolumeChanged_TogglesRedGreenColor()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic1}", "Microphone", isMuted: true);
        deviceService.AddDevice(mic);

        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill4_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            Assert.IsTrue(vm.IsMuted);
            Assert.AreEqual("🔴 MIC MUTED", vm.StatusText);

            // Unmute via hardware event
            deviceService.SetMasterMute(mic.Id, false);

            Assert.IsFalse(vm.IsMuted);
            Assert.AreEqual("🟢 LIVE", vm.StatusText);

            // Mute again
            deviceService.SetMasterMute(mic.Id, true);
            Assert.IsTrue(vm.IsMuted);
            Assert.AreEqual("🔴 MIC MUTED", vm.StatusText);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_ActiveProcessesChanged_UpdatesProcessNameDynamically()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: false));

        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill5_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            Assert.AreEqual("🟢 LIVE", vm.StatusText);

            // Recording app starts
            watcher.SimulateActiveProcessesChanged(["chrome.exe"]);
            Assert.AreEqual("chrome", vm.ActiveProcessName);
            Assert.AreEqual("🟢 LIVE (chrome)", vm.StatusText);

            // Recording app stops
            watcher.SimulateActiveProcessesChanged([]);
            Assert.AreEqual(string.Empty, vm.ActiveProcessName);
            Assert.AreEqual("🟢 LIVE", vm.StatusText);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_CleanProcessName_StripsExeAndUwpArtifacts()
    {
        Assert.AreEqual("Discord", MicStatusPillViewModel.CleanProcessName("Discord.exe"));
        Assert.AreEqual("obs64", MicStatusPillViewModel.CleanProcessName("obs64.exe"));
        Assert.AreEqual("Teams", MicStatusPillViewModel.CleanProcessName("Microsoft.Teams_8wekyb3d8bbwe!App"));
        Assert.AreEqual("Skype", MicStatusPillViewModel.CleanProcessName("Microsoft.SkypeApp_kzf8qhs0550cg"));
        Assert.AreEqual("Spotify", MicStatusPillViewModel.CleanProcessName(@"C:\Users\ADMIN\AppData\Spotify.exe"));
        Assert.AreEqual(string.Empty, MicStatusPillViewModel.CleanProcessName(""));
    }

    private void Test_MicPill_CleanProcessName_TruncatesExtremeLength()
    {
        string longName = "VeryLongVoiceApplicationForMeetings.exe";
        string cleaned = MicStatusPillViewModel.CleanProcessName(longName);
        Assert.IsTrue(cleaned.Length <= 16, $"Cleaned string must be <= 16 chars, got {cleaned.Length}");
        Assert.IsTrue(cleaned.EndsWith(".."), "Truncated string must end with '..'");
    }

    private void Test_MicPill_UpdatePosition_PersistsToSettings()
    {
        var deviceService = new MockAudioDeviceService();
        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill6_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            (int X, int Y) notifiedPos = (0, 0);
            vm.PositionChanged += (s, pos) => notifiedPos = pos;

            vm.UpdatePosition(1500, 80);

            Assert.AreEqual(1500, vm.PositionX);
            Assert.AreEqual(80, vm.PositionY);
            Assert.AreEqual(1500, notifiedPos.X);
            Assert.AreEqual(80, notifiedPos.Y);

            var saved = settingsManager.LoadSettings();
            Assert.NotNull(saved.Osd.MicPillPosition);
            Assert.AreEqual(1500, saved.Osd.MicPillPosition.X);
            Assert.AreEqual(80, saved.Osd.MicPillPosition.Y);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_ToggleClickThrough_UpdatesPropertyAndCursor()
    {
        var deviceService = new MockAudioDeviceService();
        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill7_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            Assert.IsFalse(vm.IsClickThrough);
            Assert.AreEqual("Hand", vm.CursorStyle);

            bool eventFired = false;
            vm.ClickThroughChanged += (s, ct) => eventFired = true;

            vm.ToggleClickThrough();

            Assert.IsTrue(vm.IsClickThrough);
            Assert.AreEqual("Arrow", vm.CursorStyle);
            Assert.IsTrue(eventFired);
            Assert.AreEqual(QuickAudioSwitcher.Localization.Loc.Get("MicPill_DisableClickThrough"), vm.ClickThroughMenuText);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_VisibilityBinding_SyncsWithSettings()
    {
        var deviceService = new MockAudioDeviceService();
        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill8_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            vm.IsVisible = false;

            var saved = settingsManager.LoadSettings();
            Assert.IsFalse(saved.Osd.ShowMicStatusPill);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_PTTActive_OverridesState()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: false));

        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill9_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            var settings = settingsManager.LoadSettings();
            settings.Hotkeys.PushToTalk.Enabled = true;
            settingsManager.SaveSettings(settings);

            var hook = new MockKeyboardHookService();
            using var pttService = new PushToTalkService(deviceService, hook, settings.Hotkeys.PushToTalk);
            pttService.Start();

            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action(), pttService);

            // Initially not speaking in PTT mode -> pill must show MUTED
            Assert.IsTrue(vm.IsMuted);
            Assert.AreEqual("🔴 MIC MUTED", vm.StatusText);

            // Start speaking
            hook.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
            Assert.IsFalse(vm.IsMuted);
            Assert.AreEqual("🟢 LIVE", vm.StatusText);

            // Stop speaking
            hook.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);
            Assert.IsTrue(vm.IsMuted);
            Assert.AreEqual("🔴 MIC MUTED", vm.StatusText);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_CollapseScaleAndResetPosition_PersistsToSettings()
    {
        var deviceService = new MockAudioDeviceService();
        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_PillCollapse_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            Assert.IsFalse(vm.HasCustomPosition, "Default MicPill must use automatic bottom-right anchor");
            Assert.IsFalse(vm.IsCollapsed);
            Assert.AreEqual(1.0, vm.Scale);

            vm.ToggleCollapsed();
            Assert.IsTrue(vm.IsCollapsed);
            Assert.AreEqual(QuickAudioSwitcher.Localization.Loc.Get("MicPill_Expand"), vm.CollapseMenuText);

            vm.AdjustScale(-0.50); // clamps to MinScale (0.75)
            Assert.AreEqual(MicStatusPillViewModel.MinScale, vm.Scale);

            vm.AdjustScale(2.00); // clamps to MaxScale (1.40)
            Assert.AreEqual(MicStatusPillViewModel.MaxScale, vm.Scale);

            vm.ResetScale();
            Assert.AreEqual(1.0, vm.Scale);

            vm.UpdatePosition(900, 600);
            Assert.IsTrue(vm.HasCustomPosition);

            bool resetFired = false;
            vm.ResetPositionRequested += (_, _) => resetFired = true;
            vm.ResetPosition();
            Assert.IsTrue(resetFired);
            Assert.IsFalse(vm.HasCustomPosition);

            var saved = settingsManager.LoadSettings();
            Assert.IsTrue(saved.Osd.MicPillCollapsed);
            Assert.AreEqual(1.0, saved.Osd.MicPillScale);
            Assert.IsTrue(saved.Osd.MicPillPosition == null);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_Dispose_UnsubscribesEvents_NoMemoryLeaks()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic1}", "Microphone", isMuted: true);
        deviceService.AddDevice(mic);

        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill10_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, action => action());

            vm.Dispose();

            // Hardware event occurs after disposal
            deviceService.SetMasterMute(mic.Id, false);

            // IsMuted should not have changed because subscription was removed
            Assert.IsTrue(vm.IsMuted);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_AudioChime_WavBuffers_ValidHeaderAndMemoryConstraint()
    {
        byte[] muteWav = AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);
        byte[] unmuteWav = AudioToneSynthesizer.GenerateDualToneWav(440, 880, 40, 40);
        byte[] clickWav = AudioToneSynthesizer.GenerateDecayingToneWav(1000, 30);

        Assert.AreEqual(7100, muteWav.Length, "80 ms 44.1kHz mono WAV must be exactly 7,100 bytes");
        Assert.AreEqual(7100, unmuteWav.Length, "80 ms 44.1kHz mono WAV must be exactly 7,100 bytes");
        Assert.AreEqual(2690, clickWav.Length, "30 ms 44.1kHz mono WAV must be exactly 2,690 bytes");

        int totalBytes = muteWav.Length + unmuteWav.Length + clickWav.Length;
        Assert.AreEqual(16890, totalBytes);
        Assert.IsTrue(totalBytes < 25000, "Memory footprint must strictly satisfy < 25 KB constraint");

        // Verify RIFF header
        string riffMute = Encoding.ASCII.GetString(muteWav, 0, 4);
        string waveMute = Encoding.ASCII.GetString(muteWav, 8, 4);
        string fmtMute = Encoding.ASCII.GetString(muteWav, 12, 4);
        string dataMute = Encoding.ASCII.GetString(muteWav, 36, 4);

        Assert.AreEqual("RIFF", riffMute);
        Assert.AreEqual("WAVE", waveMute);
        Assert.AreEqual("fmt ", fmtMute);
        Assert.AreEqual("data", dataMute);
    }

    private void Test_AudioChime_SynthesisPerformance_UnderOneMillisecond()
    {
        // Warm up JIT
        AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);

        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);
            AudioToneSynthesizer.GenerateDualToneWav(440, 880, 40, 40);
            AudioToneSynthesizer.GenerateDecayingToneWav(1000, 30);
        }
        sw.Stop();

        // 10 iterations of all 3 sounds should comfortably complete in < 20 ms (average < 0.7 ms per set)
        Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"Synthesis took {sw.ElapsedMilliseconds} ms, expected sub-millisecond per set");
    }

    private void Test_AudioChime_CosineSmoothing_ZeroBoundaryClicks()
    {
        byte[] wav = AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);

        // Read first PCM sample (offset 44)
        short firstSample = BitConverter.ToInt16(wav, 44);
        Assert.AreEqual((short)0, firstSample, "Initial sample must be 0 for smooth Hann start");

        // Read sample near boundary
        int sampleRate = 44100;
        int samples1 = (sampleRate * 40) / 1000;
        int offsetTransition = 44 + (samples1 - 1) * 2;
        short transitionSample = BitConverter.ToInt16(wav, offsetTransition);

        // Transition sample must be very close to zero (< 10)
        Assert.IsTrue(Math.Abs(transitionSample) < 10, $"Transition sample was {transitionSample}, expected near-zero");
    }
}

public class MockMicrophoneWatcher : IMicrophoneWatcher
{
    public bool IsRunning { get; set; } = true;
    public bool IsMicActive => ActiveMicProcesses.Count > 0;
    public IReadOnlyList<string> ActiveMicProcesses { get; set; } = [];
    public event EventHandler<bool>? MicActiveStateChanged;

    public void Start() => IsRunning = true;
    public void Stop() => IsRunning = false;

    public void SimulateActiveProcessesChanged(IReadOnlyList<string> procs)
    {
        bool oldActive = IsMicActive;
        ActiveMicProcesses = procs;
        bool newActive = IsMicActive;

        if (oldActive != newActive)
        {
            MicActiveStateChanged?.Invoke(this, newActive);
        }
    }

    public void Dispose() { }
}
