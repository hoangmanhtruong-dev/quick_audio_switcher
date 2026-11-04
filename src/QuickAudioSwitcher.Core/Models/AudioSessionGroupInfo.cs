namespace QuickAudioSwitcher.Core.Models
{
    public record AudioSessionGroupInfo(
        string GroupKey,
        int PrimaryProcessId,
        string ProcessName,
        string DisplayName,
        string? IconPath,
        float Volume,
        bool IsMuted,
        float PeakValue
    );
}
