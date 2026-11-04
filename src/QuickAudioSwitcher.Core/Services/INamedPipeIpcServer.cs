using System;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public interface INamedPipeIpcServer : IDisposable
    {
        /// <summary>
        /// Gets whether the IPC server is currently listening for connections.
        /// </summary>
        bool IsRunning { get; }

        /// <summary>
        /// Gets the active pipe name.
        /// </summary>
        string PipeName { get; }

        /// <summary>
        /// Starts the background listener loop. Incoming requests are processed by the specified handler.
        /// </summary>
        void Start(Func<IpcRequest, Task<IpcResponse>> handler);

        /// <summary>
        /// Stops accepting new connections and gracefully shuts down running connections.
        /// </summary>
        void Stop();
    }
}
