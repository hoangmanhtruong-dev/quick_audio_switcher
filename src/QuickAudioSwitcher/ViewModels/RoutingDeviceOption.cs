using QuickAudioSwitcher.Localization;
using System;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.ViewModels
{
    /// <summary>
    /// Represents an audio device option in the per-app routing dropdown/menu.
    /// </summary>
    public sealed class RoutingDeviceOption
    {
        public const string DefaultId = "";

        public string Id { get; init; } = "";
        public string DisplayName { get; init; } = "";
        public string Icon { get; init; } = "🔊";
        public bool IsSystemDefault { get; init; }

        // Aliases for convenience across tests and UI
        public string DeviceId => Id;
        public bool IsDefaultOption => IsSystemDefault;

        public static RoutingDeviceOption CreateDefault(string? localizedText = null) => new()
        {
            Id = DefaultId,
            DisplayName = localizedText ?? Loc.Get("Routing_DefaultOption"),
            Icon = "🌐",
            IsSystemDefault = true
        };

        public static RoutingDeviceOption FromDeviceInfo(AudioDeviceInfo device) => new()
        {
            Id = device.Id,
            DisplayName = !string.IsNullOrWhiteSpace(device.CustomAlias)
                ? device.CustomAlias
                : (!string.IsNullOrWhiteSpace(device.DisplayName) ? device.DisplayName : device.Name),
            Icon = device.IsBluetooth ? "🎧" : "🔊",
            IsSystemDefault = false
        };

        public override bool Equals(object? obj) =>
            obj is RoutingDeviceOption other && string.Equals(Id, other.Id, StringComparison.OrdinalIgnoreCase);

        public override int GetHashCode() =>
            StringComparer.OrdinalIgnoreCase.GetHashCode(Id);

        public override string ToString() => DisplayName;
    }
}
