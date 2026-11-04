using System.Collections.Generic;
using QuickAudioSwitcher.Core.Services;

namespace QuickAudioSwitcher.Tests.Mocks;

public class MockProcessTreeProvider : IProcessTreeProvider
{
    public Dictionary<int, int> ParentMap { get; } = new();
    public Dictionary<int, string> ImageMap { get; } = new();

    public int ParentMapCallCount { get; private set; }
    public int ImagePathCallCount { get; private set; }

    public IReadOnlyDictionary<int, int> GetProcessParentMap()
    {
        ParentMapCallCount++;
        return ParentMap;
    }

    public string? GetProcessImagePath(int processId)
    {
        ImagePathCallCount++;
        return ImageMap.TryGetValue(processId, out var path) ? path : null;
    }

    public void Reset()
    {
        ParentMap.Clear();
        ImageMap.Clear();
        ParentMapCallCount = 0;
        ImagePathCallCount = 0;
    }
}
