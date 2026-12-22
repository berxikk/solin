using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

/// <summary>
/// Compacts the .NET managed heap (including LOH) and asks Windows to trim unused
/// startup/temporary pages from Solin's working set so resident RAM stays minimal.
/// </summary>
public static class MemoryTrim
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSizeEx(IntPtr hProcess, nint dwMinimumWorkingSetSize, nint dwMaximumWorkingSetSize, uint flags);

    private static long _lastTrimTick;

    public static void Trim(bool force = false)
    {
        long now = Environment.TickCount64;
        if (!force && now - Volatile.Read(ref _lastTrimTick) < 30_000) return;
        Volatile.Write(ref _lastTrimTick, now);
        try
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: false, compacting: true);
            SetProcessWorkingSetSizeEx(Process.GetCurrentProcess().Handle, -1, -1, 0);
        }
        catch { /* best effort */ }
    }
}
