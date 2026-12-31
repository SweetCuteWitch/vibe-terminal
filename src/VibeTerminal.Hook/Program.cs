// Claude Code hook helper: forwards the hook event to the Vibe Terminal instance that owns this shell.
// Must never block or fail Claude Code: always exits 0, quickly.
using System.IO.Pipes;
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

    // Utf8JsonWriter, not JsonSerializer: no reflection, so the hook can be compiled with NativeAOT (fast start).
    var buffer = new MemoryStream();
    using (var w = new Utf8JsonWriter(buffer))
    {
        w.WriteStartObject();
        w.WriteString("session", session);
        w.WriteString("event", ev);
        w.WriteString("agent_id", Str("agent_id"));
        w.WriteString("notification_type", Str("notification_type"));
        w.WriteEndObject();
    }
    buffer.WriteByte((byte)'\n');

    using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out);
    client.Connect(200);
    client.Write(buffer.GetBuffer(), 0, (int)buffer.Length);
    client.Flush();
}
catch
{
    // Vibe Terminal closed, malformed input, etc. — ignore.
}
return 0;
