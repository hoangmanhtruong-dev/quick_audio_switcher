using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services;

public class ForegroundWatcher : IForegroundWatcher
{
    private readonly IProcessTreeProvider _processTreeProvider;
    private readonly object _syncLock = new();
    private Thread? _hookThread;
    private uint _hookThreadId;
    private nint _hookHandle = nint.Zero;
    private Win32Native.WinEventDelegate? _winEventDelegate;
    private GCHandle _gcHandle;
    private TaskCompletionSource<bool>? _initTcs;
    private bool _disposed;

    public bool IsRunning => _hookHandle != nint.Zero;
    public string? CurrentForegroundProcess { get; private set; }
    public int CurrentForegroundProcessId { get; private set; }
    public nint CurrentForegroundHwnd { get; private set; }
    public event EventHandler<ForegroundProcessChangedEventArgs>? ForegroundProcessChanged;

    public ForegroundWatcher(IProcessTreeProvider? processTreeProvider = null)
    {
        _processTreeProvider = processTreeProvider ?? new WindowsProcessTreeProvider();
    }

    public void Start()
    {
        lock (_syncLock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ForegroundWatcher));
            if (_hookThread != null && _hookThread.IsAlive) return;

            _initTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _hookThread = new Thread(HookThreadProc)
            {
                Name = "QAS_ForegroundWatcherThread",
                IsBackground = true
            };
            _hookThread.SetApartmentState(ApartmentState.STA);
            _hookThread.Start();

            // Wait briefly for the hook to initialize
            try
            {
                _initTcs.Task.Wait(TimeSpan.FromMilliseconds(500));
            }
            catch (System.Exception swallowedEx3)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx3);
                // Degrade gracefully if initialization timed out
            }

            // Capture initial foreground window if one is active
            CaptureCurrentForeground();
        }
    }

    public void Stop()
    {
        lock (_syncLock)
        {
            if (_hookThreadId != 0)
            {
                Win32Native.PostThreadMessage(_hookThreadId, Win32Native.WM_QUIT, 0, 0);
                if (_hookThread != null && _hookThread.IsAlive)
                {
                    _hookThread.Join(TimeSpan.FromMilliseconds(200));
                }
                _hookThread = null;
                _hookThreadId = 0;
            }
        }
    }

    private void CaptureCurrentForeground()
    {
        try
        {
            nint hwnd = Win32Native.GetForegroundWindow();
            if (hwnd != nint.Zero)
            {
                Win32Native.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid != 0)
                {
                    int processId = (int)pid;
                    string? imagePath = _processTreeProvider.GetProcessImagePath(processId);
                    string procName = !string.IsNullOrEmpty(imagePath)
                        ? Path.GetFileName(imagePath)
                        : $"process_{processId}.exe";

                    CurrentForegroundHwnd = hwnd;
                    CurrentForegroundProcessId = processId;
                    CurrentForegroundProcess = procName;
                }
            }
        }
        catch (System.Exception swallowedEx4)
        {
            QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx4);
            // Shield against errors querying foreground
        }
    }

    private void HookThreadProc()
    {
        try
        {
            _hookThreadId = Win32Native.GetCurrentThreadId();
            _winEventDelegate = OnWinEventCallback;
            _gcHandle = GCHandle.Alloc(_winEventDelegate);

            _hookHandle = Win32Native.SetWinEventHook(
                Win32Native.EVENT_SYSTEM_FOREGROUND,
                Win32Native.EVENT_SYSTEM_FOREGROUND,
                nint.Zero,
                _winEventDelegate,
                0,
                0,
                Win32Native.WINEVENT_OUTOFCONTEXT | Win32Native.WINEVENT_SKIPOWNPROCESS);

            _initTcs?.TrySetResult(_hookHandle != nint.Zero);

            while (Win32Native.GetMessage(out var msg, nint.Zero, 0, 0))
            {
                Win32Native.TranslateMessage(ref msg);
                Win32Native.DispatchMessage(ref msg);
            }
        }
        catch (Exception ex)
        {
            _initTcs?.TrySetException(ex);
        }
        finally
        {
            if (_hookHandle != nint.Zero)
            {
                try
                {
                    Win32Native.UnhookWinEvent(_hookHandle);
                }
                catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
                _hookHandle = nint.Zero;
            }
            if (_gcHandle.IsAllocated)
            {
                try
                {
                    _gcHandle.Free();
                }
                catch (System.Exception swallowedEx2) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2); }
            }
        }
    }

    private void OnWinEventCallback(nint hWinEventHook, uint eventType, nint hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (eventType != Win32Native.EVENT_SYSTEM_FOREGROUND || hwnd == nint.Zero)
            return;

        try
        {
            Win32Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return;

            int processId = (int)pid;
            string? imagePath = _processTreeProvider.GetProcessImagePath(processId);
            string procName = !string.IsNullOrEmpty(imagePath)
                ? Path.GetFileName(imagePath)
                : $"process_{processId}.exe";

            CurrentForegroundHwnd = hwnd;
            CurrentForegroundProcessId = processId;
            CurrentForegroundProcess = procName;

            ForegroundProcessChanged?.Invoke(this, new ForegroundProcessChangedEventArgs(hwnd, processId, procName));
        }
        catch (System.Exception swallowedEx5)
        {
            QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx5);
            // Shield hook callback from unhandled exceptions
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        GC.SuppressFinalize(this);
    }
}
