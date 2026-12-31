namespace VibeTerminal.Core.Projects;

/// <param name="Color">Hex "#RRGGBB" or null for no color.</param>
public sealed record ProjectEntry(string Path, string Name, string? Color);

public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized)
{
    public bool IsValid => double.IsFinite(Left) && double.IsFinite(Top) && double.IsFinite(Width) && double.IsFinite(Height);
}

public sealed record ProjectsFile(List<ProjectEntry> Projects, int ActiveIndex, WindowPlacement? Window)
{
    public static ProjectsFile Empty => new([], -1, null);
}
