using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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

public class ChallengerPhase3Milestone2StressTests : ITestSuite
{
    public string Name => "ChallengerPhase3Milestone2Stress";
    public int Tier => 4;

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    public void RegisterTests(TestRegistry registry)
    {
        // 1. Typematic Repeat Storm & Fast Suppression
        registry.Add("CHAL_P3_M2_01_TypematicRepeatStorm_1000Repeats_FiresExactlyOnce", Test_TypematicRepeatStorm_1000Repeats_FiresExactlyOnce);
        registry.Add("CHAL_P3_M2_02_TypematicRepeat_SuppressionLatency_StrictlySubMicrosecond", Test_TypematicRepeat_SuppressionLatency_StrictlySubMicrosecond);
        registry.Add("CHAL_P3_M2_03_TypematicRepeatStorm_SysKeyDown_SuppressedAndSwallowed", Test_TypematicRepeatStorm_SysKeyDown_SuppressedAndSwallowed);
        registry.Add("CHAL_P3_M2_04_TypematicRepeatStorm_MultithreadedContention_AtomicCompareExchange", Test_TypematicRepeatStorm_MultithreadedContention_AtomicCompareExchange);

        // 2. PTT Hardware Turnaround Latency Benchmarking
        registry.Add("CHAL_P3_M2_05_PttResponseLatency_KeyDownToUnmute_Under5ms", Test_PttResponseLatency_KeyDownToUnmute_Under5ms);
        registry.Add("CHAL_P3_M2_06_PttResponseLatency_KeyUpToMute_Under5ms", Test_PttResponseLatency_KeyUpToMute_Under5ms);
        registry.Add("CHAL_P3_M2_07_PttResponseLatency_UnderCpuStress_StrictlyUnder10ms", Test_PttResponseLatency_UnderCpuStress_StrictlyUnder10ms);

        // 3. Session Lock Conflict Resolution & Privacy Invariants
        registry.Add("CHAL_P3_M2_08_SessionLock_HeldKeyActive_ForcesMuteAndResetsPttState", Test_SessionLock_HeldKeyActive_ForcesMuteAndResetsPttState);
        registry.Add("CHAL_P3_M2_09_SessionUnlock_KeepsMicMuted_WhenPttEnabled", Test_SessionUnlock_KeepsMicMuted_WhenPttEnabled);
        registry.Add("CHAL_P3_M2_10_SessionLock_ConsoleDisconnectAndReconnect_TreatedAsLockUnlock", Test_SessionLock_ConsoleDisconnectAndReconnect_TreatedAsLockUnlock);
        registry.Add("CHAL_P3_M2_11_SessionUnlock_RestoresMic_WhenPttDisabled", Test_SessionUnlock_RestoresMic_WhenPttDisabled);

        // 4. CapsLock Suppression & Casing Invariants
        registry.Add("CHAL_P3_M2_12_CapsLock_SwallowReturns1_OnKeyDownAndKeyUp", Test_CapsLock_SwallowReturns1_OnKeyDownAndKeyUp);
        registry.Add("CHAL_P3_M2_13_CapsLock_PassThrough_WhenSuppressDisabled", Test_CapsLock_PassThrough_WhenSuppressDisabled);
        registry.Add("CHAL_P3_M2_14_CapsLock_CasingState_ContractVerification", Test_CapsLock_CasingState_ContractVerification);

        // 5. Input Engine Jitter, Bouncing & State Convergence
        registry.Add("CHAL_P3_M2_15_RapidKeyJitter_500AlternatingPresses_ConvergesToFinalState", Test_RapidKeyJitter_500AlternatingPresses_ConvergesToFinalState);
        registry.Add("CHAL_P3_M2_16_Ptt_DynamicKeyReconfiguration_WhileSpeaking", Test_Ptt_DynamicKeyReconfiguration_WhileSpeaking);

        // 6. Audio Chimes & Zero-Lag Synthesis Stress
        registry.Add("CHAL_P3_M2_17_AudioToneSynthesizer_BufferIntegrity_AndFormat", Test_AudioToneSynthesizer_BufferIntegrity_AndFormat);
        registry.Add("CHAL_P3_M2_18_AudioChimeService_RapidBurstStress_1000Chimes", Test_AudioChimeService_RapidBurstStress_1000Chimes);

        // 7. Endpoint Role Routing & Edge Case Analysis
        registry.Add("CHAL_P3_M2_19_PttService_DeviceRedirection_CommunicationsVsConsole", Test_PttService_DeviceRedirection_CommunicationsVsConsole);
        registry.Add("CHAL_P3_M2_20_SessionLock_PttHeldDuringLock_DroppedKeyUpRecovery_EdgeCase", Test_SessionLock_PttHeldDuringLock_DroppedKeyUpRecovery_EdgeCase);
    }

    private static AudioDeviceInfo CreateMic(string id, string name, bool isMuted = false, bool isDefaultConsole = true, bool isDefaultComms = true) =>
        new(id, name, name, EDataFlow.eCapture, DeviceState.Active, isDefaultConsole, isDefaultComms, 1.0f, isMuted, false, null, null);

    #region 1. Typematic Repeat Storm & Fast Suppression

    private void Test_TypematicRepeatStorm_1000Repeats_FiresExactlyOnce()
    {
        using var hook = new KeyboardHookService
        {
            TargetVkCode = Win32Native.VK_CAPITAL,
            SuppressTargetKey = true
        };

        int keyDownCount = 0;
        hook.KeyDown += (s, vk) => Interlocked.Increment(ref keyDownCount);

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

            // Simulate 1,000 rapid WM_KEYDOWN repeats (as fired at 100 Hz by OS during sustained hold)
            int swallowedCount = 0;
            for (int i = 0; i < 1000; i++)
            {
                nint res = hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
                if (res == (nint)1) swallowedCount++;
            }

            Assert.AreEqual(1, Volatile.Read(ref keyDownCount), "Typematic repeat storm must fire KeyDown EXACTLY once");
            Assert.AreEqual(1000, swallowedCount, "Every single repeat event (1000/1000) must return (nint)1 (swallowed)");

            // Send 1 KeyUp
            nint upRes = hook.HookCallback(0, (nint)Win32Native.WM_KEYUP, ptr);
            Assert.AreEqual((nint)1, upRes, "KeyUp must be swallowed and return (nint)1");

            // Subsequent repeat storm starts anew
            for (int i = 0; i < 1000; i++)
            {
                nint res = hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
                if (res == (nint)1) swallowedCount++;
            }

            Assert.AreEqual(2, Volatile.Read(ref keyDownCount), "Second press cycle must fire KeyDown exactly once more");
            Assert.AreEqual(2000, swallowedCount, "All 2000 events must be swallowed");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private void Test_TypematicRepeat_SuppressionLatency_StrictlySubMicrosecond()
    {
        using var hook = new KeyboardHookService
        {
            TargetVkCode = Win32Native.VK_CAPITAL,
            SuppressTargetKey = true
        };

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

            // Initial KeyDown to set state to pressed
            hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);

            // Benchmark 10,000 repeat callbacks
            const int iterations = 10000;
            var sw = Stopwatch.StartNew();

            for (int i = 0; i < iterations; i++)
            {
                hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
            }

            sw.Stop();

            double totalMs = sw.Elapsed.TotalMilliseconds;
            double avgPerCallMs = totalMs / iterations;
            double avgPerCallUs = avgPerCallMs * 1000.0;

            // Target SLA: < 0.001 ms (< 1.0 microsecond per repeat call)
            Assert.IsTrue(avgPerCallMs < 0.001,
                $"Typematic repeat suppression SLA violated: Expected < 0.001 ms, actual: {avgPerCallMs:F6} ms ({avgPerCallUs:F3} µs) per call.");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private void Test_TypematicRepeatStorm_SysKeyDown_SuppressedAndSwallowed()
    {
        using var hook = new KeyboardHookService
        {
            TargetVkCode = Win32Native.VK_CAPITAL,
            SuppressTargetKey = true
        };

        int sysKeyDownCount = 0;
        int sysKeyUpCount = 0;
        hook.KeyDown += (s, vk) => Interlocked.Increment(ref sysKeyDownCount);
        hook.KeyUp += (s, vk) => Interlocked.Increment(ref sysKeyUpCount);

        var kbd = new Win32Native.KBDLLHOOKSTRUCT
        {
            vkCode = Win32Native.VK_CAPITAL,
            scanCode = 0x3A,
            flags = 0x20, // KF_ALTDOWN context
            time = 100,
            dwExtraInfo = 0
        };

        nint ptr = Marshal.AllocHGlobal(Marshal.SizeOf(kbd));
        try
        {
            Marshal.StructureToPtr(kbd, ptr, false);

            // 500 WM_SYSKEYDOWN repeats
            for (int i = 0; i < 500; i++)
            {
                nint res = hook.HookCallback(0, (nint)Win32Native.WM_SYSKEYDOWN, ptr);
                Assert.AreEqual((nint)1, res, "WM_SYSKEYDOWN must be swallowed");
            }

            Assert.AreEqual(1, Volatile.Read(ref sysKeyDownCount), "WM_SYSKEYDOWN typematic repeat must fire KeyDown once");

            // Release with WM_SYSKEYUP
            nint upRes = hook.HookCallback(0, (nint)Win32Native.WM_SYSKEYUP, ptr);
            Assert.AreEqual((nint)1, upRes, "WM_SYSKEYUP must be swallowed");
            Assert.AreEqual(1, Volatile.Read(ref sysKeyUpCount), "WM_SYSKEYUP must fire KeyUp once");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private void Test_TypematicRepeatStorm_MultithreadedContention_AtomicCompareExchange()
    {
        using var hook = new KeyboardHookService
        {
            TargetVkCode = Win32Native.VK_CAPITAL,
            SuppressTargetKey = true
        };

        int keyDownCount = 0;
        hook.KeyDown += (s, vk) => Interlocked.Increment(ref keyDownCount);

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

            const int threads = 16;
            const int callsPerThread = 100;
            var barrier = new Barrier(threads);
            var results = new ConcurrentBag<nint>();

            Parallel.For(0, threads, new ParallelOptions { MaxDegreeOfParallelism = threads }, _ =>
            {
                barrier.SignalAndWait();
                for (int i = 0; i < callsPerThread; i++)
                {
                    nint res = hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
                    results.Add(res);
                }
            });

            Assert.AreEqual(1, Volatile.Read(ref keyDownCount), "Multithreaded typematic storm must fire KeyDown exactly once");
            Assert.AreEqual(threads * callsPerThread, results.Count);
            Assert.IsTrue(results.All(r => r == (nint)1), "All concurrent repeat events must return (nint)1");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    #endregion

    #region 2. PTT Hardware Turnaround Latency Benchmarking

    private void Test_PttResponseLatency_KeyDownToUnmute_Under5ms()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_bench}", "Benchmark Mic", isMuted: true);
        deviceService.AddDevice(mic);

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital", PlayChime = false };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        const int iterations = 100;
        var latencies = new List<double>(iterations);

        for (int i = 0; i < iterations; i++)
        {
            // Ensure mic starts muted
            deviceService.SetMasterMute(mic.Id, true);
            pttService.ResetState();

            var sw = Stopwatch.StartNew();
            hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
            sw.Stop();

            var current = deviceService.GetDefaultDevice(EDataFlow.eCapture);
            Assert.IsFalse(current!.IsMuted, "Mic must be unmuted after KeyDown");

            latencies.Add(sw.Elapsed.TotalMilliseconds);

            // Release
            hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);
        }

        latencies.Sort();
        double p50 = latencies[iterations / 2];
        double p99 = latencies[(int)(iterations * 0.99)];
        double max = latencies.Last();

        Assert.IsTrue(p50 < 2.0, $"PTT KeyDown latency p50 violated: Expected < 2.0 ms, actual {p50:F3} ms");
        Assert.IsTrue(p99 < 5.0, $"PTT KeyDown latency p99 violated: Expected < 5.0 ms, actual {p99:F3} ms");
        Assert.IsTrue(max < 10.0, $"PTT KeyDown latency max violated: Expected < 10.0 ms, actual {max:F3} ms");
    }

    private void Test_PttResponseLatency_KeyUpToMute_Under5ms()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_bench}", "Benchmark Mic", isMuted: true);
        deviceService.AddDevice(mic);

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital", PlayChime = false };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        const int iterations = 100;
        var latencies = new List<double>(iterations);

        for (int i = 0; i < iterations; i++)
        {
            // Press down first
            hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);

            var sw = Stopwatch.StartNew();
            hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);
            sw.Stop();

            var current = deviceService.GetDefaultDevice(EDataFlow.eCapture);
            Assert.IsTrue(current!.IsMuted, "Mic must be muted after KeyUp");

            latencies.Add(sw.Elapsed.TotalMilliseconds);
        }

        latencies.Sort();
        double p50 = latencies[iterations / 2];
        double p99 = latencies[(int)(iterations * 0.99)];
        double max = latencies.Last();

        Assert.IsTrue(p50 < 2.0, $"PTT KeyUp latency p50 violated: Expected < 2.0 ms, actual {p50:F3} ms");
        Assert.IsTrue(p99 < 5.0, $"PTT KeyUp latency p99 violated: Expected < 5.0 ms, actual {p99:F3} ms");
        Assert.IsTrue(max < 10.0, $"PTT KeyUp latency max violated: Expected < 10.0 ms, actual {max:F3} ms");
    }

    private void Test_PttResponseLatency_UnderCpuStress_StrictlyUnder10ms()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_stress}", "Stress Mic", isMuted: true);
        deviceService.AddDevice(mic);

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital", PlayChime = false };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        // Spin background CPU burner threads
        using var cts = new CancellationTokenSource();
        var burnTasks = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            double v = 1.0001;
            while (!cts.Token.IsCancellationRequested)
            {
                v = Math.Sin(v) * Math.Cos(v);
            }
        })).ToArray();

        try
        {
            const int iterations = 50;
            var latencies = new List<double>(iterations);

            for (int i = 0; i < iterations; i++)
            {
                var sw = Stopwatch.StartNew();
                hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
                sw.Stop();
                latencies.Add(sw.Elapsed.TotalMilliseconds);

                hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);
            }

            latencies.Sort();
            double max = latencies.Last();
            Assert.IsTrue(max < 10.0, $"PTT latency under CPU stress violated SLA: Expected < 10 ms, actual max {max:F3} ms");
        }
        finally
        {
            cts.Cancel();
            Task.WaitAll(burnTasks, 1000);
        }
    }

    #endregion

    #region 3. Session Lock Conflict Resolution & Privacy Invariants

    private void Test_SessionLock_HeldKeyActive_ForcesMuteAndResetsPttState()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_lock}", "Test Mic", isMuted: true);
        deviceService.AddDevice(mic);

        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Challenger_Lock_" + Guid.NewGuid().ToString("N"));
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

            // 1. User presses PTT key and is speaking
            hook.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
            Assert.IsTrue(pttService.IsPttActive, "PTT should be active");
            Assert.IsFalse(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted, "Mic should be unmuted while speaking");

            bool pttResetFired = false;
            pttService.PttStateChanged += (s, active) =>
            {
                if (!active) pttResetFired = true;
            };

            // 2. User locks machine (Win + L) while still holding the key
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionLock);

            // 3. Verification: Mic MUST be forced muted, and PTT state MUST be reset
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted, "Mic MUST be muted immediately upon lock");
            Assert.IsFalse(pttService.IsPttActive, "PTT speaking state MUST be cleanly reset to false upon lock");
            Assert.IsTrue(pttResetFired, "PttStateChanged(false) MUST be dispatched upon lock");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_SessionUnlock_KeepsMicMuted_WhenPttEnabled()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_lock}", "Test Mic", isMuted: true);
        deviceService.AddDevice(mic);

        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Challenger_UnlockPtt_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            var settings = settingsManager.LoadSettings();
            settings.General.AutoMuteOnLock = true;
            settings.General.RestoreMicOnUnlock = true; // User configured restore, but PTT is enabled
            settings.Hotkeys.PushToTalk.Enabled = true;
            settingsManager.SaveSettings(settings);

            var hook = new MockKeyboardHookService();
            using var pttService = new PushToTalkService(deviceService, hook, settings.Hotkeys.PushToTalk);
            pttService.Start();

            using var watcher = new SessionLockWatcher(deviceService, settingsManager, pttService);
            watcher.Start();

            // Speaking prior to lock
            hook.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
            Assert.IsTrue(pttService.IsPttActive);

            // Lock screen
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionLock);
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);

            // Unlock screen
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionUnlock);

            // Privacy Invariant: Even if RestoreMicOnUnlock is true, PTT mode forbids hot mic on idle!
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted,
                "Microphone MUST REMAIN MUTED after unlock when PTT is enabled");
            Assert.IsFalse(pttService.IsPttActive, "PTT speaking state must remain idle on unlock");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_SessionLock_ConsoleDisconnectAndReconnect_TreatedAsLockUnlock()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_rdp}", "RDP Mic", isMuted: true);
        deviceService.AddDevice(mic);

        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Challenger_Rdp_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            var settings = settingsManager.LoadSettings();
            settings.General.AutoMuteOnLock = true;
            settings.Hotkeys.PushToTalk.Enabled = true;
            settingsManager.SaveSettings(settings);

            var hook = new MockKeyboardHookService();
            using var pttService = new PushToTalkService(deviceService, hook, settings.Hotkeys.PushToTalk);
            pttService.Start();

            using var watcher = new SessionLockWatcher(deviceService, settingsManager, pttService);
            watcher.Start();

            // Speaking
            hook.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
            Assert.IsFalse(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);

            // ConsoleDisconnect (RDP switch or fast user switch)
            watcher.SimulateSessionSwitch(SessionSwitchReason.ConsoleDisconnect);
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);
            Assert.IsFalse(pttService.IsPttActive);

            // ConsoleConnect (Re-attach session)
            watcher.SimulateSessionSwitch(SessionSwitchReason.ConsoleConnect);
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);
            Assert.IsFalse(pttService.IsPttActive);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_SessionUnlock_RestoresMic_WhenPttDisabled()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_std}", "Standard Mic", isMuted: false);
        deviceService.AddDevice(mic);

        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Challenger_NoPtt_" + Guid.NewGuid().ToString("N"));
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

            // Initially mic is unmuted
            Assert.IsFalse(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);

            // Lock -> Muted
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionLock);
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);

            // Unlock -> Unmuted (restored)
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionUnlock);
            Assert.IsFalse(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);

            // Now test when mic was ALREADY muted prior to lock:
            deviceService.SetMasterMute(mic.Id, true);
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionLock);
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionUnlock);

            // Invariant: If mic was MUTED before lock, unlocking must NOT unmute it!
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted,
                "Microphone that was muted prior to lock must NOT be unmuted on unlock");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    #endregion

    #region 4. CapsLock Suppression & Casing Invariants

    private void Test_CapsLock_SwallowReturns1_OnKeyDownAndKeyUp()
    {
        using var hook = new KeyboardHookService
        {
            TargetVkCode = Win32Native.VK_CAPITAL,
            SuppressTargetKey = true
        };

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

            // WM_KEYDOWN -> return 1
            nint downRes = hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
            Assert.AreEqual((nint)1, downRes, "Target CapsLock WM_KEYDOWN must return (nint)1");

            // WM_KEYUP -> return 1
            nint upRes = hook.HookCallback(0, (nint)Win32Native.WM_KEYUP, ptr);
            Assert.AreEqual((nint)1, upRes, "Target CapsLock WM_KEYUP must return (nint)1");

            // Non-target key (e.g. 0x41 'A') -> must NOT return 1
            var nonTargetKbd = new Win32Native.KBDLLHOOKSTRUCT
            {
                vkCode = 0x41,
                scanCode = 0x1E,
                flags = 0,
                time = 100,
                dwExtraInfo = 0
            };
            Marshal.StructureToPtr(nonTargetKbd, ptr, false);

            nint nonDownRes = hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
            Assert.AreEqual((nint)0, nonDownRes, "Non-target key must not return 1");

            nint nonUpRes = hook.HookCallback(0, (nint)Win32Native.WM_KEYUP, ptr);
            Assert.AreEqual((nint)0, nonUpRes, "Non-target key must not return 1");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private void Test_CapsLock_PassThrough_WhenSuppressDisabled()
    {
        using var hook = new KeyboardHookService
        {
            TargetVkCode = Win32Native.VK_CAPITAL,
            SuppressTargetKey = false
        };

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

            // When SuppressTargetKey is false, HookCallback must return 0 (CallNextHookEx)
            nint downRes = hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
            Assert.AreEqual((nint)0, downRes, "When SuppressTargetKey is false, down event must pass through");

            nint upRes = hook.HookCallback(0, (nint)Win32Native.WM_KEYUP, ptr);
            Assert.AreEqual((nint)0, upRes, "When SuppressTargetKey is false, up event must pass through");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private void Test_CapsLock_CasingState_ContractVerification()
    {
        // Query current CapsLock toggle state from Windows user32
        short initialKeyState = GetKeyState((int)Win32Native.VK_CAPITAL);
        bool initialToggled = (initialKeyState & 0x0001) != 0;

        using var hook = new KeyboardHookService
        {
            TargetVkCode = Win32Native.VK_CAPITAL,
            SuppressTargetKey = true
        };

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

            // Simulate hook processing CapsLock
            nint resDown = hook.HookCallback(0, (nint)Win32Native.WM_KEYDOWN, ptr);
            nint resUp = hook.HookCallback(0, (nint)Win32Native.WM_KEYUP, ptr);

            Assert.AreEqual((nint)1, resDown);
            Assert.AreEqual((nint)1, resUp);

            short postKeyState = GetKeyState((int)Win32Native.VK_CAPITAL);
            bool postToggled = (postKeyState & 0x0001) != 0;

            // Invariant: Hook swallow returns 1, ensuring zero state change in system keyboard toggle
            Assert.AreEqual(initialToggled, postToggled, "CapsLock toggle state must not change during swallowed PTT trigger");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    #endregion

    #region 5. Input Engine Jitter, Bouncing & State Convergence

    private void Test_RapidKeyJitter_500AlternatingPresses_ConvergesToFinalState()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_jitter}", "Jitter Mic", isMuted: true);
        deviceService.AddDevice(mic);

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital", PlayChime = false };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        const int transitions = 500;
        for (int i = 0; i < transitions; i++)
        {
            bool isDown = (i % 2 == 0); // 0=Down, 1=Up, 2=Down, 3=Up ... 499=Up
            hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown);
        }

        // 499 was Up, so final expected state is Released / Muted
        Assert.IsFalse(pttService.IsPttActive, "Final PTT state should be Idle (false)");
        Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted, "Final mic state should be Muted");

        // Now test ending on Down (501 transitions)
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
        Assert.IsTrue(pttService.IsPttActive, "PTT state should be Speaking (true)");
        Assert.IsFalse(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted, "Mic state should be Unmuted");
    }

    private void Test_Ptt_DynamicKeyReconfiguration_WhileSpeaking()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_reconf}", "Reconf Mic", isMuted: true);
        deviceService.AddDevice(mic);

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital", PlayChime = false };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        // 1. Press CapsLock to speak
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
        Assert.IsTrue(pttService.IsPttActive);
        Assert.IsFalse(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);

        // 2. Dynamically change trigger key to Space
        var newSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Space", PlayChime = false };
        pttService.UpdateSettings(newSettings);

        Assert.AreEqual(Win32Native.VK_SPACE, hookService.TargetVkCode);

        // 3. Releasing CapsLock does not affect Space
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);

        // 4. Reset state cleans up
        pttService.ResetState();
        Assert.IsFalse(pttService.IsPttActive);
        Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);

        // 5. Press Space
        hookService.SimulateKeyEvent(Win32Native.VK_SPACE, isDown: true);
        Assert.IsTrue(pttService.IsPttActive);
        Assert.IsFalse(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);

        // Release Space
        hookService.SimulateKeyEvent(Win32Native.VK_SPACE, isDown: false);
        Assert.IsFalse(pttService.IsPttActive);
        Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);
    }

    #endregion

    #region 6. Audio Chimes & Zero-Lag Synthesis Stress

    private void Test_AudioToneSynthesizer_BufferIntegrity_AndFormat()
    {
        byte[] muteChime = AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);
        byte[] unmuteChime = AudioToneSynthesizer.GenerateDualToneWav(440, 880, 40, 40);
        byte[] clickChime = AudioToneSynthesizer.GenerateDecayingToneWav(1000, 30);

        // Total memory footprint constraint: < 25 KB
        int totalBytes = muteChime.Length + unmuteChime.Length + clickChime.Length;
        Assert.IsTrue(totalBytes < 25 * 1024, $"Chime buffers exceed 25 KB constraint: {totalBytes} bytes");

        // Verify WAV Header structure on all buffers
        ValidateWavHeader(muteChime);
        ValidateWavHeader(unmuteChime);
        ValidateWavHeader(clickChime);

        // Verify Hann raised-cosine boundary smoothing: first sample (after 44-byte header) must have amplitude 0
        short firstSampleMute = BitConverter.ToInt16(muteChime, 44);
        short lastSampleMute = BitConverter.ToInt16(muteChime, muteChime.Length - 2);
        Assert.AreEqual(0, (int)firstSampleMute, "Hann window must guarantee 0 amplitude at start (no DC pop)");
        Assert.AreEqual(0, (int)lastSampleMute, "Hann window must guarantee 0 amplitude at end (no DC pop)");
    }

    private static void ValidateWavHeader(byte[] wav)
    {
        Assert.IsTrue(wav.Length > 44, "WAV buffer must be larger than standard 44-byte header");

        // RIFF descriptor
        Assert.AreEqual('R', (char)wav[0]);
        Assert.AreEqual('I', (char)wav[1]);
        Assert.AreEqual('F', (char)wav[2]);
        Assert.AreEqual('F', (char)wav[3]);

        // WAVE descriptor
        Assert.AreEqual('W', (char)wav[8]);
        Assert.AreEqual('A', (char)wav[9]);
        Assert.AreEqual('V', (char)wav[10]);
        Assert.AreEqual('E', (char)wav[11]);

        // Format chunk
        Assert.AreEqual('f', (char)wav[12]);
        Assert.AreEqual('m', (char)wav[13]);
        Assert.AreEqual('t', (char)wav[14]);
        Assert.AreEqual(' ', (char)wav[15]);

        short audioFormat = BitConverter.ToInt16(wav, 20); // 1 = PCM
        short numChannels = BitConverter.ToInt16(wav, 22); // 1 = Mono
        int sampleRate = BitConverter.ToInt32(wav, 24);    // 44100
        short bitsPerSample = BitConverter.ToInt16(wav, 34); // 16-bit

        Assert.AreEqual(1, (int)audioFormat, "Format must be PCM (1)");
        Assert.AreEqual(1, (int)numChannels, "Channels must be Mono (1)");
        Assert.AreEqual(44100, sampleRate, "Sample rate must be 44.1 kHz");
        Assert.AreEqual(16, (int)bitsPerSample, "Bit depth must be 16-bit");

        // Data chunk
        Assert.AreEqual('d', (char)wav[36]);
        Assert.AreEqual('a', (char)wav[37]);
        Assert.AreEqual('t', (char)wav[38]);
        Assert.AreEqual('a', (char)wav[39]);
    }

    private void Test_AudioChimeService_RapidBurstStress_1000Chimes()
    {
        using var chimeService = new AudioChimeService();

        // Stress test 1000 rapid chime playbacks (alternating mute and unmute)
        // Tests GCHandle pinning stability and unmanaged PlaySound SND_ASYNC behavior
        for (int i = 0; i < 500; i++)
        {
            chimeService.PlayMicUnmutedChime();
            chimeService.PlayMicMutedChime();
        }

        // Ensure zero unhandled exceptions, access violations, or GC corruption
        Assert.IsTrue(true);
    }

    #endregion

    #region 7. Endpoint Role Routing & Edge Case Analysis

    private void Test_PttService_DeviceRedirection_CommunicationsVsConsole()
    {
        var deviceService = new MockAudioDeviceService();
        var commsMic = CreateMic("{mic_comms}", "Comms Headset Mic", isMuted: true, isDefaultConsole: false, isDefaultComms: true);
        var consoleMic = CreateMic("{mic_console}", "Webcam Mic", isMuted: true, isDefaultConsole: true, isDefaultComms: false);

        deviceService.AddDevice(commsMic);
        deviceService.AddDevice(consoleMic);

        var hookService = new MockKeyboardHookService();
        var pttSettings = new PushToTalkSettings { Enabled = true, TriggerKey = "Capital", PlayChime = false };
        using var pttService = new PushToTalkService(deviceService, hookService, pttSettings);
        pttService.Start();

        // EnforceMuteState prioritizes Communications capture endpoint
        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);

        var currentComms = deviceService.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications);
        Assert.NotNull(currentComms);
        Assert.IsFalse(currentComms!.IsMuted, "Communications mic must be unmuted during PTT");

        hookService.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);
        currentComms = deviceService.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications);
        Assert.IsTrue(currentComms!.IsMuted, "Communications mic must be muted upon release");
    }

    private void Test_SessionLock_PttHeldDuringLock_DroppedKeyUpRecovery_EdgeCase()
    {
        // Adversarial Scenario:
        // 1. User holds PTT key on desktop (speaking).
        // 2. User presses Win+L (SessionLock).
        // 3. User releases the key on the Windows lock screen (where WH_KEYBOARD_LL is suspended by OS).
        // 4. User unlocks machine.
        // 5. Does the application handle subsequent key presses safely without getting permanently stuck?

        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_adv}", "Adversarial Mic", isMuted: true);
        deviceService.AddDevice(mic);

        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Challenger_AdvLock_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsManager = new SettingsManager(tempDir);
            var settings = settingsManager.LoadSettings();
            settings.General.AutoMuteOnLock = true;
            settings.Hotkeys.PushToTalk.Enabled = true;
            settingsManager.SaveSettings(settings);

            var hook = new MockKeyboardHookService();
            using var pttService = new PushToTalkService(deviceService, hook, settings.Hotkeys.PushToTalk);
            pttService.Start();

            using var watcher = new SessionLockWatcher(deviceService, settingsManager, pttService);
            watcher.Start();

            // 1. Hold key down on desktop
            hook.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);
            Assert.IsTrue(pttService.IsPttActive);

            // 2. Lock screen
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionLock);
            Assert.IsFalse(pttService.IsPttActive, "PTT active state reset upon lock");
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted, "Mic muted upon lock");

            // 3. Key is released on secure desktop (no event delivered to QAS hook)
            // 4. Unlock machine
            watcher.SimulateSessionSwitch(SessionSwitchReason.SessionUnlock);
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted, "Mic remains muted after unlock");

            // 5. User on desktop taps the key (release or press cycle)
            hook.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);
            hook.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: true);

            Assert.IsTrue(pttService.IsPttActive, "PTT speaking must resume when user presses key on desktop");
            Assert.IsFalse(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted, "Mic must be unmuted");

            hook.SimulateKeyEvent(Win32Native.VK_CAPITAL, isDown: false);
            Assert.IsFalse(pttService.IsPttActive);
            Assert.IsTrue(deviceService.GetDefaultDevice(EDataFlow.eCapture)!.IsMuted);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    #endregion
}
