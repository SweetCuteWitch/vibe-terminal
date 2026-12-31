using System.Text.Json;
using System.Text.Json.Serialization;

namespace VibeTerminal.Core.Claude;

/// <summary>One Claude Code hook event forwarded by VibeTerminal.Hook.exe.</summary>
public sealed record HookEvent(
    [property: JsonPropertyName("session")] string Session,
    [property: JsonPropertyName("event")] string Event,
    [property: JsonPropertyName("agent_id")] string? AgentId,
    [property: JsonPropertyName("notification_type")] string? NotificationType)
{
    public static HookEvent? Parse(string line)
    {
        try
        {
            var e = JsonSerializer.Deserialize<HookEvent>(line);
            return e is { Session.Length: > 0, Event.Length: > 0 } ? e : null;
        }
        catch (JsonException) { return null; }
    }

    public string ToJson() => JsonSerializer.Serialize(this);
}
