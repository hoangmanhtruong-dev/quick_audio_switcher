using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;

namespace QuickAudioSwitcher.Tests.Mocks;

public class MockForegroundWindowResolver : IForegroundWindowResolver
{
    public nint ForegroundHwnd { get; set; } = (nint)0x1234;
    public int ForegroundProcessId { get; set; } = 1000;
    public string ForegroundProcessName { get; set; } = "testapp.exe";

    public Dictionary<int, int> ProcessParentMap { get; } = new();
    public Dictionary<int, string> ProcessImageMap { get; } = new();

    public int CallCount { get; private set; }

    public (nint Hwnd, int ProcessId, string ProcessName) GetForegroundWindowInfo()
    {
        CallCount++;
        return (ForegroundHwnd, ForegroundProcessId, ForegroundProcessName);
    }

    public int ResolveActiveSessionProcessId(IReadOnlyList<AudioSessionGroupInfo> activeSessions)
    {
        CallCount++;

        if (activeSessions == null || activeSessions.Count == 0)
            return ForegroundProcessId;

        // Tier 1: Direct PID
        var direct = activeSessions.FirstOrDefault(s => s.PrimaryProcessId == ForegroundProcessId);
        if (direct != null) return direct.PrimaryProcessId;

        // Tier 2: Process Tree
        int cur = ForegroundProcessId;
        while (ProcessParentMap.TryGetValue(cur, out int p) && p > 4 && p != cur)
        {
            var match = activeSessions.FirstOrDefault(s => s.PrimaryProcessId == p);
            if (match != null) return match.PrimaryProcessId;
            cur = p;
        }

        if (ProcessParentMap.TryGetValue(ForegroundProcessId, out int parentPid) && parentPid > 4)
        {
            var siblings = ProcessParentMap.Where(kvp => kvp.Value == parentPid && kvp.Key != ForegroundProcessId)
                                           .Select(kvp => kvp.Key)
                                           .ToHashSet();
            var siblingMatch = activeSessions.FirstOrDefault(s => siblings.Contains(s.PrimaryProcessId));
            if (siblingMatch != null) return siblingMatch.PrimaryProcessId;
        }

        var children = ProcessParentMap.Where(kvp => kvp.Value == ForegroundProcessId)
                                       .Select(kvp => kvp.Key)
                                       .ToHashSet();
        var childMatch = activeSessions.FirstOrDefault(s => children.Contains(s.PrimaryProcessId));
        if (childMatch != null) return childMatch.PrimaryProcessId;

        // Tier 3: Image Name
        string name = ForegroundProcessName;
        if (ProcessImageMap.TryGetValue(ForegroundProcessId, out var img) && !string.IsNullOrEmpty(img))
        {
            name = Path.GetFileName(img);
        }

        string clean = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

        var nameMatch = activeSessions.FirstOrDefault(s =>
            string.Equals(s.ProcessName, name, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(s.ProcessName, clean, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(s.GroupKey, clean, StringComparison.OrdinalIgnoreCase));

        if (nameMatch != null) return nameMatch.PrimaryProcessId;

        // Fallback EC-5
        return ForegroundProcessId;
    }
}
