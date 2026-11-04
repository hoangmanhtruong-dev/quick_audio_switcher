using System;
using System.Collections.Generic;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Service responsible for per-app audio routing orchestration, process aggregation,
    /// default unrouting, and persistent preference synchronization.
    /// </summary>
    public interface IAudioRoutingService : IDisposable
    {
        /// <summary>
        /// Gets whether per-app audio routing is supported on the current Windows build.
        /// </summary>
        bool IsRoutingSupported { get; }

        /// <summary>
        /// Routes all active and future processes matching the process name or group key to the target endpoint.
        /// Aggregates all child, sibling, and active worker PIDs.
        /// </summary>
        void RouteProcess(string processNameOrGroup, string deviceId);

        /// <summary>
        /// Routes all active and future processes matching the process name or group key to the target endpoint.
        /// Allows controlling whether to persist preference to disk.
        /// </summary>
        void RouteProcess(string processNameOrGroup, string deviceId, bool persist);

        /// <summary>
        /// Routes the specified process ID and its associated process tree (ancestors, descendants, siblings)
        /// to the target endpoint.
        /// </summary>
        /// <param name="processId">Target process ID (PID).</param>
        /// <param name="deviceId">Target MMDevice endpoint ID.</param>
        void RouteProcessId(uint processId, string deviceId);

        /// <summary>
        /// Removes any custom routing for the specified process or group, restoring system default in &lt; 50 ms.
        /// </summary>
        void UnrouteProcess(string processNameOrGroup);

        /// <summary>
        /// Removes any custom routing for the specified process or group, restoring system default in &lt; 50 ms.
        /// Allows controlling whether to clear preference on disk.
        /// </summary>
        void UnrouteProcess(string processNameOrGroup, bool persist);

        /// <summary>
        /// Removes custom routing for the specified process ID and its process tree, restoring system default in &lt; 50 ms.
        /// </summary>
        /// <param name="processId">Target process ID (PID).</param>
        void UnrouteProcessId(uint processId);

        /// <summary>
        /// Retrieves the currently configured endpoint ID for the process, or null if unrouted (system default).
        /// </summary>
        /// <param name="processNameOrGroup">Process name or group key.</param>
        /// <returns>Device ID string, or null if using system default.</returns>
        string? GetProcessRoute(string processNameOrGroup);

        /// <summary>
        /// Retrieves the currently persisted endpoint ID for a specific process ID.
        /// </summary>
        /// <param name="processId">Target process ID (PID).</param>
        /// <returns>Device ID string, or null if unrouted.</returns>
        string? GetProcessIdRoute(uint processId);

        /// <summary>
        /// Clears all active configured routes across all applications.
        /// </summary>
        void ClearAllRoutes();

        /// <summary>
        /// Retrieves a snapshot of all active configured per-app routes.
        /// </summary>
        /// <returns>Dictionary mapping normalized process keys to endpoint IDs.</returns>
        IReadOnlyDictionary<string, string> GetActiveRoutes();

        /// <summary>
        /// Event raised whenever an application route is assigned, updated, or removed.
        /// </summary>
        event EventHandler<(string ProcessNameOrGroup, string? DeviceId)>? ProcessRouteChanged;
    }
}
