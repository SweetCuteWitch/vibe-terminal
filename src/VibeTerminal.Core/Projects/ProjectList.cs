namespace VibeTerminal.Core.Projects;

/// <summary>Ordered list of projects plus a stack of recently closed ones.</summary>
public sealed class ProjectList
{
    private readonly List<ProjectEntry> _items;
    private readonly Stack<(ProjectEntry Entry, int Index)> _closed = new();
    private readonly Func<string, bool> _directoryExists;

    public ProjectList(IEnumerable<ProjectEntry> initial, Func<string, bool> directoryExists)
    {
        _items = initial.ToList();
        _directoryExists = directoryExists;
    }

    public IReadOnlyList<ProjectEntry> Items => _items;
    public event Action? Changed;

    public static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        return full.Length > (root?.Length ?? 0) ? full.TrimEnd('\\', '/') : full;
    }

    public static string FolderName(string normalizedPath)
    {
        var name = new DirectoryInfo(normalizedPath).Name;
        return name.EndsWith('\\') || name.EndsWith('/') ? name.TrimEnd('\\', '/') : name;
    }

    /// <summary>Index of the project to show after closing <paramref name="closedIndex"/>; -1 when none is left.</summary>
    public static int ActiveAfterClose(int activeIndex, int closedIndex, int countAfter)
    {
        if (countAfter <= 0) return -1;
        if (activeIndex < 0 || activeIndex == closedIndex) return Math.Min(closedIndex, countAfter - 1);
        return activeIndex > closedIndex ? activeIndex - 1 : activeIndex;
    }

    public int IndexOf(string path)
    {
        var n = Normalize(path);
        return _items.FindIndex(e => string.Equals(e.Path, n, StringComparison.OrdinalIgnoreCase));
    }

    public (int Index, bool Added) AddOrFind(string folderPath)
    {
        var n = Normalize(folderPath);
        int i = IndexOf(n);
        if (i >= 0) return (i, false);
        _items.Add(new ProjectEntry(n, FolderName(n), null));
        Changed?.Invoke();
        return (_items.Count - 1, true);
    }

    public ProjectEntry CloseAt(int index)
    {
        var e = _items[index];
        _items.RemoveAt(index);
        _closed.Push((e, index));
        Changed?.Invoke();
        return e;
    }

    public int? ReopenLast()
    {
        if (_closed.Count == 0) return null;
        var (e, index) = _closed.Pop();
        int existing = IndexOf(e.Path);
        if (existing >= 0) return existing;
        index = Math.Clamp(index, 0, _items.Count);
        _items.Insert(index, e);
        Changed?.Invoke();
        return index;
    }

    public void Move(int from, int to)
    {
        if (from == to) return;
        var e = _items[from];
        _items.RemoveAt(from);
        _items.Insert(Math.Clamp(to, 0, _items.Count), e);
        Changed?.Invoke();
    }

    public void Rename(int index, string name)
    {
        var e = _items[index];
        _items[index] = e with { Name = string.IsNullOrWhiteSpace(name) ? FolderName(e.Path) : name.Trim() };
        Changed?.Invoke();
    }

    public void SetColor(int index, string? color)
    {
        _items[index] = _items[index] with { Color = color };
        Changed?.Invoke();
    }

    public void ReplacePath(int index, string newPath)
    {
        var n = Normalize(newPath);
        _items[index] = _items[index] with { Path = n, Name = FolderName(n) };
        Changed?.Invoke();
    }

    public bool FolderExists(int index) => _directoryExists(_items[index].Path);
}
