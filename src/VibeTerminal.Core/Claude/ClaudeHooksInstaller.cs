using System.Text.Json;
using System.Text.Json.Nodes;
using VibeTerminal.Core.Storage;

namespace VibeTerminal.Core.Claude;

/// <summary>Adds/removes Vibe Terminal's hook entries in Claude Code's settings.json, leaving everything else intact.</summary>
public static class ClaudeHooksInstaller
{
    public static readonly string[] Events = ["UserPromptSubmit", "SubagentStart", "SubagentStop", "Stop", "Notification", "SessionEnd"];
    private const string Marker = "VibeTerminal.Hook";

    public static string DefaultSettingsPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");

    public static string CommandFor(string hookExePath) => "\"" + hookExePath.Replace('\\', '/') + "\"";

    public static string Install(string settingsPath, string hookExePath, DateTime now)
    {
        string backup = "";
        if (File.Exists(settingsPath))
        {
            backup = settingsPath + ".vibe-backup-" + now.ToString("yyyyMMdd-HHmmss");
            File.Copy(settingsPath, backup, overwrite: true);
        }
        var root = ReadRoot(settingsPath);
        var hooks = root["hooks"] as JsonObject ?? new JsonObject();
        root["hooks"] = hooks;
        foreach (var ev in Events)
        {
            var arr = hooks[ev] as JsonArray ?? new JsonArray();
            hooks[ev] = arr;
            RemoveOurs(arr);
            arr.Add(new JsonObject
            {
                ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = CommandFor(hookExePath) }),
            });
        }
        Write(settingsPath, root);
        return backup;
    }

    public static void Uninstall(string settingsPath)
    {
        if (!File.Exists(settingsPath)) return;
        var root = ReadRoot(settingsPath);
        if (root["hooks"] is not JsonObject hooks) return;
        foreach (var ev in Events)
        {
            if (hooks[ev] is not JsonArray arr) continue;
            RemoveOurs(arr);
            if (arr.Count == 0) hooks.Remove(ev);
        }
        Write(settingsPath, root);
    }

    public static bool IsInstalled(string settingsPath, string hookExePath)
    {
        if (!File.Exists(settingsPath)) return false;
        JsonObject root;
        try { root = ReadRoot(settingsPath); } catch (JsonException) { return false; }
        var cmd = CommandFor(hookExePath);
        return Events.All(ev => (root["hooks"]?[ev] as JsonArray ?? [])
            .Any(g => Commands(g).Any(c => string.Equals(c, cmd, StringComparison.OrdinalIgnoreCase))));
    }

    private static IEnumerable<string> Commands(JsonNode? group) =>
        (group?["hooks"] as JsonArray ?? []).Select(h => h?["command"]?.GetValueKind() == JsonValueKind.String ? (string)h["command"]! : "");

    private static void RemoveOurs(JsonArray arr)
    {
        for (int i = arr.Count - 1; i >= 0; i--)
            if (Commands(arr[i]).Any(c => c.Contains(Marker, StringComparison.OrdinalIgnoreCase)))
                arr.RemoveAt(i);
    }

    private static JsonObject ReadRoot(string path)
    {
        if (!File.Exists(path)) return new JsonObject();
        var text = File.ReadAllText(path);
        if (string.IsNullOrWhiteSpace(text)) return new JsonObject();
        return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
               ?? throw new JsonException("settings.json root is not an object");
    }

    private static void Write(string path, JsonObject root)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        File.Move(tmp, path, overwrite: true);
    }
}
