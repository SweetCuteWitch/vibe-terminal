#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using VibeTerminal.Core.Claude;
using VibeTerminal.Terminal;

namespace VibeTerminal;

// Debug-only: VIBE_TERMINAL_DEMO=1 plays a fake Claude session on the first project
// (working with a subagent → main stops → subagent stops) to exercise icons and popups.
public partial class MainWindow
{
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        var demo = Environment.GetEnvironmentVariable("VIBE_TERMINAL_DEMO");
        if (demo == "leak" && _tabs.Count > 0) { RunLeakDemo(); return; }
        if (demo == "restart" && _tabs.Count > 0) { RunRestartDemo(); return; }
        if (demo != "1" || _tabs.Count == 0) return;
        var s = _tabs[0].Terminals.FirstOrDefault();
        if (s == null) return;
        void At(double sec, string ev, string? agent = null) =>
            new DispatcherTimer(TimeSpan.FromSeconds(sec), DispatcherPriority.Normal,
                (t, _) => { ((DispatcherTimer)t!).Stop(); s.Claude.Apply(new HookEvent(s.Id, ev, agent, null)); }, Dispatcher).Start();
        // A real child process, like claude.exe would be (otherwise the 2 s tick resets the status).
        new DispatcherTimer(TimeSpan.FromSeconds(0.2), DispatcherPriority.Normal,
            (t, _) => { ((DispatcherTimer)t!).Stop(); s.Pty?.Write("ping -n 30 127.0.0.1\r"); }, Dispatcher).Start();
        At(0.5, "UserPromptSubmit");
        At(1.0, "SubagentStart", "demo-agent");
        At(3.0, "Stop");
        At(6.0, "SubagentStop", "demo-agent");
    }

    // ── VIBE_TERMINAL_DEMO=leak|restart: scripted checks, results appended to VIBE_TERMINAL_DEMO_LOG ──

    [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr process, uint flags);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

    private static void DemoLog(string line) =>
        File.AppendAllText(Environment.GetEnvironmentVariable("VIBE_TERMINAL_DEMO_LOG") ?? "demo.log", line + "\n");

    private static void Measure(string label)
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        using var p = Process.GetCurrentProcess();
        DemoLog($"{label}: USER={GetGuiResources(p.Handle, 1)} GDI={GetGuiResources(p.Handle, 0)} threads={p.Threads.Count} handles={p.HandleCount} private={p.PrivateMemorySize64 >> 20}MB");
    }

    private async void RunLeakDemo()
    {
        var tab = _tabs[0];
        Activate(tab);
        await Task.Delay(2500);
        Measure("before");
        int n = int.TryParse(Environment.GetEnvironmentVariable("VIBE_TERMINAL_DEMO_N"), out var v) ? v : 20;
        for (int i = 0; i < n; i++)
        {
            if (i == n / 2) Measure($"after {i} open/close");
            var s = AddTerminal(tab);
            Activate(tab, s);
            await Task.Delay(400); // shown → native view created
            RemoveTerminal(tab, s);
            RefreshTerminalStrip();
            Activate(tab, tab.ActiveTerminal);
            await Task.Delay(100);
        }
        await Task.Delay(3000);
        Measure($"after {n} open/close");
        DemoLog("done");
    }

    private async void RunRestartDemo()
    {
        var tab = _tabs[0];
        Activate(tab);
        var s = tab.ActiveTerminal!;
        await Task.Delay(2500);
        int before = s.Pty!.ProcessId;
        s.Pty.Write("exit\r");
        await Task.Delay(2500);
        DemoLog($"shell exited: {s.Pty?.HasExited}");
        var hwnd = TerminalViews.ContainerOf(s.Control)!.Handle;
        // A real Enter key press delivered to the terminal window (the control encodes it itself).
        PostMessageW(hwnd, 0x0100 /* WM_KEYDOWN */, 0x0D, 0x001C0001);
        PostMessageW(hwnd, 0x0102 /* WM_CHAR */, '\r', 0x001C0001);
        PostMessageW(hwnd, 0x0101 /* WM_KEYUP */, 0x0D, unchecked((IntPtr)0xC01C0001));
        await Task.Delay(3000);
        DemoLog($"restarted: {s.Pty is { HasExited: false } p && p.ProcessId != before}");
        DemoLog("done");
    }
}
#endif
