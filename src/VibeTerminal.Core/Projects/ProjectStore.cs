using VibeTerminal.Core.Storage;

namespace VibeTerminal.Core.Projects;

public sealed class ProjectStore(string path)
{
    public static string DefaultPath { get; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VibeTerminal", "projects.json");

    public ProjectsFile Load()
    {
        var file = AtomicJsonFile.Read<ProjectsFile>(path);
        if (file?.Projects == null) return ProjectsFile.Empty;
        // A hand-edited file may hold nulls or entries without a path; one bad entry must not stop the app from starting.
        var projects = new List<ProjectEntry>();
        foreach (var p in file.Projects)
        {
            if (p is not { Path.Length: > 0 }) continue;
            string normalized;
            try { normalized = ProjectList.Normalize(p.Path); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { continue; }
            projects.Add(string.IsNullOrWhiteSpace(p.Name) ? p with { Name = ProjectList.FolderName(normalized) } : p);
        }
        return file with { Projects = projects };
    }

    public void Save(ProjectsFile file) =>
        AtomicJsonFile.Write(path, file.Window is { IsValid: false } ? file with { Window = null } : file);
}
