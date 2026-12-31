using VibeTerminal.Core.Input;

namespace VibeTerminal.Core.Tests;

public sealed class LinkTargetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "vt-tests", Guid.NewGuid().ToString("N"), "proj dir");

    public LinkTargetTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        File.WriteAllText(Path.Combine(_dir, "src", "app.ts"), "");
        File.WriteAllText(Path.Combine(_dir, "README.md"), "");
    }

    public void Dispose() { try { Directory.Delete(Path.GetDirectoryName(_dir)!, true); } catch { } }

    private LinkTarget? R(string text) => LinkTarget.Resolve(text, _dir);

    [Theory]
    [InlineData("https://example.com/a?x=1&y=2", "https://example.com/a?x=1&y=2")]
    [InlineData("http://localhost:5173/", "http://localhost:5173/")]
    [InlineData("HTTPS://Example.com", "HTTPS://Example.com")]
    [InlineData("(https://example.com/a)", "https://example.com/a")]
    [InlineData("<https://example.com/a>.", "https://example.com/a")]
    [InlineData("`https://example.com/a`,", "https://example.com/a")]
    [InlineData("\"https://example.com/a\"", "https://example.com/a")]
    [InlineData("https://en.wikipedia.org/wiki/Tetris_(game)", "https://en.wikipedia.org/wiki/Tetris_(game)")]
    [InlineData("https://en.wikipedia.org/wiki/Tetris_(game))", "https://en.wikipedia.org/wiki/Tetris_(game)")]
    [InlineData("│https://example.com/a│", "https://example.com/a")]
    [InlineData("www.example.com/page", "https://www.example.com/page")]
    public void Web_links_open_as_urls(string text, string url)
    {
        var t = R(text);
        Assert.NotNull(t);
        Assert.Equal(LinkKind.Web, t.Kind);
        Assert.Equal(url, t.Target);
    }

    [Theory]
    [InlineData("src/app.ts")]
    [InlineData("src\\app.ts")]
    [InlineData("./src/app.ts")]
    [InlineData("src/app.ts:12")]
    [InlineData("src/app.ts:12:5")]
    [InlineData("`src/app.ts`")]
    [InlineData("(src/app.ts:12),")]
    [InlineData("src/app.ts#L12")]
    public void Relative_paths_resolve_against_the_project(string text)
    {
        var t = R(text);
        Assert.NotNull(t);
        Assert.Equal(LinkKind.File, t.Kind);
        Assert.Equal(Path.Combine(_dir, "src", "app.ts"), t.Target);
    }

    [Fact]
    public void Absolute_paths_and_folders_work()
    {
        var abs = Path.Combine(_dir, "README.md");
        Assert.Equal(abs, R(abs + ":3")?.Target);
        Assert.Equal(abs, R(abs.Replace('\\', '/'))?.Target);
        Assert.Equal(abs, R(new Uri(abs).AbsoluteUri)?.Target);   // file:///.../proj%20dir/README.md
        var folder = R("src/");
        Assert.Equal(LinkKind.Folder, folder?.Kind);
        Assert.Equal(Path.Combine(_dir, "src"), folder?.Target);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hello")]
    [InlineData("src/missing.ts")]
    [InlineData("C:\\nope\\missing.txt")]
    [InlineData("1.2.3")]
    [InlineData("https://")]
    [InlineData("javascript:alert(1)")]
    [InlineData("::::")]
    [InlineData("a\u0000b")]
    [InlineData("https://exa mple.com")]
    public void Anything_else_is_not_a_link(string text) => Assert.Null(R(text));

    [Fact]
    public void A_bare_word_that_is_a_file_in_the_project_opens()
    {
        Assert.Equal(Path.Combine(_dir, "README.md"), R("README.md")?.Target);
    }
}
