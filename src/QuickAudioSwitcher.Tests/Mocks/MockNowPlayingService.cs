using System;
using System.Threading.Tasks;
using QuickAudioSwitcher.Services;

namespace QuickAudioSwitcher.Tests.Mocks
{
    /// <summary>Scriptable media session for tests and UI snapshots (no WinRT).</summary>
    public sealed class MockNowPlayingService : INowPlayingService
    {
        public event EventHandler? Changed;
        public NowPlayingInfo? Current { get; private set; }

        public int PauseAllCalls { get; private set; }
        public int ToggleCalls { get; private set; }
        public int NextCalls { get; private set; }
        public int PreviousCalls { get; private set; }

        public void Set(NowPlayingInfo? info)
        {
            Current = info;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public TimeSpan? LastSeek { get; private set; }

        public Task StartAsync() => Task.CompletedTask;
        public Task SeekAsync(TimeSpan position) { LastSeek = position; return Task.CompletedTask; }
        public Task TogglePlayPauseAsync() { ToggleCalls++; return Task.CompletedTask; }
        public Task NextAsync() { NextCalls++; return Task.CompletedTask; }
        public Task PreviousAsync() { PreviousCalls++; return Task.CompletedTask; }
        public Task PauseAllAsync() { PauseAllCalls++; return Task.CompletedTask; }
        public void Dispose() { }
    }
}
