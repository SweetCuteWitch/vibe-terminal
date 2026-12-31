using System.Text.Json.Nodes;
using VibeTerminal.Core.Claude;

namespace VibeTerminal.Core.Tests;

public sealed class ClaudeHooksInstallerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "vt-tests", Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");
    private const string Exe = @"C:\Apps\Vibe Terminal\VibeTerminal.Hook.exe";
    private static readonly DateTime Now = new(2026, 12, 31, 13, 5, 0);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private JsonNode Read() => JsonNode.Parse(File.ReadAllText(SettingsPath))!;

    private static int OurGroups(JsonNode root, string ev) =>
        (root["hooks"]?[ev]?.AsArray() ?? []).Count(g => g!["hooks"]!.AsArray().Any(h => ((string?)h!["command"] ?? "").Contains("VibeTerminal.Hook")));

    [Fact]
    public void Install_into_missing_file_creates_all_events()
    {
        var backup = ClaudeHooksInstaller.Install(SettingsPath, Exe, Now);
        Assert.Equal("", backup);
        var root = Read();
        foreach (var ev in ClaudeHooksInstaller.Events) Assert.Equal(1, OurGroups(root, ev));
        var cmd = (string)root["hooks"]!["Stop"]![0]!["hooks"]![0]!["command"]!;
        Assert.Equal("\"C:/Apps/Vibe Terminal/VibeTerminal.Hook.exe\"", cmd);
        Assert.Equal("command", (string)root["hooks"]!["Stop"]![0]!["hooks"]![0]!["type"]!);
    }

    [Fact]
    public void Install_preserves_foreign_hooks_and_keys()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, """
        { "model": "opus", "hooks": { "Stop": [ { "hooks": [ { "type": "command", "command": "say done" } ] } ] } }
        """);
        ClaudeHooksInstaller.Install(SettingsPath, Exe, Now);
        var root = Read();
        Assert.Equal("opus", (string)root["model"]!);
        Assert.Equal(2, root["hooks"]!["Stop"]!.AsArray().Count);
        Assert.Equal(1, OurGroups(root, "Stop"));
    }

    [Fact]
    public void Install_twice_does_not_duplicate()
    {
        ClaudeHooksInstaller.Install(SettingsPath, Exe, Now);
        ClaudeHooksInstaller.Install(SettingsPath, @"D:\New\VibeTerminal.Hook.exe", Now);
        var root = Read();
        foreach (var ev in ClaudeHooksInstaller.Events) Assert.Equal(1, OurGroups(root, ev));
        Assert.Contains("D:/New/", (string)root["hooks"]!["Stop"]![0]!["hooks"]![0]!["command"]!);
    }

    [Fact]
    public void Install_makes_backup_when_file_exists()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ \"model\": \"opus\" }");
        var backup = ClaudeHooksInstaller.Install(SettingsPath, Exe, Now);
        Assert.Equal(SettingsPath + ".vibe-backup-20261231-130500", backup);
        Assert.Equal("{ \"model\": \"opus\" }", File.ReadAllText(backup));
    }

    [Fact]
    public void Uninstall_removes_only_ours()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, """
        { "hooks": { "Stop": [ { "hooks": [ { "type": "command", "command": "say done" } ] } ] } }
        """);
        ClaudeHooksInstaller.Install(SettingsPath, Exe, Now);
        ClaudeHooksInstaller.Uninstall(SettingsPath);
        var root = Read();
        Assert.Single(root["hooks"]!["Stop"]!.AsArray());
        Assert.Null(root["hooks"]!["SubagentStart"]);
        Assert.False(ClaudeHooksInstaller.IsInstalled(SettingsPath, Exe));
    }

    [Fact]
    public void IsInstalled_false_when_path_differs()
    {
        ClaudeHooksInstaller.Install(SettingsPath, Exe, Now);
        Assert.True(ClaudeHooksInstaller.IsInstalled(SettingsPath, Exe));
        Assert.False(ClaudeHooksInstaller.IsInstalled(SettingsPath, @"D:\Other\VibeTerminal.Hook.exe"));
    }

    [Fact]
    public void IsInstalled_false_when_file_missing() =>
        Assert.False(ClaudeHooksInstaller.IsInstalled(SettingsPath, Exe));
}
