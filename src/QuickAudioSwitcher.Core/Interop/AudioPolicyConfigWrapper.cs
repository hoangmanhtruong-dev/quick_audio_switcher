using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace QuickAudioSwitcher.Core.Interop
{
    /// <summary>
    /// Adaptive production implementation of <see cref="IAudioPolicyConfigWrapper"/>.
    /// Connects to the undocumented WinRT AudioPolicyConfig factory via RoGetActivationFactory,
    /// dynamically selecting the matching COM interface across Windows 10 and Windows 11 builds.
    /// Provides 100% graceful degradation (IsSupported = false, E_NOTIMPL) on unsupported systems.
    /// </summary>
    public sealed class AudioPolicyConfigWrapper : IAudioPolicyConfigWrapper
    {
        private const string ActivatableClassName = "Windows.Media.Internal.AudioPolicyConfig";

        #region Native WinRT / COM P/Invokes

        [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int WindowsCreateString(
            string sourceString,
            int length,
            out IntPtr hstring);

        [DllImport("combase.dll", PreserveSig = true)]
        private static extern int WindowsDeleteString(IntPtr hstring);

        [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int RoGetActivationFactory(
            IntPtr activatableClassId,
            ref Guid iid,
            out IntPtr factory);

        #endregion

        #region Candidate GUID Constants

        public const string IID_WIN11_23H2 = "c8adbd64-e71e-48a0-a4de-185c395da317";
        public const string IID_WIN11_ALT1 = "ab21acdc-e1cd-4532-af52-4589d3807639";
        public const string IID_WIN11_ALT2 = "ab21acdc-e1c1-4532-8431-5079a2648324";

        public const string IID_WIN10_PRIMARY = "2a59116d-6c4f-45e0-a74f-707e3fef9258";
        public const string IID_WIN10_ALT1 = "2a59116d-6c4f-45e0-a74f-707e3f325e8e";
        public const string IID_WIN10_ALT2 = "2a59116d-6c4f-45e0-a74f-707e3f32bb9e";

        #endregion

        private static readonly Lazy<AudioPolicyConfigWrapper> s_lazyInstance = new(() => new AudioPolicyConfigWrapper());
        public static AudioPolicyConfigWrapper Instance => s_lazyInstance.Value;

        private readonly IPolicyConfigAdapter? _adapter;
        private bool _isDisposed;

        public bool IsSupported { get; }
        public string CurrentIid { get; }
        public int CurrentBuildNumber { get; }

        /// <summary>
        /// Initializes a new instance of <see cref="AudioPolicyConfigWrapper"/> with runtime OS build detection.
        /// </summary>
        public AudioPolicyConfigWrapper() : this(Environment.OSVersion.Version.Build)
        {
        }

        /// <summary>
        /// Initializes a new instance of <see cref="AudioPolicyConfigWrapper"/> specifying a build number override.
        /// Useful for testing heuristic selection.
        /// </summary>
        /// <param name="buildNumber">Target OS build number.</param>
        public AudioPolicyConfigWrapper(int buildNumber)
        {
            CurrentBuildNumber = buildNumber;
            _adapter = InitializeAdapter(buildNumber, out string activeIid);
            CurrentIid = activeIid;
            IsSupported = _adapter != null;
        }

        private static IPolicyConfigAdapter? InitializeAdapter(int buildNumber, out string activeIid)
        {
            activeIid = string.Empty;

            // Only Windows 10 RS4 (Build 17134) and newer support AudioPolicyConfig
            if (buildNumber < 17134 && buildNumber != 0)
            {
                Debug.WriteLine($"[AudioPolicyConfigWrapper] OS Build {buildNumber} predates RS4 (17134). Routing unsupported.");
                return null;
            }

            // Step 1: Create HSTRING for Windows.Media.Internal.AudioPolicyConfig
            IntPtr hClass = IntPtr.Zero;
            try
            {
                int hrStr = WindowsCreateString(ActivatableClassName, ActivatableClassName.Length, out hClass);
                if (hrStr != 0 || hClass == IntPtr.Zero)
                {
                    Debug.WriteLine($"[AudioPolicyConfigWrapper] WindowsCreateString failed with hr=0x{((uint)hrStr):X8}");
                    return null;
                }

                // Step 2: Determine prioritized candidate list based on OS build heuristic
                string[] prioritizedIids = GetPrioritizedCandidateIids(buildNumber);

                // Step 3: Try candidate IIDs in order
                foreach (string iidString in prioritizedIids)
                {
                    Guid iid = new(iidString);
                    IntPtr pFactory = IntPtr.Zero;

                    int hr = RoGetActivationFactory(hClass, ref iid, out pFactory);
                    if (hr == 0 && pFactory != IntPtr.Zero)
                    {
                        try
                        {
                            var adapter = CreateAdapterForIid(iidString, pFactory);
                            if (adapter != null)
                            {
                                activeIid = iidString;
                                Debug.WriteLine($"[AudioPolicyConfigWrapper] Successfully activated factory with IID: {activeIid}");
                                return adapter;
                            }
                        }
                        finally
                        {
                            // Always release the raw pointer because RCW retains reference
                            Marshal.Release(pFactory);
                        }
                    }
                }

                Debug.WriteLine("[AudioPolicyConfigWrapper] No matching candidate IID succeeded in RoGetActivationFactory.");
                return null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[AudioPolicyConfigWrapper] Activation failed with exception: {ex.Message}");
                return null;
            }
            finally
            {
                if (hClass != IntPtr.Zero)
                {
                    WindowsDeleteString(hClass);
                }
            }
        }

        private static string[] GetPrioritizedCandidateIids(int buildNumber)
        {
            if (buildNumber >= 22631)
            {
                // Modern Windows 11 23H2+ / 24H2
                return
                [
                    IID_WIN11_23H2,
                    IID_WIN11_ALT1,
                    IID_WIN11_ALT2,
                    IID_WIN10_PRIMARY,
                    IID_WIN10_ALT1,
                    IID_WIN10_ALT2
                ];
            }
            else if (buildNumber >= 19044)
            {
                // Windows 11 21H2/22H2 & Windows 10 21H2/22H2
                return
                [
                    IID_WIN11_ALT1,
                    IID_WIN11_ALT2,
                    IID_WIN11_23H2,
                    IID_WIN10_PRIMARY,
                    IID_WIN10_ALT1,
                    IID_WIN10_ALT2
                ];
            }
            else
            {
                // Windows 10 RS4 (17134) - 21H1 (19043)
                return
                [
                    IID_WIN10_PRIMARY,
                    IID_WIN10_ALT1,
                    IID_WIN10_ALT2,
                    IID_WIN11_ALT1,
                    IID_WIN11_ALT2,
                    IID_WIN11_23H2
                ];
            }
        }

        private static IPolicyConfigAdapter? CreateAdapterForIid(string iidString, IntPtr pFactory)
        {
            object comObject = Marshal.GetObjectForIUnknown(pFactory);
            if (comObject == null) return null;

            return iidString switch
            {
                IID_WIN11_23H2 => new Win11_23H2Adapter((IAudioPolicyConfigWin11_23H2)comObject),
                IID_WIN11_ALT1 => new Win11AltAdapter((IAudioPolicyConfigWin11Alt)comObject),
                IID_WIN11_ALT2 => new Win11Alt2Adapter((IAudioPolicyConfigWin11Alt2)comObject),
                IID_WIN10_PRIMARY => new Win10Adapter((IAudioPolicyConfigWin10)comObject),
                IID_WIN10_ALT1 => new Win10AltAdapter((IAudioPolicyConfigWin10Alt)comObject),
                IID_WIN10_ALT2 => new Win10Alt2Adapter((IAudioPolicyConfigWin10Alt2)comObject),
                _ => null
            };
        }

        #region Public IAudioPolicyConfigWrapper Implementation

        public int SetPersistedDefaultAudioEndpoint(uint processId, string? deviceId, ERole role = ERole.eMultimedia)
        {
            return SetPersistedDefaultAudioEndpoint(processId, deviceId, role, EDataFlow.eRender);
        }

        public int SetPersistedDefaultAudioEndpoint(uint processId, string? deviceId, ERole role, EDataFlow flow)
        {
            ThrowIfDisposed();
            if (!IsSupported || _adapter == null) return AudioHResults.E_NOTIMPL;
            if (processId == 0) return AudioHResults.E_INVALIDARG;

            try
            {
                return _adapter.SetPersistedDefaultAudioEndpoint(processId, flow, role, deviceId);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[AudioPolicyConfigWrapper] SetPersistedDefaultAudioEndpoint failed: {ex.Message}");
                return Marshal.GetHRForException(ex);
            }
        }

        public int ClearPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia)
        {
            return ClearPersistedDefaultAudioEndpoint(processId, role, EDataFlow.eRender);
        }

        public int ClearPersistedDefaultAudioEndpoint(uint processId, ERole role, EDataFlow flow)
        {
            ThrowIfDisposed();
            if (!IsSupported || _adapter == null) return AudioHResults.E_NOTIMPL;
            if (processId == 0) return AudioHResults.E_INVALIDARG;

            try
            {
                // Passing empty string or null to SetPersistedDefaultAudioEndpoint clears the routing override in Windows
                return _adapter.SetPersistedDefaultAudioEndpoint(processId, flow, role, string.Empty);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[AudioPolicyConfigWrapper] ClearPersistedDefaultAudioEndpoint failed: {ex.Message}");
                return Marshal.GetHRForException(ex);
            }
        }

        public string? GetPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia)
        {
            return GetPersistedDefaultAudioEndpoint(processId, role, EDataFlow.eRender);
        }

        public string? GetPersistedDefaultAudioEndpoint(uint processId, ERole role, EDataFlow flow)
        {
            ThrowIfDisposed();
            if (!IsSupported || _adapter == null) return null;
            if (processId == 0) return null;

            try
            {
                int hr = _adapter.GetPersistedDefaultAudioEndpoint(processId, flow, role, out string? deviceId);
                return (hr == AudioHResults.S_OK && !string.IsNullOrEmpty(deviceId)) ? deviceId : null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[AudioPolicyConfigWrapper] GetPersistedDefaultAudioEndpoint failed: {ex.Message}");
                return null;
            }
        }

        public int ClearAllPersistedDefaultAudioEndpoints()
        {
            ThrowIfDisposed();
            if (!IsSupported || _adapter == null) return AudioHResults.E_NOTIMPL;

            try
            {
                return _adapter.ClearAllPersistedDefaultAudioEndpoints();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[AudioPolicyConfigWrapper] ClearAllPersistedDefaultAudioEndpoints failed: {ex.Message}");
                return Marshal.GetHRForException(ex);
            }
        }

        #endregion

        #region Disposal

        private void ThrowIfDisposed()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(AudioPolicyConfigWrapper));
            }
        }

        public void Dispose()
        {
            if (!_isDisposed)
            {
                _isDisposed = true;
                _adapter?.Release();
                GC.SuppressFinalize(this);
            }
        }

        #endregion

        #region Internal Adapter Pattern

        private interface IPolicyConfigAdapter
        {
            int SetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, string? deviceId);
            int GetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, out string? deviceId);
            int ClearAllPersistedDefaultAudioEndpoints();
            void Release();
        }

        private sealed class Win11_23H2Adapter : IPolicyConfigAdapter
        {
            private readonly IAudioPolicyConfigWin11_23H2 _com;
            public Win11_23H2Adapter(IAudioPolicyConfigWin11_23H2 com) => _com = com;
            public int SetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, string? dev) => _com.SetPersistedDefaultAudioEndpoint(pid, flow, role, dev);
            public int GetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, out string? dev) => _com.GetPersistedDefaultAudioEndpoint(pid, flow, role, out dev);
            public int ClearAllPersistedDefaultAudioEndpoints() => _com.ClearAllPersistedDefaultAudioEndpoints();
            public void Release() { if (Marshal.IsComObject(_com)) Marshal.ReleaseComObject(_com); }
        }

        private sealed class Win11AltAdapter : IPolicyConfigAdapter
        {
            private readonly IAudioPolicyConfigWin11Alt _com;
            public Win11AltAdapter(IAudioPolicyConfigWin11Alt com) => _com = com;
            public int SetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, string? dev) => _com.SetPersistedDefaultAudioEndpoint(pid, flow, role, dev);
            public int GetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, out string? dev) => _com.GetPersistedDefaultAudioEndpoint(pid, flow, role, out dev);
            public int ClearAllPersistedDefaultAudioEndpoints() => _com.ClearAllPersistedDefaultAudioEndpoints();
            public void Release() { if (Marshal.IsComObject(_com)) Marshal.ReleaseComObject(_com); }
        }

        private sealed class Win11Alt2Adapter : IPolicyConfigAdapter
        {
            private readonly IAudioPolicyConfigWin11Alt2 _com;
            public Win11Alt2Adapter(IAudioPolicyConfigWin11Alt2 com) => _com = com;
            public int SetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, string? dev) => _com.SetPersistedDefaultAudioEndpoint(pid, flow, role, dev);
            public int GetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, out string? dev) => _com.GetPersistedDefaultAudioEndpoint(pid, flow, role, out dev);
            public int ClearAllPersistedDefaultAudioEndpoints() => _com.ClearAllPersistedDefaultAudioEndpoints();
            public void Release() { if (Marshal.IsComObject(_com)) Marshal.ReleaseComObject(_com); }
        }

        private sealed class Win10Adapter : IPolicyConfigAdapter
        {
            private readonly IAudioPolicyConfigWin10 _com;
            public Win10Adapter(IAudioPolicyConfigWin10 com) => _com = com;
            public int SetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, string? dev) => _com.SetPersistedDefaultAudioEndpoint(pid, flow, role, dev);
            public int GetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, out string? dev) => _com.GetPersistedDefaultAudioEndpoint(pid, flow, role, out dev);
            public int ClearAllPersistedDefaultAudioEndpoints() => _com.ClearAllPersistedDefaultAudioEndpoints();
            public void Release() { if (Marshal.IsComObject(_com)) Marshal.ReleaseComObject(_com); }
        }

        private sealed class Win10AltAdapter : IPolicyConfigAdapter
        {
            private readonly IAudioPolicyConfigWin10Alt _com;
            public Win10AltAdapter(IAudioPolicyConfigWin10Alt com) => _com = com;
            public int SetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, string? dev) => _com.SetPersistedDefaultAudioEndpoint(pid, flow, role, dev);
            public int GetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, out string? dev) => _com.GetPersistedDefaultAudioEndpoint(pid, flow, role, out dev);
            public int ClearAllPersistedDefaultAudioEndpoints() => _com.ClearAllPersistedDefaultAudioEndpoints();
            public void Release() { if (Marshal.IsComObject(_com)) Marshal.ReleaseComObject(_com); }
        }

        private sealed class Win10Alt2Adapter : IPolicyConfigAdapter
        {
            private readonly IAudioPolicyConfigWin10Alt2 _com;
            public Win10Alt2Adapter(IAudioPolicyConfigWin10Alt2 com) => _com = com;
            public int SetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, string? dev) => _com.SetPersistedDefaultAudioEndpoint(pid, flow, role, dev);
            public int GetPersistedDefaultAudioEndpoint(uint pid, EDataFlow flow, ERole role, out string? dev) => _com.GetPersistedDefaultAudioEndpoint(pid, flow, role, out dev);
            public int ClearAllPersistedDefaultAudioEndpoints() => _com.ClearAllPersistedDefaultAudioEndpoints();
            public void Release() { if (Marshal.IsComObject(_com)) Marshal.ReleaseComObject(_com); }
        }

        #endregion
    }
}
