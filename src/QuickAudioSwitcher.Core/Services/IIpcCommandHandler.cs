using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public interface IIpcCommandHandler
    {
        Task<IpcResponse> HandleAsync(IpcRequest request);
    }
}
