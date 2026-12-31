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
        return file;
    }

    public void Save(ProjectsFile file) =>
        AtomicJsonFile.Write(path, file.Window is { IsValid: false } ? file with { Window = null } : file);
}
