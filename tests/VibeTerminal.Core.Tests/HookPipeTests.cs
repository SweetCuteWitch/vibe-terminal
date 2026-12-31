using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using VibeTerminal.Core.Claude;
using VibeTerminal.Core.Terminal;

namespace VibeTerminal.Core.Tests;

public class HookPipeTests
{
    // VIBE_TERMINAL_HOOK_EXE lets the same tests run against a published (NativeAOT) hook.
    private static string HookExe => Environment.GetEnvironmentVariable("VIBE_TERMINAL_HOOK_EXE") is { Length: > 0 } p ? p : Path.Combine(AppContext.BaseDirectory, "VibeTerminal.Hook.exe");

    [Fact]
    public async Task Pipe_roundtrip()
    {
        var name = "vt-test-" + Guid.NewGuid().ToString("N");
        using var server = new HookPipeServer(name);
        var got = new TaskCompletionSource<HookEvent>();
        server.EventReceived += e => got.TrySetResult(e);

        using (var client = new NamedPipeClientStream(".", name, PipeDirection.Out))
        {
            client.Connect(2000);
            var bytes = Encoding.UTF8.GetBytes(new HookEvent("s1", "SubagentStart", "a1", null).ToJson() + "\n");
            client.Write(bytes);
        }
        Assert.Same(got.Task, await Task.WhenAny(got.Task, Task.Delay(5000)));
        Assert.Equal(new HookEvent("s1", "SubagentStart", "a1", null), got.Task.Result);
    }

    [Fact]
    public async Task Pipe_accepts_several_clients()
    {
        var name = "vt-test-" + Guid.NewGuid().ToString("N");
        using var server = new HookPipeServer(name);
        var count = 0;
        var done = new TaskCompletionSource();
        server.EventReceived += _ => { if (Interlocked.Increment(ref count) == 3) done.TrySetResult(); };
        for (int i = 0; i < 3; i++)
        {
            using var c = new NamedPipeClientStream(".", name, PipeDirection.Out);
            c.Connect(2000);
            c.Write(Encoding.UTF8.GetBytes(new HookEvent("s", "Stop", null, null).ToJson() + "\n"));
        }
        Assert.Same(done.Task, await Task.WhenAny(done.Task, Task.Delay(5000)));
    }

    private static Process RunHook(string stdin, Dictionary<string, string?> env)
    {
        var psi = new ProcessStartInfo(HookExe) { RedirectStandardInput = true, UseShellExecute = false };
        psi.Environment.Remove(HookEnv.SessionVar);
        psi.Environment.Remove(HookEnv.PipeVar);
        foreach (var (k, v) in env) psi.Environment[k] = v;
        var p = Process.Start(psi)!;
        p.StandardInput.Write(stdin);
        p.StandardInput.Close();
        return p;
    }

    [Fact]
    public void Hook_exe_without_env_exits_zero_fast()
    {
        var sw = Stopwatch.StartNew();
        using var p = RunHook("{}", new());
        Assert.True(p.WaitForExit(2000));
        Assert.Equal(0, p.ExitCode);
        Assert.True(sw.ElapsedMilliseconds < 2000);
    }

    [Fact]
    public async Task Hook_exe_forwards_event()
    {
        var name = "vt-test-" + Guid.NewGuid().ToString("N");
        using var server = new HookPipeServer(name);
        var got = new TaskCompletionSource<HookEvent>();
        server.EventReceived += e => got.TrySetResult(e);

        using var p = RunHook("{\"session_id\":\"x\",\"hook_event_name\":\"SubagentStop\",\"agent_id\":\"ag7\"}",
            new() { [HookEnv.SessionVar] = "term-42", [HookEnv.PipeVar] = name });
        Assert.True(p.WaitForExit(5000));
        Assert.Equal(0, p.ExitCode);
        Assert.Same(got.Task, await Task.WhenAny(got.Task, Task.Delay(5000)));
        Assert.Equal(new HookEvent("term-42", "SubagentStop", "ag7", null), got.Task.Result);
    }

    [Fact]
    public void Hook_exe_with_dead_pipe_exits_zero()
    {
        using var p = RunHook("{\"hook_event_name\":\"Stop\"}",
            new() { [HookEnv.SessionVar] = "t", [HookEnv.PipeVar] = "vt-nobody-" + Guid.NewGuid().ToString("N") });
        Assert.True(p.WaitForExit(3000));
        Assert.Equal(0, p.ExitCode);
    }

    [Fact]
    public async Task ConPty_passes_extra_environment()
    {
        var sb = new StringBuilder();
        using var s = ConPtySession.Start("cmd /c echo [%VT_PROBE%]", Path.GetTempPath(), 120, 30,
            new Dictionary<string, string> { ["VT_PROBE"] = "probe-ok" });
        s.Output += d => { lock (sb) sb.Append(d); };
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 10000) { lock (sb) if (sb.ToString().Contains("[probe-ok]")) break; await Task.Delay(50); }
        lock (sb) Assert.Contains("[probe-ok]", sb.ToString());
    }
}
