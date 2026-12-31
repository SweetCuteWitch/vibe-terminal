// Claude Code hook helper: forwards the hook event to the Vibe Terminal instance that owns this shell.
// Must never block or fail Claude Code: always exits 0, quickly.
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

try
{
    var session = Environment.GetEnvironmentVariable("VIBE_TERMINAL_SESSION");
    var pipe = Environment.GetEnvironmentVariable("VIBE_TERMINAL_PIPE");
    if (string.IsNullOrEmpty(session) || string.IsNullOrEmpty(pipe)) return 0;
    if (!File.Exists(@"\\.\pipe\" + pipe)) return 0; // Vibe Terminal is not running: don't wait for a connect timeout

    var input = Console.In.ReadToEnd();
    using var doc = JsonDocument.Parse(input);
    string? Str(string name) =>
        doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    var ev = Str("hook_event_name");
    if (string.IsNullOrEmpty(ev)) return 0;

    var line = JsonSerializer.Serialize(new Dictionary<string, string?>
    {
        ["session"] = session,
        ["event"] = ev,
        ["agent_id"] = Str("agent_id"),
        ["notification_type"] = Str("notification_type"),
    }) + "\n";

    using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out);
    client.Connect(200);
    client.Write(Encoding.UTF8.GetBytes(line));
    client.Flush();
}
catch
{
    // Vibe Terminal closed, malformed input, etc. — ignore.
}
return 0;
