using System;

namespace QuickAudioSwitcher.Core.Services
{
    public interface IUriSchemeRegistrar
    {
        string ProtocolScheme { get; }
        bool IsRegistered(string? executablePath = null);
        bool Register(string? executablePath = null);
        bool Unregister();
        bool EnsureRegistered(string? executablePath = null);
        string? GetRegisteredExecutablePath();
    }
}
