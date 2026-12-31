using System.Runtime.InteropServices;

namespace VibeTerminal.Core.Monitor;

public static class CpuMath
{
    /// <summary>System CPU % from GetSystemTimes deltas (kernel time includes idle).</summary>
    public static double Percent(ulong idleDelta, ulong kernelDelta, ulong userDelta)
    {
        ulong total = kernelDelta + userDelta;
        if (total == 0) return 0;
        return Math.Clamp((total - Math.Min(idleDelta, total)) * 100.0 / total, 0, 100);
    }
}

public sealed class SystemStats
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_MEMORY_COUNTERS
    {
        public uint cb, PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
            QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage;
    }

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr h, out ulong creation, out ulong exit, out ulong kernel, out ulong user);
    [DllImport("psapi.dll")] private static extern bool GetProcessMemoryInfo(IntPtr h, out PROCESS_MEMORY_COUNTERS c, uint cb);

    private (ulong Idle, ulong Kernel, ulong User)? _lastSystem;
    private readonly Dictionary<string, (long Ticks, ulong CpuTime)> _lastByKey = new();

    public double SampleCpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        var prev = _lastSystem;
        _lastSystem = (idle, kernel, user);
        if (prev is not { } p) return 0;
        return CpuMath.Percent(idle - p.Idle, kernel - p.Kernel, user - p.User);
    }

    public (ulong UsedBytes, ulong TotalBytes) Memory()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref m)) return (0, 0);
        return (m.ullTotalPhys - m.ullAvailPhys, m.ullTotalPhys);
    }

    /// <summary>Summed working set and CPU % (of the whole machine) of a set of processes since the previous call with the same key.</summary>
    public (ulong WorkingSetBytes, double CpuPercent) SampleProcesses(string key, IReadOnlySet<int> pids)
    {
        ulong ws = 0, cpu = 0;
        foreach (var pid in pids)
        {
            var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) continue;
            try
            {
                if (GetProcessMemoryInfo(h, out var c, (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS>()))
                    ws += (ulong)c.WorkingSetSize;
                if (GetProcessTimes(h, out _, out _, out var k, out var u))
                    cpu += k + u;
            }
            finally { CloseHandle(h); }
        }

        long now = Environment.TickCount64;
        double percent = 0;
        if (_lastByKey.TryGetValue(key, out var last) && now > last.Ticks && cpu >= last.CpuTime)
        {
            double elapsed100ns = (now - last.Ticks) * 10_000.0 * Environment.ProcessorCount;
            percent = Math.Clamp((cpu - last.CpuTime) * 100.0 / elapsed100ns, 0, 100);
        }
        _lastByKey[key] = (now, cpu);
        return (ws, percent);
    }
}
