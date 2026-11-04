using System;
using System.Runtime.InteropServices;

namespace QuickAudioSwitcher.Core.Interop
{
    /// <summary>
    /// High-level wrapper interface for per-app audio routing COM interop across all Windows 10 &amp; 11 builds.
    /// Fully mockable for unit and E2E testing.
    /// </summary>
    public interface IAudioPolicyConfigWrapper : IDisposable
    {
        /// <summary>
        /// Gets whether per-app audio policy configuration is supported and active on the current system.
        /// Evaluates to false on unsupported OS builds or restricted environments without throwing.
        /// </summary>
        bool IsSupported { get; }

        /// <summary>
        /// Gets the active COM Interface ID (GUID) used to bind to AudioPolicyConfig, or empty if unsupported.
        /// </summary>
        string CurrentIid { get; }

        /// <summary>
        /// Gets the detected Windows OS build number.
        /// </summary>
        int CurrentBuildNumber { get; }

        /// <summary>
        /// Persistently assigns the default audio endpoint for the specified process.
        /// </summary>
        /// <param name="processId">Target process ID (PID).</param>
        /// <param name="deviceId">Endpoint device ID string. If null or empty, the routing is cleared.</param>
        /// <param name="role">Audio role (defaults to eMultimedia).</param>
        /// <returns>HRESULT code (0 = S_OK, 0x80004001 = E_NOTIMPL).</returns>
        int SetPersistedDefaultAudioEndpoint(uint processId, string? deviceId, ERole role = ERole.eMultimedia);

        /// <summary>
        /// Persistently assigns the default audio endpoint with explicit data flow.
        /// </summary>
        int SetPersistedDefaultAudioEndpoint(uint processId, string? deviceId, ERole role, EDataFlow flow);

        /// <summary>
        /// Clears the persisted audio endpoint override for the specified process, restoring system default.
        /// </summary>
        /// <param name="processId">Target process ID (PID).</param>
        /// <param name="role">Audio role (defaults to eMultimedia).</param>
        /// <returns>HRESULT code (0 = S_OK).</returns>
        int ClearPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia);

        /// <summary>
        /// Clears the persisted audio endpoint override with explicit data flow.
        /// </summary>
        int ClearPersistedDefaultAudioEndpoint(uint processId, ERole role, EDataFlow flow);

        /// <summary>
        /// Retrieves the currently persisted audio endpoint ID for the specified process.
        /// </summary>
        /// <param name="processId">Target process ID (PID).</param>
        /// <param name="role">Audio role (defaults to eMultimedia).</param>
        /// <returns>Device ID string, or null if no override is set or unsupported.</returns>
        string? GetPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia);

        /// <summary>
        /// Retrieves the currently persisted audio endpoint ID with explicit data flow.
        /// </summary>
        string? GetPersistedDefaultAudioEndpoint(uint processId, ERole role, EDataFlow flow);

        /// <summary>
        /// Clears all persisted audio endpoint overrides across all processes in the system.
        /// </summary>
        int ClearAllPersistedDefaultAudioEndpoints();
    }

    #region Internal COM Interfaces for AudioPolicyConfig

    // Common COM method contract across all Windows 10 & 11 builds:
    // Slots 0-2: IUnknown (QueryInterface, AddRef, Release)
    // Slots 3-24: 22 Internal policy methods (Slot3 - Slot24)
    // Slot 25: SetPersistedDefaultAudioEndpoint
    // Slot 26: GetPersistedDefaultAudioEndpoint
    // Slot 27: ClearAllPersistedDefaultAudioEndpoints

    [ComImport]
    [Guid("c8adbd64-e71e-48a0-a4de-185c395da317")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioPolicyConfigWin11_23H2
    {
        void _Slot3();  void _Slot4();  void _Slot5();  void _Slot6();
        void _Slot7();  void _Slot8();  void _Slot9();  void _Slot10();
        void _Slot11(); void _Slot12(); void _Slot13(); void _Slot14();
        void _Slot15(); void _Slot16(); void _Slot17(); void _Slot18();
        void _Slot19(); void _Slot20(); void _Slot21(); void _Slot22();
        void _Slot23(); void _Slot24();

        [PreserveSig]
        int SetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string? deviceId);

        [PreserveSig]
        int GetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] out string? deviceId);

        [PreserveSig]
        int ClearAllPersistedDefaultAudioEndpoints();
    }

    [ComImport]
    [Guid("ab3d4648-e242-459f-b02f-541c70306324")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioPolicyConfigWin11
    {
        void _Slot3();  void _Slot4();  void _Slot5();  void _Slot6();
        void _Slot7();  void _Slot8();  void _Slot9();  void _Slot10();
        void _Slot11(); void _Slot12(); void _Slot13(); void _Slot14();
        void _Slot15(); void _Slot16(); void _Slot17(); void _Slot18();
        void _Slot19(); void _Slot20(); void _Slot21(); void _Slot22();
        void _Slot23(); void _Slot24();

        [PreserveSig]
        int SetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string? deviceId);

        [PreserveSig]
        int GetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] out string? deviceId);

        [PreserveSig]
        int ClearAllPersistedDefaultAudioEndpoints();
    }

    [ComImport]
    [Guid("ab21acdc-e1cd-4532-af52-4589d3807639")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioPolicyConfigWin11Alt
    {
        void _Slot3();  void _Slot4();  void _Slot5();  void _Slot6();
        void _Slot7();  void _Slot8();  void _Slot9();  void _Slot10();
        void _Slot11(); void _Slot12(); void _Slot13(); void _Slot14();
        void _Slot15(); void _Slot16(); void _Slot17(); void _Slot18();
        void _Slot19(); void _Slot20(); void _Slot21(); void _Slot22();
        void _Slot23(); void _Slot24();

        [PreserveSig]
        int SetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string? deviceId);

        [PreserveSig]
        int GetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] out string? deviceId);

        [PreserveSig]
        int ClearAllPersistedDefaultAudioEndpoints();
    }

    [ComImport]
    [Guid("ab21acdc-e1c1-4532-8431-5079a2648324")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioPolicyConfigWin11Alt2
    {
        void _Slot3();  void _Slot4();  void _Slot5();  void _Slot6();
        void _Slot7();  void _Slot8();  void _Slot9();  void _Slot10();
        void _Slot11(); void _Slot12(); void _Slot13(); void _Slot14();
        void _Slot15(); void _Slot16(); void _Slot17(); void _Slot18();
        void _Slot19(); void _Slot20(); void _Slot21(); void _Slot22();
        void _Slot23(); void _Slot24();

        [PreserveSig]
        int SetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string? deviceId);

        [PreserveSig]
        int GetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] out string? deviceId);

        [PreserveSig]
        int ClearAllPersistedDefaultAudioEndpoints();
    }

    [ComImport]
    [Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioPolicyConfigWin10
    {
        void _Slot3();  void _Slot4();  void _Slot5();  void _Slot6();
        void _Slot7();  void _Slot8();  void _Slot9();  void _Slot10();
        void _Slot11(); void _Slot12(); void _Slot13(); void _Slot14();
        void _Slot15(); void _Slot16(); void _Slot17(); void _Slot18();
        void _Slot19(); void _Slot20(); void _Slot21(); void _Slot22();
        void _Slot23(); void _Slot24();

        [PreserveSig]
        int SetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string? deviceId);

        [PreserveSig]
        int GetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] out string? deviceId);

        [PreserveSig]
        int ClearAllPersistedDefaultAudioEndpoints();
    }

    [ComImport]
    [Guid("2a59116d-6c4f-45e0-a74f-707e3f325e8e")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioPolicyConfigWin10Alt
    {
        void _Slot3();  void _Slot4();  void _Slot5();  void _Slot6();
        void _Slot7();  void _Slot8();  void _Slot9();  void _Slot10();
        void _Slot11(); void _Slot12(); void _Slot13(); void _Slot14();
        void _Slot15(); void _Slot16(); void _Slot17(); void _Slot18();
        void _Slot19(); void _Slot20(); void _Slot21(); void _Slot22();
        void _Slot23(); void _Slot24();

        [PreserveSig]
        int SetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string? deviceId);

        [PreserveSig]
        int GetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] out string? deviceId);

        [PreserveSig]
        int ClearAllPersistedDefaultAudioEndpoints();
    }

    [ComImport]
    [Guid("2a59116d-6c4f-45e0-a74f-707e3f32bb9e")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioPolicyConfigWin10Alt2
    {
        void _Slot3();  void _Slot4();  void _Slot5();  void _Slot6();
        void _Slot7();  void _Slot8();  void _Slot9();  void _Slot10();
        void _Slot11(); void _Slot12(); void _Slot13(); void _Slot14();
        void _Slot15(); void _Slot16(); void _Slot17(); void _Slot18();
        void _Slot19(); void _Slot20(); void _Slot21(); void _Slot22();
        void _Slot23(); void _Slot24();

        [PreserveSig]
        int SetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string? deviceId);

        [PreserveSig]
        int GetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] out string? deviceId);

        [PreserveSig]
        int ClearAllPersistedDefaultAudioEndpoints();
    }

    #endregion
}
