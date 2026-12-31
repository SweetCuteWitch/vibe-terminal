using System.Diagnostics;
using System.Text;
using VibeTerminal.Core.Terminal;

namespace VibeTerminal.Core.Tests;

public class ConPtySessionTests
{
    private static async Task<string> CollectUntil(ConPtySession s, StringBuilder sb, Func<string, bool> done, int timeoutMs = 10000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            string text;
            lock (sb) text = sb.ToString();
            if (done(text)) return text;
            await Task.Delay(50);
        }
        lock (sb) return sb.ToString();
    }

    private static (ConPtySession, StringBuilder) Start(string cmd, string dir)
    {
        var sb = new StringBuilder();
        var s = ConPtySession.Start(cmd, dir, 120, 30);
        s.Output += d => { lock (sb) sb.Append(d); };
        return (s, sb);
    }

    [Fact]
    public async Task Echo_output_is_received()
    {
        var exited = new TaskCompletionSource<int>();
        var (s, sb) = Start("cmd /c echo hello-vt", Path.GetTempPath());
        s.Exited += code => exited.TrySetResult(code);
        using (s)
        {
            var text = await CollectUntil(s, sb, t => t.Contains("hello-vt"));
            Assert.Contains("hello-vt", text);
            var done = await Task.WhenAny(exited.Task, Task.Delay(10000));
            Assert.Same(exited.Task, done);
            Assert.Equal(0, exited.Task.Result);
            Assert.True(s.HasExited);
        }
    }

    [Fact]
    public async Task Starts_in_working_directory_with_cyrillic()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vt-tests", "проект тест " + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dir);
        try
        {
            var (s, sb) = Start("cmd /c cd", dir);
            using (s)
            {
                var name = Path.GetFileName(dir);
                var text = await CollectUntil(s, sb, t => t.Contains(name));
                Assert.Contains(name, text);
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Dispose_kills_process_tree()
    {
        var (s, sb) = Start("cmd /c ping -n 30 127.0.0.1 && echo done", Path.GetTempPath());
        await CollectUntil(s, sb, t => t.Contains("127.0.0.1"));
        var p = Process.GetProcessById(s.ProcessId);
        s.Dispose();
        Assert.True(p.WaitForExit(3000));
    }

    [Fact]
    public async Task Write_sends_input_to_process()
    {
        var (s, sb) = Start("cmd /k", Path.GetTempPath());
        using (s)
        {
            await CollectUntil(s, sb, t => t.Contains(">"));
            s.Write("echo typed-in\r");
            var text = await CollectUntil(s, sb, t => t.Contains("typed-in\r\n") || t.Split("typed-in").Length > 2);
            Assert.True(text.Split("typed-in").Length > 2, text);
        }
    }
}
