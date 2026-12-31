using VibeTerminal.Core.Updates;

namespace VibeTerminal.Core.Tests;

public sealed class ReleaseFeedTests
{
    private static string Release(string tag, bool draft = false, bool pre = false, string asset = ReleaseFeed.AssetName) => $$"""
        {"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(pre ? "true" : "false")}},"body":"Что нового",
         "assets":[{"name":"other.txt","browser_download_url":"https://x/other.txt"},
                   {"name":"{{asset}}","browser_download_url":"https://x/{{asset}}"}]}
        """;

    [Fact]
    public void Latest_release_gives_version_and_zip_url()
    {
        var info = ReleaseFeed.Parse(Release("v1.2.0"));
        Assert.NotNull(info);
        Assert.Equal(new Version(1, 2, 0), info.Version);
        Assert.Equal("https://x/" + ReleaseFeed.AssetName, info.DownloadUrl);
        Assert.Equal("Что нового", info.Notes);
    }

    [Theory]
    [InlineData("1.2")]
    [InlineData("v1.2")]
    [InlineData("V1.2.3")]
    public void Tag_with_or_without_v_is_a_version(string tag) => Assert.NotNull(ReleaseFeed.Parse(Release(tag)));

    [Fact]
    public void Draft_prerelease_missing_zip_or_bad_tag_is_no_update()
    {
        Assert.Null(ReleaseFeed.Parse(Release("v2.0.0", draft: true)));
        Assert.Null(ReleaseFeed.Parse(Release("v2.0.0", pre: true)));
        Assert.Null(ReleaseFeed.Parse(Release("v2.0.0", asset: "source.zip")));
        Assert.Null(ReleaseFeed.Parse(Release("latest")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"message":"Not Found"}""")]
    [InlineData("""{"tag_name":5,"assets":"x"}""")]
    public void Garbage_is_no_update_not_an_exception(string json) => Assert.Null(ReleaseFeed.Parse(json));

    [Theory]
    [InlineData("1.0.0", "v1.0.1", true)]
    [InlineData("1.0.0", "v1.1", true)]
    [InlineData("1.0.0", "v1.0.0", false)]
    [InlineData("1.0.0", "v1.0", false)]   // 1.0 and 1.0.0 are the same release
    [InlineData("1.2.0", "v1.1.9", false)]
    public void Only_a_newer_release_is_offered(string current, string tag, bool offered)
    {
        var info = ReleaseFeed.Parse(Release(tag));
        Assert.Equal(offered, ReleaseFeed.IsNewer(info, Version.Parse(current)));
    }
}

public sealed class UpdateInstallerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "vt-tests", Guid.NewGuid().ToString("N"));
    private string App => Path.Combine(_root, "app");
    private string New => Path.Combine(_root, "new");
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private void Put(string dir, string name, string text)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, name), text);
    }

    [Fact]
    public void Files_are_replaced_and_old_ones_kept_aside_until_cleanup()
    {
        Put(App, "VibeTerminal.exe", "old exe");
        Put(App, "VibeTerminal.Hook.exe", "old hook");
        Put(App, "keep.dll", "untouched");
        Put(New, "VibeTerminal.exe", "new exe");
        Put(New, "VibeTerminal.Hook.exe", "new hook");
        Put(New, "Как запустить.txt", "readme");

        UpdateInstaller.Apply(New, App);

        Assert.Equal("new exe", File.ReadAllText(Path.Combine(App, "VibeTerminal.exe")));
        Assert.Equal("new hook", File.ReadAllText(Path.Combine(App, "VibeTerminal.Hook.exe")));
        Assert.Equal("readme", File.ReadAllText(Path.Combine(App, "Как запустить.txt")));
        Assert.Equal("untouched", File.ReadAllText(Path.Combine(App, "keep.dll")));
        // A running exe can be renamed but not deleted: the old copy waits for the next start.
        Assert.Equal("old exe", File.ReadAllText(Path.Combine(App, "VibeTerminal.exe" + UpdateInstaller.OldSuffix)));

        UpdateInstaller.CleanupOld(App);
        Assert.Empty(Directory.GetFiles(App, "*" + UpdateInstaller.OldSuffix));
        Assert.True(File.Exists(Path.Combine(App, "VibeTerminal.exe")));
    }

    [Fact]
    public void A_failed_copy_rolls_every_file_back()
    {
        Put(App, "a.exe", "old a");
        Put(App, "b.exe", "old b");
        Put(New, "a.exe", "new a");
        Put(New, "b.exe", "new b");
        // Lock b.exe's replacement source so the copy fails half-way.
        using var lockB = new FileStream(Path.Combine(New, "b.exe"), FileMode.Open, FileAccess.Read, FileShare.None);

        Assert.ThrowsAny<IOException>(() => UpdateInstaller.Apply(New, App));

        Assert.Equal("old a", File.ReadAllText(Path.Combine(App, "a.exe")));
        Assert.Equal("old b", File.ReadAllText(Path.Combine(App, "b.exe")));
        Assert.Empty(Directory.GetFiles(App, "*" + UpdateInstaller.OldSuffix));
    }

    [Fact]
    public void Leftovers_of_an_earlier_update_do_not_block_the_next_one()
    {
        Put(App, "VibeTerminal.exe", "v2");
        Put(App, "VibeTerminal.exe" + UpdateInstaller.OldSuffix, "v1 still locked last time");
        Put(New, "VibeTerminal.exe", "v3");

        UpdateInstaller.Apply(New, App);

        Assert.Equal("v3", File.ReadAllText(Path.Combine(App, "VibeTerminal.exe")));
    }

    [Fact]
    public void Cleanup_removes_only_what_the_update_moved_aside()
    {
        // The exe may sit on the Desktop or in Downloads next to the user's own files.
        Put(App, "VibeTerminal.exe", "old");
        Put(App, "notes.old", "user file");
        Put(App, "draft" + UpdateInstaller.OldSuffix, "user file with our suffix");
        Put(Path.Combine(App, "photos"), "trip.old", "user file in a subfolder");
        Put(New, "VibeTerminal.exe", "new");

        UpdateInstaller.Apply(New, App);
        UpdateInstaller.CleanupOld(App);

        Assert.True(File.Exists(Path.Combine(App, "notes.old")));
        Assert.True(File.Exists(Path.Combine(App, "draft" + UpdateInstaller.OldSuffix)));
        Assert.True(File.Exists(Path.Combine(App, "photos", "trip.old")));
        Assert.False(File.Exists(Path.Combine(App, "VibeTerminal.exe" + UpdateInstaller.OldSuffix)));
    }

    [Fact]
    public void A_leftover_still_locked_is_retried_on_the_next_cleanup()
    {
        Put(App, "VibeTerminal.exe", "old");
        Put(New, "VibeTerminal.exe", "new");
        UpdateInstaller.Apply(New, App);
        var old = Path.Combine(App, "VibeTerminal.exe" + UpdateInstaller.OldSuffix);

        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read))
            UpdateInstaller.CleanupOld(App);
        Assert.True(File.Exists(old));

        UpdateInstaller.CleanupOld(App);
        Assert.False(File.Exists(old));
    }

    [Fact]
    public void Folders_inside_the_update_are_copied_too()
    {
        Put(App, "VibeTerminal.exe", "old");
        Put(New, "VibeTerminal.exe", "new");
        Put(Path.Combine(New, "ru"), "res.dll", "ru res");

        UpdateInstaller.Apply(New, App);

        Assert.Equal("ru res", File.ReadAllText(Path.Combine(App, "ru", "res.dll")));
    }
}
