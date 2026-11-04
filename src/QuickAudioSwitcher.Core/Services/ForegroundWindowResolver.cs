using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public class ForegroundWindowResolver : IForegroundWindowResolver
{
    private readonly IProcessTreeProvider _processTreeProvider;
    private IReadOnlyDictionary<int, int>? _cachedParentMap;
    private long _lastParentMapTicks;
    private (int FgPid, int ResolvedPid, long Ticks) _lastResolution = (0, 0, 0);

    public ForegroundWindowResolver(IProcessTreeProvider? processTreeProvider = null)
    {
        _processTreeProvider = processTreeProvider ?? new WindowsProcessTreeProvider();
    }

    public (nint Hwnd, int ProcessId, string ProcessName) GetForegroundWindowInfo()
    {
        nint hwnd = Win32Native.GetForegroundWindow();
        if (hwnd == nint.Zero)
        {
            return (nint.Zero, 0, "Unknown");
        }

        Win32Native.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0)
        {
            return (hwnd, 0, "Unknown");
        }

        int processId = (int)pid;
        string? imagePath = _processTreeProvider.GetProcessImagePath(processId);
        string procName = !string.IsNullOrEmpty(imagePath)
            ? Path.GetFileName(imagePath)
            : $"process_{processId}.exe";

        return (hwnd, processId, procName);
    }

    public int ResolveActiveSessionProcessId(IReadOnlyList<AudioSessionGroupInfo> activeSessions)
    {
        var (_, foregroundPid, foregroundName) = GetForegroundWindowInfo();
        return ResolveSessionProcessId(foregroundPid, foregroundName, activeSessions);
    }

    public int ResolveSessionProcessId(int foregroundPid, string foregroundName, IReadOnlyList<AudioSessionGroupInfo> activeSessions)
    {
        if (foregroundPid <= 0)
            return foregroundPid;

        if (activeSessions == null || activeSessions.Count == 0)
            return foregroundPid; // Fallback EC-5 (Inactive session)

        // Cache hit for rapid wheel events on the same foreground window (< 1000ms)
        long now = Environment.TickCount64;
        if (_lastResolution.FgPid == foregroundPid && (now - _lastResolution.Ticks < 1000))
        {
            return _lastResolution.ResolvedPid;
        }

        // ---------------------------------------------------------------------
        // Tier 1: Direct PID Match
        // ---------------------------------------------------------------------
        var directMatch = activeSessions.FirstOrDefault(s => s.PrimaryProcessId == foregroundPid);
        if (directMatch != null)
        {
            _lastResolution = (foregroundPid, directMatch.PrimaryProcessId, now);
            return directMatch.PrimaryProcessId;
        }

        // ---------------------------------------------------------------------
        // Tier 2: Process Tree Matching (Parent, Sibling, Child)
        // ---------------------------------------------------------------------
        IReadOnlyDictionary<int, int> parentMap;
        try
        {
            if (_cachedParentMap != null && (now - _lastParentMapTicks < 1500))
            {
                parentMap = _cachedParentMap;
            }
            else
            {
                parentMap = _processTreeProvider.GetProcessParentMap() ?? new Dictionary<int, int>();
                _cachedParentMap = parentMap;
                _lastParentMapTicks = now;
            }
        }
        catch (Exception)
        {
            parentMap = new Dictionary<int, int>();
        }

        if (parentMap.Count > 0)
        {
            // Upward: Ancestors with cycle detection (HashSet<int>)
            var visitedAncestors = new HashSet<int> { foregroundPid };
            int cur = foregroundPid;
            while (parentMap.TryGetValue(cur, out int p) && p > 4 && p != cur && visitedAncestors.Add(p))
            {
                var ancestorMatch = activeSessions.FirstOrDefault(s => s.PrimaryProcessId == p);
                if (ancestorMatch != null)
                {
                    return ancestorMatch.PrimaryProcessId;
                }
                cur = p;
            }

            // Sideways: Siblings (e.g. Chrome, Edge, Spotify UI worker & audio worker)
            if (parentMap.TryGetValue(foregroundPid, out int parentPid) && parentPid > 4)
            {
                var siblings = parentMap.Where(kvp => kvp.Value == parentPid && kvp.Key != foregroundPid)
                                        .Select(kvp => kvp.Key)
                                        .ToHashSet();

                var siblingMatch = activeSessions.FirstOrDefault(s => siblings.Contains(s.PrimaryProcessId));
                if (siblingMatch != null)
                {
                    return siblingMatch.PrimaryProcessId;
                }
            }

            // Downward: Children (e.g. Game launchers launching game binaries)
            var children = parentMap.Where(kvp => kvp.Value == foregroundPid)
                                    .Select(kvp => kvp.Key)
                                    .ToHashSet();

            var childMatch = activeSessions.FirstOrDefault(s => children.Contains(s.PrimaryProcessId));
            if (childMatch != null)
            {
                return childMatch.PrimaryProcessId;
            }
        }

        // ---------------------------------------------------------------------
        // Tier 3: Executable Image Path & Name Match
        // ---------------------------------------------------------------------
        string? imagePath = null;
        try
        {
            imagePath = _processTreeProvider.GetProcessImagePath(foregroundPid);
        }
        catch (Exception)
        {
        }

        string? fileName = !string.IsNullOrEmpty(imagePath) ? Path.GetFileName(imagePath) : foregroundName;
        if (!string.IsNullOrEmpty(fileName))
        {
            string cleanName = fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? fileName[..^4]
                : fileName;

            var nameMatch = activeSessions.FirstOrDefault(s =>
                string.Equals(s.ProcessName, fileName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s.ProcessName, cleanName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s.GroupKey, cleanName, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(s.IconPath) && string.Equals(Path.GetFileName(s.IconPath), fileName, StringComparison.OrdinalIgnoreCase)));

            if (nameMatch != null)
            {
                return nameMatch.PrimaryProcessId;
            }
        }

        // ---------------------------------------------------------------------
        // Fallback: Return raw foreground PID for inactive session caching (EC-5)
        // ---------------------------------------------------------------------
        return foregroundPid;
    }
}
