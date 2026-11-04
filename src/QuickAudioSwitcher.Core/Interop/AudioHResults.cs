using System;
using System.Runtime.InteropServices;

namespace QuickAudioSwitcher.Core.Interop
{
    public static class AudioHResults
    {
        public const int S_OK = 0;
        public const int S_FALSE = 1;

        // Core Audio WASAPI Errors (Facility 0x889)
        public const int AUDCLNT_E_NOT_INITIALIZED = unchecked((int)0x88890001);
        public const int AUDCLNT_E_ALREADY_INITIALIZED = unchecked((int)0x88890002);
        public const int AUDCLNT_E_SERVICE_NOT_RUNNING = unchecked((int)0x88890003);
        public const int AUDCLNT_E_DEVICE_INVALIDATED = unchecked((int)0x88890004);
        public const int AUDCLNT_E_UNSUPPORTED_FORMAT = unchecked((int)0x88890008);
        public const int AUDCLNT_E_DEVICE_IN_USE = unchecked((int)0x8889000A);
        public const int AUDCLNT_E_EXCLUSIVE_MODE_NOT_ALLOWED = unchecked((int)0x8889000E);

        // Win32 / COM Standard Errors
        public const int ERROR_GEN_FAILURE = unchecked((int)0x8007001F);
        public const int E_NOTFOUND = unchecked((int)0x80070490);
        public const int REGDB_E_CLASSNOTREG = unchecked((int)0x80040154);
        public const int E_ACCESSDENIED = unchecked((int)0x80070005);
        public const int E_INVALIDARG = unchecked((int)0x80070057);
        public const int E_POINTER = unchecked((int)0x80004003);
        public const int E_NOTIMPL = unchecked((int)0x80004001);
        public const int E_NOINTERFACE = unchecked((int)0x80004002);
        public const int E_FAIL = unchecked((int)0x80004005);
        public const int RPC_E_DISCONNECTED = unchecked((int)0x80010108);
        public const int RPC_S_SERVER_UNAVAILABLE = unchecked((int)0x800706BA);
        public const int RPC_E_SERVER_DIED = unchecked((int)0x8001011F);

        public static bool IsSuccess(int hr) => hr >= 0;

        public static bool IsDeviceInvalidated(int hr) =>
            hr == AUDCLNT_E_DEVICE_INVALIDATED ||
            hr == E_NOTFOUND ||
            hr == ERROR_GEN_FAILURE ||
            hr == AUDCLNT_E_NOT_INITIALIZED ||
            hr == RPC_E_DISCONNECTED ||
            hr == RPC_S_SERVER_UNAVAILABLE ||
            hr == RPC_E_SERVER_DIED;

        public static bool IsDeviceInvalidated(Exception ex)
        {
            if (ex is COMException comEx)
            {
                return IsDeviceInvalidated(comEx.HResult);
            }
            return false;
        }

        public static bool IsNotFound(int hr) => hr == E_NOTFOUND;
    }
}
