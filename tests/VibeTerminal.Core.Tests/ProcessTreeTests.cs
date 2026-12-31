using VibeTerminal.Core.Monitor;

namespace VibeTerminal.Core.Tests;

public class ProcessTreeTests
{
    private static readonly ProcInfo[] Sample =
    [
        new(1, 0, "pwsh.exe"), new(2, 1, "node.exe"), new(3, 2, "claude.exe"), new(4, 1, "git.exe"), new(5, 0, "other.exe"),
    ];

    [Fact]
    public void Descendants_collects_whole_tree() =>
        Assert.Equal(new HashSet<int> { 1, 2, 3, 4 }, ProcessTree.Descendants(Sample, 1));

    [Fact]
    public void Descendants_survives_cycle()
    {
        ProcInfo[] cyc = [new(2, 3, "a"), new(3, 2, "b")];
        Assert.Equal(new HashSet<int> { 2, 3 }, ProcessTree.Descendants(cyc, 2));
    }

    [Fact]
    public void Descendants_ignore_older_process_with_reused_parent_pid()
    {
        // HuionTablet.exe was started long before the shell by a process whose PID the shell later reused.
        ProcInfo[] reused = [new(19464, 1, "powershell.exe", StartTime: 1000), new(19788, 19464, "HuionTablet.exe", StartTime: 10)];
        Assert.Equal(new HashSet<int> { 19464 }, ProcessTree.Descendants(reused, 19464));
        Assert.False(ProcessTree.HasActiveChildren(reused, 19464));
    }

    [Fact]
    public void Descendants_exclude_child_with_unknown_start_when_parent_known()
    {
        ProcInfo[] list = [new(10, 1, "pwsh.exe", StartTime: 1000), new(11, 10, "protected.exe", StartTime: 0), new(12, 10, "node.exe", StartTime: 2000)];
        Assert.Equal(new HashSet<int> { 10, 12 }, ProcessTree.Descendants(list, 10));
    }

    [Fact]
    public void Start_time_lookup_works_for_current_process() =>
        Assert.True(ProcessSnapshot.StartTimeOf(Environment.ProcessId) > 0);

    [Fact]
    public void Lookup_is_used_when_snapshot_has_no_start_times()
    {
        ProcInfo[] reused = [new(19464, 1, "powershell.exe"), new(19788, 19464, "HuionTablet.exe")];
        var times = new Dictionary<int, long> { [19464] = 1000, [19788] = 10 };
        Assert.Equal(new HashSet<int> { 19464 }, ProcessTree.Descendants(reused, 19464, pid => times[pid]));
    }

    [Fact]
    public void Real_child_is_found_with_real_start_times()
    {
        using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 5 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            var tree = ProcessTree.Descendants(ProcessSnapshot.Take(), Environment.ProcessId, ProcessSnapshot.StartTimeOf);
            Assert.Contains(child.Id, tree);
        }
        finally { child.Kill(true); }
    }

    [Fact]
    public void Descendants_of_unknown_root_is_root_only() =>
        Assert.Equal(new HashSet<int> { 99 }, ProcessTree.Descendants(Sample, 99));

    [Fact]
    public void HasActiveChildren_ignores_conhost()
    {
        ProcInfo[] onlyConhost = [new(10, 0, "pwsh.exe"), new(11, 10, "conhost.exe"), new(12, 10, "OpenConsole.exe")];
        Assert.False(ProcessTree.HasActiveChildren(onlyConhost, 10));
        ProcInfo[] withNode = [.. onlyConhost, new(13, 10, "node.exe")];
        Assert.True(ProcessTree.HasActiveChildren(withNode, 10));
    }

    [Fact]
    public void Snapshot_contains_current_process()
    {
        var all = ProcessSnapshot.Take();
        Assert.Contains(all, p => p.Pid == Environment.ProcessId);
    }
}

public class SystemStatsTests
{
    [Fact]
    public void CpuMath_percent() => Assert.Equal(50.0, CpuMath.Percent(idleDelta: 50, kernelDelta: 80, userDelta: 20), 3);

    [Fact]
    public void CpuMath_zero_total_is_zero() => Assert.Equal(0.0, CpuMath.Percent(0, 0, 0));

    [Fact]
    public void Memory_reports_nonzero_total()
    {
        var (used, total) = new SystemStats().Memory();
        Assert.True(total > 0);
        Assert.True(used <= total);
    }

    [Fact]
    public void SampleProcesses_current_process_has_working_set()
    {
        var stats = new SystemStats();
        var (ws, cpu) = stats.SampleProcesses("self", new HashSet<int> { Environment.ProcessId });
        Assert.True(ws > 0);
        Assert.Equal(0.0, cpu); // first sample has no baseline
    }

    [Fact]
    public void SampleProcesses_skips_dead_pids()
    {
        var (ws, _) = new SystemStats().SampleProcesses("x", new HashSet<int> { 999999 });
        Assert.Equal(0ul, ws);
    }

    [Fact]
    public void SampleCpuPercent_first_call_is_zero_then_in_range()
    {
        var s = new SystemStats();
        Assert.Equal(0.0, s.SampleCpuPercent());
        Thread.Sleep(100);
        var p = s.SampleCpuPercent();
        Assert.InRange(p, 0.0, 100.0);
    }
}
