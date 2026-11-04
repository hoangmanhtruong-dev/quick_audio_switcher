using System;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public interface INamedPipeIpcClient
    {
        Task<IpcResponse> SendCommandAsync(IpcRequest request, TimeSpan timeout = default, CancellationToken cancellationToken = default);
        IpcResponse SendCommand(IpcRequest request, TimeSpan timeout = default);
    }
}
