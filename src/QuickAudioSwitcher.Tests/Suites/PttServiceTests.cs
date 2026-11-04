using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites;

public class PttServiceTests : ITestSuite
{
    public string Name => "PttService";
    public int Tier => 1;

    public void RegisterTests(TestRegistry registry)
    {
        // PTT Configuration & Setup
        registry.Add("Test_Ptt_SettingsDefaults_Verified", Test_Ptt_SettingsDefaults_Verified);
        registry.Add("Test_Ptt_Start_WhenDisabled_ReturnsFalse", Test_Ptt_Start_WhenDisabled_ReturnsFalse);
        registry.Add("Test_Ptt_InitialActivation_MutesDefaultMicrophone", Test_Ptt_InitialActivation_MutesDefaultMicrophone);

        // State Transitions & Typematic Repeat Suppression
        registry.Add("Test_Ptt_KeyDown_UnmutesMicrophone", Test_Ptt_KeyDown_UnmutesMicrophone);
        registry.Add("Test_Ptt_KeyUp_MutesMicrophone", Test_Ptt_KeyUp_MutesMicrophone);
        registry.Add("Test_Ptt_TypematicRepeat_KeyDown_Suppressed", Test_Ptt_TypematicRepeat_KeyDown_Suppressed);

        // Audio Chime Integration
        registry.Add("Test_Ptt_UnmuteAndMuteChimes_TriggeredCorrectly", Test_Ptt_UnmuteAndMuteChimes_TriggeredCorrectly);
        registry.Add("Test_Ptt_ChimesSuppressed_WhenPlayChimeFalse", Test_Ptt_ChimesSuppressed_WhenPlayChimeFalse);

        // Key Resolution & Reset State
        registry.Add("Test_Ptt_ResolveVkCode_Mappings", Test_Ptt_ResolveVkCode_Mappings);
        registry.Add("Test_Ptt_ResetState_EnforcesMute", Test_Ptt_ResetState_EnforcesMute);
        registry.Add("Test_Ptt_DefaultDeviceChanged_EnforcesCurrentPttState", Test_Ptt_DefaultDeviceChanged_EnforcesCurrentPttState);

        // Keyboard Hook Engine Unit Tests
        registry.Add("Test_KeyboardHook_TypematicRepeatSuppression_OnlyFirstKeyDownFires", Test_KeyboardHook_TypematicRepeatSuppression_OnlyFirstKeyDownFires);
        registry.Add("Test_KeyboardHook_SwallowTargetKey_PassesNonTargetKeys", Test_KeyboardHook_SwallowTargetKey_PassesNonTargetKeys);

        // Session Lock Watcher & Auto-Mute Integration
        registry.Add("Test_SessionLock_AutoMutesMicrophone", Test_SessionLock_AutoMutesMicrophone);
        registry.Add("Test_SessionUnlock_RestoresMic_WhenEnabledAndPttDisabled", Test_SessionUnlock_RestoresMic_WhenEnabledAndPttDisabled);
        registry.Add("Test_SessionUnlock_KeepsMicMuted_WhenPttEnabled", Test_SessionUnlock_KeepsMicMuted_WhenPttEnabled);

        // Lifecycle & Concurrency
        registry.Add("Test_Ptt_Stop_DisengagesAndResets", Test_Ptt_Stop_DisengagesAndResets);
        registry.Add("Test_Ptt_HighFrequencyStress_ConcurrentKeyPresses", Test_Ptt_HighFrequencyStress_ConcurrentKeyPresses);
    }

    private static AudioDeviceInfo CreateMic(string id, string name, bool isMuted = false, bool isDefault = true) =>
        new(id, name, name, EDataFlow.eCapture, DeviceState.Active, isDefault, isDefault, 1.0f, isMuted, false, null, null);

    private void Test_Ptt_SettingsDefaults_Verified()
    {
        var settings = new PushToTalkSettings();
        Assert.IsFalse(settings.Enabled);
        Assert.AreEqual("Capital", settings.TriggerKey);
        Assert.IsTrue(settings.SuppressKey);
        Assert.IsTrue(settings.PlayChime);

        var general = new GeneralSettings();
        Assert.IsTrue(general.AutoMuteOnLock);
        Assert.IsTrue(general.RestoreMicOnUnlock);
        Assert.IsTrue(general.PlayChimeOnMuteToggle);
    }

    private void Test_Ptt_Start_WhenDisabled_ReturnsFalse()
    {
        var deviceService = new MockAudioDeviceService();
        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = false };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);

        bool started = pttService.Start();
        Assert.IsFalse(started);
        Assert.IsFalse(pttService.IsPttActive);
    }

    private void Test_Ptt_InitialActivation_MutesDefaultMicrophone()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: false));

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital" };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);

        bool started = pttService.Start();
        Assert.IsTrue(started);
        Assert.IsFalse(pttService.IsPttActive);

        var currentMic = deviceService.GetDefaultDevice(EDataFlow.eCapture);
        Assert.NotNull(currentMic);
        Assert.IsTrue(currentMic!.IsMuted, "PTT start should default the capture line to MUTED");
    }

    private void Test_Ptt_KeyDown_UnmutesMicrophone()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: true));

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital" };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        bool eventFired = false;
        bool speakingState = false;
        pttService.PttStateChanged += (s, active) =>
        {
            eventFired = true;
            speakingState = active;
        };

        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);

        Assert.IsTrue(eventFired);
        Assert.IsTrue(speakingState);
        Assert.IsTrue(pttService.IsPttActive);

        var currentMic = deviceService.GetDefaultDevice(EDataFlow.eCapture);
        Assert.NotNull(currentMic);
        Assert.IsFalse(currentMic!.IsMuted, "PTT key-down must unmute the microphone");
    }

    private void Test_Ptt_KeyUp_MutesMicrophone()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: true));

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital" };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        // 1. Press Down
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
        Assert.IsTrue(pttService.IsPttActive);

        // 2. Release Up
        bool releaseFired = false;
        pttService.PttStateChanged += (s, active) =>
        {
            if (!active) releaseFired = true;
        };

        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);

        Assert.IsTrue(releaseFired);
        Assert.IsFalse(pttService.IsPttActive);

        var currentMic = deviceService.GetDefaultDevice(EDataFlow.eCapture);
        Assert.NotNull(currentMic);
        Assert.IsTrue(currentMic!.IsMuted, "PTT key-up must immediately mute the microphone");
    }

    private void Test_Ptt_TypematicRepeat_KeyDown_Suppressed()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: true));

        var hookService = new MockKeyboardHookService();
        var chimeService = new MockAudioChimeService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital", PlayChime = true };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings, chimeService);
        pttService.Start();

        int stateChangeCount = 0;
        pttService.PttStateChanged += (s, active) =>
        {
            if (active) stateChangeCount++;
        };

        // Simulate initial KeyDown
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);

        // Simulate 10 rapid typematic auto-repeat KeyDown events from the OS
        for (int i = 0; i < 10; i++)
        {
            hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
        }

        Assert.AreEqual(1, stateChangeCount, "Typematic auto-repeats must be suppressed; exactly 1 KeyDown should be processed");
        Assert.AreEqual(1, chimeService.UnmuteChimeCount, "Unmute chime should only play once for the initial key press");
    }

    private void Test_Ptt_UnmuteAndMuteChimes_TriggeredCorrectly()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: true));

        var hookService = new MockKeyboardHookService();
        var chimeService = new MockAudioChimeService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital", PlayChime = true };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings, chimeService);
        pttService.Start();

        // Key down -> Unmute chime
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
        Assert.AreEqual(1, chimeService.UnmuteChimeCount);
        Assert.AreEqual(0, chimeService.MuteChimeCount);

        // Key up -> Mute chime
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);
        Assert.AreEqual(1, chimeService.UnmuteChimeCount);
        Assert.AreEqual(1, chimeService.MuteChimeCount);
    }

    private void Test_Ptt_ChimesSuppressed_WhenPlayChimeFalse()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: true));

        var hookService = new MockKeyboardHookService();
        var chimeService = new MockAudioChimeService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital", PlayChime = false };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings, chimeService);
        pttService.Start();

        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);

        Assert.AreEqual(0, chimeService.UnmuteChimeCount);
        Assert.AreEqual(0, chimeService.MuteChimeCount);
    }

    private void Test_Ptt_ResolveVkCode_Mappings()
    {
        Assert.AreEqual(Win32Native.VK_CAPITAL, PushToTalkService.ResolveVkCode("Capital"));
        Assert.AreEqual(Win32Native.VK_CAPITAL, PushToTalkService.ResolveVkCode("CapsLock"));
        Assert.AreEqual(Win32Native.VK_CAPITAL, PushToTalkService.ResolveVkCode("CAPS_LOCK"));
        Assert.AreEqual(Win32Native.VK_SPACE, PushToTalkService.ResolveVkCode("Space"));
        Assert.AreEqual(Win32Native.VK_SPACE, PushToTalkService.ResolveVkCode("Spacebar"));
        Assert.AreEqual(Win32Native.VK_OEM_3, PushToTalkService.ResolveVkCode("Tilde"));
        Assert.AreEqual(Win32Native.VK_OEM_3, PushToTalkService.ResolveVkCode("~"));
        Assert.AreEqual(0x05u, PushToTalkService.ResolveVkCode("XButton1"));
        Assert.AreEqual(0x06u, PushToTalkService.ResolveVkCode("Mouse5"));
        Assert.AreEqual(0x7Cu, PushToTalkService.ResolveVkCode("F13"));
        Assert.AreEqual(0x87u, PushToTalkService.ResolveVkCode("F24"));
        Assert.AreEqual(0x41u, PushToTalkService.ResolveVkCode("65")); // 'A'
        Assert.AreEqual(Win32Native.VK_CAPITAL, PushToTalkService.ResolveVkCode(""));
    }

    private void Test_Ptt_ResetState_EnforcesMute()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: true));

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital" };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        // Turn on speaking
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
        Assert.IsTrue(pttService.IsPttActive);

        bool resetFired = false;
        pttService.PttStateChanged += (s, active) =>
        {
            if (!active) resetFired = true;
        };

        // Reset
        pttService.ResetState();

        Assert.IsTrue(resetFired);
        Assert.IsFalse(pttService.IsPttActive);
        var currentMic = deviceService.GetDefaultDevice(EDataFlow.eCapture);
        Assert.NotNull(currentMic);
        Assert.IsTrue(currentMic!.IsMuted);
    }

    private void Test_Ptt_DefaultDeviceChanged_EnforcesCurrentPttState()
    {
        var deviceService = new MockAudioDeviceService();
        var mic1 = CreateMic("{mic1}", "Mic 1", isMuted: true, isDefault: true);
        var mic2 = CreateMic("{mic2}", "Mic 2", isMuted: false, isDefault: false);
        deviceService.AddDevice(mic1);
        deviceService.AddDevice(mic2);

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital" };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        // User is idle (not speaking), so default state is MUTED.
        // Now Windows changes default capture device to mic2:
        deviceService.SetDefaultDevice(mic2.Id, ERole.eConsole);

        var current = deviceService.GetDefaultDevice(EDataFlow.eCapture);
        Assert.NotNull(current);
        Assert.AreEqual(mic2.Id, current!.Id);
        Assert.IsTrue(current.IsMuted, "Switching default device in PTT idle mode must enforce MUTED state on the new device");
    }

    private void Test_KeyboardHook_TypematicRepeatSuppression_OnlyFirstKeyDownFires()
    {
        using var hook = new KeyboardHookService
        {
            TargetVkCode = Win32Native.VK_CAPITAL,
            SuppressTargetKey = true
        };

        int keyDownCount = 0;
        hook.KeyDown += (s, vk) => keyDownCount++;

        // Allocate a KBDLLHOOKSTRUCT
        var kbd = new Win32Native.KBDLLHOOKSTRUCT
        {
            vkCode = Win32Native.VK_CAPITAL,
            scanCode = 0x3A,
            flags = 0,
            time = 100,
            dwExtraInfo = 0
        };

        nint ptr = Marshal.AllocHGlobal(Marshal.SizeOf(kbd));
        try
        {
            Marshal.StructureToPtr(kbd, ptr, false);

            // Call HookCallback 50 times with WM_KEYDOWN without a WM_KEYUP
            for (int i = 0; i < 50; i++)
            {
                nint res = hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
                Assert.AreEqual((nint)1, res, "Swallowed target key must return (nint)1");
            }

            Assert.AreEqual(1, keyDownCount, "Typematic repeat suppression must only allow 1 KeyDown event");

            // Now send KeyUp
            nint resUp = hook.HookCallback(0, (nint)Win32Native.WM_KEYUP, ptr);
            Assert.AreEqual((nint)1, resUp);

            // Next KeyDown should fire again
            hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
            Assert.AreEqual(2, keyDownCount);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private void Test_KeyboardHook_SwallowTargetKey_PassesNonTargetKeys()
    {
        using var hook = new KeyboardHookService
        {
            TargetVkCode = Win32Native.VK_CAPITAL,
            SuppressTargetKey = true
        };

        bool targetFired = false;
        hook.KeyDown += (s, vk) => targetFired = true;

        var kbd = new Win32Native.KBDLLHOOKSTRUCT
        {
            vkCode = 0x41, // 'A' key (non-target)
            scanCode = 0x1E,
            flags = 0,
            time = 100,
            dwExtraInfo = 0
        };

        nint ptr = Marshal.AllocHGlobal(Marshal.SizeOf(kbd));
        try
        {
            Marshal.StructureToPtr(kbd, ptr, false);
            nint res = hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);

            // Hook handle is Zero when not installed, CallNextHookEx returns 0
            Assert.AreEqual((nint)0, res, "Non-target key should NOT return 1 (not swallowed)");
            Assert.IsFalse(targetFired, "Non-target key must not fire Target KeyDown");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private void Test_SessionLock_AutoMutesMicrophone()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: false));

        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Test_Lock_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            var settings = settingsManager.LoadSettings();
            settings.General.AutoMuteOnLock = true;
            settingsManager.SaveSettings(settings);

            using var watcher = new SessionLockWatcher(deviceService, settingsManager);
            watcher.Start();

            bool lockEventFired = false;
            watcher.SessionLocked += (s, e) => lockEventFired = true;

            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionLock);

            Assert.IsTrue(lockEventFired);
            Assert.IsFalse(watcher.WasMutedBeforeLock, "Should record that mic was unmuted prior to lock");

            var currentMic = deviceService.GetDefaultDevice(EDataFlow.eCapture);
            Assert.NotNull(currentMic);
            Assert.IsTrue(currentMic!.IsMuted, "Microphone must be muted upon SessionLock");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_SessionUnlock_RestoresMic_WhenEnabledAndPttDisabled()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: false));

        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Test_Unlock_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            var settings = settingsManager.LoadSettings();
            settings.General.AutoMuteOnLock = true;
            settings.General.RestoreMicOnUnlock = true;
            settings.Hotkeys.PushToTalk.Enabled = false;
            settingsManager.SaveSettings(settings);

            using var watcher = new SessionLockWatcher(deviceService, settingsManager);
            watcher.Start();

            // 1. Lock -> Muted
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionLock);
            var micAfterLock = deviceService.GetDefaultDevice(EDataFlow.eCapture);
            Assert.NotNull(micAfterLock);
            Assert.IsTrue(micAfterLock!.IsMuted);

            // 2. Unlock -> Restored to unmuted
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionUnlock);
            var micAfterUnlock = deviceService.GetDefaultDevice(EDataFlow.eCapture);
            Assert.NotNull(micAfterUnlock);
            Assert.IsFalse(micAfterUnlock!.IsMuted, "Microphone should be restored to unmuted upon SessionUnlock");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_SessionUnlock_KeepsMicMuted_WhenPttEnabled()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: false));

        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Test_PttLock_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            var settings = settingsManager.LoadSettings();
            settings.General.AutoMuteOnLock = true;
            settings.General.RestoreMicOnUnlock = true;
            settings.Hotkeys.PushToTalk.Enabled = true;
            settingsManager.SaveSettings(settings);

            var hook = new MockKeyboardHookService();
            using var pttService = new PushToTalkService(deviceService, hook, settings.Hotkeys.PushToTalk);
            pttService.Start();

            using var watcher = new SessionLockWatcher(deviceService, settingsManager, pttService);
            watcher.Start();

            // Lock screen
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionLock);

            // Unlock screen
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionUnlock);

            var currentMic = deviceService.GetDefaultDevice(EDataFlow.eCapture);
            Assert.NotNull(currentMic);
            Assert.IsTrue(currentMic!.IsMuted, "Microphone MUST remain muted after unlock when PTT is enabled");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_Ptt_Stop_DisengagesAndResets()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: true));

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital" };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
        Assert.IsTrue(pttService.IsPttActive);

        pttService.Stop();
        Assert.IsFalse(pttService.IsPttActive);
    }

    private void Test_Ptt_HighFrequencyStress_ConcurrentKeyPresses()
    {
        var deviceService = new MockAudioDeviceService();
        deviceService.AddDevice(CreateMic("{mic1}", "Microphone", isMuted: true));

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital" };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        int iterations = 200;
        Parallel.For(0, iterations, i =>
        {
            if (i % 2 == 0)
            {
                hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
            }
            else
            {
                hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);
            }
        });

        // Ensure no exception or crash occurred
        Assert.IsTrue(true);
    }
}

public class MockKeyboardHookService : IKeyboardHookService
{
    public bool IsHookInstalled { get; private set; }
    public uint TargetVkCode { get; set; } = Win32Native.VK_CAPITAL;
    public bool SuppressTargetKey { get; set; } = true;

    public event EventHandler<uint>? KeyDown;
    public event EventHandler<uint>? KeyUp;

    public bool Start()
    {
        IsHookInstalled = true;
        return true;
    }

    public void Stop()
    {
        IsHookInstalled = false;
    }

    public void SimulateKeyEvent(uint vkCode, bool isDown)
    {
        if (vkCode == TargetVkCode)
        {
            if (isDown) KeyDown?.Invoke(this, vkCode);
            else KeyUp?.Invoke(this, vkCode);
        }
    }

    public void Dispose()
    {
        Stop();
    }
}

public class MockAudioChimeService : IAudioChimeService
{
    public int MuteChimeCount { get; private set; }
    public int UnmuteChimeCount { get; private set; }
    public int DeviceSwitchedChimeCount { get; private set; }

    public void PlayMicMutedChime() => MuteChimeCount++;
    public void PlayMicUnmutedChime() => UnmuteChimeCount++;
    public void PlayDeviceSwitchedChime() => DeviceSwitchedChimeCount++;

    public void Dispose() { }
}
