using VibeTerminal.Core.Projects;
using VibeTerminal.Core.Storage;

namespace VibeTerminal.Core.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "vt-tests", Guid.NewGuid().ToString("N"));
    private string P(string name) => Path.Combine(_dir, name);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static ProjectsFile File1(params ProjectEntry[] e) => new(e.ToList(), e.Length - 1, null);

    [Fact]
    public void Roundtrip_preserves_cyrillic_and_spaces()
    {
        var store = new ProjectStore(P("projects.json"));
        var a = new ProjectEntry(@"D:\cugop\pet-projects\твикс", "твикс", "#E06C75");
        var b = new ProjectEntry(@"D:\x\web preview", "web preview", null);
        store.Save(new ProjectsFile([a, b], 1, new WindowPlacement(10, 20, 800, 600, true)));

        var loaded = store.Load();
        Assert.Equal([a, b], loaded.Projects);
        Assert.Equal(1, loaded.ActiveIndex);
        Assert.Equal(new WindowPlacement(10, 20, 800, 600, true), loaded.Window);
        Assert.Contains("твикс", File.ReadAllText(P("projects.json")));
    }

    [Fact]
    public void Non_finite_window_placement_is_dropped_not_thrown()
    {
        var store = new ProjectStore(P("projects.json"));
        var a = new ProjectEntry(@"C:\a", "a", null);
        store.Save(new ProjectsFile([a], 0, new WindowPlacement(double.PositiveInfinity, double.NaN, 800, 600, false)));
        var loaded = store.Load();
        Assert.Equal([a], loaded.Projects);
        Assert.Null(loaded.Window);
    }

    [Fact]
    public void Missing_file_returns_empty()
    {
        var loaded = new ProjectStore(P("projects.json")).Load();
        Assert.Empty(loaded.Projects);
        Assert.Equal(-1, loaded.ActiveIndex);
    }

    [Fact]
    public void Corrupt_file_falls_back_to_bak()
    {
        var store = new ProjectStore(P("projects.json"));
        var a = new ProjectEntry(@"C:\a", "a", null);
        var b = new ProjectEntry(@"C:\b", "b", null);
        store.Save(File1(a));
        store.Save(File1(b));
        File.WriteAllText(P("projects.json"), "{garbage");
        Assert.Equal([a], store.Load().Projects);
    }

    [Fact]
    public void Corrupt_file_and_bak_returns_empty()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(P("projects.json"), "{garbage");
        File.WriteAllText(P("projects.json.bak"), "");
        Assert.Empty(new ProjectStore(P("projects.json")).Load().Projects);
    }

    [Fact]
    public void Settings_default_when_missing()
    {
        Assert.Equal(AppSettings.Default, new SettingsStore(P("settings.json")).Load());
    }

    [Fact]
    public void Settings_roundtrip()
    {
        var s = new SettingsStore(P("settings.json"));
        var v = new AppSettings(@"D:\игры", "pwsh", false);
        s.Save(v);
        Assert.Equal(v, s.Load());
    }

    [Fact]
    public void Hand_edited_null_or_pathless_entries_are_dropped()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(P("projects.json"),
            """{"Projects":[null,{"Path":"D:\\games\\tetris","Name":"tetris","Color":null},{"Name":"no path"},{"Path":"D:\\a\u0000b"},{"Path":"D:\\games\\твикс"}],"ActiveIndex":0}""");
        var loaded = new ProjectStore(P("projects.json")).Load();
        Assert.Equal([@"D:\games\tetris", @"D:\games\твикс"], loaded.Projects.Select(p => p.Path));
        Assert.Equal("твикс", loaded.Projects[1].Name); // missing name falls back to the folder name
    }
}
