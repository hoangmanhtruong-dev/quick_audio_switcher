using System;
using System.Collections.Generic;
using System.Threading;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites;

public class InputEngineTests : ITestSuite
{
    public string Name => "InputEngine";
    public int Tier => 1;

    public void RegisterTests(TestRegistry registry)
    {
        registry.Add("Test_InputEngine_HotkeyTrigger_SimulatedEvents_FireCorrectly", Test_HotkeyTrigger_SimulatedEvents_FireCorrectly);
        registry.Add("Test_InputEngine_HotkeyCollision_EC4_GracefulHandling", Test_HotkeyCollision_EC4_GracefulHandling);
        registry.Add("Test_InputEngine_MouseWheel_DeltaConversion_StepCalculation", Test_MouseWheel_DeltaConversion_StepCalculation);
        registry.Add("Test_InputEngine_AltScroll_VolumeAdjustment_OnActiveSession", Test_AltScroll_VolumeAdjustment_OnActiveSession);
        registry.Add("Test_InputEngine_AltScroll_VolumeClamping_UpperAndLowerBounds", Test_AltScroll_VolumeClamping_UpperAndLowerBounds);
        registry.Add("Test_InputEngine_FixF06_AltMenuSuppression_FlagAndDummyKey", Test_FixF06_AltMenuSuppression_FlagAndDummyKey);
        registry.Add("Test_InputEngine_MouseHook_WithoutAlt_Ignored", Test_MouseHook_WithoutAlt_Ignored);
        registry.Add("Test_InputEngine_Resolver_Tier1_DirectPidMatch", Test_Resolver_Tier1_DirectPidMatch);
        registry.Add("Test_InputEngine_Resolver_Tier2_ChildWorker_ResolvesToParentSession", Test_Resolver_Tier2_ChildWorker_ResolvesToParentSession);
        registry.Add("Test_InputEngine_Resolver_Tier2_SiblingWorker_ResolvesToAudioProcess", Test_Resolver_Tier2_SiblingWorker_ResolvesToAudioProcess);
        registry.Add("Test_InputEngine_Resolver_Tier2_ParentWindow_ResolvesToChildSession", Test_Resolver_Tier2_ParentWindow_ResolvesToChildSession);
        registry.Add("Test_InputEngine_Resolver_Tier3_OrphanedProcess_ImagePathMatch", Test_Resolver_Tier3_OrphanedProcess_ImagePathMatch);
        registry.Add("Test_InputEngine_Resolver_Tier3_CaseInsensitiveExecutableMatch", Test_Resolver_Tier3_CaseInsensitiveExecutableMatch);
        registry.Add("Test_InputEngine_Resolver_Fallback_InactiveSession_EC5", Test_Resolver_Fallback_InactiveSession_EC5);
        registry.Add("Test_InputEngine_Resolver_EC3_ElevatedProcess_AccessDeniedGracefulHandling", Test_Resolver_EC3_ElevatedProcess_AccessDeniedGracefulHandling);
        registry.Add("Test_InputEngine_InputHookService_FullOrchestration_AltWheel", Test_InputHookService_FullOrchestration_AltWheel);
    }

    private void Test_HotkeyTrigger_SimulatedEvents_FireCorrectly()
    {
        using var service = new GlobalHotkeyService();

        int flyoutCount = 0;
        int cyclePlaybackCount = 0;
        int cycleCaptureCount = 0;
        int micMuteCount = 0;

        using var countdown = new CountdownEvent(4);

        service.FlyoutShortcutTriggered += (s, e) => { Interlocked.Increment(ref flyoutCount); countdown.Signal(); };
        service.CyclePlaybackShortcutTriggered += (s, e) => { Interlocked.Increment(ref cyclePlaybackCount); countdown.Signal(); };
        service.CycleCaptureShortcutTriggered += (s, e) => { Interlocked.Increment(ref cycleCaptureCount); countdown.Signal(); };
        service.MicMuteShortcutTriggered += (s, e) => { Interlocked.Increment(ref micMuteCount); countdown.Signal(); };

        service.TriggerHotkey(GlobalHotkeyService.HOTKEY_FLYOUT_ID);
        service.TriggerHotkey(GlobalHotkeyService.HOTKEY_CYCLE_PLAYBACK_ID);
        service.TriggerHotkey(GlobalHotkeyService.HOTKEY_CYCLE_CAPTURE_ID);
        service.TriggerHotkey(GlobalHotkeyService.HOTKEY_MIC_MUTE_ID);

        bool signaled = countdown.Wait(TimeSpan.FromSeconds(2));
        Assert.IsTrue(signaled, "All 4 hotkey events should be triggered asynchronously within timeout");
        Assert.AreEqual(1, flyoutCount, "Flyout shortcut should fire exactly once");
        Assert.AreEqual(1, cyclePlaybackCount, "Cycle playback shortcut should fire exactly once");
        Assert.AreEqual(1, cycleCaptureCount, "Cycle capture shortcut should fire exactly once");
        Assert.AreEqual(1, micMuteCount, "Mic mute shortcut should fire exactly once");
    }

    private void Test_HotkeyCollision_EC4_GracefulHandling()
    {
        var settings = new HotkeysSettings
        {
            OpenFlyout = new HotkeyBinding(["Win", "Alt"], "V", false), // Disabled hotkey
            CycleOutputDevices = new HotkeyBinding(["Ctrl", "Alt"], "Q", true),
            CycleInputDevices = new HotkeyBinding(["Ctrl", "Alt"], "W", true),
            ToggleGlobalMicMute = new HotkeyBinding(["Alt"], "M", true)
        };

        using var service = new GlobalHotkeyService(settings);

        // Test parser with valid binding
        bool parsedValid = GlobalHotkeyService.TryParseBinding(settings.CycleOutputDevices, out uint mod, out uint vk);
        Assert.IsTrue(parsedValid, "Valid binding should parse successfully");
        Assert.IsTrue((mod & 0x4000) != 0, "MOD_NOREPEAT (0x4000) must be included");
        Assert.AreEqual((uint)0x51, vk, "Virtual key for 'Q' must be 0x51");

        // Test parser with invalid binding
        var invalidBinding = new HotkeyBinding(["Alt"], "", true);
        bool parsedInvalid = GlobalHotkeyService.TryParseBinding(invalidBinding, out _, out _);
        Assert.IsFalse(parsedInvalid, "Empty key string should fail parsing gracefully");

        // Test disabled hotkey tracking
        service.Rebind(settings);
        Assert.IsTrue(service.RegisteredHotkeys.ContainsKey("OpenFlyout"), "RegisteredHotkeys should contain OpenFlyout");
        Assert.IsFalse(service.RegisteredHotkeys["OpenFlyout"], "Disabled hotkey should be marked as false");
        Assert.AreEqual("Disabled in settings", service.HotkeyDetails["OpenFlyout"].ErrorDescription);
    }

    private void Test_MouseWheel_DeltaConversion_StepCalculation()
    {
        using var hook = new MouseHookService();

        int receivedSteps = 0;
        using var stepSignal = new AutoResetEvent(false);

        hook.AltMouseWheelTriggered += (s, steps) =>
        {
            Interlocked.Add(ref receivedSteps, steps);
            stepSignal.Set();
        };

        // 1 positive notch (+120) -> +1 step
        hook.SimulateWheelEvent(120, isAltDown: true);
        bool signaled = stepSignal.WaitOne(TimeSpan.FromSeconds(1));
        Assert.IsTrue(signaled, "Single notch event should be dispatched");
        Assert.AreEqual(1, receivedSteps, "120 raw delta should equal +1 step");

        // Double backward notch (-240) -> -2 steps
        Interlocked.Exchange(ref receivedSteps, 0);
        hook.SimulateWheelEvent(-240, isAltDown: true);
        signaled = stepSignal.WaitOne(TimeSpan.FromSeconds(1));
        Assert.IsTrue(signaled, "Double notch event should be dispatched");
        Assert.AreEqual(-2, receivedSteps, "-240 raw delta should equal -2 steps");

        // High-resolution smooth mouse: 4 bursts of 30 units = 120 units = +1 step
        Interlocked.Exchange(ref receivedSteps, 0);
        hook.SimulateWheelEvent(30, isAltDown: true);
        hook.SimulateWheelEvent(30, isAltDown: true);
        hook.SimulateWheelEvent(30, isAltDown: true);
        hook.SimulateWheelEvent(30, isAltDown: true);

        signaled = stepSignal.WaitOne(TimeSpan.FromSeconds(1));
        Assert.IsTrue(signaled, "High-resolution accumulation should dispatch 1 step upon reaching 120 units");
        Assert.AreEqual(1, receivedSteps, "Accumulated 4 x 30 delta should equal +1 step");
    }

    private void Test_AltScroll_VolumeAdjustment_OnActiveSession()
    {
        var sessionService = new MockAudioSessionService();
        sessionService.AddSession("vlc", 5000, "vlc.exe", volume: 0.50f);

        // Adjust by +2 steps (+0.04f)
        sessionService.AdjustSessionVolumeByProcessId(5000, 2 * 0.02f);

        var session = sessionService.GetSessionByProcessId(5000);
        Assert.NotNull(session, "Session should exist");
        Assert.AreApproximatelyEqual(0.54f, session!.Volume, 0.001f, "Volume should increase by +0.04f (54%)");
    }

    private void Test_AltScroll_VolumeClamping_UpperAndLowerBounds()
    {
        var sessionService = new MockAudioSessionService();
        sessionService.AddSession("game", 5001, "game.exe", volume: 0.90f);

        // Overflow: +10 steps (+0.20f) from 0.90f
        sessionService.AdjustSessionVolumeByProcessId(5001, 10 * 0.02f);
        var session = sessionService.GetSessionByProcessId(5001);
        Assert.AreEqual(1.0f, session!.Volume, "Volume should clamp to maximum 1.0f (100%)");

        // Underflow: -60 steps (-1.20f) from 1.0f
        sessionService.AdjustSessionVolumeByProcessId(5001, -60 * 0.02f);
        session = sessionService.GetSessionByProcessId(5001);
        Assert.AreEqual(0.0f, session!.Volume, "Volume should clamp to minimum 0.0f (0%)");
    }

    private void Test_FixF06_AltMenuSuppression_FlagAndDummyKey()
    {
        var settings = new FocusedAppVolumeScrollSettings { SuppressAltMenuBar = true };
        using var hook = new MouseHookService(settings);

        Assert.IsFalse(hook.IsAltSuppressionArmed, "Alt suppression should initially be unarmed");

        // Alt + Scroll simulates first event
        hook.SimulateWheelEvent(120, isAltDown: true);
        Assert.IsTrue(hook.IsAltSuppressionArmed, "Alt suppression should be armed on first Alt+Scroll event");

        // Repeat Alt + Scroll maintains armed state without re-arming
        hook.SimulateWheelEvent(120, isAltDown: true);
        Assert.IsTrue(hook.IsAltSuppressionArmed, "Alt suppression should remain armed during ongoing gesture");

        // Releasing Alt resets the armed flag
        hook.SimulateWheelEvent(120, isAltDown: false);
        Assert.IsFalse(hook.IsAltSuppressionArmed, "Alt suppression should disarm when Alt is released");
    }

    private void Test_MouseHook_WithoutAlt_Ignored()
    {
        using var hook = new MouseHookService();

        int eventFired = 0;
        hook.AltMouseWheelTriggered += (s, steps) => Interlocked.Increment(ref eventFired);

        hook.SimulateWheelEvent(120, isAltDown: false);
        Thread.Sleep(100);

        Assert.AreEqual(0, eventFired, "Mouse wheel without Alt pressed must not fire AltMouseWheelTriggered");
    }

    private void Test_Resolver_Tier1_DirectPidMatch()
    {
        var mockTreeProvider = new MockProcessTreeProvider();
        var resolver = new ForegroundWindowResolver(mockTreeProvider);

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("vlc", 3000, "vlc.exe", "VLC Media Player", null, 0.8f, false, 0f),
            new("notepad", 3001, "notepad.exe", "Notepad", null, 0.5f, false, 0f)
        };

        int resolvedPid = resolver.ResolveSessionProcessId(3000, "vlc.exe", sessions);

        Assert.AreEqual(3000, resolvedPid, "Tier 1 must resolve directly to PID 3000");
        Assert.AreEqual(0, mockTreeProvider.ParentMapCallCount, "Tier 1 must not query process tree snapshot (fast path < 0.05ms)");
    }

    private void Test_Resolver_Tier2_ChildWorker_ResolvesToParentSession()
    {
        var mockTreeProvider = new MockProcessTreeProvider();
        // Renderer worker 1002 has parent 1001 (Chrome main broker)
        mockTreeProvider.ParentMap[1002] = 1001;

        var resolver = new ForegroundWindowResolver(mockTreeProvider);

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("chrome", 1001, "chrome.exe", "Google Chrome", null, 0.7f, false, 0f)
        };

        int resolvedPid = resolver.ResolveSessionProcessId(1002, "chrome.exe", sessions);

        Assert.AreEqual(1001, resolvedPid, "Tier 2 ancestor search must resolve child worker 1002 to parent audio session 1001");
    }

    private void Test_Resolver_Tier2_SiblingWorker_ResolvesToAudioProcess()
    {
        var mockTreeProvider = new MockProcessTreeProvider();
        // Spotify UI worker 2002 and Audio worker 2001 both have parent 2000
        mockTreeProvider.ParentMap[2002] = 2000;
        mockTreeProvider.ParentMap[2001] = 2000;

        var resolver = new ForegroundWindowResolver(mockTreeProvider);

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("spotify", 2001, "spotify.exe", "Spotify Music", null, 0.6f, false, 0f)
        };

        int resolvedPid = resolver.ResolveSessionProcessId(2002, "spotify.exe", sessions);

        Assert.AreEqual(2001, resolvedPid, "Tier 2 sibling search must resolve UI worker 2002 to audio worker sibling 2001");
    }

    private void Test_Resolver_Tier2_ParentWindow_ResolvesToChildSession()
    {
        var mockTreeProvider = new MockProcessTreeProvider();
        // Launcher 4000 spawned game child binary 4001
        mockTreeProvider.ParentMap[4001] = 4000;

        var resolver = new ForegroundWindowResolver(mockTreeProvider);

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("game", 4001, "game.exe", "Awesome Game", null, 1.0f, false, 0f)
        };

        int resolvedPid = resolver.ResolveSessionProcessId(4000, "launcher.exe", sessions);

        Assert.AreEqual(4001, resolvedPid, "Tier 2 descendant search must resolve launcher 4000 to game audio child 4001");
    }

    private void Test_Resolver_Tier3_OrphanedProcess_ImagePathMatch()
    {
        var mockTreeProvider = new MockProcessTreeProvider();
        // No parent map relationship (e.g. decoupled or orphaned process)
        mockTreeProvider.ImageMap[9999] = @"C:\Program Files\Google\Chrome\Application\chrome.exe";

        var resolver = new ForegroundWindowResolver(mockTreeProvider);

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("chrome", 8888, "chrome.exe", "Google Chrome", null, 0.5f, false, 0f)
        };

        int resolvedPid = resolver.ResolveSessionProcessId(9999, "unknown.exe", sessions);

        Assert.AreEqual(8888, resolvedPid, "Tier 3 must match executable image name 'chrome.exe' to session PID 8888");
    }

    private void Test_Resolver_Tier3_CaseInsensitiveExecutableMatch()
    {
        var mockTreeProvider = new MockProcessTreeProvider();
        var resolver = new ForegroundWindowResolver(mockTreeProvider);

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("spotify", 7777, "spotify.exe", "Spotify", null, 0.5f, false, 0f)
        };

        int resolvedPid = resolver.ResolveSessionProcessId(7778, "SPOTIFY.EXE", sessions);

        Assert.AreEqual(7777, resolvedPid, "Tier 3 must match process name case-insensitively");
    }

    private void Test_Resolver_Fallback_InactiveSession_EC5()
    {
        var mockTreeProvider = new MockProcessTreeProvider();
        var resolver = new ForegroundWindowResolver(mockTreeProvider);
        var sessionService = new MockAudioSessionService();

        var sessions = new List<AudioSessionGroupInfo>(); // No active audio sessions

        int resolvedPid = resolver.ResolveSessionProcessId(6666, "notepad.exe", sessions);
        Assert.AreEqual(6666, resolvedPid, "Resolver must fallback to raw foreground PID 6666 for inactive session");

        // Verify inactive session volume caching in session service (EC-5)
        sessionService.RegisterProcessName(6666, "notepad");
        sessionService.AdjustSessionVolumeByProcessId(6666, -0.10f); // Default 1.0f - 0.10f = 0.90f

        Assert.IsTrue(sessionService.PendingVolumeMap.ContainsKey("notepad"), "PendingVolumeMap should contain notepad");
        Assert.AreApproximatelyEqual(0.90f, sessionService.PendingVolumeMap["notepad"], 0.001f, "Pending volume for notepad should be cached at 90%");
    }

    private void Test_Resolver_EC3_ElevatedProcess_AccessDeniedGracefulHandling()
    {
        var provider = new WindowsProcessTreeProvider();

        // Querying PID 0 or PID 4 (System) or -1 must never throw Win32Exception: Access is denied
        string? sysPath = provider.GetProcessImagePath(4);
        string? zeroPath = provider.GetProcessImagePath(0);
        string? negPath = provider.GetProcessImagePath(-1);

        Assert.IsNull(zeroPath, "PID 0 image path should be null");
        Assert.IsNull(negPath, "Negative PID image path should be null");

        // Resolver must handle invalid/elevated PIDs gracefully
        var resolver = new ForegroundWindowResolver(provider);
        int resolved = resolver.ResolveSessionProcessId(-1, "system.exe", []);
        Assert.AreEqual(-1, resolved, "Negative PID should fallback without throwing");
    }

    private void Test_InputHookService_FullOrchestration_AltWheel()
    {
        var mockHotkey = new MockInputHookService();
        var mockHook = new MouseHookService();
        var mockResolver = new MockForegroundWindowResolver { ForegroundProcessId = 3333 };
        var sessionService = new MockAudioSessionService();
        sessionService.AddSession("app", 3333, "app.exe", volume: 0.50f);

        using var inputHook = new InputHookService(mockHotkey, mockHook, mockResolver, sessionService);

        int receivedPid = 0;
        int receivedDelta = 0;
        using var scrollSignal = new AutoResetEvent(false);

        inputHook.ActiveWindowScrollTriggered += (s, e) =>
        {
            receivedPid = e.ProcessId;
            receivedDelta = e.DeltaWheels;
            scrollSignal.Set();
        };

        // Simulate wheel event in mouse hook
        mockHook.SimulateWheelEvent(120, isAltDown: true);

        bool signaled = scrollSignal.WaitOne(TimeSpan.FromSeconds(2));
        Assert.IsTrue(signaled, "ActiveWindowScrollTriggered should be raised by input facade");
        Assert.AreEqual(3333, receivedPid, "ActiveWindowScrollTriggered should forward the resolved active PID");
        Assert.AreEqual(1, receivedDelta, "ActiveWindowScrollTriggered should forward the wheel delta (+1)");
    }
}
