using System.Text.Json;
using System.Text.Json.Nodes;
using VibeTerminal.Core.Storage;

namespace VibeTerminal.Core.Claude;

/// <summary>Adds/removes Vibe Terminal's hook entries in Claude Code's settings.json, leaving everything else intact.</summary>
public static class ClaudeHooksInstaller
{
    public static readonly string[] Events =
        ["UserPromptSubmit", "SubagentStart", "SubagentStop", "Stop", "StopFailure", "Interrupt", "Notification", "SessionEnd"];
    private const string Marker = "VibeTerminal.Hook";

    public static string DefaultSettingsPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");

    /// <summary>
    /// Exec form (<c>args</c> set): Claude Code starts the exe directly, with no shell — no quoting rules, no Git Bash
    /// start-up, and no PowerShell fallback that would just print a quoted path. Forward slashes keep the path valid even
    /// for an older Claude Code that ignores <c>args</c> and hands the command to a shell.
    /// </summary>
    public static string CommandFor(string hookExePath) => hookExePath.Replace('\\', '/');

    private static readonly string[] HookArgs = ["hook"];

    private static JsonObject HookEntry(string hookExePath) => new()
    {
        ["type"] = "command",
        ["command"] = CommandFor(hookExePath),
        ["args"] = new JsonArray(HookArgs.Select(a => (JsonNode?)a).ToArray()),
    };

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
                ["hooks"] = new JsonArray(HookEntry(hookExePath)),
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

    /// <summary>True when every event has our current hook. Never throws: an odd or locked settings.json reads as "not installed".</summary>
    public static bool IsInstalled(string settingsPath, string hookExePath)
    {
        try
        {
            if (!File.Exists(settingsPath)) return false;
            var root = ReadRoot(settingsPath);
            if (root["hooks"] is not JsonObject hooks) return false;
            var cmd = CommandFor(hookExePath);
            return Events.All(ev => (hooks[ev] as JsonArray ?? []).Any(g => Hooks(g).Any(h =>
                string.Equals(StringOf(h, "command"), cmd, StringComparison.OrdinalIgnoreCase) && h["args"] is JsonArray)));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }

    private static IEnumerable<JsonObject> Hooks(JsonNode? group) =>
        (group as JsonObject)?["hooks"] is JsonArray arr ? arr.OfType<JsonObject>() : [];

    private static string StringOf(JsonObject o, string name) =>
        o[name] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? (string)v! : "";

    private static IEnumerable<string> Commands(JsonNode? group) => Hooks(group).Select(h => StringOf(h, "command"));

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
