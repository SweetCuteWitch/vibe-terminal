namespace VibeTerminal.Core.Monitor;

public static class ProcessTree
{
    private static readonly string[] ConsoleHosts = ["conhost.exe", "OpenConsole.exe"];

    /// <summary>The root and all of its descendants (cycle-safe).</summary>
    public static IReadOnlySet<int> Descendants(IReadOnlyList<ProcInfo> all, int rootPid)
    {
        var children = all.Where(p => p.Pid != p.ParentPid).ToLookup(p => p.ParentPid);
        var result = new HashSet<int> { rootPid };
        var queue = new Queue<int>([rootPid]);
        while (queue.Count > 0)
            foreach (var c in children[queue.Dequeue()])
                if (result.Add(c.Pid)) queue.Enqueue(c.Pid);
        return result;
    }

    /// <summary>True if the shell has any descendant other than console host processes.</summary>
    public static bool HasActiveChildren(IReadOnlyList<ProcInfo> all, int shellPid)
    {
        var tree = Descendants(all, shellPid);
        return all.Any(p => p.Pid != shellPid && tree.Contains(p.Pid) &&
                            !ConsoleHosts.Contains(p.Name, StringComparer.OrdinalIgnoreCase));
    }
}
