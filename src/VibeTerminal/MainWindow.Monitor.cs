using System.Windows;
using System.Windows.Media;
using VibeTerminal.Core.Monitor;

namespace VibeTerminal;

// Resource monitor in the status bar.
public partial class MainWindow
{
    private const int CpuHistoryLength = 30; // 30 × 2 s = 60 s
    private readonly SystemStats _stats = new();
    private readonly Queue<double> _cpuHistory = new();
    private IReadOnlyList<ProcInfo>? _lastSnapshot;

    private partial void InitMonitor()
    {
        _stats.SampleCpuPercent(); // baseline
        CpuText.Text = "CPU —";
    }

    partial void OnSnapshot(IReadOnlyList<ProcInfo> snapshot)
    {
        _lastSnapshot = snapshot;
        double cpu = _stats.SampleCpuPercent();
        _cpuHistory.Enqueue(cpu);
        while (_cpuHistory.Count > CpuHistoryLength) _cpuHistory.Dequeue();
        CpuText.Text = "CPU " + ResourceFormat.Percent(cpu);
        DrawCpuGraph();

        var (used, total) = _stats.Memory();
        MemText.Text = ResourceFormat.Memory(used, total);

        var (selfWs, _) = _stats.SampleProcesses("self", new HashSet<int> { Environment.ProcessId });
        SelfText.Text = "Vibe Terminal: " + ResourceFormat.Bytes(selfWs);
        UpdateProjectStats(snapshot);
    }

    private void UpdateProjectStats(IReadOnlyList<ProcInfo> snapshot)
    {
        if (_active is not { } tab || tab.Terminals.Count == 0) { ProjectText.Text = ""; return; }
        var pids = new HashSet<int>();
        foreach (var t in tab.Terminals)
            if (t.Pty is { HasExited: false } p) pids.UnionWith(ProcessTree.Descendants(snapshot, p.ProcessId, ProcessSnapshot.StartTimeOf));
        var (ws, cpu) = _stats.SampleProcesses("project:" + tab.Entry.Path, pids);
        ProjectText.Text = $"{tab.Name}: {ResourceFormat.Bytes(ws)} · CPU {ResourceFormat.Percent(cpu)}";
    }

    partial void OnActivated()
    {
        if (_lastSnapshot != null) UpdateProjectStats(_lastSnapshot);
    }

    private void DrawCpuGraph()
    {
        var points = new PointCollection(_cpuHistory.Count);
        double w = CpuGraph.Width, h = CpuGraph.Height, step = w / (CpuHistoryLength - 1);
        int offset = CpuHistoryLength - _cpuHistory.Count, i = 0;
        foreach (var v in _cpuHistory) points.Add(new Point((offset + i++) * step, h - v / 100.0 * h));
        points.Freeze();
        CpuGraph.Points = points;
    }

    partial void OnWindowStateChanged()
    {
        // Nothing to look at while minimized: stop sampling entirely.
        if (WindowState == WindowState.Minimized) _tick.Stop();
        else if (!_tick.IsEnabled) { _tick.Start(); _ = OnTick(); }
    }
}
