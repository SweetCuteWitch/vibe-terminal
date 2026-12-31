using VibeTerminal.Core.Projects;

namespace VibeTerminal.Core.Tests;

public class ProjectListTests
{
    private static ProjectList Make(params string[] paths)
    {
        var l = new ProjectList([], _ => true);
        foreach (var p in paths) l.AddOrFind(p);
        return l;
    }

    [Fact]
    public void Add_uses_folder_name()
    {
        var l = new ProjectList([], _ => true);
        var (i, added) = l.AddOrFind(@"D:\games\tetris\");
        Assert.True(added);
        Assert.Equal(0, i);
        Assert.Equal("tetris", l.Items[0].Name);
        Assert.Equal(@"D:\games\tetris", l.Items[0].Path);
    }

    [Fact]
    public void Add_existing_path_returns_same_index()
    {
        var l = Make(@"D:\games\a", @"D:\games\tetris");
        var (i, added) = l.AddOrFind(@"d:\GAMES\tetris");
        Assert.False(added);
        Assert.Equal(1, i);
        Assert.Equal(2, l.Items.Count);
    }

    [Fact]
    public void Close_then_reopen_restores_position_and_color()
    {
        var l = Make(@"C:\a", @"C:\b", @"C:\c");
        l.SetColor(1, "#61AFEF");
        l.CloseAt(1);
        Assert.Equal(2, l.Items.Count);
        Assert.Equal(1, l.ReopenLast());
        Assert.Equal("b", l.Items[1].Name);
        Assert.Equal("#61AFEF", l.Items[1].Color);
    }

    [Fact]
    public void Reopen_is_lifo()
    {
        var l = Make(@"C:\a", @"C:\b", @"C:\c");
        l.CloseAt(0); // a
        l.CloseAt(0); // b
        l.ReopenLast();
        Assert.Contains(l.Items, e => e.Name == "b");
        Assert.DoesNotContain(l.Items, e => e.Name == "a");
    }

    [Fact]
    public void Reopen_position_is_clamped()
    {
        var l = Make(@"C:\a", @"C:\b", @"C:\c");
        l.CloseAt(2); // c at 2
        l.CloseAt(0); // a
        l.CloseAt(0); // b
        Assert.Equal(0, l.ReopenLast()); // b → 0
        Assert.Equal(0, l.ReopenLast()); // a → 0
        Assert.Equal(2, l.ReopenLast()); // c → 2
        Assert.Equal(["a", "b", "c"], l.Items.Select(e => e.Name));
    }

    [Fact]
    public void Reopen_of_already_open_path_does_not_duplicate()
    {
        var l = Make(@"C:\a", @"C:\b");
        l.CloseAt(1);
        l.AddOrFind(@"C:\b");
        Assert.Equal(1, l.ReopenLast());
        Assert.Equal(2, l.Items.Count);
    }

    [Fact]
    public void Reopen_empty_returns_null() => Assert.Null(Make(@"C:\a").ReopenLast());

    [Fact]
    public void Move_reorders()
    {
        var l = Make(@"C:\a", @"C:\b", @"C:\c");
        l.Move(0, 2);
        Assert.Equal(["b", "c", "a"], l.Items.Select(e => e.Name));
    }

    [Fact]
    public void Rename_empty_restores_folder_name()
    {
        var l = Make(@"C:\games\tetris");
        l.Rename(0, "Тетрис");
        Assert.Equal("Тетрис", l.Items[0].Name);
        l.Rename(0, "  ");
        Assert.Equal("tetris", l.Items[0].Name);
    }

    [Fact]
    public void Replace_path_updates_entry_in_place()
    {
        var l = Make(@"C:\a", @"C:\old");
        l.SetColor(1, "#98C379");
        l.ReplacePath(1, @"C:\new");
        Assert.Equal(new ProjectEntry(@"C:\new", "new", "#98C379"), l.Items[1]);
    }

    [Fact]
    public void Drive_root_name()
    {
        var l = Make(@"C:\");
        Assert.Equal("C:", l.Items[0].Name);
    }

    [Fact]
    public void Missing_folder_is_flagged()
    {
        var l = new ProjectList([new ProjectEntry(@"C:\gone", "gone", null)], _ => false);
        Assert.False(l.FolderExists(0));
    }

    [Fact]
    public void Changed_raised_on_each_mutation()
    {
        var l = Make(@"C:\a", @"C:\b");
        int n = 0;
        l.Changed += () => n++;
        l.AddOrFind(@"C:\c");
        l.SetColor(0, "#E06C75");
        l.Rename(0, "x");
        l.Move(0, 1);
        l.CloseAt(0);
        l.ReopenLast();
        l.ReplacePath(0, @"C:\d");
        Assert.Equal(7, n);
    }
}

public class ActiveAfterCloseTests
{
    [Theory]
    [InlineData(2, 2, 3, 2)] // closed the active middle tab → the one that took its place
    [InlineData(3, 3, 3, 2)] // closed the active last tab → the new last one
    public void Closing_active_project_selects_neighbour(int active, int closed, int countAfter, int expected) =>
        Assert.Equal(expected, ProjectList.ActiveAfterClose(active, closed, countAfter));

    [Theory]
    [InlineData(0, 2, 3, 0)] // closed a tab to the right: stay
    [InlineData(3, 1, 3, 2)] // closed a tab to the left: same project, index shifts
    public void Closing_background_project_keeps_the_active_one(int active, int closed, int countAfter, int expected) =>
        Assert.Equal(expected, ProjectList.ActiveAfterClose(active, closed, countAfter));

    [Fact]
    public void Closing_the_only_project_leaves_none() =>
        Assert.Equal(-1, ProjectList.ActiveAfterClose(0, 0, 0));
}
