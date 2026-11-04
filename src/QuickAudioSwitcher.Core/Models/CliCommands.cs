using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace QuickAudioSwitcher.Core.Models
{
    public static class IpcConstants
    {
        public const string BaseMutexName = "QuickAudioSwitcher_SingleInstance_Mutex";
        public const string BasePipePrefix = "QuickAudioSwitcher_IPC";
        public const int DefaultClientTimeoutMs = 1000;
        public const int FastConnectTimeoutMs = 500;

        /// <summary>
        /// Generates a sanitized user-scoped named pipe name: QuickAudioSwitcher_IPC_{SanitizedUserName}
        /// Prevents multi-user session collision while ensuring valid Windows pipe naming.
        /// </summary>
        public static string GetUserScopedPipeName(string? userName = null)
        {
            userName ??= Environment.UserName;
            var sb = new StringBuilder();
            foreach (char c in userName)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_')
                {
                    sb.Append(c);
                }
                else
                {
                    sb.Append('_');
                }
            }

            string sanitized = sb.ToString();
            if (string.IsNullOrWhiteSpace(sanitized))
            {
                sanitized = "DefaultUser";
            }

            return $"{BasePipePrefix}_{sanitized}";
        }

        /// <summary>
        /// Generates a session-scoped mutex name for single instance detection: Local\QuickAudioSwitcher_SingleInstance_Mutex_{SanitizedUserName}
        /// </summary>
        public static string GetUserScopedMutexName(string? userName = null)
        {
            userName ??= Environment.UserName;
            var sb = new StringBuilder();
            foreach (char c in userName)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_')
                {
                    sb.Append(c);
                }
                else
                {
                    sb.Append('_');
                }
            }

            string sanitized = sb.ToString();
            if (string.IsNullOrWhiteSpace(sanitized))
            {
                sanitized = "DefaultUser";
            }

            return $@"Local\{BaseMutexName}_{sanitized}";
        }
    }

    public enum MuteAction
    {
        Toggle,
        On,
        Off
    }

    public enum MuteTarget
    {
        Mic,
        Speaker
    }

    public abstract record CliCommand;

    // Core Domain Commands
    public sealed record SwitchDeviceCommand(string DeviceName) : CliCommand
    {
        public string Device => DeviceName;
    }

    public sealed record SwitchProfileCommand(string ProfileName) : CliCommand
    {
        public string Profile => ProfileName;
    }

    public record MuteCommand(MuteTarget Target, MuteAction Action = MuteAction.Toggle) : CliCommand;

    public sealed record MuteMicCommand(MuteAction Action = MuteAction.Toggle) : MuteCommand(MuteTarget.Mic, Action);

    public record VolumeAppCommand(string ProcessName, int? Step = null, int? Level = null) : CliCommand
    {
        public string AppName => ProcessName;
    }

    public sealed record VolumeStepCommand : VolumeAppCommand
    {
        public new int Step => base.Step ?? 0;
        public VolumeStepCommand(string processName, int step) : base(processName, Step: step, Level: null) { }
    }

    public sealed record VolumeLevelCommand : VolumeAppCommand
    {
        public new int Level => base.Level ?? 0;
        public VolumeLevelCommand(string processName, int level) : base(processName, Step: null, Level: level) { }
    }

    // Utility & Informational Commands
    public sealed record ShowFlyoutCommand : CliCommand;

    public record ShowSettingsCommand : CliCommand;

    public sealed record OpenSettingsCommand : ShowSettingsCommand;

    public sealed record HelpCommand(string? Topic = null) : CliCommand;

    public sealed record VersionCommand : CliCommand;

    public sealed record StatusCommand : CliCommand;

    // Failure / Error Command
    public sealed record InvalidCommand(string ErrorMessage, string? Usage = null) : CliCommand;

    // Single-Instance IPC Transfer Objects (DTO)
    public record IpcRequest
    {
        public string CommandType { get; set; } = string.Empty;
        public string PayloadJson { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;

        // Structured command parameters
        public string? Device { get; set; }
        public string? Profile { get; set; }
        public string? Target { get; set; }
        public string? Action { get; set; }
        public string? App { get; set; }
        public int? Step { get; set; }
        public int? Level { get; set; }
        public string? RawUri { get; set; }

        public DateTime TimestampUtc
        {
            get => Timestamp;
            set => Timestamp = value;
        }

        public IpcRequest() { }

        public IpcRequest(string commandType, string payloadJson = "", DateTime? timestamp = null)
        {
            CommandType = commandType;
            PayloadJson = payloadJson;
            Timestamp = timestamp ?? DateTime.UtcNow;
        }
    }

    public record IpcResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public long ExecutionDurationMs { get; set; }
        public string? DataJson { get; set; }
        public int ExitCode { get; set; }

        public IpcResponse() { }

        public IpcResponse(bool success, string message, long executionDurationMs = 0, string? dataJson = null, int exitCode = 0)
        {
            Success = success;
            Message = message;
            ExecutionDurationMs = executionDurationMs;
            DataJson = dataJson;
            ExitCode = exitCode;
        }

        public static IpcResponse Ok(string message, long durationMs = 0, string? dataJson = null) =>
            new(true, message, durationMs, dataJson, 0);

        public static IpcResponse Fail(string message, int exitCode = 1, long durationMs = 0, string? dataJson = null) =>
            new(false, message, durationMs, dataJson, exitCode);
    }

    public static class CliCommandIpcExtensions
    {
        public static IpcRequest ToIpcRequest(this CliCommand command) => command switch
        {
            SwitchDeviceCommand c => new IpcRequest("switch") { Device = c.DeviceName },
            SwitchProfileCommand c => new IpcRequest("switch") { Profile = c.ProfileName },
            MuteMicCommand c => new IpcRequest("mute") { Target = "mic", Action = c.Action.ToString().ToLowerInvariant() },
            MuteCommand c => new IpcRequest("mute") { Target = c.Target.ToString().ToLowerInvariant(), Action = c.Action.ToString().ToLowerInvariant() },
            VolumeStepCommand c => new IpcRequest("volume") { App = c.ProcessName, Step = c.Step },
            VolumeLevelCommand c => new IpcRequest("volume") { App = c.ProcessName, Level = c.Level },
            VolumeAppCommand c => new IpcRequest("volume") { App = c.ProcessName, Step = c.Step, Level = c.Level },
            ShowFlyoutCommand => new IpcRequest("flyout"),
            OpenSettingsCommand or ShowSettingsCommand => new IpcRequest("settings"),
            StatusCommand => new IpcRequest("status"),
            VersionCommand => new IpcRequest("version"),
            HelpCommand c => new IpcRequest("help") { Target = c.Topic },
            _ => throw new InvalidOperationException($"Cannot convert command {command.GetType().Name} to IpcRequest")
        };

        public static CliCommand ToCliCommand(this IpcRequest req) => req.CommandType.ToLowerInvariant() switch
        {
            "switch" when !string.IsNullOrWhiteSpace(req.Device) => new SwitchDeviceCommand(req.Device),
            "switch" when !string.IsNullOrWhiteSpace(req.Profile) => new SwitchProfileCommand(req.Profile),
            "mute" => new MuteMicCommand(req.Action?.ToLowerInvariant() switch
            {
                "on" => MuteAction.On,
                "off" => MuteAction.Off,
                _ => MuteAction.Toggle
            }),
            "volume" when !string.IsNullOrWhiteSpace(req.App) && req.Step.HasValue => new VolumeStepCommand(req.App, req.Step.Value),
            "volume" when !string.IsNullOrWhiteSpace(req.App) && req.Level.HasValue => new VolumeLevelCommand(req.App, req.Level.Value),
            "volume" when !string.IsNullOrWhiteSpace(req.App) => new VolumeAppCommand(req.App, req.Step, req.Level),
            "flyout" or "show" => new ShowFlyoutCommand(),
            "settings" => new ShowSettingsCommand(),
            "status" => new StatusCommand(),
            "version" => new VersionCommand(),
            "help" => new HelpCommand(req.Target),
            _ => new InvalidCommand($"Unknown or malformed IPC command: {req.CommandType}")
        };
    }
}
