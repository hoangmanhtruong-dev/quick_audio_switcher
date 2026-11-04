using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services;

public interface IProcessTreeProvider
{
    IReadOnlyDictionary<int, int> GetProcessParentMap();
    string? GetProcessImagePath(int processId);
}

public class WindowsProcessTreeProvider : IProcessTreeProvider
{
    public IReadOnlyDictionary<int, int> GetProcessParentMap()
    {
        var map = new Dictionary<int, int>();
        nint hSnapshot = Win32Native.CreateToolhelp32Snapshot(Win32Native.TH32CS_SNAPPROCESS, 0);

        if (hSnapshot == Win32Native.INVALID_HANDLE_VALUE)
            return map;

        try
        {
            var entry = new Win32Native.PROCESSENTRY32
            {
                dwSize = (uint)Marshal.SizeOf<Win32Native.PROCESSENTRY32>()
            };

            if (Win32Native.Process32First(hSnapshot, ref entry))
            {
                do
                {
                    map[(int)entry.th32ProcessID] = (int)entry.th32ParentProcessID;
                }
                while (Win32Native.Process32Next(hSnapshot, ref entry));
            }
        }
        finally
        {
            Win32Native.CloseHandle(hSnapshot);
        }

        return map;
    }

    public string? GetProcessImagePath(int processId)
    {
        if (processId <= 0)
            return null;

        // Step 1: QueryFullProcessImageName via PROCESS_QUERY_LIMITED_INFORMATION (EC-3 UIPI resilience)
        nint hProcess = Win32Native.OpenProcess(Win32Native.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        if (hProcess != nint.Zero)
        {
            try
            {
                var sb = new StringBuilder(1024);
                uint size = (uint)sb.Capacity;
                if (Win32Native.QueryFullProcessImageName(hProcess, 0, sb, ref size))
                {
                    return sb.ToString();
                }
            }
            finally
            {
                Win32Native.CloseHandle(hProcess);
            }
        }

        // Step 2: Fallback to .NET Process.ProcessName (safe for elevated processes via performance counters)
        try
        {
            using var proc = Process.GetProcessById(processId);
            return proc.ProcessName + ".exe";
        }
        catch (System.Exception swallowedEx1)
        {
            QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1);
            // Step 3: Hardened fallback for PPL / terminated processes
            return null;
        }
    }
}
