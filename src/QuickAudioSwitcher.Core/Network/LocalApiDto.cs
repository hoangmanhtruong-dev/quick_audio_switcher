using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace QuickAudioSwitcher.Core.Network
{
    public class ApiResponse<T>
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; } = true;

        [JsonPropertyName("data")]
        public T? Data { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }

        public static ApiResponse<T> Ok(T data) => new() { Success = true, Data = data };
        public static ApiResponse<T> Fail(string error) => new() { Success = false, Error = error };
    }

    public class ApiStatusDto
    {
        [JsonPropertyName("status")]
        public string Status { get; set; } = "running";

        [JsonPropertyName("version")]
        public string Version { get; set; } = "";

        [JsonPropertyName("isPro")]
        public bool IsPro { get; set; }

        [JsonPropertyName("licenseStatus")]
        public string LicenseStatus { get; set; } = "";

        [JsonPropertyName("activeProfileId")]
        public string? ActiveProfileId { get; set; }

        [JsonPropertyName("activeProfileName")]
        public string? ActiveProfileName { get; set; }

        [JsonPropertyName("devicesCount")]
        public int DevicesCount { get; set; }

        [JsonPropertyName("sessionsCount")]
        public int SessionsCount { get; set; }

        [JsonPropertyName("chatmixBalance")]
        public float? ChatMixBalance { get; set; }

        [JsonPropertyName("uptimeSeconds")]
        public double UptimeSeconds { get; set; }
    }

    public class ApiDeviceDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("displayName")]
        public string DisplayName { get; set; } = "";

        [JsonPropertyName("dataFlow")]
        public string DataFlow { get; set; } = "render"; // "render" or "capture"

        [JsonPropertyName("isDefaultMultimedia")]
        public bool IsDefaultMultimedia { get; set; }

        [JsonPropertyName("isDefaultCommunications")]
        public bool IsDefaultCommunications { get; set; }

        [JsonPropertyName("masterVolume")]
        public float MasterVolume { get; set; }

        [JsonPropertyName("volumePercent")]
        public int VolumePercent { get; set; }

        [JsonPropertyName("isMuted")]
        public bool IsMuted { get; set; }

        [JsonPropertyName("customAlias")]
        public string? CustomAlias { get; set; }

        [JsonPropertyName("isBluetooth")]
        public bool IsBluetooth { get; set; }

        [JsonPropertyName("batteryLevelPercent")]
        public int? BatteryLevelPercent { get; set; }
    }

    public class DeviceSwitchRequest
    {
        [JsonPropertyName("deviceId")]
        public string DeviceId { get; set; } = "";

        [JsonPropertyName("role")]
        public string Role { get; set; } = "all"; // "console", "multimedia", "communications", "all"
    }

    public class DeviceSwitchResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("deviceId")]
        public string DeviceId { get; set; } = "";

        [JsonPropertyName("role")]
        public string Role { get; set; } = "";

        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }

    public class DeviceToggleMuteRequest
    {
        [JsonPropertyName("dataFlow")]
        public string? DataFlow { get; set; } // "render", "capture"

        [JsonPropertyName("deviceId")]
        public string? DeviceId { get; set; }
    }

    public class DeviceToggleMuteResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("deviceId")]
        public string? DeviceId { get; set; }

        [JsonPropertyName("isMuted")]
        public bool IsMuted { get; set; }
    }

    public class ApiAudioSessionDto
    {
        [JsonPropertyName("groupKey")]
        public string GroupKey { get; set; } = "";

        [JsonPropertyName("processId")]
        public int ProcessId { get; set; }

        [JsonPropertyName("processName")]
        public string ProcessName { get; set; } = "";

        [JsonPropertyName("displayName")]
        public string DisplayName { get; set; } = "";

        [JsonPropertyName("volume")]
        public float Volume { get; set; }

        [JsonPropertyName("volumePercent")]
        public int VolumePercent { get; set; }

        [JsonPropertyName("isMuted")]
        public bool IsMuted { get; set; }

        [JsonPropertyName("peakValue")]
        public float PeakValue { get; set; }

        [JsonPropertyName("iconPath")]
        public string? IconPath { get; set; }
    }

    public class SessionVolumeRequest
    {
        [JsonPropertyName("processName")]
        public string? ProcessName { get; set; }

        [JsonPropertyName("processId")]
        public int? ProcessId { get; set; }

        [JsonPropertyName("volumePercent")]
        public int? VolumePercent { get; set; }

        [JsonPropertyName("deltaPercent")]
        public int? DeltaPercent { get; set; }

        [JsonPropertyName("isDelta")]
        public bool IsDelta { get; set; }

        [JsonPropertyName("isMuted")]
        public bool? IsMuted { get; set; }
    }

    public class SessionVolumeResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("processName")]
        public string? ProcessName { get; set; }

        [JsonPropertyName("processId")]
        public int? ProcessId { get; set; }

        [JsonPropertyName("volumePercent")]
        public int VolumePercent { get; set; }

        [JsonPropertyName("isMuted")]
        public bool IsMuted { get; set; }
    }

    public class ChatMixDto
    {
        [JsonPropertyName("balance")]
        public float Balance { get; set; }

        [JsonPropertyName("gameVolumeScale")]
        public float GameVolumeScale { get; set; }

        [JsonPropertyName("chatVolumeScale")]
        public float ChatVolumeScale { get; set; }

        [JsonPropertyName("isActive")]
        public bool IsActive { get; set; }
    }

    public class ChatMixRequest
    {
        [JsonPropertyName("balance")]
        public float? Balance { get; set; }

        [JsonPropertyName("delta")]
        public float? Delta { get; set; }

        [JsonPropertyName("reset")]
        public bool? Reset { get; set; }
    }

    public class ProfileApplyRequest
    {
        [JsonPropertyName("profileId")]
        public string? ProfileId { get; set; }

        [JsonPropertyName("profileName")]
        public string? ProfileName { get; set; }
    }

    public class ProfileApplyResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("profileId")]
        public string? ProfileId { get; set; }

        [JsonPropertyName("profileName")]
        public string? ProfileName { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }

    public class ApiEventMessage
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "";

        [JsonPropertyName("data")]
        public object? Data { get; set; }

        [JsonPropertyName("timestamp")]
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;

        public static ApiEventMessage Create(string type, object? data) =>
            new() { Type = type, Data = data, Timestamp = DateTime.UtcNow };
    }
}
