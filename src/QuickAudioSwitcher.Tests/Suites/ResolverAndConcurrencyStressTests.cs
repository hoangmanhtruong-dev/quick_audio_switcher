using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites;

public class ResolverAndConcurrencyStressTests : ITestSuite
{
    public string Name => "ResolverAndConcurrencyStress";
    public int Tier => 2;

    public void RegisterTests(TestRegistry registry)
    {
        // 1. Process Tree Depth and Width Stress
        registry.Add("Stress_Resolver_DeepProcessTree_500Levels_WalksUpward", Stress_Resolver_DeepProcessTree_500Levels_WalksUpward);
        registry.Add("Stress_Resolver_DeepProcessTree_NotFound_TerminatesSafely", Stress_Resolver_DeepProcessTree_NotFound_TerminatesSafely);
        registry.Add("Stress_Resolver_WideProcessTree_BrowserBrokerWithManyTabs", Stress_Resolver_WideProcessTree_BrowserBrokerWithManyTabs);
        registry.Add("Stress_Resolver_WideProcessTree_ManySiblingsHighContention", Stress_Resolver_WideProcessTree_ManySiblingsHighContention);

        // 2. Cyclic Parent/Child Loops & Graph Hazards
        registry.Add("Stress_Resolver_CyclicParentChildLoop_TwoNodes_MustNotHang", Stress_Resolver_CyclicParentChildLoop_TwoNodes_MustNotHang);
        registry.Add("Stress_Resolver_CyclicParentChildLoop_ThreeNodes_MustNotHang", Stress_Resolver_CyclicParentChildLoop_ThreeNodes_MustNotHang);
        registry.Add("Stress_Resolver_CyclicLoop_WithActiveSessionOnNode_ResolvesSafely", Stress_Resolver_CyclicLoop_WithActiveSessionOnNode_ResolvesSafely);
        registry.Add("Stress_Resolver_SelfLoop_SingleNode_TerminatesSafely", Stress_Resolver_SelfLoop_SingleNode_TerminatesSafely);

        // 3. Orphaned, Dead, and Boundary PIDs
        registry.Add("Stress_Resolver_OrphanedProcess_FallsThroughToTier3", Stress_Resolver_OrphanedProcess_FallsThroughToTier3);
        registry.Add("Stress_Resolver_DeadProcess_NonExistentPid_FallbackEC5", Stress_Resolver_DeadProcess_NonExistentPid_FallbackEC5);
        registry.Add("Stress_Resolver_NullOrEmptyForegroundName_NoCrash", Stress_Resolver_NullOrEmptyForegroundName_NoCrash);
        registry.Add("Stress_Resolver_PermissionDenied_ProviderException_HandledGracefully", Stress_Resolver_PermissionDenied_ProviderException_HandledGracefully);

        // 4. InputHookService & MouseHookService Concurrency Stress
        registry.Add("Stress_InputHookService_ConcurrentHotkeysAndMouseWheel", Stress_InputHookService_ConcurrentHotkeysAndMouseWheel);
        registry.Add("Stress_MouseHookService_BoundedChannel_HighThroughputBurst", Stress_MouseHookService_BoundedChannel_HighThroughputBurst);
        registry.Add("Stress_InputHookService_ConcurrentInitAndDispose", Stress_InputHookService_ConcurrentInitAndDispose);
    }

    private void Stress_Resolver_DeepProcessTree_500Levels_WalksUpward()
    {
        var mockTree = new MockProcessTreeProvider();
        // Linear chain: 100 -> 101 -> 102 -> ... -> 600
        for (int i = 100; i < 600; i++)
        {
            mockTree.ParentMap[i] = i + 1;
        }

        // Active session on the top ancestor (PID 600)
        var sessions = new List<AudioSessionGroupInfo>
        {
            new("top_app", 600, "top_app.exe", "Top App", null, 0.8f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        var sw = Stopwatch.StartNew();
        int resolved = resolver.ResolveSessionProcessId(100, "leaf.exe", sessions);
        sw.Stop();

        Assert.AreEqual(600, resolved, "Resolver should traverse 500-level hierarchy and resolve to ancestor PID 600");
        Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"500-level traversal took {sw.ElapsedMilliseconds} ms, expected < 50 ms");
    }

    private void Stress_Resolver_DeepProcessTree_NotFound_TerminatesSafely()
    {
        var mockTree = new MockProcessTreeProvider();
        for (int i = 10; i < 500; i++)
        {
            mockTree.ParentMap[i] = i + 1;
        }

        // No active session matches any node in the chain
        var sessions = new List<AudioSessionGroupInfo>
        {
            new("other_app", 9999, "other.exe", "Other App", null, 0.5f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        var sw = Stopwatch.StartNew();
        int resolved = resolver.ResolveSessionProcessId(10, "leaf.exe", sessions);
        sw.Stop();

        Assert.AreEqual(10, resolved, "Resolver should fall back to raw PID 10 when ancestor chain has no audio session");
        Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"500-level miss traversal took {sw.ElapsedMilliseconds} ms, expected < 50 ms");
    }

    private void Stress_Resolver_WideProcessTree_BrowserBrokerWithManyTabs()
    {
        var mockTree = new MockProcessTreeProvider();
        const int brokerPid = 1000;
        const int audioWorkerPid = 1050;
        const int activeTabPid = 1200;

        // 200 child processes of broker PID 1000
        for (int pid = 1001; pid <= 1200; pid++)
        {
            mockTree.ParentMap[pid] = brokerPid;
        }

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("chrome", audioWorkerPid, "chrome.exe", "Google Chrome Audio", null, 0.6f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        var sw = Stopwatch.StartNew();
        int resolved = resolver.ResolveSessionProcessId(activeTabPid, "chrome.exe", sessions);
        sw.Stop();

        Assert.AreEqual(audioWorkerPid, resolved, "Tier 2 sideways sibling search should resolve active tab 1200 to audio sibling 1050");
        Assert.IsTrue(sw.ElapsedMilliseconds < 30, $"Wide tree sibling search took {sw.ElapsedMilliseconds} ms, expected < 30 ms");
    }

    private void Stress_Resolver_WideProcessTree_ManySiblingsHighContention()
    {
        var mockTree = new MockProcessTreeProvider();
        const int brokerPid = 2000;
        const int siblingCount = 500;

        for (int i = 1; i <= siblingCount; i++)
        {
            mockTree.ParentMap[2000 + i] = brokerPid;
        }

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("media", 2250, "media.exe", "Media Player", null, 0.7f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        // Run resolution from 20 different sibling tabs concurrently
        var exceptions = new ConcurrentBag<Exception>();
        Parallel.For(1, 21, i =>
        {
            try
            {
                int tabPid = 2000 + (i * 10);
                int resolved = resolver.ResolveSessionProcessId(tabPid, "browser.exe", sessions);
                if (resolved != 2250)
                {
                    throw new InvalidOperationException($"Expected resolved PID 2250, got {resolved} for tab PID {tabPid}");
                }
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        if (!exceptions.IsEmpty)
        {
            Assert.Fail($"Concurrent wide-tree resolution threw {exceptions.Count} exceptions: {exceptions.First()}");
        }
    }

    private void Stress_Resolver_CyclicParentChildLoop_TwoNodes_MustNotHang()
    {
        var mockTree = new MockProcessTreeProvider();
        // Cyclic graph: 2001 -> 2002 -> 2001
        mockTree.ParentMap[2001] = 2002;
        mockTree.ParentMap[2002] = 2001;

        // Active session is on unrelated process
        var sessions = new List<AudioSessionGroupInfo>
        {
            new("spotify", 9999, "spotify.exe", "Spotify", null, 0.5f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        // Run with a 1.5-second timeout to detect infinite loop
        var resolveTask = Task.Run(() => resolver.ResolveSessionProcessId(2001, "proc2001.exe", sessions));
        bool finishedInTime = resolveTask.Wait(TimeSpan.FromSeconds(1.5));

        Assert.IsTrue(finishedInTime, 
            "CRITICAL BUG: ForegroundWindowResolver entered infinite loop on cyclic parent map (2001 <-> 2002)! " +
            "The while loop `while (parentMap.TryGetValue(cur, out int p) && p > 4 && p != cur)` fails to detect cycles > 1.");
    }

    private void Stress_Resolver_CyclicParentChildLoop_ThreeNodes_MustNotHang()
    {
        var mockTree = new MockProcessTreeProvider();
        // Cyclic graph: 3001 -> 3002 -> 3003 -> 3001
        mockTree.ParentMap[3001] = 3002;
        mockTree.ParentMap[3002] = 3003;
        mockTree.ParentMap[3003] = 3001;

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("unrelated", 8888, "unrelated.exe", "Unrelated", null, 0.5f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        var resolveTask = Task.Run(() => resolver.ResolveSessionProcessId(3001, "proc3001.exe", sessions));
        bool finishedInTime = resolveTask.Wait(TimeSpan.FromSeconds(1.5));

        Assert.IsTrue(finishedInTime, 
            "CRITICAL BUG: ForegroundWindowResolver entered infinite loop on 3-node cycle (3001 -> 3002 -> 3003 -> 3001)!");
    }

    private void Stress_Resolver_CyclicLoop_WithActiveSessionOnNode_ResolvesSafely()
    {
        var mockTree = new MockProcessTreeProvider();
        // Cyclic graph: 4001 -> 4002 -> 4001, but 4002 is an active session
        mockTree.ParentMap[4001] = 4002;
        mockTree.ParentMap[4002] = 4001;

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("audio_app", 4002, "audio_app.exe", "Audio App", null, 0.5f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        var resolveTask = Task.Run(() => resolver.ResolveSessionProcessId(4001, "launcher.exe", sessions));
        bool finishedInTime = resolveTask.Wait(TimeSpan.FromSeconds(1.5));

        Assert.IsTrue(finishedInTime, "Resolver should terminate promptly when ancestor matches session in cycle");
        Assert.AreEqual(4002, resolveTask.Result, "Resolver should find PID 4002 in cycle");
    }

    private void Stress_Resolver_SelfLoop_SingleNode_TerminatesSafely()
    {
        var mockTree = new MockProcessTreeProvider();
        // Self-loop: 5001 -> 5001
        mockTree.ParentMap[5001] = 5001;

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("unrelated", 9999, "unrelated.exe", "Unrelated", null, 0.5f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        var resolveTask = Task.Run(() => resolver.ResolveSessionProcessId(5001, "proc5001.exe", sessions));
        bool finishedInTime = resolveTask.Wait(TimeSpan.FromSeconds(1.5));

        Assert.IsTrue(finishedInTime, "Self-loop (p == cur) should terminate immediately");
        Assert.AreEqual(5001, resolveTask.Result, "Self-loop should fallback to raw PID 5001");
    }

    private void Stress_Resolver_OrphanedProcess_FallsThroughToTier3()
    {
        var mockTree = new MockProcessTreeProvider();
        // PID 6001 has no entry in ParentMap (orphaned process or parent died)
        mockTree.ImageMap[6001] = @"D:\Games\GameName\game_worker.exe";

        var sessions = new List<AudioSessionGroupInfo>
        {
            new("game_worker", 7001, "game_worker.exe", "Game Worker", null, 0.75f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        int resolved = resolver.ResolveSessionProcessId(6001, "game_worker.exe", sessions);

        Assert.AreEqual(7001, resolved, "Orphaned PID without parent map entry must match via Tier 3 executable image name");
    }

    private void Stress_Resolver_DeadProcess_NonExistentPid_FallbackEC5()
    {
        var mockTree = new MockProcessTreeProvider();
        // PID 99999999 does not exist anywhere
        var sessions = new List<AudioSessionGroupInfo>
        {
            new("app", 1111, "app.exe", "App", null, 0.5f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        int resolved = resolver.ResolveSessionProcessId(99999999, "ghost.exe", sessions);

        Assert.AreEqual(99999999, resolved, "Non-existent PID must gracefully fallback to raw foreground PID (EC-5)");
    }

    private void Stress_Resolver_NullOrEmptyForegroundName_NoCrash()
    {
        var mockTree = new MockProcessTreeProvider();
        var sessions = new List<AudioSessionGroupInfo>
        {
            new("app", 1111, "app.exe", "App", null, 0.5f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(mockTree);

        // Case 1: Empty string
        int resolvedEmpty = resolver.ResolveSessionProcessId(8001, "", sessions);
        Assert.AreEqual(8001, resolvedEmpty, "Empty foregroundName should not crash resolver");

        // Case 2: Null string passed (adversarial caller)
        try
        {
            int resolvedNull = resolver.ResolveSessionProcessId(8002, null!, sessions);
            Assert.AreEqual(8002, resolvedNull, "Null foregroundName should fallback gracefully without NullReferenceException");
        }
        catch (NullReferenceException)
        {
            Assert.Fail("CRITICAL BUG: NullReferenceException thrown when foregroundName is null and ImagePath is null in Tier 3 (fileName.EndsWith called on null)!");
        }
    }

    private void Stress_Resolver_PermissionDenied_ProviderException_HandledGracefully()
    {
        var throwingTree = new ThrowingProcessTreeProvider();
        var sessions = new List<AudioSessionGroupInfo>
        {
            new("app", 1111, "app.exe", "App", null, 0.5f, false, 0f)
        };

        var resolver = new ForegroundWindowResolver(throwingTree);

        try
        {
            int resolved = resolver.ResolveSessionProcessId(9001, "proc9001.exe", sessions);
            Assert.AreEqual(9001, resolved, "Resolver should handle tree provider exceptions gracefully and fallback to raw PID");
        }
        catch (UnauthorizedAccessException)
        {
            Assert.Fail("CRITICAL BUG: ForegroundWindowResolver does not catch exceptions from IProcessTreeProvider.GetProcessParentMap()!");
        }
    }

    private void Stress_InputHookService_ConcurrentHotkeysAndMouseWheel()
    {
        var mockHotkey = new MockInputHookService();
        using var mouseHook = new MouseHookService();
        var mockResolver = new MockForegroundWindowResolver { ForegroundProcessId = 5555 };
        var mockSessionService = new MockAudioSessionService();
        mockSessionService.AddSession("app", 5555, "app.exe", 0.5f);

        using var inputHook = new InputHookService(mockHotkey, mouseHook, mockResolver, mockSessionService);

        int scrollEventsFired = 0;
        int hotkeyEventsFired = 0;

        inputHook.ActiveWindowScrollTriggered += (s, e) => Interlocked.Increment(ref scrollEventsFired);
        inputHook.FlyoutShortcutTriggered += (s, e) => Interlocked.Increment(ref hotkeyEventsFired);

        var exceptions = new ConcurrentBag<Exception>();
        int threadCount = 12;
        int opsPerThread = 100;

        Parallel.For(0, threadCount, t =>
        {
            var rand = new Random(t * 77);
            for (int i = 0; i < opsPerThread; i++)
            {
                try
                {
                    if (t % 2 == 0)
                    {
                        // Mouse wheel burst
                        short delta = (rand.Next(0, 2) == 1) ? (short)120 : (short)-120;
                        mouseHook.SimulateWheelEvent(delta, isAltDown: true);
                    }
                    else
                    {
                        // Hotkey trigger
                        mockHotkey.RaiseFlyoutShortcut();
                    }

                    if (i % 20 == 0)
                    {
                        // Dynamic session mutations while input is firing
                        mockSessionService.AddSession($"dyn_{t}_{i}", 7000 + t, $"dyn_{t}.exe", 0.6f);
                    }
                }
                catch (Exception ex)
                {
                    exceptions.Add(ex);
                }
            }
        });

        if (!exceptions.IsEmpty)
        {
            Assert.Fail($"Concurrent input hook execution threw {exceptions.Count} exceptions. First: {exceptions.First()}");
        }

        // Wait up to 2 seconds for channel consumer to process
        Thread.Sleep(300);

        Assert.IsTrue(hotkeyEventsFired > 0, "Hotkey events should have fired");
        Assert.IsTrue(scrollEventsFired > 0, "Mouse wheel events should have fired");
    }

    private void Stress_MouseHookService_BoundedChannel_HighThroughputBurst()
    {
        using var hook = new MouseHookService();

        int receivedSteps = 0;
        hook.AltMouseWheelTriggered += (s, steps) => Interlocked.Add(ref receivedSteps, steps);

        // Saturate the bounded channel (capacity 64) with 500 events rapidly
        var exceptions = new ConcurrentBag<Exception>();
        Parallel.For(0, 5, _ =>
        {
            for (int i = 0; i < 100; i++)
            {
                try
                {
                    hook.SimulateWheelEvent(120, isAltDown: true);
                }
                catch (Exception ex)
                {
                    exceptions.Add(ex);
                }
            }
        });

        if (!exceptions.IsEmpty)
        {
            Assert.Fail($"Saturating bounded channel threw exceptions: {exceptions.First()}");
        }

        // Wait for drain
        Thread.Sleep(300);

        Assert.IsTrue(receivedSteps > 0, "Bounded channel should process events without deadlocking");
    }

    private void Stress_InputHookService_ConcurrentInitAndDispose()
    {
        var exceptions = new ConcurrentBag<Exception>();

        Parallel.For(0, 10, i =>
        {
            try
            {
                var mockHotkey = new MockInputHookService();
                using var mouseHook = new MouseHookService();
                var mockResolver = new MockForegroundWindowResolver();
                var sessionService = new MockAudioSessionService();

                var inputHook = new InputHookService(mockHotkey, mouseHook, mockResolver, sessionService);
                
                // Concurrently invoke events and dispose
                var fireTask = Task.Run(() =>
                {
                    for (int j = 0; j < 50; j++)
                    {
                        mockHotkey.RaiseFlyoutShortcut();
                        mouseHook.SimulateWheelEvent(120, isAltDown: true);
                    }
                });

                Thread.Sleep(2);
                inputHook.Dispose();

                fireTask.Wait(TimeSpan.FromSeconds(1));
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        if (!exceptions.IsEmpty)
        {
            Assert.Fail($"Concurrent Initialize/Dispose/Event dispatch threw {exceptions.Count} exceptions: {exceptions.First()}");
        }
    }

    private sealed class ThrowingProcessTreeProvider : IProcessTreeProvider
    {
        public IReadOnlyDictionary<int, int> GetProcessParentMap()
        {
            throw new UnauthorizedAccessException("Simulated UIPI / security access denied to process tree");
        }

        public string? GetProcessImagePath(int processId)
        {
            throw new UnauthorizedAccessException("Simulated access denied to process image path");
        }
    }
}
