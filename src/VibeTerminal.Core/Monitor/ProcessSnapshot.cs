using System.Runtime.InteropServices;

namespace VibeTerminal.Core.Monitor;

/// <param name="StartTime">Process creation time (FILETIME), 0 if unknown (e.g. access denied).</param>
public readonly record struct ProcInfo(int Pid, int ParentPid, string Name, long StartTime = 0);

public static unsafe class ProcessSnapshot
{
    private const uint TH32CS_SNAPPROCESS = 0x2;

    // Blittable layout (fixed buffer) so the 400-odd calls per snapshot don't marshal strings.
    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESSENTRY32W
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        public fixed char szExeFile[260];
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll")] private static extern int Process32FirstW(IntPtr snap, PROCESSENTRY32W* e);
    [DllImport("kernel32.dll")] private static extern int Process32NextW(IntPtr snap, PROCESSENTRY32W* e);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    /// <summary>Creation time (FILETIME) of a process, 0 if unknown.</summary>
    public static long StartTimeOf(int pid)
    {
        if (pid == 0) return 0;
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return 0;
        try { return GetProcessTimes(h, out var c, out _, out _, out _) ? c : 0; }
        finally { CloseHandle(h); }
    }

    public static IReadOnlyList<ProcInfo> Take()
    {
        var list = new List<ProcInfo>(512);
        var snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return list;
        try
        {
            var e = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
            if (Process32FirstW(snap, &e) == 0) return list;
            do list.Add(new ProcInfo((int)e.th32ProcessID, (int)e.th32ParentProcessID, new string(e.szExeFile)));
            while (Process32NextW(snap, &e) != 0);
        }
        finally { CloseHandle(snap); }
        return list;
    }
}
