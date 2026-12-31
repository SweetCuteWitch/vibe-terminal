using System.Text.Json;

namespace VibeTerminal.Core.Updates;

public sealed record UpdateInfo(Version Version, string DownloadUrl, string? Notes);

/// <summary>Reads the GitHub "latest release" answer: which version is out and where its portable zip is.</summary>
public static class ReleaseFeed
{
    public const string Repository = "SweetCuteWitch/vibe-terminal";
    public const string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";
    /// <summary>The release asset the app installs (made by publish-portable.ps1).</summary>
    public const string AssetName = "VibeTerminal-win-x64.zip";

    public static UpdateInfo? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            if (Flag(r, "draft") || Flag(r, "prerelease")) return null;
            if (!r.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String) return null;
            if (!TryParseVersion(tag.GetString()!, out var version)) return null;
            if (!r.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
            foreach (var a in assets.EnumerateArray())
            {
                if (a.ValueKind != JsonValueKind.Object) continue;
                if (Text(a, "name") != AssetName) continue;
                if (Text(a, "browser_download_url") is not { Length: > 0 } url) return null;
                return new UpdateInfo(version, url, Text(r, "body"));
            }
            return null;
        }
        catch (JsonException) { return null; }
    }

    public static bool IsNewer(UpdateInfo? latest, Version current) =>
        latest != null && Normalize(latest.Version) > Normalize(current);

    public static bool TryParseVersion(string tag, out Version version)
    {
        var s = tag.Trim().TrimStart('v', 'V');
        if (Version.TryParse(s, out var v)) { version = Normalize(v); return true; }
        version = new Version(0, 0, 0);
        return false;
    }

    /// <summary>1.0 and 1.0.0 (and 1.0.0.0) are the same release.</summary>
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    private static bool Flag(JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}
