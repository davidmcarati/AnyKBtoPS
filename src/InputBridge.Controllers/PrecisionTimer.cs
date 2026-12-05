using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace InputBridge.Controllers;

/// <summary>
/// Sleeps until an absolute <see cref="Stopwatch"/> deadline using a high-resolution waitable timer
/// (Windows 10 1803+). No busy-waiting. Falls back to a normal waitable timer when unavailable.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class PrecisionTimer : IDisposable
{
    private const uint CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x00000002;
    private const uint TIMER_ALL_ACCESS = 0x1F0003;
    private const uint INFINITE = 0xFFFFFFFF;

    private readonly nint _handle;

    public PrecisionTimer()
    {
        _handle = CreateWaitableTimerExW(0, 0, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        IsHighResolution = _handle != 0;
        if (_handle == 0)
        {
            _handle = CreateWaitableTimerExW(0, 0, 0, TIMER_ALL_ACCESS);
        }

        if (_handle == 0)
        {
            throw new InvalidOperationException($"CreateWaitableTimerEx failed: {Marshal.GetLastPInvokeError()}");
        }
    }

    public bool IsHighResolution { get; }

    /// <summary>Waits until <paramref name="deadline"/> (Stopwatch ticks). Returns immediately if it already passed.</summary>
    public void WaitUntil(long deadline)
    {
        var remaining = deadline - Stopwatch.GetTimestamp();
        if (remaining <= 0)
        {
            return;
        }

        // Relative due time in 100 ns units (negative = relative).
        var due = -Math.Max(1, (long)(remaining * (10_000_000.0 / Stopwatch.Frequency)));
        if (SetWaitableTimer(_handle, in due, 0, 0, 0, false))
        {
            _ = WaitForSingleObject(_handle, INFINITE);
        }
        else
        {
            Thread.Sleep(1);
        }
    }

    public void Dispose() => CloseHandle(_handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWaitableTimer(nint timer, in long dueTime, int period, nint completion, nint arg, [MarshalAs(UnmanagedType.Bool)] bool resume);

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
