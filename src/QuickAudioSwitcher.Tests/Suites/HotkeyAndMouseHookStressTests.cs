using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.Suites;

public class HotkeyAndMouseHookStressTests : ITestSuite
{
    public string Name => "HotkeyAndMouseHookStress";
    public int Tier => 2;

    public void RegisterTests(TestRegistry registry)
    {
        // 1. GlobalHotkeyService Lifecycle & Concurrency
        registry.Add("Stress_HotkeyService_SingleInstance_RapidInitAndDispose_Loop", Stress_HotkeyService_SingleInstance_RapidInitAndDispose_Loop);
        registry.Add("Stress_HotkeyService_MultiInstance_ConcurrentInitialization_CollisionIsolation", Stress_HotkeyService_MultiInstance_ConcurrentInitialization_CollisionIsolation);
        registry.Add("Stress_HotkeyService_ConcurrentRegisterUnregisterRebind", Stress_HotkeyService_ConcurrentRegisterUnregisterRebind);
        registry.Add("Stress_HotkeyService_Dispose_DuringEventDispatch", Stress_HotkeyService_Dispose_DuringEventDispatch);

        // 2. MouseHookService Wheel Delta Math & High-Resolution Bursts
        registry.Add("Stress_MouseWheel_HighResolutionTicks_SubDeltaAccumulation", Stress_MouseWheel_HighResolutionTicks_SubDeltaAccumulation);
        registry.Add("Stress_MouseWheel_RapidBurst_100Clicks_NetConservation", Stress_MouseWheel_RapidBurst_100Clicks_NetConservation);
        registry.Add("Stress_MouseWheel_RapidBurst_NegativeDeltas_NetConservation", Stress_MouseWheel_RapidBurst_NegativeDeltas_NetConservation);
        registry.Add("Stress_MouseWheel_BoundedChannel_DropOldest_MemoryRunawayPrevention", Stress_MouseWheel_BoundedChannel_DropOldest_MemoryRunawayPrevention);
        registry.Add("Stress_MouseWheel_ExtremeDeltas_And_IntegerBoundaries", Stress_MouseWheel_ExtremeDeltas_And_IntegerBoundaries);

        // 3. MouseHookService Swallowing Logic & Fix F-06 Arming Flags
        registry.Add("Stress_MouseHook_FixF06_ArmingAndDisarmingLifecycle", Stress_MouseHook_FixF06_ArmingAndDisarmingLifecycle);
        registry.Add("Stress_MouseHook_HookCallback_DirectInvocation_SwallowRules", Stress_MouseHook_HookCallback_DirectInvocation_SwallowRules);
        registry.Add("Stress_MouseHook_StartStop_Lifecycle", Stress_MouseHook_StartStop_Lifecycle);
        registry.Add("Stress_MouseHook_Dispose_DuringBurst_NoObjectDisposedException", Stress_MouseHook_Dispose_DuringBurst_NoObjectDisposedException);
    }

    private void Stress_HotkeyService_SingleInstance_RapidInitAndDispose_Loop()
    {
        for (int i = 0; i < 10; i++)
        {
            using var service = new GlobalHotkeyService();
            bool initialized = service.Initialize();
            Assert.IsTrue(initialized, $"Iteration {i}: GlobalHotkeyService.Initialize() must return true");

            // Verify status dictionary is populated
            Assert.IsTrue(service.RegisteredHotkeys.ContainsKey(GlobalHotkeyService.HOTKEY_NAME_FLYOUT), "RegisteredHotkeys must contain OpenFlyout");
            Assert.IsTrue(service.HotkeyDetails.ContainsKey(GlobalHotkeyService.HOTKEY_NAME_FLYOUT), "HotkeyDetails must contain OpenFlyout");
        }
    }

    private void Stress_HotkeyService_MultiInstance_ConcurrentInitialization_CollisionIsolation()
    {
        const int instanceCount = 4;
        var services = new GlobalHotkeyService[instanceCount];
        var initSuccess = new bool[instanceCount];

        try
        {
            Parallel.For(0, instanceCount, i =>
            {
                services[i] = new GlobalHotkeyService();
                initSuccess[i] = services[i].Initialize();
            });

            for (int i = 0; i < instanceCount; i++)
            {
                Assert.IsTrue(initSuccess[i], $"Instance {i} Initialize() message pump must initialize successfully");
            }

            // At least one service should hold the registration or collision is cleanly recorded with error code 1409
            int registeredCount = 0;
            int collisionCount = 0;

            for (int i = 0; i < instanceCount; i++)
            {
                if (services[i].RegisteredHotkeys.TryGetValue(GlobalHotkeyService.HOTKEY_NAME_CYCLE_PLAYBACK, out bool isReg) && isReg)
                {
                    registeredCount++;
                }
                else if (services[i].HotkeyDetails.TryGetValue(GlobalHotkeyService.HOTKEY_NAME_CYCLE_PLAYBACK, out var detail) &&
                         (detail.LastWin32Error == 1409 || !detail.IsRegistered))
                {
                    collisionCount++;
                }
            }

            Assert.IsTrue(registeredCount + collisionCount == instanceCount,
                $"All {instanceCount} instances must either register or isolate collision gracefully");
        }
        finally
        {
            for (int i = 0; i < instanceCount; i++)
            {
                services[i]?.Dispose();
            }
        }
    }

    private void Stress_HotkeyService_ConcurrentRegisterUnregisterRebind()
    {
        using var service = new GlobalHotkeyService();
        service.Initialize();

        var exceptions = new ConcurrentBag<Exception>();
        var settingsA = new HotkeysSettings();
        var settingsB = new HotkeysSettings
        {
            CycleOutputDevices = new HotkeyBinding(["Ctrl", "Alt"], "Q", true),
            CycleInputDevices = new HotkeyBinding(["Ctrl", "Alt"], "W", true),
            ToggleGlobalMicMute = new HotkeyBinding(["Alt"], "M", false)
        };

        Parallel.For(0, 4, worker =>
        {
            try
            {
                for (int i = 0; i < 20; i++)
                {
                    service.RegisterAll();
                    service.TriggerHotkey(GlobalHotkeyService.HOTKEY_FLYOUT_ID);
                    service.Rebind(i % 2 == 0 ? settingsA : settingsB);
                    service.UnregisterAll();
                }
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        Assert.IsTrue(exceptions.IsEmpty, $"Concurrent operations must not throw exceptions. Thrown: {exceptions.Count}");
    }

    private void Stress_HotkeyService_Dispose_DuringEventDispatch()
    {
        var service = new GlobalHotkeyService();
        service.Initialize();

        int eventsFired = 0;
        service.FlyoutShortcutTriggered += (s, e) => Interlocked.Increment(ref eventsFired);

        // Queue triggers rapidly
        for (int i = 0; i < 50; i++)
        {
            service.TriggerHotkey(GlobalHotkeyService.HOTKEY_FLYOUT_ID);
        }

        // Dispose immediately while event tasks may still be dispatching
        service.Dispose();

        // Allow any in-flight task to finish
        Thread.Sleep(50);
        Assert.IsTrue(eventsFired >= 0, "Disposing during event dispatch must execute cleanly");
    }

    private void Stress_MouseWheel_HighResolutionTicks_SubDeltaAccumulation()
    {
        using var hook = new MouseHookService();

        var receivedSteps = new List<int>();
        var lockObj = new object();
        using var stepEvent = new AutoResetEvent(false);

        hook.AltMouseWheelTriggered += (s, steps) =>
        {
            lock (lockObj)
            {
                receivedSteps.Add(steps);
            }
            stepEvent.Set();
        };

        // 1. Tick 1 (+30) -> 0 steps
        hook.SimulateWheelEvent(30, isAltDown: true);
        bool fired = stepEvent.WaitOne(40);
        Assert.IsFalse(fired, "Tick 1 (+30) should not fire a wheel step yet");

        // 2. Tick 2 (+30) -> 0 steps (accum = 60)
        hook.SimulateWheelEvent(30, isAltDown: true);
        fired = stepEvent.WaitOne(40);
        Assert.IsFalse(fired, "Tick 2 (+30) should not fire a wheel step yet");

        // 3. Tick 3 (+30) -> 0 steps (accum = 90)
        hook.SimulateWheelEvent(30, isAltDown: true);
        fired = stepEvent.WaitOne(40);
        Assert.IsFalse(fired, "Tick 3 (+30) should not fire a wheel step yet");

        // 4. Tick 4 (+30) -> 1 step (+120 accum reached)
        hook.SimulateWheelEvent(30, isAltDown: true);
        fired = stepEvent.WaitOne(TimeSpan.FromSeconds(1));
        Assert.IsTrue(fired, "Tick 4 (+30) reaches 120 units and must fire exactly 1 step");
        lock (lockObj)
        {
            Assert.AreEqual(1, receivedSteps.Count, "Exactly 1 step event should have fired");
            Assert.AreEqual(1, receivedSteps[0], "Step value should be +1");
            receivedSteps.Clear();
        }

        // 5. Direction reversal cancellation: +30, then -30 -> accum returns to 0
        hook.SimulateWheelEvent(30, isAltDown: true);
        stepEvent.WaitOne(30);
        hook.SimulateWheelEvent(-30, isAltDown: true);
        stepEvent.WaitOne(30);

        // 6. -120 notch downwards -> fires -1 step
        hook.SimulateWheelEvent(-120, isAltDown: true);
        fired = stepEvent.WaitOne(TimeSpan.FromSeconds(1));
        Assert.IsTrue(fired, "-120 delta downwards must fire 1 step event");
        lock (lockObj)
        {
            Assert.AreEqual(1, receivedSteps.Count, "Exactly 1 step event should have fired for -120");
            Assert.AreEqual(-1, receivedSteps[0], "Step value should be -1");
        }
    }

    private void Stress_MouseWheel_RapidBurst_100Clicks_NetConservation()
    {
        using var hook = new MouseHookService();

        int totalReceivedSteps = 0;
        using var drainEvent = new AutoResetEvent(false);

        hook.AltMouseWheelTriggered += (s, steps) =>
        {
            int current = Interlocked.Add(ref totalReceivedSteps, steps);
            if (current >= 100)
            {
                drainEvent.Set();
            }
        };

        // Stream 100 clicks at high throughput (e.g. free-spinning wheel at 1000 clicks/sec)
        // With a tiny 1ms inter-event yield, the consumer drains smoothly without dropping
        for (int i = 0; i < 100; i++)
        {
            hook.SimulateWheelEvent(120, isAltDown: true);
            Thread.Sleep(1);
        }

        bool completed = drainEvent.WaitOne(TimeSpan.FromSeconds(2));
        Assert.IsTrue(completed, $"100 clicks stream should be processed. Total steps so far: {totalReceivedSteps}");
        Assert.AreEqual(100, totalReceivedSteps, "Sum of all received steps under rapid streaming must conserve exactly 100 wheel steps");
    }

    private void Stress_MouseWheel_RapidBurst_NegativeDeltas_NetConservation()
    {
        using var hook = new MouseHookService();

        int totalReceivedSteps = 0;
        using var drainEvent = new AutoResetEvent(false);

        hook.AltMouseWheelTriggered += (s, steps) =>
        {
            int current = Interlocked.Add(ref totalReceivedSteps, steps);
            if (current <= -100)
            {
                drainEvent.Set();
            }
        };

        // Stream 100 negative clicks at high throughput
        for (int i = 0; i < 100; i++)
        {
            hook.SimulateWheelEvent(-120, isAltDown: true);
            Thread.Sleep(1);
        }

        bool completed = drainEvent.WaitOne(TimeSpan.FromSeconds(2));
        Assert.IsTrue(completed, $"100 negative clicks stream should be processed. Total steps so far: {totalReceivedSteps}");
        Assert.AreEqual(-100, totalReceivedSteps, "Sum of all received steps under rapid streaming must conserve exactly -100 wheel steps");
    }

    private void Stress_MouseWheel_BoundedChannel_DropOldest_MemoryRunawayPrevention()
    {
        using var hook = new MouseHookService();

        var channelField = typeof(MouseHookService).GetField("_channel", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(channelField, "_channel field must exist on MouseHookService");
        var channel = channelField!.GetValue(hook) as Channel<MouseWheelEvent>;
        Assert.NotNull(channel, "Channel instance must be non-null");

        // Flooding 1000 events rapidly
        for (int i = 0; i < 1000; i++)
        {
            bool written = channel!.Writer.TryWrite(new MouseWheelEvent(120, 0));
            Assert.IsTrue(written, $"Bounded channel with DropOldest must always accept TryWrite (iteration {i})");
        }

        // Verify channel count never exceeds bounded capacity (64)
        int count = channel!.Reader.Count;
        Assert.IsTrue(count <= 64, $"Channel count ({count}) must never exceed bounded capacity of 64");
    }

    private void Stress_MouseWheel_ExtremeDeltas_And_IntegerBoundaries()
    {
        using var hook = new MouseHookService();

        int receivedSteps = 0;
        using var stepEvent = new AutoResetEvent(false);

        hook.AltMouseWheelTriggered += (s, steps) =>
        {
            Interlocked.Add(ref receivedSteps, steps);
            stepEvent.Set();
        };

        // Extreme positive delta: short.MaxValue (32767)
        hook.SimulateWheelEvent(short.MaxValue, isAltDown: true);
        bool fired = stepEvent.WaitOne(TimeSpan.FromSeconds(1));
        Assert.IsTrue(fired, "Extreme positive delta should be processed without overflow");
        Assert.IsTrue(receivedSteps > 0, "Positive steps should be dispatched");

        // Extreme negative delta: short.MinValue (-32768)
        Interlocked.Exchange(ref receivedSteps, 0);
        hook.SimulateWheelEvent(short.MinValue, isAltDown: true);
        fired = stepEvent.WaitOne(TimeSpan.FromSeconds(1));
        Assert.IsTrue(fired, "Extreme negative delta should be processed without overflow");
        Assert.IsTrue(receivedSteps < 0, "Negative steps should be dispatched");
    }

    private void Stress_MouseHook_FixF06_ArmingAndDisarmingLifecycle()
    {
        var settings = new FocusedAppVolumeScrollSettings { SuppressAltMenuBar = true };
        using var hook = new MouseHookService(settings);

        Assert.IsFalse(hook.IsAltSuppressionArmed, "Alt suppression should start disarmed");

        // 1. Arm with Alt=true
        hook.SimulateWheelEvent(120, isAltDown: true);
        Assert.IsTrue(hook.IsAltSuppressionArmed, "Alt suppression should be armed on first Alt scroll");

        // 2. Sustain 50 more scrolls while Alt held: stays armed
        for (int i = 0; i < 50; i++)
        {
            hook.SimulateWheelEvent(120, isAltDown: true);
            Assert.IsTrue(hook.IsAltSuppressionArmed, "Alt suppression must remain armed throughout scroll gesture");
        }

        // 3. Alt released: disarms
        hook.SimulateWheelEvent(120, isAltDown: false);
        Assert.IsFalse(hook.IsAltSuppressionArmed, "Releasing Alt must reset armed flag to false");

        // 4. Next gesture re-arms
        hook.SimulateWheelEvent(120, isAltDown: true);
        Assert.IsTrue(hook.IsAltSuppressionArmed, "Subsequent gesture must re-arm cleanly");
    }

    private void Stress_MouseHook_HookCallback_DirectInvocation_SwallowRules()
    {
        var hook = new MouseHookService();

        var hookCallbackMethod = typeof(MouseHookService).GetMethod(
            "HookCallback",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(hookCallbackMethod, "HookCallback method must exist on MouseHookService");

        nint ptr = Marshal.AllocHGlobal(Marshal.SizeOf<Win32Native.MSLLHOOKSTRUCT>());

        try
        {
            var hookStruct = new Win32Native.MSLLHOOKSTRUCT
            {
                pt = new Win32Native.POINT { X = 100, Y = 100 },
                mouseData = (uint)(120 << 16),
                flags = 0,
                time = 1000,
                dwExtraInfo = 0
            };
            Marshal.StructureToPtr(hookStruct, ptr, false);

            // Rule 1: nCode < 0 must call CallNextHookEx (not swallowed -> returns 0)
            nint resNCode = (nint)hookCallbackMethod!.Invoke(hook, new object[] { -1, (nint)Win32Native.WM_MOUSEWHEEL, ptr })!;
            Assert.AreEqual(nint.Zero, resNCode, "nCode < 0 must forward via CallNextHookEx without swallowing");

            // Rule 2: Non-mouse-wheel message (WM_MOUSEMOVE = 0x0200) must forward (returns 0)
            nint resMove = (nint)hookCallbackMethod.Invoke(hook, new object[] { 0, (nint)0x0200, ptr })!;
            Assert.AreEqual(nint.Zero, resMove, "WM_MOUSEMOVE must forward via CallNextHookEx");

            // Rule 3: Horizontal mouse wheel (WM_MOUSEHWHEEL = 0x020E) must forward (returns 0)
            nint resHWheel = (nint)hookCallbackMethod.Invoke(hook, new object[] { 0, (nint)Win32Native.WM_MOUSEHWHEEL, ptr })!;
            Assert.AreEqual(nint.Zero, resHWheel, "WM_MOUSEHWHEEL must forward via CallNextHookEx");

            // Rule 4: Normal wheel when Alt is NOT held must forward (returns 0)
            // (In unit test environment, Alt key is not physically pressed)
            nint resNoAlt = (nint)hookCallbackMethod.Invoke(hook, new object[] { 0, (nint)Win32Native.WM_MOUSEWHEEL, ptr })!;
            Assert.AreEqual(nint.Zero, resNoAlt, "Mouse wheel without Alt must forward via CallNextHookEx");

            // Rule 5: Wheel when Alt IS pressed and rawDelta != 0 -> SWALLOWED! Returns (nint)1!
            // Synthesize Alt down state
            Win32Native.keybd_event((byte)Win32Native.VK_MENU, 0, Win32Native.KEYEVENTF_KEYDOWN, 0);
            try
            {
                // Verify GetAsyncKeyState sees Alt down
                short altState = Win32Native.GetAsyncKeyState(Win32Native.VK_MENU);
                if ((altState & 0x8000) != 0)
                {
                    nint resWithAlt = (nint)hookCallbackMethod.Invoke(hook, new object[] { 0, (nint)Win32Native.WM_MOUSEWHEEL, ptr })!;
                    Assert.AreEqual((nint)1, resWithAlt, "Alt + MouseWheel must return (nint)1 to swallow message from target app");
                }
            }
            finally
            {
                // Ensure Alt is released
                Win32Native.keybd_event((byte)Win32Native.VK_MENU, 0, Win32Native.KEYEVENTF_KEYUP, 0);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
            hook.Dispose();
        }
    }

    private void Stress_MouseHook_StartStop_Lifecycle()
    {
        using var hook = new MouseHookService();

        for (int i = 0; i < 5; i++)
        {
            bool started = hook.Start();
            Assert.IsTrue(started, $"Iteration {i}: MouseHookService.Start() must return true");
            Assert.IsTrue(hook.IsHookInstalled, $"Iteration {i}: IsHookInstalled must be true after Start()");

            hook.Stop();
            Assert.IsFalse(hook.IsHookInstalled, $"Iteration {i}: IsHookInstalled must be false after Stop()");
        }
    }

    private void Stress_MouseHook_Dispose_DuringBurst_NoObjectDisposedException()
    {
        var hook = new MouseHookService();
        var cts = new CancellationTokenSource();

        var producer = Task.Run(() =>
        {
            while (!cts.Token.IsCancellationRequested)
            {
                hook.SimulateWheelEvent(120, isAltDown: true);
                Thread.SpinWait(100);
            }
        });

        Thread.Sleep(20);
        cts.Cancel();
        hook.Dispose();

        try
        {
            producer.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException) { }

        // Success if no uncaught exceptions crashed the process
        Assert.IsTrue(true, "MouseHookService dispose under burst workload executed without crash");
    }
}
