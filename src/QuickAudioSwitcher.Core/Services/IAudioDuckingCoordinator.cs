using System;
using System.Collections.Generic;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public interface IAudioDuckingCoordinator : IDisposable
{
    bool IsDuckingActive { get; }
    IReadOnlyDictionary<string, int> BaselineVolumes { get; }
    IReadOnlyDictionary<string, int> DuckedVolumes { get; }
    void ApplyDucking(IEnumerable<AppDuckingSetting> duckingSettings, IReadOnlyList<string>? excludeProcesses = null);
    void RestoreDucking();
    void UpdateBaselineVolume(string processName, int newVolumePercent);
}
