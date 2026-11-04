using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Services;

namespace QuickAudioSwitcher.Tests.Mocks
{
    public class MockAudioRoutingService : IAudioRoutingService
    {
        private readonly object _lock = new();
        private readonly Dictionary<string, string> _routes = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<uint, string> _pidRoutes = new();
        private readonly List<(string Action, string Key, string? DeviceId, uint? Pid)> _callHistory = [];

        public bool IsRoutingSupported { get; set; } = true;
        public Exception? ExceptionToThrowOnRoute { get; set; }
        public int RouteCallCount { get; private set; }
        public int UnrouteCallCount { get; private set; }

        public IReadOnlyList<(string Action, string Key, string? DeviceId, uint? Pid)> CallHistory
        {
            get { lock (_lock) return _callHistory.ToList(); }
        }

        public event EventHandler<(string ProcessNameOrGroup, string? DeviceId)>? ProcessRouteChanged;

        public void RouteProcess(string processNameOrGroup, string deviceId) => RouteProcess(processNameOrGroup, deviceId, true);

        public void RouteProcess(string processNameOrGroup, string deviceId, bool persist)
        {
            if (ExceptionToThrowOnRoute != null) throw ExceptionToThrowOnRoute;
            lock (_lock)
            {
                RouteCallCount++;
                _routes[processNameOrGroup] = deviceId;
                _callHistory.Add(("RouteProcess", processNameOrGroup, deviceId, null));
            }
            ProcessRouteChanged?.Invoke(this, (processNameOrGroup, deviceId));
        }

        public void RouteProcessId(uint processId, string deviceId)
        {
            if (ExceptionToThrowOnRoute != null) throw ExceptionToThrowOnRoute;
            lock (_lock)
            {
                RouteCallCount++;
                _pidRoutes[processId] = deviceId;
                _callHistory.Add(("RouteProcessId", processId.ToString(), deviceId, processId));
            }
            ProcessRouteChanged?.Invoke(this, ($"process_{processId}", deviceId));
        }

        public void UnrouteProcess(string processNameOrGroup) => UnrouteProcess(processNameOrGroup, true);

        public void UnrouteProcess(string processNameOrGroup, bool persist)
        {
            if (ExceptionToThrowOnRoute != null) throw ExceptionToThrowOnRoute;
            lock (_lock)
            {
                UnrouteCallCount++;
                _routes.Remove(processNameOrGroup);
                _callHistory.Add(("UnrouteProcess", processNameOrGroup, null, null));
            }
            ProcessRouteChanged?.Invoke(this, (processNameOrGroup, null));
        }

        public void UnrouteProcessId(uint processId)
        {
            if (ExceptionToThrowOnRoute != null) throw ExceptionToThrowOnRoute;
            lock (_lock)
            {
                UnrouteCallCount++;
                _pidRoutes.Remove(processId);
                _callHistory.Add(("UnrouteProcessId", processId.ToString(), null, processId));
            }
            ProcessRouteChanged?.Invoke(this, ($"process_{processId}", null));
        }

        public string? GetProcessRoute(string processNameOrGroup)
        {
            lock (_lock)
            {
                return _routes.TryGetValue(processNameOrGroup, out var devId) ? devId : null;
            }
        }

        public string? GetProcessIdRoute(uint processId)
        {
            lock (_lock)
            {
                return _pidRoutes.TryGetValue(processId, out var devId) ? devId : null;
            }
        }

        public void ClearAllRoutes()
        {
            lock (_lock)
            {
                _routes.Clear();
                _pidRoutes.Clear();
                _callHistory.Add(("ClearAllRoutes", "*", null, null));
            }
        }

        public IReadOnlyDictionary<string, string> GetActiveRoutes()
        {
            lock (_lock)
            {
                return new Dictionary<string, string>(_routes, StringComparer.OrdinalIgnoreCase);
            }
        }

        public void Dispose() { }
    }
}
