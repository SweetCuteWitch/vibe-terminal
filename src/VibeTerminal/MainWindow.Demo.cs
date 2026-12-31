#if DEBUG
using System.Windows.Threading;
using VibeTerminal.Core.Claude;

namespace VibeTerminal;

// Debug-only: VIBE_TERMINAL_DEMO=1 plays a fake Claude session on the first project
// (working with a subagent → main stops → subagent stops) to exercise icons and popups.
public partial class MainWindow
{
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (Environment.GetEnvironmentVariable("VIBE_TERMINAL_DEMO") != "1" || _tabs.Count == 0) return;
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
}
#endif
