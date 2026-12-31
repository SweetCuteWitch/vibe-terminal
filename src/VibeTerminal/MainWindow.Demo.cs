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
        if (demo == "size" && _tabs.Count > 0) { RunSizeDemo(); return; }
        if (demo == "claude" && _tabs.Count > 0) { RunClaudeResizeDemo(); return; }
        if (demo == "newterm" && _tabs.Count > 0) { RunNewTerminalSizeDemo(); return; }
        if (demo == "links" && _tabs.Count > 0) { RunLinksDemo(); return; }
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

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);

    private async void RunSizeDemo()
    {
        var tab = _tabs[0];
        Activate(tab);
        var s = tab.ActiveTerminal!;
        await Task.Delay(2000);
        var heights = (Environment.GetEnvironmentVariable("VIBE_TERMINAL_DEMO_HEIGHTS") ?? "620,633,647,701,715").Split(',').Select(double.Parse);
        int step = 0;
        foreach (var h in heights)
        {
            WindowState = System.Windows.WindowState.Normal;
            Left = 100; Top = 50; Width = 1000; Height = h;
            await Task.Delay(1500);
            s.Pty?.Write("cls; 1..120 | % { \"line $_\" }; 'ROWS=' + $Host.UI.RawUI.WindowSize.Height\r");
            await Task.Delay(2500);
            var c = TerminalViews.ContainerOf(s.Control)!;
            GetWindowRect(c.Handle, out var hw);
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            var hostTop = TerminalHost.PointToScreen(new System.Windows.Point(0, 0));
            var hostBottom = TerminalHost.PointToScreen(new System.Windows.Point(0, TerminalHost.ActualHeight));
            var statusTop = StatusBar.PointToScreen(new System.Windows.Point(0, 0));
            var (rows, cols) = s.PtySize;
            DemoLog($"step {step} H={h}: hwnd y={hw.T}..{hw.B} (h={hw.B - hw.T}) host y={hostTop.Y:F1}..{hostBottom.Y:F1} status top={statusTop.Y:F1} pty rows={rows} cols={cols} cell={(hw.B - hw.T) / (double)rows:F2} dpi={dpi.DpiScaleY}");
            DemoLog($"ready {step}");
            await Task.Delay(3000);
            step++;
        }
        DemoLog("done");
    }

    // Starts claude (no prompt is sent) and walks the window through sizes: "W x H" steps, "tab" = switch away and back.
    private async void RunClaudeResizeDemo()
    {
        var tab = _tabs[0];
        Activate(tab);
        var s = tab.ActiveTerminal!;
        WindowState = System.Windows.WindowState.Normal;
        Left = 100; Top = 50; Width = 1000; Height = 650;
        await Task.Delay(1500);
        s.Pty?.Write((Environment.GetEnvironmentVariable("VIBE_TERMINAL_DEMO_CMD") ?? "claude") + "\r");
        await Task.Delay(9000);
        int step = 0;
        DemoLog($"step {step} start rows={s.PtySize.Rows}"); DemoLog($"ready {step++}"); await Task.Delay(2500);
        foreach (var item in (Environment.GetEnvironmentVariable("VIBE_TERMINAL_DEMO_STEPS") ?? "1000x560,1000x700,900x600,drag,tab").Split(','))
        {
            if (item == "tab")
            {
                Activate(_tabs[1]);
                Width = 1000; Height = 520;
                await Task.Delay(1000);
                Activate(tab);
            }
            else if (item == "drag")
            {
                for (int h = 600; h <= 720; h += 6) { Height = h; await Task.Delay(16); }
            }
            else if (item == "user") { WindowState = System.Windows.WindowState.Normal; Left = 263.3333333333333; Top = 149.33333333333331; Width = 1180; Height = 720; }
            else if (item == "max") WindowState = System.Windows.WindowState.Maximized;
            else if (item == "restore") WindowState = System.Windows.WindowState.Normal;
            else
            {
                var wh = item.Split('x');
                Width = double.Parse(wh[0], System.Globalization.CultureInfo.InvariantCulture); Height = double.Parse(wh[1], System.Globalization.CultureInfo.InvariantCulture);
            }
            await Task.Delay(2500);
            var c = TerminalViews.ContainerOf(s.Control)!;
            GetWindowRect(c.Handle, out var hw);
            var hostTop = TerminalHost.PointToScreen(new System.Windows.Point(0, 0));
            var hostBottom = TerminalHost.PointToScreen(new System.Windows.Point(0, TerminalHost.ActualHeight));
            DemoLog($"step {step} {item} rows={s.PtySize.Rows} cols={s.PtySize.Columns} hwnd y={hw.T}..{hw.B} x={hw.L}..{hw.R} host y={hostTop.Y:F2}..{hostBottom.Y:F2} x={hostTop.X:F2}");
            DemoLog($"ready {step++}");
            await Task.Delay(2500);
        }
        s.Pty?.Write("\x03\x03");
        await Task.Delay(1500);
        DemoLog("done");
    }

    // A terminal opened into an already laid-out, non-maximized window must tell the shell its real size
    // (not ConPTY's 120x30 default), also after a shell restart.
    private async void RunNewTerminalSizeDemo()
    {
        WindowState = System.Windows.WindowState.Normal;
        Left = 263.3333333333333; Top = 149.33333333333331; Width = 1180; Height = 720;
        Activate(_tabs[0]);
        await Task.Delay(2000);
        void Check(string what, TerminalSession t) =>
            DemoLog($"{what}: pty={t.PtySize.Rows}x{t.PtySize.Columns} view={t.Control.Rows}x{t.Control.Columns} " +
                    (t.PtySize == (t.Control.Rows, t.Control.Columns) && t.Control.Rows > 0 ? "OK" : "MISMATCH"));
        NewTerminal();
        await Task.Delay(2000);
        var s = _tabs[0].ActiveTerminal!;
        Check("new terminal", s);
        s.Restart();
        await Task.Delay(2000);
        Check("restarted", s);
        Activate(_tabs[1]);
        NewTerminal();
        await Task.Delay(2000);
        Check("new terminal in other project", _tabs[1].ActiveTerminal!);
        DemoLog("done");
    }

    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

    // Ctrl+click as the user does it (WM_LBUTTONDOWN with MK_CONTROL); VIBE_TERMINAL_LINK_LOG records the result.
    private async void RunLinksDemo()
    {
        WindowState = System.Windows.WindowState.Normal;
        Left = 100; Top = 50; Width = 1000; Height = 650;
        Activate(_tabs[0]);
        var s = _tabs[0].ActiveTerminal!;
        await Task.Delay(2500);
        var c = TerminalViews.ContainerOf(s.Control)!;
        GetWindowRect(c.Handle, out var r);
        double cw = (r.R - r.L) / (double)s.Control.Columns, ch = (r.B - r.T) / (double)s.Control.Rows;
        IntPtr At(int col, int row) => (IntPtr)((((int)(row * ch + ch / 2)) << 16) | (int)(col * cw + cw / 2));
        async Task CtrlClick(string what, int col, int row)
        {
            DemoLog($"click {what}");
            SendMessageW(c.Handle, 0x201, (IntPtr)(1 | 8), At(col, row));
            SendMessageW(c.Handle, 0x202, (IntPtr)8, At(col, row));
            await Task.Delay(900);
        }
        // row 0: url, abs path; row 1: relative path + plain word; row 2..: wrapped url
        s.Pty?.Write("cls; Write-Host 'see (https://example.com/a?x=1&y=2), D:\\cugop\\pet-projects\\tetris\\index.html:12 ok'; " +
                     "Write-Host '`README.md` and words'; Write-Host ('https://example.com/' + ('a' * 140) + '/end')\r");
        await Task.Delay(2500);
        await CtrlClick("url", 10, 0);
        await CtrlClick("absolute path", 50, 0);
        await CtrlClick("relative path", 3, 1);
        await CtrlClick("plain word", 18, 1);
        await CtrlClick("wrapped url, 2nd row", 5, 3);
        await CtrlClick("empty space", 80, 10);
        // An app that turned on mouse reporting must not receive these clicks; the link still opens.
        s.Pty?.Write("cls; Write-Host ([char]27 + '[?1000h') -NoNewline; Write-Host 'mouse on https://example.com/mouse ok'\r");
        await Task.Delay(2500);
        await CtrlClick("url with mouse reporting on", 12, 0);
        DemoLog("done");
    }
}
#endif
