using System.Diagnostics;
using System.Threading;
using DeskBox.Interop;

namespace DeskBox.Services;

/// <summary>
/// 轻量级外部守护进程管理：当主进程被任务管理器等工具强制终止时，
/// 立即将隐藏的 Windows 原生桌面图标恢复显示，避免桌面永久变空。
/// </summary>
public sealed class NativeIconRestoreGuard : IDisposable
{
    private EventWaitHandle? _cleanExitEvent;
    private Process? _guardProcess;
    private bool _stoppedCleanly;

    public bool IsRunning =>
        !_stoppedCleanly &&
        _guardProcess != null &&
        !HasExitedSafe(_guardProcess);

    public void Start()
    {
        if (IsRunning)
            return;

        DisposeCurrentHandles();
        _stoppedCleanly = false;

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
            return;

        int parentPid = Environment.ProcessId;
        string eventName = $@"Local\DeskBox_CleanExit_{parentPid}_{Guid.NewGuid():N}";

        try
        {
            _cleanExitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, eventName);
            _guardProcess = Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--restore-guard {parentPid} \"{eventName}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch
        {
            DisposeCurrentHandles();
        }
    }

    public void StopCleanly()
    {
        _stoppedCleanly = true;
        try
        {
            _cleanExitEvent?.Set();
        }
        catch
        {
        }
        DisposeCurrentHandles();
    }

    public void Dispose()
    {
        StopCleanly();
    }

    private void DisposeCurrentHandles()
    {
        try { _cleanExitEvent?.Dispose(); } catch { }
        _cleanExitEvent = null;

        try { _guardProcess?.Dispose(); } catch { }
        _guardProcess = null;
    }

    private static bool HasExitedSafe(Process proc)
    {
        try { return proc.HasExited; }
        catch { return true; }
    }

    /// <summary>
    /// 守护进程阻塞等待循环（纯 Win32/CLR，不初始化 WPF，常驻工作集仅约 1-2 MB）。
    /// </summary>
    public static int RunGuardLoop(int parentPid, string cleanExitEventName)
    {
        if (parentPid <= 0 || string.IsNullOrWhiteSpace(cleanExitEventName))
            return 1;

        IntPtr parentHandle = IntPtr.Zero;
        EventWaitHandle? cleanExitEvent = null;

        try
        {
            parentHandle = NativeMethods.OpenProcess(NativeMethods.SYNCHRONIZE, false, parentPid);
            if (parentHandle == IntPtr.Zero)
                return 0;

            try
            {
                cleanExitEvent = EventWaitHandle.OpenExisting(cleanExitEventName);
            }
            catch
            {
                return 0;
            }

            try
            {
                using var self = Process.GetCurrentProcess();
                NativeMethods.EmptyWorkingSet(self.Handle);
            }
            catch
            {
            }

            // handles[0] = cleanExitEvent (正常退出信号), handles[1] = parentProcess (父进程退出信号)
            IntPtr[] handles =
            [
                cleanExitEvent.SafeWaitHandle.DangerousGetHandle(),
                parentHandle
            ];

            uint waitResult = NativeMethods.WaitForMultipleObjects(
                (uint)handles.Length,
                handles,
                bWaitAll: false,
                NativeMethods.INFINITE);

            // 只有父进程句柄先触发（WAIT_OBJECT_0 + 1）才说明属于非正常/强杀退出
            if (waitResult == NativeMethods.WAIT_OBJECT_0 + 1)
            {
                // 若几乎同时收到 cleanExitEvent，再做一次非阻塞确认，避免临界竞争
                if (!cleanExitEvent.WaitOne(0))
                {
                    RestoreNativeIconsWithRetry();
                }
            }

            return 0;
        }
        catch
        {
            return 1;
        }
        finally
        {
            if (parentHandle != IntPtr.Zero)
                NativeMethods.CloseHandle(parentHandle);
            cleanExitEvent?.Dispose();
        }
    }

    private static void RestoreNativeIconsWithRetry()
    {
        var host = new DesktopHostService();
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                host.SetNativeDesktopIconsVisible(true);
                if (host.IsNativeDesktopIconsVisible())
                    break;
            }
            catch
            {
            }

            if (attempt < 3)
                Thread.Sleep(100);
        }
    }
}
