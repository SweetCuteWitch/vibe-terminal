namespace VibeTerminal.Core.Monitor;

public static class ProcessTree
{
    private static readonly string[] ConsoleHosts = ["conhost.exe", "OpenConsole.exe"];

    /// <summary>
    /// The root and all of its descendants (cycle-safe). A process only counts as a child if it started
    /// after its parent: Windows reuses PIDs, so an old process can name a dead parent whose PID is now ours.
    /// </summary>
    /// <param name="startTimeOf">Looks up a start time when <see cref="ProcInfo.StartTime"/> is 0; called only for the root and its candidate children.</param>
    public static IReadOnlySet<int> Descendants(IReadOnlyList<ProcInfo> all, int rootPid, Func<int, long>? startTimeOf = null)
    {
        var byPid = new Dictionary<int, ProcInfo>(all.Count);
        foreach (var p in all) byPid[p.Pid] = p;
        var cache = new Dictionary<int, long>();
        long Start(int pid)
        {
            if (cache.TryGetValue(pid, out var t)) return t;
            t = byPid.TryGetValue(pid, out var pi) && pi.StartTime != 0 ? pi.StartTime : startTimeOf?.Invoke(pid) ?? 0;
            return cache[pid] = t;
        }

        var children = all.Where(p => p.Pid != p.ParentPid).ToLookup(p => p.ParentPid);
        var result = new HashSet<int> { rootPid };
        var queue = new Queue<int>([rootPid]);
        while (queue.Count > 0)
        {
            int parent = queue.Dequeue();
            var kids = children[parent];
            if (!kids.Any()) continue;
            long parentStart = Start(parent);
            foreach (var c in kids)
            {
                if (result.Contains(c.Pid)) continue;
                long childStart = Start(c.Pid);
                bool startedAfterParent = parentStart == 0 || (childStart != 0 && childStart >= parentStart);
                if (startedAfterParent && result.Add(c.Pid)) queue.Enqueue(c.Pid);
            }
        }
        return result;
    }

    /// <summary>True if the shell has any descendant other than console host processes.</summary>
    public static bool HasActiveChildren(IReadOnlyList<ProcInfo> all, int shellPid, Func<int, long>? startTimeOf = null)
    {
        var tree = Descendants(all, shellPid, startTimeOf);
        return all.Any(p => p.Pid != shellPid && tree.Contains(p.Pid) &&
                            !ConsoleHosts.Contains(p.Name, StringComparer.OrdinalIgnoreCase));
    }
}
